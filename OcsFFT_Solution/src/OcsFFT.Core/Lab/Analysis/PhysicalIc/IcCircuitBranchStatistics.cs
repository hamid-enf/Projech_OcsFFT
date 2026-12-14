using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitBranchStatistic
    {
        public string Element { get; }
        public double Duration { get; }
        public double MeanAmps { get; }
        public double RmsAmps { get; }
        public double PeakAmps { get; }
        public double ReverseSeconds { get; }
        public double NetCharge { get; }
        public double AbsoluteCharge { get; }
        public double HeatJoules { get; }
        public double PeakWatts { get; }
        internal IcCircuitBranchStatistic(string element,IReadOnlyList<IcCircuitElement> samples)
        {
            Element=element;
            Duration=samples.Sum(p=>p.Step);
            NetCharge=samples.Sum(p=>p.Step*p.Amps);
            AbsoluteCharge=samples.Sum(p=>p.Step*Math.Abs(p.Amps));
            MeanAmps=NetCharge/Duration;
            RmsAmps=Math.Sqrt(samples.Sum(p=>p.Step*p.Amps*p.Amps)/Duration);
            PeakAmps=samples.Max(p=>Math.Abs(p.Amps));
            ReverseSeconds=samples.Where(p=>p.Amps<0).Sum(p=>p.Step);
            HeatJoules=samples.Sum(p=>p.HeatWork);
            PeakWatts=samples.Max(p=>p.HeatWork/p.Step);
        }
    }
    public sealed class IcCircuitBranchStatistics
    {
        public IReadOnlyList<IcCircuitBranchStatistic> Branches { get; }
        public IcCircuitBranchStatistics(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty accepted branch-statistics window required.");
            var graphs=Enumerable.Range(first+1,end-first).Select(i=>new IcCircuitGraph(run,component,i)).ToArray();
            Branches=Array.AsReadOnly(graphs.SelectMany(g=>g.Elements).GroupBy(e=>e.Id,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>new IcCircuitBranchStatistic(g.Key,g.ToArray())).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual duration-weighted branch exposure statistics\n");
            foreach(var b in Branches) text.AppendLine(b.Element+" | mean/RMS/peak "+N(b.MeanAmps)+" / "+N(b.RmsAmps)+" / "+N(b.PeakAmps)+" A | reverse "+N(b.ReverseSeconds)+" s | net/absolute charge "+N(b.NetCharge)+" / "+N(b.AbsoluteCharge)+" C | heat "+N(b.HeatJoules)+" J | peak heat "+N(b.PeakWatts)+" W");
            text.AppendLine("All moments weight each right-endpoint value by its actual accepted interval length; adaptive edge intervals do not count equally. Reverse means negative From-to-To current, not an electrical fault. Capacitor current can reverse without physical heat. Absolute charge is not net stored capacitor charge or supply charge. RMS and peaks are observed endpoint descriptors, not continuous-time upper bounds, electromigration lifetime or component rating qualification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("element,duration_s,mean_A,RMS_A,peak_A,reverse_s,net_C,absolute_C,heat_J,peak_heat_W\n");
            foreach(var b in Branches) text.AppendLine(string.Join(",",b.Element,N(b.Duration),N(b.MeanAmps),N(b.RmsAmps),N(b.PeakAmps),N(b.ReverseSeconds),N(b.NetCharge),N(b.AbsoluteCharge),N(b.HeatJoules),N(b.PeakWatts)));
            return text.ToString();
        }
    }
}
