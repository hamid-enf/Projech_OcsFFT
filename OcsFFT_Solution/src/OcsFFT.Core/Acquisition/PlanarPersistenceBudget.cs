using System;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Bounded, per-channel persistence work; not an acquisition-loss estimate.</summary>
    public static class PlanarPersistenceBudget
    {
        public const int MaxWindowsPerTick = 256;
        public const int MaxRateBudgetPerChannel = 65536;

        private static long _budgetSaturatedTicks;
        private static long _windowCapHitTicks;
        private static long _carryCapHitTicks;
        private static long _truncatedOutputSamples;

        /// <summary>Times the per-channel rate budget hit its ceiling.</summary>
        public static long BudgetSaturatedTicks { get { return Volatile.Read(ref _budgetSaturatedTicks); } }

        /// <summary>Times MaxWindowsPerTick actually reduced the window count.</summary>
        public static long WindowCapHitTicks { get { return Volatile.Read(ref _windowCapHitTicks); } }

        /// <summary>Times carry capacity, not paint capacity, was the limit.</summary>
        public static long CarryCapHitTicks { get { return Volatile.Read(ref _carryCapHitTicks); } }

        /// <summary>Total samples the output budget prevented from being read.</summary>
        public static long TruncatedOutputSamples { get { return Volatile.Read(ref _truncatedOutputSamples); } }

        /// <summary>Call once at acquisition START so counters are per-run.</summary>
        public static void ResetCounters()
        {
            Interlocked.Exchange(ref _budgetSaturatedTicks, 0L);
            Interlocked.Exchange(ref _windowCapHitTicks, 0L);
            Interlocked.Exchange(ref _carryCapHitTicks, 0L);
            Interlocked.Exchange(ref _truncatedOutputSamples, 0L);
        }

        // Rate is output samples per second PER CHANNEL, not the aggregate.
        // Cap extra rate-derived work to avoid unbounded UI-time amplification.
        public static int OutputBudget(double outputRateHz, int sourceCount)
        {
            int baseBudget = Math.Max(1, 131072 / Math.Max(1, sourceCount));
            if (!(outputRateHz > 0.0) || double.IsInfinity(outputRateHz)) return baseBudget;
            double uncappedRateBudget = outputRateHz * 0.04;
            if (uncappedRateBudget >= MaxRateBudgetPerChannel)
            {
                Interlocked.Increment(ref _budgetSaturatedTicks);
            }
            double rateBudget = Math.Min(MaxRateBudgetPerChannel, uncappedRateBudget);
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
            long uncappedWindows = Math.Max(1L, (long)outputBudget / windowSamples);
            if (uncappedWindows > MaxWindowsPerTick)
            {
                Interlocked.Increment(ref _windowCapHitTicks);
            }
            long windows = Math.Min((long)MaxWindowsPerTick, uncappedWindows);
            long paintCapacity = windows * windowSamples;
            // Carry capacity, not paint capacity, may be the binding limit —
            // count exactly that case rather than every Math.Min call.
            long carryRoom = (long)carryCapacity - carrySamples;
            long paintRoom = Math.Max(0L, paintCapacity + windowSamples - 1L - carrySamples);
            if (carryRoom < paintRoom)
            {
                Interlocked.Increment(ref _carryCapHitTicks);
            }
            long room = Math.Min(carryRoom, paintRoom);
            long roomBeforeOutputLimit = room;
            long outputRoom = Math.Max(0L, (long)outputBudget - alreadyFedOutput);
            room = Math.Min(room, outputRoom);
            long truncated = roomBeforeOutputLimit - room;
            if (truncated > 0L)
            {
                Interlocked.Add(ref _truncatedOutputSamples, truncated);
            }
            long outputPerGroup = mode == AcquireMode.PeakDetect || mode == AcquireMode.Envelope ? 2L : 1L;
            long rawPerGroup = PlanarConditioningTracker.RawSamplesPerProcessingGroup(mode, decim);
            if (rawPerGroup <= 0 || rawPerGroup > maxRaw) return 0;
            long groups = Math.Min(room / outputPerGroup, maxRaw / rawPerGroup);
            return (int)(groups * rawPerGroup);
        }
    }
}
