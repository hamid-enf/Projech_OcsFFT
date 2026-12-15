using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyShuntReferenceStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.ShuntReference;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("N"));
            m.RequireAmbient(part.Environment.Before);
            m.RequireAmbient(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireAmbient(edge.ValueAfter);
            add(ShuntReferenceModel.Junction,"V",m.V("initialJunctionVolts"),-m.V("maximumForwardVolts"),m.V("maximumReverseVolts"),1,1e-10);
            add(ShuntReferenceModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.ShuntReference;
            var p=new ShuntReferenceConstitutive(m,t.Step,e.Voltage(part,"P","N"),layout.Pin(t.Previous,part,"P")-layout.Pin(t.Previous,part,"N"),
                e.State(part,ShuntReferenceModel.Junction),layout.State(t.Previous,part,ShuntReferenceModel.Junction),e.State(part,ShuntReferenceModel.Temperature),layout.State(t.Previous,part,ShuntReferenceModel.Temperature),part.Environment.At(t.Midpoint));
            e.Current(part,"P",p.TerminalAmps);
            e.Current(part,"N",-p.TerminalAmps);
            e.Equation(part,ShuntReferenceModel.Junction,p.JunctionResidual);
            e.Equation(part,ShuntReferenceModel.Temperature,p.ThermalResidual);
            foreach(var item in p.Observations) e.Observe(part,"shunt-reference."+item.Key,item.Value.Unit,item.Value.Value);
            if(!e.Strict) return;
            m.RequirePins(pin=>e.Voltage(part,pin,"N"));
            m.RequireJunction(p.JunctionVolts);
            m.RequireKelvin(p.Kelvin);
            m.RequireAmbient(p.Ambient);
            foreach(double amps in new[] {p.TerminalAmps,p.LeadAmps,p.JunctionAmps}) InstrumentedInputs.Range(amps,-m.V("maximumAmps"),m.V("maximumAmps"),"Actual shunt-reference current support");
            if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Actual shunt-reference interval exceeds common cap.");
        }
    }
}
