using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class PowerStageControlDesign
    {
        public SwitchedPowerStageDesign PowerStage { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("referenceVolts","V",.01,10,2.4,"Actual finite independently wired PWM demand reference source"),
            Rule("referenceSourceOhms","ohm",1,1e6,100,"Actual reference source impedance"),
            Rule("rampPeakVolts","V",.1,10,3,"Explicit externally programmed staircase ramp upper scale"),
            Rule("rampSteps","1",4,128,16,"Actual finite staircase source levels per period; not a hidden exact continuous oscillator"),
            Rule("rampSourceOhms","ohm",1,1e6,1000,"Actual finite external ramp generator output impedance"),
            Rule("rampInjectionOhms","ohm",1,1e7,10000,"Actual ramp-to-comparator summing resistor"),
            Rule("feedbackOhms","ohm",1,1e9,100000,"Actual output-to-comparator summing resistor, not a hidden output-voltage clamp"),
            Rule("senseOhms","ohm",.001,100,.22,"Actual low-side switch current-sense shunt resistance"),
            Rule("senseThresholdVolts","V",.001,5,.5,"Actual PWM CS fault comparator trip voltage; no ideal current clipping"),
            Rule("extraLoadOhms","ohm",1,1e8,10,"Actual extra load behind a separate finite power switch"),
            Rule("loadOnFraction","1",.05,.7,.5,"Actual extra-load control source turn-on fraction of finite experiment duration"),
            Rule("loadOffFraction","1",.1,.9,.8,"Actual extra-load control turn-off fraction"),
            Rule("resetOnFraction","1",.1,.95,.85,"Explicit active-low controller reset pulse start fraction"),
            Rule("resetOffFraction","1",.2,.99,.9,"Explicit active-low controller reset pulse end fraction")
        });
        public PowerStageControlDesign(SwitchedPowerStageDesign powerStage,IEnumerable<ParameterSpec> coefficients)
        {
            PowerStage=powerStage??throw new ArgumentNullException(nameof(powerStage));
            if(powerStage.Topology!=SwitchedPowerTopology.Boost)
                throw new ArgumentException("This explicit proportional feedback/sense construction currently supports only the separately wired boost power stage.");
            Inputs=new InstrumentedInputs(powerStage.Id+".control",Rules,coefficients);
            foreach(var value in Inputs.Export())
            {
                RetainedPhysicalScalar.Exact(value);
                if(value.Validity!=null||value.FrequencyValidity!=null)
                    throw new ArgumentException("This exact design interchange uses law-level domains; optional scalar validity is not silently discarded.");
            }
            if(V("rampSteps")!=Math.Truncate(V("rampSteps"))||V("rampSteps")*powerStage.V("cycles")>1800)
                throw new ArgumentException("Explicit integral staircase count must fit the retained common source edge budget.");
            if(!(V("loadOnFraction")<V("loadOffFraction")&&V("loadOffFraction")<V("resetOnFraction")&&V("resetOnFraction")<V("resetOffFraction")))
                throw new ArgumentException("Explicit load-on, load-off, reset-on and reset-off experiment fractions must be strictly ordered.");
            if(V("referenceVolts")>=powerStage.V("logicVolts")||V("rampPeakVolts")>=powerStage.V("logicVolts"))
                throw new ArgumentException("Actual reference and external ramp scale must lie below the actual control source setpoint; runtime rail support remains independent.");
        }
        public double V(string key) => Inputs[key];
        public static PowerStageControlDesign Educational()
        {
            var stage=SwitchedPowerStageDesign.Educational(SwitchedPowerTopology.Boost);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational actual resistively summed boost feedback, external ramp, real shunt sensing and load/reset source program; not a calibrated regulator IC or stability guarantee");
            return new PowerStageControlDesign(stage,Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public PowerStageControlDesign With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing explicit control coefficient required.");
            if(evidence?.Source!=SourceKind.UserDefined) throw new ArgumentException("Changed educational control assumptions need explicit original UserDefined evidence.");
            return new PowerStageControlDesign(PowerStage,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p));
        }
    }
}
