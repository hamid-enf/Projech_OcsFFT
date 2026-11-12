// R678: the translator that was missing.
//
// SetProtocolGuide(plan, ...) accepted a CompiledProtocolPlan, parked it
// in a property, and drew nothing. The chart ANNOUNCED the gap rather
// than hiding it, which was the right thing to do while it existed --
// but an announced gap is still a gap, and the encoder overlay is the
// whole reason the encoder chart is worth looking at. This is the piece
// that turns a compiled plan into the engine's guide vocabulary.
//
// It lives in OcsFFT.Charting because it is the only place that can:
// CompiledProtocolPlan is Core, NativeProtocolGuide is Native, and
// Native deliberately references nothing. Putting it here keeps the
// engine free of protocol semantics -- the engine draws bands, bits and
// markers it is HANDED and never infers one from another.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>How many guides of each kind a translation produced, and
    /// how many it had to leave out. The count of omissions is part of
    /// the result, not a detail: an overlay that silently stops halfway
    /// through a record looks like a record that stopped.</summary>
    public struct NativeEncoderGuideReport
    {
        public int Cycles;
        public int Bits;
        public int Frames;
        public int Markers;
        public int Dropped;
        public int Emitted { get { return Cycles + Bits + Frames + Markers; } }

        /// <summary>A line an operator can read, or empty when the overlay
        /// is complete. Never says "some" -- it says how many.</summary>
        public string Caption
        {
            get
            {
                if (Dropped <= 0) return string.Empty;
                return Dropped.ToString(CultureInfo.InvariantCulture)
                    + " guide(s) not shown at this zoom";
            }
        }
    }

    public static class NativeEncoderGuides
    {
        /// <summary>The engine's own ceiling. Translation is per visible
        /// window, so this is a budget for what is on screen, not for the
        /// record -- zoom in and the dropped count falls to zero.</summary>
        public const int MaxGuides = NativeProtocolGuides.MaxGuides;

        /// <summary>The engine refuses a label longer than this.</summary>
        public const int MaxLabel = 24;

        /// <summary>A cell thinner than this cannot carry a legible badge,
        /// so emitting it spends a guide slot on something unreadable.
        /// The vendor used the same idea at 7.5 px.</summary>
        public const double MinCellPx = 7.5;

        /// <summary>Translate the visible part of a compiled plan.
        ///
        /// <para><paramref name="roleRow"/> maps a plan role index to the
        /// chart's DOCUMENT ROW -- the engine indexes guides by document
        /// series, not by physical lane, and the document holds only the
        /// lanes being shown. A role whose row is -1 is not on screen and
        /// contributes nothing.</para>
        ///
        /// <para>Ticks become seconds through the plan's own output clock:
        /// t = tick / Clock.Fout. No rate is measured off the payload and
        /// none is inferred from the capture.</para></summary>
        public static NativeProtocolGuide[] FromPlan(
            CompiledProtocolPlan plan,
            int[] roleRow,
            int refClockRow,
            double minSeconds,
            double maxSeconds,
            double plotWidthPx,
            bool showGrid,
            bool showBits,
            bool showCycles,
            out NativeEncoderGuideReport report)
        {
            report = new NativeEncoderGuideReport();
            if (plan == null || plan.Clock == null) return new NativeProtocolGuide[0];
            double fout = plan.Clock.Fout;
            if (!(fout > 0.0) || double.IsNaN(fout) || double.IsInfinity(fout))
                return new NativeProtocolGuide[0];
            if (!(maxSeconds > minSeconds) || double.IsNaN(minSeconds) || double.IsNaN(maxSeconds))
                return new NativeProtocolGuide[0];

            double span = maxSeconds - minSeconds;
            // A cell narrower than MinCellPx is not drawable. Expressing the
            // floor in SECONDS here means the budget follows the zoom
            // instead of a literal count that is wrong at every other width.
            double minCellSec = plotWidthPx > 0.0 ? span * MinCellPx / plotWidthPx : 0.0;

            var guides = new List<NativeProtocolGuide>();
            int dropped = 0;

            // ---- 1. cycle spans: the coarse structure, emitted first ----
            //
            // Order matters because the budget is finite. Losing a bit cell
            // costs one bit; losing the cycle band that contains it costs
            // the reader their place in the frame.
            if (showCycles && plan.CycleSpans != null)
            {
                int lane = refClockRow >= 0 ? refClockRow : FirstRow(roleRow);
                if (lane >= 0)
                {
                    for (int i = 0; i < plan.CycleSpans.Count; i++)
                    {
                        ProtocolCycleSpan cy = plan.CycleSpans[i];
                        double t0 = cy.StartTick / fout, t1 = cy.EndTick / fout;
                        if (t1 <= minSeconds || t0 >= maxSeconds) continue;
                        if (!(t1 > t0)) continue;
                        if (guides.Count >= MaxGuides) { dropped++; continue; }
                        guides.Add(new NativeProtocolGuide(
                            NativeProtocolSource.Encoder, NativeProtocolShape.Cycle, lane,
                            t0, t1, Clip(cy.Label, cy.IsFraming ? "FRAME" : "CYCLE"), 0,
                            NativeProtocolLaneProvenance.DisplayConvention));
                        report.Cycles++;
                    }
                }
            }

            // ---- 2. command spans: one band per compiled command ----
            if (showCycles && plan.CommandSpans != null)
            {
                int lane = refClockRow >= 0 ? refClockRow : FirstRow(roleRow);
                if (lane >= 0)
                {
                    for (int i = 0; i < plan.CommandSpans.Count; i++)
                    {
                        ProtocolCommandSpan cs = plan.CommandSpans[i];
                        double t0 = cs.StartTick / fout, t1 = cs.EndTick / fout;
                        if (t1 <= minSeconds || t0 >= maxSeconds) continue;
                        if (!(t1 > t0)) continue;
                        if (guides.Count >= MaxGuides) { dropped++; continue; }
                        string label = !string.IsNullOrEmpty(cs.SummaryLabel)
                            ? cs.SummaryLabel : cs.DecodedLabel;
                        guides.Add(new NativeProtocolGuide(
                            NativeProtocolSource.Encoder, NativeProtocolShape.Frame, lane,
                            t0, t1, Clip(label, "CMD"), 0,
                            NativeProtocolLaneProvenance.SourceRole));
                        report.Frames++;
                    }
                }
            }

            // ---- 3. bit cells: where the clock actually was ----
            if ((showBits || showGrid) && plan.BitCells != null)
            {
                for (int i = 0; i < plan.BitCells.Count; i++)
                {
                    ProtocolBitCell bc = plan.BitCells[i];
                    double t0 = bc.StartTick / fout, t1 = bc.EndTick / fout;
                    if (t1 <= minSeconds || t0 >= maxSeconds) continue;
                    if (!(t1 > t0)) continue;
                    // Too thin to read is not the same as absent, so it is
                    // counted as dropped rather than quietly skipped.
                    if (t1 - t0 < minCellSec) { dropped++; continue; }
                    int lane = RowForRole(roleRow, bc.DataRoleIndex);
                    if (lane < 0) continue;
                    if (guides.Count >= MaxGuides) { dropped++; continue; }
                    guides.Add(new NativeProtocolGuide(
                        NativeProtocolSource.Encoder, NativeProtocolShape.Bit, lane,
                        t0, t1, Clip(bc.Tag, bc.BitValue == 1 ? "1" : bc.BitValue == 0 ? "0" : "X"),
                        0, NativeProtocolLaneProvenance.SourceRole));
                    report.Bits++;
                }
            }

            report.Dropped = dropped;
            return guides.ToArray();
        }

        /// <summary>The engine's detail mask for the three vendor flags.
        /// Bands carries the cycle and command spans; Bits carries the bit
        /// cells. Markers is never raised here because a compiled plan
        /// supplies no zero-width events.</summary>
        public static NativeProtocolDetails DetailsFor(bool showGrid, bool showBits, bool showCycles)
        {
            NativeProtocolDetails details = NativeProtocolDetails.None;
            if (showCycles) details |= NativeProtocolDetails.Bands;
            if (showGrid || showBits) details |= NativeProtocolDetails.Bits;
            return details;
        }

        private static int FirstRow(int[] roleRow)
        {
            if (roleRow == null) return -1;
            for (int i = 0; i < roleRow.Length; i++) if (roleRow[i] >= 0) return roleRow[i];
            return -1;
        }

        private static int RowForRole(int[] roleRow, int role)
        {
            if (roleRow == null || roleRow.Length == 0) return -1;
            // A plan role with no mapping of its own rides the first mapped
            // role, which is what a single-wire protocol means by role 0.
            if (role < 0 || role >= roleRow.Length) return FirstRow(roleRow);
            return roleRow[role] >= 0 ? roleRow[role] : FirstRow(roleRow);
        }

        /// <summary>The engine demands a trimmed, control-free label of one
        /// to twenty-four characters, and throws otherwise. A guide overlay
        /// must never be able to crash the chart because a command summary
        /// grew, so the clipping happens here rather than at the throw.</summary>
        private static string Clip(string label, string fallback)
        {
            string text = label == null ? string.Empty : label.Trim();
            if (text.Length == 0) text = fallback;
            var clean = new System.Text.StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
                clean.Append(char.IsControl(text[i]) ? ' ' : text[i]);
            text = clean.ToString().Trim();
            if (text.Length == 0) text = fallback;
            if (text.Length > MaxLabel) text = text.Substring(0, MaxLabel).Trim();
            if (text.Length == 0) text = fallback;
            return text;
        }
    }
}
