using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum WoundInductorKind { LongAirSolenoid, EffectiveRod, RectangularToroid }
    public sealed partial class WoundInductorModel
    {
        public const double Mu0=1.25663706212e-6;
        public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[] {
            "turns","windingRadius","windingLength","coreInnerRadius","coreOuterRadius","coreHeight",
            "effectivePermeability","conductorDiameter","insulatedDiameter","resistivity","internalLeadLength","resistivityAlpha","copperMinimumCelsius","copperMaximumCelsius"});
        private readonly SortedDictionary<string,ParameterSpec> _parameters=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public WoundInductorKind Law { get; }
        public string Definition { get; }
        public ParameterSpec this[string key] => _parameters[key];
        public IEnumerable<ParameterSpec> Parameters => _parameters.Values;
        public int Turns => (int)this["turns"].Typ;
        public bool IsVertical => Definition=="inductor.radial.drum.generic";
        public bool IsToroid => Law==WoundInductorKind.RectangularToroid;
        public WoundInductorModel(string definition,WoundInductorKind law,IDictionary<string,ParameterSpec> parameters)
        {
            if(!Supports(definition)||KindFor(definition)!=law||parameters==null||parameters.Count!=Keys.Count)
                throw new ArgumentException("Supported physical winding identity, compatible law and all explicit settings are required.");
            Definition=definition;
            Law=law;
            foreach(string key in Keys)
            {
                if(!parameters.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)
                    ||!double.IsFinite(p.Typ)||p.Min!=p.Typ||p.Max!=p.Typ||p.Typ<0&&!key.EndsWith("Celsius",StringComparison.Ordinal)
                    ||p.Validity!=null&&!p.Validity.Contains(p.Typ))
                    throw new ArgumentException("Finite exact attributed winding setting in SI required: "+key);
                _parameters.Add(key,p);
            }
            if(this["turns"].Typ!=Math.Floor(this["turns"].Typ)||this["turns"].Typ<2||this["turns"].Typ>128)
                throw new ArgumentException("Physical winding inventory supports 2 .. 128 complete integer turns.");
            Positive("windingRadius",1e-5,.5);
            Positive("conductorDiameter",1e-6,.01);
            Positive("insulatedDiameter",1e-6,.02);
            Positive("resistivity",1e-9,1e-5);
            Positive("effectivePermeability",1,1e5);
            if(this["resistivityAlpha"].Typ>.01||this["copperMinimumCelsius"].Typ<=-273.15||this["copperMinimumCelsius"].Typ>25
                ||this["copperMaximumCelsius"].Typ<25||this["copperMaximumCelsius"].Typ>1200
                ||this["copperMaximumCelsius"].Typ<=this["copperMinimumCelsius"].Typ
                ||1+this["resistivityAlpha"].Typ*(this["copperMinimumCelsius"].Typ-25)<=0)
                throw new ArgumentException("Ambient conductor law requires nonnegative alpha <= .01/K, a positive-resistivity interval containing 25 C, and finite supported temperature bounds.");
            if(this["conductorDiameter"].Typ>this["insulatedDiameter"].Typ*.98)
                throw new ArgumentException("Insulated outside diameter must leave nonzero insulation around the bare metal.");
            if(this["internalLeadLength"].Typ>1)
                throw new ArgumentException("Internal lead setting exceeds bounded physical geometry support.");
            if(IsToroid)
            {
                Positive("coreInnerRadius",1e-5,.2);
                Positive("coreOuterRadius",1e-5,.4);
                Positive("coreHeight",1e-5,.2);
                if(this["coreOuterRadius"].Typ<=this["coreInnerRadius"].Typ||this["windingLength"].Typ!=0)
                    throw new ArgumentException("Ungapped rectangular toroid requires ordered core radii, explicit height, zero axial length; a discrete gap is not supported.");
                double radial=.5*(this["coreOuterRadius"].Typ-this["coreInnerRadius"].Typ)+this["insulatedDiameter"].Typ;
                double axial=.5*this["coreHeight"].Typ+this["insulatedDiameter"].Typ;
                double expected=.5*(this["coreOuterRadius"].Typ+this["coreInnerRadius"].Typ);
                if(Math.Abs(this["windingRadius"].Typ-expected)>1e-14||radial>=expected)
                    throw new ArgumentException("Toroid winding major radius must equal the core mean radius and leave its central bore open.");
                double boreRadius=expected-radial;
                if(2*boreRadius*Math.Sin(WoundInductorGeometry.WindingSweep/(2*Turns))<this["insulatedDiameter"].Typ*1.15
                    ||axial<=0)
                    throw new ArgumentException("Single-layer toroid turns would collide at the bore; reduce turns or insulated wire diameter.");
            }
            else
            {
                Positive("windingLength",1e-5,1);
                if(this["windingRadius"].Typ<=this["insulatedDiameter"].Typ*.5)
                    throw new ArgumentException("Axial winding tube must leave a positive central bore; its outside wire radius cannot consume the helix centerline radius.");
                if(this["coreInnerRadius"].Typ!=0||this["coreHeight"].Typ!=0)
                    throw new ArgumentException("Axial educational winding has no annular bore, core-height coefficient; a discrete gap is not supported.");
                if(this["insulatedDiameter"].Typ*Turns>this["windingLength"].Typ*.85)
                    throw new ArgumentException("Single-layer axial winding pitch must leave explicit insulation clearance.");
                if(Law==WoundInductorKind.LongAirSolenoid)
                {
                    if(this["effectivePermeability"].Typ!=1||this["coreOuterRadius"].Typ!=0||this["windingLength"].Typ<10*this["windingRadius"].Typ)
                        throw new ArgumentException("Long-solenoid mean-field law requires air permeability, no hidden core and length/radius >= 10; finite-end correction is not invented.");
                }
                else
                {
                    Positive("coreOuterRadius",1e-5,.4);
                    if(this["coreOuterRadius"].Typ+this["insulatedDiameter"].Typ*.5>=this["windingRadius"].Typ)
                        throw new ArgumentException("Rod must fit inside the actual winding; effective permeability includes supplied demagnetizing/return-path approximation.");
                }
            }
            if(!double.IsFinite(InductanceHenries())||InductanceHenries()<=0||!double.IsFinite(ResistanceOhms())||ResistanceOhms()<=0)
                throw new ArgumentException("Geometry-derived inductance/resistance exceeds finite positive support.");
        }
        private void Positive(string key,double minimum,double maximum)
        {
            double value=this[key].Typ;
            if(value<minimum||value>maximum) throw new ArgumentException("Winding setting outside supported geometric/material interval: "+key);
        }
        public static string Unit(string key)
        {
            if(key=="turns"||key=="effectivePermeability") return "1";
            if(key=="resistivity") return "ohm m";
            if(key=="resistivityAlpha") return "1/K";
            if(key=="copperMinimumCelsius"||key=="copperMaximumCelsius") return "degC";
            if(!ContainsKey(key)) throw new ArgumentException("Unknown physical winding coefficient: "+key);
            return "m";
        }
        private static bool ContainsKey(string key)
        {
            foreach(string candidate in Keys) if(candidate==key) return true;
            return false;
        }
        public static bool Supports(string definition)
        {
            return definition=="inductor.air.solenoid.educational"||definition=="inductor.ferrite.rod.educational"
                ||definition=="inductor.ferrite.toroid.educational"||definition=="inductor.powder.toroid.educational"
                ||definition=="inductor.toroid.generic"||definition=="inductor.wirewound"||definition=="inductor.radial.drum.generic";
        }
        public static WoundInductorKind KindFor(string definition)
        {
            if(!Supports(definition)) throw new ArgumentException("This geometry law does not support the requested winding definition.");
            return definition=="inductor.air.solenoid.educational"?WoundInductorKind.LongAirSolenoid:
                definition=="inductor.ferrite.rod.educational"||definition=="inductor.wirewound"||definition=="inductor.radial.drum.generic"?WoundInductorKind.EffectiveRod:WoundInductorKind.RectangularToroid;
        }
        public void ValidateDefinition(string definition)
        {
            if(definition!=Definition) throw new ArgumentException("Physical winding definition cannot be silently remapped across core/package identities.");
        }
        public double InductanceHenries()
        {
            double n=Turns,mu=this["effectivePermeability"].Typ;
            if(IsToroid)
                return Mu0*mu*n*n*this["coreHeight"].Typ/(2*Math.PI)*Math.Log(this["coreOuterRadius"].Typ/this["coreInnerRadius"].Typ);
            double radius=Law==WoundInductorKind.LongAirSolenoid?this["windingRadius"].Typ:this["coreOuterRadius"].Typ;
            return Mu0*mu*n*n*Math.PI*radius*radius/this["windingLength"].Typ;
        }
        public double WindingLengthMetres()
        {
            if(!IsToroid)
            {
                double circumference=2*Math.PI*this["windingRadius"].Typ*Turns;
                return Math.Sqrt(circumference*circumference+Math.Pow(this["windingLength"].Typ,2));
            }
            // Composite Simpson integration of the same smooth centerline
            // used by geometry, not circumference times an exterior diameter.
            int intervals=Turns*128;
            double sum=ToroidSpeed(0)+ToroidSpeed(1);
            for(int i=1;i<intervals;i++) sum+=(i%2==0?2:4)*ToroidSpeed(i/(double)intervals);
            return sum/(3*intervals);
        }
        private double ToroidSpeed(double t)
        {
            double major=this["windingRadius"].Typ;
            var cross=WoundInductorGeometry.CrossSection(this,t*Turns);
            double around=(major+cross.X)*WoundInductorGeometry.WindingSweep;
            double across=CrossSectionPerimeter()*Turns;
            return Math.Sqrt(around*around+across*across);
        }
        public double CrossSectionPerimeter()
        {
            if(!IsToroid) throw new InvalidOperationException("Rectangular core perimeter applies only to a toroidal winding.");
            return 2*(this["coreOuterRadius"].Typ-this["coreInnerRadius"].Typ)+2*this["coreHeight"].Typ+2*Math.PI*this["insulatedDiameter"].Typ;
        }
        public double TotalConductorLengthMetres() => WindingLengthMetres()+this["internalLeadLength"].Typ;
        public double BareConductorArea() => Math.PI*Math.Pow(this["conductorDiameter"].Typ,2)*.25;
        public double ResistanceOhms() => this["resistivity"].Typ*TotalConductorLengthMetres()/BareConductorArea();
        public double ResistanceOhmsAtAmbient(double ambient)
        {
            if(!double.IsFinite(ambient)||ambient<this["copperMinimumCelsius"].Typ||ambient>this["copperMaximumCelsius"].Typ)
                throw new ArgumentException("Ambient is outside the explicit winding resistivity interval; no extrapolated copper resistance is used.");
            double factor=1+this["resistivityAlpha"].Typ*(ambient-25);
            double value=ResistanceOhms()*factor;
            if(!double.IsFinite(value)||value<=0) throw new InvalidOperationException("Ambient conductor law gives nonpositive/nonfinite resistance.");
            return value;
        }
        public ParameterSpec ResistanceAtAmbient(double ambient)
        {
            return AttributedDerived("seriesR","ohm",ResistanceOhmsAtAmbient(ambient),"ambient-adjusted conductor resistance at imposed temperature "+N(ambient)+" C");
        }
        public void RequireAmbientResistance(ParameterSpec parameter,double ambient)
        {
            double value=ResistanceOhmsAtAmbient(ambient);
            if(parameter==null||parameter.Unit!="ohm"||parameter.Min!=value||parameter.Typ!=value||parameter.Max!=value)
                throw new ArgumentException("Compiled winding resistance does not match reference geometry and the explicit ambient resistivity law.");
            RequireBand(parameter,ResistanceAtAmbient(ambient));
        }
        private Provenance Derived(string quantity)
        {
            return new Provenance(SourceKind.UserDefined,"Computed "+quantity+" from retained explicit winding geometry/material settings; no manufacturer calibration or zero manufacturing uncertainty");
        }
        public ParameterSpec Primary() => AttributedDerived("L","H",InductanceHenries(),"small-signal inductance");
        public ParameterSpec Resistance() => AttributedDerived("seriesR","ohm",ResistanceOhms(),"25 C copper-path resistance");
        private ParameterSpec AttributedDerived(string name,string unit,double value,string quantity)
        {
            var result=ParameterSpec.Exact(name,unit,value,Derived(quantity));
            bool bounded=false;
            double minimum=double.Epsilon,maximum=double.MaxValue;
            foreach(var input in Parameters)
            {
                if(input.FrequencyValidity==null) continue;
                bounded=true;
                minimum=Math.Max(minimum,input.FrequencyValidity.Min??double.Epsilon);
                maximum=Math.Min(maximum,input.FrequencyValidity.Max??double.MaxValue);
            }
            if(bounded)
            {
                if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum)
                    throw new ArgumentException("Physical winding input frequency intervals have no supported positive-width intersection.");
                result.ValidWithinFrequency(minimum,maximum);
            }
            return result;
        }
        private static void RequireBand(ParameterSpec actual,ParameterSpec expected)
        {
            var a=actual.FrequencyValidity;
            var b=expected.FrequencyValidity;
            if(a==null&&b!=null||a!=null&&b==null||a!=null&&b!=null&&(a.Min!=b.Min||a.Max!=b.Max))
                throw new ArgumentException("Derived winding coefficient must retain the intersection of attributed geometry/material frequency bounds.");
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0)
                throw new ArgumentException("Finite nonnegative winding-use frequency required.");
            foreach(var p in Parameters)
            {
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ))
                    throw new InvalidOperationException("Winding input is outside its attributed value range: "+p.Name);
                if(frequency>0&&p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequency))
                    throw new InvalidOperationException("Winding input is outside its attributed frequency range: "+p.Name);
            }
        }
        public void ValidatePrimary(ParameterSpec primary)
        {
            if(primary==null||primary.Name!="L"||primary.Unit!="H"||primary.Min!=InductanceHenries()||primary.Typ!=primary.Min||primary.Max!=primary.Min)
                throw new ArgumentException("Physical winding geometry owns small-signal L; an independent nominal override would be inconsistent.");
            RequireBand(primary,Primary());
        }
        public void RequireResistance(ParameterSpec resistance)
        {
            double expected=ResistanceOhms();
            if(resistance==null||resistance.Unit!="ohm"||resistance.Min!=expected||resistance.Typ!=expected||resistance.Max!=expected)
                throw new ArgumentException("Physical conductor geometry owns DCR; edit bare diameter, resistivity or conductor path instead of overriding seriesR.");
            RequireBand(resistance,Resistance());
        }
        public PassiveModel BindPassive(PassiveModel source,PartFootprint footprint)
        {
            if(source==null||source.Construction!=null||source.Kind!=ElementKind.Inductor||source.Ideal||source.Tuning!=null)
                throw new ArgumentException("Physical winding needs a standalone nonideal inductor equivalent, not a tuned/multiwinding assembly.");
            source.Winding?.ValidateDefinition(Definition);
            ValidatePackage(footprint);
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in PassiveModel.Keys) parameters.Add(key,key=="seriesR"?Resistance():source[key]);
            return new PassiveModel(source.Kind,source.Technology,false,parameters,source.Thermal,source.Temperature,source.NonlinearStorage,
                source.LeakageAcrossPrimary,winding:this);
        }
        public WoundInductorModel With(string key,double value,Provenance provenance)
        {
            if(!ContainsKey(key)) throw new ArgumentException("Unknown physical winding setting.");
            var parameters=new Dictionary<string,ParameterSpec>(_parameters,StringComparer.Ordinal);
            parameters[key]=Replacement(this[key],value,provenance);
            if(IsToroid&&(key=="coreOuterRadius"||key=="coreInnerRadius"))
                parameters["windingRadius"]=Replacement(this["windingRadius"],.5*(parameters["coreOuterRadius"].Typ+parameters["coreInnerRadius"].Typ),provenance);
            return new WoundInductorModel(Definition,Law,parameters);
        }
        public static ParameterSpec Replacement(ParameterSpec original,double value,Provenance provenance)
        {
            if(original==null) throw new ArgumentNullException(nameof(original));
            if(value==original.Typ) return original;
            var result=ParameterSpec.Exact(original.Name,original.Unit,value,provenance);
            result.Validity=original.Validity;
            if(original.FrequencyValidity!=null)
                result.ValidWithinFrequency(original.FrequencyValidity.Min??double.Epsilon,original.FrequencyValidity.Max??double.MaxValue);
            return result;
        }
        public static WoundInductorModel Educational(string definition)
        {
            var law=KindFor(definition);
            bool toroid=law==WoundInductorKind.RectangularToroid;
            bool air=law==WoundInductorKind.LongAirSolenoid;
            bool powder=definition=="inductor.powder.toroid.educational";
            var p=new Provenance(SourceKind.Estimated,"Explicit educational physical winding; no manufacturer dimensions, winding drawing, measured permeability or copper purity certification",null,100);
            double[] values=toroid?new[] {32.0,.0035,0,.002,.005,.003,powder?35:150,.00012,.00015,1.758e-8,.025,.00393,-20,70}:
                new[] {air?40.0:40,air?.0005:.0015,air?.006:.008,0,air?0:.001,0,air?1:12,air?.00008:.00012,air?.00010:.00015,1.758e-8,.02,.00393,-20,70};
            if(definition=="inductor.toroid.generic")
                values=new[] {24.0,.0025,0,.0015,.0035,.0025,120,.00012,.00015,1.758e-8,.025,.00393,-20,70};
            if(definition=="inductor.wirewound")
                values=new[] {24.0,.0013,.005,0,.0009,0,10,.00010,.00013,1.758e-8,.015,.00393,-20,70};
            if(definition=="inductor.radial.drum.generic")
                values=new[] {24.0,.0015,.005,0,.001,0,12,.00010,.00013,1.758e-8,.04,.00393,-20,70};
            var settings=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            for(int i=0;i<Keys.Count;i++) settings.Add(Keys[i],ParameterSpec.Exact(Keys[i],Unit(Keys[i]),values[i],p));
            return new WoundInductorModel(definition,law,settings);
        }
        public string Describe()
        {
            var text=new StringBuilder("PHYSICAL SINGLE-LAYER WINDING — CONDITIONAL EDUCATIONAL FIELD APPROXIMATION\n");
            text.Append(Definition).Append("; law ").AppendLine(Law.ToString());
            text.Append("Integer turns ").Append(Turns).Append("; smooth winding length ").Append(N(WindingLengthMetres())).Append(" m; total conductor including internal terminations/reserve ").Append(N(TotalConductorLengthMetres())).AppendLine(" m");
            text.Append("Bare copper area ").Append(N(BareConductorArea())).Append(" m2; low-current L ").Append(N(InductanceHenries())).Append(" H; reference DCR ").Append(N(ResistanceOhms())).AppendLine(" ohm at 25 C");
            text.AppendLine(IsToroid?"Rectangular ungapped toroidal core: L=mu*N^2*h*ln(ro/ri)/(2*pi), uniform circumferential field, no leakage/fringing. Supplied mu is an effective low-field constant, not a measured frequency-dependent material spectrum.":
                Law==WoundInductorKind.LongAirSolenoid?"Long air solenoid: L=mu0*N^2*pi*r^2/length. The aspect-ratio guard limits end effects but does not remove them; no Nagaoka correction, mutual extraction or calibrated absolute accuracy is claimed.":
                "Rod: L=mu0*mu_effective*N^2*A_core/length. Effective mu explicitly includes the owner's demagnetizing/return-field approximation; it is not intrinsic bulk ferrite permeability and is not extracted from the illustrated exterior rod.");
            text.AppendLine("DCR=rho*conductor_length/bare_area. Enamel outside diameter controls packing and drawing, not conducting area. The model counts internal termination allowance and separately labels reserve; external breadboard/lead/contact resistance is not extracted. Resistivity is retained at 25 C. A separate explicit linear alpha applies the imposed ambient to DCR within its retained interval; optional L ambient law changes magnetic storage independently. Neither law implements self-heating, temperature gradients, thermal expansion or skin/proximity loss.");
            text.AppendLine("Optional existing reversible saturation changes differential L around this geometric low-current value; its knee remains an explicit empirical current coefficient, not a geometry-derived Bsat or hysteresis loop. Core-loss resistance and terminal capacitance remain separate equivalent coefficients. No manufacturer qualification, distributed electromagnetic solve, self-heating, breakdown or current rating is established.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
