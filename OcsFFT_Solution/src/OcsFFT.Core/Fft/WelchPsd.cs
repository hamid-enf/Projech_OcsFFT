// =====================================================================
// ENF OcsFFT — Core / Fft / WelchPsd.cs
// ---------------------------------------------------------------------
// One-sided, density-normalized Welch periodograms. A frame never spans
// a supplied discontinuity; each retained run starts its own hop grid.
// The selected gate is a half-open range of RETAINED sample indices,
// not an assertion about wall-clock time lost at a seam.
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>One Welch measurement. Density is in input-units squared
    /// per Hz (V²/Hz only when the input is in volts). The arrays belong
    /// to this result; a caller may retain them independently of the input.</summary>
    public sealed class WelchPsdResult
    {
        public double[] FrequenciesHz { get; internal set; }
        public double[] Density { get; internal set; }
        public double SampleRateHz { get; internal set; }
        public int FrameLength { get; internal set; }
        public int OverlapSamples { get; internal set; }
        public int HopSamples { get; internal set; }
        public int GateStartIndex { get; internal set; }
        public int GateEndExclusive { get; internal set; }
        public int Averages { get; internal set; }
        public int RunsUsed { get; internal set; }
        public int RunsTooShort { get; internal set; }
        public int UnusedSamples { get; internal set; }
        public int BoundariesInsideGate { get; internal set; }
        public WindowKind Window { get; internal set; }
        /// <summary>Kaiser beta or Gaussian sigma; null for non-parametric windows.</summary>
        public double? WindowParameter { get; internal set; }
        public bool MeanRemovedPerFrame { get; internal set; }
        public double WindowEnergy { get; internal set; }
        public double EquivalentNoiseBandwidthHz { get; internal set; }
        public double BinWidthHz { get { return SampleRateHz / FrameLength; } }
    }

    public static class WelchPsd
    {
        // Bound the FFT working set. The input may be much longer; it is
        // streamed through these reusable frame buffers without per-frame GC.
        public const int MaxFrameLength = 1048576;

        /// <summary>Analyze the entire input as one retained run. The caller
        /// guarantees that samples and any window parameters remain unchanged
        /// during this call. No detrending or mean removal is implicit.</summary>
        public static WelchPsdResult Analyze(double[] samples, double sampleRateHz,
            int frameLength, int overlapSamples, WindowKind window, bool removeMeanPerFrame)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            return Analyze(samples, sampleRateHz, frameLength, overlapSamples, window,
                null, 0, samples.Length, null, removeMeanPerFrame, CancellationToken.None);
        }

        /// <summary>Analyze [gateStartIndex, gateEndExclusive) on the retained
        /// grid. segmentStarts, when present, is a strictly increasing list of
        /// post-gap indices in [1, samples.Length). Windows restart at each
        /// boundary and never include values from both sides. Incomplete tails
        /// are discarded and counted. Unknown or unreported gaps cannot be
        /// inferred here. Cancellation is checked between complete frames.</summary>
        public static WelchPsdResult Analyze(double[] samples, double sampleRateHz,
            int frameLength, int overlapSamples, WindowKind window, WindowParams windowParams,
            int gateStartIndex, int gateEndExclusive, int[] segmentStarts,
            bool removeMeanPerFrame, CancellationToken cancellationToken)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (frameLength < 2 || frameLength > MaxFrameLength || !FftEngine.IsPowerOfTwo(frameLength))
                throw new ArgumentOutOfRangeException("frameLength", "Frame length must be a power of two from 2 through " + MaxFrameLength + ".");
            if (overlapSamples < 0 || overlapSamples >= frameLength)
                throw new ArgumentOutOfRangeException("overlapSamples", "Overlap must be in [0, frame length).");
            if (gateStartIndex < 0 || gateEndExclusive > samples.Length || gateEndExclusive <= gateStartIndex)
                throw new ArgumentOutOfRangeException("gateStartIndex", "The nonempty gate must lie inside the retained samples.");
            if (!Enum.IsDefined(typeof(WindowKind), window))
                throw new ArgumentOutOfRangeException("window");
            ValidateWindowParameters(window, windowParams);
            string segmentError = CaptureSegments.Validate(segmentStarts, samples.Length);
            if (segmentError != null) throw new ArgumentException(segmentError, "segmentStarts");
            cancellationToken.ThrowIfCancellationRequested();

            int hop = frameLength - overlapSamples;
            int boundaryCount = segmentStarts == null ? 0 : segmentStarts.Length;
            long frameTotal = 0;
            int runsUsed = 0, runsTooShort = 0, unused = 0, boundariesInside = 0;
            for (int i = 0; i < boundaryCount; i++)
                if (segmentStarts[i] > gateStartIndex && segmentStarts[i] < gateEndExclusive) boundariesInside++;
            for (int run = 0; run <= boundaryCount; run++)
            {
                int start = Math.Max(gateStartIndex, run == 0 ? 0 : segmentStarts[run - 1]);
                int end = Math.Min(gateEndExclusive, run == boundaryCount ? samples.Length : segmentStarts[run]);
                if (end <= start) continue;
                int length = end - start;
                if (length < frameLength)
                {
                    runsTooShort++;
                    unused += length;
                    continue;
                }
                int count = 1 + (length - frameLength) / hop;
                frameTotal += count;
                runsUsed++;
                int coveredEnd = start + (count - 1) * hop + frameLength;
                unused += end - coveredEnd;
            }
            if (frameTotal == 0)
                throw new ArgumentException("No complete frame fits inside a continuous run of the selected gate.", "frameLength");
            if (frameTotal > int.MaxValue) throw new ArgumentException("Too many frames in the selected gate.");

            double[] weights = WindowFunctions.Generate(window, frameLength, windowParams);
            double energy = 0.0, sum = 0.0;
            for (int i = 0; i < weights.Length; i++)
            {
                double w = weights[i];
                if (double.IsNaN(w) || double.IsInfinity(w))
                    throw new ArgumentException("The selected window contains a non-finite coefficient.", "windowParams");
                energy += w * w;
                sum += w;
            }
            double denominator = sampleRateHz * energy;
            if (!(energy > 0.0) || !IsFinite(energy) || !IsFinite(sum) || sum == 0.0
                || !(denominator > 0.0) || !IsFinite(denominator))
                throw new ArgumentException("Window or sample-rate normalization is not finite.");
            double factor = (1.0 / denominator) / frameTotal;
            if (!(factor > 0.0) || !IsFinite(factor))
                throw new ArgumentException("The PSD normalization is outside the supported numeric range.");
            double enbw = (sampleRateHz / frameLength) * (frameLength * energy / sum / sum);
            if (!(enbw > 0.0) || !IsFinite(enbw))
                throw new ArgumentException("The window noise bandwidth is outside the supported numeric range.");

            int bins = frameLength / 2 + 1;
            var density = new double[bins];
            var compensation = new double[bins];
            var frame = new double[frameLength];
            var re = new double[bins];
            var im = new double[bins];
            var zr = new double[frameLength / 2];
            var zi = new double[frameLength / 2];
            int processed = 0;
            for (int run = 0; run <= boundaryCount; run++)
            {
                int start = Math.Max(gateStartIndex, run == 0 ? 0 : segmentStarts[run - 1]);
                int end = Math.Min(gateEndExclusive, run == boundaryCount ? samples.Length : segmentStarts[run]);
                if (end - start < frameLength) continue;
                for (int pos = start; pos <= end - frameLength; pos += hop)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double mean = 0.0;
                    for (int i = 0; i < frameLength; i++)
                    {
                        double value = samples[pos + i];
                        if (!IsFinite(value))
                            throw new ArgumentException("A processed frame contains a non-finite sample at index " + (pos + i) + ".", "samples");
                        if (removeMeanPerFrame) mean += value / frameLength;
                    }
                    if (!IsFinite(mean)) throw new ArgumentException("Frame mean is outside the supported numeric range.", "samples");
                    for (int i = 0; i < frameLength; i++)
                    {
                        double value = (samples[pos + i] - mean) * weights[i];
                        if (!IsFinite(value)) throw new ArgumentException("A windowed sample is outside the supported numeric range.", "samples");
                        frame[i] = value;
                    }
                    FftEngine.RealForward(frame, re, im, zr, zi);
                    for (int k = 0; k < bins; k++)
                    {
                        double power = re[k] * re[k] + im[k] * im[k];
                        if (!IsFinite(power)) throw new ArgumentException("FFT power is outside the supported numeric range.", "samples");
                        // DC and Nyquist have no distinct negative-frequency
                        // partner. Only the interior positive bins double.
                        double term = power * factor * (k == 0 || k == bins - 1 ? 1.0 : 2.0);
                        if (!IsFinite(term)) throw new ArgumentException("PSD is outside the supported numeric range.", "samples");
                        double corrected = term - compensation[k];
                        double next = density[k] + corrected;
                        compensation[k] = (next - density[k]) - corrected;
                        if (!IsFinite(next)) throw new ArgumentException("Averaged PSD is outside the supported numeric range.", "samples");
                        density[k] = next;
                    }
                    processed++;
                    // Avoid integer overflow in the next loop increment.
                    if (pos > end - frameLength - hop) break;
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (processed != frameTotal) throw new InvalidOperationException("Welch frame accounting did not match the selected runs.");
            double binHz = sampleRateHz / frameLength;
            if (!(binHz > 0.0) || !IsFinite(binHz)) throw new ArgumentException("The FFT bin width is not representable.", "sampleRateHz");
            var frequencies = new double[bins];
            for (int k = 0; k < bins; k++) frequencies[k] = k * binHz;
            return new WelchPsdResult
            {
                FrequenciesHz = frequencies,
                Density = density,
                SampleRateHz = sampleRateHz,
                FrameLength = frameLength,
                OverlapSamples = overlapSamples,
                HopSamples = hop,
                GateStartIndex = gateStartIndex,
                GateEndExclusive = gateEndExclusive,
                Averages = processed,
                RunsUsed = runsUsed,
                RunsTooShort = runsTooShort,
                UnusedSamples = unused,
                BoundariesInsideGate = boundariesInside,
                Window = window,
                WindowParameter = window == WindowKind.Kaiser
                    ? (double?)(windowParams == null ? 8.6 : windowParams.KaiserBeta)
                    : window == WindowKind.Gaussian
                        ? (double?)(windowParams == null ? 0.5 : windowParams.GaussianSigma)
                        : null,
                MeanRemovedPerFrame = removeMeanPerFrame,
                WindowEnergy = energy,
                EquivalentNoiseBandwidthHz = enbw
            };
        }

        /// <summary>Validate a loaded analog capture for PSD metrology and
        /// return its known interior discontinuity indices. Duplicate gaps at
        /// one index are one boundary; gaps before the first or after the last
        /// retained sample need no split. A truncated ledger or recovered,
        /// checksum-unverified data is refused. Legacy files with absent
        /// provenance are assumed raw, not proven raw; callers must say so.</summary>
        public static int[] CheckedCaptureBoundaries(CaptureData capture)
        {
            return CheckedCaptureBoundaries(capture, CancellationToken.None);
        }

        // Checks at bounded entry intervals; copying a list/array and arbitrary
        // caller-provided collection code cannot be interrupted mid-operation.
        public static int[] CheckedCaptureBoundaries(CaptureData capture, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (capture == null) throw new ArgumentNullException("capture");
            if (capture.Samples == null) throw new ArgumentNullException("capture.Samples");
            NumericGuard.PositiveFinite(capture.SampleRateHz, "capture.SampleRateHz");
            if (capture.Recovered) throw new ArgumentException("The recovered capture payload was not checksum-verified.", "capture");
            if (capture.GapsTruncated) throw new ArgumentException("The gap ledger is truncated; complete frame continuity cannot be established.", "capture");
            ValidateRawGapLedger(capture, cancellationToken);
            if (capture.Provenance != null)
            {
                AcquisitionProvenance provenance = capture.Provenance;
                if (!Enum.IsDefined(typeof(WireFamily), provenance.Transfer)
                    || !Enum.IsDefined(typeof(AcquireMode), provenance.AcquireMode))
                    throw new ArgumentException("The recorded provenance contains an unknown transfer or acquisition mode.", "capture");
                if (!IsFinite(provenance.EffectiveSampleRateHz)
                    || provenance.EffectiveSampleRateHz != capture.SampleRateHz)
                    throw new ArgumentException("The recorded provenance rate does not match the capture sample rate.", "capture");
                SpectrumEligibilityVerdict eligibility = SpectrumEligibility.Evaluate(provenance);
                if (!eligibility.MetrologyAllowed)
                    throw new ArgumentException("PSD metrology is barred for " + eligibility.RepresentationName + ": " + eligibility.Reason, "capture");
            }
            var boundaries = new List<int>();
            CaptureGap[] gaps = capture.Gaps ?? new CaptureGap[0];
            long previous = -1, total = 0;
            for (int i = 0; i < gaps.Length; i++)
            {
                if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
                CaptureGap gap = gaps[i];
                if (gap == null || gap.Index < previous || gap.Index < 0 || gap.Index > capture.Samples.Length || gap.Missing <= 0)
                    throw new ArgumentException("The capture gap ledger is invalid.", "capture");
                if (gap.Missing > long.MaxValue - total) throw new ArgumentException("The capture gap total overflows.", "capture");
                total += gap.Missing;
                if (gap.Index > 0 && gap.Index < capture.Samples.Length && gap.Index != previous)
                    boundaries.Add((int)gap.Index);
                previous = gap.Index;
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (total != capture.GapsTotalMissing)
                throw new ArgumentException("The capture gap total does not match its ledger.", "capture");
            return boundaries.ToArray();
        }

        /// <summary>Convert a voltage PSD (V²/Hz) to dBm/Hz for an explicit
        /// positive resistive load. Zero maps to negative infinity; it is not
        /// a finite measurement floor. This is not valid for non-voltage input.</summary>
        public static double VoltsSquaredPerHzToDbmPerHz(double density, double resistanceOhms)
        {
            if (!IsFinite(density) || density < 0.0) throw new ArgumentOutOfRangeException("density");
            NumericGuard.PositiveFinite(resistanceOhms, "resistanceOhms");
            if (density == 0.0) return double.NegativeInfinity;
            return 10.0 * (Math.Log10(density) - Math.Log10(resistanceOhms) + 3.0);
        }

        // Public CaptureData can also come from an in-memory bridge rather
        // than Load. A raw ledger and typed fields must describe the SAME
        // capture; a bridge that retained only the raw metadata must not
        // turn a known seam into a continuous PSD frame.
        private static void ValidateRawGapLedger(CaptureData capture, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Dictionary<string, object> source = capture.SourceParams;
            if (source == null || (!source.ContainsKey("gaps") && !source.ContainsKey("gaps_total_missing")
                && !source.ContainsKey("gaps_truncated"))) return;
            long total;
            bool truncated;
            CaptureGap[] raw;
            try { raw = CaptureFile.ParseGaps(source, capture.Samples.Length, out total, out truncated, cancellationToken); }
            catch (InvalidDataException ex)
            {
                throw new ArgumentException("The raw capture gap metadata is invalid: " + ex.Message, "capture", ex);
            }
            if (truncated) throw new ArgumentException("The raw capture gap ledger is truncated.", "capture");
            CaptureGap[] typed = capture.Gaps ?? new CaptureGap[0];
            bool same = total == capture.GapsTotalMissing && raw.Length == typed.Length;
            for (int i = 0; same && i < raw.Length; i++)
            {
                if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
                same = typed[i] != null && raw[i].Index == typed[i].Index && raw[i].Missing == typed[i].Missing;
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!same) throw new ArgumentException("The raw and typed capture gap ledgers disagree.", "capture");
        }

        private static void ValidateWindowParameters(WindowKind window, WindowParams parameters)
        {
            if (parameters == null) return;
            if (window == WindowKind.Kaiser && (!IsFinite(parameters.KaiserBeta)
                || parameters.KaiserBeta < 0.0 || parameters.KaiserBeta > 30.0))
                throw new ArgumentOutOfRangeException("windowParams", "Kaiser beta must be finite and in [0, 30].");
            if (window == WindowKind.Gaussian && (!IsFinite(parameters.GaussianSigma)
                || parameters.GaussianSigma < 0.01 || parameters.GaussianSigma > 1.0))
                throw new ArgumentOutOfRangeException("windowParams", "Gaussian sigma must be finite and in [0.01, 1].");
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
