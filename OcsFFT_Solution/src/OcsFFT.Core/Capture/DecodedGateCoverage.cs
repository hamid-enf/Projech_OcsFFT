using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Only loss of decoded ROWS invalidates certification of the
    /// first gate match. A decoder may cap drawing-only bit guides while
    /// retaining every row. Searching for the substring "row" is wrong:
    /// it matches "narrow", among other unrelated words.</summary>
    public static class DecodedGateCoverage
    {
        private static readonly Regex LostRows = new Regex(
            @"\b(?:decoded\s+)?(?:rows?|words?)\s+(?:(?:are|were|have\s+been)\s+)?(?:capped|truncated|omitted)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>The decoder's actual blocking warning, or null when only
        /// visual guides were capped. Never turn a bit-guide cap into a failed
        /// display gate, and never silently accept a real row cap.</summary>
        public static string FirstBlockingWarning(IList<string> warnings)
        {
            if (warnings == null) return null;
            foreach (string warning in warnings)
            {
                if (string.IsNullOrEmpty(warning)) continue;
                if (LostRows.IsMatch(warning)
                    || warning.IndexOf("not decoded", StringComparison.OrdinalIgnoreCase) >= 0)
                    return warning;
            }
            return null;
        }
    }
}
