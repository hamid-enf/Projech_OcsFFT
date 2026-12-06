using System;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>A conservative payload plan for the planar ring and its pyramid.
    /// This is not a total-process memory limit: managed array headers, other
    /// acquisition consumers, rendering and operating-system memory are excluded.</summary>
    public sealed class PlanarRetentionPlan
    {
        public long RequestedSamples;
        public long CapacitySamples;
        public long EstimatedPayloadBytes;
        public bool LimitedByBudget;
    }

    public static class PlanarRetentionPlanner
    {
        public const long DefaultPayloadBudgetBytes = 256L * 1024 * 1024;
        private const long MinCapacity = 2L * PlanarAcquisitionStore.PageSamples;

        /// <summary>Plan the largest power-of-two page ring that fits the
        /// requested capacity and payload budget. Refuses budgets that cannot
        /// fit the ring's minimum; does not silently invent extra retention.</summary>
        public static PlanarRetentionPlan Choose(int channels, SampleCodeFormat format,
            long requestedSamples, long payloadBudgetBytes)
        {
            Validate(channels, format);
            if (requestedSamples <= 0 || requestedSamples > PlanarAcquisitionStore.MaxRetentionSamples)
                throw new ArgumentOutOfRangeException("requestedSamples");
            if (payloadBudgetBytes <= 0) throw new ArgumentOutOfRangeException("payloadBudgetBytes");
            long wanted = MinCapacity;
            while (wanted < requestedSamples) wanted <<= 1;
            long capacity = MinCapacity;
            if (EstimatePayloadBytes(channels, format, capacity) > payloadBudgetBytes)
                throw new ArgumentException("The payload budget cannot fit the minimum planar ring.", "payloadBudgetBytes");
            while (capacity < wanted && EstimatePayloadBytes(channels, format, capacity * 2) <= payloadBudgetBytes)
                capacity *= 2;
            return new PlanarRetentionPlan
            {
                RequestedSamples = requestedSamples,
                CapacitySamples = capacity,
                EstimatedPayloadBytes = EstimatePayloadBytes(channels, format, capacity),
                LimitedByBudget = capacity < wanted
            };
        }

        /// <summary>Estimate array element payload when a ring of this capacity
        /// is completely filled. Includes all ten pyramid levels and page index
        /// arrays. The actual store rounds to power-of-two page counts.</summary>
        public static long EstimatePayloadBytes(int channels, SampleCodeFormat format, long capacitySamples)
        {
            Validate(channels, format);
            if (capacitySamples < MinCapacity || capacitySamples > PlanarAcquisitionStore.MaxRetentionSamples
                || (capacitySamples & (capacitySamples - 1)) != 0)
                throw new ArgumentOutOfRangeException("capacitySamples");
            long slots = 0;
            for (int level = 0; level < SimdEnvelopePyramid.LevelCount; level++)
            {
                int shift = SimdEnvelopePyramid.L0Shift + level * SimdEnvelopePyramid.RadixShift;
                long width = 1L << shift;
                long needed = (capacitySamples + width - 1) >> shift;
                long count = 16;
                while (count < needed + 8 && count < (1L << 27)) count <<= 1;
                slots += count;
            }
            long bytesPerSample = (int)format;
            // Tags (8), flags (1), counts (4), four moment planes, plus the
            // integer-only raw ADC rail-hit counter (4): integer = 37 bytes;
            // float = 45 bytes (four 8-byte moment planes, no rail counter).
            long bytesPerBucket = format == SampleCodeFormat.Float64 ? 45 : 37;
            long pages = capacitySamples / PlanarAcquisitionStore.PageSamples;
            return channels * (capacitySamples * bytesPerSample + slots * bytesPerBucket
                + SimdEnvelopePyramid.L0Size * bytesPerSample)
                + pages * (8 + channels * 8L) + SimdEnvelopePyramid.L0Size;
        }

        private static void Validate(int channels, SampleCodeFormat format)
        {
            if (channels < 1 || channels > 32) throw new ArgumentOutOfRangeException("channels");
            if (format != SampleCodeFormat.Int8 && format != SampleCodeFormat.Int16 && format != SampleCodeFormat.Float64)
                throw new ArgumentOutOfRangeException("format");
        }
    }
}
