// =====================================================================
// ENF OcsFFT — Core / Audio / SpeechIntelligibility.cs
// ---------------------------------------------------------------------
// R202 (the B6 electroacoustics tail, part 1): STI — THE SPEECH
// TRANSMISSION INDEX by the CLASSICAL MODULATION METHOD (IEC
// 60268-16's full form, ARTA's STI/RASTI family).
//
// THE CONTRACT (the twin is mirror_r202.py — 16/16 pins green before
// this file existed):
//   * the input is the MODULATION TRANSFER FUNCTION: 7 octave bands
//     (125 Hz .. 8 kHz) x 14 modulation frequencies (0.63 .. 12.5 Hz,
//     the third-octave centers) — the measured reduction of the
//     speech envelope's modulation index (noise, reverberation and
//     nonlinearity all fold into m);
//   * per (band, mod): snr_eff = 10·log10(m/(1−m)); the transfer
//     index ti = (snr_eff + 15)/30 CLIPPED to [0, 1] (the IEC's
//     ±15 dB dynamic range);
//   * the band index = the mean of its 14 tis; STI = the mean of the
//     7 band indices (the equal-weight classical aggregation — the
//     sex-weighted and STIPA forms are later epochs, stated);
//   * HONEST SCOPE: the engine takes the MTF ALONE — the band
//     levels and the auditory-masking model (IEC 2011+) are a stated
//     later epoch, never a validated-but-unused parameter.
//
// HONEST LIMITS (stated, never hidden):
//   * the CLASSICAL full method only — no STIPA, no male/female
//     weighting, no level-dependent auditory masking model (the IEC
//     2011+ extensions);
//   * m is clamped at 0.99 — a perfectly untouched modulation is a
//     measurement claim, not a default;
//   * a dead channel reads STI 0.0 (the clip), never negative.
//
// Refusals (ArgumentException, the messages exact — mirror-pinned):
//   "The MTF matrix must not be null."
//   "The MTF matrix needs 7 bands."
//   "The MTF band 3 needs 14 modulation frequencies."
//   "The MTF values must sit between 0 and 0.99."

// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>The STI readout: the index and the per-band
    /// modulation indices.</summary>
    public sealed class StiResult
    {
        /// <summary>The speech transmission index (0..1).</summary>
        public double Sti;
        /// <summary>The seven band modulation indices (0..1).</summary>
        public double[] BandIndices;
    }

    /// <summary>The classical STI engine: the modulation-transfer
    /// function in, the speech transmission index out.</summary>
    public static class SpeechIntelligibility
    {
        /// <summary>The seven octave band centers (Hz).</summary>
        public static readonly double[] BandHz =
            { 125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0, 8000.0 };

        /// <summary>The fourteen modulation frequencies (Hz) — the
        /// third-octave centers 0.63 .. 12.5.</summary>
        public static readonly double[] ModHz =
            { 0.63, 0.8, 1.0, 1.25, 1.6, 2.0, 2.5, 3.15, 4.0, 5.0,
              6.3, 8.0, 10.0, 12.5 };

        /// <summary>The noise-only MTF fold: m = 1/(1 + 10^(−snr/10)),
        /// clamped to 0.99 (an untouched modulation is a measurement
        /// claim, not a default).</summary>
        public static double MFromSnr(double snrDb)
        {
            double m = 1.0 / (1.0 + Math.Pow(10.0, -snrDb / 10.0));
            return m > 0.99 ? 0.99 : m;
        }

        /// <summary>Compute the classical STI from the modulation
        /// transfer function alone (7 bands x 14 modulation
        /// frequencies). The band levels and the auditory-masking
        /// model are a stated later epoch — never a validated-but-
        /// unused parameter. Throws ArgumentException with the
        /// contract message on any refusal.</summary>
        public static StiResult Analyze(double[][] mtf)
        {
            if (mtf == null)
            {
                throw new ArgumentException(
                    "The MTF matrix must not be null.");
            }
            if (mtf.Length != 7)
            {
                throw new ArgumentException(
                    "The MTF matrix needs 7 bands.");
            }
            for (int b = 0; b < 7; b++)
            {
                if (mtf[b] == null || mtf[b].Length != 14)
                {
                    throw new ArgumentException("The MTF band "
                        + (b + 1).ToString(
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " needs 14 modulation frequencies.");
                }
                for (int k = 0; k < 14; k++)
                {
                    double v = mtf[b][k];
                    if (double.IsNaN(v) || v < 0.0 || v > 0.99)
                    {
                        throw new ArgumentException(
                            "The MTF values must sit between 0 and 0.99.");
                    }
                }
            }
            var result = new StiResult { BandIndices = new double[7] };
            double sti = 0.0;
            for (int b = 0; b < 7; b++)
            {
                double tiSum = 0.0;
                for (int k = 0; k < 14; k++)
                {
                    double m = mtf[b][k];
                    double snrEff = 10.0 * Math.Log10(m / (1.0 - m));
                    double ti = (snrEff + 15.0) / 30.0;
                    if (ti < 0.0) ti = 0.0;
                    if (ti > 1.0) ti = 1.0;
                    tiSum += ti;
                }
                result.BandIndices[b] = tiSum / 14.0;
                sti += result.BandIndices[b];
            }
            result.Sti = sti / 7.0;
            return result;
        }
    }
}
