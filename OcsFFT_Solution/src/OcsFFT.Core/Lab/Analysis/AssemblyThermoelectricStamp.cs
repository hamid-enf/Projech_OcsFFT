using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyThermoelectricStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var model=part.Analog?.Thermoelectric;
            if(model==null) return;
            model.RequirePins(p=>pin(p)-pin("N"));
            model.RequireAmbient(part.Environment.Before);
            model.RequireAmbient(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) model.RequireAmbient(edge.ValueAfter);
            add(ThermoelectricModel.Current,"A",model.V("initialCurrent"),-model.V("maximumAmps"),model.V("maximumAmps"),1,1e-9);
            add(ThermoelectricModel.Hot,"K",model.V("initialHotKelvin"),model.V("minimumKelvin"),model.V("maximumKelvin"),300,1e-8);
            add(ThermoelectricModel.Cold,"K",model.V("initialColdKelvin"),model.V("minimumKelvin"),model.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            var m=part.Analog.Thermoelectric;
            double Old(string key) => layout.State(interval.Previous,part,key);
            var law=new ThermoelectricConstitutive(m,interval.Step,e.Voltage(part,"P","N"),layout.Pin(interval.Previous,part,"P")-layout.Pin(interval.Previous,part,"N"),
                e.State(part,ThermoelectricModel.Current),Old(ThermoelectricModel.Current),e.State(part,ThermoelectricModel.Hot),Old(ThermoelectricModel.Hot),
                e.State(part,ThermoelectricModel.Cold),Old(ThermoelectricModel.Cold),part.Environment.At(interval.Midpoint));
            e.Current(part,"P",law.TerminalAmps);
            e.Current(part,"N",-law.TerminalAmps);
            e.Equation(part,ThermoelectricModel.Current,law.ElectricalResidual);
            e.Equation(part,ThermoelectricModel.Hot,law.HotResidual);
            e.Equation(part,ThermoelectricModel.Cold,law.ColdResidual);
            foreach(var item in law.Observations) e.Observe(part,"thermoelectric."+item.Key,item.Value.Unit,item.Value.Value);
            if(!e.Strict) return;
            m.RequirePins(p=>e.Voltage(part,p,"N"));
            m.RequireKelvin(law.HotKelvin);
            m.RequireKelvin(law.ColdKelvin);
            m.RequireKelvin(law.HotReservoir);
            m.RequireKelvin(law.ColdReservoir);
            InstrumentedInputs.Range(law.TerminalAmps,-m.V("maximumAmps"),m.V("maximumAmps"),"Actual thermoelectric total terminal current");
            if(interval.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Actual thermoelectric interval exceeds common constitutive cap.");
        }
    }
}
