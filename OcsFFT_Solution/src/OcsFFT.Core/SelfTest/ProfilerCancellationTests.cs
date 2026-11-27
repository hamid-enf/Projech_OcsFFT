// =====================================================================
// Profiler cancellation and bounded trace pins: synthetic Core only.
// =====================================================================
using System;
using System.Threading;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.Core
{
    internal static class ProfilerCancellationTests
    {
        public static void Run()
        {
            using (var canceled = new CancellationTokenSource())
            {
                canceled.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                {
                    PowerProfiler.Analyze(null, 0, null, 0, canceled.Token);
                }, "Profiler cancellation: pre-canceled analysis stops before validation");
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                {
                    PowerProfileTraceBuilder.Prepare(null, 0, canceled.Token);
                }, "Profiler cancellation: pre-canceled chart preparation stops before validation");
            }
            var bands = new[] { new PowerBand("sleep", 0, 1), new PowerBand("active", 2, 3) };
            var samples = new[] { 0.5, 0.5, 2.5, 2.5, 1.5, 0.5 };
            PowerProfile oldResult = PowerProfiler.Analyze(samples, 10, bands, 3.3);
            PowerProfile newResult = PowerProfiler.Analyze(samples, 10, bands, 3.3, CancellationToken.None);
            SelfTestHost.Check(oldResult.SampleCount == newResult.SampleCount && oldResult.MeanAmps == newResult.MeanAmps
                && oldResult.TotalChargeCoulombs == newResult.TotalChargeCoulombs && oldResult.EnergyJoules == newResult.EnergyJoules,
                "Profiler cancellation: existing and non-canceled overloads agree on numeric results");
            SelfTestHost.Check(oldResult.Segments.Count == newResult.Segments.Count && oldResult.States.Count == newResult.States.Count
                && oldResult.UnclassifiedCount == newResult.UnclassifiedCount,
                "Profiler cancellation: classification, segments and unclassified count remain unchanged");
            PowerProfileTrace exact = PowerProfileTraceBuilder.Prepare(samples, 10);
            SelfTestHost.Check(exact.Stride == 1 && exact.SourceCount == samples.Length && exact.Values.Length == samples.Length
                && exact.Values[0] == samples[0] && exact.Values[5] == samples[5],
                "Profiler trace: a short capture retains every sample");
            PowerProfileTrace envelope = PowerProfileTraceBuilder.Prepare(samples, 2);
            SelfTestHost.Check(envelope.Stride == 3 && envelope.Values.Length == 4 && envelope.Values[0] == 0.5
                && envelope.Values[1] == 2.5 && envelope.Values[2] == 0.5 && envelope.Values[3] == 2.5,
                "Profiler trace: min/max envelope retains both extrema in each bucket");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { PowerProfileTraceBuilder.Prepare(new[] { double.NaN }, 1); },
                "Profiler trace: non-finite samples are refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            {
                PowerProfileTraceBuilder.Prepare(new[] { 1.0 }, PowerProfileTraceBuilder.MaxBuckets + 1);
            }, "Profiler trace: more than 20,000 buckets is refused");
        }
    }
}
