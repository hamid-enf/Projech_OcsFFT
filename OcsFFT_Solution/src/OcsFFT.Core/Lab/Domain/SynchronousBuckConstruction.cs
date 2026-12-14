using System;
using System.Collections.Generic;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class BuckControlState
    {
        public double IntegratorDuty { get; }
        public double AppliedDuty { get; }
        public double ErrorVolts { get; }
        public bool Limited { get; }
        public BuckControlState(double integrator,double duty,double error,bool limited)
        {
            Finite(integrator,"PWM integrator state");
            Range(duty,0,1,"PWM duty");
            Finite(error,"PWM output error");
            IntegratorDuty=integrator;
            AppliedDuty=duty;
            ErrorVolts=error;
            Limited=limited;
        }
    }
    public sealed class SynchronousBuckConstruction
    {
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("targetV","V",.1,100,3.3,"Assumed output-control reference"),
            Rule("switchingHz","Hz",10,1e6,20000,"Fixed PWM oscillator frequency; cycle boundaries are explicit"),
            Rule("inductance","H",1e-9,10,1e-4,"Actual output inductor with constant linear L"),
            Rule("windingOhms","ohm",1e-4,100,.15,"Output inductor copper resistance"),
            Rule("highOhms","ohm",1e-4,100,.08,"Positive synchronous switch on resistance"),
            Rule("lowOhms","ohm",1e-4,100,.06,"Negative synchronous switch on resistance"),
            Rule("outputC","F",1e-12,1,4.7e-5,"Actual output capacitor, no inferred ESR or ESL"),
            Rule("proportional","1/V",0,10,.02,"Cycle-sampled proportional control coefficient"),
            Rule("integral","1/(V.s)",0,1e6,30,"Cycle-sampled integrator coefficient with conditional antiwindup"),
            Rule("minimumDuty","1",.01,.4,.02,"Minimum switching duty, no pulse-skipping model"),
            Rule("maximumDuty","1",.6,.99,.98,"Maximum switching duty, no bootstrap model"),
            Rule("heatCapacity","J/K",1e-6,100,.1,"Effective combined switch/inductor thermal capacity"),
            Rule("thermalResistance","K/W",.01,1e5,50,"Combined construction to ambient thermal resistance"),
            Rule("minimumKelvin","K",150,300,230,"Lower supported lumped construction temperature"),
            Rule("maximumKelvin","K",301,1000,450,"Thermal refusal boundary, not shutdown protection"),
            Rule("maximumAmps","A",.001,1000,5,"Absolute inductor current support, not a current-limiter law"),
            Rule("maximumOutputV","V",1,1000,30,"Absolute output-voltage support including negative excursions"),
            Rule("minimumInputV","V",.1,100,4,"Minimum fixed positive input supply"),
            Rule("maximumInputV","V",1,1000,30,"Maximum fixed input supply")
        });
        public SynchronousBuckConstruction(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            if(Inputs["minimumInputV"]>=Inputs["maximumInputV"]||Inputs["targetV"]>=Inputs["minimumInputV"]||Inputs["targetV"]>=Inputs["maximumOutputV"]) throw new ArgumentException("Buck target must lie below supported positive supply and output limits.");
            if(Inputs["minimumDuty"]>=Inputs["maximumDuty"]) throw new ArgumentException("Strictly ordered PWM duty support required.");
            if(Inputs["minimumDuty"]/Inputs["switchingHz"]<1e-10||(1-Inputs["maximumDuty"])/Inputs["switchingHz"]<1e-10) throw new ArgumentException("Both PWM phases must fit the supported physical clock resolution.");
        }
        public double Period => 1/Inputs["switchingHz"];
        public BuckControlState SampleControl(double previousIntegrator,double output,double supply)
        {
            Finite(previousIntegrator,"Previous buck control integrator");
            Range(output,-Inputs["maximumOutputV"],Inputs["maximumOutputV"],"Buck sensed output");
            Range(supply,Inputs["minimumInputV"],Inputs["maximumInputV"],"Buck fixed input supply");
            double error=Inputs["targetV"]-output;
            double feedforward=Inputs["targetV"]/supply;
            double delta=Inputs["integral"]*Period*error;
            double candidate=previousIntegrator+delta;
            double requested=feedforward+Inputs["proportional"]*error+candidate;
            bool upper=requested>Inputs["maximumDuty"],lower=requested<Inputs["minimumDuty"];
            if(upper&&delta>0||lower&&delta<0) candidate=previousIntegrator;
            requested=feedforward+Inputs["proportional"]*error+candidate;
            double applied=Math.Clamp(requested,Inputs["minimumDuty"],Inputs["maximumDuty"]);
            if(Math.Abs(candidate)>1000) throw new InvalidOperationException("Buck controller integrator support exhausted.");
            return new BuckControlState(candidate,applied,error,applied!=requested);
        }
        public void RequireState(double current,double output,double kelvin)
        {
            Range(current,-Inputs["maximumAmps"],Inputs["maximumAmps"],"Synchronous inductor current");
            Range(output,-Inputs["maximumOutputV"],Inputs["maximumOutputV"],"Buck output voltage");
            Range(kelvin,Inputs["minimumKelvin"],Inputs["maximumKelvin"],"Combined buck temperature");
        }
        public double PathResistance(bool high) => Inputs["windingOhms"]+Inputs[high?"highOhms":"lowOhms"];
        public double MagneticEnergy(double current)
        {
            Range(current,-Inputs["maximumAmps"],Inputs["maximumAmps"],"Inductor current for energy");
            return .5*Inputs["inductance"]*current*current;
        }
        public double CapacitorEnergy(double volts)
        {
            Range(volts,-Inputs["maximumOutputV"],Inputs["maximumOutputV"],"Output voltage for energy");
            return .5*Inputs["outputC"]*volts*volts;
        }
    }
}
