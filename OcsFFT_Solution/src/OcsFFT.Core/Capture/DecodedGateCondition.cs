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
                || !entry.EndSeconds.HasValue || double.IsNaN(entry.EndSeconds.Value)
                || double.IsInfinity(entry.EndSeconds.Value)
                || entry.EndSeconds.Value < entry.TimeSeconds)
                return false;
            string label = entry.Label;
            for (int i = 0; i + 2 < label.Length; i++)
            {
                if (label[i] != '0' || (label[i + 1] != 'x' && label[i + 1] != 'X')) continue;
                int start = i + 2;
                int end = start;
                while (end < label.Length && Uri.IsHexDigit(label[end])) end++;
                if (end == start || end - start > 16) return false;
                return ulong.TryParse(label.Substring(start, end - start),
                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
            }
            return false;
        }
    }
}
