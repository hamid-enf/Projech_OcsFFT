using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum ChargePumpMode { Inverting, Doubling }
    public enum ChargePumpPhase { Disabled, Starting, Charge, FirstGap, Transfer, SecondGap, ThermalShutdown }
    public sealed class ChargePumpPath
    {
        public string Id { get; }
        public string From { get; }
        public string To { get; }
        public bool ChargePath { get; }
        internal ChargePumpPath(string id,string from,string to,bool charge)
        {
            Id=id;
            From=from;
            To=to;
            ChargePath=charge;
        }
    }
    public sealed class ChargePumpModel
    {
        public const string Law="autonomous-finite-path-external-flying-capacitor-v1";
        public const string Temperature="charge-pump-junction";
        public string Id => Inputs.Id;
        public ChargePumpMode Mode { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"VDD","VSS","EN","CP","CN","OUT"});
        public IReadOnlyList<ChargePumpPath> Paths { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("maximumSupply","V",.5,100,12,"Supported actual positive supply; not a commercial absolute maximum"),
            Rule("uvloRise","V",.2,50,2,"Accepted endpoint rising supply threshold for startup"),
            Rule("uvloFall","V",.1,49,1.8,"Accepted endpoint falling supply threshold for oscillator reset"),
            Rule("enableRise","1",.1,.95,.7,"Actual EN/VDD rising enable threshold"),
            Rule("enableFall","1",.01,.9,.3,"Actual EN/VDD falling disable threshold"),
            Rule("frequency","Hz",10,500000,10000,"Independent autonomous fixed switching frequency while enabled"),
            Rule("chargeFraction","1",.1,.9,.5,"Fraction of period assigned to charge half before two gaps"),
            Rule("gapSeconds","s",1e-9,.01,2e-6,"Explicit nonoverlap interval at each phase handover"),
            Rule("startupSeconds","s",1e-9,1,20e-6,"Explicit all-off delay after actual supply/enable/recovery startup"),
            Rule("maximumStep","s",1e-10,.001,1e-6,"Accepted observation/constitutive step cap, not local-error certification"),
            Rule("onOhms","ohm",.001,10000,2,"Each active bilateral path resistance at reference temperature"),
            Rule("offOhms","ohm",1e3,1e15,1e10,"Each inactive path leakage resistance; shutdown is not ideal isolation"),
            Rule("switchAlpha","1/K",-.001,.01,.002,"Independent path resistance linear temperature coefficient"),
            Rule("referenceKelvin","K",100,1000,298.15,"Electrical resistance thermal origin"),
            Rule("pinFarads","F",0,1e-6,3e-12,"Each nonsupply pin storage capacitance to actual VSS"),
            Rule("enableOhms","ohm",1e3,1e15,1e9,"Actual EN-to-VSS input leakage resistance"),
            Rule("outputBleedOhms","ohm",1e3,1e15,1e8,"Internal finite output-to-VSS leakage path present when off"),
            Rule("idleAmps","A",0,1,.0001,"Actual enabled supply bias current; converted to device heat"),
            Rule("offSupplyOhms","ohm",1e3,1e15,1e9,"Always-present finite VDD-to-VSS leakage resistance"),
            Rule("thermalCapacity","J/K",1e-6,1e3,.03,"Independent lumped junction effective thermal capacity"),
            Rule("ambientConductance","W/K",0,100,.01,"Junction to independently prescribed ambient conductance"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit initial junction thermal state, not a solved thermal equilibrium"),
            Rule("minimumKelvin","K",100,999,200,"Lower accepted model temperature support"),
            Rule("maximumKelvin","K",101,1000,500,"Upper accepted model temperature support; no irreversible damage law"),
            Rule("shutdownKelvin","K",102,999,420,"Accepted endpoint junction shutdown threshold"),
            Rule("restartKelvin","K",101,998,390,"Accepted endpoint thermal restart threshold"),
            Rule("terminalMagnitude","V",1,500,40,"Supported absolute nonsupply pin voltage relative to VSS; not dielectric qualification"),
            Rule("maximumPinAmps","A",.001,100,10,"Accepted terminal current support; no current-clamping mechanism"),
            Rule("maximumPathVolts","V",1,500,40,"Supported actual path differential voltage, independent from package geometry")
        });
        public ChargePumpModel(string id,ChargePumpMode mode,IEnumerable<ParameterSpec> values)
        {
            if(!Enum.IsDefined(mode)) throw new ArgumentException("Explicit known independent charge-pump topology required.");
            Inputs=new InstrumentedInputs(id,Rules,values);
            Mode=mode;
            foreach(var value in Inputs.Export()) RequireExact(value);
            if(V("uvloFall")>=V("uvloRise")||V("uvloRise")>=V("maximumSupply"))
                throw new ArgumentException("Ordered charge pump supply thresholds below actual supply support required.");
            if(V("enableFall")>=V("enableRise")) throw new ArgumentException("Ordered actual EN hysteresis required.");
            if(V("offOhms")<=V("onOhms")) throw new ArgumentException("Inactive path must exceed active path resistance.");
            if(V("gapSeconds")>=Math.Min(V("chargeFraction"),1-V("chargeFraction"))*Period)
                throw new ArgumentException("Both real pump phase windows must remain positive after nonoverlap.");
            if(V("maximumStep")>Math.Min(Period/12,V("gapSeconds")))
                throw new ArgumentException("Retained maximum step must resolve oscillator period and declared nonoverlap gaps.");
            if(V("minimumKelvin")>=V("restartKelvin")||V("restartKelvin")>=V("shutdownKelvin")||V("shutdownKelvin")>=V("maximumKelvin"))
                throw new ArgumentException("Ordered explicit thermal support/restart/shutdown thresholds required.");
            RequireKelvin(V("initialKelvin"));
            foreach(double kelvin in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(OnResistance(kelvin)<=0) throw new ArgumentException("Pump path resistance must remain positive throughout retained thermal support.");
            Paths=Array.AsReadOnly(mode==ChargePumpMode.Inverting?new[] {
                new ChargePumpPath("charge-positive","VDD","CP",true),
                new ChargePumpPath("charge-negative","CN","VSS",true),
                new ChargePumpPath("transfer-positive","CP","VSS",false),
                new ChargePumpPath("transfer-negative","CN","OUT",false)
            }:new[] {
                new ChargePumpPath("charge-positive","VDD","CP",true),
                new ChargePumpPath("charge-negative","CN","VSS",true),
                new ChargePumpPath("transfer-positive","CP","OUT",false),
                new ChargePumpPath("transfer-negative","VDD","CN",false)
            });
        }
        public double V(string key) => Inputs[key];
        public double Period => 1/V("frequency");
        public double OnResistance(double kelvin) => V("onOhms")*(1+V("switchAlpha")*(kelvin-V("referenceKelvin")));
        public double ChargeEnd => V("chargeFraction")*Period-V("gapSeconds");
        public double TransferStart => V("chargeFraction")*Period;
        public double TransferEnd => Period-V("gapSeconds");
        public bool Active(ChargePumpPath path,ChargePumpPhase phase)
            => path.ChargePath?phase==ChargePumpPhase.Charge:phase==ChargePumpPhase.Transfer;
        public double Resistance(ChargePumpPath path,ChargePumpPhase phase,double kelvin)
            => Active(path,phase)?OnResistance(kelvin):V("offOhms");
        public ChargePumpPhase Phase(double seconds,double origin)
        {
            double elapsed=seconds-origin;
            if(elapsed<0) return ChargePumpPhase.Starting;
            double cycle=Math.Floor(elapsed/Period);
            double local=elapsed-cycle*Period;
            if(local<ChargeEnd) return ChargePumpPhase.Charge;
            if(local<TransferStart) return ChargePumpPhase.FirstGap;
            if(local<TransferEnd) return ChargePumpPhase.Transfer;
            return ChargePumpPhase.SecondGap;
        }
        public void RequireKelvin(double kelvin) => Range(kelvin,V("minimumKelvin"),V("maximumKelvin"),"Actual charge-pump temperature support");
        public void RequirePins(Func<string,double> relative)
        {
            Range(relative("VDD"),0,V("maximumSupply"),"Actual positive pump supply support; reverse-supply physics unavailable");
            foreach(string pin in Pins.Where(p=>p!="VDD"&&p!="VSS"))
                Range(relative(pin),-V("terminalMagnitude"),V("terminalMagnitude"),"Actual pump "+pin+" voltage support, no hidden clamp");
            foreach(var path in Paths)
                Range(relative(path.From)-relative(path.To),-V("maximumPathVolts"),V("maximumPathVolts"),"Actual internal pump path voltage support");
        }
        public ChargePumpModel With(string key,double selected,Provenance evidence)
        {
            RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing pump law coefficient required.");
            return new ChargePumpModel(Id,Mode,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static void RequireExact(ParameterSpec value)
        {
            RetainedPhysicalScalar.Exact(value);
            if(value.Validity!=null||value.FrequencyValidity!=null) throw new ArgumentException("Pump law-level support must not silently discard optional scalar validity.");
        }
        public static void RequireUser(Provenance evidence)
        {
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference))
                throw new ArgumentException("Explicit user attribution required for changed educational pump assumptions.");
        }
        public static ChargePumpModel Educational(ChargePumpMode mode=ChargePumpMode.Inverting)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational autonomous "+mode+" switched-capacitor law; not LM2662/LTC3260 or another commercial PN and not a module");
            return new ChargePumpModel("educational.charge-pump."+mode.ToString().ToLowerInvariant(),mode,
                Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe()
        {
            return "Independent autonomous "+Mode+" charge pump with four real finite bilateral internal paths. CP/CN attach to an external actual flying capacitor; OUT needs separate external reservoir/load. Actual supply, EN hysteresis, startup delay, UVLO and thermal shutdown govern autonomous nonoverlap phases. No nominal output target, hidden output voltage source, forced capacitor charge or hidden current clipping exists. Every off path retains finite leakage and pin capacitance. Bias/switch/leakage heat enters actual junction storage; external capacitor ESR/load heat remains external. Fixed clock phase is a sampled hybrid model, not a transistor oscillator, supply-frequency modulation, gate-charge model, body-diode/ESD/backpower/damage model or manufacturer profile. Only positive actual supply is supported; negative OUT/CP/CN are explicitly supported within retained bounds. Package geometry is independent from electrical law.";
        }
    }
}
