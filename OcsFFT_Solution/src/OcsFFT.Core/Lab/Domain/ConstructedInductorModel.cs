using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum ConstructedInductorKind { ClosedCylindricalReturn, LaminatedFrame, PrintedAxialStack }
    public sealed class ConstructedInductorModel
    {
        public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[] {
            "turns","centreRadius","windingRadius","windingLength","returnInnerRadius","returnOuterRadius","yokeThickness","totalGap",
            "relativePermeability","stackingFraction","conductorWidth","conductorThickness","insulationThickness","resistivity",
            "internalLeadLength","resistivityAlpha","minimumCelsius","maximumCelsius","maximumFrequency"});
        private readonly SortedDictionary<string,ParameterSpec> _inputs=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public string Definition { get; }
        public ConstructedInductorKind Law { get; }
        public bool IsPrinted => Law==ConstructedInductorKind.PrintedAxialStack;
        public bool IsFrame => Law==ConstructedInductorKind.LaminatedFrame;
        public bool IsCarrier => Definition.Contains("carrier");
        public int Turns => (int)this["turns"].Typ;
        public ParameterSpec this[string key] => _inputs[key];
        public IEnumerable<ParameterSpec> Parameters => _inputs.Values;
        public double CentreArea => IsPrinted?.5*Math.Pow(this["windingRadius"].Typ,2)*(2*Math.PI-ConstructedInductorGeometry.PrintedSectorRadians+Math.Sin(ConstructedInductorGeometry.PrintedSectorRadians)):(IsFrame?4:Math.PI)*Math.Pow(this["centreRadius"].Typ,2)*this["stackingFraction"].Typ;
        public double ReturnArea => IsFrame?4*(Math.Pow(this["returnOuterRadius"].Typ,2)-Math.Pow(this["returnInnerRadius"].Typ,2))*this["stackingFraction"].Typ:
            Math.PI*(Math.Pow(this["returnOuterRadius"].Typ,2)-Math.Pow(this["returnInnerRadius"].Typ,2));
        public double AxialConductorSpan => this["windingLength"].Typ-this["conductorThickness"].Typ-2*this["insulationThickness"].Typ;
        public double CentrePath => this["windingLength"].Typ;
        public double YokeMeanLength => this["returnInnerRadius"].Typ-this["centreRadius"].Typ;
        public double YokeArea => (IsFrame?8:2*Math.PI)*(this["centreRadius"].Typ+this["returnInnerRadius"].Typ)*.5*this["yokeThickness"].Typ*this["stackingFraction"].Typ;
        public double CentreReluctance => IsPrinted?0:(CentrePath-this["totalGap"].Typ)/(WoundInductorModel.Mu0*this["relativePermeability"].Typ*CentreArea);
        public double ReturnReluctance => IsPrinted?0:CentrePath/(WoundInductorModel.Mu0*this["relativePermeability"].Typ*ReturnArea);
        public double YokesReluctance => IsPrinted?0:2*YokeMeanLength/(WoundInductorModel.Mu0*this["relativePermeability"].Typ*YokeArea);
        public double GapReluctance => IsPrinted?0:this["totalGap"].Typ/(WoundInductorModel.Mu0*CentreArea);
        public double TotalReluctance => CentreReluctance+ReturnReluctance+YokesReluctance+GapReluctance;
        public double ConductorFrequencyCeiling => this["resistivity"].Typ*(1+this["resistivityAlpha"].Typ*(this["minimumCelsius"].Typ-25))/(Math.PI*WoundInductorModel.Mu0*Math.Pow(5*Math.Max(this["conductorWidth"].Typ,this["conductorThickness"].Typ),2));
        public double Height => this["windingLength"].Typ+2*this["yokeThickness"].Typ;
        public double Radius => IsPrinted?this["windingRadius"].Typ+3*this["conductorWidth"].Typ:this["returnOuterRadius"].Typ;
        public ConstructedInductorModel(string definition,IDictionary<string,ParameterSpec> inputs)
        {
            if(!Supports(definition)||inputs==null||inputs.Count!=Keys.Count) throw new ArgumentException("Supported constructed inductor identity and all explicit SI inputs required.");
            Definition=definition;
            Law=definition=="inductor.multilayer.rf.carrier.educational"?ConstructedInductorKind.PrintedAxialStack:
                definition=="inductor.laminated.choke.educational"?ConstructedInductorKind.LaminatedFrame:ConstructedInductorKind.ClosedCylindricalReturn;
            foreach(string key in Keys)
            {
                if(!inputs.TryGetValue(key,out var p)||p==null||p.Name!=key||p.Unit!=Unit(key)||!double.IsFinite(p.Typ)||p.Min!=p.Typ||p.Max!=p.Typ||p.Validity!=null&&!p.Validity.Contains(p.Typ))
                    throw new ArgumentException("Finite exact attributed constructed-inductor setting required: "+key);
                _inputs.Add(key,p);
            }
            Bound("turns",2,128); if(Turns!=this["turns"].Typ) throw new ArgumentException("Complete integer conductor turns required.");
            Bound("windingRadius",1e-5,.1); Bound("windingLength",1e-4,.2);
            Bound("conductorWidth",1e-6,.002); Bound("conductorThickness",1e-6,.002);
            Bound("insulationThickness",1e-6,.001); Bound("resistivity",1e-9,1e-5);
            Bound("relativePermeability",1,1e5); Bound("stackingFraction",.1,1);
            Bound("internalLeadLength",0,1); Bound("resistivityAlpha",0,.01);
            Bound("minimumCelsius",-100,25); Bound("maximumCelsius",25,300);
            Bound("maximumFrequency",.001,1e9);
            if(this["maximumCelsius"].Typ<=this["minimumCelsius"].Typ||1+this["resistivityAlpha"].Typ*(this["minimumCelsius"].Typ-25)<=0)
                throw new ArgumentException("Conductor ambient law requires a nonzero interval including 25 C and positive resistivity throughout.");
            double pitch=AxialConductorSpan/Turns;
            if(pitch<this["conductorThickness"].Typ+2.5*this["insulationThickness"].Typ)
                throw new ArgumentException("Axial layer pitch cannot fit conductor and retained interlayer insulation clearance.");
            if(IsPrinted)
            {
                foreach(string key in new[] {"centreRadius","returnInnerRadius","returnOuterRadius","yokeThickness","totalGap"})
                    if(this[key].Typ!=0) throw new ArgumentException("Printed nonmagnetic axial stack cannot hide a magnetic core, yoke or gap.");
                if(this["relativePermeability"].Typ!=1||this["stackingFraction"].Typ!=1||AxialConductorSpan<10*this["windingRadius"].Typ)
                    throw new ArgumentException("Printed axial long-solenoid approximation requires nonmagnetic dielectric and length/radius >= 10. A short planar spiral is not this law.");
                double viaEnvelope=Math.Max(this["conductorWidth"].Typ,this["conductorThickness"].Typ)+2*this["insulationThickness"].Typ;
                if(pitch<2*viaEnvelope||2*this["windingRadius"].Typ*Math.Sin(ConstructedInductorGeometry.PrintedSectorRadians*.5)<=viaEnvelope)
                    throw new ArgumentException("Printed stack needs separated start/end vias and a mid-layer bridge with explicit clearance from both neighboring conductor planes.");
                if(this["conductorWidth"].Typ>this["windingRadius"].Typ*.2)
                    throw new ArgumentException("Printed narrow-track approximation requires track width <= 20 percent of mean turn radius.");
            }
            else
            {
                Bound("centreRadius",1e-5,.1); Bound("returnInnerRadius",1e-5,.15); Bound("returnOuterRadius",1e-5,.2);
                Bound("yokeThickness",1e-5,.05); Bound("totalGap",0,.01);
                double radial=this["conductorWidth"].Typ*.5+this["insulationThickness"].Typ;
                if(this["centreRadius"].Typ*(IsFrame?Math.Sqrt(2):1)>=this["windingRadius"].Typ-radial||this["returnInnerRadius"].Typ<=this["windingRadius"].Typ+radial
                    ||this["returnOuterRadius"].Typ<=this["returnInnerRadius"].Typ)
                    throw new ArgumentException("Centre limb, insulated winding window and outer return must be nonintersecting and ordered.");
                if(this["totalGap"].Typ>Math.Min(this["centreRadius"].Typ*.1,CentrePath*.1))
                    throw new ArgumentException("Total centre-limb gap exceeds small-gap/no-fringing approximation; no automatic fringing factor is invented.");
                if(!IsFrame&&this["stackingFraction"].Typ!=1)
                    throw new ArgumentException("Stacking fraction belongs to the explicit laminated construction, not a hidden porosity correction for a cylindrical body.");
            }
            if(!double.IsFinite(InductanceHenries())||InductanceHenries()<=0||!double.IsFinite(ResistanceOhms())||ResistanceOhms()<=0)
                throw new ArgumentException("Constructed magnetic/conductor arithmetic must remain finite and positive.");
            if(this["maximumFrequency"].Typ>ConductorFrequencyCeiling)
                throw new ArgumentException("Declared use exceeds the conservative nonmagnetic-conductor uniform-current interval (skin depth >= five maximum trace dimensions); skin/proximity extraction is not implemented.");
            Primary();
        }
        private void Bound(string key,double min,double max)
        {
            if(this[key].Typ<min||this[key].Typ>max) throw new ArgumentException("Constructed-inductor setting outside supported interval: "+key);
        }
        public static bool Supports(string definition)
        {
            return definition=="inductor.ferrite.bobbin.educational"||definition=="inductor.laminated.choke.educational"
                ||definition=="inductor.smd.ferrite.carrier.educational"||definition=="inductor.smd.composite.carrier.educational"
                ||definition=="inductor.multilayer.rf.carrier.educational";
        }
        public static string Unit(string key)
        {
            switch(key)
            {
                case "turns": case "relativePermeability": case "stackingFraction": return "1";
                case "resistivity": return "ohm m";
                case "resistivityAlpha": return "1/K";
                case "minimumCelsius": case "maximumCelsius": return "degC";
                case "maximumFrequency": return "Hz";
                default:
                    foreach(string candidate in Keys) if(key==candidate) return "m";
                    throw new ArgumentException("Unknown constructed-inductor input: "+key);
            }
        }
        public double InductanceHenries()
        {
            return IsPrinted?WoundInductorModel.Mu0*Turns*Turns*CentreArea/AxialConductorSpan:Turns*Turns/TotalReluctance;
        }
        public double BareConductorArea() => this["conductorWidth"].Typ*this["conductorThickness"].Typ;
        public double WindingLengthMetres()
        {
            if(IsPrinted) return ConstructedInductorGeometry.PrintedLength(this);
            double circumference=2*Math.PI*this["windingRadius"].Typ*Turns;
            return Math.Sqrt(circumference*circumference+AxialConductorSpan*AxialConductorSpan);
        }
        public double TotalConductorLengthMetres() => WindingLengthMetres()+this["internalLeadLength"].Typ;
        public double ResistanceOhms() => this["resistivity"].Typ*TotalConductorLengthMetres()/BareConductorArea();
        public double ResistanceOhmsAtAmbient(double ambient)
        {
            if(!double.IsFinite(ambient)||ambient<this["minimumCelsius"].Typ||ambient>this["maximumCelsius"].Typ)
                throw new ArgumentException("Constructed conductor ambient outside retained positive-resistivity interval.");
            return ResistanceOhms()*(1+this["resistivityAlpha"].Typ*(ambient-25));
        }
        private ParameterSpec Derived(string name,string unit,double value)
        {
            var result=ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Computed from retained constructed-inductor SI magnetic/conductor inputs; no manufacturer calibration"));
            double low=double.Epsilon,high=this["maximumFrequency"].Typ;
            foreach(var p in Parameters)
            {
                low=Math.Max(low,p.FrequencyValidity?.Min??double.Epsilon); high=Math.Min(high,p.FrequencyValidity?.Max??double.MaxValue);
            }
            if(low>=high) throw new ArgumentException("Constructed-inductor material frequency intervals have no positive-width intersection.");
            return result.ValidWithinFrequency(low,high);
        }
        public ParameterSpec Primary() => Derived("L","H",InductanceHenries());
        public ParameterSpec Resistance() => Derived("seriesR","ohm",ResistanceOhms());
        public ParameterSpec ResistanceAtAmbient(double ambient) => Derived("seriesR","ohm",ResistanceOhmsAtAmbient(ambient));
        private static void Require(ParameterSpec actual,ParameterSpec expected)
        {
            if(actual==null||actual.Unit!=expected.Unit||actual.Min!=expected.Min||actual.Typ!=expected.Typ||actual.Max!=expected.Max||actual.FrequencyValidity==null
                ||actual.FrequencyValidity.Min!=expected.FrequencyValidity.Min||actual.FrequencyValidity.Max!=expected.FrequencyValidity.Max)
                throw new ArgumentException("Constructed-inductor L/DCR must match retained geometry/material law and its frequency interval.");
        }
        public void ValidatePrimary(ParameterSpec p) => Require(p,Primary());
        public void RequireResistance(ParameterSpec p) => Require(p,Resistance());
        public void RequireAmbientResistance(ParameterSpec p,double ambient) => Require(p,ResistanceAtAmbient(ambient));
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>0&&!Primary().FrequencyValidity.Contains(frequency))
                throw new InvalidOperationException("Constructed-inductor frequency outside retained effective-material interval; no skin/proximity/core-loss spectrum is extrapolated.");
        }
        public void ValidateDefinition(string definition)
        {
            if(definition!=Definition) throw new ArgumentException("Constructed-inductor magnetic path cannot be remapped to another package identity.");
        }
        public void ValidatePackage(PartFootprint f)
        {
            if(f==null) throw new ArgumentNullException(nameof(f));
            var style=IsPrinted?FootprintStyle.SmdChipCarrier:IsCarrier?FootprintStyle.SmdShieldedCarrier:IsFrame?FootprintStyle.LaminatedChoke:FootprintStyle.Bobbin;
            if(f.Style!=style||Radius*2>Math.Min(f.BodyLengthM,f.BodyWidthM)*.8||Height>f.BodyHeightM*(IsCarrier?.6:.85))
                throw new ArgumentException("Retained core/printed stack and winding do not fit their actual package/carrier envelope; no automatic scaling.");
            if(this["internalLeadLength"].Typ+1e-12<ConstructedInductorGeometry.MinimumLeadLength(this,f))
                throw new ArgumentException("Explicit internal conductor allowance is shorter than drawn conductor-to-pin routes.");
        }
        public PassiveModel BindPassive(PassiveModel source,PartFootprint footprint)
        {
            if(source==null||source.Ideal||source.Kind!=ElementKind.Inductor||source.Winding!=null||source.Tuning!=null)
                throw new ArgumentException("Constructed inductor needs a standalone nonideal inductor with no other geometry owner.");
            source.Construction?.ValidateDefinition(Definition); ValidatePackage(footprint);
            if(IsPrinted&&(source.NonlinearStorage!=null||source.Temperature!=null))
                throw new ArgumentException("Nonmagnetic printed stack has no core-saturation or extracted magnetic ambient law.");
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in PassiveModel.Keys) parameters.Add(key,key=="seriesR"?Resistance():source[key]);
            return new PassiveModel(source.Kind,source.Technology,false,parameters,source.Thermal,source.Temperature,source.NonlinearStorage,source.LeakageAcrossPrimary,construction:this);
        }
        public ConstructedInductorModel With(string key,double value,Provenance provenance)
        {
            if(!_inputs.ContainsKey(key)) throw new ArgumentException("Unknown constructed-inductor setting.");
            var inputs=new Dictionary<string,ParameterSpec>(_inputs,StringComparer.Ordinal); inputs[key]=WoundInductorModel.Replacement(this[key],value,provenance);
            return new ConstructedInductorModel(Definition,inputs);
        }
        public static ConstructedInductorModel Educational(string definition)
        {
            bool printed=definition=="inductor.multilayer.rf.carrier.educational",carrier=definition.Contains("carrier"),frame=definition=="inductor.laminated.choke.educational";
            bool composite=definition=="inductor.smd.composite.carrier.educational";
            double[] values=printed?new[] {12.0,0,.00008,.0012,0,0,0,0,1,1,.00001,.00001,.00001,2e-8,.025,.0038,-20,70,1e6}:
                carrier?new[] {12.0,.0007,.0012,.002,.0017,.0023,.0004,.00002,composite?30:300,1,.00012,.00010,.000015,1.758e-8,.04,.00393,-20,70,1e4}:
                new[] {24.0,frame?.0013:.0015,.0022,.006,.003,.0038,.001,.00003,frame?500:200,frame?.92:1,.00015,.00015,.00002,1.758e-8,.06,.00393,-20,70,1000};
            var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            var p=new Provenance(SourceKind.Estimated,"Educational explicit effective closed magnetic path/printed axial conductor stack; no manufacturer winding, material B-H or fabrication qualification",null,100);
            for(int i=0;i<Keys.Count;i++) inputs.Add(Keys[i],ParameterSpec.Exact(Keys[i],Unit(Keys[i]),values[i],p));
            return new ConstructedInductorModel(definition,inputs);
        }
        public string Describe()
        {
            var text=new StringBuilder("CONSTRUCTED INDUCTOR — STATIC REFERENCE GEOMETRY\n");
            text.Append(Definition).Append("; law ").AppendLine(Law.ToString());
            text.Append("Complete turns ").Append(Turns).Append("; winding length ").Append(N(WindingLengthMetres())).Append(" m; explicit internal conductor allowance ").Append(N(this["internalLeadLength"].Typ)).AppendLine(" m");
            text.Append("Reference L ").Append(N(InductanceHenries())).Append(" H; DCR25 ").Append(N(ResistanceOhms())).AppendLine(" ohm");
            text.AppendLine(IsPrinted?"Nonmagnetic printed long axial stack: each planar conductor arc and interlayer bridge/via is retained in conductor length. L=mu0*N^2*enclosedTurnArea/activeAxialSpan, constrained to a long narrow-track stack, not a short planar spiral, an RF de-embedding or electromagnetic extraction.":
                "Closed centre-limb/outer-return/yoke series reluctance: L=N^2/(Rcentre+Rreturn+Ryokes+Rgap). R=l/(mu*A); total explicit centre gap uses mu0. Cylindrical yokes use mean radial path/area; the laminated square frame uses explicit square centre/return areas and a mean transverse yoke path, not an exact E/I corner/fringing field solution.");
            if(!IsPrinted) text.Append("Centre / return / yokes / gap reluctance ").Append(N(CentreReluctance)).Append(" / ").Append(N(ReturnReluctance)).Append(" / ").Append(N(YokesReluctance)).Append(" / ").Append(N(GapReluctance)).AppendLine(" A turn/Wb");
            text.AppendLine("Supplied effective permeability includes any homogenized composite/distributed microscopic gap response; only the explicit centre gap is spatially drawn. Lamination stacking fraction reduces retained iron area; it does not create an eddy-current or hysteresis loss law. Closed paths assume common flux, negligible leakage and small-gap fringing; no FEM field or current/safe-flux rating is established.");
            text.AppendLine("DCR uses rectangular metal area, not insulation area. Printed bridge/via metal is assigned the same explicit effective cross section; no process-specific via resistance is inferred. Resistivity is retained at 25 C with an explicit bounded ambient alpha law, not self-heating. Independent equivalent core loss/shunt C/lead L and existing reversible saturation remain separately declared; saturation knee is not derived from the drawn core or a measured B-H curve.");
            text.Append("Conservative nonmagnetic-metal uniform-current ceiling ").Append(N(ConductorFrequencyCeiling)).AppendLine(" Hz; this does not qualify core dispersion or proximity loss.");
            text.AppendLine("Geometry is fixed during runs. Independent complete-turn designs are not mechanical motion or manufacturing tolerances. No manufacturer calibration, skin/proximity loss spectrum, local nonlinear field, thermal balance, aging, breakdown, lifetime or voltage/current rating. Declared frequency intervals are supplied input scope, not automatically measured broadband validity.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
