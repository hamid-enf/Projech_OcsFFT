using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class ProtectiveFuseModel
    {
        private readonly Dictionary<string,ParameterSpec> _parameters;
        public string Id { get; }
        public static IReadOnlyList<RelayCoefficient> Rules { get; }=Array.AsReadOnly(new[] {
            new RelayCoefficient("coldOhms","ohm",1e-5,1e5,"Solid link resistance at ambient reference temperature"),
            new RelayCoefficient("alpha","1/K",0,.02,"Linear solid-link resistance temperature coefficient"),
            new RelayCoefficient("ambientKelvin","K",200,450,"Imposed initial/ambient temperature"),
            new RelayCoefficient("meltingKelvin","K",451,3000,"Explicit assumed melting plateau temperature"),
            new RelayCoefficient("heatCapacity","J/K",1e-9,10,"Constant lumped solid/liquid sensible heat capacity"),
            new RelayCoefficient("latentJoules","J",1e-9,1000,"Latent heat required to finish melting the effective link"),
            new RelayCoefficient("cooling","W/K",0,100,"Linear support/envelope heat removal coefficient"),
            new RelayCoefficient("openOhms","ohm",1e6,1e14,"Post-opening finite leakage resistance"),
            new RelayCoefficient("maximumKelvin","K",500,4000,"Thermal support boundary, not a flame rating"),
            new RelayCoefficient("maximumAmps","A",1e-6,1000,"Current support boundary, not a rated breaking capacity")
        });
        public ProtectiveFuseModel(string id,IEnumerable<ParameterSpec> parameters)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100) throw new ArgumentException("Explicit protective fuse identity required.");
            var list=parameters?.ToList()??throw new ArgumentNullException(nameof(parameters));
            if(list.Count!=Rules.Count||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=list.Count) throw new ArgumentException("Complete attributed fuse inputs required.");
            _parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in Rules)
            {
                var p=list.SingleOrDefault(q=>q.Name==rule.Key);
                if(p==null||!p.IsExact||p.Unit!=rule.Unit||!double.IsFinite(p.Typ)||p.Typ<rule.Minimum||p.Typ>rule.Maximum
                    ||p.Validity!=null&&!p.Validity.Contains(p.Typ)||p.FrequencyValidity!=null||string.IsNullOrWhiteSpace(p.Provenance?.Reference))
                    throw new ArgumentException("Bounded exact attributed fuse coefficient required: "+rule.Key);
                var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
                if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
                _parameters.Add(rule.Key,copy);
            }
            Id=id;
            if(Value("meltingKelvin")>=Value("maximumKelvin")) throw new ArgumentException("Fuse melting plateau must lie inside temperature support.");
            if(Value("openOhms")<1000*Value("coldOhms")) throw new ArgumentException("Opened fuse leakage must remain distinct from cold-link conduction.");
        }
        public double Value(string key) => _parameters.TryGetValue(key,out var p)?p.Typ:throw new ArgumentException("Unknown fuse coefficient.");
        public IEnumerable<ParameterSpec> Parameters => Rules.Select(r=> {
            var p=_parameters[r.Key];
            var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
            if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
            return copy;
        });
        public double StartMeltingJoules => Value("heatCapacity")*(Value("meltingKelvin")-Value("ambientKelvin"));
        public double FinishMeltingJoules => StartMeltingJoules+Value("latentJoules");
        public double MaximumEnthalpy => FinishMeltingJoules+Value("heatCapacity")*(Value("maximumKelvin")-Value("meltingKelvin"));
        public double Kelvin(double enthalpy)
        {
            if(!double.IsFinite(enthalpy)||enthalpy<0||enthalpy>MaximumEnthalpy) throw new ArgumentException("Fuse enthalpy outside finite thermal support.");
            if(enthalpy<StartMeltingJoules) return Value("ambientKelvin")+enthalpy/Value("heatCapacity");
            if(enthalpy<=FinishMeltingJoules) return Value("meltingKelvin");
            return Value("meltingKelvin")+(enthalpy-FinishMeltingJoules)/Value("heatCapacity");
        }
        public double MeltFraction(double enthalpy)
        {
            Kelvin(enthalpy);
            return Math.Clamp((enthalpy-StartMeltingJoules)/Value("latentJoules"),0,1);
        }
        public double Resistance(double enthalpy,bool opened)
        {
            double temperature=Kelvin(enthalpy);
            return opened?Value("openOhms"):Value("coldOhms")*(1+Value("alpha")*(temperature-Value("ambientKelvin")));
        }
        public static ProtectiveFuseModel Educational()
        {
            var values=new Dictionary<string,double> {
                {"coldOhms",.05},{"alpha",.004},{"ambientKelvin",298.15},{"meltingKelvin",700},{"heatCapacity",2e-5},
                {"latentJoules",.002},{"cooling",1e-4},{"openOhms",1e10},{"maximumKelvin",1200},{"maximumAmps",10}
            };
            var source=new Provenance(SourceKind.UserDefined,"Educational lumped link enthalpy/latent-heat fuse assumptions; no manufacturer time-current curve, I-squared-t, interrupting or safety rating");
            return new ProtectiveFuseModel("protection.fuse.enthalpy.educational",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,values[r.Key],source)));
        }
        public string Describe()
        {
            return Id+": actual temperature-dependent link conduction and sensible/latent heat state. Finishing the assumed melting enthalpy irreversibly opens the link; cooling never magically resets it. Resistive source/load fixture only. No arc voltage, inductive energy interruption, plasma, pre-arcing vs clearing-time manufacturer qualification, explosion, insulation or rated breaking-capacity claim. Open state uses explicit finite leakage. Contact/link dimensions are independently supplied by its educational physical package, not used to invent calibrated thermal or electrical parameters.";
        }
    }
}
