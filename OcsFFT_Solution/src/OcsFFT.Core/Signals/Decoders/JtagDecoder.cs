// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / JtagDecoder.cs
// ---------------------------------------------------------------------
// R189 (the decoder exotic tail, wave 2): JTAG — the test-access
// port. TMS/TDI/TDO are sampled on every TCK RISING edge; the walk
// is the 16-state IEEE 1149.1 TAP FSM:
//
//   Test-Logic-Reset ──0── Run-Test/Idle ──1── Select-DR ──0── Capture-DR
//        └──1── (self)          └──0── (self)     └──1── Select-IR ──1── TLR
//   Capture-DR ──0── Shift-DR ──0── (self)   Shift-DR ──1── Exit1-DR
//   Exit1-DR ──0── Pause-DR ──0── (self)    Pause-DR ──1── Exit2-DR
//   Exit2-DR ──0── Shift-DR (again)         Exit2-DR ──1── Update-DR
//   Update-DR ──0── Run-Test/Idle           (the IR column mirrors)
//
// HONESTY RULES (the IDecoder discipline + the mirror's lessons):
//   * a capture that begins mid-stream starts in an UNKNOWN state:
//     the decoder resyncs on 5 consecutive TMS=1 edges (from ANY
//     state five TMS=1 clocks reach Test-Logic-Reset) — the consumed
//     edges are COUNTED and reported in one row, never silently
//     dropped;
//   * the ENTER edge (Capture→Shift) clocks the capture register,
//     NOT the shift — the first shifted bit is on the NEXT edge; the
//     EXIT edge shifts the LAST bit (it is still in Shift at the
//     moment of the edge);
//   * each contiguous shift window is ONE row, LSB-first, TDI and
//     TDO each reported when mapped (a shift with no data lanes
//     still reports its bit count — the TMS walk is observable);
//   * entering Test-Logic-Reset mid-stream is its own row, once, on
//     ENTRY (the self-loop does not repeat it);
//   * a TCK period under 4 samples refuses the whole decode;
//   * gaps and coincident TMS/TCK invalidate TAP state until a new reset;
//     coincident data and truncated shifts are labeled uncertain;
//   * shifts up to 65536 bits retain every bit; larger shifts are omitted
//     with a warning instead of silently wrapping machine-word shifts.
//
// All semantics were verified by the Python mirror (mirror_r189.py,
// 18/18 pins) BEFORE this file existed — state walk, texts, spans
// and the resync path are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// The JTAG TAP decoder: clock and TMS required, TDI/TDO optional
    /// (each reported when mapped).
    /// </summary>
    public sealed class JtagDecoder : IDecoder
    {
        /// <summary>Pin role of the test clock (required).</summary>
        public const string TckPin = "tck";
        /// <summary>Pin role of the test mode select (required).</summary>
        public const string TmsPin = "tms";
        /// <summary>Pin role of the test data input (optional).</summary>
        public const string TdiPin = "tdi";
        /// <summary>Pin role of the test data output (optional).</summary>
        public const string TdoPin = "tdo";

        // Bound one retained shift; longer transactions are explicitly omitted.
        private const int MaxShiftBits = 65536;

        private const int StTlr = 0, StRunIdle = 1, StSelDr = 2, StCapDr = 3,
            StShDr = 4, StEx1Dr = 5, StPauseDr = 6, StEx2Dr = 7, StUpdDr = 8,
            StSelIr = 9, StCapIr = 10, StShIr = 11, StEx1Ir = 12,
            StPauseIr = 13, StEx2Ir = 14, StUpdIr = 15;

        /// <summary>The 16-state table: [state][tms] -> next state.</summary>
        private static readonly int[,] Next =
        {
            { StRunIdle, StTlr },        // Test-Logic-Reset
            { StRunIdle, StSelDr },      // Run-Test/Idle
            { StCapDr, StSelIr },        // Select-DR
            { StShDr, StEx1Dr },         // Capture-DR
            { StShDr, StEx1Dr },         // Shift-DR
            { StPauseDr, StUpdDr },      // Exit1-DR
            { StPauseDr, StEx2Dr },      // Pause-DR
            { StShDr, StUpdDr },         // Exit2-DR
            { StRunIdle, StSelDr },      // Update-DR
            { StCapIr, StTlr },          // Select-IR
            { StShIr, StEx1Ir },         // Capture-IR
            { StShIr, StEx1Ir },         // Shift-IR
            { StPauseIr, StUpdIr },      // Exit1-IR
            { StPauseIr, StEx2Ir },      // Pause-IR
            { StShIr, StUpdIr },         // Exit2-IR
            { StRunIdle, StSelDr },      // Update-IR
        };

        public string Name { get { return "JTAG"; } }
        public string Description
        {
            get
            {
                return "The JTAG test-access port: the 16-state TAP walk on TCK rising "
                    + "edges, every shift window (IR/DR) as one row with the TDI/TDO "
                    + "words, and an honest resync on 5 consecutive TMS=1 clocks.";
            }
        }
        public DecoderPin[] Pins
        {
            get
            {
                return new[]
                {
                    new DecoderPin(TckPin, true), new DecoderPin(TmsPin, true),
                    new DecoderPin(TdiPin, false), new DecoderPin(TdoPin, false)
                };
            }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();
            // R713 (v2 audit B/M-1): count only what this window owns.
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

            int? tck = config.LaneOf(TckPin);
            int? tms = config.LaneOf(TmsPin);
            int? tdi = config.LaneOf(TdiPin);
            int? tdo = config.LaneOf(TdoPin);
            if (tck == null)
            {
                result.Error = "JTAG needs the '" + TckPin + "' pin mapped to a lane.";
                return result;
            }
            if (tms == null)
            {
                result.Error = "JTAG needs the '" + TmsPin + "' pin mapped to a lane.";
                return result;
            }
            if (tck.Value < 0 || tck.Value >= capture.LaneCount)
            {
                result.Error = TckPin + " lane " + tck.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (tms.Value < 0 || tms.Value >= capture.LaneCount)
            {
                result.Error = TmsPin + " lane " + tms.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (tdi != null && (tdi.Value < 0 || tdi.Value >= capture.LaneCount))
            {
                result.Error = TdiPin + " lane " + tdi.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (tdo != null && (tdo.Value < 0 || tdo.Value >= capture.LaneCount))
            {
                result.Error = TdoPin + " lane " + tdo.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (tck.Value == tms.Value)
            {
                result.Error = "The clock and TMS lanes must differ.";
                return result;
            }
            if ((tdi.HasValue && (tdi.Value == tck.Value || tdi.Value == tms.Value))
                || (tdo.HasValue && (tdo.Value == tck.Value || tdo.Value == tms.Value)))
            {
                result.Error = "TCK/TMS and mapped data lanes must not overlap.";
                return result;
            }

            if (tdi.HasValue && tdo.HasValue && tdi.Value == tdo.Value)
            {
                result.Error = "JTAG TDI and TDO must map to distinct physical lanes.";
                return result;
            }
            double fs = capture.SampleRateHz;
            uint[] words = capture.Words;

            int[] seams = LogicFilter.BuildSeamIndexArray(words.Length,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            var rising = new List<int>();
            int seamScan = 0;
            for (int s = 1; s < words.Length; s++)
            {
                if (seamScan < seams.Length && s == seams[seamScan])
                {
                    seamScan++;
                    continue;  // the transition across a gap was not observed
                }
                if (((words[s - 1] >> tck.Value) & 1) == 0
                    && ((words[s] >> tck.Value) & 1) == 1)
                {
                    rising.Add(s);
                }
            }
            if (rising.Count >= 2)
            {
                var periods = new List<int>();
                for (int e = 1; e < rising.Count; e++)
                {
                    int segmentStart, segmentEnd;
                    LogicFilter.SegmentBoundsAt(words.Length, rising[e], seams, out segmentStart, out segmentEnd);
                    if (rising[e - 1] < segmentStart) continue;
                    int period = rising[e] - rising[e - 1];
                    periods.Add(period);
                }
                // One short glitch must not reject a well-sampled clock.
                // A lower quartile still refuses a sustained too-fast clock.
                periods.Sort();
                int periodEstimate = periods.Count == 0 ? int.MaxValue
                    : periods[periods.Count < 4 ? periods.Count / 2 : periods.Count / 4];
                if (periodEstimate < 4)
                {
                    result.Error = "the TCK is too fast for this rate (a period spans "
                        + periodEstimate.ToString(CultureInfo.InvariantCulture)
                        + " sample(s) \u2014 4+ needed).";
                    return result;
                }
            }

            bool haveTdi = tdi != null;
            bool haveTdo = tdo != null;
            int omittedGuides = 0;   // R655 (R-06): cells the guide refused
            int state = -1;             // -1 = unknown (mid-capture start)
            int onesRun = 0;
            int unknownEdges = 0;
            int unknownStart = 0;
            int shiftState = 0;         // 0 = not collecting
            int shiftStart = 0;
            bool shiftUncertain = false;
            bool shiftOverflow = false;
            bool sawTie = false;
            bool sawOverflow = false;
            bool sawCut = false;
            var tdiBits = new List<int>();
            var tdoBits = new List<int>();
            int seamIndex = 0;

            for (int e = 0; e < rising.Count; e++)
            {
                int edge = rising[e];
                while (seamIndex < seams.Length && seams[seamIndex] <= edge)
                {
                    // The TAP state and any open shift are not continuous
                    // across a loss. A new five-clock reset is required.
                    state = -1; onesRun = 0; unknownEdges = 0; shiftState = 0;
                    shiftUncertain = false; shiftOverflow = false;
                    tdiBits.Clear(); tdoBits.Clear(); seamIndex++;
                }
                uint changed = words[edge - 1] ^ words[edge];
                bool tmsTied = (changed & (1u << tms.Value)) != 0;
                bool dataTied = (haveTdi && (changed & (1u << tdi.Value)) != 0)
                    || (haveTdo && (changed & (1u << tdo.Value)) != 0);
                if (tmsTied)
                {
                    // The FSM transition cannot be established from a TMS
                    // change coincident with its sampling edge.
                    sawTie = true;
                    state = -1; onesRun = 0; unknownEdges = 0; shiftState = 0;
                    shiftUncertain = false; shiftOverflow = false;
                    tdiBits.Clear(); tdoBits.Clear();
                    continue;
                }
                int tmsBit = (int)((words[edge] >> tms.Value) & 1);
                int tdiBit = haveTdi ? (int)((words[edge] >> tdi.Value) & 1) : 0;
                int tdoBit = haveTdo ? (int)((words[edge] >> tdo.Value) & 1) : 0;
                if (state < 0)
                {
                    if (unknownEdges == 0) unknownStart = edge;
                    unknownEdges++;
                    if (tmsBit == 1)
                    {
                        onesRun++;
                        if (onesRun == 5)
                        {
                            state = StTlr;
                            result.Rows.Add(new DecoderRow(unknownStart / fs,
                                (edge + 1) / fs, "jtag-resync",
                                "resynced after " + unknownEdges.ToString(
                                    CultureInfo.InvariantCulture)
                                + " clock(s) of unknown state"));
                        }
                    }
                    else
                    {
                        onesRun = 0;
                    }
                    continue;
                }
                if (state == StShIr || state == StShDr)
                {
                    if (shiftState == 0)
                    {
                        shiftState = state;
                        shiftStart = edge;
                    }
                    if (dataTied) { shiftUncertain = true; sawTie = true; }
                    if (!shiftOverflow && tdiBits.Count >= MaxShiftBits)
                    {
                        shiftOverflow = true; sawOverflow = true;
                        tdiBits.Clear(); tdoBits.Clear();
                    }
                    if (!shiftOverflow)
                    {
                        tdiBits.Add(tdiBit);
                        tdoBits.Add(tdoBit);
                        // R655 (R-06, «پوشش تمام پروتکل‌ها»): the bit cell
                        // the chart draws, bounded by the OBSERVED opposite
                        // TCK edges around this sampling edge -- never a
                        // shift window's duration divided by its bit count
                        // (B-7's law). JTAG was one of nine decoders that
                        // produced frame bands and no cells at all, so a
                        // shift of thirty-two bits was one coloured block
                        // on the chart with no way to point at bit 17.
                        // R713: a refused cell is anchored at the clock
                        // edge that would have bounded it, so the window
                        // that keeps the surrounding guides is the one that
                        // counts the gap in them.
                        if (haveTdi && !ObservedClockBitGuide.TryAdd(capture,
                                tck.Value, tdi.Value, edge, true,
                                "TDI", seams, result)
                            && result.CountsSample(edge)) omittedGuides++;
                        if (haveTdo && !ObservedClockBitGuide.TryAdd(capture,
                                tck.Value, tdo.Value, edge, true,
                                "TDO", seams, result)
                            && result.CountsSample(edge)) omittedGuides++;
                    }
                    int next = Next[state, tmsBit];
                    if (next != state)
                    {
                        if (!shiftOverflow)
                            CloseShift(result, shiftState, shiftStart, edge, tdiBits, tdoBits,
                                haveTdi, haveTdo, tms.Value, fs, shiftUncertain, false);
                        shiftState = 0; shiftUncertain = false; shiftOverflow = false;
                    }
                    state = next;
                    continue;
                }
                int nextState = Next[state, tmsBit];
                if (nextState == StTlr && state != StTlr)
                {
                    result.Rows.Add(new DecoderRow(edge / fs, (edge + 1) / fs,
                        "jtag-reset", "TAP reset"));
                }
                state = nextState;
            }
            // A seam after the last observed clock also breaks the open shift.
            if (seamIndex < seams.Length) shiftState = 0;
            if (shiftState != 0 && rising.Count > 0 && !shiftOverflow)
            {
                sawCut = true;
                CloseShift(result, shiftState, shiftStart, rising[rising.Count - 1],
                    tdiBits, tdoBits, haveTdi, haveTdo, tms.Value, fs, true, true);
            }
            if (seams.Length > 0)
                result.Warnings.Add("JTAG capture discontinuity: partial shifts were dropped; TAP state requires a new observed five-clock reset.");
            if (sawTie)
                result.Warnings.Add("JTAG TCK and TMS/data changed in the same sample; physical edge order is unknown and affected shifts/state are uncertain.");
            if (sawOverflow)
                result.Warnings.Add("JTAG shifts exceeding " + MaxShiftBits.ToString(CultureInfo.InvariantCulture)
                    + " bits are omitted, not wrapped or truncated into verified values.");
            if (sawCut)
                result.Warnings.Add("JTAG capture ended before the shift exited; the partial value is uncertain.");
            // R655 (R-06): a refused cell is a cell whose BOUNDARIES were
            // not both observed in this segment, or one past the display
            // cap. Either way the chart is missing it, and saying so is
            // the difference between a guide and a decoration.
            // R627: a count ADDS across merged decode windows, so it goes
            // through the counted channel rather than being rendered here.
            // Three omitted cells in one window and five in the next is
            // eight omitted cells, and a plain Warnings.Add would print
            // whichever window happened to be last.
            if (omittedGuides > 0)
                result.AddCountedWarning("JTAG bit guides omitted for ", omittedGuides,
                    " cell(s): a boundary TCK edge was missing in the same "
                    + "continuous segment, or the display cap was reached.");
            // The cap is a compile-time constant: it is identical in every
            // window, so it is invariant text and may be rendered inline.
            if (result.BitAnnotations.Count >= ObservedClockBitGuide.MaxAnnotations)
                result.Warnings.Add("JTAG bit guides are capped at the first "
                    + ObservedClockBitGuide.MaxAnnotations.ToString(CultureInfo.InvariantCulture)
                    + "; later cells may be missing, even in Live.");
            result.AssignUnknownRowLanes(config.LaneOf(TdoPin) ?? config.LaneOf(TdiPin) ?? config.LaneOf(TmsPin));
            return result;
        }

        private static void CloseShift(DecoderResult result, int shiftState,
            int startEdge, int endEdge, List<int> tdiBits, List<int> tdoBits,
            bool haveTdi, bool haveTdo, int tmsLane, double fs, bool uncertain, bool cut)
        {
            bool isIr = shiftState == StShIr;
            string which = isIr ? "IR" : "DR";
            int count = tdiBits.Count;
            string tdiHex = Hex(tdiBits);
            string tdoHex = Hex(tdoBits);
            string uncertainty = cut ? " [uncertain: capture ended before shift exit]"
                : uncertain ? " [uncertain: clock/data transition]" : "";
            string text = which + " shift: "
                + count.ToString(CultureInfo.InvariantCulture) + " bits";
            if (haveTdi) text += ", TDI " + tdiHex;
            if (haveTdo) text += (haveTdi ? " · " : ", ") + "TDO " + tdoHex;
            result.Rows.Add(new DecoderRow(startEdge / fs, (endEdge + 1) / fs,
                isIr ? "jtag-ir" : "jtag-dr", text + uncertainty));
            string label = which + (haveTdi || haveTdo
                ? " " + (haveTdi ? tdiHex : tdoHex) : " (no TDI/TDO)") + uncertainty;
            result.Annotations.Add(new DecoderAnnotation(startEdge / fs,
                (endEdge + 1) / fs, tmsLane, label));
            tdiBits.Clear();
            tdoBits.Clear();
        }

        // Build hex by nibbles, so bit indices >=64 cannot wrap the language's
        // masked Int64 shift count and silently fold later bits into earlier ones.
        private static string Hex(List<int> bits)
        {
            int digits = Math.Max(1, (bits.Count + 3) / 4);
            var nibbles = new byte[digits];
            for (int k = 0; k < bits.Count; k++)
                if (bits[k] != 0) nibbles[digits - 1 - k / 4] |= (byte)(1 << (k % 4));
            const string symbols = "0123456789ABCDEF";
            var chars = new char[digits];
            for (int k = 0; k < digits; k++) chars[k] = symbols[nibbles[k]];
            return "0x" + new string(chars);
        }
    }
}
