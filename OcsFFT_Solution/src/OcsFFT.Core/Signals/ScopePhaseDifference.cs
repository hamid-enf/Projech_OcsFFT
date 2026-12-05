using System;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Bounded two-channel, common-frequency sine fit for the scope's quick phase badge.
    /// Uses the IEEE 1057 sine-fit model (DC + cosine + sine) at a jointly refined
    /// frequency. This is NOT an IEEE certification or the Measurement Suite engine.
    /// The input must be simultaneous, equally spaced samples on ONE grid; a NaN
    /// seam splits the record. No interpolation, resampling or FFT-bin phase.
    /// </summary>
    public static class ScopePhaseDifference
    {
        public sealed class Result
        {
            public bool Valid;
            public double Degrees; // phase(first) - phase(second), wrapped [-180,180]
            public double FrequencyHz;
            public string Reason;
            public bool IsDynamic; // false = approximately constant within this window
            /// <summary>How far the relative phase rotates ACROSS THE WHOLE
            /// window, in degrees (unsigned). Always reported, valid or not:
            /// it is the evidence behind the steady/dynamic verdict. A caller
            /// that sees a large drift must not present the angle as a
            /// standing phase, even when the value itself is refused.
            ///
            /// ONE DEFINITION, deliberately: the rotation over the full
            /// (n-1)/fs span. Estimate() measures drift between the window's
            /// two HALVES -- that is what its 20-degree refusal rule has always
            /// used, and changing the rule was not the point -- so it publishes
            /// twice the quantity it tested. Reporting the half-window number
            /// from one entry point and the full-window number from the other
            /// would put two meanings in one field, which is exactly the kind
            /// of quiet inconsistency this file exists to avoid.</summary>
            public double PhaseDriftDegrees;
            public double FirstFrequencyHz, SecondFrequencyHz;
            public double WindowSeconds; // paired, clean span; dynamic phase is at its midpoint
            internal double FitQuality; // rank alternate frequency hints; not a metrology uncertainty
        }

        /// <summary>Bound the UI snapshot for the phase worker. At high
        /// tone frequencies a fixed 65k-sample window repeats millions of
        /// trig operations on every tick and allocates two large arrays;
        /// 64 cycles suffice for the qualified fit. Keep a 4096-sample
        /// floor and the full window when no credible hint exists. The
        /// worker still verifies the tone; the hint is NOT a result.</summary>
        public static int SnapshotSamples(double fs, double f1, double f2, int maxSamples)
        {
            if (maxSamples < 2) throw new ArgumentOutOfRangeException("maxSamples");
            // With only ONE counter (or conflicting counters), keep the
            // full range: FFT may need to discover a lower actual tone.
            if (!(fs > 0) || double.IsInfinity(fs) || double.IsNaN(fs)
                || !(f1 > 0 && f1 < fs / 8) || !(f2 > 0 && f2 < fs / 8)
                || double.IsInfinity(f1) || double.IsInfinity(f2)
                || Math.Abs(f1 - f2) > 0.10 * Math.Max(f1, f2)) return maxSamples;
            double needed = Math.Ceiling(64.0 * fs / Math.Min(f1, f2));
            return (int)Math.Min(maxSamples, Math.Max(Math.Min(4096, maxSamples), needed));
        }

        private struct Fit
        {
            public bool Ok;
            public double Score;
            public double Phase1, Phase2;
            public double Quality1, Quality2;
        }

        public static Result Estimate(double[] first, double[] second, double fs, double hintHz)
        {
            return Estimate(first, second, fs, hintHz, double.NaN);
        }

        /// <summary>Two frequency counters are only search HINTS, never a
        /// proof that the waveforms disagree. A noisy edge counter can read
        /// double the tone frequency while both sampled waves have the same
        /// fundamental. Fit the same paired data around each independent
        /// hint; accept only a verified common, coherent tone.</summary>
        public static Result Estimate(double[] first, double[] second, double fs,
            double firstHintHz, double secondHintHz)
        {
            if (first == null || second == null || first.Length != second.Length)
                return new Result { Reason = "need two coherent sine-like channels" };
            return Estimate(first, second, first.Length, fs, firstHintHz, secondHintHz);
        }

        public static Result Estimate(double[] first, double[] second, int sampleCount, double fs,
            double firstHintHz, double secondHintHz)
        {
            var invalid = new Result { Reason = "need two coherent sine-like channels" };
            if (first == null || second == null || sampleCount < 32
                || first.Length < sampleCount || second.Length < sampleCount
                || !(fs > 0) || !Finite(fs)) return invalid;
            int end = sampleCount, start = end;
            // The freshest COMPLETE contiguous paired run; do not stitch a
            // period across a lost sample or across different capture epochs.
            while (start > 0 && Finite(first[start - 1]) && Finite(second[start - 1])) start--;
            int n = end - start;
            if (n < 32)
            { invalid.Reason = "need a longer gap-free paired run"; return invalid; }
            bool haveFirst = ValidHint(firstHintHz, fs);
            bool haveSecond = ValidHint(secondHintHz, fs);
            if (!haveFirst && !haveSecond)
            { invalid.Reason = "waiting for a usable frequency hint"; return invalid; }

            // Close counters can share a seed; disagreeing counters each
            // get a fair, bounded search. Never average 50 and 100 Hz to
            // 75 Hz, then call a failed 75 Hz fit "channel disagreement".
            if (haveFirst && haveSecond && Math.Abs(firstHintHz - secondHintHz)
                <= 0.10 * Math.Max(firstHintHz, secondHintHz))
                return EstimateNear(first, second, fs, start, n,
                    0.5 * (firstHintHz + secondHintHz));
            Result a = haveFirst ? EstimateNear(first, second, fs, start, n, firstHintHz) : invalid;
            Result b = haveSecond ? EstimateNear(first, second, fs, start, n, secondHintHz) : invalid;
            if (!haveFirst) return b;
            if (!haveSecond) return a;
            if (a.Valid && b.Valid) return a.FitQuality >= b.FitQuality ? a : b;
            if (a.Valid) return a;
            if (b.Valid) return b;
            invalid.Reason = a.Reason == b.Reason ? a.Reason
                : "no verified common tone in the paired samples";
            return invalid;
        }

        private static bool ValidHint(double f, double fs)
        { return Finite(f) && f > 0 && f < fs / 8.0; }

        private static Result EstimateNear(double[] first, double[] second, double fs,
            int start, int n, double hintHz)
        {
            var invalid = new Result { Reason = "need two coherent sine-like channels" };
            if (n / fs * hintHz < 2.5)
            { invalid.Reason = "need 2.5 clean cycles and 8 samples/cycle"; return invalid; }
            double minHz = fs / n * 2.5;
            double maxHz = fs / 8.0;
            double half = Math.Max(hintHz * 0.06, fs / n * 0.30);
            double low = Math.Max(minHz, hintHz - half);
            double high = Math.Min(maxHz, hintHz + half);
            if (!(high > low)) return invalid;
            Fit best = new Fit(); double bestHz = 0;
            double minCoarseCyclesHz = Math.Max(1.0, low);
            int minCoarseSamples = Math.Min(n, Math.Max(32, (int)Math.Ceiling(3.0 * fs / minCoarseCyclesHz)));
            // Joint one-dimensional refinement of a linear 3-parameter fit.
            // When the search span spans many FFT bins (high n), adaptively
            // widen the main lobe on a trailing sub-window in early passes so
            // grid steps never jump over the narrow sinc peak, then refine
            // on the full window plus parabolic interpolation.
            for (int pass = 0; pass < 6; pass++)
            {
                int divisions = pass == 0 ? 12 : 8;
                double step = (high - low) / divisions;
                int evalN = n;
                if (pass < 5 && step > 0.0)
                {
                    int targetN = (int)Math.Floor(0.75 * fs / step);
                    if (targetN < n) evalN = Math.Max(minCoarseSamples, targetN);
                }
                int evalStart = start + (n - evalN);
                Fit passBest = new Fit();
                double passBestHz = 0;
                for (int j = 0; j <= divisions; j++)
                {
                    double f = low + j * step;
                    Fit fit = Evaluate(first, second, evalStart, evalN, fs, f);
                    if (fit.Ok && (!passBest.Ok || fit.Score > passBest.Score))
                    { passBest = fit; passBestHz = f; }
                }
                if (!passBest.Ok) return invalid;
                best = passBest;
                bestHz = passBestHz;
                if (evalN == n && step <= fs / n * 0.35)
                {
                    double fL = Math.Max(minHz, bestHz - step);
                    double fR = Math.Min(maxHz, bestHz + step);
                    if (fR > bestHz && bestHz > fL)
                    {
                        Fit leftFit = Evaluate(first, second, start, n, fs, fL);
                        Fit rightFit = Evaluate(first, second, start, n, fs, fR);
                        if (leftFit.Ok && rightFit.Ok)
                        {
                            double y0 = leftFit.Score, y1 = best.Score, y2 = rightFit.Score;
                            double denom = y0 - 2.0 * y1 + y2;
                            if (denom < -1e-12)
                            {
                                double delta = 0.5 * (y0 - y2) / denom;
                                if (delta > -0.5 && delta < 0.5)
                                {
                                    double candHz = bestHz + delta * step;
                                    if (candHz >= low && candHz <= high)
                                    {
                                        Fit candFit = Evaluate(first, second, start, n, fs, candHz);
                                        if (candFit.Ok && candFit.Score > best.Score)
                                        { best = candFit; bestHz = candHz; }
                                    }
                                }
                            }
                        }
                    }
                    break;
                }
                low = Math.Max(minHz, bestHz - step * 1.25);
                high = Math.Min(maxHz, bestHz + step * 1.25);
            }
            bool periodicPair = (best.Quality1 >= 0.75 && best.Quality2 >= 0.75)
                || (best.Quality1 >= 0.25 && best.Quality2 >= 0.25
                    && IsPeriodicHarmonicPair(first, second, start, n, fs, bestHz,
                        best.Quality1, best.Quality2));
            if (!periodicPair)
            { invalid.Reason = "no coherent shared tone (check signal, rate or window)"; return invalid; }
            // Equal-frequency tones have ONE relative phase across the
            // window. If the relative phase rotates between its two halves,
            // a single static angle would be misleading even if a short
            // joint fit happens to meet the residual threshold. These
            // halves are independent real samples, not interpolated edges.
            int mid = n / 2;
            Fit early = Evaluate(first, second, start, mid, fs, bestHz);
            Fit late = Evaluate(first, second, start + mid, n - mid, fs, bestHz);
            double minHalfQ1 = best.Quality1 >= 0.75 ? 0.65 : Math.Max(0.18, 0.70 * best.Quality1);
            double minHalfQ2 = best.Quality2 >= 0.75 ? 0.65 : Math.Max(0.18, 0.70 * best.Quality2);
            if (!early.Ok || !late.Ok
                || early.Quality1 < minHalfQ1 || early.Quality2 < minHalfQ2
                || late.Quality1 < minHalfQ1 || late.Quality2 < minHalfQ2)
            { invalid.Reason = "tone not stable across the window"; return invalid; }
            double drift = Math.Atan2(
                Math.Sin((late.Phase1 - late.Phase2) - (early.Phase1 - early.Phase2)),
                Math.Cos((late.Phase1 - late.Phase2) - (early.Phase1 - early.Phase2)));
            double driftDegrees = Math.Abs(drift) * 180.0 / Math.PI;

            // R697: a phase that rotates >20 degrees across the window is NOT
            // a standing phase, and saying so was already this function's job.
            // What it did not do is SAY IT IN THE TYPE: it returned an invalid
            // result whose IsDynamic stayed false, so a caller could not tell
            // "this angle is meaningless" from "there is no phase to report".
            // The quick-phase badge then kept smoothing the PREVIOUS angle --
            // the one thing a moving phase must never be shown as. A refusal
            // that does not name its reason is half a refusal.
            //
            // Carrying IsDynamic on the refusal is not a claim that the two
            // frequencies differ (this window cannot resolve that); it is a
            // claim that no constant angle explains this record, which is
            // exactly what the drift measurement just showed.
            // The 20-degree rule stays on the HALF-window measurement: across
            // two halves, 20 degrees of local rotation already means no single
            // angle describes the record. The REPORTED figure is the equivalent
            // full-window rotation, so both entry points speak one language.
            double fullWindowDriftDegrees = driftDegrees * 2.0;
            if (driftDegrees > 20.0)
            {
                return new Result
                {
                    Valid = false,
                    IsDynamic = true,
                    PhaseDriftDegrees = fullWindowDriftDegrees,
                    Reason = "relative phase changes across the window (check frequencies)"
                };
            }
            double angle = Math.Atan2(Math.Sin(best.Phase1 - best.Phase2),
                                      Math.Cos(best.Phase1 - best.Phase2));
            return new Result { Valid = true, Degrees = angle * 180.0 / Math.PI,
                FrequencyHz = bestHz, FitQuality = best.Score, Reason = "",
                PhaseDriftDegrees = fullWindowDriftDegrees };
        }

        private struct Tone
        {
            public bool Ok;
            public double FrequencyHz, PhaseAtStart, Quality;
        }

        /// <summary>Automatic qualified reading. Constant-phase where the
        /// same-frequency model explains the paired record; otherwise fit
        /// EACH narrowband tone at its own frequency and report the signed
        /// phase difference at the midpoint of this very window, plus df.
        /// No Hilbert transform of broadband/partial records and no
        /// extrapolation to wall-clock "now" from an older acquisition.</summary>
        public static Result EstimateAuto(double[] first, double[] second, double fs,
            double firstHintHz, double secondHintHz)
        {
            if (first == null || second == null || first.Length != second.Length)
                return new Result { Reason = "need two coherent sine-like channels" };
            return EstimateAuto(first, second, first.Length, fs, firstHintHz, secondHintHz);
        }

        public static Result EstimateAuto(double[] first, double[] second, int sampleCount, double fs,
            double firstHintHz, double secondHintHz)
        {
            Result locked = Estimate(first, second, sampleCount, fs, firstHintHz, secondHintHz);
            if (first == null || second == null || sampleCount < 32
                || first.Length < sampleCount || second.Length < sampleCount
                || !(fs > 0) || !Finite(fs)) return locked;
            int end = sampleCount, start = end;
            while (start > 0 && Finite(first[start - 1]) && Finite(second[start - 1])) start--;
            int n = end - start;
            if (n < 32) return locked;
            // A verified shared fit is normally enough. Only test an
            // alternative if the two counters suggest distinguishable
            // frequencies OR the common model already refused the data.
            bool hintsApart = ValidHint(firstHintHz, fs) && ValidHint(secondHintHz, fs)
                && Math.Abs(firstHintHz - secondHintHz) * n / fs > 0.08;
            // R697: `locked` already carries PhaseDriftDegrees and, when the
            // drift was too large, IsDynamic = true with Valid = false. That
            // flag is the ONLY way the badge learns to stop smoothing, so it
            // must survive the give-up paths below.
            //
            // It must NOT short-circuit the search. I first wrote
            //     if (locked.IsDynamic) return locked;
            // here, meaning "a named moving phase outranks a re-fit on hints
            // alone". It reads that way and it is wrong: Estimate() refuses on
            // drift whenever the phase rotates more than 20 degrees between the
            // window's halves, which is exactly the regime this method exists
            // to re-fit as TWO tones. The line returned the refusal before
            // BestTone ran, so every resolvable beat -- the 5% mismatch case,
            // the 6 Hz case -- came back as Valid=false, df=0. Five assertions
            // said so, two of them written before this round. A named refusal
            // is evidence, not a verdict: it says the COMMON-frequency model
            // failed, not that the record has no answer.
            if (locked.Valid && !hintsApart) return locked;

            Tone a = BestTone(first, start, n, fs, firstHintHz, secondHintHz);
            Tone b = BestTone(second, start, n, fs, secondHintHz, firstHintHz);
            if (!a.Ok || !b.Ok)
            {
                // Here the search really has failed, so a named finding is the
                // best remaining answer. Replacing "relative phase changes
                // across the window" with "no two narrowband tones" would erase
                // the measurement that made the caller stop smoothing.
                if (locked.IsDynamic) return locked;
                return locked.Valid ? locked : new Result {
                    Reason = "no two reliable narrowband tones in the same clean window" };
            }
            double span = n / fs;
            double cycleDrift = Math.Abs(a.FrequencyHz - b.FrequencyHz) * span;
            // A tiny frequency offset below the information in this
            // window cannot be sold as a moving phase or as a precise df.
            // A good common fit wins in this regime; if it failed for some
            // OTHER reason (e.g. a seam/poor quality), don't bypass it.
            if (cycleDrift < 0.08)
            {
                if (locked.Valid) return locked;
                // Edge counters may have no reading at all. The independent
                // Hann-FFT seeds + fitted tones can still support a COMMON
                // fit, but never pretend that two isolated phase estimates
                // themselves prove an exactly shared oscillator.
                Result fromSamples = Estimate(first, second, sampleCount, fs,
                    a.FrequencyHz, b.FrequencyHz);
                if (fromSamples.Valid) return fromSamples;
                // Same rule as above: a named moving phase outranks a generic
                // "not resolvable". If this branch is ever reached with both
                // facts true, the caller still deserves to hear the angle moves.
                return locked.IsDynamic ? locked : new Result {
                    Reason = "frequency offset not resolvable in this window" };
            }
            double atCenter = (n - 1) * 0.5 / fs;
            double phase = (a.PhaseAtStart - b.PhaseAtStart)
                + 2.0 * Math.PI * (a.FrequencyHz - b.FrequencyHz) * atCenter;
            double angle = Math.Atan2(Math.Sin(phase), Math.Cos(phase));
            return new Result { Valid = true, IsDynamic = true,
                Degrees = angle * 180.0 / Math.PI, FrequencyHz = a.FrequencyHz,
                FirstFrequencyHz = a.FrequencyHz, SecondFrequencyHz = b.FrequencyHz,
                WindowSeconds = span, FitQuality = Math.Min(a.Quality, b.Quality),
                PhaseDriftDegrees = cycleDrift * 360.0,
                Reason = "" };
        }

        private static Tone BestTone(double[] data, int start, int n, double fs,
            double firstHint, double alternateHint)
        {
            Tone best = new Tone();
            if (ValidHint(firstHint, fs))
                best = FitToneNear(data, start, n, fs, firstHint);
            if (ValidHint(alternateHint, fs)
                && (!ValidHint(firstHint, fs) || Math.Abs(alternateHint - firstHint)
                    > 0.02 * Math.Max(firstHint, alternateHint)))
            {
                // A harmonic/noise edge counter may have captured 2f.
                // Both candidates are measured against THIS channel's
                // samples; never assume the partner counter is right.
                Tone other = FitToneNear(data, start, n, fs, alternateHint);
                if (other.Ok && (!best.Ok || other.Quality > best.Quality)) best = other;
            }
            if (!best.Ok || best.Quality < 0.75)
            {
                // No trustworthy counter (or counter landed off the primary):
                // derive a SEED from the very same gap-free waveform, not from
                // an unrelated chart/FFT display. The FFT is never the final
                // phase estimator.
                double peak = SpectralHint(data, start, n, fs);
                if (ValidHint(peak, fs))
                {
                    Tone spectralFit = FitToneNear(data, start, n, fs, peak);
                    if (spectralFit.Ok && (!best.Ok || spectralFit.Quality > best.Quality))
                        best = spectralFit;
                    double halfPeak = 0.5 * peak;
                    if (ValidHint(halfPeak, fs) && n * halfPeak / fs >= 2.5)
                    {
                        Tone subFit = FitToneNear(data, start, n, fs, halfPeak);
                        if (subFit.Ok && (!best.Ok || subFit.Quality > best.Quality))
                            best = subFit;
                    }
                }
            }
            return best;
        }

        private sealed class SpectralScratch
        {
            public bool InUse;
            public readonly double[][] Blocks = new double[17][];
            public readonly double[][] Res = new double[17][];
            public readonly double[][] Ims = new double[17][];
            public readonly double[][] Zrs = new double[17][];
            public readonly double[][] Zis = new double[17][];
        }

        [ThreadStatic]
        private static SpectralScratch _spectralScratch;

        private static double SpectralHint(double[] data, int start, int n, double fs)
        {
            int fftN = 64;
            int log2 = 6;
            while (fftN <= n / 2 && fftN < 65536) { fftN *= 2; log2++; }
            if (fftN > n) { fftN /= 2; log2--; }
            if (fftN < 64) return double.NaN;

            SpectralScratch scratch = _spectralScratch;
            bool ownsScratch = false;
            if (scratch == null)
            {
                scratch = new SpectralScratch();
                _spectralScratch = scratch;
            }
            double[] block, re, im, zr, zi;
            if (!scratch.InUse)
            {
                scratch.InUse = true;
                ownsScratch = true;
                block = scratch.Blocks[log2] ?? (scratch.Blocks[log2] = new double[fftN]);
                re = scratch.Res[log2] ?? (scratch.Res[log2] = new double[fftN / 2 + 1]);
                im = scratch.Ims[log2] ?? (scratch.Ims[log2] = new double[fftN / 2 + 1]);
                zr = scratch.Zrs[log2] ?? (scratch.Zrs[log2] = new double[fftN / 2]);
                zi = scratch.Zis[log2] ?? (scratch.Zis[log2] = new double[fftN / 2]);
            }
            else
            {
                block = new double[fftN];
                re = new double[fftN / 2 + 1];
                im = new double[fftN / 2 + 1];
                zr = new double[fftN / 2];
                zi = new double[fftN / 2];
            }

            try
            {
                double mean = 0;
                int offset = start + n - fftN;
                for (int i = 0; i < fftN; i++) mean += data[offset + i];
                mean /= fftN;
                double wh = 2.0 * Math.PI / (fftN - 1);
                double cw = Math.Cos(wh), sw = Math.Sin(wh), c = 1.0, s = 0.0;
                for (int i = 0; i < fftN; i++)
                {
                    block[i] = (data[offset + i] - mean) * (0.5 - 0.5 * c);
                    double nextC = c * cw - s * sw;
                    s = s * cw + c * sw;
                    c = nextC;
                    if ((i & 1023) == 1023)
                    { double norm = 1.0 / Math.Sqrt(c * c + s * s); c *= norm; s *= norm; }
                }
                FftEngine.RealForward(block, re, im, zr, zi);
                int upper = fftN / 8;
                int peak = -1;
                double largest = 0;
                // Scan k>=2 so ~2.5-cycle tones in the full window remain
                // discoverable when fftN <= n/2; FitToneNear still enforces >=2.5 cycles.
                int minBin = Math.Max(2, (int)Math.Ceiling(2.5 * fftN / n));
                for (int k = minBin; k <= upper; k++)
                {
                    double p = re[k] * re[k] + im[k] * im[k];
                    if (p > largest) { largest = p; peak = k; }
                }
                if (peak < 2 || !(largest > 1e-24)) return double.NaN;
                // Narrow-duty pulses or 2nd-harmonic distortion can peak at 2f;
                // promote peak/2 when it carries substantial genuine subharmonic energy.
                if (peak >= minBin * 2)
                {
                    int halfBin = peak / 2;
                    double pHalf = 0.0;
                    for (int k = Math.Max(minBin, halfBin - 1); k <= Math.Min(upper, halfBin + 1); k++)
                    {
                        double p = re[k] * re[k] + im[k] * im[k];
                        if (p > pHalf) pHalf = p;
                    }
                    if (pHalf > 0.25 * largest)
                    {
                        int bestSub = halfBin;
                        double bestSubP = -1.0;
                        for (int k = Math.Max(minBin, halfBin - 1); k <= Math.Min(upper, halfBin + 1); k++)
                        {
                            double p = re[k] * re[k] + im[k] * im[k];
                            if (p > bestSubP) { bestSubP = p; bestSub = k; }
                        }
                        if (bestSubP > 0.25 * largest) { peak = bestSub; largest = bestSubP; }
                    }
                }
                double left = Math.Log(re[peak - 1] * re[peak - 1]
                    + im[peak - 1] * im[peak - 1] + 1e-30);
                double center = Math.Log(largest + 1e-30);
                double right = Math.Log(re[peak + 1] * re[peak + 1]
                    + im[peak + 1] * im[peak + 1] + 1e-30);
                double curvature = left - 2 * center + right;
                double correction = curvature < -1e-12 ? 0.5 * (left - right) / curvature : 0;
                if (correction < -0.5) correction = -0.5;
                if (correction > 0.5) correction = 0.5;
                return (peak + correction) * fs / fftN;
            }
            finally
            {
                if (ownsScratch) scratch.InUse = false;
            }
        }

        private static Tone FitToneNear(double[] data, int start, int n,
            double fs, double hint)
        {
            Tone bad = new Tone();
            if (n * hint / fs < 2.5) return bad;
            double minHz = fs / n * 2.5;
            double maxHz = fs / 8.0;
            double half = Math.Max(hint * 0.06, fs / n * 0.30);
            double low = Math.Max(minHz, hint - half);
            double high = Math.Min(maxHz, hint + half);
            if (!(high > low)) return bad;
            Tone best = bad;
            int minCoarseSamples = Math.Min(n, Math.Max(32, (int)Math.Ceiling(3.0 * fs / Math.Max(1.0, low))));
            for (int pass = 0; pass < 6; pass++)
            {
                int divisions = pass == 0 ? 12 : 8;
                double step = (high - low) / divisions;
                int evalN = n;
                if (pass < 5 && step > 0.0)
                {
                    int targetN = (int)Math.Floor(0.75 * fs / step);
                    if (targetN < n) evalN = Math.Max(minCoarseSamples, targetN);
                }
                int evalStart = start + (n - evalN);
                Tone passBest = bad;
                for (int j = 0; j <= divisions; j++)
                {
                    double frequency = low + j * step;
                    Tone fit = EvaluateTone(data, evalStart, evalN, fs, frequency);
                    if (fit.Ok && (!passBest.Ok || fit.Quality > passBest.Quality)) passBest = fit;
                }
                if (!passBest.Ok) return bad;
                best = passBest;
                if (evalN == n && step <= fs / n * 0.35)
                {
                    double fL = Math.Max(minHz, best.FrequencyHz - step);
                    double fR = Math.Min(maxHz, best.FrequencyHz + step);
                    if (fR > best.FrequencyHz && best.FrequencyHz > fL)
                    {
                        Tone leftFit = EvaluateTone(data, start, n, fs, fL);
                        Tone rightFit = EvaluateTone(data, start, n, fs, fR);
                        if (leftFit.Ok && rightFit.Ok)
                        {
                            double y0 = leftFit.Quality, y1 = best.Quality, y2 = rightFit.Quality;
                            double denom = y0 - 2.0 * y1 + y2;
                            if (denom < -1e-12)
                            {
                                double delta = 0.5 * (y0 - y2) / denom;
                                if (delta > -0.5 && delta < 0.5)
                                {
                                    double candHz = best.FrequencyHz + delta * step;
                                    if (candHz >= low && candHz <= high)
                                    {
                                        Tone candFit = EvaluateTone(data, start, n, fs, candHz);
                                        if (candFit.Ok && candFit.Quality > best.Quality)
                                            best = candFit;
                                    }
                                }
                            }
                        }
                    }
                    break;
                }
                low = Math.Max(minHz, best.FrequencyHz - step * 1.25);
                high = Math.Min(maxHz, best.FrequencyHz + step * 1.25);
            }
            bool periodic = best.Quality >= 0.80
                || (best.Quality >= 0.25 && IsPeriodicHarmonicSingle(data, start, n, fs, best.FrequencyHz, best.Quality));
            if (!periodic) return bad;
            // Independent half-window fits at the SAME fitted frequency:
            // reject chirps/transients masquerading as one stationary tone.
            int mid = n / 2;
            Tone early = EvaluateTone(data, start, mid, fs, best.FrequencyHz);
            Tone late = EvaluateTone(data, start + mid, n - mid, fs, best.FrequencyHz);
            double minHalfQ = best.Quality >= 0.80 ? 0.65 : Math.Max(0.18, 0.70 * best.Quality);
            if (!early.Ok || !late.Ok || early.Quality < minHalfQ || late.Quality < minHalfQ)
                return bad;
            double expectedAdvance = 2 * Math.PI * best.FrequencyHz * mid / fs;
            double err = Math.Atan2(Math.Sin(late.PhaseAtStart - early.PhaseAtStart - expectedAdvance),
                                    Math.Cos(late.PhaseAtStart - early.PhaseAtStart - expectedAdvance));
            return Math.Abs(err) <= 20.0 * Math.PI / 180.0 ? best : bad;
        }

        private static bool IsPeriodicHarmonicPair(double[] a, double[] b, int start, int n,
            double fs, double fHz, double q1, double q2)
        {
            if (q1 < 0.75 && !IsPeriodicHarmonicSingle(a, start, n, fs, fHz, q1)) return false;
            if (q2 < 0.75 && !IsPeriodicHarmonicSingle(b, start, n, fs, fHz, q2)) return false;
            return true;
        }

        /// <summary>Verify that a non-sinusoidal channel (square, triangle, pulse/PWM,
        /// sawtooth, or harmonic-distorted sine) carries genuine periodic harmonics at
        /// integer multiples of fHz rather than broadband noise or a subharmonic lock.</summary>
        private static bool IsPeriodicHarmonicSingle(double[] data, int start, int n,
            double fs, double fHz, double qFundamental)
        {
            if (n < 32 || qFundamental < 0.25) return false;
            // Reject subharmonic lock (e.g. counter latched onto 2f instead of f).
            double halfHz = 0.5 * fHz;
            if (n * halfHz / fs >= 2.5)
            {
                Tone sub = EvaluateTone(data, start, n, fs, halfHz);
                if (sub.Ok && sub.Quality > Math.Max(0.25, 0.65 * qFundamental))
                    return false;
            }
            int maxHarmonic = 1;
            for (int k = 2; k <= 5; k++)
            {
                if (k * fHz < 0.42 * fs) maxHarmonic = k;
                else break;
            }
            if (maxHarmonic < 2) return qFundamental >= 0.72;

            double my = 0.0, yy = 0.0;
            double mc2 = 0.0, ms2 = 0.0, cc2 = 0.0, ss2 = 0.0, cs2 = 0.0, yc2 = 0.0, ys2 = 0.0;
            double mc3 = 0.0, ms3 = 0.0, cc3 = 0.0, ss3 = 0.0, cs3 = 0.0, yc3 = 0.0, ys3 = 0.0;
            double mc4 = 0.0, ms4 = 0.0, cc4 = 0.0, ss4 = 0.0, cs4 = 0.0, yc4 = 0.0, ys4 = 0.0;
            double mc5 = 0.0, ms5 = 0.0, cc5 = 0.0, ss5 = 0.0, cs5 = 0.0, yc5 = 0.0, ys5 = 0.0;
            double w = 2.0 * Math.PI * fHz / fs;
            double cw = Math.Cos(w), sw = Math.Sin(w), c = 1.0, s = 0.0;
            for (int i = 0; i < n; i++)
            {
                double y = data[start + i];
                if (!Finite(y)) return false;
                my += y; yy += y * y;
                double c2 = c * c - s * s, s2 = 2.0 * s * c;
                mc2 += c2; ms2 += s2; cc2 += c2 * c2; ss2 += s2 * s2; cs2 += c2 * s2; yc2 += y * c2; ys2 += y * s2;
                if (maxHarmonic >= 3)
                {
                    double c3 = c2 * c - s2 * s, s3 = s2 * c + c2 * s;
                    mc3 += c3; ms3 += s3; cc3 += c3 * c3; ss3 += s3 * s3; cs3 += c3 * s3; yc3 += y * c3; ys3 += y * s3;
                    if (maxHarmonic >= 4)
                    {
                        double c4 = c2 * c2 - s2 * s2, s4 = 2.0 * s2 * c2;
                        mc4 += c4; ms4 += s4; cc4 += c4 * c4; ss4 += s4 * s4; cs4 += c4 * s4; yc4 += y * c4; ys4 += y * s4;
                        if (maxHarmonic >= 5)
                        {
                            double c5 = c4 * c - s4 * s, s5 = s4 * c + c4 * s;
                            mc5 += c5; ms5 += s5; cc5 += c5 * c5; ss5 += s5 * s5; cs5 += c5 * s5; yc5 += y * c5; ys5 += y * s5;
                        }
                    }
                }
                double nextC = c * cw - s * sw;
                s = s * cw + c * sw;
                c = nextC;
                if ((i & 1023) == 1023)
                { double norm = 1.0 / Math.Sqrt(c * c + s * s); c *= norm; s *= norm; }
            }
            double inv = 1.0 / n;
            double variance = yy - my * my * inv;
            if (!(variance > 1e-16)) return false;

            double totalRatio = qFundamental;
            totalRatio += HarmonicQuality(mc2, ms2, cc2, ss2, cs2, yc2, ys2, my, inv, variance);
            if (maxHarmonic >= 3) totalRatio += HarmonicQuality(mc3, ms3, cc3, ss3, cs3, yc3, ys3, my, inv, variance);
            if (maxHarmonic >= 4) totalRatio += HarmonicQuality(mc4, ms4, cc4, ss4, cs4, yc4, ys4, my, inv, variance);
            if (maxHarmonic >= 5) totalRatio += HarmonicQuality(mc5, ms5, cc5, ss5, cs5, yc5, ys5, my, inv, variance);
            return totalRatio >= 0.72;
        }

        private static double HarmonicQuality(double mc, double ms, double cc, double ss, double cs,
            double yc, double ys, double my, double inv, double variance)
        {
            cc -= mc * mc * inv; ss -= ms * ms * inv; cs -= mc * ms * inv;
            yc -= my * mc * inv; ys -= my * ms * inv;
            double det = cc * ss - cs * cs;
            if (!(det > 1e-12)) return 0.0;
            double ca = (yc * ss - ys * cs) / det;
            double sa = (ys * cc - yc * cs) / det;
            double q = (ca * yc + sa * ys) / variance;
            return Finite(q) && q > 0.0 ? q : 0.0;
        }

        private static Tone EvaluateTone(double[] data, int start, int n,
            double fs, double frequency)
        {
            if (n < 16) return new Tone();
            double mc = 0, ms = 0, my = 0, cc = 0, ss = 0, cs = 0;
            double yc = 0, ys = 0, yy = 0;
            double w = 2 * Math.PI * frequency / fs;
            double cw = Math.Cos(w), sw = Math.Sin(w), c = 1, s = 0;
            for (int i = 0; i < n; i++)
            {
                double y = data[start + i];
                if (!Finite(y)) return new Tone();
                mc += c; ms += s; my += y;
                cc += c * c; ss += s * s; cs += c * s;
                yc += y * c; ys += y * s; yy += y * y;
                double nextC = c * cw - s * sw;
                s = s * cw + c * sw; c = nextC;
                if ((i & 1023) == 1023)
                { double norm = 1.0 / Math.Sqrt(c * c + s * s); c *= norm; s *= norm; }
            }
            double inv = 1.0 / n;
            cc -= mc * mc * inv; ss -= ms * ms * inv; cs -= mc * ms * inv;
            yc -= my * mc * inv; ys -= my * ms * inv;
            double variance = yy - my * my * inv;
            double det = cc * ss - cs * cs;
            if (!(det > 1e-12) || !(variance > 1e-16)) return new Tone();
            double ca = (yc * ss - ys * cs) / det;
            double sa = (ys * cc - yc * cs) / det;
            double quality = (ca * yc + sa * ys) / variance;
            if (!Finite(quality)) return new Tone();
            return new Tone { Ok = true, FrequencyHz = frequency,
                PhaseAtStart = Math.Atan2(-sa, ca), Quality = quality };
        }

        private static bool Finite(double value)
        { return !double.IsNaN(value) && !double.IsInfinity(value); }

        private static Fit Evaluate(double[] a, double[] b, int start, int n, double fs, double frequency)
        {
            // Center the regressors: solve the 2x2 normal equations for
            // cosine/sine after analytically eliminating the DC column.
            // A shared basis fits both channels in one bounded traversal.
            double mc = 0, ms = 0, ma = 0, mb = 0;
            double cc = 0, ss = 0, cs = 0, ac = 0, ass = 0, bc = 0, bs = 0;
            double aa = 0, bb = 0;
            double w = 2 * Math.PI * frequency / fs;
            double cw = Math.Cos(w), sw = Math.Sin(w), c = 1, s = 0;
            for (int i = 0; i < n; i++)
            {
                double x = a[start + i], y = b[start + i];
                if (!Finite(x) || !Finite(y)) return new Fit();
                mc += c; ms += s; ma += x; mb += y;
                cc += c * c; ss += s * s; cs += c * s;
                ac += x * c; ass += x * s; bc += y * c; bs += y * s;
                aa += x * x; bb += y * y;
                double nextC = c * cw - s * sw;
                s = s * cw + c * sw; c = nextC;
                // Avoid oscillator drift on long high-rate windows.
                if ((i & 1023) == 1023)
                { double norm = 1.0 / Math.Sqrt(c * c + s * s); c *= norm; s *= norm; }
            }
            double inv = 1.0 / n;
            cc -= mc * mc * inv; ss -= ms * ms * inv; cs -= mc * ms * inv;
            ac -= ma * mc * inv; ass -= ma * ms * inv;
            bc -= mb * mc * inv; bs -= mb * ms * inv;
            double det = cc * ss - cs * cs;
            double va = aa - ma * ma * inv, vb = bb - mb * mb * inv;
            if (!(det > 1e-12) || !(va > 1e-16) || !(vb > 1e-16)) return new Fit();
            double ca = (ac * ss - ass * cs) / det, sa = (ass * cc - ac * cs) / det;
            double cb = (bc * ss - bs * cs) / det, sb = (bs * cc - bc * cs) / det;
            double qa = (ca * ac + sa * ass) / va;
            double qb = (cb * bc + sb * bs) / vb;
            if (!Finite(qa) || !Finite(qb)) return new Fit();
            return new Fit { Ok = true, Score = Math.Min(qa, qb),
                Quality1 = qa, Quality2 = qb,
                Phase1 = Math.Atan2(-sa, ca), Phase2 = Math.Atan2(-sb, cb) };
        }
    }
}
