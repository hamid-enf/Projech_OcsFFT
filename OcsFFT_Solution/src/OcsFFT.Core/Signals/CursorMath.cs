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
//   * A single-sample window reads only at its exact position.
//   * DeltaSeconds = |B - A| (order-independent, always positive);
//     DeltaFrequencyHz = 1/Δt, null when the cursors coincide (Δt = 0).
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
            if (n == 1) return t == x0 ? ys[0] : (double?)null;
            if (dx <= 0)
            {
                throw new ArgumentException("Grid spacing dx must be positive (got " + dx + ").");
            }

            // S11-04 (the V2 audit's NaN item): a non-finite t passed the
            // range check ((int)NaN is undefined) and indexed with garbage —
            // the cursor box's NaN parse crashed the readout.
            if (double.IsNaN(t) || double.IsInfinity(t)) return null;
            double xEnd = x0 + (n - 1) * dx;
            if (t < x0 || t > xEnd) return null;

            double pos = (t - x0) / dx;
            int i = (int)pos;                       // pos >= 0 here, so truncation == floor
            if (i >= n - 1) return ys[n - 1];       // t at (or epsilon past) the last grid point
            double frac = pos - i;
            return ys[i] * (1.0 - frac) + ys[i + 1] * frac;
        }

        /// <summary>Cursor-pair time difference |b - a| (order-independent).</summary>
        public static double DeltaSeconds(double a, double b)
        {
            return Math.Abs(b - a);
        }

        /// <summary>1/|b - a| in Hz; null when the cursors coincide (Δt = 0).</summary>
        public static double? DeltaFrequencyHz(double a, double b)
        {
            double dt = Math.Abs(b - a);
            return dt > 0 ? 1.0 / dt : (double?)null;
        }

        /// <summary>Cursor-pair voltage difference |d - c| (order-independent).</summary>
        public static double DeltaVolts(double c, double d)
        {
            return Math.Abs(d - c);
        }
    }
}
