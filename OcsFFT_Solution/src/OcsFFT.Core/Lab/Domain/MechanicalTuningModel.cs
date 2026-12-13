using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum MechanicalTuningKind { AnnularSectorCapacitor, InsertedCoreInductor }
    /// <summary>Static prescribed geometry, not mechanical dynamics or a fitted
    /// manufacturer's curve. All inputs are exact attributed settings; their
    /// being exact settings does not imply zero manufacturing uncertainty.</summary>
    public sealed partial class MechanicalTuningModel
    {
        public const double VacuumPermittivity=8.8541878128e-12;
        public const double VacuumPermeability=1.25663706212e-6;
        public static readonly IReadOnlyList<string> CapacitorKeys=Array.AsReadOnly(new[] {"position","outerRadius","hubRadius","plateGap","plateThickness","relativePermittivity","activeGaps","strayCapacitance"});
        public static readonly IReadOnlyList<string> InductorKeys=Array.AsReadOnly(new[] {"position","turns","coreArea","effectivePath","fixedAirGap","relativePermeability","stroke","wireDiameter","conductorDiameter","conductorResistivity","additionalLeadLength","windingRadius","windingLength"});
        private readonly IReadOnlyDictionary<string,ParameterSpec> _parameters;
        public MechanicalTuningKind Law { get; }
        public ElementKind Kind => Law==MechanicalTuningKind.AnnularSectorCapacitor?ElementKind.Capacitor:ElementKind.Inductor;
        public IEnumerable<ParameterSpec> Parameters => _parameters.Values;
        public IReadOnlyList<string> Keys => Law==MechanicalTuningKind.AnnularSectorCapacitor?CapacitorKeys:InductorKeys;
        public ParameterSpec this[string key] => _parameters[key];
        public double Position => this["position"].Typ;
        public double RotorAngleRadians => Math.PI*Position;
        public double InsertionMetres => Law==MechanicalTuningKind.InsertedCoreInductor?this["stroke"].Typ*Position:0;
        public MechanicalTuningModel(MechanicalTuningKind law,IDictionary<string,ParameterSpec> parameters)
        {
            if(!Enum.IsDefined(typeof(MechanicalTuningKind),law)) throw new ArgumentException("Unknown explicit mechanical tuning law.");
            Law=law;
            if(parameters==null||parameters.Count!=Keys.Count) throw new ArgumentException("Every geometry coefficient and static position is required; no inferred mechanical fit.");
            var copy=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in Keys)
            {
                if(!parameters.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)
                    ||!double.IsFinite(p.Typ)||p.Min!=p.Typ||p.Max!=p.Typ)
                    throw new ArgumentException("Tuning inputs must be exact finite attributed settings in the declared SI units: "+key);
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new ArgumentException("Tuning setting is outside its attributed value interval: "+key);
                copy.Add(key,p);
            }
            _parameters=new ReadOnlyDictionary<string,ParameterSpec>(copy);
            if(Position<0||Position>1) throw new ArgumentException("Static tuning position must lie within 0 .. 1; no clamping or overtravel extrapolation.");
            if(law==MechanicalTuningKind.AnnularSectorCapacitor)
            {
                Positive("outerRadius",1e-5,.1); Positive("hubRadius",1e-6,.1);
                Positive("plateGap",1e-7,.01); Positive("plateThickness",1e-6,.01);
                Positive("relativePermittivity",1,1e4); Positive("activeGaps",1,128);
                Positive("strayCapacitance",1e-18,1e-6);
                if(this["hubRadius"].Typ>=this["outerRadius"].Typ||this["activeGaps"].Typ!=Math.Truncate(this["activeGaps"].Typ))
                    throw new ArgumentException("Sector geometry needs hub radius below outer radius and an integer active gap count.");
            }
            else
            {
                Positive("turns",1,128); Positive("coreArea",1e-10,.01);
                Positive("effectivePath",1e-5,10); Positive("fixedAirGap",1e-8,1);
                Positive("relativePermeability",1,1e5); Positive("stroke",1e-6,.5); Positive("wireDiameter",1e-6,.01); Positive("conductorDiameter",1e-7,.01);
                Positive("conductorResistivity",1e-10,1e-4); Positive("additionalLeadLength",1e-6,1); Positive("windingRadius",1e-5,.1); Positive("windingLength",1e-5,.5);
                if(this["conductorDiameter"].Typ>this["wireDiameter"].Typ) throw new ArgumentException("Bare conductor diameter cannot exceed insulated outside diameter.");
                if(this["turns"].Typ!=Math.Truncate(this["turns"].Typ)||this["stroke"].Typ>this["effectivePath"].Typ||this["effectivePath"].Typ<this["windingLength"].Typ)
                    throw new ArgumentException("Inserted-core geometry requires integer turns, stroke no longer than the effective path, and an effective path at least as long as the axial winding span.");
            }
            foreach(double position in new[] {0.0,Position,1.0})
            {
                double value=ValueAt(position);
                if(!double.IsFinite(value)||value<=0||value>1e6) throw new ArgumentException("Mechanical geometry produces unsupported nonpositive/nonfinite C or L.");
            }
        }
        private void Positive(string key,double minimum,double maximum)
        {
            double v=this[key].Typ;
            if(v<minimum||v>maximum) throw new ArgumentException("Mechanical geometry setting exceeds bounded support: "+key);
        }
        public static string Unit(string key)
        {
            return key switch
            {
                "position" or "relativePermittivity" or "relativePermeability" or "activeGaps" or "turns"=>"1",
                "coreArea"=>"m2",
                "conductorResistivity"=>"ohm m",
                "strayCapacitance"=>"F",
                "outerRadius" or "hubRadius" or "plateGap" or "plateThickness" or "effectivePath" or "fixedAirGap" or "stroke" or "wireDiameter" or "conductorDiameter" or "additionalLeadLength" or "windingRadius" or "windingLength"=>"m",
                _=>throw new ArgumentException("Unknown mechanical tuning parameter: "+key)
            };
        }
        private static void CheckPosition(double position)
        {
            if(!double.IsFinite(position)||position<0||position>1) throw new ArgumentException("Mechanical position is outside explicit travel 0 .. 1.");
        }
        public double ValueAt(double position)
        {
            CheckPosition(position);
            if(Law==MechanicalTuningKind.AnnularSectorCapacitor)
            {
                double area=.5*(Square(this["outerRadius"].Typ)-Square(this["hubRadius"].Typ))*Math.PI*(1-position);
                return this["strayCapacitance"].Typ+this["activeGaps"].Typ*VacuumPermittivity*this["relativePermittivity"].Typ*area/this["plateGap"].Typ;
            }
            double inserted=this["stroke"].Typ*position;
            double reducedLength=this["effectivePath"].Typ-inserted+inserted/this["relativePermeability"].Typ+this["fixedAirGap"].Typ;
            return Square(this["turns"].Typ)*VacuumPermeability*this["coreArea"].Typ/reducedLength;
        }
        public double DerivativePerPhysicalTravel(double position)
        {
            CheckPosition(position);
            if(Law==MechanicalTuningKind.AnnularSectorCapacitor)
                return -.5*this["activeGaps"].Typ*VacuumPermittivity*this["relativePermittivity"].Typ*
                    (Square(this["outerRadius"].Typ)-Square(this["hubRadius"].Typ))/this["plateGap"].Typ;
            double inserted=this["stroke"].Typ*position;
            double path=this["effectivePath"].Typ-inserted+inserted/this["relativePermeability"].Typ+this["fixedAirGap"].Typ;
            return Square(this["turns"].Typ)*VacuumPermeability*this["coreArea"].Typ*(1-1/this["relativePermeability"].Typ)/Square(path);
        }
        private static double Square(double value) { return value*value; }
        public ParameterSpec Primary()
        {
            return ParameterSpec.Exact(Kind==ElementKind.Capacitor?"C":"L",Kind==ElementKind.Capacitor?"F":"H",ValueAt(Position),
                new Provenance(SourceKind.UserDefined,"Computed static "+Law+" geometry setting; not measured, calibrated or a manufacturer tolerance",
                    "All input geometry/material attribution is retained separately. Fixed constants epsilon0=8.8541878128e-12 F/m and mu0=1.25663706212e-6 H/m are numerical reference approximations."));
        }
        public void ValidatePrimary(ParameterSpec primary)
        {
            double expected=ValueAt(Position);
            string expectedName=Kind==ElementKind.Capacitor?"C":"L";
            if(primary!=null&&primary.Validity!=null&&!primary.Validity.Contains(primary.Typ))
                throw new ArgumentException("Computed mechanical primary lies outside its separately declared value validity.");
            if(primary==null||primary.Name!=expectedName||primary.Unit!=(Kind==ElementKind.Capacitor?"F":"H")||primary.Min!=expected||primary.Typ!=expected||primary.Max!=expected)
                throw new ArgumentException("Mechanical tuning owns the exact static primary. Edit geometry/position, not an unrelated nominal C/L or independent tolerance range.");
        }
        public MechanicalTuningModel AtPosition(double position,Provenance provenance)
        {
            CheckPosition(position);
            var copy=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in Keys) copy.Add(key,key=="position"?ParameterSpec.Exact(key,"1",position,provenance):this[key]);
            return new MechanicalTuningModel(Law,copy);
        }
        public void ValidatePackage(PartFootprint footprint)
        {
            if(footprint==null) throw new ArgumentNullException(nameof(footprint));
            if(Law==MechanicalTuningKind.AnnularSectorCapacitor)
            {
                bool air=footprint.Style==FootprintStyle.AirVariable;
                if(!air&&footprint.Style!=FootprintStyle.CeramicTrimmer) throw new ArgumentException("Sector tuning needs a supported air-variable or ceramic-trimmer package.");
                double radial=air?Math.Min(footprint.BodyLengthM,footprint.BodyHeightM):Math.Min(footprint.BodyLengthM,footprint.BodyWidthM);
                double axial=air?footprint.BodyWidthM:footprint.BodyHeightM*.35;
                double stack=(this["activeGaps"].Typ+1)*this["plateThickness"].Typ+this["activeGaps"].Typ*this["plateGap"].Typ;
                if(this["outerRadius"].Typ*2>radial*.9||stack>axial*.9)
                    throw new ArgumentException("Sector plates/gaps exceed the declared body envelope. Mechanical geometry is not silently rescaled.");
                if(air&&this["relativePermittivity"].Typ!=1) throw new ArgumentException("Air-variable profile requires explicit relative permittivity 1; select a dielectric trimmer for another material.");
            }
            else if(footprint.Style!=FootprintStyle.Bobbin||2*Math.Sqrt(this["coreArea"].Typ/Math.PI)>Math.Min(footprint.BodyWidthM,footprint.BodyLengthM)*.5
                ||this["stroke"].Typ>footprint.BodyHeightM*.35||this["wireDiameter"].Typ>this["windingLength"].Typ*.8/this["turns"].Typ
                ||this["windingLength"].Typ>footprint.BodyHeightM*.4||this["stroke"].Typ>this["windingLength"].Typ
                ||this["windingRadius"].Typ+this["wireDiameter"].Typ*.5>Math.Min(footprint.BodyWidthM,footprint.BodyLengthM)*.45
                ||1.25*Math.Sqrt(this["coreArea"].Typ/Math.PI)+this["wireDiameter"].Typ*.5>=this["windingRadius"].Typ)
                throw new ArgumentException("Inserted core needs a bobbin with enough bore/stroke; magnetic path length is an effective flux path, not an outer body dimension.");
            if(Law==MechanicalTuningKind.InsertedCoreInductor&&this["additionalLeadLength"].Typ<MinimumInternalLeadLength(footprint))
                throw new ArgumentException("Additional conductor length is shorter than the internal winding-to-package-exit paths. Terminations cannot be electrically shorter than their rendered path.");
        }
        public void ValidateDefinition(string definition)
        {
            if(!Supports(definition)||(definition=="inductor.variable.slug.educational")!=(Law==MechanicalTuningKind.InsertedCoreInductor))
                throw new ArgumentException("Mechanical law is incompatible with the physical component definition; no renderer/family substitution.");
        }
        public static bool Supports(string definition)
        {
            return definition=="capacitor.variable.air.educational"||definition=="capacitor.trimmer.ceramic.educational"||definition=="inductor.variable.slug.educational";
        }
        public static MechanicalTuningModel Educational(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("No mechanical tuning law is inferred from this technology label.");
            bool coil=definition=="inductor.variable.slug.educational",air=definition=="capacitor.variable.air.educational";
            var keys=coil?InductorKeys:CapacitorKeys;
            double[] values=coil?new[] {.5,60,Math.PI*.0018*.0018,.006,.0005,80,.003,.00005,.00004,1.758e-8,.015,.00272,.0042}:
                air?new[] {1.0/3,.005,.001,.0001,.00015,1,24,5e-12}:new[] {1.0/3,.0025,.0006,.0003,.0001,60,1,2e-12};
            var provenance=new Provenance(SourceKind.Estimated,"Explicit educational mechanical geometry/material inputs for "+definition+"; not a manufacturer drawing, measured tuning curve or effective permeability fit",null,100);
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            for(int i=0;i<keys.Count;i++) parameters.Add(keys[i],ParameterSpec.Exact(keys[i],Unit(keys[i]),values[i],provenance));
            return new MechanicalTuningModel(coil?MechanicalTuningKind.InsertedCoreInductor:MechanicalTuningKind.AnnularSectorCapacitor,parameters);
        }
        public string Describe()
        {
            var text=new StringBuilder("STATIC MECHANICAL TUNING · EXPLICIT APPROXIMATE FIELD GEOMETRY\n");
            text.AppendLine(Law.ToString());
            foreach(var p in Parameters) text.Append(p.Name).Append(" = ").Append(p.Typ.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').Append(p.Unit).Append(" · ").AppendLine(p.Provenance.Reference);
            text.Append("Computed primary ").Append(Primary().Typ.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').AppendLine(Primary().Unit);
            text.AppendLine(Law==MechanicalTuningKind.AnnularSectorCapacitor?
                "C = Cstray + Ngaps epsilon0 epsilonR (R²-r²) (pi-angle)/(2 gap), angle=pi*position. Interleaved annular semicircle plates; uniform dielectric and field, no fringing or shaft-dependent stray fit. Both electrodes occupy distinct physical layers; the shaft is not a third electrical pin.":
                "L = N² mu0 A / (path - insertion + insertion/muR + fixedGap), insertion=stroke*position. One uniform series-reluctance path with constant area and effective permeability; not a 3-D open-rod field solution. Fringing, leakage redistribution and position-dependent saturation are not inferred.");
            if(Law==MechanicalTuningKind.InsertedCoreInductor) text.AppendLine(DescribeConductor());
            text.AppendLine("Inserted-core winding DCR at the 25 C reference is computed from the actual configured helical centreline length plus explicit additional lead length, bare conductor area and explicit conductor resistivity. Insulated outside diameter determines packing, not electrical metal area. No skin/proximity effect, thermal drift or self-heating is inferred. Sector metal thickness controls stack fit; dielectric gap is surface to surface. Other parasitic branches remain separately attributed equivalents.");
            text.AppendLine("Geometry changes are static reconfiguration and reset the electrical run. No time-varying C/L stamp, motional current, shaft inertia, friction, backlash, mechanical work history or driven actuator is claimed. Electrical nonlinear storage/ambient laws, when present, remain separate explicit approximations. Input settings are deterministic, not zero-uncertainty manufacturer ratings.");
            return text.ToString();
        }
    }
}
