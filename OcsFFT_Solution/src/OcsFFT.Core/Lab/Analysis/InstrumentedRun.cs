using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentedChannel
    {
        public string Key { get; }
        public string Unit { get; }
        public string Meaning { get; }
        public InstrumentedChannel(string key,string unit,string meaning)
        {
            if(string.IsNullOrWhiteSpace(key)||unit==null||string.IsNullOrWhiteSpace(meaning)) throw new ArgumentException("Named dimensional result channel required.");
            Key=key;
            Unit=unit;
            Meaning=meaning;
        }
    }
    public sealed class InstrumentedSample
    {
        private readonly IReadOnlyDictionary<string,double> _values;
        public double Seconds { get; }
        public string Mode { get; }
        public IReadOnlyDictionary<string,double> Values => _values;
        public InstrumentedSample(double seconds,string mode,params (string Key,double Value)[] values)
        {
            InstrumentedInputs.Range(seconds,0,10,"Accepted physical time");
            if(string.IsNullOrWhiteSpace(mode)||mode.Contains('\n')) throw new ArgumentException("Explicit endpoint mode required.");
            if(values==null||values.Length==0||values.Length>256||values.Any(p=>string.IsNullOrWhiteSpace(p.Key)||!double.IsFinite(p.Value))||values.Select(p=>p.Key).Distinct(StringComparer.Ordinal).Count()!=values.Length) throw new ArgumentException("Finite uniquely named accepted state channels required.");
            Seconds=seconds;
            Mode=mode;
            _values=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(values.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal));
        }
        public double this[string key] => _values.TryGetValue(key,out var value)?value:throw new ArgumentException("State channel not supported by this physical family: "+key);
    }
    public sealed class InstrumentedRun
    {
        public InstrumentedExperiment Experiment { get; }
        public double MaximumStep { get; }
        public IReadOnlyList<InstrumentedChannel> Channels { get; }
        public IReadOnlyList<InstrumentedSample> Samples { get; }
        public string Method { get; }
        public InstrumentedRun(InstrumentedExperiment experiment,double step,IEnumerable<InstrumentedChannel> channels,IEnumerable<InstrumentedSample> samples,string method)
        {
            Experiment=experiment??throw new ArgumentNullException(nameof(experiment));
            var definitions=channels?.ToArray()??throw new ArgumentNullException(nameof(channels));
            var states=samples?.ToArray()??throw new ArgumentNullException(nameof(samples));
            if(definitions.Length==0||definitions.Any(c=>c==null)||definitions.Select(c=>c.Key).Distinct(StringComparer.Ordinal).Count()!=definitions.Length) throw new ArgumentException("Unique named channel definitions required.");
            if(states.Length<2||states.Length>50000||states[0].Seconds!=0||states.Last().Seconds!=experiment.Fixture["duration"]||string.IsNullOrWhiteSpace(method)) throw new ArgumentException("Complete bounded accepted history required.");
            double previous=-1;
            foreach(var sample in states)
            {
                if(sample.Seconds<=previous||sample.Values.Count!=definitions.Length||definitions.Any(c=>!sample.Values.ContainsKey(c.Key))) throw new ArgumentException("Ordered history must retain exactly its declared dimensional channels.");
                previous=sample.Seconds;
            }
            MaximumStep=step;
            Channels=Array.AsReadOnly(definitions);
            Samples=Array.AsReadOnly(states);
            Method=method;
        }
        public string Csv()
        {
            var text=new StringBuilder("# "+Method.Replace('\n',' ')+"\n# Educational law; endpoint events, not continuous-event localization.\ntime_s,mode,");
            text.AppendLine(string.Join(",",Channels.Select(c=>Quote(c.Key+" ["+c.Unit+"]"))));
            foreach(var sample in Samples)
            {
                text.Append(N(sample.Seconds)).Append(',').Append(Quote(sample.Mode));
                foreach(var channel in Channels) text.Append(',').Append(N(sample[channel.Key]));
                text.AppendLine();
            }
            return text.ToString();
        }
        public IReadOnlyList<CoupledSignalSeries> Statistics()
        {
            return Array.AsReadOnly(Channels.Select(c=>new CoupledSignalSeries(c.Key,c.Unit,Samples.Select(s=>s.Seconds),Samples.Select(s=>s[c.Key]))).ToArray());
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine(InstrumentedIdentity.Description(Experiment.Family));
            text.AppendLine("Retained experiment: "+Experiment.Id);
            text.AppendLine(Method);
            text.AppendLine(CoupledTimeGrid.Describe());
            text.AppendLine("Physical package: "+Experiment.Package.Id+"; "+Experiment.Package.BodyMaterial+" / "+Experiment.Package.LeadMaterial);
            text.AppendLine("Package geometry and electrical law remain independent, with explicit terminal-contract validation.");
            text.AppendLine("Preset values are user-defined assumptions, not manufacturer min/typ/max or a qualified part number.");
            text.AppendLine("Channel | unit | represented mean | represented RMS | sampled min | sampled max");
            foreach(var series in Statistics())
                text.AppendLine(series.Key+" | "+series.Unit+" | "+N(series.Mean)+" | "+N(series.Rms)+" | "+N(series.SampledMinimum)+" | "+N(series.SampledMaximum));
            text.AppendLine("Statistics integrate the piecewise-linear sampled representation; interpolation is not another accepted physical state.");
            text.AppendLine("Observed endpoint mode changes:");
            for(int i=1;i<Samples.Count;i++)
                if(Samples[i].Mode!=Samples[i-1].Mode) text.AppendLine(N(Samples[i-1].Seconds)+" .. "+N(Samples[i].Seconds)+": "+Samples[i-1].Mode+" -> "+Samples[i].Mode);
            return text.ToString();
        }
        public string Compare(InstrumentedRun finer)
        {
            if(finer==null||!ReferenceEquals(Experiment,finer.Experiment)||finer.MaximumStep>=MaximumStep) throw new ArgumentException("Comparison requires the exact retained experiment and a strictly smaller maximum step.");
            var a=Statistics();
            var b=finer.Statistics();
            var text=new StringBuilder("Smaller-step sampled representation comparison; no convergence/accuracy certificate.\nchannel | unit | max represented absolute difference | endpoint difference\n");
            for(int i=0;i<a.Count;i++)
            {
                double max=0;
                foreach(double time in a[i].Times.Concat(b[i].Times).Distinct().OrderBy(t=>t)) max=Math.Max(max,Math.Abs(a[i].RepresentedAt(time)-b[i].RepresentedAt(time)));
                text.AppendLine(a[i].Key+" | "+a[i].Unit+" | "+N(max)+" | "+N(Math.Abs(a[i].Endpoint-b[i].Endpoint)));
            }
            return text.ToString();
        }
        private static string Quote(string text) => "\""+text.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    internal static class InstrumentedNumerics
    {
        public static InstrumentedChannel Channel(string key,string unit,string meaning) => new InstrumentedChannel(key,unit,meaning);
        public static double Root(Func<double,double> residual,double lo,double hi)
        {
            double a=residual(lo),b=residual(hi);
            if(!double.IsFinite(a)||!double.IsFinite(b)||a>0||b<0) throw new InvalidOperationException("Supported unique physical root is not bracketed; no clamped substitute state is returned.");
            if(a==0) return lo;
            if(b==0) return hi;
            for(int i=0;i<90;i++)
            {
                double mid=lo+(hi-lo)*.5,value=residual(mid);
                if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite physical residual.");
                if(value==0) return mid;
                if(value<0) lo=mid; else hi=mid;
            }
            return lo+(hi-lo)*.5;
        }
        public static void Balance(double residual,double scale,string law)
        {
            if(!double.IsFinite(residual)||Math.Abs(residual)>1e-10+1e-7*Math.Abs(scale)) throw new InvalidOperationException("Accepted "+law+" balance failed; no numerical result returned as a physical pass.");
        }
        public static void Budget(int count,System.Threading.CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if(count>=49999) throw new InvalidOperationException("Accepted subinterval budget exhausted; increase supported step or shorten fixture.");
        }
    }
}
