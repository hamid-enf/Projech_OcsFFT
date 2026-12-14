using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacPinSnapshot
    {
        public string Pin { get; }
        public string Node { get; }
        public double AbsoluteVolts { get; }
        public double RelativeVolts { get; }
        public double? Amps { get; }
        internal WeightedDacPinSnapshot(string pin,string node,double absolute,double relative,double? amps)
        {
            Pin=pin;
            Node=node;
            AbsoluteVolts=absolute;
            RelativeVolts=relative;
            Amps=amps;
        }
    }
    public sealed class WeightedDacSnapshot
    {
        public string Component { get; }
        public int Index { get; }
        public double Seconds { get; }
        public double Kelvin { get; }
        public int NextSelection { get; }
        public IReadOnlyList<double> Gates { get; }
        public IReadOnlyList<WeightedDacPinSnapshot> Pins { get; }
        public WeightedDacSnapshot(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual retained weighted-dac endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.WeightedDac==null) throw new ArgumentException("Actual independent weighted-dac construction required.");
            var point=run.Samples[index];
            Component=component;
            Index=index;
            Seconds=point.Seconds;
            Kelvin=point.State(run.Layout,part,WeightedDacModel.Temperature);
            NextSelection=WeightedDacHybrid.Word(point.NextMemory,component);
            Gates=Array.AsReadOnly(Enumerable.Range(0,5).Select(c=>point.State(run.Layout,part,WeightedDacModel.Gate(c))).ToArray());
            double reference=point.NodeVolts[part.Node("VSS")];
            Pins=Array.AsReadOnly(WeightedDacModel.Pins.Select(pin=>new WeightedDacPinSnapshot(pin,part.Node(pin),point.NodeVolts[part.Node(pin)],point.NodeVolts[part.Node(pin)]-reference,
                point.HasIntervalReceipt?point.TerminalCurrents[component+":"+pin]:(double?)null)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual weighted-dac endpoint #"+Index+" at "+N(Seconds)+" s\n");
            text.AppendLine("Die "+N(Kelvin)+" K; NEXT command "+NextSelection+"; actual gate voltages "+string.Join(" / ",Gates.Select(N))+" V");
            foreach(var pin in Pins) text.AppendLine(pin.Pin+" -> "+pin.Node+" | absolute/own-return "+N(pin.AbsoluteVolts)+" / "+N(pin.RelativeVolts)+" V | current into IC "+(pin.Amps.HasValue?N(pin.Amps.Value)+" A":"NotAvailable: initialization"));
            text.AppendLine("NEXT command applies to the following interval; actual gate field and channel conduction need not equal that command. At initialization pin/gate fields and temperature are assumptions, not a solved DC point or powered current receipt. OUT and VREF terminals remain real wired nodes; no selected nominal voltage is substituted.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string v) => "\""+v.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("endpoint,seconds,pin,node,absolute_V,relative_V,current_into_A\n");
            foreach(var pin in Pins) text.AppendLine(string.Join(",",Index,N(Seconds),pin.Pin,Q(pin.Node),N(pin.AbsoluteVolts),N(pin.RelativeVolts),pin.Amps.HasValue?N(pin.Amps.Value):""));
            return text.ToString();
        }
    }
}
