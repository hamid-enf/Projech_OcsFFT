using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ShuntReferenceQuantity
    {
        TerminalVolts,JunctionVolts,Kelvin,KneeVolts,JunctionCharge,
        TerminalAmps,LeadAmps,JunctionAmps,AvalancheAmps,ForwardAmps,ChargeAmps,HeatWatts,FieldJoules,ClosureJoules
    }
    public sealed class ShuntReferenceTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal ShuntReferenceTracePoint(int index,double seconds,double value)
        {
            if(!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite retained shunt trace required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class ShuntReferenceTrace
    {
        public string Component { get; }
        public ShuntReferenceQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<ShuntReferenceTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public ShuntReferenceTrace(PhysicalAssemblyRun run,string component,ShuntReferenceQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual shunt trace and retained window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            Component=component;
            Quantity=quantity;
            int start=(int)quantity>=(int)ShuntReferenceQuantity.TerminalAmps?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected receipt quantity needs noninitial accepted interval.");
            Unit=quantity switch {
                ShuntReferenceQuantity.TerminalVolts or ShuntReferenceQuantity.JunctionVolts or ShuntReferenceQuantity.KneeVolts=>"V",
                ShuntReferenceQuantity.Kelvin=>"K",ShuntReferenceQuantity.JunctionCharge=>"C",
                ShuntReferenceQuantity.HeatWatts=>"W",ShuntReferenceQuantity.FieldJoules or ShuntReferenceQuantity.ClosureJoules=>"J",_=>"A"
            };
            var rows=new List<ShuntReferenceTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var p=run.Samples[index];
                double j=p.State(run.Layout,part,ShuntReferenceModel.Junction),t=p.State(run.Layout,part,ShuntReferenceModel.Temperature);
                double O(string name) => p.Observations[component+".shunt-reference."+name].Value;
                double value=quantity switch {
                    ShuntReferenceQuantity.TerminalVolts=>p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],
                    ShuntReferenceQuantity.JunctionVolts=>j,ShuntReferenceQuantity.Kelvin=>t,
                    ShuntReferenceQuantity.KneeVolts=>m.Knee(t),ShuntReferenceQuantity.JunctionCharge=>m.Charge(j),
                    ShuntReferenceQuantity.TerminalAmps=>p.TerminalCurrents[component+":P"],
                    ShuntReferenceQuantity.LeadAmps=>O("lead-amps"),ShuntReferenceQuantity.JunctionAmps=>O("junction-amps"),
                    ShuntReferenceQuantity.AvalancheAmps=>O("avalanche-amps"),ShuntReferenceQuantity.ForwardAmps=>O("forward-amps"),
                    ShuntReferenceQuantity.ChargeAmps=>O("charge-amps"),ShuntReferenceQuantity.HeatWatts=>O("heat"),
                    ShuntReferenceQuantity.FieldJoules=>O("field-energy"),ShuntReferenceQuantity.ClosureJoules=>O("closure"),
                    _=>throw new ArgumentException("Unknown actual shunt-reference trace.")
                };
                rows.Add(new ShuntReferenceTracePoint(index,p.Seconds,value));
                if(index>first)
                {
                    double dt=p.Seconds-run.Samples[index-1].Seconds;
                    weighted+=dt*value;
                    duration+=dt;
                }
            }
            Points=rows.AsReadOnly();
            IncludesInitialization=start==0;
            TimeMean=duration>0?weighted/duration:rows[0].Value;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return Component+" actual "+Quantity+" ["+Unit+"]\nSamples "+Points.Count+", includes initialization "+IncludesInitialization+"\nMinimum / maximum / endpoint time mean "+N(Minimum)+" / "+N(Maximum)+" / "+N(TimeMean)+"\nInitial junction charge is declared inventory and is not a current receipt. The actual terminal, junction and thermal knee voltages remain distinct. No interpolation, ideal clipping, filtered extrema or nominal reference substitution is performed.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,value,unit\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",p.Index,N(p.Seconds),N(p.Value),Unit));
            return text.ToString();
        }
    }
}
