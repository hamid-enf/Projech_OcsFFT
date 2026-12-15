using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyPhotovoltaicStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.Photovoltaic;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("N"));
            m.RequireAmbient(part.Environment.Before);
            m.RequireAmbient(part.Environment.During);
            m.RequireLight(part.Drive.Before);
            m.RequireLight(part.Drive.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireAmbient(edge.ValueAfter);
            if(part.Drive.Timeline!=null)
                foreach(var edge in part.Drive.Timeline.Edges) m.RequireLight(edge.ValueAfter);
            add(PhotovoltaicModel.Junction,"V",m.V("initialJunctionVolts"),-m.V("maximumForwardVolts"),m.V("maximumReverseVolts"),1,1e-10);
            add(PhotovoltaicModel.Carrier,"C",m.V("initialCarrierCoulombs"),0,m.V("maximumCarrierCoulombs"),1e-6,1e-14);
            add(PhotovoltaicModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.Photovoltaic;
            var p=new PhotovoltaicConstitutive(m,t.Step,e.Voltage(part,"P","N"),layout.Pin(t.Previous,part,"P")-layout.Pin(t.Previous,part,"N"),
                e.State(part,PhotovoltaicModel.Junction),layout.State(t.Previous,part,PhotovoltaicModel.Junction),e.State(part,PhotovoltaicModel.Carrier),layout.State(t.Previous,part,PhotovoltaicModel.Carrier),
                e.State(part,PhotovoltaicModel.Temperature),layout.State(t.Previous,part,PhotovoltaicModel.Temperature),part.Environment.At(t.Midpoint),part.Drive.At(t.Midpoint));
            e.Current(part,"P",p.TerminalAmps);
            e.Current(part,"N",-p.TerminalAmps);
            e.Equation(part,PhotovoltaicModel.Junction,p.JunctionResidual);
            e.Equation(part,PhotovoltaicModel.Carrier,p.CarrierResidual);
            e.Equation(part,PhotovoltaicModel.Temperature,p.ThermalResidual);
            foreach(var item in p.Observations) e.Observe(part,"photovoltaic."+item.Key,item.Value.Unit,item.Value.Value);
            if(!e.Strict) return;
            m.RequirePins(pin=>e.Voltage(part,pin,"N"));
            m.RequireJunction(p.JunctionVolts);
            m.RequireCarrier(p.CarrierCharge);
            m.RequireKelvin(p.Kelvin);
            m.RequireAmbient(p.Ambient);
            m.RequireLight(p.Irradiance);
            foreach(double amps in new[] {p.TerminalAmps,p.LeadAmps,p.JunctionAmps,p.CollectedAmps,p.RecombinedAmps}) InstrumentedInputs.Range(amps,-m.V("maximumAmps"),m.V("maximumAmps"),"Actual illuminated-junction current support");
            if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Actual photovoltaic interval exceeds common cap.");
        }
    }
}
