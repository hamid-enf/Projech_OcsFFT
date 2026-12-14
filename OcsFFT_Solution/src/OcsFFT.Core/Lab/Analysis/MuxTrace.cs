using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum MuxQuantity
    {
        SupplyVolts,CommonVolts,X0Volts,X1Volts,X2Volts,X3Volts,EnableVolts,S0Volts,S1Volts,
        Gate0Volts,Gate1Volts,Gate2Volts,Gate3Volts,Kelvin,NextSelection,
        SupplyAmps,CommonAmps,X0Amps,X1Amps,X2Amps,X3Amps,HeatWatts,FieldJoules,CombinedClosureJoules
    }
    public sealed class MuxTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        public MuxTracePoint(int index,double seconds,double value)
        {
            if(index<0||!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite actual mux trace point required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class MuxTrace
    {
        public string Component { get; }
        public MuxQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<MuxTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public MuxTrace(PhysicalAssemblyRun run,string component,MuxQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained mux trace window required.");
            if(!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual mux trace quantity required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.Multiplexer==null) throw new ArgumentException("Actual independent multiplexer required.");
            Component=component;
            Quantity=quantity;
            bool receipt=(int)quantity>=(int)MuxQuantity.SupplyAmps;
            int start=receipt?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected trace quantity requires a noninitial accepted receipt.");
            Unit=quantity switch {
                MuxQuantity.Kelvin=>"K",
                MuxQuantity.NextSelection=>"1",
                MuxQuantity.HeatWatts=>"W",
                MuxQuantity.FieldJoules or MuxQuantity.CombinedClosureJoules=>"J",
                MuxQuantity.SupplyAmps or MuxQuantity.CommonAmps or MuxQuantity.X0Amps or MuxQuantity.X1Amps or MuxQuantity.X2Amps or MuxQuantity.X3Amps=>"A",
                _=>"V"
            };
            var rows=new List<MuxTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var point=run.Samples[index];
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double I(string pin) => point.TerminalCurrents[component+":"+pin];
                double G(int channel) => point.State(run.Layout,part,AnalogMultiplexerModel.Gate(channel));
                double value=quantity switch {
                    MuxQuantity.SupplyVolts=>V("VDD"),
                    MuxQuantity.CommonVolts=>V("COM"),
                    MuxQuantity.X0Volts=>V("X0"),
                    MuxQuantity.X1Volts=>V("X1"),
                    MuxQuantity.X2Volts=>V("X2"),
                    MuxQuantity.X3Volts=>V("X3"),
                    MuxQuantity.EnableVolts=>V("EN"),
                    MuxQuantity.S0Volts=>V("S0"),
                    MuxQuantity.S1Volts=>V("S1"),
                    MuxQuantity.Gate0Volts=>G(0),
                    MuxQuantity.Gate1Volts=>G(1),
                    MuxQuantity.Gate2Volts=>G(2),
                    MuxQuantity.Gate3Volts=>G(3),
                    MuxQuantity.Kelvin=>point.State(run.Layout,part,AnalogMultiplexerModel.Temperature),
                    MuxQuantity.NextSelection=>MuxHybrid.Selection(point.NextMemory,component),
                    MuxQuantity.SupplyAmps=>I("VDD"),
                    MuxQuantity.CommonAmps=>I("COM"),
                    MuxQuantity.X0Amps=>I("X0"),
                    MuxQuantity.X1Amps=>I("X1"),
                    MuxQuantity.X2Amps=>I("X2"),
                    MuxQuantity.X3Amps=>I("X3"),
                    MuxQuantity.HeatWatts=>point.Observation(component,"mux.heat"),
                    MuxQuantity.FieldJoules=>point.Observation(component,"mux.field-energy"),
                    MuxQuantity.CombinedClosureJoules=>new MuxInterval(run,component,index).CombinedClosure,
                    _=>throw new ArgumentException("Missing explicit mux trace adapter.")
                };
                rows.Add(new MuxTracePoint(index,point.Seconds,value));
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
            return Component+" actual "+Quantity+" ["+Unit+"]\nPoints "+Points.Count+"; initialization included "+IncludesInitialization+"; retained window ["+N(Points[0].Seconds)+", "+N(Points.Last().Seconds)+"] s\nMinimum/maximum "+N(Minimum)+" / "+N(Maximum)+"; right-endpoint time mean "+N(TimeMean)+"\nNEXT selection is endpoint memory, not the command used to stamp its preceding interval. Actual gate and COM voltages can lag it. Initial conditions are inventory, not current/power receipts; display segments are not extra solver evidence.";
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
