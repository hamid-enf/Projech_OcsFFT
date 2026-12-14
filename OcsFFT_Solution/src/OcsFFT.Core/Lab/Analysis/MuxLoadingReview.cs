using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxLoadingRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public int IntervalSelection { get; }
        public double CommonVolts { get; }
        public double? SelectedVolts { get; }
        public double? ActualPathDrop => SelectedVolts.HasValue?CommonVolts-SelectedVolts.Value:(double?)null;
        public double ChannelCommonAmps { get; }
        public double GateCommonAmps { get; }
        public double ShuntCommonAmps { get; }
        public double ActualCommonAmps { get; }
        public double CurrentResidual => ActualCommonAmps-ChannelCommonAmps-GateCommonAmps-ShuntCommonAmps;
        internal MuxLoadingRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.Multiplexer;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double step=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            Endpoint=endpoint;
            Seconds=point.Seconds;
            IntervalSelection=MuxHybrid.Selection(previous.NextMemory,component);
            CommonVolts=V("COM");
            SelectedVolts=IntervalSelection>=0?V("X"+IntervalSelection):(double?)null;
            double channelAmps=0,gateAmps=0;
            double kelvin=point.State(run.Layout,part,AnalogMultiplexerModel.Temperature);
            for(int channel=0;channel<4;channel++)
            {
                double gate=point.State(run.Layout,part,AnalogMultiplexerModel.Gate(channel));
                double oldGate=previous.State(run.Layout,part,AnalogMultiplexerModel.Gate(channel));
                double w=Math.Clamp((gate-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
                double r=m.V("onOhms")*(1+m.V("channelAlpha")*(kelvin-m.V("referenceKelvin")));
                channelAmps+=(1/m.V("offOhms")+w*w/r)*(CommonVolts-V("X"+channel));
                gateAmps+=m.V("feedthroughFarads")*((CommonVolts-gate)-(Old("COM")-oldGate))/step;
            }
            ChannelCommonAmps=channelAmps;
            GateCommonAmps=gateAmps;
            ShuntCommonAmps=CommonVolts/m.V("signalLeakOhms")+m.V("pinFarads")*(CommonVolts-Old("COM"))/step;
            ActualCommonAmps=point.TerminalCurrents[component+":COM"];
        }
    }
    public sealed class MuxLoadingReview
    {
        public IReadOnlyList<MuxLoadingRow> Rows { get; }
        public MuxLoadingReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty COM loading window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.Multiplexer==null) throw new ArgumentException("Independent actual mux required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new MuxLoadingRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual COM current decomposition and loaded path-drop evidence\n");
            text.AppendLine("Accepted receipts "+Rows.Count+"; maximum independently reconstructed COM terminal residual "+N(Rows.Max(p=>Math.Abs(p.CurrentResidual)))+" A");
            foreach(int selection in new[] {-1,0,1,2,3})
            {
                var rows=Rows.Where(p=>p.IntervalSelection==selection).ToArray();
                if(rows.Length==0) continue;
                text.AppendLine("Interval command "+selection+" | receipts "+rows.Length+" | actual COM range "+N(rows.Min(p=>p.CommonVolts))+" .. "+N(rows.Max(p=>p.CommonVolts))+" V | peak channel / gate-displacement / pin-shunt "+N(rows.Max(p=>Math.Abs(p.ChannelCommonAmps)))+" / "+N(rows.Max(p=>Math.Abs(p.GateCommonAmps)))+" / "+N(rows.Max(p=>Math.Abs(p.ShuntCommonAmps)))+" A");
            }
            text.AppendLine("The COM channel term sums ALL four actual conductances, not only the commanded path; off leakage and residual old-gate conduction are retained. Command-disabled does not mean zero COM current. Path drop uses the actual simultaneously loaded X node and may have either sign. External source EMFs are not substituted. This decomposition independently reconstructs the local pin law; whole-network source/load/storage KCL still requires actual graph review. Endpoint classifications do not establish a guaranteed switching glitch amplitude or acquisition time.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,interval_selection,COM_V,selected_actual_X_V,COM_minus_selected_V,channels_into_COM_A,gate_displacement_into_COM_A,shunt_into_COM_A,actual_into_COM_A,residual_A\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),p.IntervalSelection,N(p.CommonVolts),p.SelectedVolts.HasValue?N(p.SelectedVolts.Value):"",p.ActualPathDrop.HasValue?N(p.ActualPathDrop.Value):"",N(p.ChannelCommonAmps),N(p.GateCommonAmps),N(p.ShuntCommonAmps),N(p.ActualCommonAmps),N(p.CurrentResidual)));
            return text.ToString();
        }
    }
}
