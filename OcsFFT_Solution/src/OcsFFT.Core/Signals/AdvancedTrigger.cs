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
