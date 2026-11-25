using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R282at-B53 (his finite-data law, verbatim: «نباید دادهٔ
    /// NaN یا دادهٔ بینهایت وارد آرایه‌های ما بشه... اگر این داده بود
    /// جای نمونهٔ قبلی رو کپی کن»): NO non-finite value may enter our
    /// sample arrays. Wherever data is computed under suspicion (a
    /// division, a modulo, a log, an overflow) the hold-last substitute
    /// takes its place: the PREVIOUS good sample — 0.0 until the first
    /// good one. The gate is cheap (one compare per sample), stateful per
    /// channel (the last good value rides the chunks), and COUNTS what it
    /// replaces — the caller's WARN names every substitution, so the law
    /// never fails silently.
    /// THE BOUNDARY, NAMED HONESTLY: wire HOLES are a different thing.
    /// Absence is marked as an explicit NaN seam by the mirror's own epoch
    /// law (R282aa — honesty about MISSING data). This class guards
    /// against CORRUPTION of present data (a computed Infinity/NaN). The
    /// two must never be conflated: a hole is drawn as a break, a corrupt
    /// value never enters the arrays at all.</summary>
    public static class FiniteGuard
    {
        /// <summary>False for NaN and both infinities — the suspicion test
        /// itself (his law: «هر نقطه که دادهٔ مشکوکه باید کنترل بشه»).</summary>
        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>Hold-last, in place: every non-finite slot takes the
        /// last finite value seen (0.0 before the first good sample); the
        /// last-good memory rides the caller's ref across chunks. Returns
        /// the number of substitutions (0 = clean — the fast path is one
        /// branch per sample).</summary>
        public static int HoldLast(double[] samples, ref double lastGood)
        {
            if (samples == null || samples.Length == 0) return 0;
            int substituted = 0;
            double last = lastGood;
            for (int i = 0; i < samples.Length; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    samples[i] = last;   // his recipe: copy the previous sample
                    substituted++;
                }
                else
                {
                    last = v;
                }
            }
            lastGood = last;
            return substituted;
        }
    }
}
