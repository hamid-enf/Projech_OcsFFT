// =====================================================================
// ENF OcsFFT — Core / Signals / AdvancedTrigger.cs
// ---------------------------------------------------------------------------
// Stage 4.3: the trigger modes beyond the edge (the PicoScope
// trigger-library pattern), as STATEFUL stream triggers. One sample
// in, one decision out:
//
//     long FirePosition = trigger.Feed(absoluteIndex, sample);
//
// Because every decision depends only on the already-seen sample stream,
// results are IDENTICAL no matter how the stream is chunked — the same
// house rule as EdgeTrigger, but stateful. Reset() returns to the
// initial state.
//
// Semantics (documented + mirror-verified, see AdvancedTriggerTests):
//   * WindowTrigger — [lower, upper] INCLUSIVE. Enter: previous outside,
//     current inside. Exit: previous inside, current outside.
// R132 (AUDIT V3 D-01): the classic pulse-width and runt STREAM classes
// were deleted — zero production constructions since the unified
// WaveformRuleStream took over both families; the decoys kept drawing
// audit attention. The PulseCondition / RuntDirection enums stay: the
// scope's panel stores them (they name the UI's own choices, not the
// dead engines).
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
        private readonly double _hysteresis;
        private bool _hasPrev;
        private bool _inside;
        private double _prev;

        public WindowTrigger(double lower, double upper, WindowEvent windowEvent)
            : this(lower, upper, windowEvent, 0)
        {
        }

        /// <summary>R654 (F6): the band with a HYSTERESIS skirt. Every
        /// other family has honored WaveformRule.Hysteresis since R152 —
        /// the Window family was the one left at a bare comparison,
        /// because it rides this stage-4.3 engine instead of the unified
        /// one. A signal that rests ON a boundary then fires Enter/Exit
        /// once per noise sample; the operator sees a trigger rate that
        /// tracks the noise, not the signal. Entry must now cross
        /// INWARD past lower+h / upper-h and exit must cross OUTWARD past
        /// lower-h / upper+h, so the band has a sticky edge exactly like
        /// the level machines. h = 0 is BIT-IDENTICAL to the old
        /// comparison — the six pinned stage-4.3 cases still mean what
        /// they meant.</summary>
        public WindowTrigger(double lower, double upper, WindowEvent windowEvent,
            double hysteresis)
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
            if (double.IsNaN(hysteresis) || double.IsInfinity(hysteresis) || hysteresis < 0)
            {
                throw new ArgumentException("The window hysteresis must be a finite value >= 0.");
            }
            _lower = lower;
            _upper = upper;
            _event = windowEvent;
            _hysteresis = hysteresis;
        }

        public void Reset()
        {
            _hasPrev = false;
            _inside = false;
            _prev = 0;
        }

        public long Feed(long index, double sample)
        {
            if (double.IsNaN(sample) || double.IsInfinity(sample))
            {
                Reset();
                return -1;
            }
            long result = -1;
            // The STATE is the band's own memory (h = 0 reproduces the
            // old previous-sample comparison exactly, because the entry
            // and exit tests become the same inclusive test).
            bool enterTest = sample >= _lower + _hysteresis && sample <= _upper - _hysteresis;
            bool exitTest = sample < _lower - _hysteresis || sample > _upper + _hysteresis;
            if (!_hasPrev)
            {
                _inside = sample >= _lower && sample <= _upper;
            }
            else if (!_inside && enterTest)
            {
                _inside = true;
                if (_event == WindowEvent.Enter) result = index;
            }
            else if (_inside && exitTest)
            {
                _inside = false;
                if (_event == WindowEvent.Exit) result = index;
            }
            _prev = sample;
            _hasPrev = true;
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

    // --------------------------------------------------------------------
    // Continuous 10 Hz AC-coupling wrapper for non-Edge stream triggers
    // (Pulse Width, Window, Runt, Glitch, Timeout, Nth Edge, Rise/Fall,
    // A->B, A->N*B, Setup & Hold). Raw ADC samples ride a DC bias while
    // AC-mode thresholds are zero-centered; this adapter strips DC with
    // the ScopeChannel 10 Hz HPF (seeded by a short 64-sample running-mean
    // warmup so capture #1 never waits tau = 16 ms) and keeps the filter
    // state across inner.Reset() calls between consecutive triggers.
    // --------------------------------------------------------------------
    public sealed class AcCoupledStreamTrigger : IStreamTrigger
    {
        private const double AcCornerHz = 10.0;
        private const int WarmupSamples = 64;

        private readonly IStreamTrigger _inner;
        private readonly double _hpfA;
        private double _prevX;
        private double _y;
        private long _count;
        private double _warmupSum;
        private double _warmupFirst;
        private bool _warmupVaried;

        public AcCoupledStreamTrigger(IStreamTrigger inner, double sampleRateHz)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            _inner = inner;
            _hpfA = Math.Exp(-2.0 * Math.PI * AcCornerHz / sampleRateHz);
        }

        public void Reset()
        {
            // Keep the continuous AC capacitor charged across trigger re-arms;
            // only the inner trigger's temporal state machine resets.
            _inner.Reset();
        }

        public long Feed(long index, double sample)
        {
            if (double.IsNaN(sample) || double.IsInfinity(sample))
            {
                // A missing observation is not a zero-volt impulse. Restart
                // the filter and notify the inner state machine of the gap.
                _count = 0;
                _warmupSum = 0;
                _warmupVaried = false;
                _prevX = _y = 0;
                return _inner.Feed(index, double.NaN);
            }
            double x = sample;
            double ac;
            if (_count == 0)
            {
                _warmupFirst = x;
                _warmupVaried = false;
                _warmupSum = x;
                _prevX = x;
                _y = 0.0;
                _count = 1;
                ac = 0.0;
            }
            else if (_count < WarmupSamples)
            {
                _count++;
                _warmupSum += x;
                if (!_warmupVaried && Math.Abs(x - _warmupFirst) > 1e-12)
                    _warmupVaried = true;
                if (!_warmupVaried)
                {
                    ac = 0.0;
                    _y = 0.0;
                }
                else
                {
                    double mean = _warmupSum / _count;
                    ac = x - mean;
                    // Keep capacitor aligned to the warm mean so hand-off at WarmupSamples is bumpless.
                    _y = ac;
                }
                _prevX = x;
            }
            else
            {
                _y = _hpfA * (_y + x - _prevX);
                _prevX = x;
                ac = _y;
            }
            return _inner.Feed(index, ac);
        }
    }

    /// <summary>Paired (clock + data) counterpart of <see cref="AcCoupledStreamTrigger"/>:
    /// independently strips DC on whichever channel(s) are set to AC coupling.</summary>
    public sealed class AcCoupledPairedStreamTrigger : IPairedStreamTrigger
    {
        private const double AcCornerHz = 10.0;
        private const int WarmupSamples = 64;

        private readonly IPairedStreamTrigger _inner;
        private readonly bool _clockAc;
        private readonly bool _dataAc;
        private readonly double _hpfA;

        private double _clkPrevX, _clkY, _clkWarmupSum;
        private long _clkCount;
        private double _datPrevX, _datY, _datWarmupSum;
        private long _datCount;
        private double _pendingData;
        private bool _hasData;

        public AcCoupledPairedStreamTrigger(IPairedStreamTrigger inner,
            bool clockAc, bool dataAc, double sampleRateHz)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            _inner = inner;
            _clockAc = clockAc;
            _dataAc = dataAc;
            _hpfA = Math.Exp(-2.0 * Math.PI * AcCornerHz / sampleRateHz);
        }

        public void Reset()
        {
            _hasData = false;
            _inner.Reset();
        }

        public void SetData(double data)
        {
            _pendingData = data;
            _hasData = true;
        }

        public long Feed(long index, double sample)
        {
            if (!_hasData)
            {
                _inner.Reset();
                throw new InvalidOperationException("Setup & hold requires fresh data before each clock sample.");
            }
            _hasData = false;
            if (double.IsNaN(sample) || double.IsInfinity(sample)
                || double.IsNaN(_pendingData) || double.IsInfinity(_pendingData))
            {
                // Neither channel is a trustworthy aligned observation.
                _clkCount = _datCount = 0;
                _clkPrevX = _clkY = _clkWarmupSum = 0;
                _datPrevX = _datY = _datWarmupSum = 0;
                _inner.SetData(double.NaN);
                return _inner.Feed(index, double.NaN);
            }
            double dataVal = _dataAc
                ? FilterStep(_pendingData, _hpfA, ref _datPrevX, ref _datY, ref _datWarmupSum, ref _datCount)
                : _pendingData;
            double clockVal = _clockAc
                ? FilterStep(sample, _hpfA, ref _clkPrevX, ref _clkY, ref _clkWarmupSum, ref _clkCount)
                : sample;
            _inner.SetData(dataVal);
            return _inner.Feed(index, clockVal);
        }

        private static double FilterStep(double raw, double hpfA,
            ref double prevX, ref double y, ref double warmupSum, ref long count)
        {
            double x = raw;
            if (count == 0)
            {
                warmupSum = x;
                prevX = x;
                y = 0.0;
                count = 1;
                return 0.0;
            }
            if (count < WarmupSamples)
            {
                count++;
                warmupSum += x;
                double mean = warmupSum / count;
                y = hpfA * (y + x - prevX);
                prevX = x;
                double ac = x - mean;
                y = ac;
                return ac;
            }
            y = hpfA * (y + x - prevX);
            prevX = x;
            return y;
        }
    }
}
