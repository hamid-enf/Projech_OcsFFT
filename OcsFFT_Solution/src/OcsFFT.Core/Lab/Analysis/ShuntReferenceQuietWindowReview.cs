using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceQuietInterval
    {
        public int Endpoint { get; }
        public double Start { get; }
        public double End { get; }
        public double VoltageSlope { get; }
        public double JunctionSlope { get; }
        public double ThermalSlope { get; }
        public double ChargeAmps { get; }
        public bool ContainsBoundary { get; }
        public bool Quiet { get; }
        internal ShuntReferenceQuietInterval(PhysicalAssemblyRun run,string component,int endpoint,double voltageSlope,double thermalSlope,double chargeAmps)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Endpoint=endpoint;
            Start=old.Seconds;
            End=p.Seconds;
            double dt=End-Start;
            double Voltage(PhysicalAssemblySnapshot sample) => sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
            VoltageSlope=(Voltage(p)-Voltage(old))/dt;
            JunctionSlope=(p.State(run.Layout,part,ShuntReferenceModel.Junction)-old.State(run.Layout,part,ShuntReferenceModel.Junction))/dt;
            ThermalSlope=(p.State(run.Layout,part,ShuntReferenceModel.Temperature)-old.State(run.Layout,part,ShuntReferenceModel.Temperature))/dt;
            ChargeAmps=(m.Charge(p.State(run.Layout,part,ShuntReferenceModel.Junction))-m.Charge(old.State(run.Layout,part,ShuntReferenceModel.Junction)))/dt;
            double resolution=CoupledTimeGrid.Resolution(run.Document.Duration,run.Document.Duration);
            bool Near(Enf.OcsFFT.Core.Lab.Domain.AssemblyDrive drive)
            {
                IEnumerable<double> edges=drive.Timeline!=null?drive.Timeline.Edges.Select(e=>e.Seconds):drive.Before==drive.During?Array.Empty<double>():new[] {drive.On,drive.Off,drive.On+drive.RampSeconds,drive.Off+drive.RampSeconds};
                return edges.Any(edge=>edge>=Start-resolution&&edge<=End+resolution);
            }
            ContainsBoundary=run.Document.Components.Any(c=>Near(c.Drive)||Near(c.Environment));
            Quiet=!ContainsBoundary&&Math.Abs(VoltageSlope)<=voltageSlope&&Math.Abs(JunctionSlope)<=voltageSlope&&Math.Abs(ThermalSlope)<=thermalSlope&&Math.Abs(ChargeAmps)<=chargeAmps;
        }
    }
    public sealed class ShuntReferenceQuietWindow
    {
        public int First { get; }
        public int Last { get; }
        public double Start { get; }
        public double End { get; }
        public double Duration => End-Start;
        internal ShuntReferenceQuietWindow(int first,int last,double start,double end)
        {
            First=first;
            Last=last;
            Start=start;
            End=end;
        }
    }
    public sealed class ShuntReferenceQuietWindowReview
    {
        public IReadOnlyList<ShuntReferenceQuietInterval> Intervals { get; }
        public IReadOnlyList<ShuntReferenceQuietWindow> Windows { get; }
        public double MinimumDuration { get; }
        public ShuntReferenceQuietWindowReview(PhysicalAssemblyRun run,string component,double voltageSlope,double thermalSlope,double chargeAmps,double minimumDuration)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained shunt trajectory required.");
            foreach(double threshold in new[] {voltageSlope,thermalSlope,chargeAmps,minimumDuration})
                if(!double.IsFinite(threshold)||threshold<0) throw new ArgumentException("Explicit finite nonnegative quiet-window thresholds required.");
            MinimumDuration=minimumDuration;
            var rows=Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ShuntReferenceQuietInterval(run,component,i,voltageSlope,thermalSlope,chargeAmps)).ToArray();
            Intervals=Array.AsReadOnly(rows);
            var windows=new List<ShuntReferenceQuietWindow>();
            int first=-1;
            for(int i=0;i<=rows.Length;i++)
            {
                bool quiet=i<rows.Length&&rows[i].Quiet;
                if(quiet&&first<0) first=i;
                if(!quiet&&first>=0)
                {
                    int last=i-1;
                    if(rows[last].End-rows[first].Start>=minimumDuration) windows.Add(new ShuntReferenceQuietWindow(rows[first].Endpoint-1,rows[last].Endpoint,rows[first].Start,rows[last].End));
                    first=-1;
                }
            }
            Windows=windows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Explicit-threshold retained shunt-reference quiet-window inventory\n");
            text.AppendLine("Candidate windows "+Windows.Count+"; minimum duration "+N(MinimumDuration)+" s");
            foreach(var p in Windows) text.AppendLine("Indices "+p.First+" .. "+p.Last+"; ["+N(p.Start)+", "+N(p.End)+"] s; duration "+N(p.Duration)+" s");
            text.AppendLine("Quiet means selected endpoint voltage/temperature slopes and depletion current are below explicit user thresholds, with all actual source and chamber edge-adjacent intervals excluded. It does not establish asymptotic equilibrium, hidden thermal settling, ripple extrema between samples, noise, ppm accuracy, continuous-time stability or a commercial reference settling specification. No threshold is silently chosen and no solver is launched.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,start_s,end_s,terminal_slope_V_per_s,junction_slope_V_per_s,die_slope_K_per_s,charge_A,edge_adjacent,quiet\n");
            foreach(var p in Intervals) text.AppendLine(string.Join(",",p.Endpoint,N(p.Start),N(p.End),N(p.VoltageSlope),N(p.JunctionSlope),N(p.ThermalSlope),N(p.ChargeAmps),p.ContainsBoundary,p.Quiet));
            return text.ToString();
        }
    }
}
