using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class SwitchRouteMetrics
    {
        public string RouteId { get; internal set; }
        public int SampleCount { get; internal set; }
        public double MinimumStorageVolts { get; internal set; }
        public double MaximumStorageVolts { get; internal set; }
        public double PeakAbsoluteContactVolts { get; internal set; }
        public double PeakCompatibleContactAmps { get; internal set; }
        public double PeakCompatibleContactWatts { get; internal set; }
        public double EndpointStorageVolts { get; internal set; }
        public double EndpointContactAmps { get; internal set; }
        public double LargestStorageStepVolts { get; internal set; }
        public double MinimumAcceptedStepSeconds { get; internal set; }
        public double MaximumAcceptedStepSeconds { get; internal set; }
        public double EventBoundarySamples { get; internal set; }
        public double ShortestPlannedDwellSeconds { get; internal set; }
        public double NominalStepsPerShortestDwell { get; internal set; }
    }
    public sealed class SwitchTraceMetrics
    {
        public IReadOnlyList<SwitchRouteMetrics> Routes { get; }
        public IReadOnlyList<string> Warnings { get; }
        public SwitchTraceMetrics(SwitchCircuitRun run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var audit=new SwitchPlanAudit(run.Compilation.Plan,run.Compilation.Settings.DurationSeconds);
            var routes=new List<SwitchRouteMetrics>();
            var warnings=new List<string>();
            foreach(var binding in run.Compilation.Contacts)
            {
                var samples=run.Samples.Where(s=>s.RouteId==binding.RouteId).ToList();
                if(samples.Count<2) throw new ArgumentException("Trace metrics need at least two accepted samples per route.");
                var route=new SwitchRouteMetrics {
                    RouteId=binding.RouteId,
                    SampleCount=samples.Count,
                    MinimumStorageVolts=samples.Min(s=>s.StorageVolts),
                    MaximumStorageVolts=samples.Max(s=>s.StorageVolts),
                    PeakAbsoluteContactVolts=samples.Max(s=>Math.Abs(s.ContactVolts)),
                    PeakCompatibleContactAmps=samples.Max(s=>Math.Abs(s.CompatibleContactAmps)),
                    PeakCompatibleContactWatts=samples.Max(s=>s.CompatibleContactWatts),
                    EndpointStorageVolts=samples.Last().StorageVolts,
                    EndpointContactAmps=run.EndpointContacts.Single(c=>c.RouteId==binding.RouteId).AcceptedAmps,
                    MinimumAcceptedStepSeconds=double.PositiveInfinity,
                    MaximumAcceptedStepSeconds=0,
                    LargestStorageStepVolts=0,
                    ShortestPlannedDwellSeconds=audit.RouteDuty.Single(d=>d.RouteId==binding.RouteId).ShortestDwellSeconds
                };
                route.NominalStepsPerShortestDwell=route.ShortestPlannedDwellSeconds/run.Compilation.Settings.StepSeconds;
                var edges=run.Compilation.Plan.Edges.Where(e=>e.RouteId==binding.RouteId).Select(e=>e.Seconds).ToHashSet();
                route.EventBoundarySamples=samples.Count(s=>edges.Contains(s.Seconds));
                for(int i=1;i<samples.Count;i++)
                {
                    double dt=samples[i].Seconds-samples[i-1].Seconds;
                    if(!double.IsFinite(dt)||dt<=0) throw new ArgumentException("Accepted trace time is not strictly increasing.");
                    route.MinimumAcceptedStepSeconds=Math.Min(route.MinimumAcceptedStepSeconds,dt);
                    route.MaximumAcceptedStepSeconds=Math.Max(route.MaximumAcceptedStepSeconds,dt);
                    route.LargestStorageStepVolts=Math.Max(route.LargestStorageStepVolts,Math.Abs(samples[i].StorageVolts-samples[i-1].StorageVolts));
                }
                if(route.NominalStepsPerShortestDwell<5)
                    warnings.Add(binding.RouteId+": shortest explicit dwell spans fewer than five nominal steps. Exact event alignment does not establish temporal convergence.");
                if(route.EventBoundarySamples!=edges.Count)
                    warnings.Add(binding.RouteId+": not every exact planned edge has an equal floating-point boundary sample; inspect receipts/times, do not silently interpolate a boundary claim.");
                routes.Add(route);
            }
            warnings.Add("Peaks are peaks of retained accepted samples, not continuous-time extrema or guaranteed device ratings.");
            warnings.Add("No numerical contact energy is integrated across discontinuous resistance laws. Use the solver's full-circuit energy ledger, which is not a per-contact wear model.");
            warnings.Add("A small energy residual alone does not certify waveform convergence. Compare explicit step-refinement runs with the same physical plan.");
            Routes=routes.AsReadOnly();
            Warnings=warnings.AsReadOnly();
        }
        public string Report()
        {
            var text=new StringBuilder("ACCEPTED SWITCH TRACE OBSERVABLES\n");
            foreach(var route in Routes)
            {
                text.Append(route.RouteId).Append(": storage range [").Append(N(route.MinimumStorageVolts)).Append(", ").Append(N(route.MaximumStorageVolts))
                    .Append("] V; sampled |contact V| peak ").Append(N(route.PeakAbsoluteContactVolts)).Append(" V; compatible |I| peak ")
                    .Append(N(route.PeakCompatibleContactAmps)).Append(" A; compatible P peak ").Append(N(route.PeakCompatibleContactWatts)).AppendLine(" W");
                text.Append("Accepted dt [").Append(N(route.MinimumAcceptedStepSeconds)).Append(", ").Append(N(route.MaximumAcceptedStepSeconds))
                    .Append("] s; largest storage voltage increment ").Append(N(route.LargestStorageStepVolts)).Append(" V; exact edge samples ")
                    .Append(N(route.EventBoundarySamples)).AppendLine();
            }
            foreach(string warning in Warnings) text.AppendLine(warning);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Sample extrema only, no device ratings or continuous-time peak guarantee.\nroute,samples,storage_min_V,storage_max_V,peak_contact_V,peak_compatible_A,peak_compatible_W,endpoint_storage_V,endpoint_contact_A,min_dt_s,max_dt_s,max_storage_increment_V\n");
            foreach(var r in Routes)
                text.Append(r.RouteId).Append(',').Append(r.SampleCount).Append(',').Append(N(r.MinimumStorageVolts)).Append(',').Append(N(r.MaximumStorageVolts)).Append(',')
                    .Append(N(r.PeakAbsoluteContactVolts)).Append(',').Append(N(r.PeakCompatibleContactAmps)).Append(',').Append(N(r.PeakCompatibleContactWatts)).Append(',')
                    .Append(N(r.EndpointStorageVolts)).Append(',').Append(N(r.EndpointContactAmps)).Append(',').Append(N(r.MinimumAcceptedStepSeconds)).Append(',')
                    .Append(N(r.MaximumAcceptedStepSeconds)).Append(',').Append(N(r.LargestStorageStepVolts)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public sealed class SwitchRefinementDifference
    {
        public string RouteId { get; internal set; }
        public double EndpointStorageDifferenceVolts { get; internal set; }
        public double EndpointCurrentDifferenceAmps { get; internal set; }
        public double SampledPeakStorageDifferenceVolts { get; internal set; }
        public double SampledPeakContactDifferenceAmps { get; internal set; }
    }
    public sealed class SwitchRefinementComparison
    {
        public double CoarseStepSeconds { get; }
        public double FineStepSeconds { get; }
        public IReadOnlyList<SwitchRefinementDifference> Differences { get; }
        public SwitchRefinementComparison(SwitchCircuitRun coarse,SwitchCircuitRun fine)
        {
            if(coarse==null||fine==null) throw new ArgumentNullException("Both completed runs are required.");
            var a=coarse.Compilation;
            var b=fine.Compilation;
            if(!ReferenceEquals(a.Plan,b.Plan)) throw new ArgumentException("Step comparison requires the exact same retained physical/contact plan, not equal-looking model IDs.");
            RequireSame(a.Settings,b.Settings);
            if(b.Settings.StepSeconds>=a.Settings.StepSeconds) throw new ArgumentException("Fine run must have a smaller explicit maximum step.");
            if(coarse.Accepted.Time.Last()!=fine.Accepted.Time.Last()) throw new ArgumentException("Step comparison endpoints differ.");
            CoarseStepSeconds=a.Settings.StepSeconds;
            FineStepSeconds=b.Settings.StepSeconds;
            var coarseMetrics=new SwitchTraceMetrics(coarse);
            var fineMetrics=new SwitchTraceMetrics(fine);
            var differences=new List<SwitchRefinementDifference>();
            foreach(var first in coarseMetrics.Routes)
            {
                var second=fineMetrics.Routes.Single(r=>r.RouteId==first.RouteId);
                differences.Add(new SwitchRefinementDifference {
                    RouteId=first.RouteId,
                    EndpointStorageDifferenceVolts=second.EndpointStorageVolts-first.EndpointStorageVolts,
                    EndpointCurrentDifferenceAmps=second.EndpointContactAmps-first.EndpointContactAmps,
                    SampledPeakStorageDifferenceVolts=second.MaximumStorageVolts-first.MaximumStorageVolts,
                    SampledPeakContactDifferenceAmps=second.PeakCompatibleContactAmps-first.PeakCompatibleContactAmps
                });
            }
            Differences=differences.AsReadOnly();
        }
        private static void RequireSame(SwitchExperimentSettings a,SwitchExperimentSettings b)
        {
            if(a.Load!=b.Load||a.Method!=b.Method||a.SupplyVolts!=b.SupplyVolts||a.SourceResistance!=b.SourceResistance
                ||a.LoadResistance!=b.LoadResistance||a.StorageValue!=b.StorageValue||a.BleederResistance!=b.BleederResistance
                ||a.AmbientCelsius!=b.AmbientCelsius||a.DurationSeconds!=b.DurationSeconds)
                throw new ArgumentException("Refinement cannot silently change circuit, ambient, method, initial conditions or horizon.");
        }
        public string Report()
        {
            var text=new StringBuilder("EXPLICIT STEP-REFINEMENT DIFFERENCES (fine minus coarse; not an automatic convergence certificate)\n");
            text.Append("Maximum steps ").Append(N(CoarseStepSeconds)).Append(" -> ").Append(N(FineStepSeconds)).AppendLine(" s");
            foreach(var item in Differences)
                text.Append(item.RouteId).Append(": endpoint storage delta ").Append(N(item.EndpointStorageDifferenceVolts)).Append(" V; endpoint I delta ")
                    .Append(N(item.EndpointCurrentDifferenceAmps)).Append(" A; sampled peak storage delta ").Append(N(item.SampledPeakStorageDifferenceVolts))
                    .Append(" V; sampled |I| peak delta ").Append(N(item.SampledPeakContactDifferenceAmps)).AppendLine(" A");
            text.AppendLine("No interpolation across switch discontinuities. Endpoint and independently sampled extrema comparisons only; signs of peak differences need not be monotonic.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
