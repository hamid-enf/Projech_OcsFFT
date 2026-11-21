// =====================================================================
// ENF OcsFFT — Core / Signals / TouchstoneOnePort.cs
// A deliberately limited Touchstone 1.x S11 export derived from Z.
// =====================================================================
using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The provenance of the impedance result, not a calibration claim.</summary>
    public enum ImpedanceSweepOrigin
    {
        Unspecified = 0,
        Model = 1,
        HardwareDividerEstimate = 2
    }

    /// <summary>A dimensionless, rectangular one-port reflection coefficient.</summary>
    public struct OnePortReflection
    {
        public double Real;
        public double Imaginary;
    }

    /// <summary>
    /// Formats a single-port S11 file from a complex impedance sweep and an
    /// explicit, positive real port reference. This is not an S21 export or
    /// an RF calibration. The caller must not mutate the input while formatting.
    /// </summary>
    public static class TouchstoneOnePort
    {
        // This formatter builds one complete string before a caller opens a
        // file; bound its memory independently of the UI's 121-point sweep.
        public const int MaximumPoints = 100000;

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>S11 = (Z - Z0) / (Z + Z0), for real positive Z0.</summary>
        public static OnePortReflection FromImpedance(Impedance impedance, double referenceOhms)
        {
            if (!Finite(referenceOhms) || referenceOhms <= 0)
                throw new ArgumentOutOfRangeException("referenceOhms", "The port Z0 must be finite and positive.");
            double resistance = impedance.ReOhms, reactance = impedance.ImOhms;
            if (!Finite(resistance) || !Finite(reactance))
                throw new ArgumentException("Both impedance components must be finite.", "impedance");

            // Scale first, but perform the cancellation-prone sums BEFORE
            // scaling where they cannot overflow. This retains precision both
            // around a match (R = Z0) and around the pole (R = -Z0).
            double scale = Math.Max(referenceOhms, Math.Max(Math.Abs(resistance), Math.Abs(reactance)));
            double r = resistance / scale, x = reactance / scale, z0 = referenceOhms / scale;
            double numeratorRe = resistance >= 0 ? (resistance - referenceOhms) / scale : r - z0;
            double denominatorRe = resistance < 0 ? (resistance + referenceOhms) / scale : r + z0;
            double denominatorScale = Math.Max(Math.Abs(denominatorRe), Math.Abs(x));
            if (denominatorScale == 0)
                throw new ArgumentException("S11 is undefined at Z = -Z0, or the denominator is not representable.", "impedance");

            double dr = denominatorRe / denominatorScale, di = x / denominatorScale;
            double denominator = dr * dr + di * di;
            double real = ((numeratorRe * dr + x * di) / denominator) / denominatorScale;
            // Im(S11) = 2 Z0 X / |Z + Z0|^2. Do not subtract two
            // nearly equal products: that would erase small reactance.
            double imaginary = ((2.0 * z0 * di) / denominator) / denominatorScale;
            if (!Finite(real) || !Finite(imaginary))
                throw new ArgumentException("S11 is outside the finite numeric range.", "impedance");
            return new OnePortReflection { Real = real, Imaginary = imaginary };
        }

        /// <summary>
        /// Returns an ASCII-only Touchstone 1.x subset: Hz, S, RI, one port,
        /// CRLF, and one strictly increasing frequency per row. All rows are
        /// validated before the complete string is returned. DC is permitted.
        /// </summary>
        public static string Format(double[] frequenciesHz, Impedance[] impedances,
            double referenceOhms, ImpedanceSweepOrigin origin)
        {
            if (!Finite(referenceOhms) || referenceOhms <= 0)
                throw new ArgumentOutOfRangeException("referenceOhms", "The port Z0 must be finite and positive.");
            if (origin != ImpedanceSweepOrigin.Model && origin != ImpedanceSweepOrigin.HardwareDividerEstimate)
                throw new ArgumentException("The impedance sweep origin must be explicit.", "origin");
            if (frequenciesHz == null) throw new ArgumentNullException("frequenciesHz");
            if (impedances == null) throw new ArgumentNullException("impedances");
            if (frequenciesHz.Length == 0 || frequenciesHz.Length != impedances.Length
                || frequenciesHz.Length > MaximumPoints)
                throw new ArgumentException("The sweep must contain 1 to "
                    + MaximumPoints.ToString(CultureInfo.InvariantCulture) + " paired points.");

            // Snapshot the values used for the complete output. The UI invokes
            // this on its thread with provenance from the published sweep.
            var frequencies = (double[])frequenciesHz.Clone();
            var input = (Impedance[])impedances.Clone();
            var reflections = new OnePortReflection[input.Length];
            for (int i = 0; i < input.Length; i++)
            {
                double frequency = frequencies[i];
                if (!Finite(frequency) || frequency < 0 || (i > 0 && frequency <= frequencies[i - 1]))
                    throw new ArgumentException("Frequencies must be finite, nonnegative, and strictly increasing.", "frequenciesHz");
                try { reflections[i] = FromImpedance(input[i], referenceOhms); }
                catch (ArgumentException ex)
                {
                    throw new ArgumentException("Impedance point " + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + " cannot be exported: " + ex.Message, "impedances", ex);
                }
            }

            var text = new StringBuilder();
            text.Append("! ENF Instrument Studio: S11 computed from complex impedance, not raw FRA gain.\r\n");
            if (origin == ImpedanceSweepOrigin.Model)
                text.Append("! Source: simulated impedance model; not a hardware measurement.\r\n");
            else
                text.Append("! Source: hardware LCR divider impedance estimate.\r\n");
            text.Append("! No S-parameter port calibration or reference-plane correction is implied.\r\n");
            text.Append("! Port Z0 is independent of the LCR divider reference resistor.\r\n");
            text.Append("# Hz S RI R ").Append(Number(referenceOhms)).Append("\r\n");
            text.Append("! frequency_hz S11_real S11_imaginary\r\n");
            for (int i = 0; i < input.Length; i++)
            {
                text.Append(Number(frequencies[i])).Append(' ')
                    .Append(Number(reflections[i].Real)).Append(' ')
                    .Append(Number(reflections[i].Imaginary)).Append("\r\n");
            }
            return text.ToString();
        }

        private static string Number(double value)
        {
            // G17 round-trips binary64 on .NET Framework as well as newer .NET.
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
    }
}
