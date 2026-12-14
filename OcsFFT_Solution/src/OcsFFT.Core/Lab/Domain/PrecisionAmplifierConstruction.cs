using System;
using System.Collections.Generic;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class PrecisionAmplifierConstruction
    {
        public InstrumentedFamily Family { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules(InstrumentedFamily family)
        {
            if(family!=InstrumentedFamily.InstrumentationAmplifier&&family!=InstrumentedFamily.HighSpeedAmplifier) throw new ArgumentException("Independent instrumentation or high-speed law required.");
            var list=new List<InstrumentedRule> {
                Rule("inputOhms","ohm",1e3,1e15,1e9,"Each input to signal reference resistance"),
                Rule("biasAmps","A",-1e-3,1e-3,1e-9,"Signed DC current into each input"),
                Rule("offsetVolts","V",-.1,.1,1e-5,"Input-referred differential offset"),
                Rule("cmrrDb","dB",0,180,90,"Constant common-mode rejection, not a frequency response"),
                Rule("outputOhms","ohm",.001,1e6,25,"Finite output stage resistance"),
                Rule("outputHeadroom","V",0,20,.3,"Symmetric internal-source rail headroom"),
                Rule("slewRate","V/s",1,1e12,family==InstrumentedFamily.HighSpeedAmplifier?1e8:1e5,"Internal first-stage source slew boundary"),
                Rule("currentLimit","A",1e-6,100,.03,"Symmetric output current clamp"),
                Rule("idleAmps","A",1e-9,1,family==InstrumentedFamily.HighSpeedAmplifier?.005:.001,"Assumed rail-to-rail idle current"),
                Rule("minimumSupplySpan","V",.1,100,3,"Minimum positive minus negative rail span"),
                Rule("maximumSupplySpan","V",3,1000,30,"Maximum rail span"),
                Rule("inputHeadroom","V",0,20,.5,"Common-mode input support measured inward from each rail"),
                Rule("maximumDifferentialV","V",1e-6,100,1,"Absolute differential input support"),
                Rule("signalReference","V",-100,100,0,"Signal reference for input leakage and common-mode error")
            };
            if(family==InstrumentedFamily.InstrumentationAmplifier)
            {
                list.Add(Rule("gainBase","1",.1,100,1,"Three-amplifier macro base differential gain"));
                list.Add(Rule("gainOhms","ohm",1,1e8,50000,"External gain-resistor numerator"));
                list.Add(Rule("gainResistor","ohm",1,1e12,5000,"Independent external gain-setting resistor"));
                list.Add(Rule("bandwidthHz","Hz",.1,1e9,20000,"Closed-loop internal-source bandwidth at selected gain"));
                list.Add(Rule("referenceOhms","ohm",1,1e12,1e6,"Reference terminal loading resistance to signal reference"));
            }
            else
            {
                list.Add(Rule("openLoopGain","1",1,1e8,10000,"Finite differential DC open-loop gain"));
                list.Add(Rule("dominantHz","Hz",.1,1e9,10000,"First open-loop pole frequency"));
                list.Add(Rule("secondPoleHz","Hz",1,1e10,5e7,"Independent second open-loop pole; no delay is invented"));
            }
            return list.AsReadOnly();
        }
        public PrecisionAmplifierConstruction(string id,InstrumentedFamily family,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules(family),values);
            Family=family;
            if(Inputs["minimumSupplySpan"]>=Inputs["maximumSupplySpan"]||2*Inputs["outputHeadroom"]>=Inputs["minimumSupplySpan"]||2*Inputs["inputHeadroom"]>=Inputs["minimumSupplySpan"]) throw new ArgumentException("Amplifier supply, output and input headrooms are inconsistent.");
            if(family==InstrumentedFamily.HighSpeedAmplifier&&Inputs["secondPoleHz"]<=Inputs["dominantHz"]) throw new ArgumentException("High-speed second pole must exceed dominant pole.");
        }
        public double Gain => Family==InstrumentedFamily.InstrumentationAmplifier?Inputs["gainBase"]+Inputs["gainOhms"]/Inputs["gainResistor"]:Inputs["openLoopGain"];
        public double FirstTau => 1/(2*Math.PI*Inputs[Family==InstrumentedFamily.InstrumentationAmplifier?"bandwidthHz":"dominantHz"]);
        public double SecondTau => Family==InstrumentedFamily.HighSpeedAmplifier?1/(2*Math.PI*Inputs["secondPoleHz"]):0;
        public void RequireSupply(double negative,double positive)
        {
            Finite(negative,"Negative rail");
            Finite(positive,"Positive rail");
            Range(positive-negative,Inputs["minimumSupplySpan"],Inputs["maximumSupplySpan"],"Amplifier rail span");
            if(negative< -1000||positive>1000) throw new ArgumentException("Amplifier rail absolute support exceeded.");
        }
        public void RequireInputs(double plus,double minus,double negative,double positive)
        {
            RequireSupply(negative,positive);
            Range(plus,negative+Inputs["inputHeadroom"],positive-Inputs["inputHeadroom"],"Noninverting input");
            Range(minus,negative+Inputs["inputHeadroom"],positive-Inputs["inputHeadroom"],"Inverting input");
            Range(plus-minus,-Inputs["maximumDifferentialV"],Inputs["maximumDifferentialV"],"Differential input");
        }
        public double Target(double plus,double minus,double reference,double negative,double positive)
        {
            RequireInputs(plus,minus,negative,positive);
            Range(reference,negative,positive,"Amplifier reference terminal");
            double common=(plus+minus)*.5-Inputs["signalReference"];
            double equivalent=plus-minus+Inputs["offsetVolts"]+common/Math.Pow(10,Inputs["cmrrDb"]/20);
            double output=(Family==InstrumentedFamily.InstrumentationAmplifier?reference:0)+Gain*equivalent;
            return Math.Clamp(output,negative+Inputs["outputHeadroom"],positive-Inputs["outputHeadroom"]);
        }
        public double InputCurrent(double volts)
        {
            Finite(volts,"Amplifier input voltage");
            return (volts-Inputs["signalReference"])/Inputs["inputOhms"]+Inputs["biasAmps"];
        }
        public double OutputCurrent(double internalSource,double terminal)
        {
            Finite(internalSource,"Amplifier internal source");
            Finite(terminal,"Amplifier output voltage");
            return Math.Clamp((internalSource-terminal)/Inputs["outputOhms"],-Inputs["currentLimit"],Inputs["currentLimit"]);
        }
        public double NextFirst(double previous,double target,double step)
        {
            Finite(previous,"Amplifier previous first state");
            Finite(target,"Amplifier target");
            Range(step,1e-10,10,"Amplifier integration step");
            double ratio=step/FirstTau,unconstrained=(previous+ratio*target)/(1+ratio);
            return previous+Math.Clamp(unconstrained-previous,-Inputs["slewRate"]*step,Inputs["slewRate"]*step);
        }
        public double NextSecond(double previous,double first,double step)
        {
            Finite(previous,"Amplifier previous second state");
            Finite(first,"Amplifier first state");
            Range(step,1e-10,10,"Amplifier integration step");
            if(SecondTau==0) return first;
            double ratio=step/SecondTau;
            return (previous+ratio*first)/(1+ratio);
        }
    }
}
