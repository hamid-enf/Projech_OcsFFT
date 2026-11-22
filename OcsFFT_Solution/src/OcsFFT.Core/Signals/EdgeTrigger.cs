// =====================================================================
// ENF OcsFFT — Core / Signals / EdgeTrigger.cs
// ---------------------------------------------------------------------------
// Edge-trigger detection (the first trigger type of the Phase-4 trigger
// engine; pulse-width/window/runt follow in later stages).
//
// The crossing rule is a pure function of ONE (previous, current) pair,
// so the decision is identical no matter how the stream is chunked —
// the same house rule as every other Signals/ class (self-tested).
//
// Threshold semantics (documented, scope-standard): a rising edge is
// previous < level AND current >= level; falling is the mirror image.
// The sample exactly AT the level belongs to the high side.
//
// R180 (the micro-closures): TRIGGER COUPLING — the noise/HF-reject
// modes the A-row union list named and the R176 scan recorded as the
// honest micro-gap. Four modes on the same edge rule:
//   DC          the classic rule above (unchanged, the default);
//   AC          the level re-referenced by the WHOLE capture's mean
//               (the finite-array approximation of AC coupling — the
//               mean is only knowable on a finite window, so AC is the
//               array Find only; the live stream ctor REFUSES it);
//   NoiseReject the ARMED HYSTERESIS state machine: armed only by an
//               excursion at least `band` beyond the level on the start
//               side, fired by the first reach of the level while
//               armed, disarmed until re-armed — hair-crossing wiggles
//               that never leave the band cannot arm the trigger and
//               never fire;
//   HfReject    the SUSTAINED CROSSING: a rising crossing at i fires
//               only when the low run ending at i-1 and the high run
//               starting at i are each at least `stableSamples` long —
//               a narrow glitch never fires, on either side.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Trigger edge direction.</summary>
    public enum TriggerEdge
    {
        /// <summary>previous &lt; level and current &gt;= level.</summary>
        Rising = 0,

        /// <summary>previous &gt;= level and current &lt; level.</summary>
        Falling = 1,

        /// <summary>Either direction.</summary>
        Both = 2
    }

    public static class EdgeTrigger
    {
        /// <summary>True when the (previous -> current) step crosses the level in the requested direction.</summary>
        public static bool IsCrossing(double previous, double current, double level, TriggerEdge edge)
        {
            if (double.IsNaN(previous) || double.IsInfinity(previous)
                || double.IsNaN(current) || double.IsInfinity(current)) return false;
            switch (edge)
            {
                case TriggerEdge.Rising:
                    return previous < level && current >= level;

                case TriggerEdge.Falling:
                    return previous >= level && current < level;

                default:
                    return (previous < level && current >= level)
                        || (previous >= level && current < level);
            }
        }

        /// <summary>
        /// First index i in [fromIndex, samples.Length) where the pair
        /// (samples[i-1], samples[i]) crosses the level. Returns -1 when no
        /// crossing exists. Index 0 can never be a result (it has no
        /// previous sample); fromIndex is clamped up to 1.
        /// </summary>
        public static int Find(double[] samples, int fromIndex, double level, TriggerEdge edge)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            // S12-04 (the V2 audit's NaN-guard sweep): a NaN level makes
            // every crossing comparison false — the search silently returns
            // -1 for the whole capture. Refuse it at the border.
            if (double.IsNaN(level) || double.IsInfinity(level))
                throw new ArgumentException("The edge level must be a finite number.");
            if (fromIndex < 1) fromIndex = 1;

            for (int i = fromIndex; i < samples.Length; i++)
            {
                if (IsCrossing(samples[i - 1], samples[i], level, edge))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// R180/R256: the coupled Find. DC = the classic rule; AC = the
        /// 10 Hz DC-blocker on the signal before the rule (R256 — the
        /// whole-capture mean re-reference is retired);
        /// NoiseReject / HfReject / AC run the CoupledEdgeDetector state
        /// machine over the window and return its first hit. band is the
        /// hysteresis in volts (> 0); stableSamples is the sustained width
        /// (>= 1); sampleRateHz is the stream's rate (the AC coupling's
        /// high-pass pole needs it). R256: AC is now the SAME 10 Hz
        /// DC-blocker the scope channel uses — one engine, one truth; the
        /// old level-plus-capture-mean re-reference is retired.
        /// </summary>
        public static int Find(double[] samples, int fromIndex, double level,
            TriggerEdge edge, TriggerCoupling coupling, double band, int stableSamples,
            double sampleRateHz)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            // S12-04: the finite guards — NaN passes every `<= 0` comparison
            if (double.IsNaN(level) || double.IsInfinity(level))
                throw new ArgumentException("The edge level must be a finite number.");
            if (double.IsNaN(band) || double.IsInfinity(band) || band <= 0)
                throw new ArgumentOutOfRangeException("band",
                "The coupling hysteresis band must be > 0.");
            if (stableSamples < 1) throw new ArgumentOutOfRangeException("stableSamples",
                "The sustained width must be >= 1 sample.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)   // S12-04: NaN passes <=
                throw new ArgumentOutOfRangeException("sampleRateHz",
                "The sample rate must be > 0.");
            switch (coupling)
            {
                case TriggerCoupling.DC:
                    return Find(samples, fromIndex, level, edge);
                case TriggerCoupling.AC:
                case TriggerCoupling.NoiseReject:
                case TriggerCoupling.HfReject:
                {
                    var detector = new CoupledEdgeDetector(level, edge, coupling,
                        band, stableSamples, sampleRateHz);
                    if (fromIndex < 1) fromIndex = 1;
                    if (fromIndex >= samples.Length) return -1;
                    // prime with the sample BEFORE the window: the first
                    // Feed only arms the run state (it can never fire)
                    detector.Feed(fromIndex - 1, samples[fromIndex - 1]);
                    for (int i = fromIndex; i < samples.Length; i++)
                    {
                        long hit = detector.Feed(i, samples[i]);
                        if (hit >= 0)
                        {
                            // the CROSSING index (HfReject fires late but
                            // reports the candidate - array == stream)
                            return (int)hit;
                        }
                    }
                    return -1;
                }
                default:
                    throw new ArgumentOutOfRangeException("coupling",
                        "Unknown trigger coupling: " + coupling + ".");
            }
        }
    }

    /// <summary>R180: the trigger coupling mode (the A-row's noise/HF
    /// reject). R256: AC is the scope-style high-pass — the same 10 Hz
    /// corner the scope channel couples at, live and replay alike.</summary>
    public enum TriggerCoupling
    {
        /// <summary>The classic rule (default).</summary>
        DC = 0,
        /// <summary>The trigger signal high-passed at the AC corner
        /// (10 Hz) before the edge rule — a real scope's AC coupling.</summary>
        AC = 1,
        /// <summary>Armed hysteresis (the band).</summary>
        NoiseReject = 2,
        /// <summary>Sustained crossing (the stable width).</summary>
        HfReject = 3
    }

    /// <summary>R180: the stateful coupling engine — one instance per
    /// stream, Feed(sample) returns the firing index or -1. The same
    /// machine serves the array Find and EdgeStreamTrigger (ONE engine,
    /// never two truths). R256: coupling AC is the scope channel's exact
    /// DC-blocker (y = a(y + x - x_prev), a = e^(-2*pi*fc*dt), fc = the
    /// ScopeChannel AC corner) applied to the trigger signal BEFORE the
    /// edge rule — what AC trigger coupling physically IS on a bench
    /// scope: the level rides the coupled trace, and a stream can run it
    /// live because the filter is causal (the old whole-capture mean was
    /// not). HfReject CANNOT look forward on a stream: a crossing becomes
    /// a CANDIDATE that is confirmed only after the near-side run reaches
    /// the stable width — it then reports the CROSSING index (the same
    /// answer the forward-looking array rule gives), and a candidate
    /// broken early was a glitch: dropped, never fired.</summary>
    public sealed class CoupledEdgeDetector
    {
        private readonly double _level;
        private readonly TriggerEdge _edge;
        private readonly TriggerCoupling _coupling;
        private readonly double _band;
        private readonly int _stableSamples;
        private bool _hasPrev;
        private double _prev;
        private bool _armedRise;      // NoiseReject (rising side)
        private bool _armedFall;      // NoiseReject (falling side)
        private double _runSide;      // HfReject: 1.0 high side, 0.0 low
        private int _runLength;       // HfReject: consecutive run length
        private long _candidate;      // HfReject: the crossing index, -1 none
        private int _nearRun;         // HfReject: the candidate's near run
        // R256 (AC): the DC-blocker state — identical to ScopeChannel's.
        private readonly double _acA; // a = e^(-2*pi*fc*dt), fc = 10 Hz
        private double _acY;
        private double _acPrevX;
        private bool _acSeeded;

        public CoupledEdgeDetector(double level, TriggerEdge edge,
            TriggerCoupling coupling, double band, int stableSamples,
            double sampleRateHz)
        {
            // S12-04: the finite guards — NaN passes every `<= 0` comparison
            if (double.IsNaN(level) || double.IsInfinity(level))
                throw new ArgumentException("The edge level must be a finite number.");
            if (double.IsNaN(band) || double.IsInfinity(band) || band <= 0)
                throw new ArgumentOutOfRangeException("band",
                "The coupling hysteresis band must be > 0.");
            if (stableSamples < 1) throw new ArgumentOutOfRangeException("stableSamples",
                "The sustained width must be >= 1 sample.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)   // S12-04: NaN passes <=
                throw new ArgumentOutOfRangeException("sampleRateHz",
                "The sample rate must be > 0.");
            if (coupling != TriggerCoupling.NoiseReject
                && coupling != TriggerCoupling.HfReject
                && coupling != TriggerCoupling.DC
                && coupling != TriggerCoupling.AC)
            {
                throw new ArgumentOutOfRangeException("coupling",
                    "Unknown trigger coupling: " + coupling + ".");
            }
            _level = level;
            _edge = edge;
            _coupling = coupling;
            _band = band;
            _stableSamples = stableSamples;
            _candidate = -1;
            // The AC pole: the SAME corner the scope channel couples at —
            // the trigger and the trace must agree on what "AC" means.
            _acA = Math.Exp(-2.0 * Math.PI * ScopeChannel.AcCornerHz / sampleRateHz);
        }

        /// <summary>Feed one sample; the firing (crossing) index, or -1.
        /// R256: under AC coupling the sample passes the DC-blocker FIRST
        /// — the edge rule then judges the COUPLED signal, exactly as a
        /// bench scope's trigger path does.</summary>
        public long Feed(long index, double sample)
        {
            if (double.IsNaN(sample) || double.IsInfinity(sample))
            {
                // A missing input is a new acquisition epoch, not a level
                // observation; it must not poison the AC filter forever.
                Reset();
                return -1;
            }
            long result = -1;
            if (_coupling == TriggerCoupling.AC)
            {
                if (!_acSeeded)
                {
                    // S12-02 seed: a constant input couples to EXACTLY 0.0 from
                    // sample 0 with no floating-point mean rounding drift.
                    _acSeeded = true;
                    _acPrevX = sample;
                    _acY = 0.0;
                    sample = 0.0;
                }
                else
                {
                    _acY = _acA * (_acY + sample - _acPrevX);
                    _acPrevX = sample;
                    sample = _acY;
                }
            }
            if (!_hasPrev)
            {
                // the priming sample: arm the run state only
                _runSide = sample >= _level ? 1.0 : 0.0;
                _runLength = 1;
                // The first observation can arm noise rejection even
                // though it cannot itself be a crossing.
                if (_coupling == TriggerCoupling.NoiseReject)
                {
                    if (sample <= _level - _band) _armedRise = true;
                    if (sample >= _level + _band) _armedFall = true;
                }
            }
            else
            {
                if (_coupling == TriggerCoupling.NoiseReject)
                {
                    if (FeedNoise(sample) >= 0)
                    {
                        result = index;
                        _armedRise = sample <= _level - _band;
                        _armedFall = sample >= _level + _band;
                    }
                }
                else if (_coupling == TriggerCoupling.HfReject)
                {
                    result = FeedSustained(index, sample);
                }
                else if (EdgeTrigger.IsCrossing(_prev, sample, _level, _edge))
                {
                    result = index;      // DC — and AC (the sample is already coupled above)
                }
                TrackRun(sample);
            }
            _prev = sample;
            _hasPrev = true;
            // Keep the previous sample and AC filter through a fire.
            // Only an explicit seam/reset or a missing sample starts a
            // new epoch; otherwise adjacent edges can be lost.
            return result;
        }

        /// <summary>Back to the newborn state at a declared segment seam or new acquisition.</summary>
        public void Reset()
        {
            _hasPrev = false;
            _prev = 0;
            _armedRise = false;
            _armedFall = false;
            _runLength = 0;
            _candidate = -1;
            _nearRun = 0;
            _acSeeded = false;
            _acY = 0.0;
            _acPrevX = 0.0;
        }

        // ---- NoiseReject: the armed hysteresis -----------------------
        // ARMED only by an excursion at least `band` beyond the level on
        // the start side (rising arms on <= level-band, falling on >=
        // level+band); FIRES at the first reach of the level while armed
        // and the previous on the start side; DISARMS after firing. A
        // wiggle that never leaves the band cannot arm the trigger.
        private long FeedNoise(double sample)
        {
            if (_edge != TriggerEdge.Falling)
            {
                if (sample <= _level - _band) _armedRise = true;
                else if (_armedRise && sample >= _level && _prev < _level) return 1;
            }
            if (_edge != TriggerEdge.Rising)
            {
                if (sample >= _level + _band) _armedFall = true;
                else if (_armedFall && sample < _level && _prev >= _level) return 1;
            }
            return -1;
        }

        // ---- HfReject: the sustained crossing ------------------------
        // A crossing is a CANDIDATE only when the far-side run that just
        // ended was at least _stableSamples long; the candidate is
        // CONFIRMED once its near-side run reaches _stableSamples (the
        // crossing index is reported); a candidate broken before that
        // was a glitch - dropped, and the breaking sample may open a new
        // candidate (its far run is the run that just ended).
        private long FeedSustained(long index, double sample)
        {
            // an open candidate: grow or break it
            if (_candidate >= 0)
            {
                double side = sample >= _level ? 1.0 : 0.0;
                if (side == _runSide)
                {
                    _nearRun++;
                    if (_nearRun >= _stableSamples)
                    {
                        long confirmed = _candidate;
                        _candidate = -1;
                        _nearRun = 0;
                        return confirmed;      // confirmed - report the crossing once
                    }
                    return -1;
                }
                // broken: a glitch - drop it and fall through to judge
                // the breaking sample as a fresh crossing
                _candidate = -1;
                _nearRun = 0;
            }
            if (!EdgeTrigger.IsCrossing(_prev, sample, _level, _edge))
            {
                return -1;
            }
            bool nowHigh = sample >= _level;
            bool farWasHigh = !nowHigh;
            int farRun = _runSide == (farWasHigh ? 1.0 : 0.0) ? _runLength : 0;
            if (farRun >= _stableSamples)
            {
                _candidate = index;
                _nearRun = 1;
                if (_nearRun >= _stableSamples)
                {
                    _candidate = -1;
                    _nearRun = 0;
                    return index;               // stableSamples == 1: immediate
                }
            }
            return -1;
        }

        private void TrackRun(double sample)
        {
            double side = sample >= _level ? 1.0 : 0.0;
            if (side == _runSide)
            {
                _runLength++;
            }
            else
            {
                _runSide = side;
                _runLength = 1;
            }
        }
    }
}
