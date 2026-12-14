using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricRegime
    {
        public string Name { get; }
        public int Intervals { get; }
        public double Duration { get; }
        public double ElectricalInput { get; }
        public double ReservoirExport { get; }
        public double EntropyGenerated { get; }
        internal ThermoelectricRegime(string name,int intervals,double duration,double input,double export,double entropy)
        {
            Name=name;
            Intervals=intervals;
            Duration=duration;
            ElectricalInput=input;
            ReservoirExport=export;
            EntropyGenerated=entropy;
        }
    }
    public sealed class ThermoelectricRegimeReview
    {
        public IReadOnlyList<ThermoelectricRegime> Regimes { get; }
        public int CurrentSignChanges { get; }
        public int GradientSignChanges { get; }
        public double MaximumHotSlope { get; }
        public double MaximumColdSlope { get; }
        public double MaximumCurrentSlope { get; }
        public ThermoelectricRegimeReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.Thermoelectric==null) throw new ArgumentException("Independent reciprocal module required.");
            var groups=new Dictionary<string,List<ThermoelectricInterval>>(StringComparer.Ordinal);
            int currentChanges=0,gradientChanges=0;
            double hotSlope=0,coldSlope=0,currentSlope=0;
            for(int endpoint=1;endpoint<run.Samples.Count;endpoint++)
            {
                var interval=new ThermoelectricInterval(run,component,endpoint);
                var p=interval.Reconstructed;
                var old=run.Samples[endpoint-1];
                double oldCurrent=old.State(run.Layout,part,ThermoelectricModel.Current);
                double oldHot=old.State(run.Layout,part,ThermoelectricModel.Hot),oldCold=old.State(run.Layout,part,ThermoelectricModel.Cold);
                if(oldCurrent*p.BranchAmps<0) currentChanges++;
                if((oldHot-oldCold)*(p.HotKelvin-p.ColdKelvin)<0) gradientChanges++;
                hotSlope=Math.Max(hotSlope,Math.Abs((p.HotKelvin-oldHot)/interval.Step));
                coldSlope=Math.Max(coldSlope,Math.Abs((p.ColdKelvin-oldCold)/interval.Step));
                currentSlope=Math.Max(currentSlope,Math.Abs((p.BranchAmps-oldCurrent)/interval.Step));
                string mode=interval.TerminalWork<0?"electrical-delivery":interval.TerminalWork>0?"electrical-absorption":"zero-terminal-work";
                mode+=p.HotKelvin>=p.ColdKelvin?"/hot-face-not-colder":"/inverted-face-gradient";
                if(!groups.TryGetValue(mode,out var rows)) groups.Add(mode,rows=new List<ThermoelectricInterval>());
                rows.Add(interval);
            }
            Regimes=Array.AsReadOnly(groups.Select(g=>new ThermoelectricRegime(g.Key,g.Value.Count,g.Value.Sum(p=>p.Step),g.Value.Sum(p=>p.TerminalWork),g.Value.Sum(p=>p.Reconstructed.AmbientWork),g.Value.Sum(p=>p.Step*p.Reconstructed.EntropyGeneration))).ToArray());
            CurrentSignChanges=currentChanges;
            GradientSignChanges=gradientChanges;
            MaximumHotSlope=hotSlope;
            MaximumColdSlope=coldSlope;
            MaximumCurrentSlope=currentSlope;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Observed actual thermoelectric signed regimes\n");
            foreach(var p in Regimes) text.AppendLine(p.Name+": "+p.Intervals+" intervals, "+N(p.Duration)+" s, electrical input "+N(p.ElectricalInput)+" J, reservoir export "+N(p.ReservoirExport)+" J, entropy generated "+N(p.EntropyGenerated)+" J/K");
            text.AppendLine("Strict endpoint current / gradient sign changes "+CurrentSignChanges+" / "+GradientSignChanges);
            text.AppendLine("Maximum absolute accepted finite-difference hot/cold/current slope "+N(MaximumHotSlope)+" K/s / "+N(MaximumColdSlope)+" K/s / "+N(MaximumCurrentSlope)+" A/s");
            text.AppendLine("Regimes classify signed endpoint receipts, not stable physical phases. Exact zero crossings and between-step reversals are not interpolated, and transitions through an exact zero endpoint are not counted as strict product-negative reversals. Electrical delivery can release initial storage; it does not alone establish thermal generation efficiency. Slopes are interval differences, not microscopic instantaneous rates or a convergence certificate.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("regime,intervals,duration_s,electrical_input_J,reservoir_export_J,entropy_generated_JpK\n");
            foreach(var p in Regimes) text.AppendLine(string.Join(",",p.Name,p.Intervals,N(p.Duration),N(p.ElectricalInput),N(p.ReservoirExport),N(p.EntropyGenerated)));
            return text.ToString();
        }
    }
}
