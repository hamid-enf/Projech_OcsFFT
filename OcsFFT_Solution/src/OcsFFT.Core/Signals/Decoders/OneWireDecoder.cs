// =====================================================================
// ENF OcsFFT - Core / Signals / Decoders / OneWireDecoder.cs
// ---------------------------------------------------------------------------
// R155c (Epoch 4.7): the 1-Wire decoder - the wave-1 remainder. 1-Wire is
// NOT a byte protocol on the wire: reset/presence and bit slots are TIMING
// facts, so this decoder owns its own timing engine (the R155c split:
// LIN needed break detection, 1-Wire needs reset/pulse coding).
//
// Timing model (the Dallas/Maxim datasheet family; all thresholds are
// options so odd captures can tune them):
//   * RESET: a low run >= reset-us (default 480).
//   * PRESENCE: after the reset's release, the first low run >= 15 us
//     starting within one reset period - the slave's answer. No answer =
//     an honest "no presence" error row.
//   * SLOT: every other low run starts a bit slot. The bit = the level at
//     30% of the slot after the falling edge - AFTER the <= 15 us write-1
//     pulse, BEFORE a read-0 hold ends: write-1 (6 us low) reads HIGH = 1,
//     write-0 (60 us low) reads LOW = 0, read-1 (3 us strobe, floats)
//     reads HIGH = 1, read-0 (strobe + 30 us hold) reads LOW = 0. The
//     demo pins all four cases.
//   * bits group into bytes LSB-first; the known ROM commands are named
//     (0x33 read ROM, 0xF0 search, 0xCC skip, 0x55 match, 0xEC alarm
//     search); a byte interrupted by a reset is an honest error row.
//
//   * RomCrc8 - the Dallas CRC-8 (poly 0x31, init 0) - ships as a public
//     helper: the demo ROM carries a TRUE CRC tail (computed, and the
//     decoded last ROM byte equals RomCrc8 of the first seven - the
//     self-consistency pin).
//
// Complete legacy vectors retain their rows. Known discontinuities are
// processed as separate segments: a partial byte is not sewn together,
// and a post-gap byte boundary needs a newly observed reset. An unobserved
// presence window or slot sample is reported as incomplete, not guessed.
// Every error row carries Kind "error" (the R155b contract).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The 1-Wire vocabulary.</summary>
    public static class OneWire
    {
        /// <summary>The Dallas 1-Wire CRC-8 (poly 0x31, init 0) - the ROM
        /// tail check.</summary>
        public static int RomCrc8(IList<int> data)
        {
            int crc = 0;
            for (int i = 0; i < data.Count; i++)
            {
                int value = data[i] & 0xFF;
                for (int bit = 0; bit < 8; bit++)
                {
                    int mixed = (crc ^ value) & 1;
                    crc >>= 1;
                    if (mixed != 0) crc ^= 0x8C;
                    value >>= 1;
                }
            }
            return crc & 0xFF;
        }

        internal static string CommandName(int value)
        {
            switch (value)
            {
                case 0x33: return "read ROM";
                case 0xF0: return "search ROM";
                case 0xCC: return "skip ROM";
                case 0x55: return "match ROM";
                case 0xEC: return "alarm search";
                default: return null;
            }
        }
    }

    /// <summary>1-Wire: the reset/presence/slot timing engine + byte
    /// grouping with ROM-command naming.</summary>
    public sealed class OneWireDecoder : IDecoder
    {
        /// <summary>Pin role of the data line (required).</summary>
        public const string DioPin = "dio";
        /// <summary>Option: the slot length in microseconds (default "70").</summary>
        public const string SlotOption = "slot-us";
        /// <summary>Option: the reset threshold in microseconds (default "480").</summary>
        public const string ResetOption = "reset-us";

        /// <summary>A presence candidate must be at least this long (us).</summary>
        public const double PresenceMinSeconds = 15e-6;

        /// <summary>The slot sample point: 30% after the falling edge.</summary>
        public const double SlotSampleFraction = 0.3;

        public string Name { get { return "1-Wire"; } }
        public string Description
        {
            get { return "Dallas 1-Wire: reset + presence detection, pulse-width bit slots (the 30% sample point), bytes with ROM-command naming."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(DioPin, true) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? dio = config.LaneOf(DioPin);
            if (dio == null)
            {
                result.Error = "1-Wire needs the '" + DioPin + "' pin mapped to a lane.";
                return result;
            }
            if (dio.Value < 0 || dio.Value >= capture.LaneCount)
            {
                result.Error = DioPin + " lane " + dio.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            string slotText = config.Option(SlotOption, "70").Trim();
            double slotUs;
            if (!double.TryParse(slotText, NumberStyles.Float, CultureInfo.InvariantCulture, out slotUs)
                || double.IsNaN(slotUs) || double.IsInfinity(slotUs) || slotUs <= 0)
            {
                result.Error = "1-Wire option '" + SlotOption + "' must be a positive number, got '"
                    + slotText + "'.";
                return result;
            }
            string resetText = config.Option(ResetOption, "480").Trim();
            double resetUs;
            if (!double.TryParse(resetText, NumberStyles.Float, CultureInfo.InvariantCulture, out resetUs)
                || double.IsNaN(resetUs) || double.IsInfinity(resetUs) || resetUs <= 0)
            {
                result.Error = "1-Wire option '" + ResetOption + "' must be a positive number, got '"
                    + resetText + "'.";
                return result;
            }
            double fs = capture.SampleRateHz;
            double slotSeconds = slotUs * 1e-6;
            double resetSeconds = resetUs * 1e-6;

            double sampleOffsetDouble = Math.Round(SlotSampleFraction * slotSeconds * fs);
            double resetSamples = resetSeconds * fs;
            if (double.IsNaN(sampleOffsetDouble) || double.IsInfinity(sampleOffsetDouble)
                || sampleOffsetDouble < 1 || sampleOffsetDouble > int.MaxValue
                || double.IsNaN(resetSamples) || double.IsInfinity(resetSamples) || resetSamples < 1)
            {
                result.Error = "1-Wire timing cannot be resolved at this sample rate.";
                return result;
            }
            int sampleOffset = (int)sampleOffsetDouble;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            if (seams.Length > 0)
                result.Warnings.Add("1-Wire capture has discontinuities: partial bytes are not joined; "
                    + "after a gap byte alignment remains unknown until an observed reset.");
            uint[] words = capture.Words;
            uint mask = 1u << dio.Value;
            int segmentStart = 0;
            for (int segment = 0; segment <= seams.Length; segment++)
            {
                int segmentEnd = segment < seams.Length ? seams[segment] : words.Length;
                DecodeSegment(words, mask, fs, dio.Value, segmentStart, segmentEnd,
                    sampleOffset, resetSeconds, resetSamples, segment == 0, result);
                segmentStart = segmentEnd;
            }
            result.AssignUnknownRowLanes(config.LaneOf(DioPin));
            return result;
        }

        private struct LowRun
        {
            public int Start, End;
            public bool ObservedStart, ObservedEnd;
        }

        private static void AddIncomplete(DecoderResult result, int lane, double fs,
            long byteStart, long lastEnd, int bitCount)
        {
            string text = "byte incomplete (" + bitCount + " of 8 bits)";
            result.Rows.Add(new DecoderRow(byteStart / fs, lastEnd / fs, "error", text)
                { Diagnostic = DecoderRowDiagnostic.Incomplete });
            result.Annotations.Add(new DecoderAnnotation(byteStart / fs, lastEnd / fs, lane, "ERR"));
        }

        private static void DecodeSegment(uint[] words, uint mask, double fs, int lane,
            int segmentStart, int segmentEnd, int sampleOffset, double resetSeconds,
            double resetSamples, bool aligned, DecoderResult result)
        {
            var runs = new List<LowRun>();
            int pos = segmentStart;
            while (pos < segmentEnd)
            {
                if ((words[pos] & mask) != 0u) { pos++; continue; }
                int start = pos;
                while (pos < segmentEnd && (words[pos] & mask) == 0u) pos++;
                runs.Add(new LowRun { Start = start, End = pos,
                    ObservedStart = start > segmentStart, ObservedEnd = pos < segmentEnd });
            }
            var consumed = new HashSet<int>();
            int bitCount = 0, current = 0;
            // F-26: -1 means "no reset observed yet". Init 0 used to make
            // the FIRST byte of any aligned segment a ROM command - a
            // phantom "read ROM" (0x33) with no reset anywhere on the wire.
            // Command names are published only for bytes that FOLLOW an
            // observed reset.
            int bytesSinceReset = -1;
            long byteStart = 0, lastBitEnd = 0;
            for (int r = 0; r < runs.Count; r++)
            {
                if (consumed.Contains(r)) continue;
                LowRun run = runs[r];
                // A low level at a segment boundary is not an observed edge.
                if (!run.ObservedStart) continue;
                if (!run.ObservedEnd)
                {
                    if (bitCount > 0) AddIncomplete(result, lane, fs, byteStart, lastBitEnd, bitCount);
                    else if (aligned)
                    {
                        result.Rows.Add(new DecoderRow(run.Start / fs, run.End / fs, "error", "incomplete low pulse at capture boundary")
                            { Diagnostic = DecoderRowDiagnostic.Incomplete });
                        result.Annotations.Add(new DecoderAnnotation(run.Start / fs, run.End / fs, lane, "ERR"));
                    }
                    bitCount = 0; current = 0;
                    continue;
                }
                double lengthSeconds = (run.End - run.Start) / fs;
                if (lengthSeconds >= resetSeconds)
                {
                    if (bitCount > 0) AddIncomplete(result, lane, fs, byteStart, lastBitEnd, bitCount);
                    bitCount = 0; current = 0; aligned = true;
                    bytesSinceReset = 0;
                    double windowEnd = run.End + resetSamples;
                    bool completeWindow = windowEnd <= segmentEnd;
                    bool ambiguous = false;
                    int presence = -1;
                    for (int r2 = r + 1; r2 < runs.Count; r2++)
                    {
                        LowRun candidate = runs[r2];
                        if (candidate.Start >= windowEnd) break;
                        if (!candidate.ObservedStart || !candidate.ObservedEnd)
                        {
                            ambiguous = true;
                            continue;
                        }
                        double duration = (candidate.End - candidate.Start) / fs;
                        if (duration >= resetSeconds) { ambiguous = true; break; }
                        if (duration >= Math.Min(PresenceMinSeconds, resetSeconds * 0.1)) { presence = r2; break; }
                    }
                    int resetUsWhole = (int)Math.Round(lengthSeconds * 1e6);
                    if (presence >= 0)
                    {
                        consumed.Add(presence);
                        double presenceEnd = runs[presence].End / fs;
                        result.Rows.Add(new DecoderRow(run.Start / fs, presenceEnd, "reset",
                            "reset " + resetUsWhole + " us + presence"));
                        result.Annotations.Add(new DecoderAnnotation(run.Start / fs, presenceEnd, lane, "RST"));
                    }
                    else
                    {
                        string verdict = completeWindow && !ambiguous ? "no presence"
                            : "presence unknown (observation incomplete)";
                        result.Rows.Add(new DecoderRow(run.Start / fs, run.End / fs, "error",
                            "reset " + resetUsWhole + " us \u2014 " + verdict)
                            { Diagnostic = completeWindow && !ambiguous
                                ? DecoderRowDiagnostic.Fault : DecoderRowDiagnostic.Incomplete });
                        result.Annotations.Add(new DecoderAnnotation(run.Start / fs, run.End / fs, lane, "ERR"));
                    }
                    continue;
                }
                // After a discontinuity only an observed reset restores the
                // byte boundary. We cannot infer alignment from new slots.
                if (!aligned) continue;
                long sample = (long)run.Start + sampleOffset;
                if (sample >= segmentEnd)
                {
                    if (bitCount > 0) AddIncomplete(result, lane, fs, byteStart, lastBitEnd, bitCount);
                    else
                    {
                        result.Rows.Add(new DecoderRow(run.Start / fs, run.End / fs, "error", "slot incomplete at capture boundary")
                            { Diagnostic = DecoderRowDiagnostic.Incomplete });
                        result.Annotations.Add(new DecoderAnnotation(run.Start / fs, run.End / fs, lane, "ERR"));
                    }
                    bitCount = 0; current = 0;
                    continue;
                }
                bool level = (words[sample] & mask) != 0u;
                if (bitCount == 0) byteStart = run.Start;
                if (level) current |= 1 << bitCount;
                bitCount++;
                lastBitEnd = run.End;
                if (bitCount == 8)
                {
                    int value = current & 0xFF;
                    // A ROM opcode is only a command immediately after Reset;
                    // subsequent payload bytes may coincidentally equal 0x33.
                    string command = bytesSinceReset == 0 ? OneWire.CommandName(value) : null;
                    // F-26: bytes before the first reset are not commands,
                    // but they still consume the stream position once a reset
                    // has aligned it (bytesSinceReset >= 0 afterwards).
                    if (bytesSinceReset >= 0) bytesSinceReset++;
                    string text = command != null
                        ? "0x" + value.ToString("X2", CultureInfo.InvariantCulture) + " '" + command + "'"
                        : "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
                    result.Rows.Add(new DecoderRow(byteStart / fs, run.End / fs, "byte", text));
                    result.Annotations.Add(new DecoderAnnotation(byteStart / fs, run.End / fs, lane, text));
                    bitCount = 0; current = 0;
                }
            }
            if (bitCount > 0) AddIncomplete(result, lane, fs, byteStart, lastBitEnd, bitCount);
        }
    }
}
