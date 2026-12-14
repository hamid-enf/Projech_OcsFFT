using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyMuxStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.Multiplexer;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("VSS"));
            m.RequireKelvin(part.Environment.Before);
            m.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireKelvin(edge.ValueAfter);
            for(int channel=0;channel<4;channel++) add(AnalogMultiplexerModel.Gate(channel),"V",m.V("initialGateVolts"),-m.V("maximumGateVolts"),m.V("maximumGateVolts"),1,1e-10);
            add(AnalogMultiplexerModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.Multiplexer;
            double Relative(string pin) => e.Voltage(part,pin,"VSS");
            double Previous(string pin) => layout.Pin(t.Previous,part,pin)-layout.Pin(t.Previous,part,"VSS");
            var gates=Enumerable.Range(0,4).Select(c=>e.State(part,AnalogMultiplexerModel.Gate(c))).ToArray();
            var old=Enumerable.Range(0,4).Select(c=>layout.State(t.Previous,part,AnalogMultiplexerModel.Gate(c))).ToArray();
            double kelvin=e.State(part,AnalogMultiplexerModel.Temperature),prior=layout.State(t.Previous,part,AnalogMultiplexerModel.Temperature);
            var law=new MuxConstitutive(m,MuxHybrid.Selection(t.Memory,part.Id),t.Step,Relative,Previous,gates,old,kelvin,prior,part.Environment.At(t.Midpoint));
            foreach(var pin in law.Currents) e.Current(part,pin.Key,pin.Value);
            for(int channel=0;channel<4;channel++) e.Equation(part,AnalogMultiplexerModel.Gate(channel),law.GateResiduals[channel]);
            e.Equation(part,AnalogMultiplexerModel.Temperature,law.ThermalResidual);
            foreach(var observation in law.Observations) e.Observe(part,"mux."+observation.Key,observation.Value.Unit,observation.Value.Value);
            if(e.Strict)
            {
                m.RequirePins(Relative);
                m.RequireKelvin(kelvin);
                m.RequireKelvin(law.Ambient);
                foreach(var current in law.Currents) InstrumentedInputs.Range(current.Value,-m.V("maximumPinAmps"),m.V("maximumPinAmps"),"Actual mux terminal current support");
                if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Accepted mux interval exceeds constitutive cap.");
            }
        }
    }
}
