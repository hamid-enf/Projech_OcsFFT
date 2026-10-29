// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureZoomRange.cs
// Select only observed samples from the currently displayed file window.
// =====================================================================
using System;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>
    /// A file Zoom selects an inclusive pair of retained sample indices and
    /// returns a half-open slice. It does not reconstruct missing samples or
    /// assert that unreported loss did not occur. Cursor times use the same
    /// local X origin and rate as the displayed full-rate file window.
    /// </summary>
    public static class CaptureZoomRange
    {
        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>
        /// Select the centre eighth (at least 32 samples, or the whole window
        /// when shorter) unless the time cursors are enabled. For cursors,
        /// clip their ordered times to the observed first/last sample, round
        /// each to the nearest sample, and include both endpoints. Ties round
        /// away from zero. Invalid geometry or fewer than two selected
        /// samples is refused with a reason; no unchecked float-to-int cast is
        /// used. Cursor values are ignored when cursors are disabled.
        /// </summary>
        public static bool TrySelect(int sampleCount, double sampleRateHz, double t0Seconds,
            bool useCursors, double cursorA, double cursorB,
            out int start, out int length, out string refusal)
        {
            start = 0;
            length = 0;
            refusal = null;
            if (sampleCount < 2)
            {
                refusal = "The current window has fewer than two samples.";
                return false;
            }
            if (!IsFinite(sampleRateHz) || sampleRateHz <= 0 || !IsFinite(t0Seconds))
            {
                refusal = "The file window has an invalid sample rate or time origin.";
                return false;
            }
            double lastTime = t0Seconds + (sampleCount - 1) / sampleRateHz;
            if (!IsFinite(lastTime) || lastTime <= t0Seconds)
            {
                refusal = "The file window's time axis is not representable.";
                return false;
            }
            if (!useCursors)
            {
                length = Math.Min(sampleCount, Math.Max(32, sampleCount / 8));
                start = (sampleCount - length) / 2;
                return true;
            }
            if (!IsFinite(cursorA) || !IsFinite(cursorB))
            {
                refusal = "Cursor times must be finite.";
                return false;
            }
            double low = Math.Min(cursorA, cursorB);
            double high = Math.Max(cursorA, cursorB);
            if (high < t0Seconds || low > lastTime)
            {
                refusal = "Both cursors lie outside the current file window.";
                return false;
            }
            low = Math.Max(low, t0Seconds);
            high = Math.Min(high, lastTime);
            double firstPosition = (low - t0Seconds) * sampleRateHz;
            double lastPosition = (high - t0Seconds) * sampleRateHz;
            if (!IsFinite(firstPosition) || !IsFinite(lastPosition))
            {
                refusal = "Cursor positions cannot be represented on the sample grid.";
                return false;
            }
            // Clamp before conversion, not after: an unchecked cast of an
            // out-of-range double has implementation-dependent results.
            firstPosition = Math.Max(0, Math.Min(sampleCount - 1.0, firstPosition));
            lastPosition = Math.Max(0, Math.Min(sampleCount - 1.0, lastPosition));
            int first = (int)Math.Round(firstPosition, MidpointRounding.AwayFromZero);
            int last = (int)Math.Round(lastPosition, MidpointRounding.AwayFromZero);
            if (last <= first)
            {
                refusal = "The cursor span contains fewer than two sample positions.";
                return false;
            }
            start = first;
            length = last - first + 1;
            return true;
        }
    }
}
