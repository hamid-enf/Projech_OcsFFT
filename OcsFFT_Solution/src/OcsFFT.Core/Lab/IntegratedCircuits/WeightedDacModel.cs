using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class WeightedDacModel
    {
        public const string Law="four-bit-finite-five-gate-weighted-resistor-dac-v1";
        public const string Temperature="weighted-dac-temperature";
        public static string Gate(int channel)
        {
            if(channel<0||channel>4) throw new ArgumentException("Actual channel index zero through four required.");
            return "weighted-dac-gate-"+channel;
        }
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"VDD","VSS","EN","D0","D1","D2","D3","VREF","OUT"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("maximumSupply","V",1,100,12,"Actual positive VDD-to-VSS supply support"),
            Rule("powerOn","V",.1,50,2.5,"Accepted endpoint supply-enable rising threshold"),
            Rule("powerOff","V",.05,49,2,"Lower supply-disable threshold; no reverse supply support"),
            Rule("logicLow","1",.01,.9,.3,"Control falling threshold as actual supply fraction"),
            Rule("logicHigh","1",.1,.99,.7,"Control rising threshold; gray holds prior sampled bit"),
            Rule("onOhms","ohm",.01,1e9,800000,"LSB weighted branch base resistance at reference temperature"),
            Rule("offOhms","ohm",1e3,1e16,1e10,"Each weighted OUT-to-VREF/VSS rail off resistance"),
            Rule("channelAlpha","1/K",-.001,.01,.003,"Full channel resistance thermal slope"),
            Rule("gateThreshold","V",0,20,1.2,"Internal gate-to-VSS conduction onset; not a MOS terminal threshold fit"),
            Rule("gateFull","V",.01,50,3.5,"Internal gate voltage reaching full normalized channel conductance"),
            Rule("gateOnOhms","ohm",1,1e9,5000,"Actual enabled internal gate rail-driver resistance"),
            Rule("gateOffOhms","ohm",1e3,1e16,1e11,"Actual disabled gate rail path leakage; no ideal driver disconnection"),
            Rule("gateFarads","F",1e-15,1e-3,50e-12,"Each actual gate-to-VSS stored field"),
            Rule("feedthroughFarads","F",0,1e-5,.2e-12,"Each gate-to-OUT and gate-to-VREF field; real supply-powered displacement, not an injected ideal charge impulse"),
            Rule("pinFarads","F",0,1e-5,3e-12,"Each nonsupply external pin field to actual VSS"),
            Rule("signalLeakOhms","ohm",1e3,1e16,1e10,"Each signal terminal leakage to VSS"),
            Rule("logicLeakOhms","ohm",1e3,1e16,1e9,"Each EN/D0..D3 leakage to VSS"),
            Rule("supplyLeakOhms","ohm",1e3,1e16,1e10,"Always-present supply leakage"),
            Rule("biasAmps","A",0,1,.0001,"Powered bias supplied by actual VDD; not hidden control energy"),
            Rule("thermalCapacity","J/K",1e-7,100,.03,"Independent lumped die sensible heat capacity"),
            Rule("ambientConductance","W/K",0,100,.01,"Actual die-to-prescribed-ambient thermal path"),
            Rule("referenceKelvin","K",100,1000,298.15,"Channel-resistance thermal origin"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit junction initialization, not solved thermal equilibrium"),
            Rule("minimumKelvin","K",100,999,200,"Lower constitutive die/chamber support"),
            Rule("maximumKelvin","K",101,1000,500,"Upper constitutive support; no damage/shutdown inferred"),
            Rule("initialGateVolts","V",0,50,0,"Explicit identical initial five-gate field voltage, not accepted drive command"),
            Rule("maximumGateVolts","V",1,100,20,"Signed internal gate voltage magnitude support"),
            Rule("signalUnderVolts","V",0,50,2,"Supported signal excursion below VSS; no clamp or diode invented"),
            Rule("signalOverVolts","V",0,50,2,"Supported signal excursion above actual VDD"),
            Rule("maximumPinAmps","A",.001,100,1,"Actual total external conduction/displacement current refusal bound, not current limiting"),
            Rule("maximumStep","s",1e-10,.01,50e-9,"Actual common integration cap; gate charge and external source edges share one solve")
        });
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public WeightedDacModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var value in Inputs.Export()) DifferentialLinkModel.RequireExact(value);
            if(V("powerOff")>=V("powerOn")||V("powerOn")>=V("maximumSupply")) throw new ArgumentException("Ordered actual weighted DAC supply hysteresis required.");
            if(V("logicLow")>=V("logicHigh")) throw new ArgumentException("Ordered actual control Schmitt band required.");
            if(V("gateThreshold")>=V("gateFull")||V("gateFull")>V("maximumGateVolts")) throw new ArgumentException("Ordered supported internal conduction gate thresholds required.");
            if(V("initialGateVolts")>V("maximumGateVolts")) throw new ArgumentException("Explicit gate initialization outside support.");
            if(V("gateOffOhms")<=V("gateOnOhms")||V("offOhms")<=V("onOhms")) throw new ArgumentException("Declared off paths must exceed corresponding active resistance.");
            if(V("maximumStep")>V("gateOnOhms")*V("gateFarads")) throw new ArgumentException("Common cap must resolve declared gate-driver/base-cap time coefficient.");
            RequireKelvin(V("initialKelvin"));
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
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual weighted DAC die/chamber temperature");
        public void RequirePins(Func<string,double> relative)
        {
            double supply=relative("VDD");
            Range(supply,0,V("maximumSupply"),"Actual weighted DAC positive supply");
            foreach(string pin in Pins.Where(p=>p!="VDD"&&p!="VSS"))
                Range(relative(pin),-V("signalUnderVolts"),supply+V("signalOverVolts"),"Actual "+pin+" support; no signal clamp/backpower law");
        }
        public WeightedDacModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent weighted DAC coefficient required.");
            return new WeightedDacModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static WeightedDacModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational four-bit finite-gate-charge resistor DAC; not a commercial CMOS switch or manufacturer charge-injection profile");
            return new WeightedDacModel("educational.five-gate.weighted-dac",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe() => "Independent nine-pin four-bit binary-weighted passive DAC with four bit-gate fields, one separate enable-gate field and die temperature. Actual D0..D3 and EN endpoint decisions command finite gate rail drivers. Real OUT-to-VREF and OUT-to-VSS weighted resistor paths depend on actual gate voltages, never an ideal code voltage. VREF must supply real ladder current and can sag through its actual source. Gate-to-OUT/VREF capacitances exchange real charge and source work. Bit-transition overlap, finite enable discharge, output load and temperature affect actual conversion. Not an R-2R topology, calibrated CMOS implementation, mismatch/noise/INL/DNL or manufacturer glitch/settling profile. No clamps/body diodes/backpower/current limit or hidden output source is inferred. Capacitor BE defect is numerical, not die heat.";
    }
}
