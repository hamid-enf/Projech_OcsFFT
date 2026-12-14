using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyWeightedDacStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.WeightedDac;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("VSS"));
            m.RequireKelvin(part.Environment.Before);
            m.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireKelvin(edge.ValueAfter);
            for(int channel=0;channel<5;channel++) add(WeightedDacModel.Gate(channel),"V",m.V("initialGateVolts"),-m.V("maximumGateVolts"),m.V("maximumGateVolts"),1,1e-10);
            add(WeightedDacModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.WeightedDac;
            double Relative(string pin) => e.Voltage(part,pin,"VSS");
            double Previous(string pin) => layout.Pin(t.Previous,part,pin)-layout.Pin(t.Previous,part,"VSS");
            var gates=Enumerable.Range(0,5).Select(c=>e.State(part,WeightedDacModel.Gate(c))).ToArray();
            var old=Enumerable.Range(0,5).Select(c=>layout.State(t.Previous,part,WeightedDacModel.Gate(c))).ToArray();
            double kelvin=e.State(part,WeightedDacModel.Temperature),prior=layout.State(t.Previous,part,WeightedDacModel.Temperature);
            var law=new WeightedDacConstitutive(m,WeightedDacHybrid.Word(t.Memory,part.Id),t.Step,Relative,Previous,gates,old,kelvin,prior,part.Environment.At(t.Midpoint));
            foreach(var pin in law.Currents) e.Current(part,pin.Key,pin.Value);
            for(int channel=0;channel<5;channel++) e.Equation(part,WeightedDacModel.Gate(channel),law.GateResiduals[channel]);
            e.Equation(part,WeightedDacModel.Temperature,law.ThermalResidual);
            foreach(var observation in law.Observations) e.Observe(part,"weighted-dac."+observation.Key,observation.Value.Unit,observation.Value.Value);
            if(e.Strict)
            {
                m.RequirePins(Relative);
                m.RequireKelvin(kelvin);
                m.RequireKelvin(law.Ambient);
                foreach(var current in law.Currents) InstrumentedInputs.Range(current.Value,-m.V("maximumPinAmps"),m.V("maximumPinAmps"),"Actual weighted DAC terminal current support");
                if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Accepted weighted DAC interval exceeds constitutive cap.");
            }
        }
    }
}
