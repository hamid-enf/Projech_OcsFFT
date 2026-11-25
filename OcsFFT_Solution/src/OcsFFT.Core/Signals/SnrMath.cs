// =====================================================================
// ENF OcsFFT — Core / Signals / SnrMath.cs
// ---------------------------------------------------------------------------
// R222 (SL-14): the carrier-plus-noise one-click — the honest SNR math.
// The carrier is a sine of amplitude A (RMS = A/√2); for a target
// SNR (dB, carrier-to-noise), the noise RMS must be
//     noiseRms = (A/√2) / 10^(SNR/20).
// Golden-pinned; the lab button builds the Sum recipe from it.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public static class SnrMath
    {
        /// <summary>The noise RMS that puts a sine carrier of the given
        /// peak amplitude at the given carrier-to-noise ratio (dB).</summary>
        public static double NoiseRmsForSnr(double carrierAmplitude, double snrDb)
        {
            if (carrierAmplitude <= 0) throw new ArgumentOutOfRangeException("carrierAmplitude");
            return (carrierAmplitude / Math.Sqrt(2.0)) / Math.Pow(10.0, snrDb / 20.0);
        }

        /// <summary>The carrier-to-noise ratio (dB) of a measured pair —
        /// the honest read-back (used by the golden tests).</summary>
        public static double SnrDb(double carrierRms, double noiseRms)
        {
            if (carrierRms <= 0 || noiseRms <= 0)
                throw new ArgumentOutOfRangeException("carrierRMS");
            return 20.0 * Math.Log10(carrierRms / noiseRms);
        }
    }
}
