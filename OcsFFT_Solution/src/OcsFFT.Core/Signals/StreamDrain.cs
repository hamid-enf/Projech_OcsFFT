// =====================================================================
// ENF OcsFFT — Core / Signals / StreamDrain.cs
// ---------------------------------------------------------------------------
// R251b (the drain law): the live tick's PULL BUDGET. The scope's stream
// tick calls Generate(pointsPerTick) on every live channel; the pull
// capacity per channel is pointsPerTick / tickInterval and MUST exceed
// the channel's ARRIVAL RATE with real margin — or the run starves:
//
//   The board round that proved it (R251, three ENF channels at
//   200 kHz): the old budget divided the render allowance by the
//   ENABLED CHANNEL COUNT — 20 000/tick at one channel (606 kS/s of
//   drain vs 200 kS/s arrival, 3x headroom, smooth) collapsed to
//   6 666/tick at three channels: 202 kS/s of drain against 200 kS/s
//   of arrival, ONE PERCENT of headroom. One delayed tick (a GC pause,
//   a heavy frame) built a backlog the cap could never drain; the
//   256k-sample tap ring filled in ~1.3 s; the overflow dropped the
//   OLDEST samples (a visible jump in the trace) and every later tick
//   pulled the MAXIMUM — the heaviest pipeline work — so the UI slowed
//   further. A feedback loop: the render FPS see-sawed, the traces
//   stuttered. The channel-count divisor starved the DRAIN; the render
//   cost it tried to bound is not here at all (the chart decimates to
//   pixels — its per-frame work scales with the VISIBLE WINDOW, not
//   with the pull size).
//
// THE LAW: the pull budget is a function of the ARRIVAL RATE and the
// TICK INTERVAL ONLY — never of the channel count. The margin is
// CATCH-UP TICKS: budget = rate * interval * CatchUpTicks, so a tick
// that slipped is repaid by the next ticks pulling ahead of arrival.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The live stream tick's pull budget (the drain law).</summary>
    public static class StreamDrain
    {
        /// <summary>The floor: a slow channel still drains decisively
        /// (and the tick's fixed costs are amortized over real work).</summary>
        public const int MinPointsPerTick = 1000;

        /// <summary>The ceiling: after a long stall ONE tick may pull hard
        /// to repay the backlog, but not unboundedly (the pipeline is
        /// linear in the pull; a giant single pull would freeze the UI it
        /// is trying to save).</summary>
        public const int MaxPointsPerTick = 200000;

        /// <summary>The FIXED slice granularity of the live pull (R251c,
        /// the zero-alloc law): the tick drains in slices of exactly this
        /// many samples into one reused caller-owned buffer per channel;
        /// a tail shorter than a slice stays buffered for the next tick
        /// (&lt;= 1 tick of latency, invisible). The size is chosen under
        /// the CLR Large Object Heap threshold (85 000 bytes = 10 625
        /// doubles) so a slice buffer can NEVER retire to the LOH — the
        /// per-pull fresh arrays of the R251 round landed there (158 KB at
        /// 19 800 samples), ~90 LOH allocations/s at three channels, and
        /// the LOH is only reclaimed by Gen2 collections: the periodic GC
        /// freezes that made the render FPS see-saw.</summary>
        public const int SlicePointsPerPull = 4096;

        /// <summary>How many ticks of arrival one pull may carry — the
        /// headroom that repays a slipped tick. 3.0 = a tick can miss
        /// twice and still catch up (each subsequent tick repays one
        /// missed tick while staying current).</summary>
        public const double CatchUpTicks = 3.0;

        /// <summary>The per-tick pull budget for a channel sampling at
        /// sampleRateHz on a tick firing every tickIntervalMs. Independent
        /// of the channel count BY LAW (see the class header); the drain
        /// capacity PointsPerTick/(tickIntervalMs/1000) stays at
        /// CatchUpTicks multiples of the arrival rate wherever the clamps
        /// allow it.</summary>
        public static int PointsPerTick(double sampleRateHz, double tickIntervalMs)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz", "Sample rate must be > 0.");
            if (!(tickIntervalMs > 0))
            {
                throw new ArgumentOutOfRangeException("tickIntervalMs",
                    "Tick interval must be > 0.");
            }
            double perTick = sampleRateHz * (tickIntervalMs / 1000.0) * CatchUpTicks;
            // R63 (S3-09): cap BEFORE the cast — a perTick past int.MaxValue
            // cast to a negative int and the FLOOR clamp answered
            // MinPointsPerTick where the ceiling meant MAX (the drain
            // starved on its own overflow). The legal range is untouched.
            int budget = perTick >= MaxPointsPerTick
                ? MaxPointsPerTick
                : (int)Math.Ceiling(perTick);
            if (budget < MinPointsPerTick) budget = MinPointsPerTick;
            return budget;
        }

        /// <summary>R282ak (the DEBT-DEEPENED BUDGET — his FFT bench: the
        /// analyzer window's live tap held the drain at pull mean 229k
        /// against the 250k arrival for 198 s and the lag climbed
        /// 0.3 -> 18.3 s. The arithmetic is exact: at his 7 ticks/s the
        /// elapsed law grants 3 x 48 ms = 36,000 samples per tick, but the
        /// slice law pays only floor(36000/4096) x 4096 = 32,768 — and
        /// 7 x 32,768 = 229,376/s, the measured 229k to the sample). R251p
        /// already deepens the TIME BOX 0.5 -> 0.8 while the multi-tick
        /// debt stands, but the BUDGET never deepened with it — the deeper
        /// box had nothing more to pull. ONE condition, TWO deepenings:
        /// the same debt that deepens the box now also doubles the
        /// catch-up. A starved cadence repays its backlog instead of
        /// subsidizing the lag forever; the healthy law is UNTOUCHED (the
        /// R282af elapsed law, and the anti-oscillator guards all stand:
        /// MaxPointsPerTick still caps the single tick, the box still
        /// caps its time).</summary>
        public const double DebtCatchUpTicks = 2.0 * CatchUpTicks;

        /// <summary>R282ak: the per-tick pull budget while the multi-tick
        /// debt stands — the SAME clamps as PointsPerTick, the DEEPENED
        /// catch-up. Callers key it on the same TimeBoxFraction read that
        /// deepens the box (one condition, one home).</summary>
        public static int DebtPointsPerTick(double sampleRateHz, double tickIntervalMs)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz", "Sample rate must be > 0.");
            if (!(tickIntervalMs > 0))
            {
                throw new ArgumentOutOfRangeException("tickIntervalMs",
                    "Tick interval must be > 0.");
            }
            double perTick = sampleRateHz * (tickIntervalMs / 1000.0) * DebtCatchUpTicks;
            // R63 (S3-09): cap BEFORE the cast (the Debt twin — see
            // PointsPerTick above).
            int budget = perTick >= MaxPointsPerTick
                ? MaxPointsPerTick
                : (int)Math.Ceiling(perTick);
            if (budget < MinPointsPerTick) budget = MinPointsPerTick;
            return budget;
        }

        /// <summary>The drain capacity this budget yields, in samples per
        /// second (budget / interval) — the number the law compares against
        /// the arrival rate.</summary>
        public static double DrainCapacityHz(int pointsPerTick, double tickIntervalMs)
        {
            if (pointsPerTick < 0)
            {
                throw new ArgumentOutOfRangeException("pointsPerTick");
            }
            if (!(tickIntervalMs > 0))
            {
                throw new ArgumentOutOfRangeException("tickIntervalMs",
                    "Tick interval must be > 0.");
            }
            return pointsPerTick / (tickIntervalMs / 1000.0);
        }

        /// <summary>An EMPIRICAL drain-throughput reference, in samples
        /// per millisecond of drain time. The value was measured in a prior
        /// benchmark; it is not a guaranteed hardware-independent capacity.
        /// Actual throughput depends on acquire mode, tap consumers, channel
        /// mix, source behavior, and the time-box exemption path. Treat the
        /// derived capacity as a diagnostic estimate only — never use it by
        /// itself to reject a run. See <see cref="ChannelsServableAt"/>.</summary>
        public const double DrainPipelineSamplesPerMs = 2800.0;

        /// <summary>Estimated channel count at the given per-channel rate
        /// and time-box fraction, using the empirical throughput reference
        /// above. This is a planning/diagnostic estimate, not an admission
        /// guarantee: validate actual behavior with the worker's measured
        /// interval, pull rate, and backlog before enforcing a run guard.</summary>
        public static double ChannelsServableAt(double sampleRateHz, double timeBoxFraction)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz", "Sample rate must be > 0.");
            if (!(timeBoxFraction > 0.0) || double.IsInfinity(timeBoxFraction))
            {
                throw new ArgumentOutOfRangeException("timeBoxFraction",
                    "The time-box fraction must be > 0.");
            }
            double ceiling = DrainPipelineSamplesPerMs * 1000.0 * timeBoxFraction;
            return ceiling / sampleRateHz;
        }

        /// <summary>
        /// True when a lockstep sibling of <paramref name="channelIndex"/>
        /// has pulled during the CURRENT round-robin rotation. The caller must
        /// pass rotation-scoped progress, not tick-wide progress: the fair
        /// pass happens before the round pass and must not open the round's
        /// time-box exemption.
        /// </summary>
        public static bool HasLockstepSiblingProgress(IList<int> activeChannels,
            bool[] lockstepChannels, bool[] rotationProgress, int channelIndex)
        {
            if (activeChannels == null) throw new ArgumentNullException("activeChannels");
            if (lockstepChannels == null) throw new ArgumentNullException("lockstepChannels");
            if (rotationProgress == null) throw new ArgumentNullException("rotationProgress");
            if (lockstepChannels.Length != rotationProgress.Length)
                throw new ArgumentException("Lockstep and rotation-progress arrays must have the same length.");
            if (channelIndex < 0 || channelIndex >= lockstepChannels.Length)
                throw new ArgumentOutOfRangeException("channelIndex");

            for (int i = 0; i < activeChannels.Count; i++)
            {
                int sibling = activeChannels[i];
                if (sibling == channelIndex || sibling < 0
                    || sibling >= lockstepChannels.Length) continue;
                if (lockstepChannels[sibling] && rotationProgress[sibling]) return true;
            }
            return false;
        }

        /// <summary>R251p (the fair share): the round-robin catch-up
        /// phase's BASE time-box fraction. The one-slice-per-channel fair
        /// pass runs separately before this box; the fraction bounds the
        /// continuation round, not every operation in the tick.</summary>
        public const double BaseTimeBoxFraction = 0.5;

        /// <summary>R251p: the DEEPENED round time-box fraction —
        /// engaged only while the live backlog carries a multi-tick DEBT
        /// (see TimeBoxFraction). At the old empirical 2.8k samples/ms
        /// reference, the arithmetic estimates about 1.4 M/s at 0.5 and
        /// 2.24 M/s at 0.8. These are planning estimates, not guaranteed
        /// service rates; actual pull and backlog remain authoritative.</summary>
        public const double DebtTimeBoxFraction = 0.8;

        /// <summary>R251p: how many FULL per-tick budgets of backlog
        /// constitute a debt. Four: a one-tick stall spike (one budget of
        /// arrival, repaid at the 3x catch-up rate in a tick or two) can
        /// never trigger the deepened box; only a SUSTAINED deficit —
        /// arrival above the box ceiling for several seconds — does. When
        /// the debt is repaid the box returns to base, and the backlog
        /// saw-tooths around the threshold by design (never a drop: the
        /// wall holds ~10x the threshold at 100 kS/s).</summary>
        public const double DebtBacklogTicks = 4.0;

        /// <summary>R251p (the fair share): the DEMAND-AWARE time box.
        /// backlogSamples = the deepest live ring's pending count;
        /// pointsPerTick = the per-channel pull budget. Healthy backlog
        /// (including one-tick stall spikes) keeps the base box; a debt
        /// deeper than DebtBacklogTicks budgets deepens it while the debt
        /// lasts. Degenerate inputs keep the safe base — never throws.</summary>
        /// <summary>Bound a shared-ADC channel's next pull by its TRUE
        /// wire-grid lead over the least advanced channel. A gap can move
        /// this cursor without changing the number of delivered samples;
        /// sample-count fairness alone cannot heal that misalignment. The
        /// lagging sibling must actually have data, otherwise the leader
        /// keeps moving and no existing samples are discarded.</summary>
        public static int SharedGridAllowance(long wireCursor, long leastWireCursor,
            int slice, bool siblingCanCatchUp)
        {
            if (slice < 0) throw new ArgumentOutOfRangeException("slice");
            if (wireCursor < 0 || leastWireCursor < 0)
                throw new ArgumentOutOfRangeException("wireCursor", "ADC grid indices must be nonnegative.");
            if (!siblingCanCatchUp || wireCursor <= leastWireCursor) return slice;
            // Both cursors are nonnegative, so their ordered difference is
            // representable even when the run is near Int64.MaxValue.
            long lead = wireCursor - leastWireCursor;
            return lead >= slice ? 0 : slice - (int)lead;
        }

        /// <summary>R754 (the channel race): the drain's COMPLETE lockstep
        /// decision, extracted so the POLICY — not just the arithmetic — can be
        /// tested, and so the two drain passes cannot drift apart again.
        ///
        /// The defect this replaces: both passes passed the sibling's liveness
        /// as `siblingCanCatchUp`, so a DRY sibling returned the full slice and
        /// released the leader from every bound. The guard was disabled by the
        /// exact condition it exists for. The reported run reached a lead of
        /// 139,700 samples — 34x the one-slice bound — and the lagging trace sat
        /// off screen until Stop/Run.
        ///
        /// The policy:
        ///   * the bound ALWAYS applies (a dry sibling does not license the
        ///     leader to advance);
        ///   * a sibling that CAN pull is simply waited for — no budget is
        ///     burned, because waiting is not a stall;
        ///   * only a sibling that stays dry for `releaseTicks` consecutive
        ///     DRY rounds releases exactly one round, so a genuinely dead
        ///     channel cannot freeze the display. One slice per releaseTicks is
        ///     ~0.8 %/2 s at a 16 ms tick: bounded, and it cannot ratchet while
        ///     the laggard is alive.
        /// </summary>
        /// <param name="nextHoldTicks">The caller's new consecutive-dry-round
        /// counter. The caller stores it verbatim — it does not reason about it,
        /// which is how the old counter drifted.</param>
        public static int LockstepDrainAllowance(long wireCursor, long leastWireCursor,
            int slice, bool siblingDry, int holdTicks, int releaseTicks, out int nextHoldTicks)
        {
            if (slice < 0) throw new ArgumentOutOfRangeException("slice");
            if (releaseTicks < 1) throw new ArgumentOutOfRangeException("releaseTicks");
            if (wireCursor < 0 || leastWireCursor < 0)
                throw new ArgumentOutOfRangeException("wireCursor", "ADC grid indices must be nonnegative.");
            nextHoldTicks = 0;
            // Level or lagging: nothing to bound — take a full slice.
            if (wireCursor <= leastWireCursor) return slice;
            int allow = SharedGridAllowance(wireCursor, leastWireCursor, slice, true);
            // Still converging below the bound: allowance-sized, budget fresh.
            if (allow > 0) return allow;
            // At the bound. If the sibling can pull at all, this is a backlog,
            // not a stall — wait for it, and do not spend the release budget:
            // a laggard that alternates dry/wet must NEVER accumulate releases.
            if (!siblingDry) return 0;
            if (holdTicks + 1 > releaseTicks) return slice;   // dead sibling: one round, then re-arm
            nextHoldTicks = holdTicks + 1;
            return 0;
        }

        /// <summary>Newest common, half-open sample-index window for two
        /// independently drained channels of ONE ADC grid. A faster sibling
        /// must never make an older but still valid paired suffix vanish.
        /// Never tail-align by received count or synthesize missing codes.</summary>
        public static bool TryCommonPairWindow(long startA, long endA,
            long startB, long endB, long maxSamples, out long lo, out long hi)
        {
            lo = hi = 0;
            if (maxSamples <= 0 || startA < 0 || startB < 0
                || endA <= startA || endB <= startB) return false;
            hi = Math.Min(endA, endB); // exclusive shared head, NOT the faster head
            lo = Math.Max(startA, startB);
            // Subtract only the window length that actually exists, avoiding
            // overflow at Int64 extremes and preserving the absolute grid.
            if (hi - lo > maxSamples) lo = hi - maxSamples;
            return hi - lo >= 2;
        }

        /// <summary>M3 decision payload for synchronized channel-aligned skips.</summary>
        public struct SynchronizedSkipDecision
        {
            public bool ShouldSkip;
            public long TargetWireIndex;
            public long SkippedSamples;
            public int ChannelCount;
        }

        /// <summary>M3 (channel-aligned skip law): when compatibility staging or
        /// drain rings accumulate backlog past <paramref name="maxBacklogSamples"/>,
        /// compute ONE shared wire index so every lockstep channel skips the exact
        /// same time span instead of overflowing one channel independently.</summary>
        public static SynchronizedSkipDecision EvaluateSynchronizedSkip(
            long[] wireCursors,
            int[] bufferedCounts,
            long maxBacklogSamples,
            long retainMarginSamples)
        {
            if (wireCursors == null) throw new ArgumentNullException("wireCursors");
            if (bufferedCounts == null) throw new ArgumentNullException("bufferedCounts");
            if (wireCursors.Length != bufferedCounts.Length)
                throw new ArgumentException("Wire cursor and buffered count arrays must match.");
            return EvaluateSynchronizedSkip(
                wireCursors, bufferedCounts, wireCursors.Length, maxBacklogSamples, retainMarginSamples);
        }

        /// <summary>Active-count overload allowing zero-allocation calls from
        /// fixed scratch arrays in the drain loop.</summary>
        public static SynchronizedSkipDecision EvaluateSynchronizedSkip(
            long[] wireCursors,
            int[] bufferedCounts,
            int activeCount,
            long maxBacklogSamples,
            long retainMarginSamples)
        {
            if (wireCursors == null) throw new ArgumentNullException("wireCursors");
            if (bufferedCounts == null) throw new ArgumentNullException("bufferedCounts");
            if (activeCount < 0 || activeCount > wireCursors.Length || activeCount > bufferedCounts.Length)
                throw new ArgumentOutOfRangeException("activeCount", "Active count exceeds array length.");
            if (maxBacklogSamples <= 0)
                throw new ArgumentOutOfRangeException("maxBacklogSamples", "Backlog threshold must be > 0.");
            if (retainMarginSamples < 0)
                throw new ArgumentOutOfRangeException("retainMarginSamples", "Retain margin cannot be negative.");

            SynchronizedSkipDecision empty = default(SynchronizedSkipDecision);
            int n = activeCount;
            if (n == 0) return empty;

            long minCursor = long.MaxValue;
            long commonHead = long.MaxValue;
            for (int i = 0; i < n; i++)
            {
                long cursor = wireCursors[i];
                int buffered = bufferedCounts[i];
                if (cursor < 0)
                    throw new ArgumentOutOfRangeException("wireCursors", "Wire cursor cannot be negative.");
                if (buffered < 0)
                    throw new ArgumentOutOfRangeException("bufferedCounts", "Buffered count cannot be negative.");
                long head = cursor > long.MaxValue - buffered ? long.MaxValue : cursor + buffered;
                if (cursor < minCursor) minCursor = cursor;
                if (head < commonHead) commonHead = head;
            }
            if (commonHead <= minCursor) return empty;
            long backlog = commonHead - minCursor;
            if (backlog <= maxBacklogSamples) return empty;

            long retain = Math.Min(retainMarginSamples, maxBacklogSamples);
            long target = commonHead - retain;
            if (target <= minCursor) return empty;

            return new SynchronizedSkipDecision
            {
                ShouldSkip = true,
                TargetWireIndex = target,
                SkippedSamples = target - minCursor,
                ChannelCount = n
            };
        }

        public static double TimeBoxFraction(long backlogSamples, int pointsPerTick)
        {
            if (pointsPerTick <= 0) return BaseTimeBoxFraction;
            if (backlogSamples < 0) return BaseTimeBoxFraction;
            return backlogSamples > (long)(DebtBacklogTicks * pointsPerTick)
                ? DebtTimeBoxFraction
                : BaseTimeBoxFraction;
        }
    }
}
