using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerPortRow
    {
        public string Pin { get; }
        public string Node { get; }
        public double ChargeInto { get; }
        public double AbsoluteWork { get; }
        public double OwnSideWork { get; }
        public double CommonGaugeWork { get; }
        public double PeakMagnitudeAmps { get; }
        internal OpticalCouplerPortRow(string pin,string node,double charge,double absolute,double own,double gauge,double peak)
        {
            Pin=pin;
            Node=node;
            ChargeInto=charge;
            AbsoluteWork=absolute;
            OwnSideWork=own;
            CommonGaugeWork=gauge;
            PeakMagnitudeAmps=peak;
        }
    }
    public sealed class OpticalCouplerPortReview
    {
        public string Component { get; }
        public string LedReturnNode { get; }
        public string DetectorReturnNode { get; }
        public double Start { get; }
        public double End { get; }
        public IReadOnlyList<OpticalCouplerPortRow> Ports { get; }
        public double AllPinCharge => Ports.Sum(p=>p.ChargeInto);
        public double InputSideCharge => Ports.Where(p=>p.Pin=="A"||p.Pin=="K").Sum(p=>p.ChargeInto);
        public double DetectorSideCharge => Ports.Where(p=>p.Pin=="C"||p.Pin=="E").Sum(p=>p.ChargeInto);
        public double AbsoluteWork => Ports.Sum(p=>p.AbsoluteWork);
        public double OwnSideWork => Ports.Sum(p=>p.OwnSideWork);
        public double CommonGaugeWork => Ports.Sum(p=>p.CommonGaugeWork);
        public double SideOffsetWork => AbsoluteWork-OwnSideWork;
        public double GaugeResidual => AbsoluteWork-CommonGaugeWork;
        public double ReconstructedOffsetWork { get; }
        public double MaximumPinSum { get; }
        public OpticalCouplerPortReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty four-pin charge/work window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.OpticalCoupler==null) throw new ArgumentException("Independent actual four-terminal optical device required.");
            Component=component;
            LedReturnNode=part.Node("K");
            DetectorReturnNode=part.Node("E");
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            var rows=new List<OpticalCouplerPortRow>();
            foreach(string pin in OpticalCouplerModel.Pins)
            {
                double charge=0,absolute=0,own=0,gauge=0,peak=0;
                string side=pin=="A"||pin=="K"?"K":"E";
                for(int index=first+1;index<=end;index++)
                {
                    var p=run.Samples[index];
                    double dt=p.Seconds-run.Samples[index-1].Seconds,amps=p.TerminalCurrents[component+":"+pin];
                    double volts=p.NodeVolts[part.Node(pin)],sideVolts=p.NodeVolts[part.Node(side)],reference=p.NodeVolts[LedReturnNode];
                    charge+=dt*amps;
                    absolute+=dt*volts*amps;
                    own+=dt*(volts-sideVolts)*amps;
                    gauge+=dt*(volts-reference)*amps;
                    peak=Math.Max(peak,Math.Abs(amps));
                }
                rows.Add(new OpticalCouplerPortRow(pin,part.Node(pin),charge,absolute,own,gauge,peak));
            }
            double offset=0,max=0;
            for(int index=first+1;index<=end;index++)
            {
                var p=run.Samples[index];
                double dt=p.Seconds-run.Samples[index-1].Seconds;
                double input=p.TerminalCurrents[component+":A"]+p.TerminalCurrents[component+":K"];
                double output=p.TerminalCurrents[component+":C"]+p.TerminalCurrents[component+":E"];
                offset+=dt*(p.NodeVolts[LedReturnNode]*input+p.NodeVolts[DetectorReturnNode]*output);
                max=Math.Max(max,Math.Abs(input+output));
            }
            Ports=rows.AsReadOnly();
            ReconstructedOffsetWork=offset;
            MaximumPinSum=max;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual four-pin work / separate-return accounting\n");
            text.AppendLine("Window ["+N(Start)+", "+N(End)+"] s; LED return "+LedReturnNode+"; detector return "+DetectorReturnNode);
            foreach(var p in Ports)
                text.AppendLine(p.Pin+" -> "+p.Node+" | charge into "+N(p.ChargeInto)+" C | absolute work "+N(p.AbsoluteWork)+" J | own-side work "+N(p.OwnSideWork)+" J | common-K-gauge work "+N(p.CommonGaugeWork)+" J | peak "+N(p.PeakMagnitudeAmps)+" A");
            text.AppendLine("All-pin/input-side/detector-side charge "+N(AllPinCharge)+" / "+N(InputSideCharge)+" / "+N(DetectorSideCharge)+" C; maximum all-pin current sum "+N(MaximumPinSum)+" A");
            text.AppendLine("Absolute work "+N(AbsoluteWork)+" J; own-side work "+N(OwnSideWork)+" J; difference "+N(SideOffsetWork)+" J; independently reconstructed side-offset work "+N(ReconstructedOffsetWork)+" J");
            text.AppendLine("All-pin common-reference work "+N(CommonGaugeWork)+" J; gauge residual "+N(GaugeResidual)+" J");
            text.AppendLine("Different K and E references cannot be used independently and then summed as total enclosure work: barrier current gives each side nonzero current sum, and reference-offset work must be retained. Only a common voltage-gauge shift of ALL four ports cancels under total KCL. This report does not call separate-side work a gauge invariant or ideal-isolation certificate. Initial inventories are not integrated as terminal current receipts.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("pin,node,charge_into_C,absolute_work_J,own_side_work_J,common_K_gauge_work_J,peak_magnitude_A\n");
            foreach(var p in Ports)
                text.AppendLine(string.Join(",",p.Pin,Q(p.Node),N(p.ChargeInto),N(p.AbsoluteWork),N(p.OwnSideWork),N(p.CommonGaugeWork),N(p.PeakMagnitudeAmps)));
            return text.ToString();
        }
    }
}
