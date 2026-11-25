// R677: LANE MARKS — the two options the owner named by hand when he set
// the replacement of the Digital Output chart as the first task of the
// new phase: "the centre dashed lines, the end/stop markers, and every
// other option it carries."
//
// Both exist in the vendor control (SciChart) as ANNOTATION OBJECTS: a
// VerticalLineAnnotation per loop boundary, and for the data end a
// VerticalLineAnnotation + a BoxAnnotation + a TextAnnotation. That is
// three retained visual trees rebuilt whenever the design changes, and
// it is why the vendor chart cannot be driven at capture rate.
//
// Here they are GEOMETRY, computed per frame from the view and thrown
// away. Nothing is retained, so there is nothing to rebuild, and the
// same call is correct at any zoom: the marks are functions of TIME, so
// they cannot drift the way the labels did before this same round.
//
// WHAT IS REPRODUCED, measured from the vendor's own code rather than
// guessed (DigitalLaneChart.xaml.cs SetLoopMarks :4066, SetDataEnd
// :3921, NoDataPadFraction :3908):
//
//   loop marks   dashed verticals at loopSeconds * i for i in 1..count-1
//                dash {2,4}, #66C8C8C8, 1.0 thick. A non-positive loop
//                or fewer than two repetitions draws nothing -- a line
//                on the data's own end is the END marker's job.
//
//   data end     dashed vertical at the end time, dash {4,3}, #F04A4A,
//                1.5 thick; a translucent NO-DATA band #2AF04A4A from
//                there to MaxViewSeconds = end * 1.06; and the label
//                ("END OF DATA" by default) right-anchored at the band's
//                far edge so it stays inside the band at every zoom.
//
// WHAT IS BETTER. The vendor emits every loop mark it is given, so a
// long design at a wide zoom builds hundreds of annotations that land on
// the same pixel column -- the owner has seen that chart go to treacle.
// Here the marks are CULLED to the view and then THINNED: if consecutive
// marks would fall closer together than MinMarkSpacingPx they are
// decimated by a whole stride, so the pattern stays regular (every 2nd,
// every 5th, ...) instead of collapsing into a grey wash. The stride is
// reported, so the chart can say "every 10th loop" rather than lie about
// what the user is looking at.
//
// Pure static arithmetic: no WPF type appears here, so the mirror can
// execute this file directly and the numbers in the law are the numbers
// the product uses.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Geometry for the Digital Output chart's loop marks and
    /// end-of-data marker. All inputs are seconds and pixels; all
    /// outputs are pixels in the plot rectangle's own space.</summary>
    public static class NativeLaneMarks
    {
        /// <summary>The vendor's pad beyond the data end, kept to the
        /// digit so a view saved against the vendor chart restores to the
        /// same window here.</summary>
        public const double NoDataPadFraction = 0.06;

        /// <summary>Closer than this and consecutive loop marks are
        /// decimated rather than overdrawn.</summary>
        public const double MinMarkSpacingPx = 6.0;

        /// <summary>Hard ceiling on marks emitted in one frame. The
        /// thinning stride is chosen to respect it, so a pathological
        /// loop/zoom combination costs a bounded amount of work.</summary>
        public const int MaxMarksPerFrame = 256;

        /// <summary>Where the no-data zone ends: the view can never be
        /// panned past this. Zero when no data end is declared.</summary>
        public static double MaxViewSeconds(double dataEndSeconds)
        {
            if (!IsUsable(dataEndSeconds) || dataEndSeconds <= 0.0) return 0.0;
            return dataEndSeconds * (1.0 + NoDataPadFraction);
        }

        /// <summary>Project a time onto the plot's x axis. Unclipped on
        /// purpose: a mark's position is a fact about the capture, and
        /// clipping is the renderer's business (R677 -- the drifting
        /// labels were born of mixing the two).</summary>
        public static double ProjectX(double time, double viewStart, double viewSpan,
            double plotLeft, double plotWidth)
        {
            if (viewSpan <= 0.0 || plotWidth <= 0.0) return plotLeft;
            return plotLeft + (time - viewStart) / viewSpan * plotWidth;
        }

        /// <summary>The stride to draw loop marks at, so that no two
        /// drawn marks are closer than MinMarkSpacingPx and no more than
        /// MaxMarksPerFrame are emitted. Always at least 1.</summary>
        public static int LoopStride(double loopSeconds, double viewSpan,
            double plotWidth, int count)
        {
            if (!IsUsable(loopSeconds) || loopSeconds <= 0.0) return 1;
            if (viewSpan <= 0.0 || plotWidth <= 0.0) return 1;
            double pxPerLoop = loopSeconds / viewSpan * plotWidth;
            int stride = 1;
            if (pxPerLoop > 0.0 && pxPerLoop < MinMarkSpacingPx)
            {
                stride = (int)Math.Ceiling(MinMarkSpacingPx / pxPerLoop);
            }
            if (stride < 1) stride = 1;
            // Respect the ceiling too: with a huge count even a thinned
            // pattern can overrun, so widen the stride until it fits.
            //
            // Written in DOUBLES on purpose. "(count - 1) / stride" would
            // be integer division in C# and real division in the mirror
            // that executes this file, and a law proved against a
            // different arithmetic than the product runs is worth
            // nothing. Floor() says what is meant in one arithmetic only.
            if (count > 1)
            {
                double emitted = Math.Floor((count - 1.0) / stride);
                if (emitted > MaxMarksPerFrame)
                {
                    stride = (int)Math.Ceiling((count - 1.0) / MaxMarksPerFrame);
                    if (stride < 1) stride = 1;
                }
            }
            return stride;
        }

        /// <summary>How many loop marks a call will actually draw, after
        /// culling to the view and thinning. Lets a caller size a buffer
        /// and lets a test state an exact quantity rather than a bound.</summary>
        public static int LoopMarkCount(double loopSeconds, int count,
            double viewStart, double viewSpan, double plotWidth)
        {
            int stride = LoopStride(loopSeconds, viewSpan, plotWidth, count);
            int drawn = 0;
            for (int i = stride; i < count; i += stride)
            {
                double t = loopSeconds * i;
                if (TimeInView(t, viewStart, viewSpan)) drawn++;
            }
            return drawn;
        }

        /// <summary>The i'th loop boundary's time, or NaN when the inputs
        /// cannot produce one. Index is the raw repetition number, not
        /// the thinned ordinal, so a caller can label a mark honestly.</summary>
        public static double LoopMarkTime(double loopSeconds, int index)
        {
            if (!IsUsable(loopSeconds) || loopSeconds <= 0.0) return double.NaN;
            if (index < 1) return double.NaN;
            return loopSeconds * index;
        }

        /// <summary>Whether loop marks should be drawn at all. The vendor
        /// rule, kept exactly: a non-positive loop or a single repetition
        /// draws nothing.</summary>
        public static bool LoopMarksEnabled(double loopSeconds, int count)
        {
            return IsUsable(loopSeconds) && loopSeconds > 0.0 && count >= 2;
        }

        /// <summary>Whether a time falls inside the view window.</summary>
        public static bool TimeInView(double time, double viewStart, double viewSpan)
        {
            if (!IsUsable(time) || viewSpan <= 0.0) return false;
            return time >= viewStart && time <= viewStart + viewSpan;
        }

        /// <summary>The no-data band in pixels: from the data end to the
        /// pad edge, intersected with the plot. Returns false when there
        /// is no data end, or when the band is entirely off screen.</summary>
        public static bool TryNoDataBand(double dataEndSeconds, double viewStart,
            double viewSpan, double plotLeft, double plotWidth,
            out double bandLeft, out double bandWidth)
        {
            bandLeft = 0.0;
            bandWidth = 0.0;
            if (!IsUsable(dataEndSeconds) || dataEndSeconds <= 0.0) return false;
            if (viewSpan <= 0.0 || plotWidth <= 0.0) return false;
            double x0 = ProjectX(dataEndSeconds, viewStart, viewSpan, plotLeft, plotWidth);
            double x1 = ProjectX(MaxViewSeconds(dataEndSeconds), viewStart, viewSpan,
                plotLeft, plotWidth);
            double plotRight = plotLeft + plotWidth;
            if (x0 < plotLeft) x0 = plotLeft;
            if (x1 > plotRight) x1 = plotRight;
            if (x1 <= x0) return false;
            bandLeft = x0;
            bandWidth = x1 - x0;
            return true;
        }

        /// <summary>Where the END label's right edge belongs: the band's
        /// far edge, clamped into the plot so the text is never pushed
        /// out of sight by a zoom. The caller subtracts the text width.</summary>
        public static double EndLabelRight(double dataEndSeconds, double viewStart,
            double viewSpan, double plotLeft, double plotWidth)
        {
            if (!IsUsable(dataEndSeconds) || dataEndSeconds <= 0.0) return plotLeft;
            double x = ProjectX(MaxViewSeconds(dataEndSeconds), viewStart, viewSpan,
                plotLeft, plotWidth);
            double plotRight = plotLeft + plotWidth;
            if (x > plotRight) x = plotRight;
            if (x < plotLeft) x = plotLeft;
            return x;
        }

        /// <summary>The vendor's view clamp: no view may extend past the
        /// no-data pad. Returns the corrected window start.</summary>
        public static double ClampViewStart(double viewStart, double viewSpan,
            double dataEndSeconds)
        {
            double max = MaxViewSeconds(dataEndSeconds);
            if (max <= 0.0 || viewSpan <= 0.0) return viewStart;
            if (viewStart + viewSpan > max) viewStart = max - viewSpan;
            if (viewStart < 0.0) viewStart = 0.0;
            return viewStart;
        }

        /// <summary>R678: where lane row r lives inside the plot.
        ///
        /// <para>This is the ONE place the lane stack is turned into
        /// pixels. The renderer draws the trace there, and the host's
        /// name rail places the channel label there, so a name cannot
        /// drift from the signal it names -- not because two pieces of
        /// code were written to agree, but because there is only one
        /// piece of code.</para>
        ///
        /// <para>False means "nothing to place": no plot, no rows, or
        /// the row is scrolled out of the lane window. A caller that
        /// gets false must draw NOTHING rather than fall back to a
        /// guess, which is how the rail came to be a uniform grid over
        /// the whole control in the first place.</para></summary>
        public static bool TryRowBand(double plotTop, double plotHeight,
            double windowStart, double windowSpan, int row,
            out double top, out double height)
        {
            top = 0.0; height = 0.0;
            if (!IsUsable(plotTop) || !IsUsable(plotHeight) || plotHeight <= 0.0) return false;
            if (!IsUsable(windowStart) || !IsUsable(windowSpan) || windowSpan <= 0.0) return false;
            if (row < 0) return false;
            double h = plotHeight / windowSpan;
            double t = plotTop + (row - windowStart) * h;
            // Half-open: a row ending exactly at the plot top, or starting
            // exactly at its bottom, has no visible area and is not placed.
            if (t >= plotTop + plotHeight || t + h <= plotTop) return false;
            top = t; height = h;
            return true;
        }

        /// <summary>The vertical centre of a placed row -- where a label
        /// belongs. Separate from TryRowBand so the caller cannot invent
        /// its own idea of "middle".</summary>
        public static double RowCenter(double top, double height)
        {
            return top + height * 0.5;
        }

        private static bool IsUsable(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
