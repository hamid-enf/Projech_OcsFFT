using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellWindowMetrics
    {
        public double Start { get; }
        public double End { get; }
        public double Duration => End-Start;
        public int Intervals { get; }
        public double MeanVolts { get; }
        public double RmsVolts { get; }
        public double MeanDeliveredAmps { get; }
        public double RmsDeliveredAmps { get; }
        public double MeanTerminalAmps { get; }
        public double MeanInputWatts { get; }
        public double PowerCovariance => MeanInputWatts-MeanVolts*MeanTerminalAmps;
        public double MeanKelvin { get; }
        public double RmsKelvinVariation { get; }
        public double InputJoules { get; }
        public double OutputJoules { get; }
        public double DischargeSeconds { get; }
        public double ChargeSeconds { get; }
        public ElectrochemicalCellWindowMetrics(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty cell metric window required.");
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            Intervals=end-first;
            var rows=Enumerable.Range(first+1,end-first).Select(i=>new ElectrochemicalCellInterval(run,component,i)).ToArray();
            double voltage=0,v2=0,delivered=0,i2=0,terminal=0,power=0,temperature=0,input=0,output=0,discharge=0,charge=0;
            foreach(var interval in rows)
            {
                var p=interval.Reconstructed;
                double dt=p.Step;
                voltage+=dt*p.Volts;
                v2+=dt*p.Volts*p.Volts;
                delivered+=dt*p.DeliveredAmps;
                i2+=dt*p.DeliveredAmps*p.DeliveredAmps;
                terminal+=dt*p.TerminalAmps;
                power+=interval.TerminalWork;
                temperature+=dt*p.Kelvin;
                input+=Math.Max(0,interval.TerminalWork);
                output+=Math.Max(0,-interval.TerminalWork);
                if(p.DeliveredAmps>0) discharge+=dt;
                if(p.DeliveredAmps<0) charge+=dt;
            }
            MeanVolts=voltage/Duration;
            RmsVolts=Math.Sqrt(v2/Duration);
            MeanDeliveredAmps=delivered/Duration;
            RmsDeliveredAmps=Math.Sqrt(i2/Duration);
            MeanTerminalAmps=terminal/Duration;
            MeanInputWatts=power/Duration;
            MeanKelvin=temperature/Duration;
            RmsKelvinVariation=Math.Sqrt(rows.Sum(p=>p.Step*(p.Reconstructed.Kelvin-MeanKelvin)*(p.Reconstructed.Kelvin-MeanKelvin))/Duration);
            InputJoules=input;
            OutputJoules=output;
            DischargeSeconds=discharge;
            ChargeSeconds=charge;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual endpoint-time-weighted cell window metrics\n");
            text.AppendLine("Window ["+N(Start)+", "+N(End)+"] s; accepted intervals "+Intervals);
            text.AppendLine("Mean / RMS voltage "+N(MeanVolts)+" / "+N(RmsVolts)+" V; delivered current "+N(MeanDeliveredAmps)+" / "+N(RmsDeliveredAmps)+" A");
            text.AppendLine("Mean terminal current / input power "+N(MeanTerminalAmps)+" A / "+N(MeanInputWatts)+" W; power covariance "+N(PowerCovariance)+" W");
            text.AppendLine("Mean internal Kelvin / RMS variation "+N(MeanKelvin)+" / "+N(RmsKelvinVariation)+" K; input / output work "+N(InputJoules)+" / "+N(OutputJoules)+" J");
            text.AppendLine("Electrochemical discharge / charge duration "+N(DischargeSeconds)+" / "+N(ChargeSeconds)+" s");
            text.AppendLine("Each retained interval is weighted by actual duration, not endpoint count. Mean terminal power is mean(v*i), not mean(v)*mean(i). Positive/negative work totals do not automatically constitute a matched full cycle; initial and final chemical/polarization inventories can differ. No round-trip efficiency, C-rate qualification, capacity measurement, settled temperature or unsampled ripple bound is claimed.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,intervals,mean_V,rms_V,mean_delivered_A,rms_delivered_A,mean_terminal_A,mean_input_W,power_covariance_W,mean_K,rms_K_variation,input_J,output_J,discharge_s,charge_s\n");
            text.AppendLine(string.Join(",",N(Start),N(End),Intervals,N(MeanVolts),N(RmsVolts),N(MeanDeliveredAmps),N(RmsDeliveredAmps),N(MeanTerminalAmps),N(MeanInputWatts),N(PowerCovariance),N(MeanKelvin),N(RmsKelvinVariation),N(InputJoules),N(OutputJoules),N(DischargeSeconds),N(ChargeSeconds)));
            return text.ToString();
        }
    }
}
