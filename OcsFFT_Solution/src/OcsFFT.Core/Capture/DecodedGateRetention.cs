// Separate a display-only rolling viewport from a lossless .enfla interval.
using System;

namespace Enf.OcsFFT.Core.Capture
{
    public static class DecodedGateRetention
    {
        /// <summary>Only Record promises a complete start-to-end raw interval.
        /// Display-only may continue as the ring rotates older samples away.</summary>
        public static bool RecordLost(bool record, long start, long oldest, long newest, long maximum)
        {
            return record && (oldest > start || newest - start > maximum);
        }

        /// <summary>First sample for a frozen view. Never invent missing
        /// history. A display-only view may start later than the match; Record
        /// rejects that same interval rather than silently saving a suffix.</summary>
        public static long FirstVisible(bool record, long start, long oldest, long after, int maximum)
        {
            if (maximum < 2 || after <= start || after <= oldest)
                throw new InvalidOperationException("No retained decoded interval is available.");
            if (record)
            {
                if (start < oldest || after - start > maximum)
                    throw new InvalidOperationException("The complete decoded record is no longer retained.");
                return start;
            }
            return Math.Max(start, Math.Max(oldest, after - maximum));
        }
    }
}
