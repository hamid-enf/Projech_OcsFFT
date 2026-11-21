// =====================================================================
// ENF OcsFFT — Core / Signals / CursorMath.cs
// ---------------------------------------------------------------------------
// Stage 4.4: scope cursor readout math. The UI (charting façade) owns the
// draggable cursor lines; the MATH lives here so it is self-tested like
// every other Core behaviour.
//
// Semantics (documented + mirror-verified, see CursorMathTests):
//   * The waveform under a cursor is a UNIFORM grid x0 + i*dx (the drawn
//     trace: samples spaced 1/fs — or stride/fs in decimated static
//     views). ValueAt is O(1): index = (t - x0) / dx, linear interpolation
//     between the two bracketing samples (DSO-style tracking readout).
//   * Honesty rule: a cursor at a time with NO data reads null — before
//     the first sample, after the last sample, or on an empty window.
//     Endpoints themselves are readable (inclusive grid).
//   * A single-sample window reads only at its exact finite position.
//     A gap/invalid sample or a non-finite interpolation is no reading;
//     an exact finite sample is valid even if the NEXT sample is a gap.
//   * DeltaSeconds = |B - A| (order-independent, always positive for
//     finite coordinates); DeltaFrequencyHz = 1/Δt, null when the cursors
//     coincide or the reciprocal is not a finite positive number.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Cursor readout math on uniform sample grids. All members are pure.
    /// </summary>
    public static class CursorMath
    {
        /// <summary>
        /// Waveform value at time t on the uniform grid x0 + i*dx.
        /// Linear interpolation between bracketing samples; inclusive at
        /// both endpoints; null when t is outside the window, the window
        /// is empty, or (single-sample window) t is not the sample's own
        /// position.
        /// </summary>
        public static double? ValueAt(double x0, double dx, double[] ys, double t)
        {
            if (ys == null) throw new ArgumentNullException("ys");
            int n = ys.Length;
            if (n == 0) return null;
            if (n > 1 && (!(dx > 0) || !IsFinite(dx)))
                throw new ArgumentException("Grid spacing dx must be positive and finite (got " + dx + ").");
            if (!IsFinite(t) || !IsFinite(x0)) return null;
            if (n == 1) return t == x0 && IsFinite(ys[0]) ? ys[0] : (double?)null;
            double xEnd = x0 + (n - 1) * dx;
            if (!IsFinite(xEnd) || t < x0 || t > xEnd) return null;

            double pos = (t - x0) / dx;
            // A huge finite range can overflow the subtraction. Never cast
            // Infinity/NaN to an arbitrary array index.
            if (!IsFinite(pos) || pos < 0) return null;
            int i = (int)pos;                       // pos >= 0 here, so truncation == floor
            if (i >= n - 1) return IsFinite(ys[n - 1]) ? ys[n - 1] : (double?)null;
            double frac = pos - i;
            // At an EXACT finite sample, an invalid NEXT sample must not
            // poison the cursor. Between samples, BOTH sides must exist.
            if (!IsFinite(ys[i])) return null;
            if (frac == 0) return ys[i];
            if (!IsFinite(ys[i + 1])) return null;
            double value = ys[i] * (1.0 - frac) + ys[i + 1] * frac;
            return IsFinite(value) ? value : (double?)null;
        }

        /// <summary>Cursor-pair time difference |b - a| (order-independent).</summary>
        public static double DeltaSeconds(double a, double b)
        {
            return Math.Abs(b - a);
        }

        /// <summary>1/|b - a| in Hz; null when the cursors coincide (Δt = 0).</summary>
        public static double? DeltaFrequencyHz(double a, double b)
        {
            if (!IsFinite(a) || !IsFinite(b)) return null;
            double dt = Math.Abs(b - a);
            if (!(dt > 0) || !IsFinite(dt)) return null;
            double hz = 1.0 / dt;
            return hz > 0 && IsFinite(hz) ? hz : (double?)null;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>Cursor-pair voltage difference |d - c| (order-independent).</summary>
        public static double DeltaVolts(double c, double d)
        {
            return Math.Abs(d - c);
        }
    }
}
