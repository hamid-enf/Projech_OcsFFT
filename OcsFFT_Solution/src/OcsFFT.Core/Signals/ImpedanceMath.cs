// =====================================================================
// ENF OcsFFT — Core / Signals / ImpedanceMath.cs
// ---------------------------------------------------------------------
// R196 (batch 6 of the scan harvest, gap B2): THE IMPEDANCE/LCR VIEW'S
// ENGINE — the scan's finding: WaveForms ships an Impedance analyzer,
// Red Pitaya an LCR app; our power pack already does V/I math — this
// is the domain skin's math half. HONEST SCOPE (stated in the window):
// the model-side values are COMPUTED from the R/L/C you set (the demo
// DUTs); a real measurement needs a real reference resistor — the
// FromVI half carries the per-bin V/I division that a two-channel
// capture feeds.
//
// THE CONTRACT (the twin of mirror_r196.py's Z pins):
//   * Z of a resistor is exactly R at every frequency (phase 0);
//   * Z_L = j*2*pi*f*L, Z_C = -j/(2*pi*f*C) — the pure reactances;
//   * the series RLC at resonance f0 = 1/(2*pi*sqrt(L*C)) reads
//     exactly R (the reactances cancel — the definition), capacitive
//     below, inductive above;
//   * FromVI: Z = V/I per bin (the complex division) — the current
//     must be non-zero at the asked bin;
//   * SeriesModel: R + X, and X read back as an equivalent L (X > 0)
//     or C (X < 0) — exact for a PURE component (a mixed RLC reads
//     its NET reactance as one equivalent part, stated in the UI).
//
// Refusals (ArgumentException, the messages exact — mirror Z5):
//   "re/im must have equal length."
//   "The sample rate must be positive."
//   "The bin index is outside the spectrum."
//   "The impedance needs a non-zero current bin."
//   "The component values must be positive."  (the model builders)
//   "The frequency must be positive."
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One impedance reading (a complex value in ohms).</summary>
    public struct Impedance
    {
        /// <summary>The resistive part, ohms.</summary>
        public double ReOhms;
        /// <summary>The reactive part, ohms (positive = inductive).</summary>
        public double ImOhms;

        /// <summary>|Z| in ohms.</summary>
        public double MagnitudeOhms
        {
            get
            {
                // Scale before squaring: finite large/small components must
                // not turn into an infinite or zero magnitude prematurely.
                double re = Math.Abs(ReOhms), im = Math.Abs(ImOhms);
                if (double.IsNaN(re) || double.IsNaN(im)) return double.NaN;
                double largest = Math.Max(re, im), smallest = Math.Min(re, im);
                if (double.IsInfinity(largest) || largest == 0.0) return largest;
                double ratio = smallest / largest;
                return largest * Math.Sqrt(1.0 + ratio * ratio);
            }
        }

        /// <summary>The phase in degrees, (-180, +180].</summary>
        public double PhaseDeg
        {
            get
            {
                if (ReOhms == 0 && ImOhms == 0)
                {
                    return 0;
                }
                double deg = Math.Atan2(ImOhms, ReOhms) * 180.0
                    / Math.PI;
                if (deg <= -180.0)
                {
                    deg += 360.0;   // the house wrap convention (-180, 180]
                }
                return deg;
            }
        }
    }

    /// <summary>The impedance math: the RLC models, the per-bin V/I
    /// division and the series-model readout.</summary>
    public static class ImpedanceMath
    {
        /// <summary>Z of a resistor — exactly R at every frequency.</summary>
        public static Impedance Resistor(double ohms)
        {
            RequirePositive(ohms, "The component values must be positive.");
            var z = new Impedance();
            z.ReOhms = ohms;
            z.ImOhms = 0;
            return z;
        }

        /// <summary>Z of an inductor: j·2πfL.</summary>
        public static Impedance Inductor(double henries,
            double frequencyHz)
        {
            RequirePositive(henries, "The component values must be positive.");
            RequirePositive(frequencyHz, "The frequency must be positive.");
            var z = new Impedance();
            z.ReOhms = 0;
            z.ImOhms = 2.0 * Math.PI * frequencyHz * henries;
            return z;
        }

        /// <summary>Z of a capacitor: −j/(2πfC).</summary>
        public static Impedance Capacitor(double farads,
            double frequencyHz)
        {
            RequirePositive(farads, "The component values must be positive.");
            RequirePositive(frequencyHz, "The frequency must be positive.");
            var z = new Impedance();
            z.ReOhms = 0;
            z.ImOhms = -1.0 / (2.0 * Math.PI * frequencyHz * farads);
            return z;
        }

        /// <summary>Z of a series RLC — R + j(ωL − 1/ωC).</summary>
        public static Impedance SeriesRlc(double ohms, double henries,
            double farads, double frequencyHz)
        {
            RequirePositive(ohms, "The component values must be positive.");
            RequirePositive(henries, "The component values must be positive.");
            RequirePositive(farads, "The component values must be positive.");
            RequirePositive(frequencyHz, "The frequency must be positive.");
            var z = new Impedance();
            z.ReOhms = ohms;
            z.ImOhms = 2.0 * Math.PI * frequencyHz * henries
                - 1.0 / (2.0 * Math.PI * frequencyHz * farads);
            return z;
        }

        /// <summary>The resonance of a series LC — 1/(2π√(LC)),
        /// where the reactances cancel and |Z| = R exactly.</summary>
        public static double SeriesResonanceHz(double henries,
            double farads)
        {
            RequirePositive(henries, "The component values must be positive.");
            RequirePositive(farads, "The component values must be positive.");
            return 1.0 / (2.0 * Math.PI * Math.Sqrt(henries * farads));
        }

        /// <summary>The per-bin impedance from the V and I spectra:
        /// Z = V/I (the complex division). The full-N or one-sided
        /// N/2+1 prefix convention (SpectrumPresets.ResolveBins).</summary>
        public static Impedance FromVI(double[] vRe, double[] vIm,
            double[] iRe, double[] iIm, double sampleRateHz,
            int binIndex, out double frequencyHz)
        {
            frequencyHz = 0;
            if (vRe == null || vIm == null || iRe == null || iIm == null
                || vRe.Length != vIm.Length || iRe.Length != iIm.Length
                || vRe.Length != iRe.Length || vRe.Length < 4)
            {
                throw new ArgumentException(
                    "re/im must have equal length.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (binIndex < 0 || binIndex >= vRe.Length)
            {
                throw new ArgumentException(
                    "The bin index is outside the spectrum.");
            }
            double iMag = Math.Sqrt(
                iRe[binIndex] * iRe[binIndex]
                + iIm[binIndex] * iIm[binIndex]);
            if (iMag == 0)
            {
                throw new ArgumentException(
                    "The impedance needs a non-zero current bin.");
            }
            int length = vRe.Length;
            int n;
            if (Fft.FftEngine.IsPowerOfTwo(length))
            {
                n = length;
            }
            else
            {
                n = 2 * (length - 1);
            }
            frequencyHz = binIndex * sampleRateHz / n;

            // the complex division (a+jb)/(c+jd)
            double a = vRe[binIndex], b = vIm[binIndex];
            double c = iRe[binIndex], d = iIm[binIndex];
            double den = c * c + d * d;
            var z = new Impedance();
            z.ReOhms = (a * c + b * d) / den;
            z.ImOhms = (b * c - a * d) / den;
            return z;
        }

        /// <summary>The series-model readout: R and X, and X read back
        /// as an equivalent inductance (X > 0) or capacitance
        /// (X &lt; 0) — exact for a pure component.</summary>
        public static void SeriesModel(Impedance z, double frequencyHz,
            out double equivalentHenries, out double equivalentFarads)
        {
            RequirePositive(frequencyHz, "The frequency must be positive.");
            equivalentHenries = 0;
            equivalentFarads = 0;
            if (z.ImOhms > 0)
            {
                equivalentHenries = z.ImOhms
                    / (2.0 * Math.PI * frequencyHz);
            }
            else if (z.ImOhms < 0)
            {
                equivalentFarads = -1.0 / (2.0 * Math.PI * frequencyHz
                    * z.ImOhms);
            }
        }

        private static void RequirePositive(double value, string message)
        {
            if (!(value > 0) || double.IsNaN(value)
                || double.IsInfinity(value))
            {
                throw new ArgumentException(message);
            }
        }
    }
}
