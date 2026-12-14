using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitPortRow
    {
        public string Pin { get; }
        public string Node { get; }
        public double ChargeInto { get; }
        public double RelativeWorkInto { get; }
        public double AbsoluteWorkInto { get; }
        public double PeakMagnitudeAmps { get; }
        public double MinimumRelativeVolts { get; }
        public double MaximumRelativeVolts { get; }
        internal IcCircuitPortRow(string pin,string node,double charge,double relative,double absolute,double peak,double minimum,double maximum)
        {
            Pin=pin;
            Node=node;
            ChargeInto=charge;
            RelativeWorkInto=relative;
            AbsoluteWorkInto=absolute;
            PeakMagnitudeAmps=peak;
            MinimumRelativeVolts=minimum;
            MaximumRelativeVolts=maximum;
        }
    }
    public sealed class IcCircuitPortReview
    {
        public string Component { get; }
        public string ReturnNode { get; }
        public double Start { get; }
        public double End { get; }
        public IReadOnlyList<IcCircuitPortRow> Ports { get; }
        public double SumCharge => Ports.Sum(p=>p.ChargeInto);
        public double RelativeWork => Ports.Sum(p=>p.RelativeWorkInto);
        public double AbsoluteWork => Ports.Sum(p=>p.AbsoluteWorkInto);
        public double GaugeWorkResidual => AbsoluteWork-RelativeWork;
        public double MaximumIntervalGaugeResidual { get; }
        public double MaximumInstantaneousPinSum { get; }
        public IcCircuitPortReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty all-function-specific pin integration window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.GeneralIc==null) throw new ArgumentException("Actual independently modeled general IC required.");
            Component=component;
            ReturnNode=part.Node("VSS");
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            var rows=new List<IcCircuitPortRow>();
            foreach(string pin in part.Analog.GeneralIc.Pins)
            {
                double charge=0,relative=0,absolute=0,peak=0,minimum=double.PositiveInfinity,maximum=double.NegativeInfinity;
                for(int index=first+1;index<=end;index++)
                {
                    var point=run.Samples[index];
                    double dt=point.Seconds-run.Samples[index-1].Seconds;
                    double amps=point.TerminalCurrents[component+":"+pin],volts=point.NodeVolts[part.Node(pin)],local=volts-point.NodeVolts[ReturnNode];
                    charge+=dt*amps;
                    relative+=dt*local*amps;
                    absolute+=dt*volts*amps;
                    peak=Math.Max(peak,Math.Abs(amps));
                    minimum=Math.Min(minimum,local);
                    maximum=Math.Max(maximum,local);
                }
                rows.Add(new IcCircuitPortRow(pin,part.Node(pin),charge,relative,absolute,peak,minimum,maximum));
            }
            double gauge=0,pinSum=0;
            for(int index=first+1;index<=end;index++)
            {
                var point=run.Samples[index];
                double dt=point.Seconds-run.Samples[index-1].Seconds;
                double sum=part.Analog.GeneralIc.Pins.Sum(pin=>point.TerminalCurrents[component+":"+pin]);
                pinSum=Math.Max(pinSum,Math.Abs(sum));
                gauge=Math.Max(gauge,Math.Abs(dt*point.NodeVolts[ReturnNode]*sum));
            }
            Ports=rows.AsReadOnly();
            MaximumIntervalGaugeResidual=gauge;
            MaximumInstantaneousPinSum=pinSum;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual function-specific pin charge and gauge audit\n");
            text.AppendLine("Actual return node "+ReturnNode+"; integration ["+N(Start)+", "+N(End)+"] s");
            foreach(var p in Ports)
                text.AppendLine(p.Pin+" -> "+p.Node+" | signed charge into device "+N(p.ChargeInto)+" C | own-return work "+N(p.RelativeWorkInto)+" J | absolute-gauge work "+N(p.AbsoluteWorkInto)+" J | peak "+N(p.PeakMagnitudeAmps)+" A");
            text.AppendLine("All-pin charge sum "+N(SumCharge)+" C; all-pin relative/absolute work "+N(RelativeWork)+" / "+N(AbsoluteWork)+" J; gauge work difference "+N(GaugeWorkResidual)+" J");
            text.AppendLine("Maximum instantaneous current-sum residual "+N(MaximumInstantaneousPinSum)+" A; maximum interval gauge-work residual "+N(MaximumIntervalGaugeResidual)+" J");
            text.AppendLine("Positive charge/work enters the IC at the named terminal. Supply-only or selected-output-only work is not total IC input; every actual function-specific control, signal, reference and VSS terminal remains part of the balance. A floating local return is not silently grounded. Per-terminal absolute-gauge work changes with reference, while all-pin total is invariant when KCL closes. Initial charge is not integrated as a current receipt.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("pin,node,charge_into_C,relative_work_into_J,absolute_work_into_J,peak_magnitude_A,min_relative_V,max_relative_V\n");
            foreach(var p in Ports)
                text.AppendLine(string.Join(",",Q(p.Pin),Q(p.Node),N(p.ChargeInto),N(p.RelativeWorkInto),N(p.AbsoluteWorkInto),N(p.PeakMagnitudeAmps),N(p.MinimumRelativeVolts),N(p.MaximumRelativeVolts)));
            return text.ToString();
        }
    }
}
