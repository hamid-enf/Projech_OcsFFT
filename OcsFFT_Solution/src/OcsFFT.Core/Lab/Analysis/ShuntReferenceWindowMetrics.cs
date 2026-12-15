using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceWindowMetrics
    {
        public double Start { get; }
        public double End { get; }
        public double Duration => End-Start;
        public int Intervals { get; }
        public double MeanVolts { get; }
        public double RmsVolts { get; }
        public double MeanAmps { get; }
        public double RmsAmps { get; }
        public double MeanPower { get; }
        public double PowerCovariance => MeanPower-MeanVolts*MeanAmps;
        public double MeanKelvin { get; }
        public double RmsKelvinVariation { get; }
        public double SuppliedWork { get; }
        public double ReturnedWork { get; }
        public double AvalancheActiveSeconds { get; }
        public double ForwardActiveSeconds { get; }
        public ShuntReferenceWindowMetrics(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained metric window required.");
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            Intervals=end-first;
            double sv=0,si=0,sv2=0,si2=0,power=0,temperature=0,supplied=0,returned=0,avalanche=0,forward=0;
            var rows=Enumerable.Range(first+1,end-first).Select(i=>new ShuntReferenceInterval(run,component,i)).ToArray();
            foreach(var interval in rows)
            {
                var p=interval.Reconstructed;
                double dt=p.Step;
                sv+=dt*p.Volts;
                si+=dt*p.TerminalAmps;
                sv2+=dt*p.Volts*p.Volts;
                si2+=dt*p.TerminalAmps*p.TerminalAmps;
                power+=interval.TerminalWork;
                temperature+=dt*p.Kelvin;
                supplied+=Math.Max(0,interval.TerminalWork);
                returned+=Math.Max(0,-interval.TerminalWork);
                if(p.AvalancheAmps>0) avalanche+=dt;
                if(p.ForwardAmps<0) forward+=dt;
            }
            MeanVolts=sv/Duration;
            MeanAmps=si/Duration;
            RmsVolts=Math.Sqrt(sv2/Duration);
            RmsAmps=Math.Sqrt(si2/Duration);
            MeanPower=power/Duration;
            MeanKelvin=temperature/Duration;
            RmsKelvinVariation=Math.Sqrt(rows.Sum(interval=>interval.Step*(interval.Reconstructed.Kelvin-MeanKelvin)*(interval.Reconstructed.Kelvin-MeanKelvin))/Duration);
            SuppliedWork=supplied;
            ReturnedWork=returned;
            AvalancheActiveSeconds=avalanche;
            ForwardActiveSeconds=forward;
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,intervals,mean_V,rms_V,mean_A,rms_A,mean_W,power_covariance_W,mean_K,rms_K_variation,supplied_J,returned_J,avalanche_s,forward_s\n");
            text.AppendLine(string.Join(",",N(Start),N(End),Intervals,N(MeanVolts),N(RmsVolts),N(MeanAmps),N(RmsAmps),N(MeanPower),N(PowerCovariance),N(MeanKelvin),N(RmsKelvinVariation),N(SuppliedWork),N(ReturnedWork),N(AvalancheActiveSeconds),N(ForwardActiveSeconds)));
            return text.ToString();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual endpoint-weighted loaded shunt-reference window metrics\n");
            text.AppendLine("Window ["+N(Start)+", "+N(End)+"] s; accepted intervals "+Intervals);
            text.AppendLine("Mean / RMS terminal voltage "+N(MeanVolts)+" / "+N(RmsVolts)+" V; current "+N(MeanAmps)+" / "+N(RmsAmps)+" A");
            text.AppendLine("Mean actual power "+N(MeanPower)+" W; power covariance "+N(PowerCovariance)+" W");
            text.AppendLine("Die mean / RMS variation "+N(MeanKelvin)+" / "+N(RmsKelvinVariation)+" K");
            text.AppendLine("Supplied / returned work "+N(SuppliedWork)+" / "+N(ReturnedWork)+" J; avalanche / forward active duration "+N(AvalancheActiveSeconds)+" / "+N(ForwardActiveSeconds)+" s");
            text.AppendLine("Uses actual accepted interval durations, not endpoint-count averaging. Mean power is mean(v*i), not mean(v)*mean(i). Signed field-energy return is not active generation or a failed passivity law. Initial inventory and event-adjacent behavior remain in the selected window. These finite-window statistics are not a noise spectrum, precision ppm tolerance, AC ripple certificate, settled regulation, thermal rating or timestep-convergence result.");
            return text.ToString();
        }
    }
}
