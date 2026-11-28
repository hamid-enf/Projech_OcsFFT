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
            double half = Math.Max(hintHz * 0.06, fs / n * 0.30);
            double low = Math.Max(fs / n * 2.5, hintHz - half);
            double high = Math.Min(fs / 8.0, hintHz + half);
            if (!(high > low)) return invalid;
            Fit best = new Fit(); double bestHz = 0;
            // Joint one-dimensional refinement of a linear 3-parameter fit.
            // The common frequency prevents a pair of independent, drifting
            // FFT bins from masquerading as a phase difference.
            for (int pass = 0; pass < 3; pass++)
            {
                double step = (high - low) / 8.0;
                for (int j = 0; j <= 8; j++)
                {
                    double f = low + j * step;
                    Fit fit = Evaluate(first, second, start, n, fs, f);
                    if (fit.Ok && (!best.Ok || fit.Score > best.Score))
                    { best = fit; bestHz = f; }
                }
                if (!best.Ok) return invalid;
                low = Math.Max(fs / n * 2.5, bestHz - step);
                high = Math.Min(fs / 8.0, bestHz + step);
            }
            if (best.Quality1 < 0.75 || best.Quality2 < 0.75)
            { invalid.Reason = "no coherent shared tone (check signal, rate or window)"; return invalid; }
            // Equal-frequency tones have ONE relative phase across the
            // window. If the relative phase rotates between its two halves,
            // a single static angle would be misleading even if a short
            // joint fit happens to meet the residual threshold. These
            // halves are independent real samples, not interpolated edges.
            int mid = n / 2;
            Fit early = Evaluate(first, second, start, mid, fs, bestHz);
            Fit late = Evaluate(first, second, start + mid, n - mid, fs, bestHz);
            if (!early.Ok || !late.Ok || early.Quality1 < 0.65 || early.Quality2 < 0.65
                || late.Quality1 < 0.65 || late.Quality2 < 0.65)
            { invalid.Reason = "tone not stable across the window"; return invalid; }
            double drift = Math.Atan2(
                Math.Sin((late.Phase1 - late.Phase2) - (early.Phase1 - early.Phase2)),
                Math.Cos((late.Phase1 - late.Phase2) - (early.Phase1 - early.Phase2)));
            if (Math.Abs(drift) > 20.0 * Math.PI / 180.0)
            { invalid.Reason = "relative phase changes across the window (check frequencies)"; return invalid; }
            double angle = Math.Atan2(Math.Sin(best.Phase1 - best.Phase2),
                                      Math.Cos(best.Phase1 - best.Phase2));
            return new Result { Valid = true, Degrees = angle * 180.0 / Math.PI,
                FrequencyHz = bestHz, FitQuality = best.Score, Reason = "" };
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
            if (locked.Valid && !hintsApart) return locked;

            Tone a = BestTone(first, start, n, fs, firstHintHz, secondHintHz);
            Tone b = BestTone(second, start, n, fs, secondHintHz, firstHintHz);
            if (!a.Ok || !b.Ok)
                return locked.Valid ? locked : new Result {
                    Reason = "no two reliable narrowband tones in the same clean window" };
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
                return fromSamples.Valid ? fromSamples : new Result {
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
            if (!best.Ok)
            {
                // No trustworthy counter? Derive a SEED from the very
                // same gap-free waveform, not from an unrelated chart/FFT
                // display. The FFT is never the final phase estimator.
                double peak = SpectralHint(data, start, n, fs);
                if (ValidHint(peak, fs)) best = FitToneNear(data, start, n, fs, peak);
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
                for (int i = 0; i < fftN; i++)
                    block[i] = (data[offset + i] - mean)
                        * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (fftN - 1)));
                FftEngine.RealForward(block, re, im, zr, zi);
                int upper = fftN / 8;
                int peak = -1;
                double largest = 0;
                // k>=3 supplies the minimum cycles for a meaningful 4-param
                // fit. Band limit is the same >=8 samples/cycle as elsewhere.
                for (int k = 3; k <= upper; k++)
                {
                    double p = re[k] * re[k] + im[k] * im[k];
                    if (p > largest) { largest = p; peak = k; }
                }
                if (peak < 3 || !(largest > 1e-18)) return double.NaN;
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
            double half = Math.Max(hint * 0.06, fs / n * 0.30);
            double low = Math.Max(fs / n * 2.5, hint - half);
            double high = Math.Min(fs / 8.0, hint + half);
            if (!(high > low)) return bad;
            Tone best = bad;
            for (int pass = 0; pass < 3; pass++)
            {
                double step = (high - low) / 8.0;
                for (int j = 0; j <= 8; j++)
                {
                    double frequency = low + j * step;
                    Tone fit = EvaluateTone(data, start, n, fs, frequency);
                    if (fit.Ok && (!best.Ok || fit.Quality > best.Quality)) best = fit;
                }
                if (!best.Ok) return bad;
                low = Math.Max(fs / n * 2.5, best.FrequencyHz - step);
                high = Math.Min(fs / 8.0, best.FrequencyHz + step);
            }
            if (best.Quality < 0.80) return bad;
            // Independent half-window fits at the SAME fitted frequency:
            // reject chirps/transients masquerading as one stationary tone.
            int mid = n / 2;
            Tone early = EvaluateTone(data, start, mid, fs, best.FrequencyHz);
            Tone late = EvaluateTone(data, start + mid, n - mid, fs, best.FrequencyHz);
            if (!early.Ok || !late.Ok || early.Quality < 0.65 || late.Quality < 0.65)
                return bad;
            double expectedAdvance = 2 * Math.PI * best.FrequencyHz * mid / fs;
            double err = Math.Atan2(Math.Sin(late.PhaseAtStart - early.PhaseAtStart - expectedAdvance),
                                    Math.Cos(late.PhaseAtStart - early.PhaseAtStart - expectedAdvance));
            return Math.Abs(err) <= 20.0 * Math.PI / 180.0 ? best : bad;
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
