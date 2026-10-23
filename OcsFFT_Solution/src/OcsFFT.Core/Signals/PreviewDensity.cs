// =====================================================================
// ENF OcsFFT — Core / Signals / PreviewDensity.cs
// ---------------------------------------------------------------------------
// R170b — the Digital Output preview's SAMPLE GRID, one home.
//
// His bench, second report: the left part of a repeat was right, the right
// part collapsed into a ramp toward 0/1, and only a refresh or a resize put
// it back. Two independent facts produced that:
//
//   * the CHART emitted the capture for the PREVIOUS axis window and then
//     joined its last sample to the capture's end with one straight line
//     (fixed in DigitalLaneChart.EmitLanesForRange);
//   * the GRID was a divisor of the window with a flat 131,072-sample cap,
//     so a long window (a low carrier, sixteen repeats) marched through the
//     design thousands of ticks per sample: the square degenerated.
//
// THE LAW, here: the step is chosen from the FASTEST edge — sixteen samples
// per fastest carrier period, an INTEGER number of timer ticks each — and it
// doubles only until the payload fits the ceiling. A period shorter than the
// step is refused by the caller (it cannot be drawn honestly), and the last
// partial period is < 1/16 of a period, i.e. below one pixel at any zoom.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R170b: the preview's sample grid — the fastest edge decides.</summary>
    public static class PreviewDensity
    {
        /// <summary>Samples per FASTEST carrier period (eight per half).</summary>
        public const int SamplesPerPeriod = 16;

        /// <summary>The payload ceiling; the lane chart pools above it.</summary>
        public const int MaxPoints = 131072;

        /// <summary>The smallest sample count a preview can be legible at.</summary>
        public const int MinPoints = 2;

        /// <summary>The integer tick step: max(1, round(fastest / 16)),
        /// doubled until <paramref name="windowWhole"/> / step fits the
        /// ceiling. A non-positive fastest falls back to the window itself
        /// (a design with no solvable carrier still previews).</summary>
        public static long StepFor(long windowWhole, double fastestTicks)
        {
            long span = windowWhole > 0 ? windowWhole : 1;
            double fastest = fastestTicks > 0 ? fastestTicks : span;
            long step = (long)Math.Max(1.0, Math.Round(fastest / SamplesPerPeriod));
            if (step < 1) step = 1;
            // the doubling passes the ceiling, it never lands on a step that
            // would truncate the shape (16 -> 32 -> 64 ... is exact for a
            // carrier whose period is a multiple of the sample step)
            while (span / step > MaxPoints) step *= 2;
            return step;
        }

        /// <summary>The sample count for a step: the whole window, rounded
        /// UP, never fewer than two points (a line needs two).</summary>
        public static int CountFor(long windowWhole, long step)
        {
            long span = windowWhole > 0 ? windowWhole : 1;
            long s = step > 0 ? step : 1;
            long n = (span + s - 1) / s;
            if (n < MinPoints) n = MinPoints;
            if (n > int.MaxValue) n = int.MaxValue;
            return (int)n;
        }

        /// <summary>Samples that land inside one period of the given length
        /// (16 at the fastest carrier, more for the slower ones — the point
        /// of choosing the step from the FASTEST edge).</summary>
        public static double SamplesPer(long step, double periodTicks)
        {
            if (step <= 0 || !(periodTicks > 0)) return 0.0;
            return periodTicks / step;
        }

        /// <summary>Is the grid fine enough to draw this period at all? The
        /// window says so out loud instead of drawing a decoy square.</summary>
        public static bool CanDraw(long step, double periodTicks)
        {
            return SamplesPer(step, periodTicks) >= 2.0;
        }
    }
}
