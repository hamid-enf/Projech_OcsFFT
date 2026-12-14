using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldPinSnapshot
    {
        public string Pin { get; }
        public string Node { get; }
        public double RelativeVolts { get; }
        public double? CurrentInto { get; }
        internal TrackHoldPinSnapshot(string pin,string node,double volts,double? amps)
        {
            Pin=pin;
            Node=node;
            RelativeVolts=volts;
            CurrentInto=amps;
        }
    }
    public sealed class TrackHoldSnapshot
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double Gate { get; }
        public double Absorption { get; }
        public double Kelvin { get; }
        public int NextCommand { get; }
        public IReadOnlyList<TrackHoldPinSnapshot> Pins { get; }
        public TrackHoldSnapshot(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained track/hold endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.TrackHold==null) throw new ArgumentException("Independent track/hold required.");
            var point=run.Samples[endpoint];
            Endpoint=endpoint;
            Seconds=point.Seconds;
            Gate=point.State(run.Layout,part,TrackHoldModel.Gate);
            Absorption=point.State(run.Layout,part,TrackHoldModel.Absorption);
            Kelvin=point.State(run.Layout,part,TrackHoldModel.Temperature);
            NextCommand=TrackHoldHybrid.Command(point.NextMemory,component);
            double reference=point.NodeVolts[part.Node("VSS")];
            Pins=Array.AsReadOnly(TrackHoldModel.Pins.Select(pin=>new TrackHoldPinSnapshot(pin,part.Node(pin),point.NodeVolts[part.Node(pin)]-reference,point.HasIntervalReceipt?point.TerminalCurrents[component+":"+pin]:(double?)null)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual track/hold endpoint #"+Endpoint+" at "+N(Seconds)+" s\n");
            text.AppendLine("Internal gate/DA "+N(Gate)+" / "+N(Absorption)+" V; die "+N(Kelvin)+" K; NEXT command "+NextCommand);
            foreach(var pin in Pins) text.AppendLine(pin.Pin+" -> "+pin.Node+" | relative "+N(pin.RelativeVolts)+" V | into-device "+(pin.CurrentInto.HasValue?N(pin.CurrentInto.Value)+" A":"NotAvailable: initialization"));
            text.AppendLine("NEXT command describes the following interval, not the command used for preceding current receipts. Actual gate, H, DA and OUT can lag it. Pin voltages are relative to the actual wired VSS node, not necessarily absolute ground. Initialization has no current/heat/work receipt and is not a solved DC bias point.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string v) => "\""+v.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("endpoint,seconds,pin,node,relative_V,into_A\n");
            foreach(var pin in Pins) text.AppendLine(string.Join(",",Endpoint,N(Seconds),pin.Pin,Q(pin.Node),N(pin.RelativeVolts),pin.CurrentInto.HasValue?N(pin.CurrentInto.Value):""));
            return text.ToString();
        }
    }
}
