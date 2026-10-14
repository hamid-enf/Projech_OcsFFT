// =====================================================================
// ENF OcsFFT — Core / Signals / AdvancedTrigger.cs
// ---------------------------------------------------------------------------
// Stage 4.3: the trigger modes beyond the edge — pulse-width, window and
// runt (the PicoScope trigger-library pattern), as STATEFUL stream
// triggers. One sample in, one decision out:
//
//     long FirePosition = trigger.Feed(absoluteIndex, sample);
//
// Because every decision depends only on the already-seen sample stream,
// results are IDENTICAL no matter how the stream is chunked — the same
// house rule as EdgeTrigger, but stateful (pulse widths and runt pulses
// span many samples by definition). Reset() returns to the initial state.
//
// Semantics (documented + mirror-verified, see AdvancedTriggerTests):
//   * PulseWidthTrigger — fires ON a qualifying edge (rising/falling/both,
//     EdgeTrigger crossing rule) when the JUST-ENDED half-pulse (this edge
//     minus the previous edge of EITHER direction, in seconds at the
//     construction sample rate) meets the condition: LessThan / GreaterThan
//     threshold, InRange / OutOfRange [min, max]. No previous edge => the
//     width is unknown => never fires.
//   * WindowTrigger — [lower, upper] INCLUSIVE. Enter: previous outside,
//     current inside. Exit: previous inside, current outside.
//   * RuntTrigger — positive: the signal rises ABOVE lower but never
//     above upper, then falls back to/below lower => fires at that fall.
//     Negative: the mirror (falls below upper but never below lower, then
//     rises back => fires at that rise). Full-height pulses never fire;
//     a runt entered BEFORE tracking started never fires (honest: its
//     entry was not observed) — the NEXT runt after a clean below-state
//     does fire.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// A stateful stream trigger: feed samples (any chunking), receive the
    /// absolute index of the trigger sample when a sample COMPLETES the
    /// trigger condition, or -1.
    /// </summary>
    public interface IStreamTrigger
    {
        long Feed(long index, double sample);
        void Reset();
    }

    /// <summary>Condition on a pulse width.</summary>
    public enum PulseCondition
    {
        LessThan,
        GreaterThan,
        InRange,
        OutOfRange
    }

    /// <summary>Window-band event.</summary>
    public enum WindowEvent
    {
        Enter,
        Exit
    }

    /// <summary>Runt pulse polarity.</summary>
    public enum RuntDirection
    {
        Positive,
        Negative
    }

    // --------------------------------------------------------------------
    // Pulse-width trigger
    // --------------------------------------------------------------------
    /// <summary>
    /// Fires on a qualifying edge whose preceding half-pulse width meets
    /// the condition. Thresholds are seconds; the sample rate fixes the
    /// sample-to-second scale.
    /// </summary>
    public sealed class PulseWidthTrigger : IStreamTrigger
    {
        private readonly double _level;
        private readonly TriggerEdge _edge;
        private readonly PulseCondition _condition;
        private readonly double _thresholdSeconds;
        private readonly double _minSeconds;
        private readonly double _maxSeconds;
        private readonly double _sampleRateHz;
        private bool _hasPrev;
        private double _prev;
        private bool _hasLastEdge;
        private long _lastEdgeIndex;

        public PulseWidthTrigger(double level, TriggerEdge edge, PulseCondition condition,
            double thresholdSeconds, double minSeconds, double maxSeconds, double sampleRateHz)
        {
            // S12-04 (the V2 audit's NaN-guard sweep): `<= 0` is FALSE for
            // NaN — a NaN rate/level/bound passed the ctor and the engine
            // silently never fired. The ValidateRule pattern (finite at the
            // border) now guards the family (SetupHold already rode
            // NumericGuard; EdgeStream/Edge.Find below).
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentException("Sample rate must be positive.");
            if (double.IsNaN(level) || double.IsInfinity(level))
                throw new ArgumentException("The pulse level must be a finite number.");
            if (condition == PulseCondition.InRange || condition == PulseCondition.OutOfRange)
            {
                if (double.IsNaN(minSeconds) || double.IsInfinity(minSeconds)
                    || double.IsNaN(maxSeconds) || double.IsInfinity(maxSeconds)
                    || minSeconds < 0 || minSeconds > maxSeconds)
                {
                    throw new ArgumentException("Pulse width range: min must not exceed max.");
                }
            }
            _level = level;
            _edge = edge;
            _condition = condition;
            _thresholdSeconds = thresholdSeconds;
            _minSeconds = minSeconds;
            _maxSeconds = maxSeconds;
            _sampleRateHz = sampleRateHz;
        }

        public void Reset()
        {
            _hasPrev = false;
            _prev = 0;
            _hasLastEdge = false;
            _lastEdgeIndex = 0;
        }

        public long Feed(long index, double sample)
        {
            long result = -1;
            if (_hasPrev)
            {
                bool rising = _prev < _level && sample >= _level;
                bool falling = _prev >= _level && sample < _level;
                if (rising || falling)
                {
                    bool qualifies =
                        (_edge == TriggerEdge.Rising && rising)
                        || (_edge == TriggerEdge.Falling && falling)
                        || _edge == TriggerEdge.Both;
                    if (qualifies && _hasLastEdge)
                    {
                        // The half-pulse that just ENDED: previous edge (either
                        // direction) -> this edge, in seconds.
                        double widthSeconds = (index - _lastEdgeIndex) / _sampleRateHz;
                        if (MeetsCondition(widthSeconds))
                        {
                            result = index;
                        }
                    }
                    _hasLastEdge = true;
                    _lastEdgeIndex = index;
                }
            }
            _prev = sample;
            _hasPrev = true;
            return result;
        }

        private bool MeetsCondition(double widthSeconds)
        {
            switch (_condition)
            {
                case PulseCondition.LessThan: return widthSeconds < _thresholdSeconds;
                case PulseCondition.GreaterThan: return widthSeconds > _thresholdSeconds;
                case PulseCondition.InRange: return _minSeconds <= widthSeconds && widthSeconds <= _maxSeconds;
                default: return widthSeconds < _minSeconds || widthSeconds > _maxSeconds;
            }
        }
    }

    // --------------------------------------------------------------------
    // Window trigger
    // --------------------------------------------------------------------
    /// <summary>
    /// Fires when the signal enters or exits the inclusive [lower, upper]
    /// band: Enter = previous outside, current inside; Exit = the mirror.
    /// </summary>
    public sealed class WindowTrigger : IStreamTrigger
    {
        private readonly double _lower;
        private readonly double _upper;
        private readonly WindowEvent _event;
        private bool _hasPrev;
        private double _prev;

        public WindowTrigger(double lower, double upper, WindowEvent windowEvent)
        {
            // S12-04: NaN passes `lower > upper` both ways — refuse it here
            if (double.IsNaN(lower) || double.IsInfinity(lower)
                || double.IsNaN(upper) || double.IsInfinity(upper))
            {
                throw new ArgumentException("Window bounds must be finite numbers.");
            }
            if (lower > upper)
            {
                throw new ArgumentException("Window: lower must not exceed upper.");
            }
            _lower = lower;
            _upper = upper;
            _event = windowEvent;
        }

        public void Reset()
        {
            _hasPrev = false;
            _prev = 0;
        }

        public long Feed(long index, double sample)
        {
            long result = -1;
            if (_hasPrev)
            {
                bool wasInside = _prev >= _lower && _prev <= _upper;
                bool isInside = sample >= _lower && sample <= _upper;
                if (_event == WindowEvent.Enter)
                {
                    if (!wasInside && isInside) result = index;
                }
                else
                {
                    if (wasInside && !isInside) result = index;
                }
            }
            _prev = sample;
            _hasPrev = true;
            return result;
        }
    }

    // --------------------------------------------------------------------
    // Runt trigger
    // --------------------------------------------------------------------
    /// <summary>
    /// Fires when a runt pulse COMPLETES: positive runt = rose above lower,
    /// never above upper, fell back to/below lower (fire at the fall);
    /// negative runt = the mirror (fire at the rise).
    /// </summary>
    public sealed class RuntTrigger : IStreamTrigger
    {
        private readonly double _lower;
        private readonly double _upper;
        private readonly RuntDirection _direction;
        private int _state;

        // Positive-run states (negative mirrors them by swapping bounds).
        private const int Unknown = 0;          // before the first boundary
        private const int UnknownIn = 1;        // started inside: entries unobserved
        private const int Below = 2;            // low side, clean
        private const int WindowFromBelow = 3;  // rose above lower, runt so far
        private const int Above = 4;            // crossed upper: full-height side
        private const int WindowAfterHigh = 5;  // full pulse draining back

        public RuntTrigger(double lower, double upper, RuntDirection direction)
        {
            // S12-04: the same finite guard — NaN passed the comparison
            if (double.IsNaN(lower) || double.IsInfinity(lower)
                || double.IsNaN(upper) || double.IsInfinity(upper))
            {
                throw new ArgumentException("Runt bounds must be finite numbers.");
            }
            if (lower > upper)
            {
                throw new ArgumentException("Runt: lower must not exceed upper.");
            }
            _lower = lower;
            _upper = upper;
            _direction = direction;
        }

        public void Reset()
        {
            _state = Unknown;
        }

        public long Feed(long index, double sample)
        {
            if (_direction == RuntDirection.Positive)
            {
                return FeedPositive(index, sample);
            }
            return FeedNegative(index, sample);
        }

        private long FeedPositive(long index, double sample)
        {
            long result = -1;
            switch (_state)
            {
                case Unknown:
                    if (sample > _upper) _state = Above;
                    else if (sample > _lower) _state = UnknownIn;
                    else _state = Below;
                    break;

                case UnknownIn:
                    // The entry was not observed — a fall from here is not
                    // provably a runt. The next runt after a clean low state
                    // fires normally.
                    if (sample > _upper) _state = Above;
                    else if (sample <= _lower) _state = Below;
                    break;

                case Below:
                    if (sample > _upper) _state = Above;          // fast full edge
                    else if (sample > _lower) _state = WindowFromBelow;
                    break;

                case WindowFromBelow:
                    if (sample > _upper) _state = Above;          // reached full height: not a runt
                    else if (sample <= _lower)
                    {
                        result = index;                            // RUNT complete
                        _state = Below;
                    }
                    break;

                case Above:
                    if (sample <= _lower) _state = Below;         // normal pulse end
                    else if (sample <= _upper) _state = WindowAfterHigh;
                    break;

                case WindowAfterHigh:
                    if (sample > _upper) _state = Above;
                    else if (sample <= _lower) _state = Below;
                    break;
            }
            return result;
        }

        private long FeedNegative(long index, double sample)
        {
            long result = -1;
            switch (_state)
            {
                case Unknown:
                    if (sample < _lower) _state = Above;          // "Above" = the LOW side here
                    else if (sample < _upper) _state = UnknownIn;
                    else _state = Below;
                    break;

                case UnknownIn:
                    if (sample < _lower) _state = Above;
                    else if (sample >= _upper) _state = Below;
                    break;

                case Below:
                    if (sample < _lower) _state = Above;          // fast full edge
                    else if (sample < _upper) _state = WindowFromBelow;
                    break;

                case WindowFromBelow:
                    if (sample < _lower) _state = Above;          // reached full depth: not a runt
                    else if (sample >= _upper)
                    {
                        result = index;                            // RUNT complete (rise back)
                        _state = Below;
                    }
                    break;

                case Above:
                    if (sample >= _upper) _state = Below;         // normal pulse end
                    else if (sample >= _lower) _state = WindowAfterHigh;
                    break;

                case WindowAfterHigh:
                    if (sample < _lower) _state = Above;
                    else if (sample >= _upper) _state = Below;
                    break;
            }
            return result;
        }
    }

    // --------------------------------------------------------------------
    // Edge trigger as a stream trigger (so every trigger type shares the
    // advanced acquisition path; semantics identical to EdgeTrigger).
    // --------------------------------------------------------------------
    public sealed class EdgeStreamTrigger : IStreamTrigger
    {
        private readonly double _level;
        private readonly TriggerEdge _edge;
        private readonly CoupledEdgeDetector _coupled;   // null = the classic DC path
        private bool _hasPrev;
        private double _prev;

        public EdgeStreamTrigger(double level, TriggerEdge edge)
        {
            // S12-04: a NaN level never fires (every crossing comparison is
            // false for NaN) — refuse it at the border
            if (double.IsNaN(level) || double.IsInfinity(level))
                throw new ArgumentException("The edge level must be a finite number.");
            _level = level;
            _edge = edge;
        }

        /// <summary>R180/R256: the coupling ctor — DC/NoiseReject/HfReject/AC
        /// ride the CoupledEdgeDetector (ONE engine with the array Find);
        /// sampleRateHz sizes the AC DC-blocker pole (10 Hz, the scope
        /// channel's corner). AC runs LIVE here since R256: the filter is
        /// causal, so a stream can couple exactly as a bench scope does —
        /// the old whole-capture-mean re-reference (file replay only, the
        /// live path refused) is retired.</summary>
        public EdgeStreamTrigger(double level, TriggerEdge edge,
            TriggerCoupling coupling, double band, int stableSamples,
            double sampleRateHz)
            : this(level, edge)
        {
            _coupled = new CoupledEdgeDetector(level, edge, coupling, band,
                stableSamples, sampleRateHz);
        }

        public void Reset()
        {
            _hasPrev = false;
            _prev = 0;
            if (_coupled != null) _coupled.Reset();
        }

        public long Feed(long index, double sample)
        {
            if (_coupled != null)
            {
                return _coupled.Feed(index, sample);
            }
            long result = -1;
            if (_hasPrev && EdgeTrigger.IsCrossing(_prev, sample, _level, _edge))
            {
                result = index;
            }
            _prev = sample;
            _hasPrev = true;
            return result;
        }
    }
}
