using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum DifferentialLinkQuantity
    {
        DifferentialVolts, CommonModeVolts, SupplyVolts, DataVolts, EnableVolts, ReceiverEnableVolts,
        OutputVolts, DriveWeight, JunctionKelvin, SupplyAmps, BusAAmps, BusBAmps, OutputAmps,
        DeviceHeatWatts, DriverEnabled, ReceiverEnabled, ReceiverBit, CandidateBit, PendingDelay,
        PinStoredJoules, ElectricalClosureJoules, ThermalClosureJoules
    }
    public sealed class DifferentialLinkTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        public DifferentialLinkTracePoint(int index,double seconds,double value)
        {
            if(index<0||!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite actual trace point required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class DifferentialLinkTrace
    {
        public string Component { get; }
        public DifferentialLinkQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<DifferentialLinkTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double EndpointMean => Points.Average(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public DifferentialLinkTrace(PhysicalAssemblyRun run,string component,DifferentialLinkQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained trace window required.");
            if(!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual link trace quantity required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.DifferentialLink==null) throw new ArgumentException("Actual finite differential link required.");
            Component=component;
            Quantity=quantity;
            bool receipt=quantity is DifferentialLinkQuantity.SupplyAmps or DifferentialLinkQuantity.BusAAmps or DifferentialLinkQuantity.BusBAmps or DifferentialLinkQuantity.OutputAmps or DifferentialLinkQuantity.DeviceHeatWatts or DifferentialLinkQuantity.PinStoredJoules or DifferentialLinkQuantity.ElectricalClosureJoules or DifferentialLinkQuantity.ThermalClosureJoules;
            int start=receipt?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected quantity has no accepted interval receipt in this window.");
            Unit=quantity switch {
                DifferentialLinkQuantity.JunctionKelvin=>"K",
                DifferentialLinkQuantity.DriveWeight or DifferentialLinkQuantity.DriverEnabled or DifferentialLinkQuantity.ReceiverEnabled or DifferentialLinkQuantity.ReceiverBit or DifferentialLinkQuantity.CandidateBit or DifferentialLinkQuantity.PendingDelay=>"1",
                DifferentialLinkQuantity.SupplyAmps or DifferentialLinkQuantity.BusAAmps or DifferentialLinkQuantity.BusBAmps or DifferentialLinkQuantity.OutputAmps=>"A",
                DifferentialLinkQuantity.DeviceHeatWatts=>"W",
                DifferentialLinkQuantity.PinStoredJoules or DifferentialLinkQuantity.ElectricalClosureJoules or DifferentialLinkQuantity.ThermalClosureJoules=>"J",
                _=>"V"
            };
            var points=new List<DifferentialLinkTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var p=run.Samples[index];
                double V(string pin) => p.NodeVolts[part.Node(pin)]-p.NodeVolts[part.Node("VSS")];
                double I(string pin) => p.TerminalCurrents[component+":"+pin];
                double M(string key) => p.NextMemory.Get(DifferentialLinkHybrid.Key(component,key));
                double value;
                switch(quantity)
                {
                    case DifferentialLinkQuantity.DifferentialVolts: value=V("A")-V("B"); break;
                    case DifferentialLinkQuantity.CommonModeVolts: value=(V("A")+V("B"))*.5; break;
                    case DifferentialLinkQuantity.SupplyVolts: value=V("VDD"); break;
                    case DifferentialLinkQuantity.DataVolts: value=V("D"); break;
                    case DifferentialLinkQuantity.EnableVolts: value=V("DE"); break;
                    case DifferentialLinkQuantity.ReceiverEnableVolts: value=V("REN"); break;
                    case DifferentialLinkQuantity.OutputVolts: value=V("RO"); break;
                    case DifferentialLinkQuantity.DriveWeight: value=p.State(run.Layout,part,DifferentialLinkModel.Drive); break;
                    case DifferentialLinkQuantity.JunctionKelvin: value=p.State(run.Layout,part,DifferentialLinkModel.Temperature); break;
                    case DifferentialLinkQuantity.SupplyAmps: value=I("VDD"); break;
                    case DifferentialLinkQuantity.BusAAmps: value=I("A"); break;
                    case DifferentialLinkQuantity.BusBAmps: value=I("B"); break;
                    case DifferentialLinkQuantity.OutputAmps: value=I("RO"); break;
                    case DifferentialLinkQuantity.DriverEnabled: value=M("driver-enabled"); break;
                    case DifferentialLinkQuantity.ReceiverEnabled: value=M("receiver-enabled"); break;
                    case DifferentialLinkQuantity.ReceiverBit: value=M("receiver"); break;
                    case DifferentialLinkQuantity.CandidateBit: value=M("candidate"); break;
                    case DifferentialLinkQuantity.PendingDelay: value=M("pending"); break;
                    case DifferentialLinkQuantity.DeviceHeatWatts: value=p.Observation(component,"differential-link.heat"); break;
                    case DifferentialLinkQuantity.PinStoredJoules: value=p.Observation(component,"differential-link.pin-energy"); break;
                    case DifferentialLinkQuantity.ElectricalClosureJoules: value=new DifferentialLinkInterval(run,component,index).ElectricalClosure; break;
                    case DifferentialLinkQuantity.ThermalClosureJoules: value=new DifferentialLinkInterval(run,component,index).ThermalClosure; break;
                    default: throw new ArgumentException("Missing explicit trace selector.");
                }
                points.Add(new DifferentialLinkTracePoint(index,p.Seconds,value));
                if(index>first&&index>0)
                {
                    double dt=p.Seconds-run.Samples[index-1].Seconds;
                    weighted+=dt*value;
                    duration+=dt;
                }
            }
            Points=points.AsReadOnly();
            IncludesInitialization=start==0;
            TimeMean=duration>0?weighted/duration:points[0].Value;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return Component+" / "+Quantity+" ["+Unit+"]\nActual retained endpoint window ["+N(Points[0].Seconds)+", "+N(Points.Last().Seconds)+"] s; points "+Points.Count+
                "; initialization included "+IncludesInitialization+"\nMinimum/maximum "+N(Minimum)+" / "+N(Maximum)+"; unweighted endpoint mean "+N(EndpointMean)+"; right-endpoint time mean "+N(TimeMean)+
                "\nState and pin-voltage traces can include explicit initialization; power/current receipts never synthesize a time-zero value. Hybrid bits are endpoint NEXT memory, not the bit used to stamp the preceding interval. Trace interpolation is display only, not added solver evidence.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,"+Quantity+"_"+Unit+"\n");
            foreach(var row in Points) text.AppendLine(row.Index+","+N(row.Seconds)+","+N(row.Value));
            return text.ToString();
        }
    }
}
