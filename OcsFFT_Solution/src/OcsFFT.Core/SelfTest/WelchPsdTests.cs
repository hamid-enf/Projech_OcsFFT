// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / WelchPsdTests.cs
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class WelchPsdTests
    {
        private static bool Near(double a, double b, double tolerance)
        {
            return Math.Abs(a - b) <= tolerance * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
        }

        private static double Integrated(WelchPsdResult result)
        {
            double sum = 0;
            foreach (double value in result.Density) sum += value;
            return sum * result.BinWidthHz;
        }

        // Independent O(N²) DFT oracle: deliberately does not call FftEngine.
        private static double[] DirectDft(double[] samples, double fs, int n, int overlap,
            WindowKind window, int start, int end, int[] boundaries, bool removeMean, out int frames)
        {
            int bins = n / 2 + 1;
            var result = new double[bins];
            var weights = new double[n];
            double energy = 0;
            for (int i = 0; i < n; i++) { weights[i] = WindowFunctions.Value(window, i, n); energy += weights[i] * weights[i]; }
            frames = 0;
            int count = boundaries == null ? 0 : boundaries.Length;
            for (int run = 0; run <= count; run++)
            {
                int a = Math.Max(start, run == 0 ? 0 : boundaries[run - 1]);
                int b = Math.Min(end, run == count ? samples.Length : boundaries[run]);
                for (int pos = a; pos <= b - n; pos += n - overlap)
                {
                    double mean = 0;
                    if (removeMean)
                        for (int i = 0; i < n; i++) mean += samples[pos + i] / n;
                    for (int k = 0; k < bins; k++)
                    {
                        double re = 0, im = 0;
                        for (int i = 0; i < n; i++)
                        {
                            double angle = 2.0 * Math.PI * k * i / n;
                            double value = (samples[pos + i] - mean) * weights[i];
                            re += value * Math.Cos(angle);
                            im -= value * Math.Sin(angle);
                        }
                        result[k] += (re * re + im * im) / (fs * energy)
                            * (k == 0 || k == bins - 1 ? 1.0 : 2.0);
                    }
                    frames++;
                }
            }
            for (int k = 0; k < bins; k++) result[k] /= frames;
            return result;
        }

        public static void Run()
        {
            SelfTestHost.Section("Welch PSD (window, gate and known discontinuities)");
            const double fs = 1024.0;
            var constant = new double[128];
            for (int i = 0; i < constant.Length; i++) constant[i] = 2.0;
            WelchPsdResult dc = WelchPsd.Analyze(constant, fs, 64, 32, WindowKind.Rect, false);
            SelfTestHost.Check(dc.Averages == 3 && dc.Density.Length == 33
                && dc.FrequenciesHz[0] == 0 && dc.FrequenciesHz[32] == fs / 2
                && Near(dc.Density[0], 4.0 / dc.BinWidthHz, 1e-12)
                && Near(Integrated(dc), 4.0, 1e-12),
                "Welch: DC is not doubled; integrated constant PSD is four input-units squared");
            WelchPsdResult removed = WelchPsd.Analyze(constant, fs, 64, 32, WindowKind.Rect, true);
            SelfTestHost.Check(removed.MeanRemovedPerFrame && Integrated(removed) == 0.0,
                "Welch: optional per-frame mean removal is explicit and removes a constant");

            var nyquist = new double[128];
            for (int i = 0; i < nyquist.Length; i++) nyquist[i] = i % 2 == 0 ? 2.0 : -2.0;
            WelchPsdResult ny = WelchPsd.Analyze(nyquist, fs, 64, 0, WindowKind.Rect, false);
            SelfTestHost.Check(Near(ny.Density[32], 4.0 / ny.BinWidthHz, 1e-12)
                && Near(Integrated(ny), 4.0, 1e-12),
                "Welch: Nyquist is not doubled and retains its full mean-square power");

            var sine = new double[512];
            for (int i = 0; i < sine.Length; i++) sine[i] = 0.7 * Math.Sin(2.0 * Math.PI * 8 * i / 128);
            WelchPsdResult hann = WelchPsd.Analyze(sine, fs, 128, 64, WindowKind.Hann, false);
            SelfTestHost.Check(hann.Averages == 7 && Near(hann.BinWidthHz, 8.0, 1e-12)
                && Near(hann.EquivalentNoiseBandwidthHz, 12.0, 1e-12)
                && Near(Integrated(hann), 0.7 * 0.7 / 2.0, 1e-12),
                "Welch: Hann ENBW and integrated coherent sine power follow the window-energy law");

            var source = new double[36];
            for (int i = 0; i < source.Length; i++) source[i] = Math.Sin(i * 0.71) + (i < 10 ? 3 : i < 23 ? -2 : 1);
            var untouched = (double[])source.Clone();
            int[] seams = { 10, 23, 25 };
            WelchPsdResult gated = WelchPsd.Analyze(source, fs, 8, 4, WindowKind.Hann,
                null, 2, 35, seams, true, CancellationToken.None);
            int oracleFrames;
            double[] direct = DirectDft(source, fs, 8, 4, WindowKind.Hann, 2, 35, seams, true, out oracleFrames);
            bool oracle = true, unchanged = true;
            for (int k = 0; k < direct.Length; k++) oracle &= Near(gated.Density[k], direct[k], 1e-12);
            for (int i = 0; i < source.Length; i++) unchanged &= source[i] == untouched[i];
            SelfTestHost.Check(oracle && oracleFrames == 4 && gated.Averages == 4 && gated.RunsUsed == 3
                && gated.RunsTooShort == 1 && gated.UnusedSamples == 5 && gated.BoundariesInsideGate == 3,
                "Welch: gated frames restart at seams, exclude short runs/tails and match an independent DFT");
            SelfTestHost.Check(unchanged && seams[0] == 10 && seams[1] == 23 && seams[2] == 25,
                "Welch: input samples and the seam array remain unchanged");
            WelchPsdResult edge = WelchPsd.Analyze(source, fs, 8, 0, WindowKind.Rect,
                null, 10, 18, seams, false, CancellationToken.None);
            SelfTestHost.Check(edge.Averages == 1 && edge.BoundariesInsideGate == 0 && edge.UnusedSamples == 0,
                "Welch: a boundary exactly at the half-open gate start is not an interior gap");

            var tail = new double[10];
            tail[9] = double.NaN;
            WelchPsdResult tailOnly = WelchPsd.Analyze(tail, fs, 8, 0, WindowKind.Rect, false);
            SelfTestHost.Check(tailOnly.Averages == 1 && tailOnly.UnusedSamples == 2,
                "Welch: non-finite data outside complete frames is not silently counted as input");
            tail[7] = double.NaN;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.Analyze(tail, fs, 8, 0, WindowKind.Rect, false); },
                "Welch: non-finite data inside a frame is rejected, not displayed as a quiet floor");
            tail[7] = double.PositiveInfinity;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.Analyze(tail, fs, 8, 0, WindowKind.Rect, false); },
                "Welch: infinity inside a frame is rejected");

            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { WelchPsd.Analyze(source, fs, 7, 0, WindowKind.Rect, false); },
                "Welch: non-power-of-two frame is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { WelchPsd.Analyze(source, fs, 8, 8, WindowKind.Rect, false); },
                "Welch: overlap must be strictly below the frame length");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { WelchPsd.Analyze(source, double.NaN, 8, 0, WindowKind.Rect, false); },
                "Welch: a non-finite sample rate is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { WelchPsd.Analyze(source, fs, 8, 0, (WindowKind)999, false); },
                "Welch: an unknown window cannot silently become rectangular");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { WelchPsd.Analyze(source, fs, 8, 0, WindowKind.Rect,
                null, 5, 5, null, false, CancellationToken.None); },
                "Welch: an empty gate is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.Analyze(source, fs, 8, 0, WindowKind.Rect,
                null, 0, 36, new[] { 10, 10 }, false, CancellationToken.None); },
                "Welch: duplicate raw seam indices are refused rather than guessed");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.Analyze(source, fs, 16, 0, WindowKind.Rect,
                null, 2, 10, seams, false, CancellationToken.None); },
                "Welch: a gate with no complete continuous frame is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { WelchPsd.Analyze(source, fs, 8, 0, WindowKind.Kaiser,
                new WindowParams { KaiserBeta = double.NaN }, 0, 36, null, false, CancellationToken.None); },
                "Welch: non-finite parametric-window settings are refused");
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                SelfTestHost.CheckThrows<OperationCanceledException>(delegate { WelchPsd.Analyze(source, fs, 8, 4, WindowKind.Hann,
                    null, 0, 36, seams, false, cancel.Token); },
                    "Welch: a cancelled computation returns no partial spectrum");
            }

            SelfTestHost.Check(Near(WelchPsd.VoltsSquaredPerHzToDbmPerHz(0.05, 50.0), 0.0, 1e-12)
                && double.IsNegativeInfinity(WelchPsd.VoltsSquaredPerHzToDbmPerHz(0.0, 50.0)),
                "Welch: 0.05 V²/Hz into 50 ohms is 0 dBm/Hz; zero remains -infinity");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { WelchPsd.VoltsSquaredPerHzToDbmPerHz(1.0, 0.0); },
                "Welch: dBm/Hz needs an explicit positive finite load");

            var capture = new CaptureData
            {
                Samples = new double[32], SampleRateHz = fs,
                Gaps = new[] { new CaptureGap(0, 1), new CaptureGap(8, 2), new CaptureGap(8, 1), new CaptureGap(32, 2) },
                GapsTotalMissing = 6
            };
            int[] known = WelchPsd.CheckedCaptureBoundaries(capture);
            SelfTestHost.Check(known.Length == 1 && known[0] == 8,
                "Welch source: duplicate and boundary-edge capture gaps produce the correct unique interior split");
            capture.GapsTruncated = true;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: a truncated gap ledger is refused");
            capture.GapsTruncated = false;
            capture.SourceParams = new Dictionary<string, object> { { "gaps_truncated", true } };
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: a boolean truncated flag cannot be hidden by a missing list or legacy parsing");
            capture.SourceParams = new Dictionary<string, object> { { "gaps_total_missing", 9L } };
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: an orphaned positive missing-sample total is refused");
            capture.SourceParams = null; capture.Recovered = true;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: recovered unverified samples are refused");
            capture.Recovered = false;
            capture.Provenance = new AcquisitionProvenance(1, fs, fs, WireFamily.Average, 2, AcquireMode.Sample, 12, 1, 0);
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: an uncompensated averaged stream is barred from PSD metrology");
            capture.Provenance = new AcquisitionProvenance(1, fs, fs / 2, WireFamily.Raw, 1, AcquireMode.Sample, 12, 1, 0);
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: a provenance/sample-rate mismatch is refused");
            capture.Provenance = new AcquisitionProvenance(1, fs, fs, (WireFamily)999, 1, AcquireMode.Sample, 12, 1, 0);
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: an unknown provenance enum is not silently classified as RAW");
            capture.Provenance = null; capture.GapsTotalMissing = 5;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(capture); },
                "Welch source: a gap total inconsistent with its ledger is refused");

            capture.GapsTotalMissing = 6;
            capture.Samples[0] = 3;
            capture.Interrupted = true; // In-memory data has not passed through a file checksum loader.
            WelchPsdCaptureSnapshot snapshot = WelchPsdCaptureSnapshot.FromCapture(capture, 16, "=formula,name.enfcap");
            capture.Samples[0] = 99; capture.SampleRateHz = 9999; capture.Gaps = new CaptureGap[0];
            SelfTestHost.Check(snapshot.Samples.Length == 16 && snapshot.Samples[0] == 3
                && snapshot.SampleRateHz == fs && snapshot.Boundaries.Length == 1 && snapshot.Boundaries[0] == 8
                && snapshot.LedgerEntries == 4 && snapshot.TotalReportedMissing == 6 && snapshot.Interrupted
                && snapshot.ProvenanceNote.Contains("assumed"),
                "Welch snapshot: a bounded prefix owns its samples, source rate, ledger and legacy-provenance disclaimer");
            snapshot.Samples[0] = 0;
            WelchPsdResult zeroResult = WelchPsd.Analyze(snapshot.Samples, fs, 8, 0, WindowKind.Rect,
                null, 0, 16, snapshot.Boundaries, false, CancellationToken.None);
            var csv = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            WelchPsdCsv.Write(csv, zeroResult, snapshot);
            string text = csv.ToString();
            SelfTestHost.Check(text.Contains("# source,\"'=formula,name.enfcap\"")
                && text.Contains("# known_boundaries_inside_gate,\"1\"")
                && text.Contains("# seam_indices_retained_prefix,\"8\"")
                && text.Contains("# interrupted,\"yes, stored prefix only\"") && !text.Contains("checksum-verified")
                && text.Contains("frequency_hz,psd_input_unit_squared_per_hz")
                && text.Contains("0,0") && text.Contains("# units,\"input-unit squared per Hz"),
                "Welch CSV: escaped metadata, retained-grid seam count, generic units and unfloored zero bins");
            WelchPsdResult kaiser = WelchPsd.Analyze(snapshot.Samples, fs, 8, 0, WindowKind.Kaiser,
                new WindowParams { KaiserBeta = 4.2 }, 0, 16, snapshot.Boundaries, false, CancellationToken.None);
            var paramCsv = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            WelchPsdCsv.Write(paramCsv, kaiser, snapshot);
            SelfTestHost.Check(kaiser.WindowParameter.HasValue && kaiser.WindowParameter.Value == 4.2
                && paramCsv.ToString().Contains("# window_parameter,\"4.2\""),
                "Welch CSV: parametric window settings are captured with the result");

            string path = Path.Combine(Path.GetTempPath(), "enf-welch-" + Guid.NewGuid().ToString("N") + ".enfcap");
            try
            {
                var fileCapture = new CaptureData
                {
                    Samples = new double[64], SampleRateHz = fs, SourceType = "self-test",
                    Provenance = new AcquisitionProvenance(1, fs, fs, WireFamily.Raw, 1, AcquireMode.Sample, 12, 1, 0),
                    SourceParams = new Dictionary<string, object>
                    {
                        { "gaps", new object[] { new object[] { 32L, 4L } } },
                        { "gaps_total_missing", 4L }
                    }
                };
                CaptureFile.Save(path, fileCapture);
                CaptureData loaded = CaptureFile.Load(path);
                WelchPsdCaptureSnapshot fileSnapshot = WelchPsdCaptureSnapshot.FromCapture(loaded, 64, "test.enfcap");
                WelchPsdResult fileResult = WelchPsd.Analyze(fileSnapshot.Samples, fs, 16, 8, WindowKind.Hann,
                    null, 0, 64, fileSnapshot.Boundaries, false, CancellationToken.None);
                SelfTestHost.Check(fileSnapshot.Boundaries.Length == 1 && fileSnapshot.Boundaries[0] == 32
                    && fileSnapshot.ProvenanceNote.Contains("recorded") && fileResult.Averages == 6,
                    "Welch file: checksum-verified .enfcap provenance and reported seam reach the analysis");
                fileCapture.SourceParams["gaps_truncated"] = true;
                CaptureFile.Save(path, fileCapture);
                CaptureData booleanFlag = CaptureFile.Load(path);
                SelfTestHost.Check(booleanFlag.GapsTruncated
                    && SelfTestHost.Throws<ArgumentException>(delegate { WelchPsdCaptureSnapshot.FromCapture(booleanFlag, 64, "test.enfcap"); }),
                    "Welch file: the loader retains a boolean truncation flag and metrology refuses the incomplete ledger");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            }
        }
    }
}
