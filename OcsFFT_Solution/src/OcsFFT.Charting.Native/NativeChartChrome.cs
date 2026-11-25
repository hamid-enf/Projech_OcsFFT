// R675: the chart frame — header, sub-header, lane rail, separators,
// padding and margins.
//
// The owner's verdict on this engine's presentation was 2 out of 10, and
// the comparison he named was the Encoder chart in Digital Output: a
// titled header, a sub-header under it, visibly separated rows, obvious
// dashed guides, and padding that does not let ink touch an edge. This
// engine had none of it. Its entire layout was
//
//     new Rect(left, 10, width, ActualHeight - 42)
//
// — a ten-pixel top margin and a thirty-two-pixel strip for the time
// labels. Everything else was drawn edge to edge.
//
// WHY THIS IS A SEPARATE, PURE FILE. The arithmetic of a frame is the
// part that is actually decidable: whether two bands overlap, whether a
// row sits inside its plot, whether the whole thing degrades sanely in a
// 120-pixel-tall window. None of that needs WPF, a compiler or a screen,
// so none of it is written where only a screen can judge it. The surface
// keeps the brushes and the pens; this file owns the rectangles, and an
// independent model can check every one of them.
//
// THE DEGRADATION ORDER IS A DECISION, NOT AN ACCIDENT. A chart that is
// too short cannot have everything. Bands are surrendered in this order:
// the sub-header first (it is an elaboration), then the header (the data
// outranks its own title), then the rail (names are worth less than the
// signal they name). The plot is never surrendered and never negative:
// a layout that returns an empty plot says so with IsEmpty rather than
// handing a renderer a Rect with negative width.
using System;
using System.Windows;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>R675: the computed frame of one chart render.</summary>
    public struct NativeChromeLayout
    {
        /// <summary>The title band across the top. Empty when surrendered.</summary>
        public Rect Header;
        /// <summary>The sub-header strip under the title. Empty when surrendered.</summary>
        public Rect SubHeader;
        /// <summary>The left column carrying lane names and level badges.</summary>
        public Rect Rail;
        /// <summary>The drawing area. Empty only when nothing can be drawn.</summary>
        public Rect Plot;
        /// <summary>The strip under the plot that carries the time labels.</summary>
        public Rect AxisBand;

        public bool HasHeader { get { return !Header.IsEmpty; } }
        public bool HasSubHeader { get { return !SubHeader.IsEmpty; } }
        public bool HasRail { get { return !Rail.IsEmpty; } }
        public bool IsEmpty { get { return Plot.IsEmpty; } }
    }

    /// <summary>R675: pure frame arithmetic for the native chart surface.</summary>
    public static class NativeChartChrome
    {
        // The frame's fixed measurements, in device-independent pixels.
        // They are constants rather than settings because a chart whose
        // padding depends on its content is a chart whose rows move when
        // the data changes.
        public const double HeaderHeight = 26.0;
        public const double SubHeaderHeight = 18.0;
        public const double AxisBandHeight = 32.0;
        public const double PadLeft = 10.0;
        public const double PadTop = 8.0;
        public const double PadRight = 12.0;
        public const double PadBottom = 6.0;
        /// <summary>Gap between the rail column and the plot's left edge.</summary>
        public const double RailGap = 6.0;
        /// <summary>Hairline used for every separator the frame draws.</summary>
        public const double SeparatorThickness = 1.0;
        /// <summary>Inset of a lane row's band inside its slot, top and bottom.</summary>
        public const double RowInset = 1.0;

        /// <summary>The smallest plot this engine will claim to have drawn.
        /// Below it the layout reports empty instead of rendering a sliver
        /// no one can read -- a one-pixel plot is not a small chart, it is
        /// a wrong one.</summary>
        public const double MinPlotWidth = 24.0;
        public const double MinPlotHeight = 24.0;

        /// <summary>Compute the frame.</summary>
        /// <param name="width">Control width in device-independent pixels.</param>
        /// <param name="height">Control height.</param>
        /// <param name="wantHeader">A title was supplied.</param>
        /// <param name="wantSubHeader">A subtitle was supplied.</param>
        /// <param name="railWidth">Width the caller needs for lane names;
        /// zero asks for no rail.</param>
        public static NativeChromeLayout Compute(double width, double height,
            bool wantHeader, bool wantSubHeader, double railWidth)
        {
            NativeChromeLayout layout = new NativeChromeLayout();
            layout.Header = Rect.Empty;
            layout.SubHeader = Rect.Empty;
            layout.Rail = Rect.Empty;
            layout.Plot = Rect.Empty;
            layout.AxisBand = Rect.Empty;

            // A non-finite size is a bug upstream, not a small window; it
            // must not become a NaN rectangle that silently poisons every
            // coordinate computed from it.
            if (!IsFinite(width) || !IsFinite(height)) return layout;
            if (railWidth < 0.0 || !IsFinite(railWidth)) railWidth = 0.0;

            double innerLeft = PadLeft;
            double innerRight = width - PadRight;
            double innerTop = PadTop;
            double innerBottom = height - PadBottom;
            double innerWidth = innerRight - innerLeft;
            if (innerWidth <= 0.0) return layout;

            // Vertical budget, surrendered in the documented order.
            bool header = wantHeader;
            bool subHeader = wantSubHeader && wantHeader;   // never orphaned
            bool axis = true;
            for (int guard = 0; guard < 4; guard++)
            {
                double used = (header ? HeaderHeight : 0.0)
                            + (subHeader ? SubHeaderHeight : 0.0)
                            + (axis ? AxisBandHeight : 0.0);
                if (innerBottom - innerTop - used >= MinPlotHeight) break;
                if (subHeader) { subHeader = false; continue; }
                if (header) { header = false; continue; }
                if (axis) { axis = false; continue; }
                break;
            }

            double y = innerTop;
            if (header)
            {
                layout.Header = new Rect(innerLeft, y, innerWidth, HeaderHeight);
                y += HeaderHeight;
            }
            if (subHeader)
            {
                layout.SubHeader = new Rect(innerLeft, y, innerWidth, SubHeaderHeight);
                y += SubHeaderHeight;
            }

            double plotBottom = innerBottom - (axis ? AxisBandHeight : 0.0);
            double plotHeight = plotBottom - y;
            if (plotHeight < MinPlotHeight) return layout;

            // Horizontal budget: the rail yields before the plot does.
            double plotLeft = innerLeft;
            if (railWidth > 0.0 && innerWidth - railWidth - RailGap >= MinPlotWidth)
            {
                layout.Rail = new Rect(innerLeft, y, railWidth, plotHeight);
                plotLeft = innerLeft + railWidth + RailGap;
            }
            double plotWidth = innerRight - plotLeft;
            // Taking the rail already proved innerWidth - railWidth - RailGap
            // >= MinPlotWidth, and that quantity IS plotWidth -- so this
            // guard can only fire when no rail was taken, i.e. the window
            // itself is too narrow to draw. The answer then is "nothing",
            // not a two-pixel plot: a sliver is not a small chart, it is a
            // wrong one. (A rail-dropping fallback here would be code no
            // input can reach, and unreachable code cannot be tested.)
            if (plotWidth < MinPlotWidth) return layout;

            layout.Plot = new Rect(plotLeft, y, plotWidth, plotHeight);
            if (axis)
                layout.AxisBand = new Rect(plotLeft, plotBottom, plotWidth, AxisBandHeight);
            return layout;
        }

        /// <summary>The slot one lane owns, before any inset.</summary>
        public static Rect LaneSlot(Rect plot, int index, int count)
        {
            if (plot.IsEmpty || count <= 0 || index < 0 || index >= count) return Rect.Empty;
            double pitch = plot.Height / count;
            return new Rect(plot.Left, plot.Top + index * pitch, plot.Width, pitch);
        }

        /// <summary>The band actually painted for a lane: its slot, inset so
        /// that adjacent bands never share a pixel row. Two touching bands
        /// read as one tall band, which is the complaint this round is
        /// answering.</summary>
        public static Rect LaneBand(Rect plot, int index, int count)
        {
            Rect slot = LaneSlot(plot, index, count);
            if (slot.IsEmpty) return Rect.Empty;
            double inset = slot.Height > 4.0 * RowInset ? RowInset : 0.0;
            return new Rect(slot.Left, slot.Top + inset,
                            slot.Width, slot.Height - 2.0 * inset);
        }

        /// <summary>Y of the separator drawn BELOW a lane, or NaN when the
        /// lane is the last one -- the plot's own border closes the stack,
        /// and a separator on top of a border is a two-pixel smear.</summary>
        public static double LaneSeparatorY(Rect plot, int index, int count)
        {
            if (plot.IsEmpty || count <= 1 || index < 0 || index >= count - 1)
                return double.NaN;
            return plot.Top + (index + 1) * (plot.Height / count);
        }

        /// <summary>True when a lane's slot is tall enough to carry its name
        /// legibly. Below this the rail must draw nothing rather than a row
        /// of clipped glyphs stacked into mush.</summary>
        public static bool RowFitsLabel(Rect plot, int count, double textHeight)
        {
            if (plot.IsEmpty || count <= 0 || !IsFinite(textHeight)) return false;
            return plot.Height / count >= textHeight + 2.0 * RowInset;
        }

        /// <summary>Snap a coordinate to the device pixel grid for a hairline.
        /// A one-pixel line drawn at an integer coordinate straddles two
        /// device pixels and renders as two grey rows instead of one crisp
        /// one -- which is most of why a dashed guide looks blurry.</summary>
        public static double SnapHairline(double value, double pixelsPerDip)
        {
            if (!IsFinite(value) || !IsFinite(pixelsPerDip) || pixelsPerDip <= 0.0)
                return value;
            double device = Math.Round(value * pixelsPerDip);
            return (device + 0.5) / pixelsPerDip;
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
