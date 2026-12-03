// =====================================================================
// ENF OcsFFT — Core / Signals / SharedTimeAxis.cs
// ---------------------------------------------------------------------
// ONE time axis for every channel of one acquisition.
//
// WHY THIS FILE EXISTS
//
// A scope's channels do not have independent timelines. The board samples
// every channel at the SAME INSTANT off the same ADC clock, so a sample
// index i denotes one instant of EVERY channel. LeCroy's timebase note
// states the same law for real instruments:
//
//     "The horizontal position of a waveform is determined using the
//      trigger event as the definition of time zero ... Waveform display
//      is also carried out using this definition."
//     "the voltage on each input channel is sampled and measured at the
//      same instant, which allows very reliable time measurements
//      between different channels."
//
// The application used to violate this: every line integrated its OWN
// X origin through its OWN epoch chain (_mirrorEpochs[line] ->
// X0 += ...). That arithmetic is CORRECT per channel and therefore free
// to disagree BETWEEN channels. It did: one lost datagram on one channel
// produced a permanent offset on the glass (a 4096-sample hole = 4.096 ms
// at 1 MS/s, measured and reproduced), and the reported run carried a
// 16.4 ms offset that never healed until Stop/Run.
//
// THE LAW THIS FILE ENFORCES
//
//     X = f(wire index)        -- a FUNCTION, not an accumulator
//
// A function cannot diverge from itself. Two channels given the same
// index get the same X by construction, not by agreement. A channel that
// is missing samples does not move: it has no sample at that index, and
// the renderer shows an honest hole.
//
// EVENTS (rate changes, deskew, a new run) are recorded as an ORDERED
// list of breakpoints. The list is shared, so every channel crosses the
// same breakpoint at the same index. Per-channel "skew" is a deliberate
// user transform and enters as an offset AFTER the axis, never inside it.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A rate change or a new run. Between two breaks the mapping
    /// from a device sample index to seconds is a straight line.</summary>
    public struct TimeAxisBreak
    {
        /// <summary>First device sample index covered by this segment.</summary>
        public long StartIndex;
        /// <summary>Seconds at <see cref="StartIndex"/> (the anchor).</summary>
        public double StartSeconds;
        /// <summary>Seconds per sample inside this segment. &gt; 0.</summary>
        public double SecondsPerSample;

        public void Validate()
        {
            if (StartIndex < 0)
                throw new ArgumentException("A time axis break cannot start at a negative sample index.");
            if (!IsFinite(StartSeconds))
                throw new ArgumentException("A time axis break needs a finite StartSeconds.");
            if (!(SecondsPerSample > 0.0) || !IsFinite(SecondsPerSample))
                throw new ArgumentException("A time axis break needs a positive, finite SecondsPerSample.");
        }

        internal static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }

    /// <summary>
    /// Immutable timebase snapshot used by one render pass. The sample-index
    /// mapping is lock-free and stable even while acquisition publishes a
    /// later rate transition for the next pass.
    /// </summary>
    public sealed class SharedTimeAxisSnapshot
    {
        private readonly TimeAxisBreak[] _breaks;

        internal SharedTimeAxisSnapshot(TimeAxisBreak[] breaks)
        {
            _breaks = breaks ?? new TimeAxisBreak[0];
        }

        public int Count { get { return _breaks.Length; } }
        public bool IsSeeded { get { return _breaks.Length != 0; } }
        public long FirstIndex { get { return _breaks.Length == 0 ? 0L : _breaks[0].StartIndex; } }
        /// <summary>Start of the newest rate segment in this immutable snapshot.</summary>
        public long LatestBreakIndex { get { return _breaks.Length == 0 ? 0L : _breaks[_breaks.Length - 1].StartIndex; } }

        /// <summary>Return the segment containing an index in this immutable snapshot.</summary>
        public bool TryGetSegmentAt(long index, out TimeAxisBreak segment)
        {
            long ignoredNext;
            return TryGetSegmentSpanAt(index, out segment, out ignoredNext);
        }

        /// <summary>Return the segment containing <paramref name="index"/> and the
        /// start index of the following segment (or <see cref="long.MaxValue"/> if none).</summary>
        public bool TryGetSegmentSpanAt(long index, out TimeAxisBreak segment, out long nextSegmentStartIndex)
        {
            segment = default(TimeAxisBreak);
            nextSegmentStartIndex = long.MaxValue;
            if (_breaks.Length == 0 || index < _breaks[0].StartIndex) return false;
            int lo = 0, hi = _breaks.Length - 1;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo + 1) >> 1);
                if (_breaks[mid].StartIndex <= index) lo = mid;
                else hi = mid - 1;
            }
            segment = _breaks[lo];
            if (lo + 1 < _breaks.Length) nextSegmentStartIndex = _breaks[lo + 1].StartIndex;
            return true;
        }

        public double SecondsAt(long index)
        {
            int segmentHint = -1;
            return SecondsAt(index, ref segmentHint);
        }

        /// <summary>
        /// Resolve a monotonically walked index using a caller-owned segment
        /// cursor. The normal case stays inside the hinted piecewise-linear
        /// segment and is O(1); a binary search is performed only when the
        /// caller crosses a breakpoint or moves outside the hinted segment.
        /// The returned value is bit-for-bit the same expression as
        /// SecondsAt(long), and the immutable snapshot makes the cursor safe
        /// for the lifetime of a render pass.
        /// </summary>
        public double SecondsAt(long index, ref int segmentHint)
        {
            int count = _breaks.Length;
            if (count == 0) return double.NaN;

            int hint = segmentHint;
            if (hint >= 0 && hint < count
                && _breaks[hint].StartIndex <= index
                && (hint == count - 1 || index < _breaks[hint + 1].StartIndex))
            {
                TimeAxisBreak hinted = _breaks[hint];
                return hinted.StartSeconds + (index - hinted.StartIndex) * hinted.SecondsPerSample;
            }

            int lo = 0, hi = count - 1;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo + 1) >> 1);
                if (_breaks[mid].StartIndex <= index) lo = mid;
                else hi = mid - 1;
            }
            segmentHint = lo;
            TimeAxisBreak seg = _breaks[lo];
            return seg.StartSeconds + (index - seg.StartIndex) * seg.SecondsPerSample;
        }

        public bool TryGetIndexAtOrBeforeSeconds(double seconds, out long index)
        {
            return TryGetIndexAtSeconds(seconds, false, out index);
        }

        public bool TryGetIndexAtOrAfterSeconds(double seconds, out long index)
        {
            return TryGetIndexAtSeconds(seconds, true, out index);
        }

        public bool TryGetFractionalIndex(double seconds, out double index)
        {
            index = 0.0;
            if (_breaks.Length == 0 || !TimeAxisBreak.IsFinite(seconds)) return false;
            TimeAxisBreak seg = _breaks[FindSegmentForSeconds(seconds)];
            double candidate = seg.StartIndex + (seconds - seg.StartSeconds) / seg.SecondsPerSample;
            if (!TimeAxisBreak.IsFinite(candidate) || candidate < (double)long.MinValue
                || candidate >= 9223372036854775808.0) return false;
            index = candidate;
            return true;
        }

        private bool TryGetIndexAtSeconds(double seconds, bool roundUp, out long index)
        {
            index = 0;
            if (_breaks.Length == 0 || !TimeAxisBreak.IsFinite(seconds)) return false;
            TimeAxisBreak seg = _breaks[FindSegmentForSeconds(seconds)];
            double candidate = seg.StartIndex + (seconds - seg.StartSeconds) / seg.SecondsPerSample;
            if (!TimeAxisBreak.IsFinite(candidate) || candidate < (double)long.MinValue
                || candidate >= 9223372036854775808.0) return false;
            double rounded = roundUp ? Math.Ceiling(candidate) : Math.Floor(candidate);
            if (rounded < (double)long.MinValue || rounded >= 9223372036854775808.0) return false;
            long guess = (long)rounded;
            // SecondsAt subtracts the first (nonnegative) anchor in Int64.
            // Do not probe earlier indices where that subtraction would wrap.
            long min = long.MinValue + _breaks[0].StartIndex;
            if (guess < min) return false;
            // Inverse division is rounded independently of the forward map.
            // Correct against the actual forward values, including across rate
            // breaks; a bounded fast path covers normal acquisition grids.
            for (int step = 0; step < 8; step++)
            {
                double value = SecondsAt(guess);
                if (roundUp)
                {
                    if (value < seconds) { if (guess == long.MaxValue) return false; guess++; continue; }
                    if (guess > min && SecondsAt(guess - 1) >= seconds) { guess--; continue; }
                }
                else
                {
                    if (value > seconds) { if (guess == min) return false; guess--; continue; }
                    if (guess < long.MaxValue && SecondsAt(guess + 1) <= seconds) { guess++; continue; }
                }
                index = guess;
                return true;
            }

            // Plateaus at very large times can span many indices. Find the
            // lower/upper bound rather than making an arbitrary correction cap
            // or claiming that equal representable times identify one sample.
            if (roundUp && SecondsAt(long.MaxValue) < seconds) return false;
            if (!roundUp && SecondsAt(min) > seconds) return false;
            ulong lo = unchecked((ulong)(min ^ long.MinValue));
            ulong hi = ulong.MaxValue;
            while (lo < hi)
            {
                ulong mid = lo + ((hi - lo) >> 1);
                if (!roundUp && mid < hi) mid++; // upper-bound search
                long probe = unchecked((long)mid) ^ long.MinValue;
                double value = SecondsAt(probe);
                if (roundUp)
                {
                    if (value >= seconds) hi = mid;
                    else lo = mid + 1;
                }
                else
                {
                    if (value <= seconds) lo = mid;
                    else hi = mid - 1;
                }
            }
            index = unchecked((long)lo) ^ long.MinValue;
            return true;
        }

        private int FindSegmentForSeconds(double seconds)
        {
            int lo = 0, hi = _breaks.Length - 1;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                double boundary = SecondsAt(_breaks[mid + 1].StartIndex);
                if (seconds < boundary) hi = mid;
                else lo = mid + 1;
            }
            return lo;
        }
    }

    /// <summary>
    /// A piecewise-linear sample-index timebase for one physical clock
    /// domain. Callers may share an instance between synchronized channels;
    /// unrelated or independently paced clocks must use separate instances.
    /// All mutation and lookup operations are internally synchronized so
    /// acquisition feeds and UI render/cursor reads observe complete breaks.
    /// </summary>
    public sealed class SharedTimeAxis
    {
        /// <summary>Hard cap on retained breakpoints. A well-behaved run has
        /// a handful (run start, rate change, deskew). Anything approaching
        /// this is a caller bug, not normal operation, and the cap keeps a
        /// runaway caller from growing the axis without bound.</summary>
        public const int MaxBreaks = 4096;

        private readonly object _gate = new object();
        private readonly List<TimeAxisBreak> _breaks = new List<TimeAxisBreak>();
        private SharedTimeAxisSnapshot _snapshot = new SharedTimeAxisSnapshot(new TimeAxisBreak[0]);

        /// <summary>Number of retained breakpoints.</summary>
        public int Count { get { lock (_gate) { return _breaks.Count; } } }

        /// <summary>True once the axis has an anchor to measure from.</summary>
        public bool IsSeeded { get { lock (_gate) { return _breaks.Count > 0; } } }

        /// <summary>
        /// Seed the axis at a run's first sample. Idempotent for the same
        /// index; a different index on an already-seeded axis is a reset,
        /// which the caller must express with <see cref="Reset"/> so the
        /// intent is visible in the log rather than implied by an overwrite.
        /// </summary>
        public void Seed(long firstIndex, double secondsPerSample)
        {
            lock (_gate)
            {
            // THE ANCHOR IS firstIndex * dx, NOT ZERO.
            //
            // The law is "X is a function of the device index", and the
            // function every reader already relies on is X = index / rate.
            // Seeding at 0 would make X a function of index MINUS a base --
            // still shared, but no longer absolute, and the R595/C38 case
            // asserts the absolute form: a single chunk fed at wireStart
            // 1,000,000 at 1000 Hz must report an origin of 1000.0 s and a
            // span of 0.099 s, never an origin of 0.
            //
            // Anchoring here also makes the first segment bit-identical to
            // the old per-line accumulator on a contiguous stream, which is
            // why the index law changes nothing else about the picture.
            //
            // The product is guarded, not assumed. Seed() is called from
            // FeedStreamMirror, i.e. from the acquisition feed, and an
            // exception there would kill the run for a reason that is purely
            // cosmetic (an absurd index/rate pair has no drawable picture
            // either way). An overflow degrades to a run-relative origin
            // instead of throwing; Validate() below would otherwise reject
            // the non-finite anchor.
            double anchorSeconds = firstIndex * secondsPerSample;
            if (!TimeAxisBreak.IsFinite(anchorSeconds)) anchorSeconds = 0.0;
            var seed = new TimeAxisBreak
            {
                StartIndex = firstIndex,
                StartSeconds = anchorSeconds,
                SecondsPerSample = secondsPerSample,
            };
            seed.Validate();
            if (_breaks.Count == 0)
            {
                _breaks.Add(seed);
                PublishSnapshotLocked();
                return;
            }
            TimeAxisBreak cur = _breaks[_breaks.Count - 1];
            if (cur.StartIndex == firstIndex && cur.SecondsPerSample == secondsPerSample) return;
            throw new InvalidOperationException(
                "The time axis is already seeded at index " + cur.StartIndex
                + "; call Reset() to begin a new acquisition instead of re-seeding.");
            }
        }

        /// <summary>Discard every breakpoint (a new run).</summary>
        public void Reset()
        {
            lock (_gate)
            {
                _breaks.Clear();
                PublishSnapshotLocked();
            }
        }

        /// <summary>
        /// Record a monotonic rate/skew change starting at
        /// <paramref name="atIndex"/>. The new segment is anchored to the
        /// axis' OWN value at that index, so the axis stays continuous: no
        /// jump can be introduced by a break, whatever the caller passes.
        /// </summary>
        /// <param name="atIndex">First device index on the new rate.</param>
        /// <param name="secondsPerSample">New seconds per sample (&gt; 0).</param>
        /// <returns>True when a break was appended or replaced. False for a
        /// matching segment, an older index, or exhausted break capacity.
        /// Callers must distinguish these cases before accepting a new rate.</returns>
        public bool Break(long atIndex, double secondsPerSample)
        {
            lock (_gate)
            {
            if (_breaks.Count == 0)
                throw new InvalidOperationException("Seed the time axis before breaking it.");
            if (!(secondsPerSample > 0.0) || !TimeAxisBreak.IsFinite(secondsPerSample))
                throw new ArgumentOutOfRangeException("secondsPerSample");
            TimeAxisBreak cur = _breaks[_breaks.Count - 1];
            if (atIndex < cur.StartIndex)
                return false;   // older than the live segment: already covered, ignore
            if (secondsPerSample == cur.SecondsPerSample)
                return false;   // same rate: no breakpoint is needed, and adding
                                // one would fragment the axis for nothing
            if (atIndex == cur.StartIndex)
            {
                // A second channel may report the same rate transition at
                // the exact same wire index. Replace the zero-length tail
                // segment instead of retaining duplicate break indices.
                _breaks[_breaks.Count - 1] = new TimeAxisBreak
                {
                    StartIndex = atIndex,
                    StartSeconds = cur.StartSeconds,
                    SecondsPerSample = secondsPerSample,
                };
                PublishSnapshotLocked();
                return true;
            }
            if (_breaks.Count >= MaxBreaks)
            {
                // Keep the existing axis. Callers must reject a genuine rate
                // change rather than assigning it the previous segment's clock.
                return false;
            }
            // Anchor on the axis' own value: continuity is preserved by
            // construction, so no offset can be smuggled in through a break.
            double atSeconds = SecondsAtFromBreaksLocked(atIndex);
            _breaks.Add(new TimeAxisBreak
            {
                StartIndex = atIndex,
                StartSeconds = atSeconds,
                SecondsPerSample = secondsPerSample,
            });
            PublishSnapshotLocked();
            return true;
            }
        }

        /// <summary>Return the current immutable timebase snapshot. A snapshot
        /// is re-created only when a rate breakpoint changes; render passes
        /// share it across all channels in the same clock domain.</summary>
        public SharedTimeAxisSnapshot GetSnapshot()
        {
            lock (_gate) { return _snapshot; }
        }

        public double SecondsAt(long index)
        {
            return GetSnapshot().SecondsAt(index);
        }

        public bool TryGetIndexAtOrBeforeSeconds(double seconds, out long index)
        {
            return GetSnapshot().TryGetIndexAtOrBeforeSeconds(seconds, out index);
        }

        public bool TryGetIndexAtOrAfterSeconds(double seconds, out long index)
        {
            return GetSnapshot().TryGetIndexAtOrAfterSeconds(seconds, out index);
        }

        public bool TryGetFractionalIndex(double seconds, out double index)
        {
            return GetSnapshot().TryGetFractionalIndex(seconds, out index);
        }

        private double SecondsAtFromBreaksLocked(long index)
        {
            if (_breaks.Count == 0) return double.NaN;
            int lo = 0, hi = _breaks.Count - 1;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo + 1) >> 1);
                if (_breaks[mid].StartIndex <= index) lo = mid;
                else hi = mid - 1;
            }
            TimeAxisBreak seg = _breaks[lo];
            return seg.StartSeconds + (index - seg.StartIndex) * seg.SecondsPerSample;
        }

        private void PublishSnapshotLocked()
        {
            _snapshot = new SharedTimeAxisSnapshot(_breaks.ToArray());
        }

        /// <summary>
        /// First device index this axis can describe (its earliest anchor),
        /// or 0 when unseeded. The renderer uses it to bound a backward
        /// extrapolation request honestly instead of inventing history.
        /// </summary>
        public long FirstIndex { get { lock (_gate) { return _breaks.Count == 0 ? 0L : _breaks[0].StartIndex; } } }

        /// <summary>Seconds per sample of the live (newest) segment.</summary>
        public double LiveSecondsPerSample
        {
            get { lock (_gate) { return _breaks.Count == 0 ? 0.0 : _breaks[_breaks.Count - 1].SecondsPerSample; } }
        }

        /// <summary>
        /// Applies a deliberate, USER-REQUESTED offset (the deskew knob) to a
        /// value this axis produced. Kept OUT of the axis on purpose: an
        /// operator transform must never be able to move one channel's clock
        /// relative to another's inside the shared mapping, or the axis would
        /// stop being a function of the wire index.
        /// </summary>
        public static double ApplyUserOffset(double axisSeconds, double userOffsetSeconds)
        {
            if (!TimeAxisBreak.IsFinite(userOffsetSeconds)) return axisSeconds;
            return axisSeconds + userOffsetSeconds;
        }
    }
}
