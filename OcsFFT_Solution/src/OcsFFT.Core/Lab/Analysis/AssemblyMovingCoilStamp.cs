using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyMovingCoilStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.MovingCoil;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("N"));
            m.RequireAmbient(part.Environment.Before);
            m.RequireAmbient(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireAmbient(edge.ValueAfter);
            add(MovingCoilModel.Current,"A",m.V("initialCurrent"),-m.V("maximumAmps"),m.V("maximumAmps"),1,1e-9);
            add(MovingCoilModel.Position,"m",m.V("initialPosition"),-m.V("maximumPosition"),m.V("maximumPosition"),.001,1e-11);
            add(MovingCoilModel.Velocity,"m/s",m.V("initialVelocity"),-m.V("maximumVelocity"),m.V("maximumVelocity"),1,1e-9);
            add(MovingCoilModel.Pressure,"Pa",m.V("initialPressure"),-m.V("maximumPressure"),m.V("maximumPressure"),100,1e-6);
            add(MovingCoilModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.MovingCoil;
            double S(string key) => e.State(part,key);
            double P(string key) => layout.State(t.Previous,part,key);
            var p=new MovingCoilConstitutive(m,t.Step,e.Voltage(part,"P","N"),layout.Pin(t.Previous,part,"P")-layout.Pin(t.Previous,part,"N"),
                S(MovingCoilModel.Current),P(MovingCoilModel.Current),S(MovingCoilModel.Position),P(MovingCoilModel.Position),S(MovingCoilModel.Velocity),P(MovingCoilModel.Velocity),S(MovingCoilModel.Temperature),P(MovingCoilModel.Temperature),S(MovingCoilModel.Pressure),P(MovingCoilModel.Pressure),part.Environment.At(t.Midpoint));
            e.Current(part,"P",p.TerminalAmps);
            e.Current(part,"N",-p.TerminalAmps);
            e.Equation(part,MovingCoilModel.Current,p.ElectricalResidual);
            e.Equation(part,MovingCoilModel.Position,p.KinematicResidual);
            e.Equation(part,MovingCoilModel.Velocity,p.MechanicalResidual);
            e.Equation(part,MovingCoilModel.Pressure,p.PressureResidual);
            e.Equation(part,MovingCoilModel.Temperature,p.ThermalResidual);
            foreach(var item in p.Observations) e.Observe(part,"moving-coil."+item.Key,item.Value.Unit,item.Value.Value);
            if(!e.Strict) return;
            m.RequirePins(pin=>e.Voltage(part,pin,"N"));
            m.RequireKelvin(p.Kelvin);
            m.RequireAmbient(p.Ambient);
            InstrumentedInputs.Range(p.Amps,-m.V("maximumAmps"),m.V("maximumAmps"),"Actual winding current support");
            InstrumentedInputs.Range(p.Position,-m.V("maximumPosition"),m.V("maximumPosition"),"Actual cone excursion support; no invented hard stop");
            InstrumentedInputs.Range(p.Velocity,-m.V("maximumVelocity"),m.V("maximumVelocity"),"Actual cone velocity support");
            InstrumentedInputs.Range(p.Pressure,-m.V("maximumPressure"),m.V("maximumPressure"),"Actual linear cavity gauge-pressure support");
            InstrumentedInputs.Range(p.TerminalAmps,-m.V("maximumAmps"),m.V("maximumAmps"),"Actual moving-coil total terminal current");
            if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Moving-coil accepted interval exceeds constitutive cap.");
        }
    }
}
