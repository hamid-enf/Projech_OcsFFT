// =====================================================================
// ENF OcsFFT — Core / Audio / RoomAcoustics.cs
// ---------------------------------------------------------------------
// R197 (batch 7 of the scan harvest, gap B6): THE ROOM-ACOUSTICS
// METRICS — the scan's finding: REW/ARTA/APx ship RT60/EDT/C50/C80 and
// the ISO 3382 family; ours is the classic Schroeder set off an
// impulse response, computable from any captured IR.
//
// THE CONTRACT (the twin of mirror_r197.py's A pins):
//   * the Schroeder backward energy integral E(t) = Σ h²(τ≥t), the
//     curve in dB relative to E(0), clamped at the house display floor
//     −240 dB (a delta's tail has exactly zero energy — an honest
//     clamp, never a domain error);
//   * EDT = 6 × the first-−10 dB time (linear interpolation between
//     samples); T30 = 2 × (the −35 dB time − the −5 dB time);
//   * an UNREACHED fitting range is an HONEST ABSENCE: NaN, the UI
//     shows "—" (never a clamped reading). The mirror's A3 lesson: a
//     truncated exponential always carries the last-sample cliff (the
//     single final sample sits ~30 dB below the smooth curve — a FAKE
//     crossing); the clean absence is the flat IR, whose closed-form
//     curve 10·log10((n−i)/n) bottoms at −10·log10(n);
//   * D50/D80 = the early-energy fraction (0/50/80 ms), C50/C80 =
//     10·log10(early/late), +∞ when the late energy is exactly zero
//     (a delta IR — an honest infinity, never a clamped lie).
//
// ANCHORS (independent, closed-form): a noise-free exponential decay
// h = exp(−t/τ) has a geometric tail — the Schroeder curve is EXACTLY
// linear, so RT60 = 3·ln(10)·τ = 6.907755278982137·τ, EDT the same,
// D50 = 1 − e^(−2·t50/τ), C50 = 10·log10(e^(2·t50/τ) − 1).
//
// Refusals (ArgumentException, the messages exact — mirror A4):
//   "The impulse response needs at least 16 samples."
//   "The sample rate must be positive."
//   "The impulse response values must be finite."
//   "The impulse response is all zero - there is no energy to
//   integrate."
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>The Schroeder-family room-acoustics reading. NaN = an
    /// honest absence (the decay never reached the fitting range);
    /// +∞ = zero late energy.</summary>
    public sealed class RoomAcousticsResult
    {
        /// <summary>Early decay time, seconds (NaN = the curve never
        /// reached −10 dB).</summary>
        public double EdtSeconds = double.NaN;
        /// <summary>Reverberation time T20, seconds (NaN = the curve
        /// never reached −25 dB).</summary>
        public double T20Seconds = double.NaN;
        /// <summary>Reverberation time T30, seconds (NaN = the curve
        /// never reached −35 dB).</summary>
        public double Rt60Seconds = double.NaN;
        /// <summary>The 0..50 ms early-energy fraction (0..1).</summary>
        public double D50;
        /// <summary>The 0..80 ms early-energy fraction (0..1).</summary>
        public double D80;
        /// <summary>10·log10(early/late) at 50 ms (+∞ when the late
        /// energy is zero).</summary>
        public double C50Db = double.NaN;
        /// <summary>The same at 80 ms.</summary>
        public double C80Db = double.NaN;
        /// <summary>The Schroeder energy-decay curve, dB rel E(0),
        /// clamped at −240 dB.</summary>
        public double[] EnergyDecayDb = new double[0];
    }

    /// <summary>The Schroeder room-acoustics metrics off an impulse
    /// response.</summary>
    public static class RoomAcoustics
    {
        /// <summary>Analyze an impulse response.</summary>
        public static RoomAcousticsResult Analyze(double[] ir,
            double sampleRateHz)
        {
            if (ir == null || ir.Length < 16)
            {
                throw new ArgumentException(
                    "The impulse response needs at least 16 samples.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            for (int i = 0; i < ir.Length; i++)
            {
                if (double.IsNaN(ir[i]) || double.IsInfinity(ir[i]))
                {
                    throw new ArgumentException(
                        "The impulse response values must be finite.");
                }
            }
            int n = ir.Length;
            double e0 = 0;
            for (int i = 0; i < n; i++)
            {
                e0 += ir[i] * ir[i];
            }
            if (e0 <= 0)
            {
                throw new ArgumentException("The impulse response is "
                    + "all zero - there is no energy to integrate.");
            }

            var result = new RoomAcousticsResult();
            var energy = new double[n];
            double acc = 0;
            for (int i = n - 1; i >= 0; i--)
            {
                acc += ir[i] * ir[i];
                energy[i] = acc;
            }
            var curve = new double[n];
            for (int i = 0; i < n; i++)
            {
                if (energy[i] > 0)
                {
                    double db = 10.0 * Math.Log10(energy[i] / e0);
                    curve[i] = db > -240.0 ? db : -240.0;
                }
                else
                {
                    curve[i] = -240.0;
                }
            }
            result.EnergyDecayDb = curve;

            double t10 = Crossing(curve, sampleRateHz, -10.0);
            if (!double.IsNaN(t10))
            {
                result.EdtSeconds = 6.0 * t10;
            }
            double t5 = Crossing(curve, sampleRateHz, -5.0);
            double t25 = Crossing(curve, sampleRateHz, -25.0);
            double t35 = Crossing(curve, sampleRateHz, -35.0);
            if (!double.IsNaN(t5) && !double.IsNaN(t25))
            {
                result.T20Seconds = 3.0 * (t25 - t5);
            }
            if (!double.IsNaN(t5) && !double.IsNaN(t35))
            {
                result.Rt60Seconds = 2.0 * (t35 - t5);
            }

            double early50, late50, early80, late80;
            EarlyLate(ir, e0, sampleRateHz, 0.05, out early50,
                out late50);
            EarlyLate(ir, e0, sampleRateHz, 0.08, out early80,
                out late80);
            result.D50 = early50 / e0;
            result.D80 = early80 / e0;
            result.C50Db = late50 > 0
                ? 10.0 * Math.Log10(early50 / late50)
                : double.PositiveInfinity;
            result.C80Db = late80 > 0
                ? 10.0 * Math.Log10(early80 / late80)
                : double.PositiveInfinity;
            return result;
        }

        /// <summary>The first time the curve crosses below the level,
        /// linear between samples; NaN when it never does.</summary>
        private static double Crossing(double[] curve, double fs,
            double levelDb)
        {
            if (curve[0] <= levelDb)
            {
                return 0.0;
            }
            for (int i = 1; i < curve.Length; i++)
            {
                if (curve[i] <= levelDb)
                {
                    double span = curve[i - 1] - curve[i];
                    double frac = span > 0
                        ? (curve[i - 1] - levelDb) / span
                        : 0.0;
                    return (i - 1 + frac) / fs;
                }
            }
            return double.NaN;
        }

        private static void EarlyLate(double[] ir, double e0, double fs,
            double splitSeconds, out double early, out double late)
        {
            int k = (int)(splitSeconds * fs);
            if (k > ir.Length)
            {
                k = ir.Length;
            }
            early = 0;
            for (int i = 0; i < k; i++)
            {
                early += ir[i] * ir[i];
            }
            late = e0 - early;
        }
    }
}
