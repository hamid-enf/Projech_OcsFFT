using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum IcCircuitQuantity { Volts, Amps, Watts, FieldJoules, CumulativeTerminalJoules, CumulativeHeatJoules, CumulativeDefectJoules }
    public sealed class IcCircuitTracePoint
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal IcCircuitTracePoint(int endpoint,double seconds,double value)
        {
            Endpoint=endpoint;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class IcCircuitTrace
    {
        public string Component { get; }
        public string Element { get; }
        public IcCircuitQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<IcCircuitTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public IcCircuitTrace(PhysicalAssemblyRun run,string component,string element,IcCircuitQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Actual nonempty branch trace and exact quantity required.");
            Component=component;
            Element=element;
            Quantity=quantity;
            Unit=quantity switch {
                IcCircuitQuantity.Volts=>"V",
                IcCircuitQuantity.Amps=>"A",
                IcCircuitQuantity.Watts=>"W",
                _=>"J"
            };
            var points=new List<IcCircuitTracePoint>();
            double terminal=0,heat=0,defect=0,weighted=0,duration=0;
            for(int endpoint=first+1;endpoint<=end;endpoint++)
            {
                var graph=new IcCircuitGraph(run,component,endpoint);
                var branch=graph.Elements.SingleOrDefault(p=>p.Id==element)??throw new ArgumentException("Exact branch identity must exist at every retained endpoint.");
                terminal+=branch.TerminalWork;
                heat+=branch.HeatWork;
                defect+=branch.Defect;
                double value=quantity switch {
                    IcCircuitQuantity.Volts=>branch.Volts,
                    IcCircuitQuantity.Amps=>branch.Amps,
                    IcCircuitQuantity.Watts=>branch.HeatWork/graph.Step,
                    IcCircuitQuantity.FieldJoules=>branch.FieldEnergy,
                    IcCircuitQuantity.CumulativeTerminalJoules=>terminal,
                    IcCircuitQuantity.CumulativeHeatJoules=>heat,
                    IcCircuitQuantity.CumulativeDefectJoules=>defect,
                    _=>throw new ArgumentException("Missing exact branch trace adapter.")
                };
                points.Add(new IcCircuitTracePoint(endpoint,graph.End,value));
                weighted+=graph.Step*value;
                duration+=graph.Step;
            }
            Points=points.AsReadOnly();
            TimeMean=weighted/duration;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return Component+" / "+Element+" actual branch "+Quantity+" ["+Unit+"]\nRetained receipts "+Points.Count+"; minimum/maximum "+N(Minimum)+" / "+N(Maximum)+"; right-endpoint time mean "+N(TimeMean)+"\nCumulative quantities start from zero at the explicit selected window origin, not at an invented power-on event. Initialization is not a current receipt. Joined display segments add no evidence between accepted endpoints. Branch voltage/current orientation follows its From -> To identity; positive resistor work is physical heat and capacitor BE defect is not die heat.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,"+Quantity+"_"+Unit+"\n");
            foreach(var point in Points) text.AppendLine(string.Join(",",point.Endpoint,N(point.Seconds),N(point.Value)));
            return text.ToString();
        }
    }
}
