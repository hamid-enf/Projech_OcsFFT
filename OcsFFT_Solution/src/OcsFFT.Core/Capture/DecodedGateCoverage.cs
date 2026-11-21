using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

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

        /// <summary>A stateless slice ending just after CRC is not evidence
        /// of an RTU inter-frame silence. Require 3.5 character times (or
        /// the spec's fixed 1.75 ms above 19200 baud) of actually captured
        /// idle-high samples after the candidate row. This is deliberately
        /// stricter than the ordinary display decoder: a gate must never
        /// certify a CRC-valid prefix of a longer frame merely because a
        /// work-window ended there.</summary>
        public static bool RtuTrailingIdleObserved(LogicCapture capture, DecoderRow row, long baud)
        {
            if (capture == null || row == null || baud <= 0 || row.Lane < 0
                || row.Lane >= capture.LaneCount) return false;
            double fs = capture.SampleRateHz;
            double gap = baud > 19200 ? 0.00175 * fs : 3.5 * 11.0 * fs / baud;
            if (double.IsInfinity(gap) || gap > capture.SampleCount) return false;
            long end = (long)Math.Ceiling(row.EndSeconds * fs - 1e-7);
            long required = (long)Math.Ceiling(gap);
            if (end < 0 || end >= capture.SampleCount
                || required > capture.SampleCount - end) return false;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            foreach (int seam in seams)
                if (seam >= end && seam < end + required) return false;
            for (long i = end; i < end + required; i++)
                if (capture.Level(row.Lane, (int)i) != 1) return false;
            return true;
        }
    }
}
