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
// All row texts/kinds/spans are the Python mirror's output
// (mirror_r155c.py, computed BEFORE this file). Every error row carries
// Kind "error" (the R155b contract).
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
                || slotUs <= 0)
            {
                result.Error = "1-Wire option '" + SlotOption + "' must be a positive number, got '"
                    + slotText + "'.";
                return result;
            }
            string resetText = config.Option(ResetOption, "480").Trim();
            double resetUs;
            if (!double.TryParse(resetText, NumberStyles.Float, CultureInfo.InvariantCulture, out resetUs)
                || resetUs <= 0)
            {
                result.Error = "1-Wire option '" + ResetOption + "' must be a positive number, got '"
                    + resetText + "'.";
                return result;
            }
            double fs = capture.SampleRateHz;
            double slotSeconds = slotUs * 1e-6;
            double resetSeconds = resetUs * 1e-6;

            // the low runs of the lane, in sample indices
            uint[] words = capture.Words;
            uint mask = 1u << dio.Value;
            int n = words.Length;
            var runs = new List<KeyValuePair<long, long>>();
            int i = 0;
            while (i < n)
            {
                if ((words[i] & mask) == 0u)
                {
                    int j = i;
                    while (j < n && (words[j] & mask) == 0u) j++;
                    runs.Add(new KeyValuePair<long, long>(i, j));
                    i = j;
                }
                else
                {
                    i++;
                }
            }

            var rows = result.Rows;
            var annotations = result.Annotations;
            var consumed = new HashSet<int>();
            int bitCount = 0;
            int current = 0;
            long byteStart = 0;
            long lastRunEnd = 0;

            for (int r = 0; r < runs.Count; r++)
            {
                if (consumed.Contains(r)) continue;
                long start = runs[r].Key;
                long end = runs[r].Value;
                lastRunEnd = end;
                double lengthSeconds = (end - start) / fs;
                if (lengthSeconds >= resetSeconds)
                {
                    // a RESET: flush any interrupted byte first
                    if (bitCount % 8 != 0)
                    {
                        rows.Add(new DecoderRow(byteStart / fs, lastRunEnd / fs, "error",
                            "byte incomplete (" + bitCount + " of 8 bits)"));
                        annotations.Add(new DecoderAnnotation(byteStart / fs, lastRunEnd / fs,
                            dio.Value, "ERR"));
                    }
                    bitCount = 0;
                    current = 0;
                    // the PRESENCE: the first run >= 15 us inside the window
                    int presence = -1;
                    long windowEnd = (long)(end + resetSeconds * fs);
                    for (int r2 = r + 1; r2 < runs.Count; r2++)
                    {
                        if (runs[r2].Key >= windowEnd) break;
                        if ((runs[r2].Value - runs[r2].Key) / fs >= PresenceMinSeconds)
                        {
                            presence = r2;
                            break;
                        }
                    }
                    int resetUsWhole = (int)Math.Round(lengthSeconds * 1e6);
                    if (presence >= 0)
                    {
                        consumed.Add(presence);
                        double presenceEnd = runs[presence].Value / fs;
                        rows.Add(new DecoderRow(start / fs, presenceEnd, "reset",
                            "reset " + resetUsWhole + " us + presence"));
                        annotations.Add(new DecoderAnnotation(start / fs, presenceEnd,
                            dio.Value, "RST"));
                    }
                    else
                    {
                        rows.Add(new DecoderRow(start / fs, end / fs, "error",
                            "reset " + resetUsWhole + " us \u2014 no presence"));
                        annotations.Add(new DecoderAnnotation(start / fs, end / fs,
                            dio.Value, "ERR"));
                    }
                    continue;
                }
                // a SLOT: the bit = the level at 30% of the slot after the fall
                long sample = start + (long)Math.Round(SlotSampleFraction * slotSeconds * fs);
                bool level = sample >= n || (words[sample] & mask) != 0u;
                if (bitCount == 0) byteStart = start;
                if (level) current |= 1 << (bitCount % 8);
                bitCount++;
                if (bitCount % 8 == 0)
                {
                    int value = current & 0xFF;
                    string command = OneWire.CommandName(value);
                    string text = command != null
                        ? "0x" + value.ToString("X2", CultureInfo.InvariantCulture)
                            + " '" + command + "'"
                        : "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
                    rows.Add(new DecoderRow(byteStart / fs, end / fs, "byte", text));
                    annotations.Add(new DecoderAnnotation(byteStart / fs, end / fs,
                        dio.Value, text));
                    bitCount = 0;
                    current = 0;
                }
            }
            if (bitCount % 8 != 0)
            {
                rows.Add(new DecoderRow(byteStart / fs, lastRunEnd / fs, "error",
                    "byte incomplete (" + bitCount + " of 8 bits)"));
                annotations.Add(new DecoderAnnotation(byteStart / fs, lastRunEnd / fs,
                    dio.Value, "ERR"));
            }
            return result;
        }
    }
}
