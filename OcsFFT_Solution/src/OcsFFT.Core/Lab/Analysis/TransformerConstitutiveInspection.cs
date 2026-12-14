using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerConstitutiveWinding
    {
        public int Winding { get; internal set; }
        public int Dot { get; internal set; }
        public double Turns { get; internal set; }
        public double CurrentAmps { get; internal set; }
        public double WireLengthMetres { get; internal set; }
        public double ConductorVolumeCubicMetres { get; internal set; }
        public double WindingResistanceOhms { get; internal set; }
        public double FluxLinkageWeberTurns { get; internal set; }
        public double MagnetizingFluxLinkage { get; internal set; }
        public double LeakageFluxLinkage { get; internal set; }
        public double CopperWatts { get; internal set; }
    }
    public sealed class TransformerConstitutiveInspection
    {
        public IReadOnlyList<TransformerConstitutiveWinding> Windings { get; }
        public double CoreFluxWebers { get; }
        public double CoreTesla { get; }
        public double CoreFieldAmpsPerMetre { get; }
        public double GapFieldAmpsPerMetre { get; }
        public double WindingAmpereTurns { get; }
        public double CoreAndGapAmpereTurns { get; }
        public double MagnetizingEnergyJoules { get; }
        public double CoreAndGapFieldEnergyJoules { get; }
        public double LeakageEnergyJoules { get; }
        public double TotalEnergyJoules { get; }
        public double EnergyIdentityResidualJoules { get; }
        public double MinimumCholeskyPivotHenries { get; }
        public TransformerConstitutiveInspection(PartValue value,IReadOnlyList<double> currents)
        {
            if(value?.Magnetic?.Transformer==null||currents==null||currents.Count!=value.Magnetic.WindingCount||currents.Any(i=>!double.IsFinite(i)))
                throw new ArgumentException("Complete retained transformer construction and finite winding currents required.");
            var model=value.Magnetic;
            var construction=model.Transformer;
            model.ValidatePrimary(value.Primary);
            construction.RequireLinearState(value.Primary.Typ,currents);
            int n=model.WindingCount;
            double primary=value.Primary.Typ,k=model.Coupling.Typ;
            var flux=model.Flux(primary,currents);
            double normalized=0,leakageSquared=0;
            for(int i=0;i<n;i++)
            {
                normalized+=model.DotSign(i)*model.Ratio(i)*currents[i];
                leakageSquared+=model.Ratio(i)*model.Ratio(i)*currents[i]*currents[i];
            }
            CoreTesla=construction.CoreFluxDensity(primary,currents);
            CoreFluxWebers=CoreTesla*construction.Value("coreArea");
            const double mu0=4e-7*Math.PI;
            CoreFieldAmpsPerMetre=CoreTesla/(mu0*construction.Value("relativePermeability"));
            GapFieldAmpsPerMetre=CoreTesla/mu0;
            WindingAmpereTurns=construction.Value(TransformerConstruction.Key(0,"turns"))*normalized;
            CoreAndGapAmpereTurns=CoreFieldAmpsPerMetre*construction.Value("magneticPath")+GapFieldAmpsPerMetre*construction.Value("coreGap");
            MagnetizingEnergyJoules=.5*k*primary*normalized*normalized;
            LeakageEnergyJoules=.5*(1-k)*primary*leakageSquared;
            TotalEnergyJoules=model.Energy(primary,currents);
            CoreAndGapFieldEnergyJoules=.5*CoreTesla*CoreTesla*construction.Value("coreArea")/mu0*
                (construction.Value("magneticPath")/construction.Value("relativePermeability")+construction.Value("coreGap"));
            EnergyIdentityResidualJoules=TotalEnergyJoules-CoreAndGapFieldEnergyJoules-LeakageEnergyJoules;
            if(Math.Abs(EnergyIdentityResidualJoules)>1e-18+1e-10*TotalEnergyJoules)
                throw new InvalidOperationException("Reluctance geometry and coupled magnetic energy do not agree.");
            if(Math.Abs(WindingAmpereTurns-CoreAndGapAmpereTurns)>1e-10+1e-10*Math.Abs(WindingAmpereTurns))
                throw new InvalidOperationException("Transformer Ampere-law lumped path does not close.");
            var cholesky=new double[n,n];
            double minimum=double.PositiveInfinity;
            for(int row=0;row<n;row++)
                for(int column=0;column<=row;column++)
                {
                    double entry=model.Inductance(primary,row,column);
                    for(int j=0;j<column;j++) entry-=cholesky[row,j]*cholesky[column,j];
                    if(row==column)
                    {
                        if(!double.IsFinite(entry)||entry<=0) throw new ArgumentException("Transformer self/mutual matrix is not positive definite.");
                        minimum=Math.Min(minimum,entry);
                        cholesky[row,column]=Math.Sqrt(entry);
                    }
                    else cholesky[row,column]=entry/cholesky[column,column];
                }
            MinimumCholeskyPivotHenries=minimum;
            var windings=new List<TransformerConstitutiveWinding>();
            for(int i=0;i<n;i++)
            {
                double turns=construction.Value(TransformerConstruction.Key(i,"turns"));
                double length=turns*construction.Value(TransformerConstruction.Key(i,"meanTurnLength"));
                double diameter=construction.Value(TransformerConstruction.Key(i,"wireDiameter"));
                double magnetizing=model.DotSign(i)*turns*CoreFluxWebers;
                double leakage=(1-k)*primary*model.Ratio(i)*model.Ratio(i)*currents[i];
                if(Math.Abs(flux[i]-magnetizing-leakage)>1e-16+1e-10*Math.Abs(flux[i])) throw new InvalidOperationException("Winding shared/leakage linkage does not sum to the matrix law.");
                windings.Add(new TransformerConstitutiveWinding {
                    Winding=i+1,Dot=model.DotSign(i),Turns=turns,CurrentAmps=currents[i],WireLengthMetres=length,
                    ConductorVolumeCubicMetres=length*Math.PI*diameter*diameter*.25,WindingResistanceOhms=model.Resistance(i).Typ,
                    FluxLinkageWeberTurns=flux[i],MagnetizingFluxLinkage=magnetizing,LeakageFluxLinkage=leakage,CopperWatts=currents[i]*currents[i]*model.Resistance(i).Typ
                });
            }
            Windings=windings.AsReadOnly();
        }
        public string Report()
        {
            var text=new StringBuilder("LUMPED CORE / GAP / LEAKAGE CONSTITUTIVE INSPECTION\n");
            text.Append("Core flux ").Append(N(CoreFluxWebers)).Append(" Wb; B ").Append(N(CoreTesla)).Append(" T; Hcore ").Append(N(CoreFieldAmpsPerMetre))
                .Append(" A/m; Hgap ").Append(N(GapFieldAmpsPerMetre)).AppendLine(" A/m");
            text.Append("Winding ampere-turns ").Append(N(WindingAmpereTurns)).Append("; core-plus-gap path ").Append(N(CoreAndGapAmpereTurns)).AppendLine(" A-turn");
            text.Append("Shared magnetizing field ").Append(N(MagnetizingEnergyJoules)).Append(" J; physical lumped core-plus-gap field ").Append(N(CoreAndGapFieldEnergyJoules))
                .Append(" J; leakage field ").Append(N(LeakageEnergyJoules)).Append(" J; total ").Append(N(TotalEnergyJoules)).AppendLine(" J");
            text.Append("Energy identity residual ").Append(N(EnergyIdentityResidualJoules)).Append(" J; minimum Cholesky pivot ").Append(N(MinimumCholeskyPivotHenries)).AppendLine(" H (not a condition number)");
            text.AppendLine("Lself=(Nprimary²/Rm)/k; shared magnetizing coefficient is k*Lself=Nprimary²/Rm. This distinction avoids allocating leakage twice or treating all self-linkage as core flux. Effective area/path are explicit lumped inputs, not 3D finite-element extraction.");
            text.AppendLine("Conductor volume derives from explicit bare round-wire dimensions. It does not establish winding packing, insulation thickness, mass, thermal impedance or manufacturability. No material density or safety rating is invented.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Current state with explicit independent winding geometry; no packing/thermal rating.\nwinding,dot,turns,current_A,wire_length_m,bare_conductor_volume_m3,DCR_ohm,total_linkage_Wb_turn,core_linkage_Wb_turn,leakage_linkage_Wb_turn,copper_W\n");
            foreach(var w in Windings)
                text.Append(w.Winding).Append(',').Append(w.Dot).Append(',').Append(N(w.Turns)).Append(',').Append(N(w.CurrentAmps)).Append(',').Append(N(w.WireLengthMetres)).Append(',')
                    .Append(N(w.ConductorVolumeCubicMetres)).Append(',').Append(N(w.WindingResistanceOhms)).Append(',').Append(N(w.FluxLinkageWeberTurns)).Append(',')
                    .Append(N(w.MagnetizingFluxLinkage)).Append(',').Append(N(w.LeakageFluxLinkage)).Append(',').Append(N(w.CopperWatts)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
