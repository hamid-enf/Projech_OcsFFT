// =====================================================================
// ENF OcsFFT — Core / Fft / FftHarmonics.cs
// ---------------------------------------------------------------------------
// R241: THE HARMONIC EXTRACTOR — the software equivalent of FFTA's
// ffta_harmonic.c (FFTA_HarmonicExtractF32 + FFTA_AliasFrequencyF32),
// ported behaviour-exact in double. The R240 audit found the C# side
// measured harmonics only at the IDEAL bin (no search width, no
// aliasing, no per-harmonic frequency/phase); FFTA is richer:
//   * a SEARCH WIDTH in bins around each harmonic's ideal centre —
//     the strongest bin in the window wins (leakage and off-bin
//     harmonics are found, not missed);
//   * the ALIASING law for harmonics beyond Nyquist: fold into
//     0..fs/2 (f mod fs; negative wrapped; above fs/2 mirrored);
//     enableAliasing = false reports the harmonic honestly NOT FOUND;
//   * per-harmonic frequency (the WINNING bin, not the ideal),
//     peak/RMS amplitude and phase.
//
// R7-3..R7-5 (the audit's dead-code family), voted on the C sources in
// libs/FFT_lib before a line moved: this class is NOT dead weight — it
// is the parity twin of FFTA_HarmonicExtractF32 (the R240/R241
// architectural directive: every public FFTA function maps to a C#
// twin; the UI rides its own richer EXTRA forms). The audit's «هارمونیک
// بدون گیت نویز است» is FFTA's OWN law — ffta_harmonic.c sets
// h->found = true whenever the search window has bins; the noise gate
// lives in the CONSUMER (FftMetrics' exclusion law). The one REAL
// parity break the family round found is fixed here: the centre
// conversion now rides lroundf's exact law (half away from zero).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The extractor configuration (FFTA's HarmonicConfig).</summary>
    public struct HarmonicConfig
    {
        /// <summary>How many harmonic orders to report (1 = the fundamental itself).</summary>
        public int MaxHarmonics;
        /// <summary>The search half-width in bins around each ideal centre.</summary>
        public int SearchWidthBins;
        /// <summary>Fold beyond-Nyquist harmonics into the band (their aliases).</summary>
        public bool EnableAliasing;
    }

    /// <summary>One extracted harmonic (FFTA's FFTA_Harmonic).</summary>
    public sealed class FftHarmonic
    {
        /// <summary>The harmonic order (1 = fundamental).</summary>
        public int Order;
        /// <summary>The WINNING bin's frequency (Hz), not the ideal target.</summary>
        public double Frequency;
        /// <summary>Peak amplitude at the winning bin (0 when not found).</summary>
        public double AmplitudePeak;
        /// <summary>RMS amplitude (the bin value / sqrt(2); DC as-is).</summary>
        public double AmplitudeRms;
        /// <summary>Phase at the winning bin (rad).</summary>
        public double PhaseRad;
        /// <summary>False when beyond Nyquist with aliasing off (or no bins in range).</summary>
        public bool Found;
    }

    public static class FftHarmonics
    {
        /// <summary>FFTA_MAX_HARMONICS — the hard capacity clamp.</summary>
        public const int MaxHarmonicsCapacity = 16;

        /// <summary>FFTA_AliasFrequencyF32 — fold a frequency into 0..fs/2:
        /// f mod fs (negatives wrapped up), then mirrored around fs/2.</summary>
        public static double AliasFrequency(double frequency, double samplingFrequency)
        {
            if (samplingFrequency <= 0) return 0.0;
            double f = frequency % samplingFrequency;
            if (f < 0) f += samplingFrequency;
            if (f > samplingFrequency * 0.5) f = samplingFrequency - f;
            return Math.Abs(f);
        }

        /// <summary>Extract the harmonic series of a fundamental over a
        /// one-sided magnitude array (FFTA's exact flow). phase may be null.
        /// Returns exactly maxHarmonics entries (clamped at 16); each entry
        /// carries Found — an unfound harmonic is honest, never zero-filled
        /// silently as if measured.</summary>
        public static List<FftHarmonic> Extract(double[] magnitude, double[] phase,
                                                int fftSize, double sampleRateHz,
                                                double fundamentalFrequency,
                                                HarmonicConfig cfg)
        {
            var result = new List<FftHarmonic>();
            if (magnitude == null) throw new ArgumentNullException("magnitude");
            if (magnitude.Length == 0) return result;

            int capacity = cfg.MaxHarmonics;
            if (capacity > MaxHarmonicsCapacity) capacity = MaxHarmonicsCapacity;
            if (fundamentalFrequency <= 0 || capacity <= 0) return result;

            double nyquist = sampleRateHz * 0.5;
            double df = sampleRateHz / fftSize;

            for (int order = 1; order <= capacity; order++)
            {
                double target = fundamentalFrequency * order;
                bool found = true;
                double searchFreq = target;
                if (target > nyquist)
                {
                    if (cfg.EnableAliasing) searchFreq = AliasFrequency(target, sampleRateHz);
                    else found = false;
                }

                var h = new FftHarmonic
                {
                    Order = order,
                    Frequency = searchFreq,
                    Found = false
                };

                if (found)
                {
                    // R7-4: lroundf's law — half AWAY FROM ZERO (the C's
                    // centre conversion; Math.Round's default half-to-even
                    // picked the WRONG bin at exactly x.5-bin targets —
                    // proven in tools/mirrors/mirror_r73.py)
                    int center = (int)Math.Round(searchFreq / df, MidpointRounding.AwayFromZero);
                    int lo = center - cfg.SearchWidthBins;
                    int hi = center + cfg.SearchWidthBins;
                    if (lo < 0) lo = 0;
                    if (hi >= magnitude.Length) hi = magnitude.Length - 1;

                    if (lo <= hi)
                    {
                        int best = lo;
                        double bestAmp = magnitude[lo];
                        for (int b = lo + 1; b <= hi; b++)
                        {
                            if (magnitude[b] > bestAmp)
                            {
                                bestAmp = magnitude[b];
                                best = b;
                            }
                        }
                        h.Frequency = (double)best * sampleRateHz / fftSize;
                        h.AmplitudePeak = bestAmp;
                        h.AmplitudeRms = best == 0 ? bestAmp : bestAmp * 0.7071067811865475;
                        h.PhaseRad = phase != null ? phase[best] : 0.0;
                        h.Found = true;
                    }
                }

                result.Add(h);
            }
            return result;
        }
    }
}
