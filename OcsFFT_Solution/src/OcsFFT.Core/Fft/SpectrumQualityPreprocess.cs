// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumQualityPreprocess.cs
// ---------------------------------------------------------------------------
// R89 (S15-04, his V2 line-by-line report): ONE preprocess, BOTH sites.
// The Measurements panel cleaned its spectrum inline (the R269/R270/R274/
// R278 laws) while the preset row ran the SAME engines on the RAW bins —
// an ideal sine read THD+N ≈ -33.5 dB under Hann on the preset row (the
// window's own skirt counted as noise) while the Measurements text said
// the truth: two numbers for one signal, two places in one UI. The law
// lives HERE now — the window's Measurements text and its preset row
// clean the spectrum through this one code path, so the same spectrum
// can never read two numbers again.
//
// THE CLEAN (the classic spectrum-analyser practice of never trusting
// the first bins or the carrier's shoulders — every rule pinned by its
// own round):
//   * the peak search stays on the ONE-SIDED prefix (R274: a full-array
//     scan can crown the mirror image of the true tone);
//   * the DC POCKET is the window's OWN lobe width (ceil(ENBW)+4, R274),
//     capped so it can never eat the fundamental's guarded lobe (R270);
//   * the fundamental's SKIRT beyond the engine's own signal group
//     (|k-peak| <= 2, R278) is zeroed out to the window's guard
//     (ceil(ENBW)+2, capped 24, R270) — the signal itself is never
//     deleted, only its shoulder leakage;
//   * everything beyond the guard is UNTOUCHED — a second tone (IP3/IMD)
//     and every true spur keep their own shapes.
// The inputs are NEVER mutated (the caller's arrays are cloned here).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The cleaned copy plus the preprocess's own decisions —
    /// the caller's later math (the SNR power ratio, the DC hint) reads
    /// the same peak/guards the clean itself used.</summary>
    public sealed class QualityCleanedSpectrum
    {
        /// <summary>The cleaned copies (the inputs are never touched).</summary>
        public double[] Re;
        public double[] Im;
        /// <summary>The usable bin count (min of the two inputs).</summary>
        public int Bins;
        /// <summary>The one-sided peak bin the clean centered on.</summary>
        public int PeakBin;
        /// <summary>The skirt guard actually used (ceil(ENBW)+2, capped 24).</summary>
        public int Guard;
        /// <summary>The GENEROUS lobe guard (ceil(ENBW)+4) — the whole main
        /// lobe plus slack; the SNR power ratio's own exclusion width.</summary>
        public int SnrGuard;
        /// <summary>The DC pocket width actually zeroed (capped at
        /// peak − snrGuard − 1: the pocket can never eat the fundamental).</summary>
        public int DcPocket;
    }

    public static class SpectrumQualityPreprocess
    {
        /// <summary>Clean a spectrum for quality measurement: the DC pocket
        /// and the fundamental's skirt (beyond the engine's ±2 signal group)
        /// are zeroed on a COPY; everything else is untouched. The engines'
        /// own laws are unchanged — this is the honest INPUT, not a new
        /// metric.</summary>
        public static QualityCleanedSpectrum Clean(double[] re, double[] im, double enbwBins)
        {
            if (re == null) throw new ArgumentNullException("re");
            if (im == null) throw new ArgumentNullException("im");
            var result = new QualityCleanedSpectrum();
            result.Re = (double[])re.Clone();
            result.Im = (double[])im.Clone();
            double[] qre = result.Re;
            double[] qim = result.Im;
            int qbins = Math.Min(qre.Length, qim.Length);
            result.Bins = qbins;
            // R274 (his from-scratch audit): the peak search stays on the
            // ONE-SIDED prefix. A real signal's bins N-k are the mirror
            // image with EQUAL power — a full-array scan can land the
            // "fundamental" on the mirror side (a tie broken by float
            // luck), and the guarded lobe then covers the mirror region
            // while the TRUE lobe reads as noise (mirror_r274 part A's
            // NaN class).
            int qhalf = FftEngine.IsPowerOfTwo(qbins) ? qbins / 2 : qbins - 1;
            int qpeak = 1;
            for (int k = 2; k < qhalf; k++)
            {
                if (qre[k] * qre[k] + qim[k] * qim[k]
                    > qre[qpeak] * qre[qpeak] + qim[qpeak] * qim[qpeak])
                {
                    qpeak = k;
                }
            }
            result.PeakBin = qpeak;
            int qguard = Math.Min(24, (int)Math.Ceiling(enbwBins) + 2);   // R270: the WINDOW's own lobe width (Blackman ~5, Hann ~4, Rect ~3) — the R269 fixed 4 was blind
            int qsnrGuard = (int)Math.Ceiling(enbwBins) + 4;   // the GENEROUS lobe guard (ceil(ENBW)+4 — the whole main lobe plus slack; computed here because the pocket below needs the window's own lobe width too)
            result.Guard = qguard;
            result.SnrGuard = qsnrGuard;
            // R274 (the DC pocket root): DC is a tone at bin 0 — its
            // windowed lobe is exactly as wide as any tone's, and the
            // FIXED 3-bin pocket left the flat-top's bin-4 delta and the
            // parametric windows' integer-bin leakage sitting in the noise
            // sum (mirror_r274 part C: FlatTop + 0.5 V of offset read 44
            // dB under the old pocket vs 87 under its own lobe guard).
            // The cap keeps the R270 law: the pocket can never eat the
            // fundamental's guarded lobe (at 100 kS/s the tone at bin ~2
            // shrinks it to nothing, exactly as before).
            int qdcPocket = Math.Max(0, Math.Min(qsnrGuard, qpeak - qsnrGuard - 1));
            result.DcPocket = qdcPocket;
            for (int k = 0; k <= qdcPocket; k++)
            {
                qre[k] = 0; qim[k] = 0;   // the DC pocket (window leakage of any offset)
            }
            for (int k = Math.Max(0, qpeak - qguard); k <= Math.Min(qbins - 1, qpeak + qguard); k++)
            {
                // R278 (the R277 audit's one INCORRECT, confirmed live on
                // his bench — card row 5: SINAD -3.6..-4 dB on a healthy
                // tone is the bug's own signature, the audit's board-like
                // prediction was -3.78 dB / ENOBst -0.92 bit): the CORE
                // (|k-qpeak| <= 2) STAYS. The engines' own signal group IS
                // peak±2 (the same definition the preset row uses), so
                // their internal peak search still crowns the TRUE
                // fundamental; only the skirt BEYOND the engine's group
                // (|k-qpeak| in (2, qguard]) is zeroed — the R269 off-bin
                // skirt exclusion keeps its whole meaning (a between-bins
                // tone's smeared lobe never counts as noise) while the
                // signal itself is never deleted from the copy the sine
                // test measures. The DC pocket can never touch the core
                // (it stops at qpeak-qsnrGuard-1, always below qpeak-2),
                // so the two laws cannot collide.
                if (Math.Abs(k - qpeak) <= 2) continue;
                qre[k] = 0; qim[k] = 0;   // the fundamental's skirt beyond the engine's ±2 signal group
            }
            return result;
        }
    }
}
