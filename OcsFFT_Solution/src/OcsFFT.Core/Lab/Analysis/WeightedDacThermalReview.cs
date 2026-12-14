using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacThermalRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double DriverHeat { get; }
        public double LadderHeat { get; }
        public double LeakageHeat { get; }
        public double BiasHeat { get; }
        public double Heat => DriverHeat+LadderHeat+LeakageHeat+BiasHeat;
        public double ThermalIncrement { get; }
        public double AmbientExport { get; }
        public double Closure => ThermalIncrement+AmbientExport-Step*Heat;
        public double RetainedDifference { get; }
        internal WeightedDacThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.WeightedDac;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            Seconds=point.Seconds;
            Step=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            int word=WeightedDacHybrid.Word(previous.NextMemory,component);
            double driver=0,leak=V("VDD")*V("VDD")/m.V("supplyLeakOhms");
            for(int gate=0;gate<5;gate++)
            {
                double volts=point.State(run.Layout,part,WeightedDacModel.Gate(gate));
                bool high=word>=0&&(word&(1<<gate))!=0;
                driver+=(V("VDD")-volts)*(V("VDD")-volts)/m.V(high?"gateOnOhms":"gateOffOhms")+volts*volts/m.V(high?"gateOffOhms":"gateOnOhms");
            }
            foreach(string pin in WeightedDacModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) leak+=V(pin)*V(pin)/m.V(pin=="EN"||pin.StartsWith("D",StringComparison.Ordinal)?"logicLeakOhms":"signalLeakOhms");
            DriverHeat=driver;
            LadderHeat=new WeightedDacPathReview(run,component,endpoint).Bits.Sum(p=>p.Heat);
            LeakageHeat=leak;
            BiasHeat=word>=0?V("VDD")*m.V("biasAmps"):0;
            double kelvin=point.State(run.Layout,part,WeightedDacModel.Temperature);
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-previous.State(run.Layout,part,WeightedDacModel.Temperature));
            AmbientExport=Step*m.V("ambientConductance")*(kelvin-part.Environment.At((Seconds+previous.Seconds)*.5));
            RetainedDifference=Heat-point.Observation(component,"weighted-dac.heat");
        }
    }
    public sealed class WeightedDacThermalReview
    {
        public IReadOnlyList<WeightedDacThermalRow> Rows { get; }
        public WeightedDacThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty DAC thermal window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.WeightedDac==null) throw new ArgumentException("Independent DAC required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new WeightedDacThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Independent actual five-driver / ladder / leakage / bias heat and die balance\nMaximum independently reconstructed minus retained heat "+N(Rows.Max(p=>Math.Abs(p.RetainedDifference)))+" W; combined thermal closure "+N(Rows.Sum(p=>p.Closure))+" J\nDriver/ladder/leakage/bias energy "+N(Rows.Sum(p=>p.Step*p.DriverHeat))+" / "+N(Rows.Sum(p=>p.Step*p.LadderHeat))+" / "+N(Rows.Sum(p=>p.Step*p.LeakageHeat))+" / "+N(Rows.Sum(p=>p.Step*p.BiasHeat))+" J\nThe shared constitutive evaluator is not called. Gate and pin field increments and numerical BE defects are excluded from physical die heating. Ladder power can be supplied by the actual reference source independently of VDD. Negative ambient export imports chamber heat. This lumped thermal balance is not spatial die/package FEA, matched resistor drift characterization or hardware lifetime qualification.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,driver_W,ladder_W,leakage_W,bias_W,die_increment_J,ambient_export_J,closure_J,heat_difference_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.DriverHeat),N(p.LadderHeat),N(p.LeakageHeat),N(p.BiasHeat),N(p.ThermalIncrement),N(p.AmbientExport),N(p.Closure),N(p.RetainedDifference)));
            return text.ToString();
        }
    }
}
