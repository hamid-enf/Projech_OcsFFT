using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AdcCodeBin
    {
        public int Code { get; }
        public int Count { get; }
        public double LowerFraction => Code/256.0;
        public double UpperFraction => (Code+1)/256.0;
        public double? MinimumSampledVolts { get; }
        public double? MaximumSampledVolts { get; }
        public double? MinimumReferenceVolts { get; }
        public double? MaximumReferenceVolts { get; }
        public double? MaximumAbsoluteMidpointErrorVolts { get; }
        public int SaturatedSamples { get; }
        internal AdcCodeBin(int code,IEnumerable<AdcApertureWitness> apertures)
        {
            var samples=apertures.ToArray();
            Code=code;
            Count=samples.Length;
            if(samples.Any(p=>p.ExpectedCode!=code)) throw new ArgumentException("Exact matching code-bin apertures required.");
            if(samples.Length==0) return;
            MinimumSampledVolts=samples.Min(p=>p.Signal);
            MaximumSampledVolts=samples.Max(p=>p.Signal);
            MinimumReferenceVolts=samples.Min(p=>p.Reference);
            MaximumReferenceVolts=samples.Max(p=>p.Reference);
            MaximumAbsoluteMidpointErrorVolts=samples.Max(p=>Math.Abs(p.Signal-p.Reference*(code+.5)/256));
            SaturatedSamples=samples.Count(p=>p.Saturated);
        }
    }
    public sealed class AdcCodeOccupancy
    {
        public string Component { get; }
        public IReadOnlyList<AdcCodeBin> Bins { get; }
        public int ApertureCount { get; }
        public int OccupiedBinCount { get; }
        public int SaturatedCount { get; }
        public AdcCodeOccupancy(PhysicalAssemblyRun run,string component)
        {
            var review=new PeripheralConversionReview(run,component);
            var bins=new List<AdcCodeBin>();
            var grouped=review.Apertures.GroupBy(p=>p.ExpectedCode).ToDictionary(g=>g.Key,g=>g.ToArray());
            for(int code=0;code<256;code++)
                bins.Add(new AdcCodeBin(code,grouped.TryGetValue(code,out var samples)?samples:Array.Empty<AdcApertureWitness>()));
            Component=component;
            Bins=bins.AsReadOnly();
            ApertureCount=review.Apertures.Count;
            OccupiedBinCount=bins.Count(p=>p.Count>0);
            SaturatedCount=bins.Sum(p=>p.SaturatedSamples);
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual accepted ADC aperture occupancy / "+Component+"\n");
            text.AppendLine("Apertures = "+ApertureCount+"; occupied bins = "+OccupiedBinCount+"; saturation witnesses = "+SaturatedCount);
            foreach(var p in Bins.Where(b=>b.Count>0))
            {
                text.AppendLine("Code "+p.Code+": count="+p.Count+"; actual sampled signal ["+N(p.MinimumSampledVolts)+", "+N(p.MaximumSampledVolts)+"] V");
                text.AppendLine("  sampled reference ["+N(p.MinimumReferenceVolts)+", "+N(p.MaximumReferenceVolts)+"] V; largest absolute midpoint reconstruction difference = "+N(p.MaximumAbsoluteMidpointErrorVolts)+" V");
            }
            text.AppendLine("Counts are per accepted START aperture, not per solver endpoint or duration. Changing the solver step must not duplicate samples. Unoccupied bins only mean the applied stimulus did not visit them; they do not establish missing codes or DNL/INL.");
            text.AppendLine("Each midpoint uses that aperture's actual frozen reference. Quantization difference includes overload/saturation and is not manufacturer accuracy, calibrated offset/gain error or noise. An empty sequence remains empty rather than inventing a DC sample.");
            return text.ToString();
        }
        private static string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
        public string Csv()
        {
            var text=new StringBuilder("component,code,count,lower_reference_fraction,upper_reference_fraction,min_signal_V,max_signal_V,min_reference_V,max_reference_V,max_abs_midpoint_difference_V,saturated_count\n");
            foreach(var p in Bins)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),p.Code,p.Count,N(p.LowerFraction),N(p.UpperFraction),N(p.MinimumSampledVolts),N(p.MaximumSampledVolts),N(p.MinimumReferenceVolts),N(p.MaximumReferenceVolts),N(p.MaximumAbsoluteMidpointErrorVolts),p.SaturatedSamples));
            return text.ToString();
        }
    }
}
