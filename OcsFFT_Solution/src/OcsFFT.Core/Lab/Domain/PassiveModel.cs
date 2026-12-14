using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Immutable, attributed lumped passive equivalent model. These are
    /// explicit equivalent-circuit coefficients, not a universal material law.</summary>
    public sealed class PassiveModel
    {
        public static readonly IReadOnlyList<string> Keys=Array.AsReadOnly(new[]{"seriesR","seriesL","parallelC","parallelR","absorptionR","absorptionC","tcr"});
        private readonly SortedDictionary<string,ParameterSpec> _parameters=new SortedDictionary<string,ParameterSpec>(StringComparer.Ordinal);
        public MechanicalTuningModel Tuning { get; }
        public WoundInductorModel Winding { get; }
        public ConstructedInductorModel Construction { get; }
        public FilmRollModel FilmRoll { get; }
        public LayeredCapacitorModel Layered { get; }
        public OxideCapacitorModel Oxide { get; }
        public DoubleLayerCapacitorModel DoubleLayer { get; }
        public ResistorThermalModel Thermal { get; }
        public PassiveTemperatureModel Temperature { get; }
        public NonlinearStorageModel NonlinearStorage { get; }
        public string Technology { get; }
        public bool Ideal { get; }
        public bool LeakageAcrossPrimary { get; }
        public ElementKind Kind { get; }
        public ParameterSpec this[string key] { get { return _parameters[key]; } }
        public IEnumerable<ParameterSpec> Parameters { get { return _parameters.Values; } }
        public PassiveModel(ElementKind kind,string technology,bool ideal,IDictionary<string,ParameterSpec> parameters,ResistorThermalModel thermal=null,PassiveTemperatureModel temperature=null,NonlinearStorageModel nonlinearStorage=null,bool leakageAcrossPrimary=false,MechanicalTuningModel tuning=null,WoundInductorModel winding=null,FilmRollModel filmRoll=null,LayeredCapacitorModel layered=null,OxideCapacitorModel oxide=null,DoubleLayerCapacitorModel doubleLayer=null,ConstructedInductorModel construction=null)
        {
            if(kind!=ElementKind.Resistor&&kind!=ElementKind.Capacitor&&kind!=ElementKind.Inductor) throw new ArgumentException("Passive model needs R, C or L.");
            if(string.IsNullOrWhiteSpace(technology)||technology.Length>160||parameters==null||parameters.Count!=Keys.Count)
                throw new ArgumentException("Technology and all supported model coefficients are required.");
            if(thermal!=null&&(ideal||kind!=ElementKind.Resistor)) throw new ArgumentException("Self-heating requires a nonideal resistor model.");
            if(temperature!=null&&(ideal||kind==ElementKind.Resistor)) throw new ArgumentException("Ambient C/L law requires a nonideal capacitor or inductor; use resistor TCR for R.");
            if(nonlinearStorage!=null&&(ideal||kind!=nonlinearStorage.Kind)) throw new ArgumentException("Nonlinear storage requires a compatible nonideal C/L model.");
            if(leakageAcrossPrimary&&(ideal||kind!=ElementKind.Capacitor))
                throw new ArgumentException("Inner leakage topology is supported only for a nonideal capacitor equivalent.");
            if(tuning!=null&&(ideal||tuning.Kind!=kind)) throw new ArgumentException("Static mechanical tuning needs a compatible nonideal C/L model.");
            if(winding!=null&&(ideal||kind!=ElementKind.Inductor||tuning!=null))
                throw new ArgumentException("Physical winding needs a nonideal single inductor without a second geometry owner.");
            if(winding?.Law==WoundInductorKind.LongAirSolenoid&&nonlinearStorage!=null)
                throw new ArgumentException("The physical air winding has no ferromagnetic core and cannot carry a core-saturation law.");
            if(filmRoll!=null&&(ideal||kind!=ElementKind.Capacitor||tuning!=null||winding!=null||nonlinearStorage!=null||temperature!=null))
                throw new ArgumentException("Physical film roll owns linear reference C/ESR without a second geometry, nonlinear or unimplemented temperature law.");
            if(layered!=null&&(ideal||kind!=ElementKind.Capacitor||tuning!=null||winding!=null||filmRoll!=null))
                throw new ArgumentException("Layered capacitor needs one compatible physical geometry owner.");
            layered?.RequireMaterial(temperature,nonlinearStorage);
            if(oxide!=null&&(ideal||kind!=ElementKind.Capacitor||layered!=null||filmRoll!=null||tuning!=null||winding!=null||temperature!=null||nonlinearStorage!=null||!leakageAcrossPrimary))
                throw new ArgumentException("Oxide construction owns linear reference C/ESR and internal leakage without a second geometry/material law.");
            if(doubleLayer!=null&&(ideal||kind!=ElementKind.Capacitor||oxide!=null||layered!=null||filmRoll!=null||tuning!=null||winding!=null||temperature!=null||nonlinearStorage!=null||!leakageAcrossPrimary))
                throw new ArgumentException("Double-layer storage owns reference C/ESR and internal leakage without another physical owner.");
            DoubleLayer=doubleLayer;
            Oxide=oxide;
            Layered=layered;
            FilmRoll=filmRoll;
            if(construction!=null&&(ideal||kind!=ElementKind.Inductor||winding!=null||tuning!=null||filmRoll!=null||layered!=null||oxide!=null||doubleLayer!=null))
                throw new ArgumentException("Constructed inductor requires one compatible magnetic/conductor geometry owner.");
            if(construction?.IsPrinted==true&&(temperature!=null||nonlinearStorage!=null))
                throw new ArgumentException("Nonmagnetic printed stack cannot carry a core-saturation or magnetic ambient law.");
            Construction=construction;
            Winding=winding;
            Tuning=tuning;
            LeakageAcrossPrimary=leakageAcrossPrimary;
            if(nonlinearStorage?.Depletion!=null||nonlinearStorage?.Diffusion!=null)
                throw new ArgumentException("Depletion storage belongs to an explicit junction extension, not a passive material model.");
            NonlinearStorage=nonlinearStorage;
            Temperature=temperature;
            Thermal=thermal;
            Kind=kind; Technology=technology; Ideal=ideal;
            foreach(string key in Keys)
            {
                ParameterSpec p;
                if(!parameters.TryGetValue(key,out p)||p==null) throw new ArgumentException("Missing passive coefficient: "+key);
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                if(p.Unit!=unit||p.Min>p.Typ||p.Typ>p.Max||double.IsNaN(p.Typ)||double.IsInfinity(p.Typ)||double.IsNaN(p.Min)||double.IsNaN(p.Max)||double.IsInfinity(p.Min)||double.IsInfinity(p.Max)
                    ||(key!="tcr"&&p.Min<0)||Math.Abs(p.Typ)>1e18) throw new ArgumentException("Invalid passive coefficient: "+key);
                _parameters.Add(key,p);
            }
            filmRoll?.RequireResistance(this["seriesR"]);
            layered?.RequireResistance(this["seriesR"]);
            oxide?.RequireResistance(this["seriesR"]);
            oxide?.RequireLeakage(this["parallelR"]);
            doubleLayer?.RequireResistance(this["seriesR"]);
            doubleLayer?.RequireLeakage(this["parallelR"]);
            winding?.RequireResistance(this["seriesR"]);
            construction?.RequireResistance(this["seriesR"]);
            if(tuning?.Law==MechanicalTuningKind.InsertedCoreInductor)
                tuning.RequireWindingResistance(this["seriesR"]);
            if((this["absorptionR"].Typ>0)!=(this["absorptionC"].Typ>0)) throw new ArgumentException("Absorption requires both R and C, or both zero.");
            if(kind!=ElementKind.Capacitor&&(this["absorptionR"].Typ!=0||this["absorptionC"].Typ!=0)) throw new ArgumentException("Only the capacitor model supports dielectric absorption.");
            if(kind!=ElementKind.Resistor&&this["tcr"].Typ!=0) throw new ArgumentException("This model applies TCR only to resistors.");
            if(ideal) foreach(var p in _parameters.Values) if(p.Typ!=0) throw new ArgumentException("Explicit ideal model must have zero parasitic coefficients.");
        }
        public static PassiveModel Estimated(PartTemplate template,bool ideal=false)
        {
            if(template==null) throw new ArgumentNullException(nameof(template));
            var profile=DiscreteLibraryProfiles.Find(template.Definition.Value);
            if(profile!=null) return profile.CreatePassive(ideal);
            var p=new Dictionary<string,ParameterSpec>();
            bool r=template.Kind==ElementKind.Resistor,c=template.Kind==ElementKind.Capacitor;
            bool electrolytic=template.Definition.Value.Contains("electrolytic");
            var provenance=new Provenance(SourceKind.Estimated,"Circuit Laboratory educational lumped equivalent; NOT a measured or manufacturer-calibrated part",
                "Topology guidance: Vishay resistor basics 28771; Murata MLCC measurement conditions; Coilcraft simulation-model considerations. Coefficients are editable estimates.",100);
            double[] values=ideal?new double[Keys.Count]:new[]{r?0:c?(electrolytic?1:.03):2, r?8e-9:c?5e-9:0,
                r?.3e-12:c?0:8e-12,r?0:c?(electrolytic?1e7:1e10):1e5,
                c?1e6:0,c?template.Default.Typ*(electrolytic?.02:.001):0,r?100e-6:0};
            for(int i=0;i<Keys.Count;i++)
            {
                string key=Keys[i],unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                p.Add(key,ParameterSpec.Exact(key,unit,values[i],provenance));
            }
            return new PassiveModel(template.Kind,ideal?"Explicit ideal":r?"Film resistor — estimated equivalent":c?(electrolytic?"Aluminium electrolytic — estimated equivalent":"Ceramic — estimated equivalent"):"Wound inductor — small-signal estimated equivalent",ideal,p);
        }
    }
}
