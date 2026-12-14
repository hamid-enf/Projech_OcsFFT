using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldGateRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public int Command { get; }
        public double Gate { get; }
        public double ConditionalGate { get; }
        public double HighCharge { get; }
        public double LowCharge { get; }
        public double BaseCharge { get; }
        public double ToHoldCharge { get; }
        public double ToInputCharge { get; }
        public double ChargeResidual => BaseCharge+ToHoldCharge+ToInputCharge-HighCharge+LowCharge;
        internal TrackHoldGateRow(PhysicalAssemblyRun run,string component,int endpoint)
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
            Gate=point.State(run.Layout,part,TrackHoldModel.Gate);
            double old=previous.State(run.Layout,part,TrackHoldModel.Gate),c=m.V("gateFarads"),f=m.V("feedthroughFarads");
            double gh=1/m.V(Command==1?"gateOnOhms":"gateOffOhms"),gl=1/m.V(Command==1?"gateOffOhms":"gateOnOhms");
            double diagonal=gh+gl+(c+2*f)/dt;
            double rhs=gh*V("VDD")+(c+2*f)*old/dt+f*((V("H")-Old("H"))+(V("IN")-Old("IN")))/dt;
            ConditionalGate=rhs/diagonal;
            HighCharge=dt*gh*(V("VDD")-Gate);
            LowCharge=dt*gl*Gate;
            BaseCharge=c*(Gate-old);
            ToHoldCharge=f*((Gate-V("H"))-(old-Old("H")));
            ToInputCharge=f*((Gate-V("IN"))-(old-Old("IN")));
        }
    }
    public sealed class TrackHoldGateReview
    {
        public IReadOnlyList<TrackHoldGateRow> Rows { get; }
        public TrackHoldGateReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty sampling-gate window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.TrackHold==null) throw new ArgumentException("Independent track/hold required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new TrackHoldGateRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent finite sampling-gate equation and charge partition\n");
            text.AppendLine("Maximum actual minus conditional scalar gate voltage "+N(Rows.Max(p=>Math.Abs(p.Gate-p.ConditionalGate)))+" V; gate KCL charge "+N(Rows.Max(p=>Math.Abs(p.ChargeResidual)))+" C");
            text.AppendLine("Rail-in/return-out charge "+N(Rows.Sum(p=>p.HighCharge))+" / "+N(Rows.Sum(p=>p.LowCharge))+" C; gate-to-H / gate-to-IN signed plate increments "+N(Rows.Sum(p=>p.ToHoldCharge))+" / "+N(Rows.Sum(p=>p.ToInputCharge))+" C");
            text.AppendLine("Conditional scalar gate solve holds actual external pins fixed and includes their actual step differences in feedthrough RHS. It does not rerun/decouple the network. Gate-to-H charge is signed on the INTERNAL gate plate; the external H displacement is opposite. Net charge can cancel across an event and is not peak hold step. The hold command only changes finite driver resistors; it neither forces the gate to zero nor makes the sample path instantly open. Actual signed gate excursions are supported without a clamp law.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,used_command,gate_V,conditional_gate_V,rail_in_C,return_out_C,base_C,gate_to_H_C,gate_to_IN_C,KCL_C\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),p.Command,N(p.Gate),N(p.ConditionalGate),N(p.HighCharge),N(p.LowCharge),N(p.BaseCharge),N(p.ToHoldCharge),N(p.ToInputCharge),N(p.ChargeResidual)));
            return text.ToString();
        }
    }
}
