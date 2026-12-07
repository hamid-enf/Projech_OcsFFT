// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / DmxDecoder.cs
// ---------------------------------------------------------------------
// R189 (the decoder exotic tail, wave 2): DMX512 — the lighting
// control bus. One data lane (EIA-485 levels), idle high:
//
//   BREAK = a LOW run >= 88 µs (time-based, the spec's own number —
//           no byte can produce more than 9 low bit-times, so a run
//           past that is unambiguously a break);
//   MAB   = mark after break, HIGH >= 8 µs;
//   frame = BREAK + MAB + start code + 0..512 slots, every byte 8N2
//           (start 0 · 8 LSB-first data bits · TWO stop bits),
//           centre-of-bit sampling at fs/baud (default 250 kbaud);
//   the next BREAK ends the frame.
//
// HONESTY RULES (the IDecoder discipline):
//   * a stop bit read LOW aborts the frame with a LOUD error row
//     named by slot, and the scan resyncs at the next break;
//   * a 513th slot is refused LOUDLY (the DMX universe is 512) and
//     the frame keeps its 512 — the error row lands AFTER the slots
//     (chronological order, like the rows it follows);
//   * a capture cut mid-slot never invents the slot;
//   * the start code is DATA, not an assumption: a non-zero SC shows
//     itself in the frame text (config/RDM frames are frames too).
//
// All semantics were verified by the Python mirror (mirror_r189.py,
// 18/18 pins) BEFORE this file existed — timings, texts, row order
// and resync paths are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// The DMX512 decoder: one required pin (the data lane), one
    /// option (the baud rate, default 250 kbaud).
    /// </summary>
    public sealed class DmxDecoder : IDecoder
    {
        /// <summary>Pin role of the data lane (required).</summary>
        public const string DmxPin = "dmx";
        /// <summary>Option: baud rate (default "250000").</summary>
        public const string BaudOption = "baud";

        /// <summary>The spec's own break threshold (µs).</summary>
        public const double BreakUs = 88.0;
        /// <summary>The spec's own MAB minimum (µs).</summary>
        public const double MabUs = 8.0;
        /// <summary>The DMX universe (slots per frame).</summary>
        public const int MaxSlots = 512;

        private struct DmxRun
        {
            public int Level;
            public int Start;
            public int Length;
            /// <summary>R651 (A-PC-09): this run was cut short by a
            /// capture discontinuity, not by a level change. Its length
            /// is a lower bound, and the state machine must resync.</summary>
            public bool SeamEnded;
        }

        public string Name { get { return "DMX512"; } }
        public string Description
        {
            get
            {
                return "DMX512 lighting frames: a >= 88 µs break, the mark after it, a start "
                    + "code and up to 512 slots, every byte 8N2 (two stop bits), centre-sampled.";
            }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(DmxPin, true) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();
            // R747 (LA logic audit L3): adopt the caller's ownership range.
            // This decoder already asks `CountsSample` before adding its
            // surplus-slot count, but nothing ever SET the range, so the
            // guard read the default [MinValue, MaxValue) and answered true
            // in every window. A split decode therefore added the whole
            // surplus once per window and the merge summed it: one frame
            // with 600 slots and two windows reported 176 surplus slots
            // instead of 88. Nine other decoders call this; DMX was the one
            // that consumed the guard without joining it.
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

            int? dmx = config.LaneOf(DmxPin);
            if (dmx == null)
            {
                result.Error = "DMX512 needs the '" + DmxPin + "' pin mapped to a lane.";
                return result;
            }
            if (dmx.Value < 0 || dmx.Value >= capture.LaneCount)
            {
                result.Error = DmxPin + " lane " + dmx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            double baud;
            if (!double.TryParse(config.Option(BaudOption, "250000"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out baud)
                || double.IsNaN(baud) || baud <= 0)
            {
                result.Error = "The baud rate must be a positive number.";
                return result;
            }
            double fs = capture.SampleRateHz;
            double spb = fs / baud;
            if (spb < 2)
            {
                result.Error = "The baud is too high for this rate ("
                    + spb.ToString("0.##", CultureInfo.InvariantCulture)
                    + " samples per bit \u2014 2+ needed).";
                return result;
            }
            double breakSamples = BreakUs * fs / 1e6;
            double mabSamples = MabUs * fs / 1e6;

            List<DmxRun> runs = BuildRuns(capture, dmx.Value);
            uint[] words = capture.Words;
            int[] captureSeams = SeamRuns.SeamsOf(capture);

            // R655 (R-06): the asynchronous bit cells for every kept byte
            // of every frame, handed to the shared UART builder once at the
            // end so the 8192-cell cap is counted across the whole capture
            // rather than per frame.
            var cells = new List<UartByte>();
            int i = 0;
            while (i < runs.Count)
            {
                // The first run in a resumed segment has no observed leading
                // transition. It may be a tail cut from the previous frame,
                // so it cannot establish a BREAK.
                if (i > 0 && runs[i - 1].SeamEnded
                    && runs[i - 1].Start + runs[i - 1].Length == runs[i].Start)
                {
                    i++;
                    continue;
                }
                // R651 (A-PC-09): a low run that ENDS AT A SEAM was never
                // seen to end, so its length is a lower bound. Accepting
                // it as a BREAK would let missing time forge the start of
                // a packet. Resync on the next segment instead.
                if (runs[i].SeamEnded || runs[i].Level != 0
                    || runs[i].Length < breakSamples)
                {
                    i++;
                    continue;
                }
                if (i + 1 >= runs.Count)
                {
                    break;   // the break itself is cut - nothing follows
                }
                DmxRun mab = runs[i + 1];
                if (mab.SeamEnded)
                {
                    // F-24: the MAB was cut by a capture discontinuity, so
                    // its true length is unknowable. "MAB too short" would
                    // fabricate a verdict from missing time - this is a
                    // discontinuity, and the row says so (Incomplete).
                    DecoderRow cutRow = new DecoderRow(runs[i + 1].Start / fs,
                        (runs[i + 1].Start + runs[i + 1].Length) / fs,
                        "dmx-error",
                        "MAB ended at a capture discontinuity - the MAB length is unknown, "
                        + "not short")
                    { Diagnostic = DecoderRowDiagnostic.Incomplete };
                    result.Rows.Add(cutRow);
                    // The frame lives inside the segment containing its
                    // BREAK; resume after the cut so the next segment can
                    // start fresh on a new BREAK.
                    int cutEnd = SeamRuns.SegmentEndAfter(captureSeams, runs[i].Start,
                        words.Length);
                    i = FirstRunAtOrAfter(runs, cutEnd);
                    continue;
                }
                if (mab.Level != 1 || mab.Length < mabSamples)
                {
                    AddRow(result.Rows, runs[i], "MAB too short", fs);
                    i += 2;
                    continue;
                }
                int frameStart = runs[i].Start;
                // A frame cannot be continued through a discontinuity. Keep
                // each transaction inside the segment containing its BREAK;
                // after the gap the scanner must find a fresh BREAK/MAB.
                int frameSegmentEnd = SeamRuns.SegmentEndAfter(
                    captureSeams, frameStart, words.Length);
                // walk the bytes from the first falling edge after the MAB
                int j = i + 2;
                var byteValues = new List<int[]>();   // { value, startSample }
                int failedSlot = -1;
                int failStart = 0, failLength = 0;
                bool cut = false;
                bool nextBreakFound = false;
                while (j < runs.Count && runs[j].Start < frameSegmentEnd)
                {
                    if (runs[j].Level == 1)
                    {
                        j++;
                        continue;
                    }
                    if (runs[j].Length >= breakSamples)
                    {
                        // A low run that ends at a seam is only a lower
                        // bound, not a verified BREAK. Resync in the next
                        // segment instead of using the missing time.
                        if (!runs[j].SeamEnded) nextBreakFound = true;
                        break;
                    }
                    // F-24: a slot opens with ONE start bit (low). The
                    // dominant run must span at least half a bit cell, and
                    // the centre of the cell must read low - otherwise this
                    // is a sub-bit glitch, not a start bit. A 1-sample
                    // glitch at spb = 4 used to become "SC 0xFF · 0 slots".
                    if ((double)runs[j].Length * 2.0 < spb)
                    {
                        j++;
                        continue;
                    }
                    int startCentre = (int)Math.Round(runs[j].Start + 0.5 * spb);
                    if (startCentre < 0 || startCentre >= frameSegmentEnd
                        || ((words[startCentre] >> dmx.Value) & 1) != 0)
                    {
                        j++;
                        continue;
                    }
                    int data = 0;
                    bool bad = false;
                    for (int k = 0; k < 8; k++)
                    {
                        int? bit = SampleBit(words, dmx.Value, runs[j], k, spb,
                            frameSegmentEnd);
                        if (bit == null) { cut = true; break; }
                        data |= bit.Value << k;
                    }
                    if (cut) break;
                    int? stop1 = SampleBit(words, dmx.Value, runs[j], 8, spb, frameSegmentEnd);
                    int? stop2 = SampleBit(words, dmx.Value, runs[j], 9, spb, frameSegmentEnd);
                    if (stop1 == null || stop2 == null) { cut = true; break; }
                    if (stop1.Value != 1 || stop2.Value != 1)
                    {
                        failedSlot = byteValues.Count;
                        failStart = runs[j].Start;
                        failLength = runs[j].Length;
                        bad = true;
                    }
                    if (bad) break;
                    double exactSlotEnd = runs[j].Start + 11.0 * spb;
                    if (exactSlotEnd > frameSegmentEnd)
                    {
                        // The centres happened to be observable, but the
                        // complete 8N2 cell was not. Do not retain a byte
                        // whose time span reaches into the gap.
                        cut = true;
                        break;
                    }
                    byteValues.Add(new[] { data, runs[j].Start });
                    int endSample = runs[j].Start + (int)Math.Round(11 * spb);
                    if (endSample > frameSegmentEnd) endSample = frameSegmentEnd;
                    int j2 = j;
                    while (j2 < runs.Count && runs[j2].Start + runs[j2].Length <= endSample)
                    {
                        j2++;
                    }
                    j = j2;
                }
                int slotCount = byteValues.Count - 1;
                var lateErrors = new List<int[]>();   // { start, length }
                if (slotCount > MaxSlots)
                {
                    // Keep the 513th position as an error marker, and count
                    // ALL surplus slots rather than silently discarding 514+.
                    lateErrors.Add(new[] { byteValues[MaxSlots + 1][1] });
                    if (result.CountsSample(byteValues[MaxSlots + 1][1]))
                        result.AddCountedWarning("DMX: ", slotCount - MaxSlots,
                            " slot(s) beyond the 512-slot universe were observed but not listed.");
                }
                if (byteValues.Count == 0)
                {
                    if (failedSlot == 0)
                        result.Rows.Add(new DecoderRow(failStart / fs,
                            (failStart + failLength) / fs, "dmx-error", "SC: stop bit low"));
                    // No verified start code means there is no DMX frame.
                    if (nextBreakFound)
                    {
                        i = j;
                        continue;
                    }
                    if (cut)
                    {
                        if (frameSegmentEnd < words.Length)
                        {
                            i = FirstRunAtOrAfter(runs, frameSegmentEnd);
                            continue;
                        }
                        break;
                    }
                    if (failedSlot >= 0)
                    {
                        i = j;
                        continue;
                    }
                    if (frameSegmentEnd < words.Length)
                    {
                        i = FirstRunAtOrAfter(runs, frameSegmentEnd);
                        continue;
                    }
                    i = j;
                    continue;
                }
                int keep = Math.Min(byteValues.Count, MaxSlots + 1);
                int sc = byteValues[0][0];
                int lastEnd = byteValues[keep - 1][1] + (int)Math.Round(11 * spb);
                string frameText = "SC " + Hex(sc) + " \u00b7 "
                    + (keep - 1).ToString(CultureInfo.InvariantCulture) + " slots";
                result.Rows.Add(new DecoderRow(frameStart / fs, lastEnd / fs,
                    "dmx-frame", frameText));
                result.Annotations.Add(new DecoderAnnotation(frameStart / fs,
                    lastEnd / fs, dmx.Value, frameText));
                for (int k = 1; k < keep; k++)
                {
                    int value = byteValues[k][0];
                    int start = byteValues[k][1];
                    result.Rows.Add(new DecoderRow(start / fs,
                        (start + (int)Math.Round(11 * spb)) / fs, "dmx-slot",
                        "slot " + k.ToString(CultureInfo.InvariantCulture) + " = "
                        + value.ToString(CultureInfo.InvariantCulture)));
                }
                // R655 (R-06, «پوشش تمام پروتکل‌ها»): the chart gets the
                // same start/8 data/2 stop cells UART, Modbus and LIN draw
                // — DMX is 8N2 on one wire, so it is the same asynchronous
                // layout from the same shared builder, and it inherits that
                // builder's declaration (DeclareInferredBitCells): these
                // boundaries are DERIVED from the configured baud and the
                // observed start edge, not measured from a clock line.
                // Only the frame's KEPT bytes donate cells: a refused 513th
                // slot has no row, so it may not have a bit guide either.
                for (int k = 0; k < keep; k++)
                {
                    cells.Add(new UartByte(byteValues[k][0], byteValues[k][1],
                        byteValues[k][1] + 11.0 * spb, true, -1, -1));
                }
                if (failedSlot >= 0)
                {
                    // chronological order: the frame row and its slots come
                    // first, the error row lands at the slot that broke
                    string which = failedSlot == 0 ? "SC" : "slot "
                        + failedSlot.ToString(CultureInfo.InvariantCulture);
                    result.Rows.Add(new DecoderRow(failStart / fs,
                        (failStart + failLength) / fs, "dmx-error",
                        which + ": stop bit low"));
                }
                for (int e = 0; e < lateErrors.Count; e++)
                {
                    int st513 = lateErrors[e][0];
                    result.Rows.Add(new DecoderRow(st513 / fs,
                        (st513 + (int)Math.Round(11 * spb)) / fs, "dmx-error",
                        "slot 513 \u2014 the DMX universe is 512"));
                }
                if (nextBreakFound)
                {
                    i = j;
                    continue;
                }
                if (cut)
                {
                    if (frameSegmentEnd < words.Length)
                    {
                        // The outer scan skips the first run at the seam and
                        // resumes at the next observed transition.
                        i = FirstRunAtOrAfter(runs, frameSegmentEnd);
                        continue;
                    }
                    break;
                }
                if (failedSlot >= 0)
                {
                    i = j;
                    continue;
                }
                if (frameSegmentEnd < words.Length)
                {
                    i = FirstRunAtOrAfter(runs, frameSegmentEnd);
                    continue;
                }
                i = j;
            }
            if (cells.Count > 0)
            {
                UartBytes.AddBitAnnotations(capture, dmx.Value, (long)Math.Round(baud),
                    8, 2, "none", cells, result);
            }
            // Surface typed decoder faults on the actual wire, not just in
            // the text table. The point marker is never a fabricated frame.
            var markedErrors = new HashSet<double>();
            foreach (DecoderAnnotation a in result.Annotations)
                if (a.Label == "ERR") markedErrors.Add(a.StartSeconds);
            foreach (DecoderRow fault in result.Rows)
                if (fault.Kind == "dmx-error" && markedErrors.Add(fault.StartSeconds))
                    result.Annotations.Add(new DecoderAnnotation(fault.StartSeconds,
                        fault.StartSeconds, dmx.Value, "ERR"));
            result.AssignUnknownRowLanes(config.LaneOf(DmxPin));
            return result;
        }

        /// <summary>Centre-of-bit sample of bit k of the byte whose start
        /// bit begins at the given run, on the given lane; null when off
        /// the capture end.</summary>
        private static int? SampleBit(uint[] words, int lane, DmxRun startRun,
            int k, double spb, int segmentEnd)
        {
            int centre = (int)Math.Round(startRun.Start + (1.5 + k) * spb);
            if (centre < 0 || centre >= segmentEnd)
            {
                return null;
            }
            return (int)((words[centre] >> lane) & 1);
        }

        private static int FirstRunAtOrAfter(List<DmxRun> runs, int sample)
        {
            int lo = 0, hi = runs.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (runs[mid].Start < sample) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static List<DmxRun> BuildRuns(LogicCapture capture, int lane)
        {
            var runs = new List<DmxRun>();
            uint[] words = capture.Words;
            // R651 (A-PC-09): DMX reads BREAK, MAB and every slot by
            // duration, so a run merged across a gap can forge a BREAK
            // out of missing time. Runs now stop at the seam.
            int[] seams = SeamRuns.SeamsOf(capture);
            int segEnd = SeamRuns.SegmentEndAfter(seams, -1, words.Length);
            int i = 0;
            while (i < words.Length)
            {
                if (i >= segEnd)
                    segEnd = SeamRuns.SegmentEndAfter(seams, i, words.Length);
                int level = (int)((words[i] >> lane) & 1);
                int j = i;
                while (j < segEnd && (int)((words[j] >> lane) & 1) == level)
                {
                    j++;
                }
                DmxRun run;
                run.Level = level;
                run.Start = i;
                run.Length = j - i;
                run.SeamEnded = SeamRuns.EndsAtSeam(seams, j, words.Length);
                runs.Add(run);
                i = j;
            }
            return runs;
        }

        private static void AddRow(List<DecoderRow> rows, DmxRun run, string text, double fs)
        {
            rows.Add(new DecoderRow(run.Start / fs, (run.Start + run.Length) / fs,
                "dmx-error", text));
        }

        private static string Hex(int value)
        {
            return "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
        }
    }
}
