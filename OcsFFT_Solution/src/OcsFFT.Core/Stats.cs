// =====================================================================
// ENF OcsFFT — Core / Stats.cs
// ---------------------------------------------------------------------------
// Byte counters and a sliding-window rate estimator for the status bar.
// Ported from serial_console/core/stats.py.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// Sliding-window rate estimator: a ring of 8 quarter-second buckets, so
    /// the value shown in the status bar responds within a fraction of a
    /// second yet stays readable at 2 Mbaud.
    /// </summary>
    public sealed class RateCounter
    {
        private const int BucketCount = 8;
        private const double BucketSeconds = 0.25;
        private const double WindowSeconds = BucketCount * BucketSeconds;

        private readonly long[] _bytes = new long[BucketCount];
        private readonly long[] _bucketIndex = new long[BucketCount]; // absolute bucket id per slot
        private long _total;

        public long Total
        {
            get { return _total; }
        }

        public void Add(long bytes)
        {
            if (bytes <= 0) return;
            int slot;
            long index = BucketFor(NowSeconds, out slot);
            _bytes[slot] += bytes;
            _total += bytes;
        }

        /// <summary>Bytes per second over the sliding window (0 .. 2 s).</summary>
        public double RatePerSecond()
        {
            double now = NowSeconds;
            long currentIndex = AbsoluteBucket(now);
            long sum = 0;
            for (int slot = 0; slot < BucketCount; slot++)
            {
                if (currentIndex - _bucketIndex[slot] < BucketCount)
                {
                    sum += _bytes[slot];
                }
            }
            return sum / WindowSeconds;
        }

        public void Reset()
        {
            Array.Clear(_bytes, 0, _bytes.Length);
            Array.Clear(_bucketIndex, 0, _bucketIndex.Length);
            _total = 0;
        }

        private static double NowSeconds
        {
            get { return (DateTime.UtcNow - EpochOrigin).TotalSeconds; }
        }

        private static readonly DateTime EpochOrigin = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static long AbsoluteBucket(double nowSeconds)
        {
            long index = (long)Math.Floor(nowSeconds / BucketSeconds);
            return index < 0 ? 0 : index;
        }

        private long BucketFor(double nowSeconds, out int slot)
        {
            long index = AbsoluteBucket(nowSeconds);
            slot = (int)(index % BucketCount);
            if (_bucketIndex[slot] != index)
            {
                // Slot belongs to an earlier pass of the ring — it is stale.
                _bytes[slot] = 0;
                _bucketIndex[slot] = index;
            }
            return index;
        }
    }

    /// <summary>Human-readable byte and point formatting shared by the status bar,
    /// dialogs and performance descriptions.</summary>
    public static class Format
    {
        private static readonly string[] Units = { "B", "kB", "MB", "GB", "TB" };

        public static string Bytes(long value)
        {
            if (value < 0) value = 0;
            double v = value;
            int unit = 0;
            while (v >= 1024.0 && unit < Units.Length - 1)
            {
                v /= 1024.0;
                unit++;
            }
            if (unit == 0) return value + " B";
            return v.ToString(v >= 100 ? "F0" : v >= 10 ? "F1" : "F2") + " " + Units[unit];
        }

        public static string Rate(double bytesPerSecond)
        {
            if (bytesPerSecond < 0) bytesPerSecond = 0;
            return Bytes((long)Math.Round(bytesPerSecond)) + "/s";
        }

        /// <summary>Point-count formatting (performance descriptions).</summary>
        public static string Points(int value)
        {
            if (value >= 1000 * 1000 && value % (1000 * 1000) == 0)
            {
                return (value / (1000 * 1000)) + " M";
            }
            if (value >= 1000 && value % 1000 == 0)
            {
                return (value / 1000) + " k";
            }
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
