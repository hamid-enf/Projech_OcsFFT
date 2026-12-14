using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum TransformerBodyStyle { LaminatedShell, FerriteBobbin, Toroid }
    public sealed class TransformerCoefficientRule
    {
        public string Key { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public string Meaning { get; }
        internal TransformerCoefficientRule(string key,string unit,double min,double max,string meaning)
        {
            Key=key;
            Unit=unit;
            Minimum=min;
            Maximum=max;
            Meaning=meaning;
        }
        internal void Validate(ParameterSpec value)
        {
            if(value==null||value.Name!=Key||value.Unit!=Unit||!value.IsExact||!double.IsFinite(value.Typ)||value.Typ<Minimum||value.Typ>Maximum
                ||value.Validity!=null&&!value.Validity.Contains(value.Typ)||value.FrequencyValidity!=null
                ||string.IsNullOrWhiteSpace(value.Provenance?.Reference)) throw new ArgumentException("Exact attributed transformer input in SI required: "+Key);
        }
    }
    public sealed class TransformerConstruction
    {
        private readonly Dictionary<string,ParameterSpec> _parameters;
        public string Id { get; }
        public TransformerBodyStyle Style { get; }
        public int WindingCount { get; }
        public IEnumerable<ParameterSpec> Parameters => Rules(WindingCount).Select(r=>Parameter(r.Key));
        public TransformerConstruction(string id,TransformerBodyStyle style,int windingCount,IEnumerable<ParameterSpec> parameters)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||id.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='.'&&c!='-'&&c!='_'))
                throw new ArgumentException("Bounded explicit transformer construction ID required.");
            if(!Enum.IsDefined(typeof(TransformerBodyStyle),style)||windingCount<2||windingCount>3)
                throw new ArgumentException("Transformer requires a supported body and two/three independent windings.");
            var list=parameters?.ToList()??throw new ArgumentNullException(nameof(parameters));
            var rules=Rules(windingCount);
            if(list.Count!=rules.Count||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct().Count()!=list.Count)
                throw new ArgumentException("Complete distinct transformer construction inputs required.");
            _parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in rules)
            {
                var parameter=list.SingleOrDefault(p=>p.Name==rule.Key);
                rule.Validate(parameter);
                _parameters.Add(rule.Key,Copy(parameter));
            }
            Id=id;
            Style=style;
            WindingCount=windingCount;
            if(Value("coreArea")>Value("bodyLength")*Value("bodyWidth")) throw new ArgumentException("Effective core area exceeds external body cross-section.");
            if(Value("coreGap")>=Value("magneticPath")) throw new ArgumentException("Core gap must be shorter than the explicit magnetic path.");
            if(Value("limbWidth")>=Math.Min(Value("bodyLength"),Value("bodyHeight"))*.4)
                throw new ArgumentException("Core limb consumes the drawing window; no display-only rescaling.");
            if(Value("windingRadius")>Math.Min(Value("bodyWidth"),Value("bodyHeight"))*.45)
                throw new ArgumentException("Winding radius does not fit the independent package envelope.");
            for(int i=0;i<windingCount;i++)
            {
                double turns=Value(Key(i,"turns"));
                if(turns!=Math.Truncate(turns)) throw new ArgumentException("Turn counts must be explicit positive integers.");
                double sign=Value(Key(i,"dot"));
                if(sign!=1&&sign!=-1) throw new ArgumentException("Each winding dot sign is explicitly +1 or -1.");
                if(Value(Key(i,"meanTurnLength"))<2*Math.PI*Value("windingRadius")*.5)
                    throw new ArgumentException("Mean turn length is inconsistent with the declared winding radius.");
                Resistance(i);
            }
            if(Value(Key(0,"dot"))!=1) throw new ArgumentException("Primary dot defines the reference sign and must be +1.");
            Primary();
        }
        private static TransformerCoefficientRule Rule(string key,string unit,double min,double max,string meaning)
        {
            return new TransformerCoefficientRule(key,unit,min,max,meaning);
        }
        public static IReadOnlyList<TransformerCoefficientRule> Rules(int windingCount)
        {
            if(windingCount<2||windingCount>3) throw new ArgumentException("Two or three winding coefficient inventory required.");
            var rules=new List<TransformerCoefficientRule> {
                Rule("bodyLength","m",.004,.3,"Independent external body length"),
                Rule("bodyWidth","m",.003,.3,"Independent external body width"),
                Rule("bodyHeight","m",.003,.3,"Independent external body height"),
                Rule("limbWidth","m",.0002,.05,"Rendered core limb/yoke thickness, not an inferred magnetic area"),
                Rule("windingRadius","m",.0005,.05,"Independent winding-envelope radius"),
                Rule("leadDiameter","m",.0001,.003,"External package terminal diameter; not winding conductor diameter"),
                Rule("coreArea","m2",1e-7,.01,"Effective magnetic cross-section, not inferred from display bounding box"),
                Rule("magneticPath","m",.005,2,"Effective core-material magnetic path; air-gap length is additional"),
                Rule("relativePermeability","1",1,1e5,"Explicit constant relative core permeability, not a manufacturer B-H curve"),
                Rule("coreGap","m",0,.05,"Lumped series air-gap reluctance approximation"),
                Rule("coupling","1",.0001,.9999,"Shared rank-one fraction; remaining self inductance is positive leakage"),
                Rule("coreLossResistance","ohm",1,1e12,"Explicit primary terminal shunt loss approximation, not hysteresis energy"),
                Rule("interwindingCapacitance","F",0,1e-5,"Each primary-dot to secondary-dot capacitance; explicit common-mode path"),
                Rule("copperResistivity","ohm*m",1e-9,1e-5,"Conductor resistivity at explicit reference temperature"),
                Rule("copperAlpha","1/K",0,.02,"Linear copper resistivity coefficient"),
                Rule("referenceCelsius","degC",-100,200,"Reference for conductor resistivity"),
                Rule("windingCelsius","degC",-100,250,"Imposed winding temperature, not a solved thermal state"),
                Rule("maximumAbsFluxDensity","T",.001,3,"Declared linear-model validity boundary, not simulated saturation or a safety rating")
            };
            for(int i=0;i<windingCount;i++)
            {
                rules.Add(Rule(Key(i,"turns"),"1",1,100000,"Actual integer turns for winding "+(i+1)));
                rules.Add(Rule(Key(i,"wireDiameter"),"m",1e-5,.01,"Bare circular conductor diameter, winding "+(i+1)));
                rules.Add(Rule(Key(i,"meanTurnLength"),"m",.002,2,"Explicit mean conductor length per turn, winding "+(i+1)));
                rules.Add(Rule(Key(i,"dot"),"1",-1,1,"Independent dot-to-end orientation, winding "+(i+1)));
                rules.Add(Rule(Key(i,"selfCapacitance"),"F",0,1e-4,"Explicit terminal shunt C, winding "+(i+1)));
            }
            return rules.AsReadOnly();
        }
        public static string Key(int winding,string suffix) => "w"+(winding+1)+"."+suffix;
        public double Value(string key) => _parameters.TryGetValue(key,out var p)?p.Typ:throw new ArgumentException("Unknown transformer input: "+key);
        public ParameterSpec Parameter(string key) => Copy(_parameters[key]);
        private static ParameterSpec Copy(ParameterSpec source)
        {
            var result=ParameterSpec.Exact(source.Name,source.Unit,source.Typ,source.Provenance);
            if(source.Validity!=null) result.ValidWithin(source.Validity.Min,source.Validity.Max);
            return result;
        }
        public TransformerConstruction With(string key,double value,Provenance provenance)
        {
            var rule=Rules(WindingCount).SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Unknown transformer coefficient.");
            return new TransformerConstruction(Id,Style,WindingCount,Parameters.Where(p=>p.Name!=key).Concat(new[] {ParameterSpec.Exact(key,rule.Unit,value,provenance)}));
        }
        public double Ratio(int winding)
        {
            if(winding<0||winding>=WindingCount) throw new ArgumentOutOfRangeException(nameof(winding));
            return Value(Key(winding,"turns"))/Value(Key(0,"turns"));
        }
        public int Dot(int winding) { Ratio(winding); return (int)Value(Key(winding,"dot")); }
        public ParameterSpec Resistance(int winding)
        {
            Ratio(winding);
            double diameter=Value(Key(winding,"wireDiameter"));
            double factor=1+Value("copperAlpha")*(Value("windingCelsius")-Value("referenceCelsius"));
            if(factor<=0) throw new ArgumentException("Temperature law produced nonpositive conductor resistivity.");
            double resistance=Value("copperResistivity")*factor*Value(Key(winding,"turns"))*Value(Key(winding,"meanTurnLength"))/(Math.PI*diameter*diameter*.25);
            if(!double.IsFinite(resistance)||resistance<1e-6||resistance>1e6) throw new ArgumentException("Derived winding DCR exceeds solver bounds.");
            return ParameterSpec.Exact("Rw","ohm",resistance,new Provenance(SourceKind.UserDefined,"Derived explicit circular-wire rho(T)*N*meanTurnLength/area; construction "+Id));
        }
        public ParameterSpec Primary()
        {
            double reluctance=(Value("magneticPath")/Value("relativePermeability")+Value("coreGap"))/(4e-7*Math.PI*Value("coreArea"));
            double turns=Value(Key(0,"turns"));
            double inductance=turns*turns/(reluctance*Value("coupling"));
            if(!double.IsFinite(inductance)||inductance<=0||inductance>1e6) throw new ArgumentException("Derived transformer self inductance exceeds solver bounds.");
            return ParameterSpec.Exact("L","H",inductance,new Provenance(SourceKind.UserDefined,"Explicit Lself=(N^2/Rm)/k with separate positive leakage; construction "+Id));
        }
        public double CoreFluxDensity(double primary,IReadOnlyList<double> current)
        {
            if(current==null||current.Count!=WindingCount||current.Any(x=>!double.IsFinite(x))) throw new ArgumentException("Complete finite winding currents required.");
            double drive=0;
            for(int i=0;i<WindingCount;i++) drive+=Dot(i)*Ratio(i)*current[i];
            double flux=Value("coupling")*primary*drive/Value(Key(0,"turns"));
            double density=flux/Value("coreArea");
            if(!double.IsFinite(density)) throw new ArgumentException("Core flux-density arithmetic overflow.");
            return density;
        }
        public void RequireLinearState(double primary,IReadOnlyList<double> currents)
        {
            if(Math.Abs(CoreFluxDensity(primary,currents))>Value("maximumAbsFluxDensity"))
                throw new InvalidOperationException("Transformer leaves declared linear B range; nonlinear saturation is not implemented and no clipped waveform is fabricated.");
        }
        public string Describe()
        {
            var text=new StringBuilder("EXPLICIT TRANSFORMER CONSTRUCTION · "+Id+"\n");
            text.Append("Body ").Append(Style).Append("; reluctance-derived primary ").Append(Primary()).AppendLine();
            for(int i=0;i<WindingCount;i++)
                text.Append("Winding ").Append(i+1).Append(": turns ").Append(Value(Key(i,"turns"))).Append("; dot ").Append(Dot(i)).Append("; ratio ").Append(Ratio(i).ToString("G7",CultureInfo.InvariantCulture)).Append("; ").AppendLine(Resistance(i).ToString());
            text.AppendLine("Step-up/down follows driven/observed winding connection, not a permanent family label. Flyback describes a connected switching energy-transfer use, not a waveform supplied by this passive model.");
            text.AppendLine("Linear reversible shared flux plus leakage, explicit separate winding DCR, terminal shunt loss and capacitances. No B-H hysteresis, nonlinear saturation, skin/proximity loss, thermal feedback, mains isolation or manufacturer qualification.");
            return text.ToString();
        }
    }
}
