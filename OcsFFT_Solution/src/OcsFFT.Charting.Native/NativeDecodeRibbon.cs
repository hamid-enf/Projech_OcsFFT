// R676: the decode ribbon — the per-frame band the Encoder chart draws
// above the lane traces, and the single largest presentation gap between
// this engine and the vendor control it has to replace.
//
// WHAT THE VENDOR DRAWS, measured from the owner's screenshot rather than
// guessed. Per decoded frame, stacked above the trace inside the plot:
//
//   row 1   a bordered header band spanning the whole frame:
//           "#1 UART [text:ENF] +100 us | OK 0x45 'E' . 0x4E 'N' . 0x4..."
//   row 2   one bordered cell per byte, each spanning that byte's exact
//           time extent: "B0 0x45 'E'", "B1 0x4E 'N'", ...
//
//   plus boundary verticals: frame edges the full height of the plot,
//   byte edges only through the ribbon and its lane.
//
// Between frames there is nothing. THE RIBBON DOES NOT SPAN DEAD TIME,
// which is why this file computes a span per supplied item and never
// interpolates from one frame to the next.
//
// WHY A SEPARATE PURE FILE, same reasoning as R675's chrome: the
// arithmetic is the decidable part. Whether the cell row clears the
// header, whether a cell stays inside its frame, whether a label that
// cannot fit is elided rather than dropped — none of that needs WPF, a
// compiler or a screen, so none of it is written where only a screen can
// judge it. The surface keeps the brushes; this file owns the rectangles.
//
// THE RULE THAT MATTERS MOST, and the one the old guide renderer broke:
// A LABEL THAT DOES NOT FIT IS ELIDED, NEVER DROPPED. The previous code
// read
//
//     if (bandHeight >= text.Height && x1 - x0 >= text.Width + 6)
//         dc.DrawText(...)
//
// so a frame whose identity was too long to fit rendered as an EMPTY
// box. The user could see that something was decoded and could not see
// what. An elided "0x45 'E' . 0x4E 'N' . 0x4..." carries the protocol,
// the preset and the first bytes; a blank band carries nothing. Dropping
// is the worst of the three options and it was the one in the tree.
//
// THE DEGRADATION ORDER IS A DECISION. When the ribbon cannot have both
// rows, the CELL row is surrendered first and the header kept: the
// header names the frame and the cells elaborate it, so the elaboration
// goes first. When neither fits, the ribbon is Empty and the trace is
// drawn unobscured — the ribbon never eats the signal it annotates.
using System;
using System.Windows;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>R676: the computed rows of one frame's decode ribbon.</summary>
    public struct NativeRibbonLayout
    {
        /// <summary>The frame header band. Empty when the ribbon does not fit.</summary>
        public Rect Header;
        /// <summary>The per-byte cell strip under the header. Empty when surrendered.</summary>
        public Rect CellRow;

        public bool HasHeader { get { return Header.Width > 0.0 && Header.Height > 0.0; } }
        public bool HasCells { get { return CellRow.Width > 0.0 && CellRow.Height > 0.0; } }
        /// <summary>Nothing fits; the caller draws the trace alone.</summary>
        public bool IsEmpty { get { return !HasHeader && !HasCells; } }
    }

    /// <summary>R676: pure geometry for the decode ribbon. Every coordinate
    /// is supplied by the caller or derived from the supplied frame; no
    /// boundary is ever inferred from a neighbouring frame.</summary>
    public static class NativeDecodeRibbon
    {
        /// <summary>Height of the frame header band.</summary>
        public const double HeaderRowHeight = 16.0;
        /// <summary>Height of the per-byte cell strip.</summary>
        public const double CellRowHeight = 14.0;
        /// <summary>Gap between the header band and the cell strip.</summary>
        public const double RowGap = 2.0;
        /// <summary>Gap above the ribbon, below the top of its lane row.</summary>
        public const double TopInset = 2.0;
        /// <summary>Gap below the ribbon, above the trace it annotates.</summary>
        public const double BottomInset = 3.0;
        /// <summary>Horizontal padding inside a band before its text starts.</summary>
        public const double TextPadX = 3.0;
        /// <summary>A band narrower than this cannot carry even an ellipsis,
        /// so it is drawn as a plain tick with no text at all.</summary>
        public const double MinLabelWidth = 14.0;
        /// <summary>A lane row shorter than this gets no ribbon: the trace
        /// matters more than its annotation.</summary>
        public const double MinRowHeight = 24.0;

        /// <summary>Lay the ribbon out inside one lane row.
        ///
        /// <para>Surrender order: the cell strip first, then the header.
        /// The trace is never surrendered — when nothing fits the result
        /// is IsEmpty and the caller simply draws no ribbon.</para></summary>
        /// <param name="rowTop">Top of the lane row, in device pixels.</param>
        /// <param name="rowHeight">Full height of the lane row.</param>
        /// <param name="x0">Left edge of the frame, already clipped to the plot.</param>
        /// <param name="x1">Right edge of the frame, already clipped to the plot.</param>
        /// <param name="wantCells">False when the caller supplied no bytes.</param>
        public static NativeRibbonLayout Compute(double rowTop, double rowHeight,
            double x0, double x1, bool wantCells)
        {
            NativeRibbonLayout layout = new NativeRibbonLayout();
            layout.Header = Rect.Empty;
            layout.CellRow = Rect.Empty;
            if (!IsFinite(rowTop) || !IsFinite(rowHeight) || !IsFinite(x0) || !IsFinite(x1))
                return layout;
            double width = x1 - x0;
            if (width <= 0.0 || rowHeight < MinRowHeight) return layout;

            // The ribbon may never take more than half the row: an
            // annotation that leaves the trace nowhere to be drawn has
            // defeated its own purpose.
            double ceiling = rowHeight * 0.5;
            double top = rowTop + TopInset;

            double both = HeaderRowHeight + RowGap + CellRowHeight + BottomInset;
            if (wantCells && both <= ceiling)
            {
                layout.Header = new Rect(x0, top, width, HeaderRowHeight);
                layout.CellRow = new Rect(x0, top + HeaderRowHeight + RowGap, width, CellRowHeight);
                return layout;
            }

            double headerOnly = HeaderRowHeight + BottomInset;
            if (headerOnly <= ceiling)
                layout.Header = new Rect(x0, top, width, HeaderRowHeight);
            return layout;
        }

        /// <summary>The x-extent of one supplied interval inside the plot,
        /// clipped to the viewport. Returns false when the interval is
        /// wholly outside, so a frame off screen costs nothing.
        ///
        /// <para>The clipped flags report which ends were CUT BY THE
        /// VIEWPORT rather than being real boundaries, so a caller never
        /// caps an edge the data did not actually have.</para></summary>
        public static bool TrySpan(Rect plot, double viewMin, double viewMax,
            double start, double end,
            out double x0, out double x1, out bool clippedStart, out bool clippedEnd)
        {
            x0 = 0.0; x1 = 0.0; clippedStart = false; clippedEnd = false;
            if (!IsFinite(viewMin) || !IsFinite(viewMax) || !IsFinite(start) || !IsFinite(end))
                return false;
            double span = viewMax - viewMin;
            if (span <= 0.0 || plot.Width <= 0.0) return false;
            if (end <= start) return false;
            if (end <= viewMin || start >= viewMax) return false;

            double lo = start, hi = end;
            if (lo < viewMin) { lo = viewMin; clippedStart = true; }
            if (hi > viewMax) { hi = viewMax; clippedEnd = true; }
            x0 = plot.Left + (lo - viewMin) / span * plot.Width;
            x1 = plot.Left + (hi - viewMin) / span * plot.Width;
            return x1 > x0;
        }

        /// <summary>One byte cell inside its frame's cell strip.
        ///
        /// <para>THE CELL IS CLAMPED TO THE FRAME, never merely positioned
        /// by its own time. A supplied byte that runs past its frame is a
        /// contradiction in the metadata; drawing it outside would make
        /// the ribbon claim the frame covers time it does not. The clamp
        /// is visible to the caller through the return value: false means
        /// the byte does not belong to this frame's strip and must not be
        /// drawn at all.</para></summary>
        public static bool TryCell(Rect cellRow, double x0, double x1, out Rect cell)
        {
            cell = Rect.Empty;
            if (cellRow.Width <= 0.0 || cellRow.Height <= 0.0) return false;
            if (!IsFinite(x0) || !IsFinite(x1) || x1 <= x0) return false;
            double lo = Math.Max(x0, cellRow.Left);
            double hi = Math.Min(x1, cellRow.Right);
            if (hi <= lo) return false;
            cell = new Rect(lo, cellRow.Top, hi - lo, cellRow.Height);
            return true;
        }

        /// <summary>How wide the text inside a band may be before it must be
        /// elided. Never negative, and zero means "draw no text": the band
        /// is too narrow for even an ellipsis to say anything.
        ///
        /// <para>Callers set FormattedText.MaxTextWidth to this and the
        /// trimming to CharacterEllipsis. They must NOT test the text
        /// width and skip the draw — that is the dropped-label defect
        /// this file exists to prevent.</para></summary>
        public static double LabelWidth(Rect band)
        {
            if (band.Width < MinLabelWidth || band.Height <= 0.0) return 0.0;
            double usable = band.Width - 2.0 * TextPadX;
            return usable > 0.0 ? usable : 0.0;
        }

        /// <summary>Does the band have the vertical room to show text at all?
        /// Height is a hard gate — unlike width, there is no eliding in the
        /// vertical direction, so a band shorter than the glyphs would clip
        /// them mid-stroke.</summary>
        public static bool BandFitsText(Rect band, double textHeight)
        {
            if (!IsFinite(textHeight) || textHeight <= 0.0) return false;
            return band.Height > 0.0 && band.Height + 0.5 >= textHeight;
        }

        /// <summary>Where a frame-boundary vertical runs: the WHOLE plot, so
        /// the eye can carry a frame edge across every lane. Byte edges get
        /// LaneEdge instead, because a byte belongs to one lane only and a
        /// full-height rule would claim otherwise.</summary>
        public static bool TryFrameEdge(Rect plot, double x, out Point top, out Point bottom)
        {
            top = new Point(); bottom = new Point();
            if (!IsFinite(x) || plot.Width <= 0.0 || plot.Height <= 0.0) return false;
            if (x < plot.Left || x > plot.Right) return false;
            top = new Point(x, plot.Top);
            bottom = new Point(x, plot.Bottom);
            return true;
        }

        /// <summary>Where a byte-boundary vertical runs: the lane row only.</summary>
        public static bool TryByteEdge(Rect plot, double x, double rowTop, double rowHeight,
            out Point top, out Point bottom)
        {
            top = new Point(); bottom = new Point();
            if (!IsFinite(x) || !IsFinite(rowTop) || !IsFinite(rowHeight)) return false;
            if (plot.Width <= 0.0 || rowHeight <= 0.0) return false;
            if (x < plot.Left || x > plot.Right) return false;
            double lo = Math.Max(rowTop, plot.Top);
            double hi = Math.Min(rowTop + rowHeight, plot.Bottom);
            if (hi <= lo) return false;
            top = new Point(x, lo);
            bottom = new Point(x, hi);
            return true;
        }

        /// <summary>Align a one-pixel rule onto the pixel grid so it renders
        /// as a crisp hairline instead of a two-pixel smear.</summary>
        public static double SnapHairline(double value, double pixelsPerDip)
        {
            if (!IsFinite(value)) return value;
            double scale = (IsFinite(pixelsPerDip) && pixelsPerDip > 0.0) ? pixelsPerDip : 1.0;
            return (Math.Round(value * scale) + 0.5) / scale;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
