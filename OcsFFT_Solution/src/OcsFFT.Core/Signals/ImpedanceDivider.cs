// =====================================================================
// ENF OcsFFT — Core / Signals / ImpedanceDivider.cs
// ---------------------------------------------------------------------
// Convert a voltage divider transfer H = Vdut / Vin to impedance using
// an explicit, positive series resistor. H is not an S-parameter and the
// series resistor is not a Touchstone reference impedance.
// =====================================================================
using System;

namespace Enf.OcsFFT.Core.Signals
{
    public static class ImpedanceDivider
    {
        // The old LCR path silently clamped |1-H|^2 to this value and then
        // returned a false low impedance. Keep its existing numerical limit,
        // but refuse the result rather than fabricate a finite measurement.
        // This cutoff is not a calibrated instrument accuracy guarantee.
        public const double MinimumDenominatorSquared = 1e-9;

        /// <summary>Compute Z = Rref * H / (1-H), with H supplied as gain in
        /// dB and phase in degrees. Exactly zero response may be represented
        /// by gainDb = -Infinity; other non-finite values are refused. A
        /// transfer too close to H=1 is ill-conditioned under the existing
        /// 1e-9 denominator-squared limit and is refused, not clamped to a
        /// plausible-looking value. Rref is the physical divider resistor,
        /// NOT an RF port's Z0. No calibration or hardware accuracy is implied.</summary>
        public static Impedance FromTransfer(double gainDb, double phaseDeg, double referenceOhms)
        {
            if (double.IsNaN(gainDb) || double.IsPositiveInfinity(gainDb))
                throw new ArgumentOutOfRangeException("gainDb", "Gain must be finite or negative infinity for zero response.");
            if (double.IsNaN(phaseDeg) || double.IsInfinity(phaseDeg))
                throw new ArgumentOutOfRangeException("phaseDeg", "Phase must be finite.");
            if (double.IsNaN(referenceOhms) || double.IsInfinity(referenceOhms) || referenceOhms <= 0.0)
                throw new ArgumentOutOfRangeException("referenceOhms", "The series reference resistor must be positive and finite.");

            double gain = Math.Pow(10.0, gainDb / 20.0);
            if (double.IsInfinity(gain) || (gain == 0.0 && !double.IsNegativeInfinity(gainDb)))
                throw new ArgumentOutOfRangeException("gainDb", "The linear transfer magnitude is not representable.");
            double phase = (phaseDeg % 360.0) * (Math.PI / 180.0);
            double hr = gain * Math.Cos(phase);
            double hi = gain * Math.Sin(phase);
            double dr = 1.0 - hr;
            double di = -hi;
            double scale = Math.Max(Math.Abs(dr), Math.Abs(di));
            if (scale == 0.0)
                throw new ArgumentException("The divider transfer is H=1; impedance is undefined.", "gainDb");

            // Scale both parts of the complex division before squaring.
            // This avoids overflow for very large but finite transfer gains.
            double nr = dr / scale, ni = di / scale;
            double denominator = nr * nr + ni * ni;
            if (scale < Math.Sqrt(MinimumDenominatorSquared / denominator))
                throw new ArgumentException("The divider transfer is too close to H=1; the impedance estimate is ill-conditioned.", "gainDb");
            double ar = hr / scale, ai = hi / scale;
            double ratioRe = (ar * nr + ai * ni) / denominator;
            double ratioIm = (ai * nr - ar * ni) / denominator;
            double re = referenceOhms * ratioRe;
            double im = referenceOhms * ratioIm;
            if (double.IsNaN(re) || double.IsInfinity(re) || double.IsNaN(im) || double.IsInfinity(im)
                || (gain > 0.0 && re == 0.0 && im == 0.0))
                throw new ArgumentException("The impedance cannot be represented faithfully as finite values.", "gainDb");
            var result = new Impedance { ReOhms = re, ImOhms = im };
            if (double.IsInfinity(result.MagnitudeOhms))
                throw new ArgumentException("The impedance magnitude exceeds the finite numeric range.", "gainDb");
            return result;
        }
    }
}
