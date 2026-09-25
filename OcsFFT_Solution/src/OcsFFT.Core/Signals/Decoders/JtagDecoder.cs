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
//   * a TCK period under 4 samples refuses the whole decode.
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

            double fs = capture.SampleRateHz;
            uint[] words = capture.Words;

            var rising = new List<int>();
            for (int s = 1; s < words.Length; s++)
            {
                if (((words[s - 1] >> tck.Value) & 1) == 0
                    && ((words[s] >> tck.Value) & 1) == 1)
                {
                    rising.Add(s);
                }
            }
            if (rising.Count >= 2)
            {
                int minPeriod = int.MaxValue;
                for (int e = 1; e < rising.Count; e++)
                {
                    int period = rising[e] - rising[e - 1];
                    if (period < minPeriod) minPeriod = period;
                }
                if (minPeriod < 4)
                {
                    result.Error = "the TCK is too fast for this rate (a period spans "
                        + minPeriod.ToString(CultureInfo.InvariantCulture)
                        + " sample(s) \u2014 4+ needed).";
                    return result;
                }
            }

            bool haveTdi = tdi != null;
            bool haveTdo = tdo != null;
            int state = -1;             // -1 = unknown (mid-capture start)
            int onesRun = 0;
            int unknownEdges = 0;
            int shiftState = 0;         // 0 = not collecting
            int shiftStart = 0;
            var tdiBits = new List<int>();
            var tdoBits = new List<int>();

            for (int e = 0; e < rising.Count; e++)
            {
                int edge = rising[e];
                int tmsBit = (int)((words[edge] >> tms.Value) & 1);
                int tdiBit = haveTdi ? (int)((words[edge] >> tdi.Value) & 1) : 0;
                int tdoBit = haveTdo ? (int)((words[edge] >> tdo.Value) & 1) : 0;
                if (state < 0)
                {
                    unknownEdges++;
                    if (tmsBit == 1)
                    {
                        onesRun++;
                        if (onesRun == 5)
                        {
                            state = StTlr;
                            result.Rows.Add(new DecoderRow(rising[0] / fs,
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
                    // in Shift: this edge shifts a bit (the ENTER edge was
                    // the previous one - it clocked the capture register)
                    if (shiftState == 0)
                    {
                        shiftState = state;
                        shiftStart = edge;
                    }
                    tdiBits.Add(tdiBit);
                    tdoBits.Add(tdoBit);
                    int next = Next[state, tmsBit];
                    if (next != state)
                    {
                        CloseShift(result, shiftState, shiftStart, edge,
                            tdiBits, tdoBits, haveTdi, haveTdo, tms.Value, fs);
                        shiftState = 0;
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
            if (shiftState != 0 && rising.Count > 0)
            {
                CloseShift(result, shiftState, shiftStart, rising[rising.Count - 1],
                    tdiBits, tdoBits, haveTdi, haveTdo, tms.Value, fs);
            }
            return result;
        }

        private static void CloseShift(DecoderResult result, int shiftState,
            int startEdge, int endEdge, List<int> tdiBits, List<int> tdoBits,
            bool haveTdi, bool haveTdo, int tmsLane, double fs)
        {
            bool isIr = shiftState == StShIr;
            string which = isIr ? "IR" : "DR";
            int count = tdiBits.Count;
            long tdiValue = 0;
            long tdoValue = 0;
            for (int k = 0; k < count; k++)
            {
                if (tdiBits[k] != 0) tdiValue |= 1L << k;
                if (tdoBits[k] != 0) tdoValue |= 1L << k;
            }
            string text = which + " shift: "
                + count.ToString(CultureInfo.InvariantCulture) + " bits";
            if (haveTdi)
            {
                text += ", TDI " + Hex(tdiValue, count);
            }
            if (haveTdo)
            {
                text += (haveTdi ? " \u00b7 " : ", ") + "TDO " + Hex(tdoValue, count);
            }
            result.Rows.Add(new DecoderRow(startEdge / fs, (endEdge + 1) / fs,
                isIr ? "jtag-ir" : "jtag-dr", text));
            string label = which + " "
                + (haveTdi ? Hex(tdiValue, count) : Hex(tdoValue, count));
            result.Annotations.Add(new DecoderAnnotation(startEdge / fs,
                (endEdge + 1) / fs, tmsLane, label));
            tdiBits.Clear();
            tdoBits.Clear();
        }

        private static string Hex(long value, int bits)
        {
            int digits = Math.Max(1, (bits + 3) / 4);
            string raw = value.ToString("X", CultureInfo.InvariantCulture);
            if (raw.Length < digits)
            {
                raw = new string('0', digits - raw.Length) + raw;
            }
            return "0x" + raw;
        }
    }
}
