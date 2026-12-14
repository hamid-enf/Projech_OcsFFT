using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum PotentiometerTaper { Linear, Logarithmic, ReverseLogarithmic }
    public sealed class PotentiometerRule
    {
        public string Key { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public string Meaning { get; }
        internal PotentiometerRule(string key,string unit,double minimum,double maximum,string meaning)
        {
            Key=key;
            Unit=unit;
            Minimum=minimum;
            Maximum=maximum;
            Meaning=meaning;
        }
        internal void Require(ParameterSpec value)
        {
            if(value==null||value.Name!=Key||value.Unit!=Unit||!value.IsExact||!double.IsFinite(value.Typ)||value.Typ<Minimum||value.Typ>Maximum
                ||value.FrequencyValidity!=null||value.Validity!=null&&!value.Validity.Contains(value.Typ)||string.IsNullOrWhiteSpace(value.Provenance?.Reference))
                throw new ArgumentException("Exact bounded attributed potentiometer input required: "+Key);
        }
    }
    public sealed class PotentiometerModel
    {
        private readonly Dictionary<string,ParameterSpec> _parameters;
        public string Id { get; }
        public PotentiometerTaper Taper { get; }
        public double Position => Value("position");
        public IEnumerable<ParameterSpec> Parameters => Rules.Select(r=>Parameter(r.Key));
        public static IReadOnlyList<PotentiometerRule> Rules { get; }=Array.AsReadOnly(new[] {
            new PotentiometerRule("trackResistance","ohm",1,1e9,"End-to-end active resistive track at reference temperature"),
            new PotentiometerRule("position","1",0,1,"Prescribed mechanical fraction from B toward A, not output voltage fraction under load"),
            new PotentiometerRule("endResistance","ohm",1e-4,1e6,"Each nonzero track-end termination resistance, excluding wiper contact"),
            new PotentiometerRule("wiperResistance","ohm",1e-4,1e6,"Separate sliding contact resistance between internal tap and external W"),
            new PotentiometerRule("taperDecades","1",.01,6,"Log-law shape in decades; independent of total resistance"),
            new PotentiometerRule("trackAlpha","1/K",-.01,.01,"Imposed linear track temperature coefficient"),
            new PotentiometerRule("referenceCelsius","degC",-100,300,"Reference temperature for electrical resistance"),
            new PotentiometerRule("ambientCelsius","degC",-80,250,"Imposed isothermal track temperature, not a thermal solve"),
            new PotentiometerRule("maximumTrackWatts","W",1e-6,100,"Explicit whole-track validity boundary; not a certified rating"),
            new PotentiometerRule("maximumWiperAmps","A",1e-9,10,"Explicit absolute wiper-current validity boundary"),
            new PotentiometerRule("maximumTerminalVolts","V",.001,10000,"Explicit terminal-pair voltage validity boundary")
        });
        public PotentiometerModel(string id,PotentiometerTaper taper,IEnumerable<ParameterSpec> parameters)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||id.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='.'&&c!='-'&&c!='_'))
                throw new ArgumentException("Explicit bounded potentiometer model ID required.");
            if(!Enum.IsDefined(typeof(PotentiometerTaper),taper)) throw new ArgumentException("Unknown track taper.");
            var list=parameters?.ToList()??throw new ArgumentNullException(nameof(parameters));
            if(list.Count!=Rules.Count||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=list.Count)
                throw new ArgumentException("Complete distinct potentiometer electrical parameter set required.");
            _parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in Rules)
            {
                var parameter=list.SingleOrDefault(p=>p.Name==rule.Key);
                rule.Require(parameter);
                _parameters.Add(rule.Key,Copy(parameter));
            }
            Id=id;
            Taper=taper;
            if(TemperatureFactor<=0) throw new ArgumentException("Imposed track temperature produces nonpositive resistance.");
            if(UpperOhms>1e12||LowerOhms>1e12) throw new ArgumentException("Temperature-adjusted track exceeds bounded solver resistance.");
        }
        private double TemperatureFactor => 1+Value("trackAlpha")*(Value("ambientCelsius")-Value("referenceCelsius"));
        public double EffectiveTrackOhms => Value("trackResistance")*TemperatureFactor;
        public double Fraction => FractionAt(Position);
        public double UpperOhms => Value("endResistance")+EffectiveTrackOhms*(1-Fraction);
        public double LowerOhms => Value("endResistance")+EffectiveTrackOhms*Fraction;
        public double ContactOhms => Value("wiperResistance");
        public double Value(string key) => _parameters.TryGetValue(key,out var parameter)?parameter.Typ:throw new ArgumentException("Unknown potentiometer coefficient: "+key);
        public ParameterSpec Parameter(string key) => Copy(_parameters.TryGetValue(key,out var parameter)?parameter:throw new ArgumentException("Unknown potentiometer coefficient."));
        private static ParameterSpec Copy(ParameterSpec parameter)
        {
            var copy=ParameterSpec.Exact(parameter.Name,parameter.Unit,parameter.Typ,parameter.Provenance);
            if(parameter.Validity!=null) copy.ValidWithin(parameter.Validity.Min,parameter.Validity.Max);
            return copy;
        }
        public double FractionAt(double position)
        {
            if(!double.IsFinite(position)||position<0||position>1) throw new ArgumentException("Mechanical position must lie in [0,1].");
            if(position==0||position==1||Taper==PotentiometerTaper.Linear) return position;
            double exponent=Value("taperDecades")*Math.Log(10);
            double numerator=Math.Exp(exponent*(Taper==PotentiometerTaper.ReverseLogarithmic?1-position:position))-1;
            double fraction=numerator/(Math.Exp(exponent)-1);
            return Taper==PotentiometerTaper.ReverseLogarithmic?1-fraction:fraction;
        }
        public double FractionDerivativeAt(double position)
        {
            FractionAt(position);
            if(Taper==PotentiometerTaper.Linear) return 1;
            double exponent=Value("taperDecades")*Math.Log(10);
            return exponent*Math.Exp(exponent*(Taper==PotentiometerTaper.ReverseLogarithmic?1-position:position))/(Math.Exp(exponent)-1);
        }
        public PotentiometerModel With(string key,double value,Provenance provenance)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Unknown track input.");
            return new PotentiometerModel(Id,Taper,Parameters.Where(p=>p.Name!=key).Concat(new[] {ParameterSpec.Exact(key,rule.Unit,value,provenance)}));
        }
        public PotentiometerModel At(double position)
        {
            return With("position",position,new Provenance(SourceKind.UserDefined,"Explicit prescribed static shaft/slider position; no mechanical force or wear solve"));
        }
        public ParameterSpec Primary()
        {
            return ParameterSpec.Exact("R","ohm",Value("trackResistance"),Parameter("trackResistance").Provenance);
        }
        public void RequirePrimary(ParameterSpec primary)
        {
            if(primary==null||primary.Name!="R"||primary.Unit!="ohm"||!primary.IsExact||primary.Typ!=Value("trackResistance"))
                throw new ArgumentException("Potentiometer primary must retain the exact whole active track resistance; it is not a replacement two-pin resistor.");
        }
        public string Describe()
        {
            var text=new StringBuilder("THREE-TERMINAL POTENTIOMETER — EXPLICIT TRACK AND CONTACT\n");
            text.Append(Id).Append("; taper ").Append(Taper).Append("; prescribed position ").Append(N(Position)).Append("; electrical track fraction ").Append(N(Fraction)).AppendLine();
            text.Append("A-to-tap ").Append(N(UpperOhms)).Append(" ohm; tap-to-B ").Append(N(LowerOhms)).Append(" ohm; tap-to-W contact ").Append(N(ContactOhms)).AppendLine(" ohm");
            text.AppendLine("W is a separate terminal. No automatic W/B strap, rheostat tie or terminal reference is invented. Loaded output follows the actual connected network, not the position label.");
            text.AppendLine("Temperature is imposed. Positive end/contact resistances prevent endpoint singularities. Explicit voltage, current and power boundaries are educational assumptions, not manufacturer qualification. No contact noise, wear, bounce, thermal feedback or moving-contact charge model.");
            foreach(var rule in Rules) text.Append(rule.Key).Append('=').Append(N(Value(rule.Key))).Append(' ').Append(rule.Unit).Append("; ").AppendLine(Parameter(rule.Key).Provenance.ToString());
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        public static bool Supports(string id)
        {
            return id=="potentiometer.rotary.educational"||id=="potentiometer.slide.educational"||id=="potentiometer.trimmer.educational";
        }
        public static PotentiometerModel Educational(string id)
        {
            if(!Supports(id)) throw new ArgumentException("Unknown analog potentiometer definition.");
            var values=new Dictionary<string,double> {
                {"trackResistance",10000},{"position",.5},{"endResistance",1},{"wiperResistance",20},{"taperDecades",2},
                {"trackAlpha",.0001},{"referenceCelsius",25},{"ambientCelsius",25},{"maximumTrackWatts",.1},{"maximumWiperAmps",.01},{"maximumTerminalVolts",30}
            };
            var source=new Provenance(SourceKind.UserDefined,"Educational independent track/contact assumptions; no manufacturer ordering code or rating");
            return new PotentiometerModel(id+".model",PotentiometerTaper.Linear,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,values[r.Key],source)));
        }
    }
}
