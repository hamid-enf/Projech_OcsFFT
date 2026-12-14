using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Reference-temperature oxide storage with explicit effective
    /// active surface and a low-frequency porous transport approximation.
    /// Surface enhancement is supplied, not extracted from a rendered texture.</summary>
    public sealed class OxideCapacitorModel
    {
        public string Definition { get; }
        public bool IsPellet => Definition.Contains("tantalum");
        public bool IsCarrier => Definition.Contains(".carrier.");
        public bool IsAxial => Definition.Contains(".axial.");
        private readonly SortedDictionary<string,ParameterSpec> _settings=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public ParameterSpec this[string key] => _settings[key];
        public IEnumerable<ParameterSpec> Parameters => _settings.Values;
        public IReadOnlyList<string> Keys => KeysFor(Definition);
        public int Turns => IsPellet?0:(int)this["turns"].Typ;
        public double Pitch => IsPellet?0:2*(this["foilThickness"].Typ+this["separatorThickness"].Typ);
        public double OutsideRadius => IsPellet?0:this["mandrelRadius"].Typ+(Turns+1)*Pitch;
        public double FoilLength
        {
            get
            {
                if(IsPellet) return 0;
                double r=this["mandrelRadius"].Typ,b=Pitch/(2*Math.PI),end=r+Pitch*Turns;
                return (Primitive(end,b)-Primitive(r,b))/(2*b);
            }
        }
        public double ReturnFoilLength
        {
            get
            {
                if(IsPellet) return 0;
                double start=this["mandrelRadius"].Typ+Pitch*.5,b=Pitch/(2*Math.PI);
                return (Primitive(start+Pitch*Turns,b)-Primitive(start,b))/(2*b);
            }
        }
        private static double Primitive(double r,double b) => r*Math.Sqrt(r*r+b*b)+b*b*Math.Asinh(r/b);
        public double EnvelopeVolume => IsPellet?this["pelletLength"].Typ*this["pelletWidth"].Typ*this["pelletHeight"].Typ:
            Math.PI*(OutsideRadius*OutsideRadius-this["mandrelRadius"].Typ*this["mandrelRadius"].Typ)*this["activeWidth"].Typ;
        public double ActiveArea => IsPellet?EnvelopeVolume*this["surfaceDensity"].Typ:
            2*FoilLength*this["activeWidth"].Typ*this["surfaceEnhancement"].Typ;
        public double CapacitanceFarads => FilmRollModel.Epsilon0*this["relativePermittivity"].Typ*ActiveArea/this["oxideThickness"].Typ;
        public double TransportCrossSection => IsPellet?this["pelletLength"].Typ*this["pelletWidth"].Typ:2*FoilLength*this["activeWidth"].Typ;
        public double TransportLength => IsPellet?this["pelletHeight"].Typ*.5:this["separatorThickness"].Typ;
        public double TransportResistance => this["transportResistivity"].Typ*this["tortuosity"].Typ*TransportLength/(this["conductingFraction"].Typ*TransportCrossSection);
        public double CollectorResistance => IsPellet?0:this["metalResistivity"].Typ*(FoilLength+ReturnFoilLength)/(3*this["activeWidth"].Typ*this["foilThickness"].Typ);
        public double ResistanceOhms => TransportResistance+CollectorResistance+this["contactResistance"].Typ;
        public double LeakageOhms => this["oxideResistivity"].Typ*this["oxideThickness"].Typ/ActiveArea;
        public double IsolatedOxideTimeConstantSeconds => FilmRollModel.Epsilon0*this["relativePermittivity"].Typ*this["oxideResistivity"].Typ;
        public double TransportCeilingHz => .01/(2*Math.PI*(TransportResistance+CollectorResistance)*CapacitanceFarads);
        public OxideCapacitorModel(string definition,IDictionary<string,ParameterSpec> settings)
        {
            if(!Supports(definition)||settings==null) throw new ArgumentException("Supported oxide construction and complete attributed settings required.");
            Definition=definition;
            if(settings.Count!=Keys.Count) throw new ArgumentException("Incomplete or extra oxide geometry/material settings.");
            foreach(string key in Keys)
            {
                if(!settings.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)||!double.IsFinite(p.Typ)||p.Min!=p.Typ||p.Max!=p.Typ
                    ||p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new ArgumentException("Exact finite oxide setting in explicit SI units required: "+key);
                _settings.Add(key,p);
            }
            Bound("oxideThickness",1e-9,1e-5); Bound("relativePermittivity",1,100);
            Bound("oxideResistivity",1e8,1e18); Bound("transportResistivity",1e-6,1e5);
            Bound("tortuosity",1,100); Bound("conductingFraction",.001,.95);
            Bound("contactResistance",0,100); Bound("maximumFrequency",.01,1e7);
            if(IsPellet)
            {
                Bound("pelletLength",.0001,.05); Bound("pelletWidth",.0001,.05); Bound("pelletHeight",.0001,.05);
                Bound("surfaceDensity",1e3,1e8);
                if(this["oxideThickness"].Typ*this["surfaceDensity"].Typ>.05)
                    throw new ArgumentException("Oxide area-times-thickness consumes too much of the effective pellet volume; the homogenized thin-coating approximation is refused.");
            }
            else
            {
                Bound("turns",2,128);
                if(Turns!=this["turns"].Typ) throw new ArgumentException("Complete integer oxide-foil turns required.");
                Bound("mandrelRadius",.0001,.02); Bound("activeWidth",.0005,.1);
                Bound("foilThickness",1e-6,1e-4); Bound("separatorThickness",1e-6,2e-4);
                Bound("metalResistivity",1e-9,1e-5); Bound("surfaceEnhancement",1,100);
                if(this["oxideThickness"].Typ>this["separatorThickness"].Typ*.1||2*this["oxideThickness"].Typ*this["surfaceEnhancement"].Typ>this["foilThickness"].Typ*.1)
                    throw new ArgumentException("Effective oxide coating consumes excessive foil thickness; no invented microscopic pore geometry is accepted.");
            }
            if(!double.IsFinite(CapacitanceFarads)||CapacitanceFarads<=0||!double.IsFinite(ResistanceOhms)||ResistanceOhms<=0||!double.IsFinite(LeakageOhms)||LeakageOhms<=0)
                throw new ArgumentException("Oxide storage, resistance or leakage arithmetic is outside finite positive support.");
            if(this["maximumFrequency"].Typ>TransportCeilingHz) throw new ArgumentException("Declared ceiling exceeds low-frequency uniform transport RC budget; a distributed pore model is required.");
            Primary();
        }
        private void Bound(string key,double low,double high)
        {
            if(this[key].Typ<low||this[key].Typ>high) throw new ArgumentException("Oxide setting exceeds supported construction/material interval: "+key);
        }
        public static bool Supports(string definition)
        {
            return definition=="capacitor.electrolytic.generic"||definition=="capacitor.electrolytic.axial.educational"
                ||definition=="capacitor.electrolytic.snapin.educational"||definition=="capacitor.electrolytic.smd.carrier.educational"
                ||definition=="capacitor.tantalum.generic"||definition=="capacitor.tantalum.molded.carrier.educational"
                ||definition=="capacitor.tantalum.polymer.carrier.educational";
        }
        public static IReadOnlyList<string> KeysFor(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("Unsupported oxide-capacitor identity.");
            var keys=new List<string> {"oxideThickness","relativePermittivity","oxideResistivity","transportResistivity","tortuosity","conductingFraction","contactResistance","maximumFrequency"};
            keys.AddRange(definition.Contains("tantalum")?new[] {"pelletLength","pelletWidth","pelletHeight","surfaceDensity"}:
                new[] {"turns","mandrelRadius","activeWidth","foilThickness","separatorThickness","metalResistivity","surfaceEnhancement"});
            return keys.AsReadOnly();
        }
        public static string Unit(string key)
        {
            switch(key)
            {
                case "relativePermittivity": case "tortuosity": case "conductingFraction": case "turns": case "surfaceEnhancement": return "1";
                case "surfaceDensity": return "1/m";
                case "oxideResistivity": case "transportResistivity": case "metalResistivity": return "ohm m";
                case "contactResistance": return "ohm";
                case "maximumFrequency": return "Hz";
                case "oxideThickness": case "pelletLength": case "pelletWidth": case "pelletHeight": case "mandrelRadius": case "activeWidth": case "foilThickness": case "separatorThickness": return "m";
                default: throw new ArgumentException("Unknown oxide-capacitor setting: "+key);
            }
        }
        private ParameterSpec Derived(string name,string unit,double value)
        {
            var parameter=ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Computed from explicit effective oxide construction; no manufacturer pore/spectrum calibration"));
            double low=double.Epsilon,high=this["maximumFrequency"].Typ;
            foreach(var input in Parameters)
            {
                low=Math.Max(low,input.FrequencyValidity?.Min??double.Epsilon);
                high=Math.Min(high,input.FrequencyValidity?.Max??double.MaxValue);
            }
            if(!double.IsFinite(low)||!double.IsFinite(high)||low>=high) throw new ArgumentException("Oxide input frequency intervals have no positive-width intersection.");
            return parameter.ValidWithinFrequency(low,high);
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
                throw new ArgumentException("Oxide geometry owns C, ESR and main-field leakage with retained frequency validity; unrelated overrides refused.");
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>0&&!Primary().FrequencyValidity.Contains(frequency)) throw new InvalidOperationException("Oxide model is outside retained low-frequency transport/material validity.");
        }
        public void ValidateDefinition(string definition)
        {
            if(definition!=Definition) throw new ArgumentException("Oxide construction cannot be silently remapped across pellet/roll/package identities.");
        }
        public void ValidatePackage(PartFootprint f)
        {
            if(f==null) throw new ArgumentNullException(nameof(f));
            var style=IsPellet?(IsCarrier?FootprintStyle.SmdMoldedCarrier:FootprintStyle.RadialBead):
                IsCarrier?FootprintStyle.SmdCanCarrier:IsAxial?FootprintStyle.AxialCan:FootprintStyle.RadialCan;
            if(f.Style!=style) throw new ArgumentException("Oxide construction shape conflicts with declared package.");
            if(IsPellet)
            {
                if(this["pelletLength"].Typ>f.BodyLengthM*.6||this["pelletWidth"].Typ>f.BodyWidthM*.6||this["pelletHeight"].Typ>f.BodyHeightM*.6)
                    throw new ArgumentException("Porous pellet and collector clearances do not fit the package; no rescaling.");
            }
            else
            {
                double diameterLimit=IsAxial?Math.Min(f.BodyWidthM,f.BodyHeightM):Math.Min(f.BodyLengthM,f.BodyWidthM);
                double axialLimit=IsAxial?f.BodyLengthM:f.BodyHeightM;
                if(2*OutsideRadius>diameterLimit*(IsCarrier?.6:.8)||this["activeWidth"].Typ>axialLimit*(IsCarrier?.6:.8))
                    throw new ArgumentException("Actual foil roll does not fit package/lead clearance; no active-area fitting.");
            }
        }
        public PassiveModel BindPassive(PassiveModel source,PartFootprint footprint)
        {
            if(source==null||source.DoubleLayer!=null||source.Ideal||source.Kind!=ElementKind.Capacitor||source.Layered!=null||source.FilmRoll!=null||source.Tuning!=null||source.Winding!=null||source.Temperature!=null||source.NonlinearStorage!=null)
                throw new ArgumentException("Oxide storage needs a linear reference-temperature nonideal capacitor without another geometry owner.");
            source.Oxide?.ValidateDefinition(Definition);
            ValidatePackage(footprint);
            var parameters=source.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            parameters["seriesR"]=Resistance(); parameters["parallelR"]=Leakage();
            return new PassiveModel(source.Kind,source.Technology,false,parameters,leakageAcrossPrimary:true,oxide:this);
        }
        public OxideCapacitorModel With(string key,double value,Provenance provenance)
        {
            if(!_settings.ContainsKey(key)) throw new ArgumentException("Unknown oxide input.");
            var settings=new Dictionary<string,ParameterSpec>(_settings,StringComparer.Ordinal);
            settings[key]=WoundInductorModel.Replacement(this[key],value,provenance);
            return new OxideCapacitorModel(Definition,settings);
        }
        public static OxideCapacitorModel Educational(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("Unsupported oxide-capacitor identity.");
            bool pellet=definition.Contains("tantalum"),polymer=definition.Contains(".polymer.");
            var values=new Dictionary<string,double> {
                {"oxideThickness",pellet?30e-9:20e-9},{"relativePermittivity",pellet?26:9},{"oxideResistivity",1e12},
                {"transportResistivity",pellet?(polymer?.01:.1):1},{"tortuosity",2},{"conductingFraction",.4},
                {"contactResistance",.02},{"maximumFrequency",1}
            };
            if(pellet)
            {
                values.Add("pelletLength",.0015); values.Add("pelletWidth",.001); values.Add("pelletHeight",.002);
                values.Add("surfaceDensity",1e5);
            }
            else
            {
                values.Add("turns",12); values.Add("mandrelRadius",.0004); values.Add("activeWidth",.003);
                values.Add("foilThickness",20e-6); values.Add("separatorThickness",20e-6);
                values.Add("metalResistivity",2.82e-8); values.Add("surfaceEnhancement",10);
            }
            var provenance=new Provenance(SourceKind.Estimated,"Explicit educational effective oxide construction; no manufacturer etch/pore/electrolyte qualification",null,100);
            return new OxideCapacitorModel(definition,values.ToDictionary(p=>p.Key,p=>ParameterSpec.Exact(p.Key,Unit(p.Key),p.Value,provenance),StringComparer.Ordinal));
        }
        public string Describe()
        {
            var text=new StringBuilder("EFFECTIVE OXIDE CAPACITOR — REFERENCE-TEMPERATURE LOW-FREQUENCY CONSTRUCTION\n");
            text.Append(Definition).Append("; effective active area ").Append(N(ActiveArea)).Append(" m2; C ").Append(N(CapacitanceFarads)).AppendLine(" F");
            text.Append("Transport / collector / contact R ").Append(N(TransportResistance)).Append(" / ").Append(N(CollectorResistance)).Append(" / ").Append(N(this["contactResistance"].Typ)).AppendLine(" ohm");
            text.Append("Oxide leakage R ").Append(N(LeakageOhms)).Append(" ohm; declared use ceiling ").Append(N(this["maximumFrequency"].Typ)).Append(" Hz; uniform transport RC ceiling ").Append(N(TransportCeilingHz)).AppendLine(" Hz");
            text.AppendLine(IsPellet?"Effective porous pellet: area=pellet volume*supplied surface density. Rendered pore markers are illustrative and do not manufacture extra surface area. Transport uses half-height path through conducting-fraction footprint with supplied effective resistivity and tortuosity.":"Wound anode: active oxide area=2*integrated foil length*width*supplied enhancement. Cathode/transport return is treated as nonlimiting storage; no second equal series oxide is inferred. Collector resistance is the one-end uniform-charging estimate (RanodeFoil+RreturnFoil)/3, using separate integrated arclengths.");
            text.Append("Isolated main C/oxide-R relaxation time ").Append(N(IsolatedOxideTimeConstantSeconds)).AppendLine(" s; this excludes independent absorption, external loading and ESR redistribution.");
            text.AppendLine("C=epsilon0*epsilonR*A/oxide thickness. Leakage=oxide resistivity*thickness/A, across the INTERNAL main field, not external terminals. Transport R=rho*tortuosity*path/(conducting fraction*transport cross section). These are effective homogenized reference inputs, not a spatial pore/electrochemical solve or exact etch reconstruction.");
            text.AppendLine("Uniform transport requires frequency below .01/(2*pi*(transport R+collector R)*C), plus the declared/material input bands. Transient edges are not automatically band-limited. Separate lead inductance and absorption branches remain explicit.");
            text.AppendLine("Polarity marking identifies terminal 1 positive. Reverse voltage is reported as an observed model-limit warning, not simulated damage. Linear mathematical charge/energy/leakage are NOT a reverse-voltage, formation, surge, breakdown, ripple, self-heating, electrolyte depletion, aging or lifetime qualification. No manufacturer calibration or mains/pulse rating is established.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
