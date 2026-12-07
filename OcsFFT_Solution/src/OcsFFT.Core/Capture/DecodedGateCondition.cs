using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Explicit decoded LA condition: byte text or an unsigned
    /// numeric value observed in a decoder row. Never a raw-lane pattern.</summary>
    public sealed class DecodedGateCondition
    {
        public ProtocolPattern Bytes { get; private set; }
        public ulong? Number { get; private set; }

        public static DecodedGateCondition FromBytes(ProtocolPattern pattern)
        {
            if (pattern == null || pattern.Validate() != null) throw new ArgumentException("Invalid byte pattern.");
            return new DecodedGateCondition { Bytes = pattern };
        }

        public static DecodedGateCondition Parse(string text, string format)
        {
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("A decoded condition is required.");
            if (format == "Text")
            {
                // Latin-1 keeps the existing byte-search contract. Unicode
                // text outside one-byte range is encoded as UTF-8 wire bytes.
                bool wide = false;
                foreach (char c in text) if (c > 255) { wide = true; break; }
                return new DecodedGateCondition { Bytes = wide
                    ? new ProtocolPattern { Bytes = new System.Text.UTF8Encoding(false, true).GetBytes(text) }
                    : ProtocolPattern.Text(text) };
            }
            ulong value;
            if (format == "Decimal")
            {
                if (!ulong.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value))
                    throw new ArgumentException("Enter one unsigned decimal number.");
            }
            else if (format == "Hex")
            {
                string digits = text.Trim();
                if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) digits = digits.Substring(2);
                if (digits.Length == 0 || !ulong.TryParse(digits, NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out value))
                    throw new ArgumentException("Enter one hexadecimal number (for example 0x48).");
            }
            else throw new ArgumentException("Condition format must be Text, Decimal or Hex.");
            return new DecodedGateCondition { Number = value };
        }

        /// <summary>Read the first explicit hex value in a decoded row,
        /// never a lane number or a digit embedded in prose. Rows without
        /// an explicit value do not qualify as a numeric observation.</summary>
        internal bool Matches(CaptureEvent entry)
        {
            ulong value;
            return Number.HasValue && TryReadNumber(entry, out value) && value == Number.Value;
        }

        internal static bool TryReadNumber(CaptureEvent entry, out ulong value)
        {
            value = 0;
            if (entry == null || string.IsNullOrEmpty(entry.Label)
                || (entry.EndSeconds.HasValue && (double.IsNaN(entry.EndSeconds.Value)
                    || double.IsInfinity(entry.EndSeconds.Value)
                    || entry.EndSeconds.Value < entry.TimeSeconds))) return false;
            // An uncertain bit, a CRC/form error or a framing/parity error is
            // not a verified value even if its diagnostic contains 0xNN.
            string label = entry.Label.Trim();
            // F-09: the diagnostic words must match as WORDS, not as
            // substrings of hex payloads ("0x0BAD", "0xBADF00D") or of
            // ordinary prose. "error"/"uncertain:" keep the substring test
            // (they cannot appear inside a hex token boundary-safe value),
            // "bad" is matched on a word boundary only, and the PS/2
            // diagnostics ("parity!", "stop!") are honoured explicitly.
            if (label.IndexOf("uncertain:", StringComparison.OrdinalIgnoreCase) >= 0
                || label.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                || ContainsWord(label, "bad")
                || label.IndexOf("parity!", StringComparison.OrdinalIgnoreCase) >= 0
                || label.IndexOf("stop!", StringComparison.OrdinalIgnoreCase) >= 0
                || label.IndexOf("NO ACK", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            // Only an explicit leading numeric token qualifies. Never pick
            // an address, DLC or CRC embedded in descriptive prose.
            if (label.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                int end = 2;
                while (end < label.Length && Uri.IsHexDigit(label[end])) end++;
                return end > 2 && end - 2 <= 16
                    && (end == label.Length || (!char.IsLetterOrDigit(label[end]) && label[end] != '_'))
                    && ulong.TryParse(label.Substring(2, end - 2),
                        NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
            }
            if (label.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
            {
                int end = 2;
                while (end < label.Length && (label[end] == '0' || label[end] == '1'))
                {
                    if (end - 2 >= 64) return false;
                    value = (value << 1) | (ulong)(uint)(label[end++] - '0');
                }
                return end > 2 && (end == label.Length || !char.IsLetterOrDigit(label[end]));
            }
            int decimalEnd = 0;
            while (decimalEnd < label.Length && label[decimalEnd] >= '0'
                && label[decimalEnd] <= '9') decimalEnd++;
            return decimalEnd > 0
                && (decimalEnd == label.Length || !char.IsLetterOrDigit(label[decimalEnd]))
                && ulong.TryParse(label.Substring(0, decimalEnd),
                    NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>F-09: whole-word, case-insensitive scan. A word is a
        /// maximal run of letters/digits; hex payloads (0x0BAD, 0xBADF00D)
        /// and words like "degraded" do not count as the word "bad".</summary>
        internal static bool ContainsWord(string text, string word)
        {
            int i = 0;
            int n = text.Length, w = word.Length;
            while (i <= n - w)
            {
                if (string.Compare(text, i, word, 0, w, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    bool leftOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
                    bool rightOk = i + w == n || !char.IsLetterOrDigit(text[i + w]);
                    if (leftOk && rightOk) return true;
                }
                i++;
            }
            return false;
        }
    }
}
