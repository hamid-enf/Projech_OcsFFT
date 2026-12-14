using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum OpticalCouplerQuantity
    {
        InputVolts, JunctionVolts, LedConductionAmps, OutputVolts, OutputConductionAmps,
        OpticalJoules, EmittedWatts, AbsorbedWatts, EscapedWatts, OutputSiemens,
        LedKelvin, DetectorKelvin, LedHeatWatts, OutputHeatWatts, BarrierHeatWatts,
        InterdieWatts, AnodeAmps, CathodeAmps, CollectorAmps, EmitterAmps,
        FieldJoules, CombinedClosureJoules, OpticalClosureJoules
    }
    public sealed class OpticalCouplerTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        public OpticalCouplerTracePoint(int index,double seconds,double value)
        {
            if(index<0||!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Actual finite optical trace point required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class OpticalCouplerTrace
    {
        public string Component { get; }
        public OpticalCouplerQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<OpticalCouplerTracePoint> Points { get; }
        public bool IncludesInitialization { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double EndpointMean => Points.Average(p=>p.Value);
        public double RightEndpointTimeMean { get; }
        public OpticalCouplerTrace(PhysicalAssemblyRun run,string component,OpticalCouplerQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained optical trace window required.");
            if(!Enum.IsDefined(quantity)) throw new ArgumentException("Known actual optical trace quantity required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.OpticalCoupler==null) throw new ArgumentException("Actual independent optical coupler required.");
            Component=component;
            Quantity=quantity;
            bool receipt=quantity is not (OpticalCouplerQuantity.InputVolts or OpticalCouplerQuantity.OutputVolts or OpticalCouplerQuantity.OpticalJoules or OpticalCouplerQuantity.LedKelvin or OpticalCouplerQuantity.DetectorKelvin);
            int start=receipt?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected actual quantity needs a noninitial interval receipt.");
            Unit=quantity switch {
                OpticalCouplerQuantity.InputVolts or OpticalCouplerQuantity.JunctionVolts or OpticalCouplerQuantity.OutputVolts=>"V",
                OpticalCouplerQuantity.LedConductionAmps or OpticalCouplerQuantity.OutputConductionAmps or OpticalCouplerQuantity.AnodeAmps or OpticalCouplerQuantity.CathodeAmps or OpticalCouplerQuantity.CollectorAmps or OpticalCouplerQuantity.EmitterAmps=>"A",
                OpticalCouplerQuantity.LedKelvin or OpticalCouplerQuantity.DetectorKelvin=>"K",
                OpticalCouplerQuantity.OutputSiemens=>"S",
                OpticalCouplerQuantity.OpticalJoules or OpticalCouplerQuantity.FieldJoules or OpticalCouplerQuantity.CombinedClosureJoules or OpticalCouplerQuantity.OpticalClosureJoules=>"J",
                _=>"W"
            };
            var points=new List<OpticalCouplerTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var p=run.Samples[index];
                double Voltage(string a,string b) => p.NodeVolts[part.Node(a)]-p.NodeVolts[part.Node(b)];
                double O(string key) => p.Observation(component,"optical-coupler."+key);
                double I(string pin) => p.TerminalCurrents[component+":"+pin];
                double value=quantity switch {
                    OpticalCouplerQuantity.InputVolts=>Voltage("A","K"),
                    OpticalCouplerQuantity.OutputVolts=>Voltage("C","E"),
                    OpticalCouplerQuantity.JunctionVolts=>O("junction-volts"),
                    OpticalCouplerQuantity.LedConductionAmps=>O("led-current"),
                    OpticalCouplerQuantity.OutputConductionAmps=>O("output-current"),
                    OpticalCouplerQuantity.OpticalJoules=>p.State(run.Layout,part,OpticalCouplerModel.PhotonEnergy),
                    OpticalCouplerQuantity.LedKelvin=>p.State(run.Layout,part,OpticalCouplerModel.LedKelvin),
                    OpticalCouplerQuantity.DetectorKelvin=>p.State(run.Layout,part,OpticalCouplerModel.DetectorKelvin),
                    OpticalCouplerQuantity.EmittedWatts=>O("emitted"),
                    OpticalCouplerQuantity.AbsorbedWatts=>O("absorbed"),
                    OpticalCouplerQuantity.EscapedWatts=>O("escaped"),
                    OpticalCouplerQuantity.OutputSiemens=>O("output-siemens"),
                    OpticalCouplerQuantity.LedHeatWatts=>O("led-heat"),
                    OpticalCouplerQuantity.OutputHeatWatts=>O("output-heat"),
                    OpticalCouplerQuantity.BarrierHeatWatts=>O("barrier-heat"),
                    OpticalCouplerQuantity.InterdieWatts=>O("interdie"),
                    OpticalCouplerQuantity.AnodeAmps=>I("A"),
                    OpticalCouplerQuantity.CathodeAmps=>I("K"),
                    OpticalCouplerQuantity.CollectorAmps=>I("C"),
                    OpticalCouplerQuantity.EmitterAmps=>I("E"),
                    OpticalCouplerQuantity.FieldJoules=>O("field-energy"),
                    OpticalCouplerQuantity.CombinedClosureJoules=>new OpticalCouplerInterval(run,component,index).CombinedClosure,
                    OpticalCouplerQuantity.OpticalClosureJoules=>new OpticalCouplerInterval(run,component,index).OpticalClosure,
                    _=>throw new ArgumentException("Missing explicit actual optical trace adapter.")
                };
                points.Add(new OpticalCouplerTracePoint(index,p.Seconds,value));
                if(index>first&&index>0)
                {
                    double dt=p.Seconds-run.Samples[index-1].Seconds;
                    weighted+=dt*value;
                    duration+=dt;
                }
            }
            Points=points.AsReadOnly();
            IncludesInitialization=start==0;
            RightEndpointTimeMean=duration>0?weighted/duration:points[0].Value;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return Component+" actual retained "+Quantity+" ["+Unit+"]\nEndpoint range ["+N(Points[0].Seconds)+", "+N(Points.Last().Seconds)+"] s; points "+Points.Count+"; explicit initialization included "+IncludesInitialization+
                "\nMinimum/maximum "+N(Minimum)+" / "+N(Maximum)+"; endpoint mean "+N(EndpointMean)+"; right-endpoint time mean "+N(RightEndpointTimeMean)+
                "\nLED algebraic current is not an initialized current receipt. All currents/powers/closures start at the first accepted interval; initial optical energy and die temperatures remain explicit inventory. Display segments do not establish continuous-time extrema or interpolate new solver evidence.";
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
