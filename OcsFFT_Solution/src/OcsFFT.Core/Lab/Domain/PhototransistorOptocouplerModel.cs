using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class PhototransistorOptocouplerModel
    {
        private readonly Dictionary<string,ParameterSpec> _parameters;
        public string Id { get; }
        public static IReadOnlyList<RelayCoefficient> Rules { get; }=Array.AsReadOnly(new[] {
            new RelayCoefficient("ledIs","A",1e-24,1e-5,"LED isothermal Shockley saturation current"),
            new RelayCoefficient("ledEmission","1",.5,4,"LED Shockley emission coefficient"),
            new RelayCoefficient("ledSeriesOhms","ohm",0,1e4,"Internal LED ohmic contact resistance"),
            new RelayCoefficient("kelvin","K",200,450,"Imposed junction temperature, no self-heating solve"),
            new RelayCoefficient("currentTransfer","1",.001,1000,"Explicit assumed high-VCE steady current-transfer ratio at unity optical coupling"),
            new RelayCoefficient("rolloffAmps","A",1e-6,10,"Explicit LED-current transfer roll-off scale"),
            new RelayCoefficient("opticalCoupling","1",0,1,"Internal emitted-to-received optical fraction, not an isolation rating"),
            new RelayCoefficient("radiantEfficiency","1",0,1,"Assumed fraction of LED junction power emitted internally as radiation"),
            new RelayCoefficient("forwardLifetime","s",1e-9,.1,"Lumped forward photo-base charge lifetime"),
            new RelayCoefficient("saturatedLifetime","s",1e-9,1,"Increased low-VCE charge lifetime for phenomenological storage"),
            new RelayCoefficient("transportSeconds","s",1e-10,.1,"Base-charge-to-collector-current conversion scale"),
            new RelayCoefficient("collectionVolts","V",.001,10,"Smooth collector extraction/saturation voltage scale"),
            new RelayCoefficient("darkOhms","ohm",1e5,1e14,"Finite collector-emitter dark leakage resistance"),
            new RelayCoefficient("maximumLedVolts","V",.1,10,"LED forward terminal support boundary"),
            new RelayCoefficient("maximumLedAmps","A",1e-6,10,"LED current support boundary"),
            new RelayCoefficient("maximumCollectorVolts","V",.1,2000,"Nonnegative collector-emitter support boundary"),
            new RelayCoefficient("maximumCollectorAmps","A",1e-6,100,"Collector-current support boundary")
        });
        public PhototransistorOptocouplerModel(string id,IEnumerable<ParameterSpec> parameters)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100) throw new ArgumentException("Explicit phototransistor optocoupler identity required.");
            var list=parameters?.ToList()??throw new ArgumentNullException(nameof(parameters));
            if(list.Count!=Rules.Count||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=list.Count)
                throw new ArgumentException("Complete distinct attributed optocoupler coefficient inventory required.");
            _parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in Rules)
            {
                var p=list.SingleOrDefault(q=>q.Name==rule.Key);
                if(p==null||p.Unit!=rule.Unit||!p.IsExact||!double.IsFinite(p.Typ)||p.Typ<rule.Minimum||p.Typ>rule.Maximum
                    ||p.FrequencyValidity!=null||p.Validity!=null&&!p.Validity.Contains(p.Typ)||string.IsNullOrWhiteSpace(p.Provenance?.Reference))
                    throw new ArgumentException("Finite bounded exact attributed optocoupler input required: "+rule.Key);
                var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
                if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
                _parameters.Add(rule.Key,copy);
            }
            Id=id;
            if(Value("saturatedLifetime")<Value("forwardLifetime")) throw new ArgumentException("Saturated charge lifetime must not be shorter than forward lifetime in this storage macro.");
        }
        public double Value(string key) => _parameters.TryGetValue(key,out var p)?p.Typ:throw new ArgumentException("Unknown optocoupler coefficient.");
        public IEnumerable<ParameterSpec> Parameters => Rules.Select(r=> {
            var p=_parameters[r.Key];
            var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
            if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
            return copy;
        });
        public double LedCurrent(double sourceVolts,double externalOhms)
        {
            if(!double.IsFinite(sourceVolts)||sourceVolts<0||sourceVolts>100||!double.IsFinite(externalOhms)||externalOhms<.001||externalOhms>1e9)
                throw new ArgumentException("Nonnegative explicit LED source and positive external R required; reverse LED damage not modeled.");
            double nvt=Value("ledEmission")*8.617333262145e-5*Value("kelvin"),resistance=externalOhms+Value("ledSeriesOhms");
            double lo=0,hi=sourceVolts/resistance;
            for(int iteration=0;iteration<90;iteration++)
            {
                double mid=lo+(hi-lo)*.5;
                double voltage=nvt*Math.Log(1+mid/Value("ledIs"))+mid*resistance;
                if(voltage>sourceVolts) hi=mid; else lo=mid;
            }
            double current=lo+(hi-lo)*.5,terminal=sourceVolts-current*externalOhms;
            if(current>Value("maximumLedAmps")||terminal>Value("maximumLedVolts")) throw new InvalidOperationException("Actual LED forward voltage/current exceeds optocoupler model support.");
            return current;
        }
        public double TargetRatio(double ledAmps)
        {
            if(!double.IsFinite(ledAmps)||ledAmps<0) throw new ArgumentException("Nonnegative optical drive current required.");
            return Value("currentTransfer")*Value("opticalCoupling")/(1+ledAmps/Value("rolloffAmps"));
        }
        public double Lifetime(double collectorVolts)
        {
            RequireCollectorVolts(collectorVolts);
            return Value("forwardLifetime")+(Value("saturatedLifetime")-Value("forwardLifetime"))*Math.Exp(-collectorVolts/Value("collectionVolts"));
        }
        public double ChargeInjectionAmps(double ledAmps) => TargetRatio(ledAmps)*ledAmps*Value("transportSeconds")/Value("forwardLifetime");
        public double CollectorCurrent(double collectorVolts,double chargeCoulombs)
        {
            RequireCollectorVolts(collectorVolts);
            if(!double.IsFinite(chargeCoulombs)||chargeCoulombs<0) throw new ArgumentException("Nonnegative finite photo-base macro charge required.");
            return collectorVolts/Value("darkOhms")+chargeCoulombs/Value("transportSeconds")*Math.Tanh(collectorVolts/Value("collectionVolts"));
        }
        public void RequireCollectorVolts(double volts)
        {
            if(!double.IsFinite(volts)||volts<0||volts>Value("maximumCollectorVolts")) throw new ArgumentException("Collector-emitter voltage outside nonnegative optocoupler support; reverse junction/breakdown behavior is Unknown.");
        }
        public static PhototransistorOptocouplerModel Educational()
        {
            var values=new Dictionary<string,double> {
                {"ledIs",1e-18},{"ledEmission",1.8},{"ledSeriesOhms",2},{"kelvin",298.15},{"currentTransfer",.8},{"rolloffAmps",.02},
                {"opticalCoupling",.7},{"radiantEfficiency",.2},{"forwardLifetime",5e-6},{"saturatedLifetime",20e-6},{"transportSeconds",1e-6},
                {"collectionVolts",.2},{"darkOhms",1e10},{"maximumLedVolts",3},{"maximumLedAmps",.05},{"maximumCollectorVolts",40},{"maximumCollectorAmps",.05}
            };
            var source=new Provenance(SourceKind.UserDefined,"Educational optically driven photo-base charge macro; no manufacturer CTR bin, propagation-delay, isolation or safety qualification");
            return new PhototransistorOptocouplerModel("optocoupler.phototransistor.educational",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,values[r.Key],source)));
        }
        public string Describe()
        {
            return Id+": separate actual LED source/R/junction and collector pull-up/load/C circuits. Isothermal Shockley LED drives a nonnegative photo-base charge state with current-dependent transfer and increased low-VCE lifetime; collector current is charge controlled with smooth extraction saturation. No direct conductive input-to-output connection is inserted. CTR is a declared phenomenological transfer law, not derived from package shape or calibrated photon gain. No barrier displacement capacitance, common-mode transient immunity, reverse LED, collector avalanche, thermal feedback, certified isolation, output BJT Early effect or manufacturer timing bin. Macro photo-base charge is not a claim of quantified stored thermodynamic energy.";
        }
    }
}
