using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Two continuous foil spirals separated by two film strips.
    /// The field and loss laws are explicit low-frequency approximations,
    /// not a manufacturer fit or a distributed electromagnetic extraction.</summary>
    public sealed class FilmRollModel
    {
        public const double Epsilon0=8.8541878128e-12;
        public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[] {
            "turns","mandrelRadius","activeWidth","filmThickness","foilThickness","relativePermittivity",
            "foilResistivity","terminationResistance","maximumFrequency"});
        private readonly SortedDictionary<string,ParameterSpec> _settings=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public string Definition { get; }
        public IEnumerable<ParameterSpec> Parameters => _settings.Values;
        public ParameterSpec this[string key] => _settings[key];
        public int Turns => (int)this["turns"].Typ;
        public double Pitch => 2*(this["filmThickness"].Typ+this["foilThickness"].Typ);
        public double OuterRadius => this["mandrelRadius"].Typ+Pitch*Turns+2*this["foilThickness"].Typ+this["filmThickness"].Typ;
        public bool Polypropylene => Definition.Contains(".pp.")||Definition.Contains("polypropylene");
        public FilmRollModel(string definition,IDictionary<string,ParameterSpec> settings)
        {
            if(!Supports(definition)||settings==null||settings.Count!=Keys.Count)
                throw new ArgumentException("Supported film-roll definition and every explicit winding/material setting are required.");
            Definition=definition;
            foreach(string key in Keys)
            {
                if(!settings.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)
                    ||!double.IsFinite(p.Typ)||p.Min!=p.Typ||p.Max!=p.Typ||p.Typ<0
                    ||p.Validity!=null&&!p.Validity.Contains(p.Typ))
                    throw new ArgumentException("Exact finite attributed film-roll setting in explicit SI units required: "+key);
                _settings.Add(key,p);
            }
            if(this["turns"].Typ!=Math.Floor(this["turns"].Typ)||this["turns"].Typ<2||this["turns"].Typ>192)
                throw new ArgumentException("Film-roll geometry supports 2 .. 192 complete integer turns.");
            Bound("mandrelRadius",1e-4,.05);
            Bound("activeWidth",1e-4,.1);
            Bound("filmThickness",1e-7,1e-4);
            Bound("foilThickness",2e-8,1e-4);
            Bound("relativePermittivity",1,100);
            Bound("foilResistivity",1e-9,1e-5);
            Bound("terminationResistance",0,100);
            Bound("maximumFrequency",1,1e8);
            if(this["filmThickness"].Typ/this["mandrelRadius"].Typ>.02||Pitch/(2*Math.PI*this["mandrelRadius"].Typ)>.02)
                throw new ArgumentException("Local parallel-film field approximation requires film thickness / minimum curvature radius <= .02.");
            if(!double.IsFinite(CapacitanceFarads())||CapacitanceFarads()<=0||!double.IsFinite(ResistanceOhms())||ResistanceOhms()<=0)
                throw new ArgumentException("Film-roll storage/loss arithmetic is outside finite positive support.");
            if(this["maximumFrequency"].Typ>UniformCurrentCeilingHz())
                throw new ArgumentException("Declared film-roll frequency ceiling exceeds the conservative uniform-current RC approximation budget; reduce it or use a distributed source model.");
            Derived("C","F",CapacitanceFarads());
        }
        private void Bound(string key,double minimum,double maximum)
        {
            if(this[key].Typ<minimum||this[key].Typ>maximum)
                throw new ArgumentException("Film-roll setting exceeds its supported geometry/material interval: "+key);
        }
        public static string Unit(string key)
        {
            switch(key)
            {
                case "turns":
                case "relativePermittivity": return "1";
                case "foilResistivity": return "ohm m";
                case "terminationResistance": return "ohm";
                case "maximumFrequency": return "Hz";
                case "mandrelRadius":
                case "activeWidth":
                case "filmThickness":
                case "foilThickness": return "m";
                default: throw new ArgumentException("Unknown film-roll coefficient: "+key);
            }
        }
        public static bool Supports(string definition)
        {
            return definition=="capacitor.film.polyester.generic"||definition=="capacitor.film.polypropylene.generic"
                ||definition=="capacitor.film.axial.pet.educational"||definition=="capacitor.film.axial.pp.educational"
                ||definition=="capacitor.film.radial.pet.educational"||definition=="capacitor.film.radial.pp.educational";
        }
        public void ValidateDefinition(string definition)
        {
            if(definition!=Definition) throw new ArgumentException("Film-roll identity cannot be silently remapped across package/material definitions.");
        }
        public double SpiralLength(double startRadius,double turns)
        {
            if(!double.IsFinite(startRadius)||startRadius<=0||!double.IsFinite(turns)||turns<0||turns>192)
                throw new ArgumentException("Finite positive spiral radius and bounded nonnegative turn span required.");
            if(turns==0) return 0;
            double b=Pitch/(2*Math.PI),end=startRadius+Pitch*turns;
            double startPrimitive=startRadius*Math.Sqrt(startRadius*startRadius+b*b)+b*b*Math.Asinh(startRadius/b);
            double endPrimitive=end*Math.Sqrt(end*end+b*b)+b*b*Math.Asinh(end/b);
            return (endPrimitive-startPrimitive)/(2*b);
        }
        public double FirstElectrodeLength => SpiralLength(this["mandrelRadius"].Typ,Turns);
        public double SecondElectrodeLength => SpiralLength(this["mandrelRadius"].Typ+this["foilThickness"].Typ+this["filmThickness"].Typ,Turns);
        public double ActiveInterfaceLength()
        {
            double r=this["mandrelRadius"].Typ,t=this["foilThickness"].Typ,d=this["filmThickness"].Typ;
            // The second interface has one fewer complete overlap. Counting
            // both faces for every turn would invent an outer electrode.
            return SpiralLength(r+t+d*.5,Turns)+SpiralLength(r+2*t+1.5*d,Turns-1);
        }
        public double CapacitanceFarads()
        {
            return Epsilon0*this["relativePermittivity"].Typ*this["activeWidth"].Typ*ActiveInterfaceLength()/this["filmThickness"].Typ;
        }
        public double FoilResistanceSum()
        {
            return this["foilResistivity"].Typ*(FirstElectrodeLength+SecondElectrodeLength)/(this["activeWidth"].Typ*this["foilThickness"].Typ);
        }
        public double ResistanceOhms() => FoilResistanceSum()/3+this["terminationResistance"].Typ;
        public double UniformCurrentCeilingHz() => .01/(2*Math.PI*FoilResistanceSum()*CapacitanceFarads());
        private ParameterSpec Derived(string name,string unit,double value)
        {
            var p=ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,
                "Computed from explicit retained two-foil film-roll settings under local-field/uniform-current approximations; not manufacturer calibrated"));
            double lower=double.Epsilon,upper=this["maximumFrequency"].Typ;
            foreach(var input in Parameters)
            {
                if(input.FrequencyValidity==null) continue;
                lower=Math.Max(lower,input.FrequencyValidity.Min??double.Epsilon);
                upper=Math.Min(upper,input.FrequencyValidity.Max??double.MaxValue);
            }
            if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower>=upper)
                throw new ArgumentException("Film geometry/material frequency bounds have no positive-width intersection.");
            p.ValidWithinFrequency(lower,upper);
            return p;
        }
        public ParameterSpec Primary() => Derived("C","F",CapacitanceFarads());
        public ParameterSpec Resistance() => Derived("seriesR","ohm",ResistanceOhms());
        private static void Require(ParameterSpec actual,ParameterSpec expected)
        {
            if(actual==null||actual.Name!=expected.Name||actual.Unit!=expected.Unit||actual.Min!=expected.Min||actual.Typ!=expected.Typ||actual.Max!=expected.Max
                ||actual.FrequencyValidity==null||actual.FrequencyValidity.Min!=expected.FrequencyValidity.Min||actual.FrequencyValidity.Max!=expected.FrequencyValidity.Max)
                throw new ArgumentException("Film geometry owns reference C/ESR and their frequency ceiling; independent numeric overrides or discarded validity are refused.");
        }
        public void ValidatePrimary(ParameterSpec primary) => Require(primary,Primary());
        public void RequireResistance(ParameterSpec resistance) => Require(resistance,Resistance());
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>this["maximumFrequency"].Typ||frequency>UniformCurrentCeilingHz())
                throw new InvalidOperationException("Film-roll use exceeds its explicit low-frequency approximation interval.");
            foreach(var p in Parameters)
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ)||frequency>0&&p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequency))
                    throw new InvalidOperationException("Film-roll input is outside its attributed value/frequency interval: "+p.Name);
        }
        public void ValidatePackage(PartFootprint footprint)
        {
            if(footprint==null) throw new ArgumentNullException(nameof(footprint));
            bool box=Definition.EndsWith(".generic",StringComparison.Ordinal);
            var expected=box?FootprintStyle.RadialBox:Definition.Contains(".axial.")?FootprintStyle.Axial:FootprintStyle.RadialFilmCylinder;
            if(footprint.Style!=expected||2*OuterRadius>Math.Min(footprint.BodyWidthM,footprint.BodyHeightM)*.88
                ||this["activeWidth"].Typ>footprint.BodyLengthM*.8)
                throw new ArgumentException("Physical film roll does not fit the declared package and termination clearance; no body/winding rescaling is performed.");
        }
        public PassiveModel BindPassive(PassiveModel source,PartFootprint footprint)
        {
            if(source==null||source.DoubleLayer!=null||source.Oxide!=null||source.Kind!=ElementKind.Capacitor||source.Ideal||source.Tuning!=null||source.Winding!=null||source.Layered!=null||source.NonlinearStorage!=null||source.Temperature!=null)
                throw new ArgumentException("Film roll requires a nonideal, linear-film capacitor without another geometry/nonlinear owner.");
            source.FilmRoll?.ValidateDefinition(Definition);
            ValidatePackage(footprint);
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in PassiveModel.Keys) parameters.Add(key,key=="seriesR"?Resistance():source[key]);
            return new PassiveModel(source.Kind,source.Technology,false,parameters,temperature:source.Temperature,
                leakageAcrossPrimary:source.LeakageAcrossPrimary,filmRoll:this);
        }
        public FilmRollModel With(string key,double value,Provenance provenance)
        {
            if(!_settings.ContainsKey(key)) throw new ArgumentException("Unknown film-roll design setting.");
            var values=new Dictionary<string,ParameterSpec>(_settings,StringComparer.Ordinal);
            values[key]=WoundInductorModel.Replacement(this[key],value,provenance);
            return new FilmRollModel(Definition,values);
        }
        public static FilmRollModel Educational(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("Unsupported educational film-roll identity.");
            bool pp=definition.Contains(".pp.")||definition.Contains("polypropylene");
            bool box=definition.EndsWith(".generic",StringComparison.Ordinal);
            var provenance=new Provenance(SourceKind.Estimated,
                "Explicit generic foil/film construction; no manufacturer winding, dielectric spectrum or electrode/tab qualification",null,100);
            double[] inputs={box?72:96,.0004,box?.004:.006,3e-6,1e-6,pp?2.2:3.2,2.82e-8,.02,500};
            var values=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            for(int i=0;i<Keys.Count;i++) values.Add(Keys[i],ParameterSpec.Exact(Keys[i],Unit(Keys[i]),inputs[i],provenance));
            return new FilmRollModel(definition,values);
        }
        public string Describe()
        {
            var text=new StringBuilder("TWO-FOIL SPIRAL FILM CAPACITOR — EXPLICIT APPROXIMATE CONSTRUCTION\n");
            text.Append(Definition).Append("; complete turns ").Append(Turns).Append("; roll outside radius ").Append(N(OuterRadius)).AppendLine(" m");
            text.Append("Active two-interface length ").Append(N(ActiveInterfaceLength())).Append(" m; reference C ").Append(N(CapacitanceFarads())).Append(" F; reference ESR ").Append(N(ResistanceOhms())).AppendLine(" ohm");
            text.AppendLine("A foil / film / B foil / film repeat with two independent continuous Archimedean spirals. C=epsilon*active_width/d times the integrated interface lengths. One interface overlaps N turns and the neighboring interface N-1; no fictional outer electrode is counted. Local parallel-field approximation neglects curvature correction/fringing, guarded by film thickness/minimum radius <= .02.");
            text.AppendLine("ESR=(RfoilA+RfoilB)/3 + explicit total termination resistance. The 1/3 factor assumes low-frequency uniform distributed charging with one-end tabs; it is not exact for end-spray, metallized sheet patterns, dielectric-loss dispersion or high-frequency current crowding. Supplied foil thickness and resistivity are conductor settings, not inferred from film family names.");
            text.Append("Use ceiling ").Append(N(this["maximumFrequency"].Typ)).Append(" Hz; uniform-current RC budget ").Append(N(UniformCurrentCeilingHz())).AppendLine(" Hz. This is an approximation boundary, not measured bandwidth.");
            text.AppendLine("Scene/preview exposes a winding cutaway; omitted display surfaces are still present in the electrical winding. Small thicknesses are real SI settings, not inflated active area. Generic enclosure dimensions are not manufacturer drawings. Terminal inductance, leakage and absorption remain separate equivalent branches. C and ESR are reference settings; no temperature-dependent electrode resistivity, self-heating, breakdown, mains safety, pulse rating, aging or manufacturer qualification is established.");
            text.AppendLine("Settings are fixed during a run. AC enforces the retained ceiling; a transient spectrum is not automatically band-limited by this model. Do not interpret responses to arbitrarily fast edges as a validated distributed foil/film solution.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
