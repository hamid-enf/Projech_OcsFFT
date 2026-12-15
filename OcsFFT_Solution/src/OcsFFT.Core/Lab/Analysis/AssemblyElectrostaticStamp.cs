using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyElectrostaticStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.Electrostatic;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("N"));
            m.RequireAmbient(part.Environment.Before);
            m.RequireAmbient(part.Environment.During);
            m.RequireForce(part.Drive.Before);
            m.RequireForce(part.Drive.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireAmbient(edge.ValueAfter);
            if(part.Drive.Timeline!=null)
                foreach(var edge in part.Drive.Timeline.Edges) m.RequireForce(edge.ValueAfter);
            add(ElectrostaticModel.Position,"m",m.V("initialPosition"),-m.V("maximumPosition"),m.V("maximumPosition"),.001,1e-11);
            add(ElectrostaticModel.Velocity,"m/s",m.V("initialVelocity"),-m.V("maximumVelocity"),m.V("maximumVelocity"),1,1e-9);
            add(ElectrostaticModel.Absorption,"V",m.V("initialAbsorptionVolts"),-m.V("maximumVolts"),m.V("maximumVolts"),10,1e-10);
            add(ElectrostaticModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.Electrostatic;
            double S(string key) => e.State(part,key);
            double Old(string key) => layout.State(t.Previous,part,key);
            var p=new ElectrostaticConstitutive(m,t.Step,e.Voltage(part,"P","N"),layout.Pin(t.Previous,part,"P")-layout.Pin(t.Previous,part,"N"),
                S(ElectrostaticModel.Position),Old(ElectrostaticModel.Position),S(ElectrostaticModel.Velocity),Old(ElectrostaticModel.Velocity),
                S(ElectrostaticModel.Absorption),Old(ElectrostaticModel.Absorption),S(ElectrostaticModel.Temperature),Old(ElectrostaticModel.Temperature),part.Environment.At(t.Midpoint),part.Drive.At(t.Midpoint));
            e.Current(part,"P",p.TerminalAmps);
            e.Current(part,"N",-p.TerminalAmps);
            e.Equation(part,ElectrostaticModel.Position,p.KinematicResidual);
            e.Equation(part,ElectrostaticModel.Velocity,p.MechanicalResidual);
            e.Equation(part,ElectrostaticModel.Absorption,p.AbsorptionResidual);
            e.Equation(part,ElectrostaticModel.Temperature,p.ThermalResidual);
            foreach(var item in p.Observations) e.Observe(part,"electrostatic."+item.Key,item.Value.Unit,item.Value.Value);
            if(!e.Strict) return;
            m.RequirePins(pin=>e.Voltage(part,pin,"N"));
            m.RequirePosition(p.Position);
            m.RequireVelocity(p.Velocity);
            m.RequireVolts(p.AbsorptionVolts);
            m.RequireKelvin(p.Kelvin);
            m.RequireAmbient(p.Ambient);
            m.RequireForce(p.LoadForce);
            foreach(double amps in new[] {p.TerminalAmps,p.AbsorptionAmps}) InstrumentedInputs.Range(amps,-m.V("maximumAmps"),m.V("maximumAmps"),"Actual electrostatic terminal/dielectric current support");
            if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Actual electrostatic interval exceeds common cap.");
        }
    }
}
