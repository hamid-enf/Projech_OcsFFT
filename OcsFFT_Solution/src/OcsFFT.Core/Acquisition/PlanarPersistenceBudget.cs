using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Bounded, per-channel persistence work; not an acquisition-loss estimate.</summary>
    public static class PlanarPersistenceBudget
    {
        public const int MaxWindowsPerTick = 256;
        public const int MaxRateBudgetPerChannel = 65536;

        // Rate is output samples per second PER CHANNEL, not the aggregate.
        // Cap extra rate-derived work to avoid unbounded UI-time amplification.
        public static int OutputBudget(double outputRateHz, int sourceCount)
        {
            int baseBudget = Math.Max(1, 131072 / Math.Max(1, sourceCount));
            if (!(outputRateHz > 0.0) || double.IsInfinity(outputRateHz)) return baseBudget;
            double rateBudget = Math.Min(MaxRateBudgetPerChannel, outputRateHz * 0.04);
            return Math.Max(baseBudget, (int)Math.Max(1.0, rateBudget));
        }

        /// <summary>Do not discard completed pre-boundary windows when a
        /// gap/eviction is discovered by a read that advanced the cursor.</summary>
        public static bool MustDrainBeforeDiscontinuity(long skippedPositions, bool overflowed,
            int carrySamples, int windowSamples)
        {
            return (skippedPositions > 0 || overflowed) && windowSamples > 0
                && carrySamples >= windowSamples;
        }

        // Bound the next raw read to what this tick can paint plus at most a
        // partial window. Align to complete processing groups; two output
        // values are produced by each PeakDetect/Envelope group.
        public static int RawReadLimit(int outputBudget, int windowSamples, int carrySamples,
            int carryCapacity, long alreadyFedOutput, AcquireMode mode, int decim, int maxRaw)
        {
            if (outputBudget <= 0 || windowSamples <= 0 || carrySamples < 0 || carryCapacity < carrySamples
                || alreadyFedOutput < 0 || maxRaw <= 0) return 0;
            long windows = Math.Min((long)MaxWindowsPerTick, Math.Max(1L, (long)outputBudget / windowSamples));
            long paintCapacity = windows * windowSamples;
            long room = Math.Min((long)carryCapacity - carrySamples,
                Math.Max(0L, paintCapacity + windowSamples - 1L - carrySamples));
            room = Math.Min(room, Math.Max(0L, (long)outputBudget - alreadyFedOutput));
            long outputPerGroup = mode == AcquireMode.PeakDetect || mode == AcquireMode.Envelope ? 2L : 1L;
            long rawPerGroup = PlanarConditioningTracker.RawSamplesPerProcessingGroup(mode, decim);
            if (rawPerGroup <= 0 || rawPerGroup > maxRaw) return 0;
            long groups = Math.Min(room / outputPerGroup, maxRaw / rawPerGroup);
            return (int)(groups * rawPerGroup);
        }
    }
}
