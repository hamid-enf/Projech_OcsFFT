// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / DecodeTrigger.cs
// ---------------------------------------------------------------------------
// R161 (Epoch 4.7, gap L3): TRIGGER-ON-DECODE — the decoded frame arms
// the trigger. The scope/LA user points at PROTOCOL CONTENT ("trigger
// when the I2C address 0x50 is written", "when the UART byte 0x48
// appears") instead of raw edges; the decoded frame's start sample then
// arms the WaveformRules engine (FindFirst) for the fine edge.
//
// Semantics (pinned by mirror_r161.py, written BEFORE this file):
//   - The capture is decoded by the REAL decoder (I2cDecoder /
//     UartDecoder) with the user's own DecoderConfig — one decode, the
//     same view the user sees; no parallel decoder.
//   - A frame matches when its ROW KIND is the address/byte kind AND
//     its text starts with the formatted value ("0x50", optionally
//     qualified "0x50 W" / "0x50 R"; UART "any" matches every byte
//     frame).
//   - The trigger point = the frame's start sample,
//     round(StartSeconds * SampleRateHz); the scan honors fromSample
//     (arming after a holdoff).
//   - Data rows NEVER match (the kind filter) — 0x01 as a trigger
//     value is not the I2C data byte 0x01.
//   - A decode that reports Error is NO MATCH (null) — data errors
//     never throw (the decoder rule); programmer errors do.
//
// The creative angle vs the competitors: their decode-trigger is a
// closed per-scope feature; ours is the DECODER EXTENSION POINT plus
// the R152 rule engine composed — any future decoder row kind can arm
// the same engine by naming its kind.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>What decoded content arms the trigger.</summary>
    public enum DecodeTriggerProtocol
    {
        /// <summary>An I2C address byte (row kind "i2c-addr").</summary>
        I2cAddress,
        /// <summary>A UART byte on the rx lane (row kind "uart-rx").</summary>
        UartByte
    }

    /// <summary>One decode-trigger hit.</summary>
    public sealed class DecodeTriggerMatch
    {
        /// <summary>The frame's start sample (the trigger point).</summary>
        public readonly int SampleIndex;
        /// <summary>SampleIndex / sample rate.</summary>
        public readonly double TimeSeconds;
        /// <summary>The matched frame's text, e.g. "0x50 W \u00b7 ACK".</summary>
        public readonly string FrameText;

        public DecodeTriggerMatch(int sampleIndex, double timeSeconds, string frameText)
        {
            SampleIndex = sampleIndex;
            TimeSeconds = timeSeconds;
            FrameText = frameText;
        }
    }

    /// <summary>The trigger-on-decode engine (R161, L3).</summary>
    public static class DecodeTrigger
    {
        /// <summary>The UART trigger value meaning "any byte frame".</summary>
        public const string AnyValue = "any";

        /// <summary>The first matching frame at/after fromSample, or null.
        /// A decode that errors is no match (never throws for data).</summary>
        public static DecodeTriggerMatch FindFirst(LogicCapture capture, DecoderConfig config,
            DecodeTriggerProtocol protocol, string value, int fromSample)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (config == null) throw new ArgumentNullException("config");
            if (fromSample < 0)
                throw new ArgumentOutOfRangeException("fromSample", "fromSample must be >= 0.");
            int target;
            string qualifier;
            ParseValue(protocol, value, out target, out qualifier);

            IDecoder decoder;
            string rowKind;
            if (protocol == DecodeTriggerProtocol.I2cAddress)
            {
                decoder = new I2cDecoder();
                rowKind = "i2c-addr";
            }
            else
            {
                decoder = new UartDecoder();
                rowKind = "uart-rx";
            }

            DecoderResult result = decoder.Decode(capture, config);
            // MIN-7 (V2 LA audit): the trigger paths used to rely solely on
            // every shipped decoder walking its segments internally — an
            // implicit invariant with no backstop. Enforce the same law the
            // display path enforces (subtractive only; no warning text is
            // wanted here, matches on invented timing are the failure mode).
            SeamSafeRows.Enforce(capture, result);
            if (result.Error != null) return null;

            string formatted = null;
            if (target >= 0)
            {
                formatted = "0x" + target.ToString("X2", CultureInfo.InvariantCulture);
                if (qualifier != null) formatted += " " + qualifier;
            }

            foreach (DecoderRow row in result.Rows)
            {
                if (!string.Equals(row.Kind, rowKind, StringComparison.Ordinal)) continue;
                // BREAK and framing/parity failures are not verified bytes,
                // even when their diagnostic text begins with the target hex.
                if (protocol == DecodeTriggerProtocol.UartByte
                    && (row.Text == null || !row.Text.StartsWith("0x", StringComparison.Ordinal)
                        || row.Text.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0))
                    continue;
                if (target >= 0
                    && !row.Text.StartsWith(formatted, StringComparison.Ordinal))
                {
                    continue;
                }
                int sample = (int)Math.Floor(row.StartSeconds * capture.SampleRateHz + 0.5);
                if (sample < fromSample) continue;
                return new DecodeTriggerMatch(sample, row.StartSeconds, row.Text);
            }
            return null;
        }

        /// <summary>Parse the trigger value. I2C: hex address 0..0x7F with
        /// an optional "W"/"R" qualifier. UART: "any" or a hex byte
        /// 0..0xFF.</summary>
        private static void ParseValue(DecodeTriggerProtocol protocol, string value,
            out int target, out string qualifier)
        {
            target = -1;
            qualifier = null;
            string text = (value ?? "").Trim();
            if (text.Length == 0)
                throw new ArgumentException("The trigger value is empty - an address or byte like 0x50.");

            if (protocol == DecodeTriggerProtocol.UartByte)
            {
                if (string.Equals(text, AnyValue, StringComparison.OrdinalIgnoreCase))
                {
                    return; // any byte frame
                }
                target = ParseHex(text, 0xFF, "a byte value");
                return;
            }

            string[] parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 2)
                throw new FormatException("An I2C trigger is an address plus an optional W/R, e.g. 0x50 W.");
            target = ParseHex(parts[0], 0x7F, "a 7-bit address");
            if (parts.Length == 2)
            {
                string q = parts[1].ToUpperInvariant();
                if (q != "W" && q != "R")
                    throw new FormatException("The I2C qualifier must be W or R, not '" + parts[1] + "'.");
                qualifier = q;
            }
        }

        private static int ParseHex(string text, uint max, string what)
        {
            string hex = text;
            if (hex.Length > 2 && hex[0] == '0' && (hex[1] == 'x' || hex[1] == 'X'))
            {
                hex = hex.Substring(2);
            }
            if (hex.Length == 0 || hex.Length > 16)
                throw new FormatException("'" + text + "' is not " + what + ".");
            foreach (char c in hex)
            {
                if (!Uri.IsHexDigit(c))
                    throw new FormatException("'" + text + "' is not " + what + " (bad hex digit '" + c + "').");
            }
            // F-21: Convert.ToInt32(hex, 16) wraps 0x80000000..0xFFFFFFFF to
            // negative ints (the trigger value silently became "any") and
            // THREW OverflowException at 0x100000000. Parse wide, range-check,
            // then narrow.
            ulong parsed;
            if (!ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsed))
                throw new FormatException("'" + text + "' is not " + what + ".");
            if (parsed > max)
                throw new ArgumentOutOfRangeException("value",
                    "The trigger value is " + what + " - it must be 0.." + max.ToString("X2", CultureInfo.InvariantCulture) + ".");
            return (int)parsed;
        }
    }
}
