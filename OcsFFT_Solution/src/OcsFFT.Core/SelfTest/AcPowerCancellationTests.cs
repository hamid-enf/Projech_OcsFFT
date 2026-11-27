// =====================================================================
// AC power cancellation pins: synthetic Core only, not UI or metrology.
// =====================================================================
using System;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.Core
{
    internal static class AcPowerCancellationTests
    {
        public static void Run()
        {
            using (var canceled = new CancellationTokenSource())
            {
                canceled.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                {
                    PowerProfiler.FromShunt(null, 0, canceled.Token);
                }, "AC cancellation: pre-canceled shunt conversion stops before invalid inputs");
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                {
                    PowerAnalysis.Analyze(null, null, 0, 0, canceled.Token);
                }, "AC cancellation: pre-canceled analysis stops before invalid inputs");
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                {
                    PowerCaptureGuard.AnalyzeAssumingAligned(null, null, "bad", false, 20, canceled.Token);
                }, "AC cancellation: pre-canceled file-pair boundary stops before validation");
            }
            double[] v = new double[64], i = new double[64];
            for (int n = 0; n < v.Length; n++)
            {
                v[n] = Math.Sin(2.0 * Math.PI * 4 * n / v.Length);
                i[n] = 0.5 * v[n];
            }
            var voltage = new CaptureData { Samples = v, SampleRateHz = 640 };
            var current = new CaptureData { Samples = i, SampleRateHz = 640 };
            PowerMetrics oldResult = PowerCaptureGuard.AnalyzeAssumingAligned(voltage, current, "2", true, 8);
            PowerMetrics newResult = PowerCaptureGuard.AnalyzeAssumingAligned(voltage, current, "2", true, 8, CancellationToken.None);
            SelfTestHost.Check(oldResult.ActiveW == newResult.ActiveW && oldResult.FundamentalHz == newResult.FundamentalHz
                && oldResult.Harmonics.Count == newResult.Harmonics.Count,
                "AC cancellation: old and non-canceled file-pair overloads agree");
            double[] oldShunt = PowerProfiler.FromShunt(i, 2);
            double[] newShunt = PowerProfiler.FromShunt(i, 2, CancellationToken.None);
            SelfTestHost.Check(oldShunt.Length == newShunt.Length && oldShunt[7] == newShunt[7],
                "AC cancellation: old and non-canceled shunt overloads agree");
        }
    }
}
