using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Homogeneous, reference-temperature electric-double-layer cell.
    /// Effective interfacial length/permittivity and accessible carbon area are
    /// supplied material inputs; no microscopic pore distribution is fabricated.</summary>
    public sealed class DoubleLayerCapacitorModel
    {
        public const double Epsilon0=8.8541878128e-12;
        public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[] {
            "turns","mandrelRadius","activeWidth","collectorThickness","carbonThickness","separatorThickness",
            "surfaceEnhancement","interfacialLength","relativePermittivity","ionicResistivity","tortuosity",
            "conductingFraction","metalResistivity","contactResistance","leakageConductancePerArea","maximumFrequency"});
        private readonly SortedDictionary<string,ParameterSpec> _inputs=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public string Definition { get; }
        public bool IsCoin => Definition=="capacitor.supercap.coin.educational";
        public int CellCount => Definition=="capacitor.supercap.module.educational"?2:1;
        public int Turns => (int)this["turns"].Typ;
        public ParameterSpec this[string key] => _inputs[key];
        public IEnumerable<ParameterSpec> Parameters => _inputs.Values;
        public double ElectrodePitch => this["collectorThickness"].Typ+2*this["carbonThickness"].Typ+this["separatorThickness"].Typ;
        public double Pitch => 2*ElectrodePitch;
        public double OutsideRadius => this["mandrelRadius"].Typ+(Turns+1)*Pitch;
        public double PositiveLength => SpiralLength(this["mandrelRadius"].Typ);
        public double NegativeLength => SpiralLength(this["mandrelRadius"].Typ+ElectrodePitch);
        public double PositiveArea => 2*PositiveLength*this["activeWidth"].Typ*this["surfaceEnhancement"].Typ;
        public double NegativeArea => 2*NegativeLength*this["activeWidth"].Typ*this["surfaceEnhancement"].Typ;
        public double ArealCapacitance => Epsilon0*this["relativePermittivity"].Typ/this["interfacialLength"].Typ;
        public double PositiveInterfaceFarads => PositiveArea*ArealCapacitance;
        public double NegativeInterfaceFarads => NegativeArea*ArealCapacitance;
        public double CellCapacitanceFarads => 1/(1/PositiveInterfaceFarads+1/NegativeInterfaceFarads);
        public double CapacitanceFarads => CellCapacitanceFarads/CellCount;
        public double GeometricTransportArea => (PositiveLength+NegativeLength)*this["activeWidth"].Typ;
        public double CellIonicResistance => this["ionicResistivity"].Typ*this["tortuosity"].Typ*this["separatorThickness"].Typ/
            (this["conductingFraction"].Typ*GeometricTransportArea);
        public double CellCollectorResistance => this["metalResistivity"].Typ*(PositiveLength+NegativeLength)/
            (3*this["collectorThickness"].Typ*this["activeWidth"].Typ);
        public double CellResistanceOhms => CellIonicResistance+CellCollectorResistance+this["contactResistance"].Typ;
        public double ResistanceOhms => CellCount*CellResistanceOhms;
        public double EffectiveLeakageArea => 1/(1/PositiveArea+1/NegativeArea);
        public double CellLeakageOhms => 1/(this["leakageConductancePerArea"].Typ*EffectiveLeakageArea);
        public double LeakageOhms => CellCount*CellLeakageOhms;
        public double RelaxationSeconds => CellCapacitanceFarads*CellLeakageOhms;
        public double UniformTransportCeilingHz => .01/(2*Math.PI*(CellIonicResistance+CellCollectorResistance)*CellCapacitanceFarads);
        public DoubleLayerCapacitorModel(string definition,IDictionary<string,ParameterSpec> inputs)
        {
            if(!Supports(definition)||inputs==null||inputs.Count!=Keys.Count) throw new ArgumentException("Supported double-layer identity and complete explicit inputs required.");
            Definition=definition;
            foreach(string key in Keys)
            {
                if(!inputs.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)||!double.IsFinite(p.Typ)||p.Min!=p.Typ||p.Max!=p.Typ
                    ||p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new ArgumentException("Exact finite attributed double-layer setting in SI required: "+key);
                _inputs.Add(key,p);
            }
            Bound("turns",2,128);
            if(Turns!=this["turns"].Typ) throw new ArgumentException("Double-layer foil inventory requires complete integer turns.");
            Bound("mandrelRadius",.0001,.05); Bound("activeWidth",.0002,.1);
            Bound("collectorThickness",1e-6,1e-4); Bound("carbonThickness",1e-6,2e-4);
            Bound("separatorThickness",1e-6,2e-4); Bound("surfaceEnhancement",1,1e5);
            Bound("interfacialLength",1e-10,1e-7); Bound("relativePermittivity",1,100);
            Bound("ionicResistivity",1e-5,1e4); Bound("tortuosity",1,100);
            Bound("conductingFraction",.001,.95); Bound("metalResistivity",1e-9,1e-5);
            Bound("contactResistance",0,100); Bound("leakageConductancePerArea",1e-12,1);
            Bound("maximumFrequency",1e-4,1e6);
            if(2*this["interfacialLength"].Typ*this["surfaceEnhancement"].Typ>this["carbonThickness"].Typ*.1)
                throw new ArgumentException("Interfacial volume consumes too much retained carbon coating; thin effective-layer approximation refused.");
            if(!double.IsFinite(CapacitanceFarads)||CapacitanceFarads<=0||!double.IsFinite(ResistanceOhms)||ResistanceOhms<=0||!double.IsFinite(LeakageOhms)||LeakageOhms<=0)
                throw new ArgumentException("Nonfinite/invalid double-layer storage or transport arithmetic.");
            if(this["maximumFrequency"].Typ>UniformTransportCeilingHz)
                throw new ArgumentException("Declared double-layer ceiling exceeds conservative uniform pore/collector RC budget; distributed pore dynamics are required.");
            Primary();
        }
        private void Bound(string key,double low,double high)
        {
            if(this[key].Typ<low||this[key].Typ>high) throw new ArgumentException("Double-layer input outside supported construction/material interval: "+key);
        }
        private double SpiralLength(double start)
        {
            double b=Pitch/(2*Math.PI),end=start+Pitch*Turns;
            return (Primitive(end,b)-Primitive(start,b))/(2*b);
        }
        private static double Primitive(double r,double b) => r*Math.Sqrt(r*r+b*b)+b*b*Math.Asinh(r/b);
        public static bool Supports(string definition)
        {
            return definition=="capacitor.supercap.coin.educational"||definition=="capacitor.supercap.cylindrical.educational"||definition=="capacitor.supercap.module.educational";
        }
        public static string Unit(string key)
        {
            switch(key)
            {
                case "turns": case "surfaceEnhancement": case "relativePermittivity": case "tortuosity": case "conductingFraction": return "1";
                case "ionicResistivity": case "metalResistivity": return "ohm m";
                case "contactResistance": return "ohm";
                case "leakageConductancePerArea": return "S/m2";
                case "maximumFrequency": return "Hz";
                case "mandrelRadius": case "activeWidth": case "collectorThickness": case "carbonThickness": case "separatorThickness": case "interfacialLength": return "m";
                default: throw new ArgumentException("Unknown double-layer setting: "+key);
            }
        }
        private ParameterSpec Derived(string name,string unit,double value)
        {
            var p=ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Computed reference double-layer aggregate from retained construction/material inputs; not manufacturer calibration"));
            double low=double.Epsilon,high=this["maximumFrequency"].Typ;
            foreach(var input in Parameters)
            {
                low=Math.Max(low,input.FrequencyValidity?.Min??double.Epsilon);
                high=Math.Min(high,input.FrequencyValidity?.Max??double.MaxValue);
            }
            if(!double.IsFinite(low)||!double.IsFinite(high)||low>=high) throw new ArgumentException("Double-layer material frequency intervals have no positive-width intersection.");
            return p.ValidWithinFrequency(low,high);
        }
        public ParameterSpec Primary() => Derived("C","F",CapacitanceFarads);
        public ParameterSpec Resistance() => Derived("seriesR","ohm",ResistanceOhms);
        public ParameterSpec Leakage() => Derived("parallelR","ohm",LeakageOhms);
        public void ValidatePrimary(ParameterSpec actual) => Require(actual,Primary());
        public void RequireResistance(ParameterSpec actual) => Require(actual,Resistance());
        public void RequireLeakage(ParameterSpec actual) => Require(actual,Leakage());
        private static void Require(ParameterSpec actual,ParameterSpec expected)
        {
            if(actual==null||actual.Name!=expected.Name||actual.Unit!=expected.Unit||actual.Min!=expected.Min||actual.Typ!=expected.Typ||actual.Max!=expected.Max
                ||actual.FrequencyValidity==null||actual.FrequencyValidity.Min!=expected.FrequencyValidity.Min||actual.FrequencyValidity.Max!=expected.FrequencyValidity.Max)
                throw new ArgumentException("Double-layer construction owns C/ESR/internal leakage and their frequency interval; independent overrides refused.");
        }
        public void ValidateDefinition(string definition)
        {
            if(definition!=Definition) throw new ArgumentException("Double-layer cell count/package identity cannot be silently remapped.");
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>0&&!Primary().FrequencyValidity.Contains(frequency)) throw new InvalidOperationException("Double-layer use exceeds retained transport/material interval.");
        }
        public void ValidatePackage(PartFootprint f)
        {
            if(f==null) throw new ArgumentNullException(nameof(f));
            var style=CellCount==2?FootprintStyle.SupercapModule:IsCoin?FootprintStyle.CoinCan:FootprintStyle.RadialCan;
            double diameterLimit=CellCount==2?Math.Min(f.BodyLengthM*.42,f.BodyWidthM*.8):Math.Min(f.BodyLengthM,f.BodyWidthM)*.8;
            if(f.Style!=style||2*OutsideRadius>diameterLimit||this["activeWidth"].Typ>f.BodyHeightM*.75)
                throw new ArgumentException("Retained double-layer cells do not fit their package/series-module spacing; no rescaling or fitted active area.");
        }
        public PassiveModel BindPassive(PassiveModel source,PartFootprint footprint)
        {
            if(source==null||source.Ideal||source.Kind!=ElementKind.Capacitor||source.Oxide!=null||source.Layered!=null||source.FilmRoll!=null||source.Tuning!=null||source.Winding!=null||source.Temperature!=null||source.NonlinearStorage!=null)
                throw new ArgumentException("Double-layer reference construction needs a linear nonideal capacitor without a different geometry/material owner.");
            source.DoubleLayer?.ValidateDefinition(Definition); ValidatePackage(footprint);
            var parameters=source.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            parameters["seriesR"]=Resistance(); parameters["parallelR"]=Leakage();
            return new PassiveModel(source.Kind,source.Technology,false,parameters,leakageAcrossPrimary:true,doubleLayer:this);
        }
        public DoubleLayerCapacitorModel With(string key,double value,Provenance provenance)
        {
            if(!_inputs.ContainsKey(key)) throw new ArgumentException("Unknown double-layer input.");
            var inputs=new Dictionary<string,ParameterSpec>(_inputs,StringComparer.Ordinal);
            inputs[key]=WoundInductorModel.Replacement(this[key],value,provenance);
            return new DoubleLayerCapacitorModel(Definition,inputs);
        }
        public static DoubleLayerCapacitorModel Educational(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("Unsupported double-layer identity.");
            bool coin=definition=="capacitor.supercap.coin.educational";
            var provenance=new Provenance(SourceKind.Estimated,"Explicit educational carbon/electrolyte double-layer construction; no manufacturer pore distribution, electrolyte window or lifetime qualification",null,100);
            double[] values={12,.0005,coin?.002:.008,10e-6,20e-6,20e-6,500,1e-9,8,.1,2,.4,2.82e-8,.02,1e-5,.01};
            var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            for(int i=0;i<Keys.Count;i++) inputs.Add(Keys[i],ParameterSpec.Exact(Keys[i],Unit(Keys[i]),values[i],provenance));
            return new DoubleLayerCapacitorModel(definition,inputs);
        }
        public string Describe()
        {
            var text=new StringBuilder("EFFECTIVE ELECTRIC DOUBLE LAYER — MATCHED REFERENCE CELLS\n");
            text.Append(Definition).Append("; series cells ").Append(CellCount).Append("; turns per collector ").Append(Turns).AppendLine();
            text.Append("Positive/negative accessible area per cell ").Append(N(PositiveArea)).Append(" / ").Append(N(NegativeArea)).AppendLine(" m2");
            text.Append("Interface C positive/negative ").Append(N(PositiveInterfaceFarads)).Append(" / ").Append(N(NegativeInterfaceFarads)).Append(" F; cell C ").Append(N(CellCapacitanceFarads)).Append(" F; aggregate C ").Append(N(CapacitanceFarads)).AppendLine(" F");
            text.Append("Per-cell ionic/collector/contact R ").Append(N(CellIonicResistance)).Append(" / ").Append(N(CellCollectorResistance)).Append(" / ").Append(N(this["contactResistance"].Typ)).Append(" ohm; aggregate ESR ").Append(N(ResistanceOhms)).AppendLine(" ohm");
            text.Append("Aggregate internal leakage R ").Append(N(LeakageOhms)).Append(" ohm; RC ceiling ").Append(N(UniformTransportCeilingHz)).Append(" Hz; declared ceiling ").Append(N(this["maximumFrequency"].Typ)).AppendLine(" Hz");
            text.AppendLine("Each accessible carbon/electrolyte interface has C=epsilon0*epsilonEffective*area/effectiveInterfacialLength. The two opposing interfaces are in series within each cell; matched cells are then in series in the module. Doubling matched cells halves terminal C and doubles ESR/leakage R; it does not double stored charge at the same terminal voltage.");
            text.AppendLine("Accessible area uses supplied enhancement on both carbon-coated collector faces. Display texture cannot generate microscopic surface area. Uniform ionic R uses electrolyte resistivity*tortuosity*separatorLength/(conductingFraction*geometricTransportArea); both metal collectors contribute distributed Rstrip/3. Contact resistance and effective leakage conductance/area are separate supplied inputs; ionic conductivity is NOT treated as DC short-circuit leakage.");
            text.AppendLine("This is a homogeneous linear reference model, not Gouy-Chapman/Stern extraction, nonlinear pore charging, charge-dependent ion packing, pseudocapacitance, a diffusion spectrum or faradaic chemistry. Effective permittivity/interfacial length do not establish an electrochemical stability window. Independent absorption branches remain separate equivalents.");
            text.AppendLine("The two-cell terminal aggregate assumes identical cells with no independent differential initial charge or imbalance. Conditional equal-cell/interface divisions are model identities, not measured hidden states. No midpoint terminal, balancing electronics, individual cell safety or redistribution history is inferred.");
            text.AppendLine("Reference inputs are fixed during a run. No heating, temperature law, aging, electrolyte depletion, reverse-operation approval, breakdown, voltage/ripple/current rating, lifetime or manufacturer calibration. Transient spectra are not automatically qualified by the low-frequency transport ceiling. Polarity and reverse voltage are warnings, not simulated damage.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
