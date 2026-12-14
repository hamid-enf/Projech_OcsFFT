using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxSignalRow
    {
        public int Channel { get; }
        public double Seconds { get; }
        public double DeltaVolts { get; }
        public double Siemens { get; }
        public double ChannelAmps { get; }
        public double ExternalAmpsIntoX { get; }
        public double FeedthroughAmpsIntoX { get; }
        public double ShuntAmpsIntoX { get; }
        public double ReconstructedAmpsIntoX => -ChannelAmps+FeedthroughAmpsIntoX+ShuntAmpsIntoX;
        public double Residual => ExternalAmpsIntoX-ReconstructedAmpsIntoX;
        public double HeatWatts => DeltaVolts*ChannelAmps;
        internal MuxSignalRow(int channel,double seconds,double delta,double siemens,double external,double feedthrough,double shunt)
        {
            Channel=channel;
            Seconds=seconds;
            DeltaVolts=delta;
            Siemens=siemens;
            ChannelAmps=siemens*delta;
            ExternalAmpsIntoX=external;
            FeedthroughAmpsIntoX=feedthrough;
            ShuntAmpsIntoX=shunt;
        }
    }
    public sealed class MuxSignalReview
    {
        public IReadOnlyList<MuxSignalRow> Rows { get; }
        public double MaximumCurrentResidual => Rows.Max(p=>Math.Abs(p.Residual));
        public MuxSignalReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual accepted mux signal interval required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Multiplexer??throw new ArgumentException("Independent multiplexer required.");
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double step=point.Seconds-previous.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            double kelvin=point.State(run.Layout,part,AnalogMultiplexerModel.Temperature);
            double resistance=m.V("onOhms")*(1+m.V("channelAlpha")*(kelvin-m.V("referenceKelvin")));
            var rows=new List<MuxSignalRow>();
            for(int channel=0;channel<4;channel++)
            {
                string signal="X"+channel;
                double gate=point.State(run.Layout,part,AnalogMultiplexerModel.Gate(channel));
                double oldGate=previous.State(run.Layout,part,AnalogMultiplexerModel.Gate(channel));
                double normalized=Math.Clamp((gate-m.V("gateThreshold"))/(m.V("gateFull")-m.V("gateThreshold")),0,1);
                double conductance=1/m.V("offOhms")+normalized*normalized/resistance;
                double feedthrough=m.V("feedthroughFarads")*((V(signal)-gate)-(Old(signal)-oldGate))/step;
                double shunt=V(signal)/m.V("signalLeakOhms")+m.V("pinFarads")*(V(signal)-Old(signal))/step;
                rows.Add(new MuxSignalRow(channel,point.Seconds,V("COM")-V(signal),conductance,point.TerminalCurrents[component+":"+signal],feedthrough,shunt));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual bilateral signal-current decomposition\n");
            foreach(var row in Rows) text.AppendLine("X"+row.Channel+" | COM-X "+N(row.DeltaVolts)+" V | path "+N(row.Siemens)+" S | COM-to-X channel "+N(row.ChannelAmps)+" A | gate feedthrough into X "+N(row.FeedthroughAmpsIntoX)+" A | X shunt "+N(row.ShuntAmpsIntoX)+" A | actual terminal "+N(row.ExternalAmpsIntoX)+" A | residual "+N(row.Residual)+" A | physical channel heat "+N(row.HeatWatts)+" W");
            text.AppendLine("Each path is reconstructed directly from actual voltage differences, actual internal gate and actual die temperature without calling Siemens, Weight or the constitutive evaluator. Terminal X current is NOT simply negative channel current: pin storage/leakage and gate-to-X displacement also remain. A reverse channel current is supported; channel Joule heat remains nonnegative. The path is symmetric in COM/X at fixed gate, but gate modulation and unequal surrounding sources need not produce reciprocal whole-circuit transfer. No selected source voltage is substituted for the actual COM node.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("channel,seconds,COM_minus_X_V,path_S,COM_to_X_A,gate_feedthrough_into_X_A,shunt_into_X_A,actual_into_X_A,current_residual_A,channel_heat_W\n");
            foreach(var row in Rows) text.AppendLine(string.Join(",",row.Channel,N(row.Seconds),N(row.DeltaVolts),N(row.Siemens),N(row.ChannelAmps),N(row.FeedthroughAmpsIntoX),N(row.ShuntAmpsIntoX),N(row.ExternalAmpsIntoX),N(row.Residual),N(row.HeatWatts)));
            return text.ToString();
        }
    }
}
