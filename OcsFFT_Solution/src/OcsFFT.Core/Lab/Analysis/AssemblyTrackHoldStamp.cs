using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyTrackHoldStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.TrackHold;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("VSS"));
            m.RequireKelvin(part.Environment.Before);
            m.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireKelvin(edge.ValueAfter);
            add(TrackHoldModel.Gate,"V",m.V("initialGateVolts"),-m.V("maximumGateVolts"),m.V("maximumGateVolts"),1,1e-10);
            add(TrackHoldModel.Absorption,"V",m.V("initialAbsorptionVolts"),-m.V("maximumGateVolts"),m.V("maximumGateVolts"),1,1e-10);
            add(TrackHoldModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.TrackHold;
            double V(string pin) => e.Voltage(part,pin,"VSS");
            double Old(string pin) => layout.Pin(t.Previous,part,pin)-layout.Pin(t.Previous,part,"VSS");
            double State(string key) => e.State(part,key);
            double Before(string key) => layout.State(t.Previous,part,key);
            var law=new TrackHoldConstitutive(m,TrackHoldHybrid.Command(t.Memory,part.Id),t.Step,V,Old,
                State(TrackHoldModel.Gate),Before(TrackHoldModel.Gate),State(TrackHoldModel.Absorption),Before(TrackHoldModel.Absorption),State(TrackHoldModel.Temperature),Before(TrackHoldModel.Temperature),part.Environment.At(t.Midpoint));
            foreach(var pin in law.Currents) e.Current(part,pin.Key,pin.Value);
            e.Equation(part,TrackHoldModel.Gate,law.GateResidual);
            e.Equation(part,TrackHoldModel.Absorption,law.AbsorptionResidual);
            e.Equation(part,TrackHoldModel.Temperature,law.ThermalResidual);
            foreach(var item in law.Observations) e.Observe(part,"track-hold."+item.Key,item.Value.Unit,item.Value.Value);
            if(!e.Strict) return;
            m.RequirePins(V);
            m.RequireKelvin(law.Kelvin);
            m.RequireKelvin(law.Ambient);
            foreach(var pin in law.Currents) InstrumentedInputs.Range(pin.Value,-m.V("maximumPinAmps"),m.V("maximumPinAmps"),"Actual track/hold terminal current support");
            if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Accepted track/hold interval exceeds constitutive cap.");
        }
    }
}
