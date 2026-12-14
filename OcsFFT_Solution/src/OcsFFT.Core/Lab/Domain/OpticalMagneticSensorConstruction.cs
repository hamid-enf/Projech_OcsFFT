using System;
using System.Collections.Generic;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class PhotodiodeConstruction
    {
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("responsivity","A/W",.001,1,.45,"Assumed incident-spectrum responsivity; no spectral curve is inferred"),
            Rule("collectionTau","s",1e-10,1,2e-6,"Effective first-order carrier collection time"),
            Rule("junctionC","F",1e-15,1e-3,1e-10,"Constant junction capacitance, no voltage-dependent depletion fit"),
            Rule("darkAmps","A",1e-16,.01,1e-9,"Saturation current at imposed fixed junction temperature"),
            Rule("ideality","1",1,4,1.5,"Shockley ideality coefficient"),
            Rule("kelvin","K",200,500,298.15,"Imposed junction temperature, no photodiode heating solve"),
            Rule("shuntOhms","ohm",1e3,1e14,1e9,"Parallel junction leakage resistance"),
            Rule("maximumReverseV","V",.01,1000,30,"Reverse bias support, not avalanche voltage"),
            Rule("maximumForwardV","V",.01,2,.65,"Forward bias support"),
            Rule("maximumIncidentW","W",1e-9,1,.01,"Incident optical power support"),
            Rule("maximumAmps","A",1e-9,1,.05,"Absolute conductive-current support")
        });
        public PhotodiodeConstruction(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
        }
        public double ThermalVoltage => 8.617333262145e-5*Inputs["kelvin"]*Inputs["ideality"];
        public double PhotoTarget(double watts)
        {
            Range(watts,0,Inputs["maximumIncidentW"],"Incident optical power");
            return Inputs["responsivity"]*watts;
        }
        public double CollectedCurrent(double previous,double watts,double step)
        {
            Range(previous,0,Inputs["responsivity"]*Inputs["maximumIncidentW"],"Collected photocurrent state");
            Range(step,1e-10,10,"Carrier integration interval");
            double ratio=step/Inputs["collectionTau"];
            return (previous+ratio*PhotoTarget(watts))/(1+ratio);
        }
        internal double TrialCurrent(double anodeVolts,double collectedAmps)
        {
            Range(anodeVolts,-Inputs["maximumReverseV"],Inputs["maximumForwardV"],"Anode-to-cathode voltage");
            Range(collectedAmps,0,Inputs["maximumIncidentW"]*Inputs["responsivity"],"Collected photocurrent");
            double exponent=anodeVolts/ThermalVoltage;
            if(exponent>80) throw new InvalidOperationException("Photodiode exponential support exceeded.");
            double current=Inputs["darkAmps"]*(Math.Exp(exponent)-1)+anodeVolts/Inputs["shuntOhms"]-collectedAmps;
            return current;
        }
        public double ConductiveCurrent(double anodeVolts,double collectedAmps)
        {
            double current=TrialCurrent(anodeVolts,collectedAmps);
            if(Math.Abs(current)>Inputs["maximumAmps"]) throw new InvalidOperationException("Accepted photodiode current support exceeded.");
            return current;
        }
        public double Conductance(double anodeVolts)
        {
            Range(anodeVolts,-Inputs["maximumReverseV"],Inputs["maximumForwardV"],"Photodiode voltage");
            double exponent=anodeVolts/ThermalVoltage;
            if(exponent>80) throw new InvalidOperationException("Photodiode derivative exponential support exceeded.");
            return Inputs["darkAmps"]*Math.Exp(exponent)/ThermalVoltage+1/Inputs["shuntOhms"];
        }
    }
    public sealed class HallSensorConstruction
    {
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("offsetFraction","1",0,1,.5,"Zero-field output as fraction of actual supply"),
            Rule("sensitivity","1/T",.001,100,4,"Ratiometric output fraction per signed tesla"),
            Rule("responseTau","s",1e-9,1,2e-5,"First-order internal magnetic response time"),
            Rule("outputOhms","ohm",.01,1e6,100,"Finite output-stage resistance"),
            Rule("outputHeadroom","V",0,2,.15,"Symmetric source clipping headroom"),
            Rule("supplyAmps","A",1e-9,1,.003,"Assumed idle current; no unstated zero-power active stage"),
            Rule("minimumSupply","V",.1,20,3,"Supported positive supply minimum"),
            Rule("maximumSupply","V",3,100,6,"Supported positive supply maximum"),
            Rule("maximumTesla","T",1e-6,10,.1,"Signed field linear-law support before clipping"),
            Rule("maximumOutputAmps","A",1e-6,10,.02,"Absolute output-stage current boundary")
        });
        public HallSensorConstruction(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            if(Inputs["minimumSupply"]>=Inputs["maximumSupply"]||2*Inputs["outputHeadroom"]>=Inputs["minimumSupply"]) throw new ArgumentException("Hall supply and output swing supports are inconsistent.");
        }
        public double Target(double tesla,double supply)
        {
            Range(tesla,-Inputs["maximumTesla"],Inputs["maximumTesla"],"Signed normal magnetic field");
            Range(supply,Inputs["minimumSupply"],Inputs["maximumSupply"],"Hall supply");
            return Math.Clamp(supply*(Inputs["offsetFraction"]+Inputs["sensitivity"]*tesla),Inputs["outputHeadroom"],supply-Inputs["outputHeadroom"]);
        }
        public double Advance(double previous,double tesla,double supply,double step)
        {
            Range(previous,0,supply,"Hall internal source state");
            Range(step,1e-10,10,"Hall integration step");
            double ratio=step/Inputs["responseTau"];
            return (previous+ratio*Target(tesla,supply))/(1+ratio);
        }
        public double OutputCurrent(double source,double terminal)
        {
            Finite(source,"Hall internal source");
            Finite(terminal,"Hall output terminal");
            double current=(source-terminal)/Inputs["outputOhms"];
            if(Math.Abs(current)>Inputs["maximumOutputAmps"]) throw new InvalidOperationException("Hall output-stage current support exceeded.");
            return current;
        }
    }
}
