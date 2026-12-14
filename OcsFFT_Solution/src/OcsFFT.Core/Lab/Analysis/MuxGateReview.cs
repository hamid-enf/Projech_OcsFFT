using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxGateRow
    {
        public double Start { get; }
        public double End { get; }
        public int Channel { get; }
        public bool Commanded { get; }
        public double GateVolts { get; }
        public double Siemens { get; }
        public double HighCharge { get; }
        public double LowCharge { get; }
        public double CommonDisplacementCharge { get; }
        public double SignalDisplacementCharge { get; }
        public double BaseDisplacementCharge { get; }
        public double DriverHeat { get; }
        public double ChannelHeat { get; }
        public double GateKclCharge => BaseDisplacementCharge+CommonDisplacementCharge+SignalDisplacementCharge-HighCharge+LowCharge;
        internal MuxGateRow(MuxInterval interval,int channel)
        {
            var law=interval.Reconstructed;
            double O(string key) => law.Observations[key].Value;
            string prefix="gate."+channel;
            Start=interval.Start;
            End=interval.End;
            Channel=channel;
            Commanded=law.Selected==channel;
            GateVolts=law.GateVolts[channel];
            Siemens=law.ChannelSiemens[channel];
            HighCharge=interval.Step*O(prefix+".high-amps");
            LowCharge=interval.Step*O(prefix+".low-amps");
            CommonDisplacementCharge=interval.Step*O(prefix+".common.amps");
            SignalDisplacementCharge=interval.Step*O(prefix+".signal.amps");
            BaseDisplacementCharge=interval.Step*O(prefix+".base.amps");
            DriverHeat=interval.Step*(O(prefix+".high-heat")+O(prefix+".low-heat"));
            ChannelHeat=interval.Step*O("channel."+channel+".heat");
        }
    }
    public sealed class MuxGateReview
    {
        public IReadOnlyList<MuxGateRow> Rows { get; }
        public double ConductanceThreshold { get; }
        public double MultipleConductiveDuration { get; }
        public double DisabledResidualConductiveDuration { get; }
        public MuxGateReview(PhysicalAssemblyRun run,string component,double conductanceThreshold,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty gate/charge window required.");
            if(!double.IsFinite(conductanceThreshold)||conductanceThreshold<=0) throw new ArgumentException("Explicit positive conductance classification threshold required, not a model target.");
            ConductanceThreshold=conductanceThreshold;
            var rows=new List<MuxGateRow>();
            double multiple=0,disabled=0;
            for(int index=first+1;index<=end;index++)
            {
                var interval=new MuxInterval(run,component,index);
                int conducting=0;
                for(int channel=0;channel<4;channel++)
                {
                    var row=new MuxGateRow(interval,channel);
                    rows.Add(row);
                    if(row.Siemens>conductanceThreshold) conducting++;
                }
                if(conducting>1) multiple+=interval.Step;
                if(interval.Reconstructed.Selected<0&&conducting>0) disabled+=interval.Step;
            }
            Rows=rows.AsReadOnly();
            MultipleConductiveDuration=multiple;
            DisabledResidualConductiveDuration=disabled;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual gate-driver charge / signal feedthrough / residual overlap\n");
            text.AppendLine("Explicit measured conductance threshold "+N(ConductanceThreshold)+" S; multiple-conductive right-endpoint duration "+N(MultipleConductiveDuration)+" s; command-disabled residual-conduction duration "+N(DisabledResidualConductiveDuration)+" s");
            foreach(int channel in Enumerable.Range(0,4))
            {
                var selected=Rows.Where(p=>p.Channel==channel).ToArray();
                text.AppendLine("Channel "+channel+" | high/low driver charge "+N(selected.Sum(p=>p.HighCharge))+" / "+N(selected.Sum(p=>p.LowCharge))+" C | signed gate-to-COM / gate-to-X displacement charge "+N(selected.Sum(p=>p.CommonDisplacementCharge))+" / "+N(selected.Sum(p=>p.SignalDisplacementCharge))+" C | driver/channel heat "+N(selected.Sum(p=>p.DriverHeat))+" / "+N(selected.Sum(p=>p.ChannelHeat))+" J");
            }
            text.AppendLine("Maximum gate KCL charge residual "+N(Rows.Max(p=>Math.Abs(p.GateKclCharge)))+" C. Gate-to-signal charge signs point OUT of the internal gate; external COM/X displacement current is opposite. Net interval/window displacement can cancel, so it is not a peak glitch metric or guaranteed charge-injection specification. The threshold classifies measured conductance only; changing it does not change the actual model. Residual gate energy can sustain overlap after a one-hot command changes; this law does not promise break-before-make.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,channel,commanded,gate_V,channel_S,high_C,low_C,gate_to_COM_C,gate_to_X_C,gate_to_base_C,driver_heat_J,channel_heat_J,gate_KCL_C\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.Channel,p.Commanded?"1":"0",N(p.GateVolts),N(p.Siemens),N(p.HighCharge),N(p.LowCharge),N(p.CommonDisplacementCharge),N(p.SignalDisplacementCharge),N(p.BaseDisplacementCharge),N(p.DriverHeat),N(p.ChannelHeat),N(p.GateKclCharge)));
            return text.ToString();
        }
    }
}
