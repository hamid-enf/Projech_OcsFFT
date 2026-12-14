using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum TrackHoldQuantity
    {
        SupplyVolts,InputVolts,HoldVolts,OutputVolts,TrackVolts,GateVolts,AbsorptionVolts,Kelvin,NextCommand,
        SupplyAmps,InputAmps,HoldAmps,OutputAmps,HeatWatts,FieldJoules,CombinedClosureJoules
    }
    public sealed class TrackHoldTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        public TrackHoldTracePoint(int index,double seconds,double value)
        {
            if(index<0||!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite actual track/hold trace point required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class TrackHoldTrace
    {
        public string Component { get; }
        public TrackHoldQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<TrackHoldTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public TrackHoldTrace(PhysicalAssemblyRun run,string component,TrackHoldQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained track/hold trace window required.");
            if(!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual track/hold trace quantity required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.TrackHold==null) throw new ArgumentException("Actual independent track/hold required.");
            Component=component;
            Quantity=quantity;
            bool receipt=(int)quantity>=(int)TrackHoldQuantity.SupplyAmps;
            int start=receipt?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected trace quantity requires a noninitial accepted receipt.");
            Unit=quantity switch {
                TrackHoldQuantity.Kelvin=>"K",
                TrackHoldQuantity.NextCommand=>"1",
                TrackHoldQuantity.HeatWatts=>"W",
                TrackHoldQuantity.FieldJoules or TrackHoldQuantity.CombinedClosureJoules=>"J",
                TrackHoldQuantity.SupplyAmps or TrackHoldQuantity.InputAmps or TrackHoldQuantity.HoldAmps or TrackHoldQuantity.OutputAmps=>"A",
                _=>"V"
            };
            var rows=new List<TrackHoldTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var point=run.Samples[index];
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double I(string pin) => point.TerminalCurrents[component+":"+pin];
                double value=quantity switch {
                    TrackHoldQuantity.SupplyVolts=>V("VDD"),
                    TrackHoldQuantity.InputVolts=>V("IN"),
                    TrackHoldQuantity.HoldVolts=>V("H"),
                    TrackHoldQuantity.OutputVolts=>V("OUT"),
                    TrackHoldQuantity.TrackVolts=>V("TRACK"),
                    TrackHoldQuantity.GateVolts=>point.State(run.Layout,part,TrackHoldModel.Gate),
                    TrackHoldQuantity.AbsorptionVolts=>point.State(run.Layout,part,TrackHoldModel.Absorption),
                    TrackHoldQuantity.Kelvin=>point.State(run.Layout,part,TrackHoldModel.Temperature),
                    TrackHoldQuantity.NextCommand=>TrackHoldHybrid.Command(point.NextMemory,component),
                    TrackHoldQuantity.SupplyAmps=>I("VDD"),
                    TrackHoldQuantity.InputAmps=>I("IN"),
                    TrackHoldQuantity.HoldAmps=>I("H"),
                    TrackHoldQuantity.OutputAmps=>I("OUT"),
                    TrackHoldQuantity.HeatWatts=>point.Observation(component,"track-hold.heat"),
                    TrackHoldQuantity.FieldJoules=>point.Observation(component,"track-hold.field-energy"),
                    TrackHoldQuantity.CombinedClosureJoules=>new TrackHoldInterval(run,component,index).CombinedClosure,
                    _=>throw new ArgumentException("Missing exact track/hold trace quantity adapter.")
                };
                rows.Add(new TrackHoldTracePoint(index,point.Seconds,value));
                if(index>first&&index>0)
                {
                    double dt=point.Seconds-run.Samples[index-1].Seconds;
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
            return Component+" actual "+Quantity+" ["+Unit+"]\nPoints "+Points.Count+"; initialization included "+IncludesInitialization+"; retained window ["+N(Points[0].Seconds)+", "+N(Points.Last().Seconds)+"] s\nMinimum/maximum "+N(Minimum)+" / "+N(Maximum)+"; right-endpoint time mean "+N(TimeMean)+"\nNEXT command is endpoint memory, not the command used to stamp its preceding interval. Actual gate and hold voltages can lag it. Initial conditions are inventory, not current/power receipts; display segments are not extra solver evidence.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,"+Quantity+"_"+Unit+"\n");
            foreach(var row in Points) text.AppendLine(row.Index+","+N(row.Seconds)+","+N(row.Value));
            return text.ToString();
        }
    }
}
