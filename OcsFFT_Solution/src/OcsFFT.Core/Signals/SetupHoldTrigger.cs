// =====================================================================
// ENF OcsFFT — Core / Signals / SetupHoldTrigger.cs
// ---------------------------------------------------------------------------
// R282at-B24 (his order «هر کدوم که بدرد میخوره پیاده‌اش کن» — the V4
// report's ONE genuinely new trigger): the Setup & Hold violation
// trigger. Two channels, one clock:
//
//     the TRIGGER channel is the CLOCK; a second DATA channel is fed
//     alongside (SetupHoldFeed — the IStreamTrigger adapter the capture
//     loop drives with SetData BEFORE each clock sample).
//
// Semantics (the digital-designer's definition, documented + tested):
//   * a CLOCK edge (Schmitt-banded, configurable direction) at sample c
//     opens its inspection;
//   * SETUP violation: a data transition inside (c - setup, c] — the
//     data moved too late to be stable at the edge. Fires AT c.
//   * HOLD violation: a data transition inside (c, c + hold] — the data
//     moved too early after the edge. Fires AT the data sample.
//   * a data transition exactly ON the clock sample is a setup
//     violation (the (c-setup, c] window is closed on the right);
//   * one conviction per clock edge: a setup fire closes that edge's
//     hold window; a new clock edge supersedes any open window;
//   * chunking-invariant (all state lives between Feed calls); Reset()
//     returns to the born state.
//   * S12-01 (the V2 audit's first-sample item): the first sample SEEDS
//     the band state — an unknown start side is not an edge. A static
//     clock and a static data line never fire at index 0.
//   * a non-finite input or a missing/reordered index invalidates both
//     channels' edge and pending-window state; fresh samples must re-seed.
//
// The honest limits, documented: the two streams are sampled at the SAME
// rate and are index-aligned (the adapter's own precondition); a
// sub-sample skew cannot be seen by any discrete-time trigger.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The setup &amp; hold violation trigger: the clock on the
    /// trigger channel, the data on a second channel, violations at the
    /// sample that commits them.</summary>
    public sealed class SetupHoldTrigger
    {
        private readonly double _sampleRateHz;
        private readonly long _setupSamples;
        private readonly long _holdSamples;
        private readonly double _clockLevel;
        private readonly double _dataLevel;
        // R669 (B8): ONE band cannot serve two channels. The clock
        // rides the trigger channel and the data rides a second channel,
        // and each channel has its own volts-to-raw scale (probe x,
        // range, offset). A single raw band is therefore the correct
        // band for at most one of them: on a 1X clock and a 10X data
        // probe the same raw number is a 10x different band in volts.
        private readonly double _clockHysteresis;
        private readonly double _dataHysteresis;
        private readonly TriggerEdge _clockEdge;

        internal double SampleRateHz { get { return _sampleRateHz; } }

        private int _clockState;      // -1 below, 0 unknown, +1 above
        private int _dataState;
        private long _lastDataEdge;   // -1 = none seen
        private long _lastClockEdge;  // -1 = none seen
        private long _holdDeadline;   // -1 = no open window
        private bool _haveLastIndex;
        private long _lastIndex;

        /// <summary>The historical shape: one band for both lines. Kept
        /// so existing callers compile; it is correct only when the two
        /// channels share a scale.</summary>
        public SetupHoldTrigger(double sampleRateHz, double setupSeconds,
            double holdSeconds, double clockLevel, double dataLevel,
            double hysteresis, TriggerEdge clockEdge)
            : this(sampleRateHz, setupSeconds, holdSeconds, clockLevel,
                dataLevel, hysteresis, hysteresis, clockEdge)
        {
        }

        /// <summary>R669 (B8): a band per channel, each already converted
        /// into ITS OWN channel's raw scale by the caller.</summary>
        public SetupHoldTrigger(double sampleRateHz, double setupSeconds,
            double holdSeconds, double clockLevel, double dataLevel,
            double clockHysteresis, double dataHysteresis, TriggerEdge clockEdge)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (double.IsNaN(clockLevel) || double.IsInfinity(clockLevel))
                throw new ArgumentOutOfRangeException("clockLevel");
            if (double.IsNaN(dataLevel) || double.IsInfinity(dataLevel))
                throw new ArgumentOutOfRangeException("dataLevel");
            if (double.IsNaN(clockHysteresis) || double.IsInfinity(clockHysteresis) || clockHysteresis < 0)
                throw new ArgumentOutOfRangeException("clockHysteresis");
            if (double.IsNaN(dataHysteresis) || double.IsInfinity(dataHysteresis) || dataHysteresis < 0)
                throw new ArgumentOutOfRangeException("dataHysteresis");
            _sampleRateHz = sampleRateHz;
            _setupSamples = DurationSamples(setupSeconds, sampleRateHz, "setupSeconds", true);
            _holdSamples = DurationSamples(holdSeconds, sampleRateHz, "holdSeconds", false);
            _clockLevel = clockLevel;
            _dataLevel = dataLevel;
            _clockHysteresis = clockHysteresis;
            _dataHysteresis = dataHysteresis;
            _clockEdge = clockEdge;
            Reset();
        }

        private static long DurationSamples(double seconds, double rate, string name, bool setup)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException(name);
            // Setup uses an open lower boundary; hold uses a closed upper
            // boundary. Thus integer sample distances are < ceil(setup)
            // but <= floor(hold), never beyond the requested interval.
            double count = SnapIntegralSamples(seconds * rate);
            double samples = setup ? Math.Ceiling(count) : Math.Floor(count);
            // long.MaxValue rounds to 2^63 as a double; equality is already
            // outside the representable positive Int64 range.
            if (double.IsInfinity(samples) || samples >= long.MaxValue)
                throw new ArgumentOutOfRangeException(name, "Duration exceeds the sample-index range.");
            return (long)samples;
        }

        private static double SnapIntegralSamples(double value)
        {
            if (value < 1 || double.IsInfinity(value)) return value;
            double nearest = Math.Round(value);
            return Math.Abs(value - nearest) <= 1e-15 * Math.Abs(value) ? nearest : value;
        }

        /// <summary>One sample pair (same index, same rate). Returns the
        /// index of the committing sample when a violation occurs, else
        /// -1.</summary>
        public long Feed(long index, double clock, double data)
        {
            if (_haveLastIndex && (_lastIndex == long.MaxValue || index != _lastIndex + 1)) Reset();
            if (double.IsNaN(clock) || double.IsInfinity(clock) || double.IsNaN(data) || double.IsInfinity(data))
            {
                Reset();
                return -1;
            }
            _haveLastIndex = true;
            _lastIndex = index;
            // the data edge detector runs first: a transition on THIS
            // sample must be visible to the setup window of a clock edge
            // on the SAME sample (the closed-right rule above)
            bool dataEdgeNow = DetectEdge(ref _dataState, data, _dataLevel, _dataHysteresis, EdgeDir.Either);
            if (dataEdgeNow) _lastDataEdge = index;

            bool clockEdgeNow = DetectEdge(ref _clockState, clock, _clockLevel, _clockHysteresis,
                _clockEdge == TriggerEdge.Falling ? EdgeDir.Falling
                    : _clockEdge == TriggerEdge.Both ? EdgeDir.Either
                    : EdgeDir.Rising);
            if (clockEdgeNow)
            {
                _lastClockEdge = index;
                _holdDeadline = index > long.MaxValue - _holdSamples ? long.MaxValue : index + _holdSamples;
                // SETUP: a data transition in (c - setup, c]
                if (_lastDataEdge >= 0
                    && _lastDataEdge > index - _setupSamples
                    && _lastDataEdge <= index)
                {
                    _holdDeadline = -1;   // this clock edge is already convicted
                    return index;
                }
                return -1;
            }
            if (dataEdgeNow && _holdDeadline >= 0)
            {
                // HOLD: a data transition in (c, c + hold]
                if (index > _lastClockEdge && index <= _holdDeadline)
                {
                    _holdDeadline = -1;   // one conviction per window
                    return index;
                }
            }
            return -1;
        }

        public void Reset()
        {
            _clockState = 0;
            _dataState = 0;
            _lastDataEdge = -1;
            _lastClockEdge = -1;
            _holdDeadline = -1;
            _haveLastIndex = false;
            _lastIndex = 0;
        }

        private enum EdgeDir { Rising, Falling, Either }

        /// <summary>The Schmitt-banded edge detector shared by both
        /// channels. A crossing in the unasked direction still moves the
        /// state (it re-arms the asked direction) but never fires.
        /// S12-01 (the V2 audit's first-sample item): the UNKNOWN state
        /// (0) only SEEDS the band — the first sample establishes which
        /// side the line starts on and NEVER fires. The born-state
        /// detector used to treat sample zero as an edge in whatever
        /// direction it landed: a static-high clock and a static-high
        /// data line both "crossed" at index 0, and since every
        /// acquisition begins with Reset(), every capture of a still
        /// signal convicted itself immediately (the audit's simulation:
        /// constant 3.3 V on both lines fired at 0). The seed law: no
        /// edge without a KNOWN start side — the law the other engines
        /// (Pulse, Window, Runt, Rule, Coupled) already carry.</summary>
        private static bool DetectEdge(ref int state, double sample, double level,
            double hysteresis, EdgeDir dir)
        {
            // As in the standard edge trigger, an exact threshold sample
            // is on the high side when hysteresis is zero.
            bool above = sample >= level + hysteresis;
            bool below = hysteresis == 0 ? sample < level : sample <= level - hysteresis;
            if (above)
            {
                if (state == 0)
                {
                    state = 1;
                    return false;   // S12-01: the seed — the side is learned, nothing crossed
                }
                if (state < 0)
                {
                    state = 1;
                    return dir != EdgeDir.Falling;
                }
            }
            else if (below)
            {
                if (state == 0)
                {
                    state = -1;
                    return false;   // S12-01: the seed law's low half
                }
                if (state > 0)
                {
                    state = -1;
                    return dir != EdgeDir.Rising;
                }
            }
            return false;
        }
    }

    /// <summary>A two-input trigger requires an independently supplied data
    /// sample at the same index and rate before each clock sample.</summary>
    public interface IPairedStreamTrigger : IStreamTrigger
    {
        void SetData(double data);
    }

    /// <summary>The capture loop's pair-feeding adapter: the loop calls
    /// SetData with the DATA channel's sample at index i, THEN feeds the
    /// clock sample at the same i. Missing or misaligned data must not be
    /// replaced with the clock or a previous value.</summary>
    public sealed class SetupHoldFeed : IPairedStreamTrigger
    {
        private readonly SetupHoldTrigger _engine;
        private readonly long _holdoffSamples;
        private long _holdoffUntil = -1;
        private long _lastFeedIndex = -1;   // F-36: detect a non-monotone stream
        private double _data;
        private bool _hasData;

        public SetupHoldFeed(SetupHoldTrigger engine)
            : this(engine, 0.0)
        {
        }

        public SetupHoldFeed(SetupHoldTrigger engine, double holdoffSeconds)
        {
            if (engine == null) throw new ArgumentNullException("engine");
            if (double.IsNaN(holdoffSeconds) || double.IsInfinity(holdoffSeconds) || holdoffSeconds < 0)
                throw new ArgumentOutOfRangeException("holdoffSeconds", "Holdoff must be >= 0.");
            _engine = engine;
            double count = SnapIntegralSamples(holdoffSeconds * engine.SampleRateHz);
            _holdoffSamples = count >= long.MaxValue ? long.MaxValue : (long)Math.Ceiling(count);
        }

        private static double SnapIntegralSamples(double value)
        {
            if (value < 1 || double.IsInfinity(value)) return value;
            double nearest = Math.Round(value);
            return Math.Abs(value - nearest) <= 1e-15 * Math.Abs(value) ? nearest : value;
        }

        /// <summary>The data channel's sample at the SAME index the next
        /// Feed carries the clock for.</summary>
        public void SetData(double data)
        {
            _data = data;
            _hasData = true;
        }

        public long Feed(long index, double clock)
        {
            if (!_hasData)
            {
                _engine.Reset();
                throw new InvalidOperationException("Setup & hold requires fresh data before each clock sample.");
            }
            _hasData = false;
            // F-36: a non-monotone index means a NEW stream (a fresh capture
            // fed without Reset()). The engine re-seeds itself on that
            // condition; the wrapper must not hold the previous capture's
            // holdoff over the new one.
            if (_lastFeedIndex >= 0 && index <= _lastFeedIndex) _holdoffUntil = -1;
            _lastFeedIndex = index;
            long hit = _engine.Feed(index, clock, _data);
            if (hit < 0) return -1;
            if (_holdoffSamples > 0)
            {
                if (hit < _holdoffUntil) return -1;
                _holdoffUntil = hit > long.MaxValue - _holdoffSamples
                    ? long.MaxValue : hit + _holdoffSamples;
            }
            return hit;
        }

        public void Reset()
        {
            _hasData = false;
            _holdoffUntil = -1;
            _lastFeedIndex = -1;
            _engine.Reset();
        }
    }
}
