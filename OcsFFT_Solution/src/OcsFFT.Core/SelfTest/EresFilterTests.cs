// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / EresFilterTests.cs
// =====================================================================
using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class EresFilterTests
    {
        private static bool Near(double a, double b, double tolerance)
        {
            return Math.Abs(a - b) <= tolerance * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
        }

        private static EresResult Apply(double[] values, double fs, int factor, int[] seams)
        {
            return EresFilter.Apply(values, fs, factor, seams, CancellationToken.None);
        }

        public static void Run()
        {
            SelfTestHost.Section("ERES offline block means and known discontinuities");
            double[] data = { 1, 3, 5, 7, 99, 10, 20, 30, 2, 4, 6, 8, 100 };
            double[] original = (double[])data.Clone();
            int[] boundaries = { 5, 8 };
            EresResult split = Apply(data, 1024.0, 4, boundaries);
            SelfTestHost.Check(split.Values.Length == 2 && split.Values[0] == 4 && split.Values[1] == 5
                && split.InputRuns == 3 && split.RunsTooShort == 1 && split.DiscardedTailSamples == 5
                && split.Runs.Length == 2 && split.Runs[0].SourceRun == 1 && split.Runs[1].SourceRun == 3
                && split.Runs[0].InputStart == 0 && split.Runs[0].InputEndExclusive == 5
                && split.Runs[1].InputStart == 8 && split.Runs[1].InputEndExclusive == 13
                && split.Runs[1].OutputStart == 1 && split.Runs[1].DiscardedTailSamples == 1,
                "ERES: complete blocks restart at seams; short runs and each discarded tail stay accounted for");
            bool unchanged = boundaries[0] == 5 && boundaries[1] == 8;
            for (int i = 0; i < data.Length; i++) unchanged &= data[i] == original[i];
            SelfTestHost.Check(unchanged && split.GroupDelayInputSamples == 1.5
                && split.InputSampleRateHz == 1024.0 && split.OutputSampleRateHz == 256.0
                && Near(split.OutputNyquistMagnitude, 1.0 / (4.0 * Math.Sin(Math.PI / 8.0)), 1e-14)
                && Near(split.IdealNoiseBits, 1.0, 1e-14) && split.IdealNoiseStandardDeviationRatio == 0.5,
                "ERES: inputs stay untouched; output rate, half-sample centre, boxcar droop and ideal noise ratio are explicit");

            double[] pairInput = { 1, -3, 4, 8, -20, 12, 7 };
            double[] existing = ScopeAcquisition.HighRes(pairInput);
            EresResult pairs = Apply(pairInput, 100, 2, null);
            bool parity = pairs.Values.Length == existing.Length;
            for (int i = 0; i < existing.Length; i++) parity &= pairs.Values[i] == existing[i];
            SelfTestHost.Check(parity && pairs.DiscardedTailSamples == 1 && pairs.GroupDelayInputSamples == 0.5,
                "ERES: K=2 agrees with the existing pairwise HighRes mode on ordinary inputs and drops the odd tail");
            var maxPair = Apply(new[] { double.MaxValue, double.MaxValue, -double.MaxValue, -double.MaxValue }, 100, 2, null);
            SelfTestHost.Check(maxPair.Values[0] == double.MaxValue && maxPair.Values[1] == -double.MaxValue,
                "ERES: scaling before summation keeps representable extreme block means finite");

            EresResult shortOnly = Apply(new double[] { 1, 2, 3, 4, 5 }, 8, 4, new[] { 2 });
            SelfTestHost.Check(shortOnly.Values.Length == 0 && shortOnly.Runs.Length == 0
                && shortOnly.RunsTooShort == 2 && shortOnly.DiscardedTailSamples == 5,
                "ERES: a block that would cross a seam is not fabricated");
            EresResult tail = Apply(new double[] { 1, 1, 1, 1, double.NaN }, 8, 4, null);
            SelfTestHost.Check(tail.Values.Length == 1 && tail.Values[0] == 1 && tail.DiscardedTailSamples == 1,
                "ERES: an unused tail is counted but is not included in a block");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { Apply(new double[] { 1, double.NaN, 1, 1 }, 8, 4, null); },
                "ERES: a non-finite sample in a complete block is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { Apply(new double[] { 1, 2 }, 8, 2, new[] { 0 }); },
                "ERES: a boundary at index zero is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { Apply(new double[] { 1, 2, 3, 4 }, 8, 2, new[] { 2, 2 }); },
                "ERES: duplicate seams cannot silently alter the run map");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { Apply(new double[] { 1, 2, 3, 4 }, 8, 2, new[] { 3, 2 }); },
                "ERES: decreasing seams are refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { Apply(new double[] { 1, 2 }, 8, 2, new[] { 2 }); },
                "ERES: a boundary at the end is not an interior seam");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { Apply(new double[0], 1, 2, null); },
                "ERES: an empty input is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { Apply(data, 1, 1, null); },
                "ERES: a factor below the +0.5 ideal-bit contract is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { Apply(data, 1, 3, null); },
                "ERES: non-power-of-two factors are refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { Apply(data, 1, 128, null); },
                "ERES: factors beyond the +3 ideal-bit contract are refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { Apply(data, double.NaN, 2, null); },
                "ERES: a non-finite input rate is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { Apply(data, double.Epsilon, 2, null); },
                "ERES: a rate whose output grid cannot be represented is refused");
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { EresFilter.Apply(data, 10, 2, boundaries, cancel.Token); },
                    "ERES: a cancelled computation returns no partial result");
            }

            // Analytic continuous sinusoid averaged over each block. The
            // expected phase is at the actual half-sample centre, not at
            // the end of the block or the beginning of the output grid.
            bool sineOk = true;
            int[] factors = { 2, 4, 8, 16, 32, 64 };
            const double fs = 8192.0;
            foreach (int factor in factors)
            {
                double omega = 2.0 * Math.PI / (8.0 * factor);
                var sine = new double[4096];
                for (int i = 0; i < sine.Length; i++) sine[i] = Math.Sin(omega * i);
                EresResult filtered = Apply(sine, fs, factor, null);
                double gain = Math.Sin(factor * omega / 2) / (factor * Math.Sin(omega / 2));
                for (int i = 0; i < filtered.Values.Length; i++)
                {
                    double expected = gain * Math.Sin(omega * (i * factor + (factor - 1) / 2.0));
                    if (!Near(filtered.Values[i], expected, 1e-11)) sineOk = false;
                }
            }
            SelfTestHost.Check(sineOk, "ERES: all six factors match the analytic boxcar sine magnitude and centre phase");

            // An above-output-Nyquist input still passes the boxcar partly
            // and aliases after decimation; the filter is not a brick wall.
            var aliasInput = new double[8192];
            for (int i = 0; i < aliasInput.Length; i++) aliasInput[i] = Math.Sin(2.0 * Math.PI * 0.75 * i / 8.0);
            EresResult alias = Apply(aliasInput, fs, 8, null);
            double aliasPower = 0;
            foreach (double value in alias.Values) aliasPower += value * value;
            SelfTestHost.Check(aliasPower / alias.Values.Length > 0.02,
                "ERES: above-output-Nyquist content is attenuated but can alias; no anti-alias guarantee is implied");

            // Deterministic Gaussian samples: a statistical sanity check of
            // the ideal independent-noise model, not a real ADC ENOB test.
            var random = new Random(718421);
            var noise = new double[262144];
            for (int i = 0; i < noise.Length; i += 2)
            {
                double u = 1.0 - random.NextDouble(), v = random.NextDouble();
                double radius = Math.Sqrt(-2.0 * Math.Log(u));
                noise[i] = radius * Math.Cos(2 * Math.PI * v);
                noise[i + 1] = radius * Math.Sin(2 * Math.PI * v);
            }
            double inPower = 0;
            foreach (double x in noise) inPower += x * x;
            inPower /= noise.Length;
            bool noiseOk = true;
            foreach (int factor in factors)
            {
                EresResult filtered = Apply(noise, fs, factor, null);
                double outPower = 0;
                foreach (double x in filtered.Values) outPower += x * x;
                outPower /= filtered.Values.Length;
                double ratio = Math.Sqrt(outPower / inPower);
                if (Math.Abs(ratio * Math.Sqrt(factor) - 1.0) > 0.06) noiseOk = false;
            }
            SelfTestHost.Check(noiseOk, "ERES: independent Gaussian noise approaches the stated 1/sqrt(K) standard-deviation ratio");
            var correlated = new double[4096];
            for (int i = 0; i < correlated.Length; i++) correlated[i] = (i / 64) % 2 == 0 ? 1 : -1;
            EresResult correlatedOut = Apply(correlated, fs, 64, null);
            double correlatedPower = 0;
            foreach (double x in correlatedOut.Values) correlatedPower += x * x;
            SelfTestHost.Check(correlatedPower / correlatedOut.Values.Length == 1.0,
                "ERES: perfectly correlated block noise need not improve at all; ideal bits are not measured ENOB");

            var capture = new CaptureData
            {
                Samples = (double[])original.Clone(), SampleRateHz = 1024,
                Gaps = new[] { new CaptureGap(5, 4), new CaptureGap(8, 2) }, GapsTotalMissing = 6
            };
            WelchPsdCaptureSnapshot snapshot = WelchPsdCaptureSnapshot.FromCapture(capture, 13, "=formula,name.enfcap");
            EresResult fileResult = Apply(snapshot.Samples, snapshot.SampleRateHz, 4, snapshot.Boundaries);
            var writer = new StringWriter(CultureInfo.InvariantCulture);
            EresCsv.Write(writer, fileResult, snapshot);
            string csv = writer.ToString();
            SelfTestHost.Check(csv.Contains("# source,\"'=formula,name.enfcap\"")
                && csv.Contains("# seam_indices_retained_prefix,\"5|8\"")
                && csv.Contains("# ideal_noise_equivalent_bits_not_enob,\"1\"")
                && csv.Contains("# discarded_tail_samples,\"5\"")
                && csv.Contains("1,0,4,1.5,4") && csv.Contains("3,8,12,9.5,5")
                && csv.Contains("not wall time across gaps"),
                "ERES CSV: escaped metadata, source run, half-open block indices, centres and uncompromised full-resolution values");
            WelchPsdCaptureSnapshot other = WelchPsdCaptureSnapshot.FromCapture(capture, 13, "same-rate.enfcap");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { EresCsv.Write(new StringWriter(), fileResult, other); },
                "ERES CSV: an unrelated same-rate snapshot cannot be paired with a result");
            WelchPsdCaptureSnapshot spaced = WelchPsdCaptureSnapshot.FromCapture(capture, 13, " \t=formula.enfcap");
            EresResult spacedResult = Apply(spaced.Samples, spaced.SampleRateHz, 4, spaced.Boundaries);
            var spacedWriter = new StringWriter(CultureInfo.InvariantCulture);
            EresCsv.Write(spacedWriter, spacedResult, spaced);
            SelfTestHost.Check(spacedWriter.ToString().Contains("# source,\"' \t=formula.enfcap\""),
                "ERES CSV: leading whitespace cannot hide a spreadsheet formula in the source name");
            EresRun savedRun = fileResult.Runs[0];
            fileResult.Runs[0] = new EresRun();
            SelfTestHost.CheckThrows<ArgumentException>(delegate { EresCsv.Write(new StringWriter(), fileResult, snapshot); },
                "ERES CSV: a modified run mapping is refused before output");
            fileResult.Runs[0] = savedRun;
            double savedValue = fileResult.Values[0];
            fileResult.Values[0] = double.PositiveInfinity;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { EresCsv.Write(new StringWriter(), fileResult, snapshot); },
                "ERES CSV: a modified non-finite output is refused before output");
            fileResult.Values[0] = savedValue;
        }
    }
}
