using System;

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
            internal double FitQuality; // rank alternate frequency hints; not a metrology uncertainty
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
            var invalid = new Result { Reason = "need two coherent sine-like channels" };
            if (first == null || second == null || first.Length != second.Length
                || first.Length < 32 || !(fs > 0) || !Finite(fs)) return invalid;
            int end = first.Length, start = end;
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
