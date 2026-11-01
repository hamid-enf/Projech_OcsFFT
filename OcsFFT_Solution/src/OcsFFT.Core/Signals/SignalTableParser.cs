// Shared invariant-culture parser for explicit Signal Lab numeric lists.
// Comma/semicolon/whitespace are separators, never decimal separators.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    public static class SignalTableParser
    {
        /// <summary>Parse all tokens or none. An invalid/non-finite token
        /// returns an empty result and an error with its one-based position.
        /// A comma separates values: decimal fractions must use a point.
        /// Empty input succeeds with zero values; the caller owns whether a
        /// particular field permits an empty table.</summary>
        public static bool TryParse(string text, out double[] values, out string error)
        {
            var result = new List<double>();
            int start = 0, index = 0;
            text = text ?? string.Empty;
            while (start < text.Length)
            {
                while (start < text.Length && IsSeparator(text[start])) start++;
                if (start == text.Length) break;
                int end = start;
                while (end < text.Length && !IsSeparator(text[end])) end++;
                string token = text.Substring(start, end - start);
                index++;
                double value;
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                    || double.IsNaN(value) || double.IsInfinity(value))
                {
                    string shown = token.Length <= 40 ? token : token.Substring(0, 40) + "…";
                    values = new double[0];
                    error = "Invalid finite number at item " + index.ToString(CultureInfo.InvariantCulture)
                        + ": \"" + shown + "\". Use a decimal point; commas separate values.";
                    return false;
                }
                result.Add(value);
                start = end;
            }
            values = result.ToArray();
            error = null;
            return true;
        }

        private static bool IsSeparator(char c)
        {
            return c == ',' || c == ';' || char.IsWhiteSpace(c);
        }
    }
}
