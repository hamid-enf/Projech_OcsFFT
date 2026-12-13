using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WoundInductorPoint
    {
        public double CurrentAmps { get; internal set; }
        public double LowCurrentHenries { get; internal set; }
        public double DifferentialHenries { get; internal set; }
        public double FluxLinkageWeberTurns { get; internal set; }
        public double FieldEnergyJoules { get; internal set; }
        public double CoenergyJoules { get; internal set; }
        public double ReferenceCopperLossWatts { get; internal set; }
        public double ReferenceCopperDropVolts { get; internal set; }
        public double BareCopperCurrentDensity { get; internal set; }
        public double AmbientCopperLossWatts { get; internal set; }
        public double AmbientCopperDropVolts { get; internal set; }
        public double AmbientResistanceOhms { get; internal set; }
        public double? AverageCoreFluxDensity { get; internal set; }
        public double? LinearInnerFluxDensity { get; internal set; }
        public double? LinearOuterFluxDensity { get; internal set; }
    }
    public sealed class WoundInductorDesignStep
    {
        public int Turns { get; internal set; }
        public bool Fits { get; internal set; }
        public double? InductanceHenries { get; internal set; }
        public double? ResistanceOhms { get; internal set; }
        public double? ConductorLengthMetres { get; internal set; }
        public string Boundary { get; internal set; }
    }
    public sealed class WoundInductorCharacteristic
    {
        public IReadOnlyList<WoundInductorPoint> Points { get; }
        public IReadOnlyList<WoundInductorDesignStep> TurnDesigns { get; }
        public WoundInductorGeometry Geometry { get; }
        public double AmbientCelsius { get; }
        public double ReferenceResistance { get; }
        public double MaximumImposedCurrent { get; }
        public string Report { get; }
        private WoundInductorCharacteristic(PartTemplate template,PartValue value,double ambient,double maximum,int count)
        {
            if(template==null||value?.Passive?.Winding==null)
                throw new ArgumentException("Physical winding characteristic needs the configured winding and its registered package.");
            var passive=value.Passive;
            var model=passive.Winding;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePrimary(value.Primary);
            model.RequireResistance(passive["seriesR"]);
            if(!double.IsFinite(maximum)||maximum<=0||maximum>1e4||count<3||count>1025
                ||!double.IsFinite(ambient)||ambient<=-273.15||ambient>2000)
                throw new ArgumentException("Finite ambient, positive imposed current within numeric ceiling and 3 .. 1025 points required; these bounds are not ratings.");
            Geometry=WoundInductorGeometry.Create(model,template.Footprint);
            passive.NonlinearStorage?.ValidateState(maximum);
            var primary=passive.Temperature==null?value.Primary:passive.Temperature.AtAmbient(value.Primary,ambient);
            double nominal=primary.Typ;
            double reference=model.ResistanceOhms();
            double ambientResistance=model.ResistanceOhmsAtAmbient(ambient);
            var points=new List<WoundInductorPoint>();
            for(int i=0;i<count;i++)
            {
                double current=i==count-1?maximum:-maximum+2*maximum*i/(count-1);
                var law=passive.NonlinearStorage;
                double flux=law==null?nominal*current:law.Storage(nominal,current);
                double energy=law==null?.5*nominal*current*current:law.Energy(nominal,current);
                var point=new WoundInductorPoint
                {
                    CurrentAmps=current,
                    LowCurrentHenries=nominal,
                    DifferentialHenries=law==null?nominal:law.Differential(nominal,current),
                    FluxLinkageWeberTurns=flux,
                    FieldEnergyJoules=energy,
                    CoenergyJoules=current*flux-energy,
                    ReferenceCopperLossWatts=reference*current*current,
                    ReferenceCopperDropVolts=reference*current,
                    AmbientResistanceOhms=ambientResistance,
                    AmbientCopperDropVolts=ambientResistance*current,
                    AmbientCopperLossWatts=ambientResistance*current*current,
                    BareCopperCurrentDensity=current/model.BareConductorArea()
                };
                if(model.IsToroid)
                {
                    double area=(model["coreOuterRadius"].Typ-model["coreInnerRadius"].Typ)*model["coreHeight"].Typ;
                    point.AverageCoreFluxDensity=flux/(model.Turns*area);
                    if(law==null)
                    {
                        double mu=WoundInductorModel.Mu0*model["effectivePermeability"].Typ*nominal/model.InductanceHenries();
                        point.LinearInnerFluxDensity=mu*model.Turns*current/(2*Math.PI*model["coreInnerRadius"].Typ);
                        point.LinearOuterFluxDensity=mu*model.Turns*current/(2*Math.PI*model["coreOuterRadius"].Typ);
                    }
                }
                else if(model.Law==WoundInductorKind.EffectiveRod)
                    point.AverageCoreFluxDensity=flux/(model.Turns*Math.PI*Math.Pow(model["coreOuterRadius"].Typ,2));
                if(!double.IsFinite(point.FieldEnergyJoules)||point.FieldEnergyJoules<0||point.CoenergyJoules< -1e-20||!double.IsFinite(point.ReferenceCopperLossWatts))
                    throw new InvalidOperationException("Physical winding characteristic exceeds finite nonnegative storage/loss support.");
                points.Add(point);
            }
            Points=points.AsReadOnly();
            TurnDesigns=NeighboringTurns(model,template.Footprint).AsReadOnly();
            AmbientCelsius=ambient;
            ReferenceResistance=reference;
            MaximumImposedCurrent=maximum;
            Report=Describe(model,passive.NonlinearStorage!=null);
        }
        public static WoundInductorCharacteristic Create(PartTemplate template,PartValue value,double ambient=25,double maximumCurrent=.05,int count=101)
        {
            return new WoundInductorCharacteristic(template,value,ambient,maximumCurrent,count);
        }
        private static List<WoundInductorDesignStep> NeighboringTurns(WoundInductorModel model,PartFootprint footprint)
        {
            var rows=new List<WoundInductorDesignStep>();
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit integer winding design alternative; not an accepted time-varying coil or manufacturing tolerance");
            for(int offset=-5;offset<=5;offset++)
            {
                int turns=model.Turns+offset;
                var row=new WoundInductorDesignStep {Turns=turns};
                try
                {
                    var candidate=model.With("turns",turns,provenance);
                    candidate.ValidatePackage(footprint);
                    row.Fits=true;
                    row.InductanceHenries=candidate.InductanceHenries();
                    row.ResistanceOhms=candidate.ResistanceOhms();
                    row.ConductorLengthMetres=candidate.TotalConductorLengthMetres();
                    row.Boundary="Legal separate design; fixed package, wire and material settings";
                }
                catch(ArgumentException ex)
                {
                    row.Fits=false;
                    row.Boundary=ex.Message;
                }
                rows.Add(row);
            }
            return rows;
        }
        private string Describe(WoundInductorModel model,bool nonlinear)
        {
            var text=new StringBuilder(model.Describe());
            text.AppendLine("IMPOSED INTERNAL CURRENT CHARACTERISTIC — NOT SOLVED CIRCUIT OR ACCEPTED ENDPOINT DATA");
            text.Append("Imposed magnetic/conductor ambient ").Append(N(AmbientCelsius)).Append(" C; reference resistivity retained at 25 C; imposed current range +/- ").Append(N(MaximumImposedCurrent)).AppendLine(" A");
            text.Append("Drawn polyline winding length ").Append(N(Geometry.DrawnWindingLength)).Append(" m; smooth centerline length ").Append(N(model.WindingLengthMetres())).AppendLine(" m");
            text.Append("Drawn internal termination length ").Append(N(Geometry.DrawnTerminationLength)).Append(" m; explicit additional internal conductor reserve ").Append(N(Geometry.InternalReserveLength)).AppendLine(" m");
            text.AppendLine("Polyline drawing approximates the smooth centerline. DCR uses the smooth integrated centerline plus the explicit internal lead allowance; the model does not pretend a meshed conductor has an exact electromagnetic extraction. Internal termination reserve is not silently converted into an exterior drawn wire.");
            text.AppendLine(nonlinear?"Differential L, flux linkage and field energy use the existing integrated reversible saturation law. Average core flux density is a flux-linkage/area proxy assuming all linkage crosses the declared core. Radially resolved B is intentionally blank because this lumped saturation curve is not a local material B-H law.":
                "Linear ungapped toroidal B(r) is available only under the declared uniform material/no-leakage idealization. Average core flux density is the linkage divided by turns and core cross section. Neither is a measured field or saturation qualification.");
            text.AppendLine("Both reference-25 C and imposed-ambient copper powers use I^2*R. The conductor alpha law and optional magnetic ambient-L law are independent. Imposed ambient is not a solved winding temperature, thermal feedback, heat balance or current rating. Turn alternatives are integer separate designs with packing checks, never a fractional-turn transient or independent uncertain L perturbation.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var text=new StringBuilder("# imposed internal current; reference copper quantities at 25 C\ncurrent_A,ambient_L_H,differential_L_H,flux_linkage_Wb_turn,field_energy_J,coenergy_J,reference_copper_W,reference_copper_drop_V,current_density_A_per_m2,ambient_R_ohm,ambient_copper_W,ambient_copper_drop_V,average_core_B_T,linear_inner_B_T,linear_outer_B_T\n");
            foreach(var p in Points)
            {
                text.Append(N(p.CurrentAmps)).Append(',').Append(N(p.LowCurrentHenries)).Append(',').Append(N(p.DifferentialHenries)).Append(',')
                    .Append(N(p.FluxLinkageWeberTurns)).Append(',').Append(N(p.FieldEnergyJoules)).Append(',').Append(N(p.CoenergyJoules)).Append(',')
                    .Append(N(p.ReferenceCopperLossWatts)).Append(',').Append(N(p.ReferenceCopperDropVolts)).Append(',').Append(N(p.BareCopperCurrentDensity)).Append(',').Append(N(p.AmbientResistanceOhms)).Append(',').Append(N(p.AmbientCopperLossWatts)).Append(',').Append(N(p.AmbientCopperDropVolts)).Append(',')
                    .Append(Optional(p.AverageCoreFluxDensity)).Append(',').Append(Optional(p.LinearInnerFluxDensity)).Append(',').Append(Optional(p.LinearOuterFluxDensity)).AppendLine();
            }
            return text.ToString();
        }
        public string TurnsCsv()
        {
            var text=new StringBuilder("# separate integer winding designs, not a transient\nturns,fits,L_H,R25_ohm,conductor_length_m,boundary\n");
            foreach(var row in TurnDesigns)
                text.Append(row.Turns).Append(',').Append(row.Fits?"true":"false").Append(',').Append(Optional(row.InductanceHenries)).Append(',')
                    .Append(Optional(row.ResistanceOhms)).Append(',').Append(Optional(row.ConductorLengthMetres)).Append(',').Append('"').Append(row.Boundary.Replace("\"","\"\"")).AppendLine("\"");
            return text.ToString();
        }
        private static string Optional(double? value) => value.HasValue?N(value.Value):"";
        private static string N(double value)
        {
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite physical winding output refused.");
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
