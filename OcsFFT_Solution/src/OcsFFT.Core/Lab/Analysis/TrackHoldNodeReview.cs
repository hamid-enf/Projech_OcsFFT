using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldNodeRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public int Command { get; }
        public double Input { get; }
        public double Hold { get; }
        public double Gate { get; }
        public double SampleAmps { get; }
        public double DielectricAmps { get; }
        public double GateIntoHoldAmps { get; }
        public double HoldLeakAmps { get; }
        public double ActualHoldAmps { get; }
        public double StorageAmps { get; }
        public double ReconstructedHoldAmps => StorageAmps-SampleAmps+DielectricAmps-GateIntoHoldAmps+HoldLeakAmps;
        public double Residual => ActualHoldAmps-ReconstructedHoldAmps;
        public double HoldSlope { get; }
        internal TrackHoldNodeRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.TrackHold;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            Endpoint=endpoint;
            Seconds=point.Seconds;
            Command=TrackHoldHybrid.Command(previous.NextMemory,component);
            Input=V("IN");
            Hold=V("H");
            Gate=point.State(run.Layout,part,TrackHoldModel.Gate);
            double oldGate=previous.State(run.Layout,part,TrackHoldModel.Gate);
            double da=point.State(run.Layout,part,TrackHoldModel.Absorption),kelvin=point.State(run.Layout,part,TrackHoldModel.Temperature);
            double w=Math.Clamp((Gate-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
            double r=m.V("onOhms")*(1+m.V("channelAlpha")*(kelvin-m.V("referenceKelvin")));
            SampleAmps=(1/m.V("offOhms")+w*w/r)*(Input-Hold);
            DielectricAmps=(Hold-da)/m.V("absorptionOhms");
            GateIntoHoldAmps=m.V("feedthroughFarads")*((Gate-Hold)-(oldGate-Old("H")))/dt;
            HoldLeakAmps=Hold/m.V("signalLeakOhms");
            HoldSlope=(Hold-Old("H"))/dt;
            StorageAmps=(m.V("holdFarads")+m.V("pinFarads"))*HoldSlope;
            ActualHoldAmps=point.TerminalCurrents[component+":H"];
        }
    }
    public sealed class TrackHoldNodeReview
    {
        public IReadOnlyList<TrackHoldNodeRow> Rows { get; }
        public TrackHoldNodeReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty H-node acquisition/droop window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.TrackHold==null) throw new ArgumentException("Independent track/hold required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new TrackHoldNodeRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual H node storage / acquisition / droop decomposition\n");
            text.AppendLine("Maximum direct pin-law residual "+N(Rows.Max(p=>Math.Abs(p.Residual)))+" A");
            foreach(int command in new[] {-1,0,1})
            {
                var rows=Rows.Where(p=>p.Command==command).ToArray();
                if(rows.Length==0) continue;
                text.AppendLine("Used command "+command+" | receipts "+rows.Length+" | maximum |IN-H| "+N(rows.Max(p=>Math.Abs(p.Input-p.Hold)))+" V | observed H slope range "+N(rows.Min(p=>p.HoldSlope))+" .. "+N(rows.Max(p=>p.HoldSlope))+" V/s");
            }
            text.AppendLine("Actual H external pin current feeds hold+pin capacitance, sampling IN-H path, leakage, finite dielectric-memory resistor and gate displacement. The decomposition independently writes these laws without Siemens/Weight or the shared constitutive evaluator. Command hold does not instantly discharge the sampling gate and does not eliminate input feedthrough. H slope is actual backward endpoint difference, not a differentiated interpolated curve or guaranteed manufacturer droop rate. Current supplied/removed by actual external H attachments remains explicit rather than guessed from recipe load names.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,used_command,IN_V,H_V,gate_V,IN_to_H_A,H_to_DA_A,gate_into_H_A,H_leak_A,storage_A,actual_H_into_A,residual_A,H_slope_V_per_s\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),p.Command,N(p.Input),N(p.Hold),N(p.Gate),N(p.SampleAmps),N(p.DielectricAmps),N(p.GateIntoHoldAmps),N(p.HoldLeakAmps),N(p.StorageAmps),N(p.ActualHoldAmps),N(p.Residual),N(p.HoldSlope)));
            return text.ToString();
        }
    }
}
