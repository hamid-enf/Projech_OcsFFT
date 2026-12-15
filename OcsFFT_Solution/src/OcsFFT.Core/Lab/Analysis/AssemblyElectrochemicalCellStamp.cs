using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyElectrochemicalCellStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> pin)
        {
            var m=part.Analog?.ElectrochemicalCell;
            if(m==null) return;
            m.RequirePins(p=>pin(p)-pin("N"));
            m.RequireAmbient(part.Environment.Before);
            m.RequireAmbient(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireAmbient(edge.ValueAfter);
            add(ElectrochemicalCellModel.Charge,"1",m.V("initialFraction"),m.V("minimumFraction"),m.V("maximumFraction"),1,1e-11);
            add(ElectrochemicalCellModel.Fast,"V",m.V("initialFastVolts"),-m.V("maximumPolarization"),m.V("maximumPolarization"),1,1e-10);
            add(ElectrochemicalCellModel.Slow,"V",m.V("initialSlowVolts"),-m.V("maximumPolarization"),m.V("maximumPolarization"),1,1e-10);
            add(ElectrochemicalCellModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.ElectrochemicalCell;
            double S(string key) => e.State(part,key);
            double Old(string key) => layout.State(t.Previous,part,key);
            var p=new ElectrochemicalCellConstitutive(m,t.Step,e.Voltage(part,"P","N"),layout.Pin(t.Previous,part,"P")-layout.Pin(t.Previous,part,"N"),
                S(ElectrochemicalCellModel.Charge),Old(ElectrochemicalCellModel.Charge),S(ElectrochemicalCellModel.Fast),Old(ElectrochemicalCellModel.Fast),
                S(ElectrochemicalCellModel.Slow),Old(ElectrochemicalCellModel.Slow),S(ElectrochemicalCellModel.Temperature),Old(ElectrochemicalCellModel.Temperature),part.Environment.At(t.Midpoint));
            e.Current(part,"P",p.TerminalAmps);
            e.Current(part,"N",-p.TerminalAmps);
            e.Equation(part,ElectrochemicalCellModel.Charge,p.ChargeResidual);
            e.Equation(part,ElectrochemicalCellModel.Fast,p.FastResidual);
            e.Equation(part,ElectrochemicalCellModel.Slow,p.SlowResidual);
            e.Equation(part,ElectrochemicalCellModel.Temperature,p.ThermalResidual);
            foreach(var item in p.Observations) e.Observe(part,"electrochemical-cell."+item.Key,item.Value.Unit,item.Value.Value);
            if(!e.Strict) return;
            m.RequirePins(pin=>e.Voltage(part,pin,"N"));
            m.RequireFraction(p.Fraction);
            m.RequirePolarization(p.FastVolts);
            m.RequirePolarization(p.SlowVolts);
            m.RequireKelvin(p.Kelvin);
            m.RequireAmbient(p.Ambient);
            foreach(double amps in new[] {p.DeliveredAmps,p.TerminalAmps}) InstrumentedInputs.Range(amps,-m.V("maximumAmps"),m.V("maximumAmps"),"Actual electrochemical/terminal current support");
            if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Actual electrochemical-cell interval exceeds common cap.");
        }
    }
}
