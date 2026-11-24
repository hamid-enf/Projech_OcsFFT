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
    /// The single time axis shared by every analog line of one acquisition
    /// session. Immutable once published: callers get a snapshot, and the
    /// snapshot is what the render and the census read.
    ///
    /// NOT thread-safe by design — the owner holds one lock and publishes
    /// whole snapshots, so a reader never sees a half-updated axis (the
    /// half-updated axis is exactly how per-channel X0 could disagree
    /// while both were "correct").
    /// </summary>
    public sealed class SharedTimeAxis
    {
        /// <summary>Hard cap on retained breakpoints. A well-behaved run has
        /// a handful (run start, rate change, deskew). Anything approaching
        /// this is a caller bug, not normal operation, and the cap keeps a
        /// runaway caller from growing the axis without bound.</summary>
        public const int MaxBreaks = 4096;

        private readonly List<TimeAxisBreak> _breaks = new List<TimeAxisBreak>();

        /// <summary>Number of retained breakpoints.</summary>
        public int Count { get { return _breaks.Count; } }

        /// <summary>True once the axis has an anchor to measure from.</summary>
        public bool IsSeeded { get { return _breaks.Count > 0; } }

        /// <summary>
        /// Seed the axis at a run's first sample. Idempotent for the same
        /// index; a different index on an already-seeded axis is a reset,
        /// which the caller must express with <see cref="Reset"/> so the
        /// intent is visible in the log rather than implied by an overwrite.
        /// </summary>
        public void Seed(long firstIndex, double secondsPerSample)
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
                return;
            }
            TimeAxisBreak cur = _breaks[_breaks.Count - 1];
            if (cur.StartIndex == firstIndex && cur.SecondsPerSample == secondsPerSample) return;
            throw new InvalidOperationException(
                "The time axis is already seeded at index " + cur.StartIndex
                + "; call Reset() to begin a new acquisition instead of re-seeding.");
        }

        /// <summary>Discard every breakpoint (a new run).</summary>
        public void Reset()
        {
            _breaks.Clear();
        }

        /// <summary>
        /// Record a monotonic rate/skew change starting at
        /// <paramref name="atIndex"/>. The new segment is anchored to the
        /// axis' OWN value at that index, so the axis stays continuous: no
        /// jump can be introduced by a break, whatever the caller passes.
        /// </summary>
        /// <param name="atIndex">First device index on the new rate.</param>
        /// <param name="secondsPerSample">New seconds per sample (&gt; 0).</param>
        /// <returns>True when a new break was appended; false when the
        /// request matched the current segment (a no-op, not an error).</returns>
        public bool Break(long atIndex, double secondsPerSample)
        {
            if (_breaks.Count == 0)
                throw new InvalidOperationException("Seed the time axis before breaking it.");
            if (!(secondsPerSample > 0.0) || !TimeAxisBreak.IsFinite(secondsPerSample))
                throw new ArgumentOutOfRangeException("secondsPerSample");
            TimeAxisBreak cur = _breaks[_breaks.Count - 1];
            if (atIndex < cur.StartIndex)
                return false;   // older than the live segment: already covered, ignore
            if (secondsPerSample == cur.SecondsPerSample && atIndex == cur.StartIndex)
                return false;   // exactly the current segment
            if (secondsPerSample == cur.SecondsPerSample)
                return false;   // same rate: no breakpoint is needed, and adding
                                // one would fragment the axis for nothing
            if (_breaks.Count >= MaxBreaks)
            {
                // NOT a throw: this method is called from the acquisition
                // feed, and an exception there would kill the run. A caller
                // that reaches the cap is breaking on jitter rather than on a
                // real rate change, so the honest response is to KEEP the
                // existing axis (the newest segment keeps applying) and let
                // the caller see that no break was taken. Degrading to the
                // last segment is bounded; throwing is not.
                return false;
            }
            // Anchor on the axis' own value: continuity is preserved by
            // construction, so no offset can be smuggled in through a break.
            double atSeconds = SecondsAt(cur, atIndex);
            _breaks.Add(new TimeAxisBreak
            {
                StartIndex = atIndex,
                StartSeconds = atSeconds,
                SecondsPerSample = secondsPerSample,
            });
            return true;
        }

        /// <summary>
        /// Seconds at device sample index <paramref name="index"/>.
        ///
        /// This is THE X of every line. It is a pure function of
        /// (shared breakpoints, index) — there is no stored X0 that could
        /// drift, and no per-line state at all.
        ///
        /// Indices before the axis' first anchor extrapolate backwards at
        /// the first segment's rate (a pre-trigger tail), which keeps the
        /// function total instead of returning a sentinel a caller might
        /// mistake for "aligned".
        /// </summary>
        public double SecondsAt(long index)
        {
            if (_breaks.Count == 0) return double.NaN;
            return SecondsAt(_breaks[_breaks.Count - 1], index);
        }

        private double SecondsAt(TimeAxisBreak segment, long index)
        {
            // Find the segment that owns this index. Walking back from the
            // newest is the common case (render reads near the head) and the
            // list is tiny; a run has a handful of breaks.
            int i = _breaks.Count - 1;
            while (i > 0 && index < _breaks[i].StartIndex) i--;
            TimeAxisBreak seg = _breaks[i];
            return seg.StartSeconds + (index - seg.StartIndex) * seg.SecondsPerSample;
        }

        /// <summary>
        /// First device index this axis can describe (its earliest anchor),
        /// or 0 when unseeded. The renderer uses it to bound a backward
        /// extrapolation request honestly instead of inventing history.
        /// </summary>
        public long FirstIndex { get { return _breaks.Count == 0 ? 0L : _breaks[0].StartIndex; } }

        /// <summary>Seconds per sample of the live (newest) segment.</summary>
        public double LiveSecondsPerSample
        {
            get { return _breaks.Count == 0 ? 0.0 : _breaks[_breaks.Count - 1].SecondsPerSample; }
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
