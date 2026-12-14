using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class TrackHoldModel
    {
        public const string Law="finite-gate-charge-dielectric-absorption-track-hold-v1";
        public const string Temperature="track-hold-temperature";
        public const string Gate="track-hold-gate";
        public const string Absorption="track-hold-absorption";
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"VDD","VSS","TRACK","IN","H","OUT"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("maximumSupply","V",1,100,12,"Actual positive VDD-to-VSS supply support"),
            Rule("powerOn","V",.1,50,2.5,"Accepted endpoint supply-enable rising threshold"),
            Rule("powerOff","V",.05,49,2,"Lower supply-disable threshold; no reverse supply support"),
            Rule("logicLow","1",.01,.9,.3,"Control falling threshold as actual supply fraction"),
            Rule("logicHigh","1",.1,.99,.7,"Control rising threshold; gray holds prior sampled bit"),
            Rule("onOhms","ohm",.01,1e6,50,"Sampling full-conduction bilateral IN-H path resistance at reference temperature"),
            Rule("offOhms","ohm",1e3,1e16,1e10,"Always-present IN-to-H path leakage resistance"),
            Rule("channelAlpha","1/K",-.001,.01,.003,"Sampling channel resistance thermal slope"),
            Rule("gateThreshold","V",0,20,1.2,"Internal gate-to-VSS conduction onset; not a MOS terminal threshold fit"),
            Rule("gateFull","V",.01,50,3.5,"Internal gate voltage reaching full normalized channel conductance"),
            Rule("gateOnOhms","ohm",1,1e9,5000,"Actual enabled internal gate rail-driver resistance"),
            Rule("gateOffOhms","ohm",1e3,1e16,1e11,"Actual disabled gate rail path leakage; no ideal driver disconnection"),
            Rule("gateFarads","F",1e-15,1e-3,50e-12,"Actual sampling gate-to-VSS stored field"),
            Rule("feedthroughFarads","F",0,1e-5,.2e-12,"Gate-to-H and gate-to-IN field; real supply-powered displacement, not an injected ideal charge impulse"),
            Rule("pinFarads","F",0,1e-5,3e-12,"Each nonsupply external pin field to actual VSS"),
            Rule("signalLeakOhms","ohm",1e3,1e16,1e10,"Each analog terminal leakage to VSS"),
            Rule("logicLeakOhms","ohm",1e3,1e16,1e9,"TRACK control leakage to VSS"),
            Rule("supplyLeakOhms","ohm",1e3,1e16,1e10,"Always-present supply leakage"),
            Rule("biasAmps","A",0,1,.0001,"Command-powered bias supplied by actual VDD; not hidden control energy"),
            Rule("holdFarads","F",1e-13,.001,100e-12,"Actual H-to-VSS hold capacitance; H is a real wired node"),
            Rule("absorptionFarads","F",1e-15,.001,5e-12,"Actual slow dielectric absorption capacitor to VSS"),
            Rule("absorptionOhms","ohm",1,1e15,1e7,"Physical H-to-absorption-node resistance; its Joule heat enters die"),
            Rule("initialAbsorptionVolts","V",-50,50,0,"Explicit slow dielectric field initialization, not equilibrium forced to H"),
            Rule("outputOhms","ohm",1,1e9,5000,"Supply-powered resistive-divider buffer total rail conductance scale"),
            Rule("outputOffOhms","ohm",1e3,1e16,1e11,"Each buffer rail off leakage"),
            Rule("thermalCapacity","J/K",1e-7,100,.03,"Independent lumped die sensible heat capacity"),
            Rule("ambientConductance","W/K",0,100,.01,"Actual die-to-prescribed-ambient thermal path"),
            Rule("referenceKelvin","K",100,1000,298.15,"Channel-resistance thermal origin"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit junction initialization, not solved thermal equilibrium"),
            Rule("minimumKelvin","K",100,999,200,"Lower constitutive die/chamber support"),
            Rule("maximumKelvin","K",101,1000,500,"Upper constitutive support; no damage/shutdown inferred"),
            Rule("initialGateVolts","V",0,50,0,"Explicit initial internal gate field voltage, not accepted drive command"),
            Rule("maximumGateVolts","V",1,100,20,"Signed internal gate voltage magnitude support"),
            Rule("signalUnderVolts","V",0,50,2,"Supported signal excursion below VSS; no clamp or diode invented"),
            Rule("signalOverVolts","V",0,50,2,"Supported signal excursion above actual VDD"),
            Rule("maximumPinAmps","A",.001,100,1,"Actual total external conduction/displacement current refusal bound, not current limiting"),
            Rule("maximumStep","s",1e-10,.01,50e-9,"Actual common integration cap; gate charge and external source edges share one solve")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public TrackHoldModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var value in Inputs.Export()) DifferentialLinkModel.RequireExact(value);
            if(V("powerOff")>=V("powerOn")||V("powerOn")>=V("maximumSupply")) throw new ArgumentException("Ordered actual track/hold supply hysteresis required.");
            if(V("logicLow")>=V("logicHigh")) throw new ArgumentException("Ordered actual control Schmitt band required.");
            if(V("gateThreshold")>=V("gateFull")||V("gateFull")>V("maximumGateVolts")) throw new ArgumentException("Ordered supported internal conduction gate thresholds required.");
            if(V("initialGateVolts")>V("maximumGateVolts")) throw new ArgumentException("Explicit gate initialization outside support.");
            if(V("gateOffOhms")<=V("gateOnOhms")||V("offOhms")<=V("onOhms")) throw new ArgumentException("Declared off paths must exceed corresponding active resistance.");
            if(V("maximumStep")>V("gateOnOhms")*V("gateFarads")) throw new ArgumentException("Common cap must resolve declared gate-driver/base-cap time coefficient.");
            RequireKelvin(V("initialKelvin"));
            Range(V("initialAbsorptionVolts"),-V("maximumGateVolts"),V("maximumGateVolts"),"Initial absorption field support");
            if(V("outputOffOhms")<=V("outputOhms")) throw new ArgumentException("Buffer leakage resistance must exceed active rail resistance scale.");
            foreach(double t in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(ChannelResistance(t)<=0) throw new ArgumentException("Positive channel resistance required throughout thermal support.");
        }
        public double V(string key) => Inputs[key];
        public double ChannelResistance(double kelvin) => V("onOhms")*(1+V("channelAlpha")*(kelvin-V("referenceKelvin")));
        public double Weight(double gate) => Math.Clamp((gate-V("gateThreshold"))/(V("gateFull")-V("gateThreshold")),0,1);
        public double Siemens(double gate,double kelvin)
        {
            double w=Weight(gate);
            return 1/V("offOhms")+w*w/ChannelResistance(kelvin);
        }
        public bool Logic(double volts,double supply,bool previous,out bool gray)
        {
            gray=false;
            if(supply<=0||volts<=V("logicLow")*supply) return false;
            if(volts>=V("logicHigh")*supply) return true;
            gray=true;
            return previous;
        }
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual track/hold die/chamber temperature");
        public void RequirePins(Func<string,double> relative)
        {
            double supply=relative("VDD");
            Range(supply,0,V("maximumSupply"),"Actual track/hold positive supply");
            foreach(string pin in Pins.Where(p=>p!="VDD"&&p!="VSS"))
                Range(relative(pin),-V("signalUnderVolts"),supply+V("signalOverVolts"),"Actual "+pin+" support; no signal clamp/backpower law");
        }
        public TrackHoldModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent track/hold coefficient required.");
            return new TrackHoldModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static TrackHoldModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational supply-powered finite-gate track/hold with explicit dielectric absorption; not manufacturer acquisition/droop calibration");
            return new TrackHoldModel("educational.dielectric.track-hold",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Six-pin track/hold: actual TRACK and supply endpoint sampling command a finite sampling-gate driver. IN-H conductance follows actual gate voltage and die temperature. H is a real capacitor node with declared hold C, leakage and an R-C dielectric absorption branch; it is never assigned a sampled ideal voltage. Gate-to-H/IN fields exchange real charge and source work. OUT uses a supply-powered H-controlled resistive rail divider with finite loading and both-rail dissipation, not a calibrated op amp or ideal voltage follower. Explicit limits: no gate clamps/body diodes, acquisition aperture interpolation, transistor switching charge fit, offset/noise qualification, backpower or manufacturer droop/precision guarantee. Initial internal fields are inventory, not solver receipts. Physical resistor/bias heat enters die storage/ambient; numerical capacitor BE defect is not heat.";
    }
}
