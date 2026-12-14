using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxThermalRow
    {
        public double Start { get; }
        public double End { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double DriverHeat { get; }
        public double SignalHeat { get; }
        public double LeakageHeat { get; }
        public double BiasHeat { get; }
        public double Heat => DriverHeat+SignalHeat+LeakageHeat+BiasHeat;
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double Closure => ThermalIncrement+AmbientWork-(End-Start)*Heat;
        public double RetainedHeatDifference { get; }
        internal MuxThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.Multiplexer;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            Start=previous.Seconds;
            End=point.Seconds;
            Kelvin=point.State(run.Layout,part,AnalogMultiplexerModel.Temperature);
            Ambient=part.Environment.At((Start+End)*.5);
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            int selected=MuxHybrid.Selection(previous.NextMemory,component);
            double driver=0,signal=0,leak=V("VDD")*V("VDD")/m.V("supplyLeakOhms");
            double resistance=m.V("onOhms")*(1+m.V("channelAlpha")*(Kelvin-m.V("referenceKelvin")));
            for(int channel=0;channel<4;channel++)
            {
                double gate=point.State(run.Layout,part,AnalogMultiplexerModel.Gate(channel));
                double high=V("VDD")-gate;
                driver+=high*high/m.V(selected==channel?"gateOnOhms":"gateOffOhms");
                driver+=gate*gate/m.V(selected==channel?"gateOffOhms":"gateOnOhms");
                double normalized=Math.Clamp((gate-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
                double delta=V("COM")-V("X"+channel);
                signal+=delta*delta*(1/m.V("offOhms")+normalized*normalized/resistance);
            }
            foreach(string pin in AnalogMultiplexerModel.Pins.Where(p=>p!="VDD"&&p!="VSS"))
            {
                bool logic=pin=="EN"||pin=="S0"||pin=="S1";
                leak+=V(pin)*V(pin)/m.V(logic?"logicLeakOhms":"signalLeakOhms");
            }
            DriverHeat=driver;
            SignalHeat=signal;
            LeakageHeat=leak;
            BiasHeat=selected>=0?V("VDD")*m.V("biasAmps"):0;
            ThermalIncrement=m.V("thermalCapacity")*(Kelvin-previous.State(run.Layout,part,AnalogMultiplexerModel.Temperature));
            AmbientWork=(End-Start)*m.V("ambientConductance")*(Kelvin-Ambient);
            RetainedHeatDifference=Heat-point.Observation(component,"mux.heat");
        }
    }
    public sealed class MuxThermalReview
    {
        public IReadOnlyList<MuxThermalRow> Rows { get; }
        public double DriverJoules => Rows.Sum(p=>(p.End-p.Start)*p.DriverHeat);
        public double SignalJoules => Rows.Sum(p=>(p.End-p.Start)*p.SignalHeat);
        public double LeakageJoules => Rows.Sum(p=>(p.End-p.Start)*p.LeakageHeat);
        public double BiasJoules => Rows.Sum(p=>(p.End-p.Start)*p.BiasHeat);
        public double ThermalIncrement => Rows.Sum(p=>p.ThermalIncrement);
        public double AmbientWork => Rows.Sum(p=>p.AmbientWork);
        public double Closure => Rows.Sum(p=>p.Closure);
        public MuxThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty mux thermal window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.Multiplexer==null) throw new ArgumentException("Independent gate-charge mux required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new MuxThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual mux resistor/bias heat and die balance\n");
            text.AppendLine("Driver / bilateral channel / pin+supply leakage / enabled bias heat "+N(DriverJoules)+" / "+N(SignalJoules)+" / "+N(LeakageJoules)+" / "+N(BiasJoules)+" J");
            text.AppendLine("Die increment "+N(ThermalIncrement)+" J; signed die-to-ambient export "+N(AmbientWork)+" J; closure "+N(Closure)+" J");
            text.AppendLine("Maximum independently reconstructed minus retained heat "+N(Rows.Max(p=>Math.Abs(p.RetainedHeatDifference)))+" W; maximum interval thermal closure "+N(Rows.Max(p=>Math.Abs(p.Closure)))+" J");
            text.AppendLine("No shared constitutive evaluator is called. Actual resistor voltage squared/R is physical heat; gate/pin field changes and BE defects are excluded from die heating. Bias is explicitly commanded-enable-dependent in this law, not a calibrated complete CMOS quiescent-current model. Signed negative ambient work imports thermal energy from the prescribed chamber. A lumped die balance is not a spatial temperature solution, thermal runaway proof or package thermal-rating qualification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,die_K,ambient_K,driver_W,channel_W,leakage_W,bias_W,thermal_increment_J,ambient_export_J,closure_J,reconstructed_minus_retained_heat_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.Kelvin),N(p.Ambient),N(p.DriverHeat),N(p.SignalHeat),N(p.LeakageHeat),N(p.BiasHeat),N(p.ThermalIncrement),N(p.AmbientWork),N(p.Closure),N(p.RetainedHeatDifference)));
            return text.ToString();
        }
    }
}
