using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ConstructedMagneticPathRow
    {
        public string Path { get; internal set; }
        public double Reluctance { get; internal set; }
        public double FluxWebers { get; internal set; }
        public double MagnetomotiveDropAmpereTurns { get; internal set; }
        public double ConditionalFieldEnergyJoules { get; internal set; }
        public double? MeanFluxDensityTesla { get; internal set; }
        public string Interpretation { get; internal set; }
    }
    public sealed class ConstructedMagneticPathBudget
    {
        public bool Available { get; }
        public string Boundary { get; }
        public IReadOnlyList<ConstructedMagneticPathRow> Rows { get; }
        public double? CommonFluxWebers { get; }
        public double? SummedMagnetomotiveDrop { get; }
        public double? SummedFieldEnergyJoules { get; }
        public double ImposedCurrentAmps { get; }
        private ConstructedMagneticPathBudget(ConstructedInductorModel model,PassiveModel passive,double current,double ambient)
        {
            if(model==null||passive?.Construction==null||!ReferenceEquals(passive.Construction,model)||!double.IsFinite(current))
                throw new ArgumentException("Path budget requires its retained construction, passive law and finite imposed current.");
            model.ResistanceOhmsAtAmbient(ambient);
            ImposedCurrentAmps=current;
            var rows=new List<ConstructedMagneticPathRow>();
            Rows=rows.AsReadOnly();
            if(model.IsPrinted)
            {
                Boundary="Unavailable: nonmagnetic printed long-solenoid storage is not a closed common-flux iron/yoke/gap path.";
                return;
            }
            if(passive.NonlinearStorage!=null||passive.Temperature!=null&&ambient!=25)
            {
                Boundary="Unavailable: an independent reversible saturation curve or changed magnetic ambient law does not define local material permeability, local gap flux or a partition of field energy among the drawn regions. Aggregate flux/energy remain available separately.";
                return;
            }
            double flux=model.Turns*current/model.TotalReluctance;
            Add(rows,"Centre limb",model.CentreReluctance,model.CentreArea,flux,"Retained homogeneous centre area; explicit gap removed from magnetic limb length");
            Add(rows,"Outer return",model.ReturnReluctance,model.ReturnArea,flux,"Common flux through retained complete return; display cutaway does not remove magnetic material");
            Add(rows,"Both yokes",model.YokesReluctance,model.YokeArea,flux,"Mean transverse path/area approximation for two series yokes; no corner/fringing field");
            Add(rows,"Explicit centre gap",model.GapReluctance,model.CentreArea,flux,"Same nominal centre area with no fringing; zero explicit gap gives zero MMF drop/energy, not a finite-volume gap");
            double mmf=0,energy=0;
            foreach(var row in rows)
            {
                mmf+=row.MagnetomotiveDropAmpereTurns;
                energy+=row.ConditionalFieldEnergyJoules;
            }
            RequireClose(mmf,model.Turns*current,"Series-path MMF drops do not close to imposed N*I.");
            RequireClose(energy,.5*model.InductanceHenries()*current*current,"Series-path linear energies do not close to aggregate field energy.");
            CommonFluxWebers=flux;
            SummedMagnetomotiveDrop=mmf;
            SummedFieldEnergyJoules=energy;
            Available=true;
            Boundary="Conditional linear common-flux reluctance budget at retained reference permeability; imposed current, not solved spatial fields. No leakage flux, local saturation, fringing, eddy/hysteresis loss or safety rating. B is signed; field energies are nonnegative.";
        }
        private static void Add(List<ConstructedMagneticPathRow> rows,string path,double reluctance,double area,double flux,string interpretation)
        {
            double mmf=flux*reluctance,energy=.5*flux*flux*reluctance;
            if(!double.IsFinite(reluctance)||reluctance<0||!double.IsFinite(mmf)||!double.IsFinite(energy)||energy<0||!double.IsFinite(area)||area<=0)
                throw new InvalidOperationException("Conditional magnetic path arithmetic exceeds finite positive-area/nonnegative-energy support.");
            rows.Add(new ConstructedMagneticPathRow {
                Path=path,Reluctance=reluctance,FluxWebers=flux,MagnetomotiveDropAmpereTurns=mmf,
                ConditionalFieldEnergyJoules=energy,MeanFluxDensityTesla=reluctance==0?(double?)null:flux/area,Interpretation=interpretation
            });
        }
        public static ConstructedMagneticPathBudget Create(ConstructedInductorModel model,PassiveModel passive,double imposedCurrent,double ambient=25)
        {
            return new ConstructedMagneticPathBudget(model,passive,imposedCurrent,ambient);
        }
        private static void RequireClose(double actual,double expected,string detail)
        {
            if(!double.IsFinite(actual)||!double.IsFinite(expected)||Math.Abs(actual-expected)>1e-20+1e-10*Math.Max(Math.Abs(actual),Math.Abs(expected)))
                throw new InvalidOperationException(detail);
        }
        public string Describe()
        {
            var text=new StringBuilder("CONDITIONAL LINEAR MAGNETIC PATH BUDGET\n");
            text.AppendLine(Boundary);
            text.Append("Imposed current ").Append(N(ImposedCurrentAmps)).AppendLine(" A");
            foreach(var row in Rows)
                text.Append(row.Path).Append(": Rmag ").Append(N(row.Reluctance)).Append(" A turn/Wb; MMF ").Append(N(row.MagnetomotiveDropAmpereTurns))
                    .Append(" A turn; conditional field energy ").Append(N(row.ConditionalFieldEnergyJoules)).AppendLine(" J");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# "+Boundary+"\n# imposed_current_A="+N(ImposedCurrentAmps)+"\npath,reluctance_Aturn_per_Wb,conditional_common_flux_Wb,conditional_MMF_Aturn,conditional_field_J,conditional_mean_B_T\n");
            foreach(var row in Rows)
                text.Append(row.Path).Append(',').Append(N(row.Reluctance)).Append(',').Append(N(row.FluxWebers)).Append(',')
                    .Append(N(row.MagnetomotiveDropAmpereTurns)).Append(',').Append(N(row.ConditionalFieldEnergyJoules)).Append(',')
                    .Append(row.MeanFluxDensityTesla.HasValue?N(row.MeanFluxDensityTesla.Value):"").AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
