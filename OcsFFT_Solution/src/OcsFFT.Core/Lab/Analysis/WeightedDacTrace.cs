using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum WeightedDacQuantity
    {
        SupplyVolts,ReferenceVolts,OutputVolts,EnableVolts,D0Volts,D1Volts,D2Volts,D3Volts,
        Gate0Volts,Gate1Volts,Gate2Volts,Gate3Volts,EnableGateVolts,Kelvin,NextWord,
        SupplyAmps,ReferenceAmps,OutputAmps,HeatWatts,FieldJoules,CombinedClosureJoules
    }
    public sealed class WeightedDacTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        public WeightedDacTracePoint(int index,double seconds,double value)
        {
            if(index<0||!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite actual weighted DAC trace point required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class WeightedDacTrace
    {
        public string Component { get; }
        public WeightedDacQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<WeightedDacTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public WeightedDacTrace(PhysicalAssemblyRun run,string component,WeightedDacQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained weighted DAC trace window required.");
            if(!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual weighted DAC trace quantity required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.WeightedDac==null) throw new ArgumentException("Actual independent weighted resistor DAC required.");
            Component=component;
            Quantity=quantity;
            bool receipt=(int)quantity>=(int)WeightedDacQuantity.SupplyAmps;
            int start=receipt?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected trace quantity requires a noninitial accepted receipt.");
            Unit=quantity switch {
                WeightedDacQuantity.Kelvin=>"K",
                WeightedDacQuantity.NextWord=>"1",
                WeightedDacQuantity.HeatWatts=>"W",
                WeightedDacQuantity.FieldJoules or WeightedDacQuantity.CombinedClosureJoules=>"J",
                WeightedDacQuantity.SupplyAmps or WeightedDacQuantity.ReferenceAmps or WeightedDacQuantity.OutputAmps=>"A",
                _=>"V"
            };
            var rows=new List<WeightedDacTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var point=run.Samples[index];
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double I(string pin) => point.TerminalCurrents[component+":"+pin];
                double G(int channel) => point.State(run.Layout,part,WeightedDacModel.Gate(channel));
                double value=quantity switch {
                    WeightedDacQuantity.SupplyVolts=>V("VDD"),
                    WeightedDacQuantity.ReferenceVolts=>V("VREF"),
                    WeightedDacQuantity.OutputVolts=>V("OUT"),
                    WeightedDacQuantity.EnableVolts=>V("EN"),
                    WeightedDacQuantity.D0Volts=>V("D0"),
                    WeightedDacQuantity.D1Volts=>V("D1"),
                    WeightedDacQuantity.D2Volts=>V("D2"),
                    WeightedDacQuantity.D3Volts=>V("D3"),
                    WeightedDacQuantity.Gate0Volts=>G(0),
                    WeightedDacQuantity.Gate1Volts=>G(1),
                    WeightedDacQuantity.Gate2Volts=>G(2),
                    WeightedDacQuantity.Gate3Volts=>G(3),
                    WeightedDacQuantity.EnableGateVolts=>G(4),
                    WeightedDacQuantity.Kelvin=>point.State(run.Layout,part,WeightedDacModel.Temperature),
                    WeightedDacQuantity.NextWord=>WeightedDacHybrid.Word(point.NextMemory,component),
                    WeightedDacQuantity.SupplyAmps=>I("VDD"),
                    WeightedDacQuantity.ReferenceAmps=>I("VREF"),
                    WeightedDacQuantity.OutputAmps=>I("OUT"),
                    WeightedDacQuantity.HeatWatts=>point.Observation(component,"weighted-dac.heat"),
                    WeightedDacQuantity.FieldJoules=>point.Observation(component,"weighted-dac.field-energy"),
                    WeightedDacQuantity.CombinedClosureJoules=>new WeightedDacInterval(run,component,index).CombinedClosure,
                    _=>throw new ArgumentException("Missing exact weighted DAC trace adapter.")
                };
                rows.Add(new WeightedDacTracePoint(index,point.Seconds,value));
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
            return Component+" actual "+Quantity+" ["+Unit+"]\nPoints "+Points.Count+"; initialization included "+IncludesInitialization+"; retained window ["+N(Points[0].Seconds)+", "+N(Points.Last().Seconds)+"] s\nMinimum/maximum "+N(Minimum)+" / "+N(Maximum)+"; right-endpoint time mean "+N(TimeMean)+"\nNEXT word is endpoint memory, not the command used to stamp its preceding interval. Actual gate and output voltages can lag it. Initial conditions are inventory, not current/power receipts; display segments are not extra solver evidence.";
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
