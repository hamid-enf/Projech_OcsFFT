using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class RelayCoefficient
    {
        public string Key { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public string Meaning { get; }
        public RelayCoefficient(string key,string unit,double minimum,double maximum,string meaning)
        {
            Key=key;
            Unit=unit;
            Minimum=minimum;
            Maximum=maximum;
            Meaning=meaning;
        }
    }
    public sealed class RelayConstruction
    {
        private readonly Dictionary<string,ParameterSpec> _parameters;
        public string Id { get; }
        public static IReadOnlyList<RelayCoefficient> Rules { get; }=Array.AsReadOnly(new[] {
            new RelayCoefficient("turns","1",1,100000,"Actual integer coil turns"),
            new RelayCoefficient("coreArea","m2",1e-8,.01,"Effective shared magnetic gap area"),
            new RelayCoefficient("corePath","m",.001,1,"Core-material magnetic path, excluding air gap"),
            new RelayCoefficient("relativePermeability","1",1,100000,"Constant linear core permeability; not a B-H curve"),
            new RelayCoefficient("restGap","m",1e-6,.05,"Rest air gap"),
            new RelayCoefficient("travel","m",1e-7,.04,"Closing armature travel toward the pole"),
            new RelayCoefficient("mass","kg",1e-7,1,"Effective translational armature mass"),
            new RelayCoefficient("spring","N/m",.001,1e7,"Return spring incremental stiffness"),
            new RelayCoefficient("preload","N",0,1000,"Return spring preload at rest"),
            new RelayCoefficient("damping","N.s/m",0,1000,"Viscous armature damping"),
            new RelayCoefficient("pickupFraction","1",.01,.99,"Close NO only above this travel fraction"),
            new RelayCoefficient("releaseFraction","1",0,.98,"Release NO below this fraction; explicit hysteresis"),
            new RelayCoefficient("coilResistance","ohm",.001,1e7,"Coil DCR at reference temperature"),
            new RelayCoefficient("copperAlpha","1/K",0,.01,"Imposed coil temperature coefficient"),
            new RelayCoefficient("referenceCelsius","degC",-80,200,"Coil DCR reference temperature"),
            new RelayCoefficient("coilCelsius","degC",-80,250,"Imposed coil temperature, not a thermal solve"),
            new RelayCoefficient("closedOhms","ohm",1e-5,1e4,"Finite closed contact resistance per throw"),
            new RelayCoefficient("openOhms","ohm",1e6,1e14,"Finite open contact leakage resistance"),
            new RelayCoefficient("maximumTesla","T",.001,5,"Linear-core absolute flux-density refusal boundary"),
            new RelayCoefficient("maximumCoilAmps","A",1e-6,100,"Coil-current refusal boundary"),
            new RelayCoefficient("maximumContactAmps","A",1e-6,100,"Assumed contact-current boundary, not a switching rating")
        });
        public RelayConstruction(string id,IEnumerable<ParameterSpec> parameters)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100) throw new ArgumentException("Explicit relay construction identity required.");
            var list=parameters?.ToList()??throw new ArgumentNullException(nameof(parameters));
            if(list.Count!=Rules.Count||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=list.Count)
                throw new ArgumentException("Complete distinct attributed relay construction inventory required.");
            _parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in Rules)
            {
                var parameter=list.SingleOrDefault(p=>p.Name==rule.Key);
                if(parameter==null||parameter.Unit!=rule.Unit||!parameter.IsExact||!double.IsFinite(parameter.Typ)||parameter.Typ<rule.Minimum||parameter.Typ>rule.Maximum
                    ||parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ)||parameter.FrequencyValidity!=null||string.IsNullOrWhiteSpace(parameter.Provenance?.Reference))
                    throw new ArgumentException("Bounded exact attributed relay coefficient required: "+rule.Key);
                _parameters.Add(rule.Key,Copy(parameter));
            }
            Id=id;
            if(Value("turns")!=Math.Truncate(Value("turns"))) throw new ArgumentException("Actual coil turns must be integral.");
            if(Value("travel")>=Value("restGap")) throw new ArgumentException("Armature must retain a positive air gap at the hard stop.");
            if(Value("releaseFraction")>=Value("pickupFraction")) throw new ArgumentException("Relay contact transfer needs an explicit nonzero hysteresis interval.");
            if(Value("openOhms")<1000*Value("closedOhms")) throw new ArgumentException("Contact leakage resistance must exceed closed contact R by at least 1000.");
            if(CoilOhms<=0) throw new ArgumentException("Coil imposed temperature produces nonpositive DCR.");
        }
        public IEnumerable<ParameterSpec> Parameters => Rules.Select(r=>Parameter(r.Key));
        private static ParameterSpec Copy(ParameterSpec p)
        {
            var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
            if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
            return copy;
        }
        public ParameterSpec Parameter(string key) => Copy(_parameters.TryGetValue(key,out var p)?p:throw new ArgumentException("Unknown relay coefficient."));
        public double Value(string key) => _parameters.TryGetValue(key,out var p)?p.Typ:throw new ArgumentException("Unknown relay coefficient.");
        public double CoilOhms => Value("coilResistance")*(1+Value("copperAlpha")*(Value("coilCelsius")-Value("referenceCelsius")));
        public double InductanceNumerator => Value("turns")*Value("turns")*4e-7*Math.PI*Value("coreArea");
        public double EffectiveGap(double position)
        {
            RequirePosition(position);
            return Value("restGap")-position+Value("corePath")/Value("relativePermeability");
        }
        public double Inductance(double position) => InductanceNumerator/EffectiveGap(position);
        public double Current(double linkage,double position)
        {
            if(!double.IsFinite(linkage)) throw new ArgumentException("Finite relay flux linkage required.");
            return linkage/Inductance(position);
        }
        public double MagneticEnergy(double linkage,double position) => .5*linkage*linkage/Inductance(position);
        public double Force(double linkage)
        {
            if(!double.IsFinite(linkage)) throw new ArgumentException("Finite relay linkage required.");
            return .5*linkage*linkage/InductanceNumerator;
        }
        public double SpringPotential(double position)
        {
            RequirePosition(position);
            return Value("preload")*position+.5*Value("spring")*position*position;
        }
        public double FluxDensity(double linkage) => linkage/(Value("turns")*Value("coreArea"));
        public void RequirePosition(double position)
        {
            if(!double.IsFinite(position)||position<0||position>Value("travel")) throw new ArgumentException("Relay armature lies outside its unilateral physical stops.");
        }
        public static RelayConstruction Educational()
        {
            var values=new Dictionary<string,double> {
                {"turns",700},{"coreArea",12e-6},{"corePath",.035},{"relativePermeability",1500},{"restGap",.0006},{"travel",.00045},
                {"mass",.001},{"spring",200},{"preload",.015},{"damping",.025},{"pickupFraction",.8},{"releaseFraction",.3},
                {"coilResistance",180},{"copperAlpha",.0039},{"referenceCelsius",25},{"coilCelsius",25},{"closedOhms",.08},{"openOhms",1e10},
                {"maximumTesla",1.5},{"maximumCoilAmps",.15},{"maximumContactAmps",2}
            };
            var source=new Provenance(SourceKind.UserDefined,"Educational linear reluctance, real armature mass/spring/damper and finite SPDT contacts; no manufacturer relay calibration or switching rating");
            return new RelayConstruction("relay.spdt.electromechanical.educational",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,values[r.Key],source)));
        }
        public string Describe()
        {
            var text=new StringBuilder(Id+"\nActual coil flux-linkage and armature position/velocity states. L(x)=mu0*N²*A/(restGap−x+corePath/mur); F=0.5*lambda²/(mu0*N²*A). Coil voltage includes motional inductance through the linkage state. Hard stops are unilateral and perfectly inelastic. Contact transfer follows the computed armature, not a prescribed operate delay.\n");
            text.AppendLine("No core saturation waveform, hysteresis, eddy loss, bounce, arc, welding, contact wear, calibrated operate/release specification, thermal feedback or safety isolation rating. Contact finite-R load circuit is galvanically separate from the coil circuit.");
            foreach(var rule in Rules) text.Append(rule.Key).Append('=').Append(Value(rule.Key)).Append(' ').Append(rule.Unit).Append("; ").AppendLine(Parameter(rule.Key).Provenance.ToString());
            return text.ToString();
        }
    }
}
