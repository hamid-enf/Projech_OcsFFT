using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldBufferRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double Supply { get; }
        public double Hold { get; }
        public double Output { get; }
        public double Fraction { get; }
        public double SourceAmps { get; }
        public double SinkAmps { get; }
        public double OutputLeak { get; }
        public double Displacement { get; }
        public double ActualIntoOutput { get; }
        public double Residual => ActualIntoOutput+SourceAmps-SinkAmps-OutputLeak-Displacement;
        public double SourceHeat => (Supply-Output)*SourceAmps;
        public double SinkHeat => Output*SinkAmps;
        internal TrackHoldBufferRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.TrackHold;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            Endpoint=endpoint;
            Seconds=point.Seconds;
            Supply=V("VDD");
            Hold=V("H");
            Output=V("OUT");
            Fraction=Supply>0?Math.Clamp(Hold/Supply,0,1):0;
            bool active=TrackHoldHybrid.Command(previous.NextMemory,component)>=0;
            double high=1/m.V("outputOffOhms")+(active?Fraction/m.V("outputOhms"):0);
            double low=1/m.V("outputOffOhms")+(active?(1-Fraction)/m.V("outputOhms"):0);
            SourceAmps=(Supply-Output)*high;
            SinkAmps=Output*low;
            OutputLeak=Output/m.V("signalLeakOhms");
            double old=previous.NodeVolts[part.Node("OUT")]-previous.NodeVolts[part.Node("VSS")];
            Displacement=m.V("pinFarads")*(Output-old)/dt;
            ActualIntoOutput=point.TerminalCurrents[component+":OUT"];
        }
    }
    public sealed class TrackHoldBufferReview
    {
        public IReadOnlyList<TrackHoldBufferRow> Rows { get; }
        public TrackHoldBufferReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty output-buffer window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.TrackHold==null) throw new ArgumentException("Independent track/hold required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new TrackHoldBufferRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual rail-powered hold buffer current balance\n");
            text.AppendLine("Maximum direct OUT current residual "+N(Rows.Max(p=>Math.Abs(p.Residual)))+" A; observed |OUT-H| maximum "+N(Rows.Max(p=>Math.Abs(p.Output-p.Hold)))+" V");
            text.AppendLine("Maximum actual source/sink resistor heat "+N(Rows.Max(p=>p.SourceHeat))+" / "+N(Rows.Max(p=>p.SinkHeat))+" W");
            text.AppendLine("Buffer fraction clamps H/VDD into [0,1]; it modulates two real positive rail conductances. Both can conduct simultaneously, so the educational divider buffer dissipates cross-rail heat and is NOT a CMOS rail-to-rail/class-AB amplifier. Load error and output storage emerge from actual circuit KCL. H only senses through its explicit leakage/storage; no ideal follower injects hidden output power. The source of OUT energy is actual VDD and external output sources, not charge duplicated from the hold capacitor. These laws are independently reconstructed without the stamping evaluator; no manufacturer acquisition, slew, gain/offset or PSRR calibration is claimed.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,VDD_V,H_V,OUT_V,fraction,high_into_OUT_A,low_out_OUT_A,leak_A,displacement_A,actual_into_OUT_A,residual_A,source_heat_W,sink_heat_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),N(p.Supply),N(p.Hold),N(p.Output),N(p.Fraction),N(p.SourceAmps),N(p.SinkAmps),N(p.OutputLeak),N(p.Displacement),N(p.ActualIntoOutput),N(p.Residual),N(p.SourceHeat),N(p.SinkHeat)));
            return text.ToString();
        }
    }
}
