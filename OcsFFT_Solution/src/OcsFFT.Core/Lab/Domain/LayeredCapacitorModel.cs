using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Parallel dielectric gaps with explicit opposing electrodes.
    /// Geometry owns reference C and sheet/contact ESR. Material curves remain
    /// attributed reversible lumped approximations, not ferroelectric history.</summary>
    public sealed class LayeredCapacitorModel
    {
        private readonly SortedDictionary<string,ParameterSpec> _inputs=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public string Definition { get; }
        public bool IsDisc => Definition.StartsWith("capacitor.ceramic.",StringComparison.Ordinal);
        public bool IsCarrier => Definition.StartsWith("capacitor.mlcc.",StringComparison.Ordinal);
        public bool IsClassTwo => Definition.Contains(".x7r.")||Definition.Contains(".x5r.")||Definition.Contains(".y5v.");
        public int Gaps => (int)this["gaps"].Typ;
        public IEnumerable<ParameterSpec> Parameters => _inputs.Values;
        public ParameterSpec this[string key] => _inputs[key];
        public IReadOnlyList<string> Keys => KeysFor(Definition);
        public double StackThickness => Gaps*this["dielectricThickness"].Typ+(Gaps+1)*this["electrodeThickness"].Typ;
        public double ActiveArea => IsDisc?Math.PI*this["radius"].Typ*this["radius"].Typ:this["overlapLength"].Typ*this["overlapWidth"].Typ;
        public double CapacitanceFarads => FilmRollModel.Epsilon0*this["relativePermittivity"].Typ*ActiveArea*Gaps/this["dielectricThickness"].Typ;
        public double ElectrodeLossOhms
        {
            get
            {
                double sheet=this["electrodeResistivity"].Typ/this["electrodeThickness"].Typ;
                double perElectrode=IsDisc?sheet/(8*Math.PI):sheet*this["overlapLength"].Typ/(3*this["overlapWidth"].Typ);
                return perElectrode*(4.0*Gaps-2)/(Gaps*(double)Gaps);
            }
        }
        public double ResistanceOhms => ElectrodeLossOhms+this["contactResistance"].Typ;
        public double MaximumAmbientFactor => Math.Max(1,Math.Max(1+this["temperatureCoefficient"].Typ*(this["minimumCelsius"].Typ-25),
            1+this["temperatureCoefficient"].Typ*(this["maximumCelsius"].Typ-25)));
        public double UniformSheetCeilingHz => .01/(2*Math.PI*ElectrodeLossOhms*CapacitanceFarads*MaximumAmbientFactor);
        public LayeredCapacitorModel(string definition,IDictionary<string,ParameterSpec> inputs)
        {
            if(!Supports(definition)||inputs==null) throw new ArgumentException("Supported layered-capacitor identity and all attributed inputs required.");
            Definition=definition;
            if(inputs.Count!=Keys.Count) throw new ArgumentException("Layered geometry has missing or extra shape/material settings.");
            foreach(string key in Keys)
            {
                if(!inputs.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)||!double.IsFinite(p.Typ)
                    ||p.Min!=p.Typ||p.Max!=p.Typ||p.Validity!=null&&!p.Validity.Contains(p.Typ))
                    throw new ArgumentException("Exact finite layered-capacitor setting with retained SI unit required: "+key);
                _inputs.Add(key,p);
            }
            Bound("gaps",1,256);
            if(Gaps!=this["gaps"].Typ||IsDisc&&Gaps!=1) throw new ArgumentException("Integer parallel gaps required; disc construction has exactly one gap.");
            Bound("dielectricThickness",1e-7,2e-3);
            Bound("electrodeThickness",2e-8,1e-4);
            Bound("relativePermittivity",1,1e5);
            Bound("electrodeResistivity",1e-9,1e-4);
            Bound("contactResistance",0,100);
            Bound("maximumFrequency",1,1e8);
            if(IsDisc) Bound("radius",1e-4,.05);
            else { Bound("overlapLength",1e-4,.1); Bound("overlapWidth",1e-4,.1); }
            double span=IsDisc?this["radius"].Typ:Math.Min(this["overlapLength"].Typ,this["overlapWidth"].Typ);
            if(this["dielectricThickness"].Typ/span>.05)
                throw new ArgumentException("Parallel-gap approximation requires dielectric thickness / minimum active lateral span <= .05; no fringing correction is invented.");
            Bound("temperatureCoefficient",-.01,.01);
            Bound("minimumCelsius",-100,25);
            Bound("maximumCelsius",25,200);
            if(this["minimumCelsius"].Typ>=this["maximumCelsius"].Typ) throw new ArgumentException("Positive-width ambient interval containing 25 C required.");
            MakeTemperature();
            if(IsClassTwo)
            {
                Bound("kneeField",1e3,1e10);
                Bound("maximumField",1e3,1e10);
                Bound("residualFraction",1e-4,1);
                MakeStorage();
            }
            if(!double.IsFinite(CapacitanceFarads)||CapacitanceFarads<=0||!double.IsFinite(ResistanceOhms)||ResistanceOhms<=0)
                throw new ArgumentException("Nonfinite or nonpositive layered storage/loss arithmetic.");
            if(this["maximumFrequency"].Typ>UniformSheetCeilingHz)
                throw new ArgumentException("Declared use ceiling exceeds conservative uniform sheet-current RC budget.");
            Primary();
        }
        private void Bound(string key,double low,double high)
        {
            if(this[key].Typ<low||this[key].Typ>high) throw new ArgumentException("Unsupported layered-capacitor setting: "+key);
        }
        public static bool Supports(string definition)
        {
            return definition=="capacitor.ceramic.c0g.generic"||definition=="capacitor.ceramic.x7r.educational"
                ||definition=="capacitor.ceramic.x5r.educational"||definition=="capacitor.ceramic.y5v.educational"
                ||definition=="capacitor.mica.educational"||definition=="capacitor.mlcc.c0g.carrier.educational"
                ||definition=="capacitor.mlcc.x7r.carrier.educational"||definition=="capacitor.mlcc.x5r.carrier.educational";
        }
        public static IReadOnlyList<string> KeysFor(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("Unsupported layered identity.");
            var keys=new List<string> {"gaps","dielectricThickness","electrodeThickness","relativePermittivity","electrodeResistivity",
                "contactResistance","maximumFrequency","temperatureCoefficient","minimumCelsius","maximumCelsius"};
            if(definition.StartsWith("capacitor.ceramic.",StringComparison.Ordinal)) keys.Add("radius");
            else { keys.Add("overlapLength"); keys.Add("overlapWidth"); }
            if(definition.Contains(".x7r.")||definition.Contains(".x5r.")||definition.Contains(".y5v."))
                keys.AddRange(new[] {"kneeField","residualFraction","maximumField"});
            return keys.AsReadOnly();
        }
        public static string Unit(string key)
        {
            switch(key)
            {
                case "gaps": case "relativePermittivity": case "residualFraction": return "1";
                case "electrodeResistivity": return "ohm m";
                case "contactResistance": return "ohm";
                case "maximumFrequency": return "Hz";
                case "temperatureCoefficient": return "1/K";
                case "minimumCelsius": case "maximumCelsius": return "degC";
                case "kneeField": case "maximumField": return "V/m";
                case "dielectricThickness": case "electrodeThickness": case "radius": case "overlapLength": case "overlapWidth": return "m";
                default: throw new ArgumentException("Unknown layered setting: "+key);
            }
        }
        private ParameterSpec Derived(string name,string unit,double value)
        {
            var p=ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,
                "Derived from explicit layered geometry and retained material settings; generic local-field/sheet-current approximation, not manufacturer calibration"));
            double lower=double.Epsilon,upper=this["maximumFrequency"].Typ;
            foreach(var input in Parameters)
            {
                lower=Math.Max(lower,input.FrequencyValidity?.Min??double.Epsilon);
                upper=Math.Min(upper,input.FrequencyValidity?.Max??double.MaxValue);
            }
            if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower>=upper) throw new ArgumentException("Layered material frequency intervals have no positive-width intersection.");
            p.ValidWithinFrequency(lower,upper);
            return p;
        }
        public ParameterSpec Primary() => Derived("C","F",CapacitanceFarads);
        public ParameterSpec Resistance() => Derived("seriesR","ohm",ResistanceOhms);
        public PassiveTemperatureModel MakeTemperature()
        {
            var law=new PassiveTemperatureModel(this["temperatureCoefficient"],this["minimumCelsius"].Typ,this["maximumCelsius"].Typ);
            return this["temperatureCoefficient"].Typ==0?null:law;
        }
        public NonlinearStorageModel MakeStorage()
        {
            if(!IsClassTwo) return null;
            double gap=this["dielectricThickness"].Typ;
            return new NonlinearStorageModel(ElementKind.Capacitor,Derived("knee","V",this["kneeField"].Typ*gap),
                Derived("residualFraction","1",this["residualFraction"].Typ),Derived("maximumAbsoluteState","V",this["maximumField"].Typ*gap));
        }
        public void CheckFrequency(double frequency)
        {
            var band=Primary().FrequencyValidity;
            if(!double.IsFinite(frequency)||frequency<0||frequency>0&&!band.Contains(frequency))
                throw new InvalidOperationException("Layered capacitor is outside retained material/sheet-current frequency validity.");
        }
        public void CheckAmbient(double ambient)
        {
            if(!double.IsFinite(ambient)||ambient<this["minimumCelsius"].Typ||ambient>this["maximumCelsius"].Typ)
                throw new ArgumentException("Layered capacitor ambient is outside its retained material interval.");
        }
        public void ValidateDefinition(string definition)
        {
            if(definition!=Definition) throw new ArgumentException("Layered geometry cannot be silently remapped to another material/package.");
        }
        public void ValidatePrimary(ParameterSpec parameter) => Require(parameter,Primary());
        public void RequireResistance(ParameterSpec parameter) => Require(parameter,Resistance());
        private static void Require(ParameterSpec actual,ParameterSpec expected)
        {
            if(actual==null||actual.Name!=expected.Name||actual.Unit!=expected.Unit||actual.Min!=expected.Min||actual.Typ!=expected.Typ||actual.Max!=expected.Max
                ||(actual.FrequencyValidity==null)!=(expected.FrequencyValidity==null)
                ||actual.FrequencyValidity!=null&&(actual.FrequencyValidity.Min!=expected.FrequencyValidity.Min||actual.FrequencyValidity.Max!=expected.FrequencyValidity.Max))
                throw new ArgumentException("Layered geometry owns reference C/ESR and retained frequency validity; numeric override or discarded validity refused.");
        }
        public void RequireMaterial(PassiveTemperatureModel temperature,NonlinearStorageModel storage)
        {
            var expectedTemperature=MakeTemperature();
            if((temperature==null)!=(expectedTemperature==null)) throw new ArgumentException("Layered ambient law differs from retained material inputs.");
            if(temperature!=null&&(temperature.Coefficient.Typ!=expectedTemperature.Coefficient.Typ||temperature.MinimumCelsius!=expectedTemperature.MinimumCelsius||temperature.MaximumCelsius!=expectedTemperature.MaximumCelsius))
                throw new ArgumentException("Layered ambient coefficient/interval cannot be changed independently.");
            if(temperature!=null) Require(temperature.Coefficient,expectedTemperature.Coefficient);
            var expected=MakeStorage();
            if((storage==null)!=(expected==null)) throw new ArgumentException("Layered dielectric storage differs from retained material inputs.");
            if(storage!=null)
            {
                if(storage.Kind!=ElementKind.Capacitor||storage.Depletion!=null||storage.Diffusion!=null) throw new ArgumentException("Layered dielectric cannot own a junction storage law.");
                Require(storage.Knee,expected.Knee);
                Require(storage.ResidualFraction,expected.ResidualFraction);
                Require(storage.MaximumAbsoluteState,expected.MaximumAbsoluteState);
            }
        }
        public void ValidatePackage(PartFootprint footprint)
        {
            if(footprint==null) throw new ArgumentNullException(nameof(footprint));
            var style=IsDisc?FootprintStyle.RadialDisc:IsCarrier?FootprintStyle.SmdChipCarrier:FootprintStyle.RadialBox;
            if(footprint.Style!=style) throw new ArgumentException("Layered shape conflicts with declared package.");
            double length=IsDisc?2*this["radius"].Typ:this["overlapLength"].Typ;
            double height=IsDisc?length:this["overlapWidth"].Typ;
            double envelope=IsCarrier?.42:.8;
            double widthLimit=IsCarrier?footprint.BodyWidthM*.5:footprint.BodyHeightM*.8;
            double stackLimit=IsCarrier?footprint.BodyHeightM*.4:footprint.BodyWidthM*.7;
            if(length>footprint.BodyLengthM*envelope||height>widthLimit||StackThickness>stackLimit)
                throw new ArgumentException("Layer inventory does not fit package clearance; no active area or enclosure rescaling is allowed.");
        }
        public PassiveModel BindPassive(PassiveModel source,PartFootprint footprint)
        {
            if(source==null||source.DoubleLayer!=null||source.Oxide!=null||source.Ideal||source.Kind!=ElementKind.Capacitor||source.FilmRoll!=null||source.Tuning!=null||source.Winding!=null)
                throw new ArgumentException("Layered construction needs an unsourced nonideal capacitor without another geometry owner.");
            ValidatePackage(footprint);
            source.Layered?.ValidateDefinition(Definition);
            var parameters=source.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            parameters["seriesR"]=Resistance();
            return new PassiveModel(source.Kind,source.Technology,false,parameters,temperature:MakeTemperature(),nonlinearStorage:MakeStorage(),
                leakageAcrossPrimary:source.LeakageAcrossPrimary,layered:this);
        }
        public LayeredCapacitorModel With(string key,double value,Provenance provenance)
        {
            if(!_inputs.ContainsKey(key)) throw new ArgumentException("Unknown layered setting.");
            var inputs=new Dictionary<string,ParameterSpec>(_inputs,StringComparer.Ordinal);
            inputs[key]=WoundInductorModel.Replacement(this[key],value,provenance);
            return new LayeredCapacitorModel(Definition,inputs);
        }
        public static LayeredCapacitorModel Educational(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("Unsupported layered-capacitor identity.");
            bool disc=definition.StartsWith("capacitor.ceramic.",StringComparison.Ordinal),mica=definition.Contains(".mica.");
            bool second=definition.Contains(".x7r.")||definition.Contains(".x5r.")||definition.Contains(".y5v.");
            double gap=disc?20e-6:mica?10e-6:3e-6;
            var values=new Dictionary<string,double> {
                {"gaps",disc?1:mica?8:48},{"dielectricThickness",gap},{"electrodeThickness",1e-6},
                {"relativePermittivity",mica?6:second?(definition.Contains(".x5r.")?3500:2500):30},{"electrodeResistivity",7e-8},{"contactResistance",.02},
                {"maximumFrequency",10000},{"temperatureCoefficient",mica?20e-6:second?-.001:0},
                {"minimumCelsius",-20},{"maximumCelsius",70}
            };
            if(disc) values.Add("radius",.002);
            else { values.Add("overlapLength",mica?.004:.0015); values.Add("overlapWidth",mica?.003:.0008); }
            if(second)
            {
                values.Add("kneeField",definition.Contains(".y5v.")?2e5:definition.Contains(".x5r.")?6e5:1e6);
                values.Add("residualFraction",definition.Contains(".y5v.")?.15:definition.Contains(".x5r.")?.25:.35);
                values.Add("maximumField",definition.Contains(".y5v.")?2e6:definition.Contains(".x5r.")?8e6:1e7);
            }
            var provenance=new Provenance(SourceKind.Estimated,"Explicit educational layered geometry/material inputs; not an X5R/X7R/Y5V/C0G certification or manufacturer internal construction",null,100);
            return new LayeredCapacitorModel(definition,values.ToDictionary(p=>p.Key,p=>ParameterSpec.Exact(p.Key,Unit(p.Key),p.Value,provenance),StringComparer.Ordinal));
        }
        public string Describe()
        {
            var text=new StringBuilder("PARALLEL-GAP LAYERED CAPACITOR — EXPLICIT APPROXIMATE CONSTRUCTION\n");
            text.Append(Definition).Append("; gaps ").Append(Gaps).Append("; electrodes ").Append(Gaps+1).AppendLine();
            text.Append("Active area per gap ").Append(N(ActiveArea)).Append(" m2; total stack thickness ").Append(N(StackThickness)).AppendLine(" m");
            text.Append("Reference C ").Append(N(CapacitanceFarads)).Append(" F; sheet ESR ").Append(N(ElectrodeLossOhms)).Append(" ohm; total ESR ").Append(N(ResistanceOhms)).AppendLine(" ohm");
            var band=Primary().FrequencyValidity;
            text.Append("Declared use ceiling ").Append(N(this["maximumFrequency"].Typ)).Append(" Hz; sheet-current RC ceiling ").Append(N(UniformSheetCeilingHz)).AppendLine(" Hz");
            text.Append("Intersected positive-frequency interval ").Append(N(band.Min.Value)).Append(" .. ").Append(N(band.Max.Value)).AppendLine(" Hz; DC remains the static limit");
            text.Append("Imposed ambient interval ").Append(N(this["minimumCelsius"].Typ)).Append(" .. ").Append(N(this["maximumCelsius"].Typ)).Append(" C; epsilon alpha ").Append(N(this["temperatureCoefficient"].Typ)).AppendLine(" 1/K");
            if(IsClassTwo)
            {
                var law=MakeStorage();
                text.Append("Derived material-law knee ").Append(N(law.Knee.Typ)).Append(" V; maximum accepted absolute internal voltage ").Append(N(law.MaximumAbsoluteState.Typ)).AppendLine(" V (not breakdown or a safety rating)");
            }
            text.AppendLine("C0=epsilon0*epsilonR*area*gaps/d. Every gap sees the same internal voltage; gaps are in parallel, not series. No fringing or spatial edge-field correction is inferred.");
            text.AppendLine(IsDisc?"Disc electrodes use ideal full-perimeter collectors: uniform charging sheet dissipation R_sheet/(8*pi) per electrode. This is not a point-lead spreading resistance extraction.":"Rectangular electrodes use full-edge collectors and uniform charging: R_sheet*length/(3*width) per electrode. Outer electrodes carry I/N and interior electrodes 2I/N, giving sum squared current weights (4N-2)/N^2.");
            text.AppendLine("Contact resistance is a separate explicit total, not extracted from the drawn termination. Uniform sheet charging is guarded by .01/(2*pi*RsheetEffective*C0*maximumAmbientFactor); the declared ceiling and retained input bands also apply.");
            text.AppendLine(IsClassTwo?"Reversible field-dependent differential capacitance uses a supplied knee FIELD times gap thickness, a residual fraction and maximum accepted FIELD. Charge is integrated dQ/dV, not C(V)*V. This is not hysteresis, aging, piezoelectric motion or a manufacturer bias curve.":"No bias-dependent dielectric law is fabricated for this class-one/mica construction.");
            text.AppendLine("Ambient is imposed, not solved: epsilon(T)=epsilon25*(1+alpha*(T-25 C)) within the retained interval. Electrode ESR is reference-temperature only; no heating or temperature-dependent metal conductivity is inferred.");
            text.AppendLine("Cutaway and enlarged section are display conventions, not removed electrical layers. Carrier dimensions are not active electrode area. No breakdown, safe voltage, ripple rating, mains class, lifetime, manufacturer calibration or frequency-qualified transient spectrum is established.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
