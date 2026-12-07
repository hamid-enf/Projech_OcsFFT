// Separate a display-only rolling viewport from a lossless .enfla interval.
using System;

namespace Enf.OcsFFT.Core.Capture
{
    public static class DecodedGateRetention
    {
        // Live's UI tick is nominally 33 ms. The former 262,144-sample
        // ownership cap covers only 5.5 ms at 48 MS/s: even a zero-cost
        // decoder inevitably falls behind a perfect producer. Own up to
        // 100 ms per pass (bounded to 4 Mi samples / ~16 MiB raw), with a
        // separate bounded context on either side. This removes that hard
        // throughput ceiling; actual decoder/host throughput is still
        // measured by whether the next required raw window survives.
        public static int ScanOwnedSamples(int sampleRateHz)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            return Math.Min(4194304, Math.Max(1024, sampleRateHz / 10));
        }

        public static int ScanGuardSamples(int sampleRateHz)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            return Math.Min(65536, Math.Max(128, sampleRateHz / 100));
        }

        /// <summary>Context for a bounded serial frame in a stateless batch
        /// decoder. Include one character of margin for framing and rounding;
        /// never quietly claim to scan a frame that cannot fit the raw window.</summary>
        public static int ScanFrameGuard(int sampleRateHz, long baud, int bytes, int bitsPerChar)
        {
            if (sampleRateHz <= 0 || baud <= 0 || bytes <= 0 || bitsPerChar <= 0)
                throw new ArgumentOutOfRangeException("baud");
            double needed = Math.Ceiling((bytes + 1.0) * bitsPerChar * sampleRateHz / baud) + 2.0;
            const int maxGuard = 4194304; // at most 16 MiB on each side
            if (needed > maxGuard)
                throw new InvalidOperationException("The decoded frame requires "
                    + needed.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                    + " context samples, above the 4,194,304-sample scan guard. "
                    + "This baud/rate/frame configuration cannot be certified by the decoded gate.");
            return Math.Max(ScanGuardSamples(sampleRateHz), (int)needed);
        }

        /// <summary>Context for a fixed-length, time-domain frame — DMX
        /// (break+MAB+513 slots at 250 kbaud), NEC IR (worst-case all-'1'
        /// frame) and 1-Wire (reset + presence + a full READ ROM
        /// transaction) have no configurable baud; the guard must carry
        /// one complete frame whatever the capture rate. Refuses above the
        /// same 4,194,304-sample budget as every other certified guard.</summary>
        public static int ScanTimeGuard(int sampleRateHz, double micros)
        {
            if (sampleRateHz <= 0 || micros <= 0.0) throw new ArgumentOutOfRangeException("micros");
            double needed = Math.Ceiling(micros * sampleRateHz / 1e6) + 2.0;
            const int maxGuard = 4194304; // at most 16 MiB on each side
            if (needed > maxGuard)
                throw new InvalidOperationException("The decoded frame requires "
                    + needed.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                    + " context samples, above the 4,194,304-sample scan guard. "
                    + "This rate/frame configuration cannot be certified by the decoded gate.");
            return Math.Max(ScanGuardSamples(sampleRateHz), (int)needed);
        }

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
