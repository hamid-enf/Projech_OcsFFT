using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum ThyristorFamily { Scr, Triac, Diac }
    public enum ThyristorMode { Blocking, GateConducting, Latched, Recovering }
    public sealed class ThyristorModel
    {
        private readonly Dictionary<string,ParameterSpec> _parameters;
        public string Id { get; }
        public ThyristorFamily Family { get; }
        public static IReadOnlyList<RelayCoefficient> Rules { get; }=Array.AsReadOnly(new[] {
            new RelayCoefficient("offOhms","ohm",1e4,1e14,"Finite forward/reverse blocking leakage resistance"),
            new RelayCoefficient("onOhms","ohm",.0001,1e5,"Positive on-state differential resistance"),
            new RelayCoefficient("onDrop","V",.01,10,"Forward conducting offset, not an ideal short"),
            new RelayCoefficient("breakoverVolts","V",1,2000,"Explicit nondestructive forward/bilateral breakover macro threshold"),
            new RelayCoefficient("holdingAmps","A",1e-8,100,"Main current below which conduction may cease after the specified interval"),
            new RelayCoefficient("latchingAmps","A",1e-8,100,"Main current required to retain conduction without gate"),
            new RelayCoefficient("gateTriggerAmps","A",1e-9,1,"Gate current threshold; unused on a physical two-pin DIAC"),
            new RelayCoefficient("gateDrop","V",.01,5,"Gate-junction forward offset"),
            new RelayCoefficient("gateOhms","ohm",.001,1e5,"Gate-junction series resistance, distinct from external gate R"),
            new RelayCoefficient("belowHoldingSeconds","s",0,.1,"Required consecutive accepted low-main-current interval before unlatching"),
            new RelayCoefficient("recoverySeconds","s",0,.1,"Blocking re-arm dead time after unlatching, not a reverse-recovery charge waveform"),
            new RelayCoefficient("maximumVolts","V",1,5000,"Absolute terminal-voltage refusal boundary"),
            new RelayCoefficient("maximumAmps","A",1e-6,1000,"Absolute main-current refusal boundary"),
            new RelayCoefficient("maximumGateAmps","A",1e-8,10,"Gate current refusal boundary")
        });
        public static IReadOnlyList<RelayCoefficient> RulesFor(ThyristorFamily family)
        {
            if(!Enum.IsDefined(typeof(ThyristorFamily),family)) throw new ArgumentException("Unknown thyristor physical family.");
            return family==ThyristorFamily.Diac?Rules.Where(rule=>rule.Key!="gateTriggerAmps"&&rule.Key!="gateDrop"&&rule.Key!="gateOhms"&&rule.Key!="maximumGateAmps").ToList().AsReadOnly():Rules;
        }
        public ThyristorModel(string id,ThyristorFamily family,IEnumerable<ParameterSpec> parameters)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||!Enum.IsDefined(typeof(ThyristorFamily),family)) throw new ArgumentException("Explicit thyristor family and model ID required.");
            var list=parameters?.ToList()??throw new ArgumentNullException(nameof(parameters));
            var rules=RulesFor(family);
            if(list.Count!=rules.Count||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=list.Count) throw new ArgumentException("Complete distinct thyristor macro inputs required.");
            _parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in rules)
            {
                var p=list.SingleOrDefault(q=>q.Name==rule.Key);
                if(p==null||!p.IsExact||p.Unit!=rule.Unit||!double.IsFinite(p.Typ)||p.Typ<rule.Minimum||p.Typ>rule.Maximum
                    ||p.Validity!=null&&!p.Validity.Contains(p.Typ)||p.FrequencyValidity!=null||string.IsNullOrWhiteSpace(p.Provenance?.Reference))
                    throw new ArgumentException("Finite bounded exact attributed thyristor input required: "+rule.Key);
                var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
                if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
                _parameters.Add(rule.Key,copy);
            }
            Id=id;
            Family=family;
            if(Value("latchingAmps")<Value("holdingAmps")) throw new ArgumentException("Latching threshold must be at least holding current.");
            if(Value("breakoverVolts")<=Value("onDrop")||Value("maximumVolts")<Value("breakoverVolts")) throw new ArgumentException("Breakover must exceed on drop and fit inside explicit voltage support.");
            if(Value("offOhms")<1000*Value("onOhms")) throw new ArgumentException("Blocking and conducting differential resistances must remain distinct.");
        }
        public double Value(string key) => _parameters.TryGetValue(key,out var p)?p.Typ:throw new ArgumentException("Unknown thyristor coefficient.");
        public IEnumerable<ParameterSpec> Parameters => RulesFor(Family).Select(r=> {
            var p=_parameters[r.Key];
            var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
            if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
            return copy;
        });
        public double MainCurrent(double volts,ThyristorMode mode,int direction)
        {
            if(!double.IsFinite(volts)||Math.Abs(volts)>Value("maximumVolts")||!Enum.IsDefined(typeof(ThyristorMode),mode)||direction!=1&&direction!=-1)
                throw new ArgumentException("Bounded thyristor terminal state and explicit conduction direction required.");
            double leakage=volts/Value("offOhms");
            if(mode==ThyristorMode.Blocking||mode==ThyristorMode.Recovering) return leakage;
            int sign=Family==ThyristorFamily.Scr?1:direction;
            return leakage+sign*Math.Max(0,sign*volts-Value("onDrop"))/Value("onOhms");
        }
        public double GateCurrent(double gateSourceVolts,double externalOhms)
        {
            if(!double.IsFinite(gateSourceVolts)||Math.Abs(gateSourceVolts)>100||!double.IsFinite(externalOhms)||externalOhms<.001||externalOhms>1e9)
                throw new ArgumentException("Finite bounded explicit gate source/R required.");
            if(Family==ThyristorFamily.Diac) return 0;
            if(Family==ThyristorFamily.Scr&&gateSourceVolts<0) throw new ArgumentException("SCR reverse gate drive is outside this non-destructive macro; no reverse gate breakdown guessed.");
            return Math.Sign(gateSourceVolts)*Math.Max(0,Math.Abs(gateSourceVolts)-Value("gateDrop"))/(Value("gateOhms")+externalOhms);
        }
        public bool GateTriggers(double gateAmps,double prospectiveVolts)
        {
            return Family!=ThyristorFamily.Diac&&Math.Abs(gateAmps)>=Value("gateTriggerAmps")&&(Family!=ThyristorFamily.Scr||gateAmps>0&&prospectiveVolts>0);
        }
        public bool BreaksOver(double volts) => Family==ThyristorFamily.Scr?volts>=Value("breakoverVolts"):Math.Abs(volts)>=Value("breakoverVolts");
        public static ThyristorModel Educational(ThyristorFamily family)
        {
            var values=new Dictionary<string,double> {
                {"offOhms",1e9},{"onOhms",family==ThyristorFamily.Diac?5:.5},{"onDrop",family==ThyristorFamily.Diac?5:1.1},
                {"breakoverVolts",family==ThyristorFamily.Diac?28:100},{"holdingAmps",.005},{"latchingAmps",.01},{"gateTriggerAmps",.003},
                {"gateDrop",.7},{"gateOhms",10},{"belowHoldingSeconds",2e-5},{"recoverySeconds",2e-5},{"maximumVolts",200},{"maximumAmps",2},{"maximumGateAmps",.1}
            };
            var source=new Provenance(SourceKind.UserDefined,"Educational "+family+" hybrid holding/latching macro; no manufacturer calibration, surge rating or reverse-recovery charge claim");
            return new ThyristorModel("thyristor."+family.ToString().ToLowerInvariant()+".educational",family,RulesFor(family).Select(r=>ParameterSpec.Exact(r.Key,r.Unit,values[r.Key],source)));
        }
        public string Describe()
        {
            return Id+": "+Family+" with actual gate current where a gate pin exists, separate main-current latching and holding thresholds, finite on/off resistances, on drop and re-arm interval. DIAC has exactly two terminals and no imaginary gate. SCR does not become a bidirectional TRIAC. TRIAC uses an explicitly symmetric uncalibrated quadrant approximation. No stored reverse-recovery charge, avalanche energy, dv/dt false triggering, junction temperature, SOA or destructive surge model. This is a connected hybrid operating macro, not a manufacturer-qualified PN.";
        }
    }
}
