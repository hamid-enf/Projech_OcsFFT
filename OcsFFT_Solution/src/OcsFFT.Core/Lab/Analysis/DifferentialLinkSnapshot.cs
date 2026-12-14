using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkPinSnapshot
    {
        public string Pin { get; }
        public string Node { get; }
        public double AbsoluteVolts { get; }
        public double RelativeVolts { get; }
        public double? AmpsInto { get; }
        internal DifferentialLinkPinSnapshot(string pin,string node,double absolute,double relative,double? amps)
        {
            Pin=pin;
            Node=node;
            AbsoluteVolts=absolute;
            RelativeVolts=relative;
            AmpsInto=amps;
        }
    }
    public sealed class DifferentialLinkSnapshot
    {
        public string Component { get; }
        public int Index { get; }
        public double Seconds { get; }
        public double Weight { get; }
        public double Kelvin { get; }
        public bool HasInterval { get; }
        public bool RunComplete { get; }
        public IReadOnlyList<DifferentialLinkPinSnapshot> Pins { get; }
        public IReadOnlyDictionary<string,double> NextMemory { get; }
        public DifferentialLinkSnapshot(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual retained link snapshot endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.DifferentialLink==null) throw new ArgumentException("Independent actual differential link required.");
            var point=run.Samples[index];
            Component=component;
            Index=index;
            Seconds=point.Seconds;
            Weight=point.State(run.Layout,part,DifferentialLinkModel.Drive);
            Kelvin=point.State(run.Layout,part,DifferentialLinkModel.Temperature);
            HasInterval=point.HasIntervalReceipt;
            RunComplete=run.IsComplete;
            double reference=point.NodeVolts[part.Node("VSS")];
            Pins=Array.AsReadOnly(DifferentialLinkModel.Pins.Select(pin=>new DifferentialLinkPinSnapshot(pin,part.Node(pin),point.NodeVolts[part.Node(pin)],
                point.NodeVolts[part.Node(pin)]-reference,point.HasIntervalReceipt?point.TerminalCurrents[component+":"+pin]:(double?)null)).ToArray());
            var memory=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(string key in new[] {"powered","shutdown","driver-enabled","receiver-enabled","D","DE","REN","receiver","candidate","pending","due","last-commit","gray-count","decisions","transitions","trips"})
                memory.Add(key,point.NextMemory.Get(DifferentialLinkHybrid.Key(component,key)));
            NextMemory=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(memory);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual retained independent transceiver endpoint #"+Index+"\n");
            text.AppendLine("Time "+N(Seconds)+" s; accepted interval receipt "+HasInterval+"; retained run complete "+RunComplete);
            text.AppendLine("Conduction-weight state "+N(Weight)+"; actual junction "+N(Kelvin)+" K");
            foreach(var pin in Pins)
                text.AppendLine(pin.Pin+" -> "+pin.Node+" | absolute "+N(pin.AbsoluteVolts)+" V | own-return "+N(pin.RelativeVolts)+" V | signed current into IC "+(pin.AmpsInto.HasValue?N(pin.AmpsInto.Value)+" A":"NotAvailable: initialization is not a current receipt"));
            foreach(var entry in NextMemory) text.AppendLine("NEXT "+entry.Key+" = "+N(entry.Value));
            text.AppendLine("NEXT hybrid decisions apply to the following interval. Current receipts belong to the preceding interval. At index zero voltages/weight/temperature are explicit initial assumptions, not a solved DC operating point. A high internal receiver bit does not force RO terminal voltage under load; disabled RO still has finite leakage. Due time is meaningful only while pending is nonzero.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("endpoint,seconds,pin,node,absolute_V,relative_V,current_into_A,has_interval_receipt\n");
            foreach(var pin in Pins)
                text.AppendLine(string.Join(",",Index,N(Seconds),Q(pin.Pin),Q(pin.Node),N(pin.AbsoluteVolts),N(pin.RelativeVolts),pin.AmpsInto.HasValue?N(pin.AmpsInto.Value):"",HasInterval?"1":"0"));
            return text.ToString();
        }
    }
}
