// R679: the encoder guide overlay's LOOK, as geometry.
//
// The owner's verdict on the first attempt was "not 10% of it", and he
// was right. The engine drew a guide as two hairlines 5 px apart
// (bandHeight = min(18, rowHeight * 0.12) is 5.6 px on a 46 px row)
// with no label, no fill and no border, while the control it replaces
// draws filled rounded badges with borders and centred monospace text,
// dashed bit-cell grid lines down the whole plot, and a coloured pill
// per bit carrying its value.
//
// Every number in this file is READ FROM THE VENDOR, not invented:
// DigitalLaneChart.xaml.cs lines 3410-3475 for the palette and the
// thresholds, and RedrawProtocolGuide for the layout. A replacement
// that is a few pixels off is not a bug anyone files -- it is just
// called sloppy -- so the constants are copied exactly and pinned by
// mirror_r679_encoder_chrome against the vendor file itself.
//
// Pure geometry only. No DrawingContext, no brushes, no WPF: this
// decides WHERE things go and WHETHER they fit, so it can be executed
// and checked in a sandbox with no .NET in it.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public static class NativeEncoderChrome
    {
        // ---- vendor thresholds (DigitalLaneChart.xaml.cs:3458-3459) ----

        /// <summary>A bit cell narrower than this is not drawn at all.</summary>
        public const double MinCellPx = 7.5;

        /// <summary>Two grid lines closer than this collapse into one.
        /// Without it a dense record paints a solid wall of dashes.</summary>
        public const double MinGridGapPx = 3.0;

        // ---- the cycle/command header band ----

        /// <summary>Cycle boundary lines start this far below the plot top,
        /// leaving the badge row clear (vendor: yTopPx + 20).</summary>
        public const double BoundaryTopInset = 20.0;

        /// <summary>The badge row's own top (vendor: plotTop + 22).</summary>
        public const double BadgeTopInset = 22.0;

        /// <summary>Badge height (vendor: Height = 16).</summary>
        public const double BadgeHeight = 16.0;

        /// <summary>Badge corner radius (vendor: CornerRadius 3).</summary>
        public const double BadgeCornerRadius = 3.0;

        /// <summary>Horizontal padding inside a badge (vendor: 3,0,3,0).</summary>
        public const double BadgePadX = 3.0;

        /// <summary>A badge is only labelled when its full span is at
        /// least this wide (vendor: (x1 - x0) >= 34).</summary>
        public const double BadgeMinSpanPx = 34.0;

        /// <summary>...and at least this much of it is on screen
        /// (vendor: visW >= 28).</summary>
        public const double BadgeMinVisiblePx = 28.0;

        /// <summary>Below this visible width a long label is shortened to
        /// its first word plus four characters (vendor: visW < 68).</summary>
        public const double BadgeTrimBelowPx = 68.0;

        /// <summary>Labels longer than this are candidates for trimming
        /// (vendor: lbl.Length > 8).</summary>
        public const int BadgeTrimLabelChars = 8;

        /// <summary>A badge is never narrower than this (vendor:
        /// Math.Max(20.0, visW - 2.0)).</summary>
        public const double BadgeMinWidthPx = 20.0;

        /// <summary>Cycle boundary line thickness (vendor: 1.25).</summary>
        public const double BoundaryThickness = 1.25;

        // ---- the command banner: the fence around the whole group ----
        //
        // R680. The owner asked for "that fence that should be drawn
        // around the whole set -- on UART the default is three letters,
        // E N F -- with a padding around it". That is the vendor's
        // COMMAND BANNER, and it is a different object from the cycle
        // badge: taller, bolder, padded, and LOCKED to the top of the
        // plot (DigitalLaneChart.xaml.cs:3855, Canvas.SetTop(cmdBanner,
        // plotTop + 2.0)). Pinning is the point -- it is why the vendor's
        // header text does not slide down the screen when the chart is
        // made shorter, which is the second thing he reported.

        /// <summary>The banner's top, measured from the plot, never from
        /// a lane (vendor: Canvas.SetTop(cmdBanner, plotTop + 2.0)).</summary>
        public const double BannerTopInset = 2.0;

        /// <summary>Banner height (vendor: Height = 18.0).</summary>
        public const double BannerHeight = 18.0;

        /// <summary>The padding the owner named (vendor: Padding 5,0,5,0).</summary>
        public const double BannerPadX = 5.0;

        /// <summary>Banner border thickness (vendor: 1.1).</summary>
        public const double BannerBorderThickness = 1.1;

        /// <summary>Banner corner radius (vendor: CornerRadius 3).</summary>
        public const double BannerCornerRadius = 3.0;

        /// <summary>A command narrower than this is not drawn at all
        /// (vendor: if (visW &lt; 3.0) continue).</summary>
        public const double BannerMinDrawPx = 3.0;

        /// <summary>...and only earns its banner at this width
        /// (vendor: if (visW &gt;= 26.0)).</summary>
        public const double BannerMinVisiblePx = 26.0;

        // The vendor also widens its banner text at 140 px, appending the
        // decoded payload to the summary. We deliberately carry no such
        // threshold: a native guide holds ONE label, clipped to the
        // engine's 24-character ceiling, so there is no second string to
        // reveal and a constant guarding its reveal would be decoration.
        // Narrow banners are handled by the ellipsis, as the vendor's are.

        /// <summary>Banner width floor (vendor: Math.Max(22.0, visW - 2.0)).</summary>
        public const double BannerMinWidthPx = 22.0;

        /// <summary>The command boundary lines are heavier than a cycle's
        /// and start at the very top (vendor: StrokeThickness 1.7,
        /// Y1 = plotTop + 2.0).</summary>
        public const double CommandLineThickness = 1.7;

        // The vendor also caps itself at 64 commands per pass. We carry
        // no such constant: the engine already refuses more than 128
        // guides of ALL kinds and the translator reports what it dropped,
        // so a second budget here would bound nothing and would only look
        // like it did.

        // ---- the dashed bit grid ----

        /// <summary>Grid lines start below the badge row (vendor:
        /// Math.Max(plotTop + 38.0, yTopPx + 4.0)).</summary>
        public const double GridTopInset = 38.0;

        /// <summary>...or just inside the lane, whichever is lower.</summary>
        public const double GridLaneInset = 4.0;

        /// <summary>Grid line thickness (vendor: 0.9).</summary>
        public const double GridThickness = 0.9;

        /// <summary>Dash on/off (vendor: MakeFrozenDash(3.0, 3.0)).</summary>
        public const double GridDashOn = 3.0;
        public const double GridDashOff = 3.0;

        // ---- the per-bit pill ----

        /// <summary>A pill is only drawn when the cell is this wide
        /// (vendor: cellW >= 13.5).</summary>
        public const double PillMinCellPx = 13.5;

        /// <summary>...and this much of it is visible (vendor: visW >= 11).</summary>
        public const double PillMinVisiblePx = 11.0;

        /// <summary>Pill height (vendor: Height = 14.5).</summary>
        public const double PillHeight = 14.5;

        /// <summary>Pill corner radius (vendor: CornerRadius 2.5).</summary>
        public const double PillCornerRadius = 2.5;

        /// <summary>Pill border thickness (vendor: BorderThickness 0.9).</summary>
        public const double PillBorderThickness = 0.9;

        /// <summary>Per-character width used to size a pill to its tag
        /// (vendor: tag.Length * 7.5 + 8).</summary>
        public const double PillCharPx = 7.5;
        public const double PillPadPx = 8.0;

        /// <summary>A pill is never narrower than this (vendor: 11.0).</summary>
        public const double PillMinWidthPx = 11.0;

        /// <summary>...and the tag-derived width is floored here
        /// (vendor: Math.Max(22.0, ...)).</summary>
        public const double PillTagFloorPx = 22.0;

        /// <summary>The pill rides this far above the lane's own high
        /// level (vendor: baseY + ampY * 1.24).</summary>
        public const double PillAmpFactor = 1.24;

        /// <summary>A pill never climbs into the badge row (vendor:
        /// Math.Max(plotTop + 40.0, ...)).</summary>
        public const double PillTopFloorInset = 40.0;

        /// <summary>...and never falls off the bottom (vendor:
        /// Math.Min(plotBottom - 16.0, ...)).</summary>
        public const double PillBottomCeilInset = 16.0;

        /// <summary>Half the pill height, the amount the vendor lifts the
        /// pill by so it straddles its anchor (vendor: - 7.5).</summary>
        public const double PillLift = 7.5;

        // ================================================================
        // decisions
        // ================================================================

        /// <summary>Where a cycle/command boundary line runs vertically.
        /// It begins below the badge row so the badge is never struck
        /// through by its own boundary.</summary>
        public static double BoundaryTop(double plotTop)
        {
            return plotTop + BoundaryTopInset;
        }

        /// <summary>The top of the badge row.</summary>
        public static double BadgeTop(double plotTop)
        {
            return plotTop + BadgeTopInset;
        }

        /// <summary>Where the dashed bit grid begins: below the badge row,
        /// or just inside the lane if the lane starts lower.</summary>
        public static double GridTop(double plotTop, double laneTop)
        {
            double byHeader = plotTop + GridTopInset;
            double byLane = laneTop + GridLaneInset;
            return byHeader > byLane ? byHeader : byLane;
        }

        /// <summary>The banner's top. It takes the PLOT's top, never a
        /// lane's, which is what "locked to the top" means: shrink the
        /// chart or pan the lanes and the header stays put.</summary>
        public static double BannerTop(double plotTop)
        {
            return plotTop + BannerTopInset;
        }

        /// <summary>Is this command visible enough to draw at all?</summary>
        public static bool CommandDrawable(double visiblePx)
        {
            return IsUsable(visiblePx) && visiblePx >= BannerMinDrawPx;
        }

        /// <summary>...and wide enough to carry its banner?</summary>
        public static bool BannerFits(double visiblePx)
        {
            return IsUsable(visiblePx) && visiblePx >= BannerMinVisiblePx;
        }

        /// <summary>The banner's drawn width.</summary>
        public static double BannerWidth(double visiblePx)
        {
            if (!IsUsable(visiblePx)) return 0.0;
            double w = visiblePx - 2.0;
            return w > BannerMinWidthPx ? w : BannerMinWidthPx;
        }

        /// <summary>Where a label starts so that it is CENTRED in its box.
        ///
        /// <para>R680, asked for in as many words: centre the text wherever
        /// it can be centred. The padding still wins -- a label wider than
        /// the box starts at the padding and is elided at the far edge
        /// rather than being centred into both walls at once, which would
        /// cut the same number of characters off each end and leave the
        /// reader with the middle of a word.</para></summary>
        public static double CentredTextLeft(double boxLeft, double boxWidth,
            double textWidth, double padX)
        {
            if (!IsUsable(boxLeft) || !IsUsable(boxWidth) || !IsUsable(textWidth)
                || !IsUsable(padX)) return boxLeft;
            double slack = boxWidth - textWidth;
            if (slack <= 2.0 * padX) return boxLeft + padX;
            return boxLeft + 0.5 * slack;
        }

        /// <summary>Is this span worth a labelled badge? Both the whole
        /// span and the visible part have to earn it, which is what stops
        /// a badge appearing for a cycle that is one pixel on screen.</summary>
        public static bool BadgeFits(double spanPx, double visiblePx)
        {
            if (!IsUsable(spanPx) || !IsUsable(visiblePx)) return false;
            return spanPx >= BadgeMinSpanPx && visiblePx >= BadgeMinVisiblePx;
        }

        /// <summary>A badge's drawn width: the visible span less a pixel of
        /// breathing room each side, never below the floor.</summary>
        public static double BadgeWidth(double visiblePx)
        {
            if (!IsUsable(visiblePx)) return 0.0;
            double w = visiblePx - 2.0;
            return w > BadgeMinWidthPx ? w : BadgeMinWidthPx;
        }

        /// <summary>Should a label be shortened at this width?</summary>
        public static bool BadgeLabelNeedsTrim(double visiblePx, int labelChars)
        {
            return IsUsable(visiblePx) && visiblePx < BadgeTrimBelowPx
                && labelChars > BadgeTrimLabelChars;
        }

        /// <summary>Is this bit cell drawable at all?</summary>
        public static bool CellDrawable(double cellPx)
        {
            return IsUsable(cellPx) && cellPx >= MinCellPx;
        }

        /// <summary>Is this grid line far enough from the previous one to
        /// be worth drawing? Pass negative infinity for "no previous".</summary>
        public static bool GridLineSeparated(double x, double lastX)
        {
            if (!IsUsable(x)) return false;
            if (!IsUsable(lastX)) return true;
            double gap = x - lastX;
            if (gap < 0.0) gap = -gap;
            return gap >= MinGridGapPx;
        }

        /// <summary>Does this cell earn a value pill?</summary>
        public static bool PillFits(double cellPx, double visiblePx)
        {
            if (!IsUsable(cellPx) || !IsUsable(visiblePx)) return false;
            return cellPx >= PillMinCellPx && visiblePx >= PillMinVisiblePx;
        }

        /// <summary>The pill's width: wide enough for its tag, but never
        /// wider than the visible cell.</summary>
        public static double PillWidth(double visiblePx, int tagChars)
        {
            if (!IsUsable(visiblePx) || tagChars < 0) return 0.0;
            double byCell = visiblePx - 2.0;
            if (byCell < PillMinWidthPx) byCell = PillMinWidthPx;
            double byTag = tagChars * PillCharPx + PillPadPx;
            if (byTag < PillTagFloorPx) byTag = PillTagFloorPx;
            return byCell < byTag ? byCell : byTag;
        }

        /// <summary>The pill's left edge: centred in the visible cell.</summary>
        public static double PillLeft(double visibleLeftPx, double visiblePx, double pillPx)
        {
            return visibleLeftPx + 0.5 * (visiblePx - pillPx);
        }

        /// <summary>The pill's top: just above the lane's high level, but
        /// never over the badge row and never off the bottom.</summary>
        public static double PillTop(double anchorPx, double plotTop, double plotBottom)
        {
            double lifted = anchorPx - PillLift;
            double floor = plotTop + PillTopFloorInset;
            double ceiling = plotBottom - PillBottomCeilInset;
            // The clamp order is the vendor's: the floor wins on a short
            // plot, which keeps the pill attached to the header rather
            // than letting it slide under the axis.
            double clamped = lifted < ceiling ? lifted : ceiling;
            return clamped > floor ? clamped : floor;
        }

        /// <summary>A digital lane series is built over this Y range
        /// (NativeLogicSlice: new ..., -0.2, 1.2), so a row's pixels are
        /// shared out over 1.4 units of signal, not 1.0. Deriving the
        /// pill's position needs the real range: a first attempt used
        /// 0.5 and 0.25 of the row, which are not the lane's geometry and
        /// put the pill across the trace it annotates.</summary>
        public const double LaneYMin = -0.2;
        public const double LaneYMax = 1.2;

        /// <summary>Where the pill's anchor sits inside a lane row.
        ///
        /// <para>The vendor puts it at baseY + ampY * 1.24 -- a quarter of
        /// an amplitude clear of the HIGH level -- so the number is
        /// converted through the lane's own Y range rather than guessed
        /// as a fraction of the row.</para>
        ///
        /// <para>R680: this used to be clamped INTO its own row, and that
        /// clamp is exactly the defect the owner reported as "the texts
        /// are not locked -- when I make the chart smaller they come down".
        /// Squeezing the row squeezed the clamp, so every label slid down
        /// onto the trace it was annotating. The vendor does not clamp per
        /// row; it clamps ONCE against the plot (PillTop), so a short chart
        /// gathers its labels under the header instead of dropping them on
        /// the signals. The vendor is right and this now matches it.</para></summary>
        public static double PillAnchor(double rowTop, double rowHeight)
        {
            if (!IsUsable(rowTop) || !IsUsable(rowHeight) || rowHeight <= 0.0) return rowTop;
            // Lane units: low = 0, high = 1, so the vendor's anchor value
            // is simply PillAmpFactor.
            double fraction = (LaneYMax - PillAmpFactor) / (LaneYMax - LaneYMin);
            return rowTop + fraction * rowHeight;
        }

        private static bool IsUsable(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
