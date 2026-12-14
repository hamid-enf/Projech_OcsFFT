using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum PumpTraceQuantity { SupplyVolts, EnableVolts, OutputVolts, FlyingPinVolts, JunctionKelvin, IntoSupplyAmps, IntoOutputAmps, TerminalPower, DeviceHeat, Phase }
    public sealed class PumpTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        public bool HasReceipt { get; }
        internal PumpTracePoint(int index,double seconds,double value,bool receipt)
        {
            Index=index;
            Seconds=seconds;
            Value=value;
            HasReceipt=receipt;
        }
    }
    public sealed class ChargePumpTrace
    {
        public string Component { get; }
        public PumpTraceQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<PumpTracePoint> Points { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Mean { get; }
        public double Rms { get; }
        public double Integral { get; }
        public double Duration { get; }
        public ChargePumpTrace(PhysicalAssemblyRun run,string component,PumpTraceQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Actual pump trace quantity/window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.ChargePump==null) throw new ArgumentException("Actual independent autonomous pump required.");
            bool receiptOnly=quantity==PumpTraceQuantity.IntoSupplyAmps||quantity==PumpTraceQuantity.IntoOutputAmps||quantity==PumpTraceQuantity.TerminalPower||quantity==PumpTraceQuantity.DeviceHeat||quantity==PumpTraceQuantity.Phase;
            var points=new List<PumpTracePoint>();
            double integral=0,square=0,duration=0;
            for(int index=first;index<=end;index++)
            {
                var point=run.Samples[index];
                if(receiptOnly&&!point.HasIntervalReceipt) continue;
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double value=quantity switch {
                    PumpTraceQuantity.SupplyVolts=>V("VDD"),
                    PumpTraceQuantity.EnableVolts=>V("EN"),
                    PumpTraceQuantity.OutputVolts=>V("OUT"),
                    PumpTraceQuantity.FlyingPinVolts=>V("CP")-V("CN"),
                    PumpTraceQuantity.JunctionKelvin=>point.State(run.Layout,part,ChargePumpModel.Temperature),
                    PumpTraceQuantity.IntoSupplyAmps=>point.TerminalCurrents[component+":VDD"],
                    PumpTraceQuantity.IntoOutputAmps=>point.TerminalCurrents[component+":OUT"],
                    PumpTraceQuantity.TerminalPower=>ChargePumpModel.Pins.Sum(pin=>V(pin)*point.TerminalCurrents[component+":"+pin]),
                    PumpTraceQuantity.DeviceHeat=>point.Observation(component,"charge-pump.heat"),
                    PumpTraceQuantity.Phase=>point.Observation(component,"charge-pump.phase"),
                    _=>throw new ArgumentException("No fabricated trace quantity.")
                };
                points.Add(new PumpTracePoint(index,point.Seconds,value,point.HasIntervalReceipt));
                if(index>first)
                {
                    double dt=point.Seconds-run.Samples[index-1].Seconds;
                    integral+=dt*value;
                    square+=dt*value*value;
                    duration+=dt;
                }
            }
            if(points.Count==0||duration<=0) throw new ArgumentException("Actual nonempty represented pump trace coverage required.");
            Component=component;
            Quantity=quantity;
            Unit=quantity switch {
                PumpTraceQuantity.JunctionKelvin=>"K",
                PumpTraceQuantity.IntoSupplyAmps or PumpTraceQuantity.IntoOutputAmps=>"A",
                PumpTraceQuantity.TerminalPower or PumpTraceQuantity.DeviceHeat=>"W",
                PumpTraceQuantity.Phase=>"phase-enum",
                _=>"V"
            };
            Points=points.AsReadOnly();
            Minimum=points.Min(p=>p.Value);
            Maximum=points.Max(p=>p.Value);
            Integral=integral;
            Duration=duration;
            Mean=integral/duration;
            Rms=Math.Sqrt(Math.Max(0,square/duration));
        }
        public PumpTracePoint Nearest(double seconds)
        {
            if(!double.IsFinite(seconds)) throw new ArgumentException("Finite retained time selection required.");
            int low=0,high=Points.Count-1;
            while(low<high)
            {
                int middle=low+(high-low)/2;
                if(Points[middle].Seconds<seconds) low=middle+1;
                else high=middle;
            }
            if(low>0&&Math.Abs(Points[low-1].Seconds-seconds)<Math.Abs(Points[low].Seconds-seconds)) low--;
            return Points[low];
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            if(Quantity==PumpTraceQuantity.Phase)
                return Component+" actual interval-used phase enum trace. Values are categorical, not numeric response amplitude: "+string.Join("; ",Enum.GetValues<ChargePumpPhase>().Select(p=>(int)p+"="+p))+". Mean/RMS/integral of enum codes have no physical interpretation and are intentionally not reported. Initial phase receipt is absent.";
            return Component+" / "+Quantity+" | min/max "+N(Minimum)+" / "+N(Maximum)+" "+Unit+"; right-held mean/RMS "+N(Mean)+" / "+N(Rms)+" "+Unit+"; integral "+N(Integral)+" "+Unit+"*s over "+N(Duration)+" s. Actual accepted states/receipts only. Initial current/power/heat/phase receipts are omitted. CP-CN includes separate external ESR drop and is NOT automatically the external capacitor field voltage. Initial field/thermal assumptions are not solved equilibrium. Trace extrema do not infer hidden between-step peaks.";
        }
        public string Csv()
        {
            var text=new StringBuilder("component,quantity,unit,index,seconds,value,has_receipt\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),Quantity.ToString(),Unit,p.Index,p.Seconds.ToString("G17",CultureInfo.InvariantCulture),p.Value.ToString("G17",CultureInfo.InvariantCulture),p.HasReceipt?"true":"false"));
            return text.ToString();
        }
    }
}
