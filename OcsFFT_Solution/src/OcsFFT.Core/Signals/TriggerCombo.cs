// =====================================================================
// ENF OcsFFT - Core / Signals / TriggerCombo.cs
// ---------------------------------------------------------------------------
// R153 (Epoch 4.7): the SCOPE ADOPTION of the R152 waveform-rules engine.
// The 50-device scan (docs/research/SCOPE_SUITE_FEATURE_SCAN.md) showed the
// bench scope pattern: advanced triggers, an A-then-B combo and zone
// triggers shipped as three separate features with three separate
// vocabularies. Ours are ONE engine:
//
//   * WAVEFORM RULE STREAM - every rule family (edge, width, glitch,
//     timeout, runt, nth-edge - hysteresis included) as a STATEFUL stream
//     trigger (IStreamTrigger), plus the HOLDOFF rearm discipline, so the
//     live acquisition path (TriggeredAcquisition.CaptureMultiAdvanced)
//     can trigger on anything the search engine can find.
//     Anchor honesty: the stream fires at the sample that COMPLETES the
//     condition (one sample in, one decision out - the Stage 4.3 house
//     rule), while WaveformRules.FindAll anchors the SEARCH at the pulse
//     START (where the event began). Holdoff counts from the fire
//     POSITION; a suppressed candidate is LOST, never queued - the
//     classic scope behavior, not a deferred one.
//
//   * SEQUENCE TRIGGER - the A-then-B combo over ANY two stream triggers
//     (bench scopes hard-code which trigger types may be A and B; ours
//     compose freely - a glitch can arm a runt, a timeout can arm an
//     edge). B fires only when its EVENT index lies in the INCLUSIVE
//     window [a, a + window]; the LATEST A re-arms the window; expiry
//     happens when the ARRIVAL index passes the deadline (a fire index
//     from before the expiry is ignored - the window was already gone);
//     after a fire the whole sequencer ignores fires until the arrival
//     index reaches fire + holdoff; both children are fed EVERY sample
//     regardless, so their state machines stay coherent with the stream.
//
//   * ZONE TRIGGER - zone-qualified triggering FROM THE R123 MASK
//     VOCABULARY: every MaskSegment is a rectangle (time span x value
//     span) and its times are RELATIVE TO THE CANDIDATE trigger sample -
//     exactly the mask tab's own convention (seconds from the trigger
//     point), so the envelope the user already drew for pass/fail
//     doubles as the trigger zone (Keysight needs a separate
//     zone-drawing mode; ours reuse the drawing). A zone CLIPPED by the
//     gate is judged over its visible part - never a guess about samples
//     that are not there. MustEnter = EVERY zone intersected (AND across
//     zones); MustNotEnter = NONE intersected. FindFirst iterates the
//     rule's matches WITHOUT the public FindAll cap (the 4096 cap is a
//     PUBLIC memory guarantee; this composition returns the first
//     qualifier and so needs no cap of its own).
//
// Mirrored in Python BEFORE this file (mirror_r153.py); goldens identical.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Any WaveformRule as a stateful stream trigger with holdoff: feed
    /// samples (any chunking), receive the absolute index of the sample
    /// that COMPLETES the trigger condition, or -1.
    /// </summary>
    public sealed class WaveformRuleStream : IStreamTrigger
    {
        private readonly WaveformRule _rule;
        private readonly double _sampleRateHz;
        private readonly long _holdoffSamples;

        // ---- stream state (Reset returns here) ----
        private bool _seeded;
        private bool _high;          // the Level machine (Edge/Width/Glitch/Timeout/NthEdge)
        private bool _highLow;       // the Runt Low machine
        private bool _highHigh;      // the Runt High machine
        private bool _hasLastCross;  // Width/Glitch: the pulse opener
        private long _lastCrossIndex;
        private bool _lastCrossRising;
        private long _nthCount;      // NthEdge: directed crossings so far
        private long _lastActivity;  // Timeout: the anchor of the quiet interval
        private bool _firedInterval; // Timeout: one fire per interval, never a refire
        private bool _runtOpen;
        private bool _runtReached;
        private bool _runtTooDeep;
        private double _rfAnchorPos;  // R127 (A-17): the FRACTIONAL anchor crossing (NaN = none) — the R170 integer anchor quantized a 1.4-sample rise to 1 or 2
        private bool _hasLastFire;
        private long _lastFire;
        // R49 (S12-05): the stamp trackers — the LAST sample strictly
        // below/above a stamping level (the interpolation's other end).
        // Updated on every sample AFTER the state machine, so a crossing
        // at index i interpolates from the newest entry at or before i-1.
        private bool _hasBelowLevel;
        private long _belowLevelIndex;
        private double _belowLevelValue;
        private bool _hasAboveLevel;
        private long _aboveLevelIndex;
        private double _aboveLevelValue;
        private bool _hasAboveLow;
        private long _aboveLowIndex;
        private double _aboveLowValue;
        private bool _hasBelowHigh;
        private long _belowHighIndex;
        private double _belowHighValue;
        private bool _hasBelowLow;      // R127 (A-17): the rise anchor's witness
        private long _belowLowIndex;
        private double _belowLowValue;
        private bool _hasAboveHigh;     // R127 (A-17): the fall anchor's witness
        private long _aboveHighIndex;
        private double _aboveHighValue;

        /// <summary>Build the stream trigger. holdoffSeconds = 0 disables holdoff.</summary>
        public WaveformRuleStream(WaveformRule rule, double sampleRateHz,
            double holdoffSeconds)
        {
            if (rule == null)
            {
                throw new ArgumentNullException("rule");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0)
            {
                throw new ArgumentException("the sample rate must be > 0.");
            }
            if (double.IsNaN(holdoffSeconds) || double.IsInfinity(holdoffSeconds)
                || holdoffSeconds < 0)
            {
                throw new ArgumentException("the holdoff must be >= 0 and finite.");
            }
            ValidateRule(rule);
            _rule = rule;
            _sampleRateHz = sampleRateHz;
            _holdoffSamples = SamplesFrom(holdoffSeconds, sampleRateHz);
            Reset();
        }

        public void Reset()
        {
            _seeded = false;
            _high = false;
            _highLow = false;
            _highHigh = false;
            _hasLastCross = false;
            _lastCrossIndex = 0;
            _lastCrossRising = true;
            _nthCount = 0;
            _lastActivity = 0;
            _firedInterval = false;
            _runtOpen = false;
            _runtReached = false;
            _runtTooDeep = false;
            _rfAnchorPos = double.NaN;
            _hasLastFire = false;
            _lastFire = 0;
            _hasBelowLevel = false;
            _hasAboveLevel = false;
            _hasAboveLow = false;
            _hasBelowHigh = false;
            _hasBelowLow = false;
            _hasAboveHigh = false;
        }

        /// <summary>One sample in, one decision out; chunk boundaries are
        /// invisible by construction (the state depends only on the
        /// already-seen sample sequence).</summary>
        public long Feed(long index, double sample)
        {
            if (double.IsNaN(sample) || double.IsInfinity(sample))
            {
                // Reset crossing references, not the elapsed holdoff from
                // an already reported fire on the same monotonic clock.
                bool hasLastFire = _hasLastFire;
                long lastFire = _lastFire;
                Reset();
                _hasLastFire = hasLastFire;
                _lastFire = lastFire;
                return -1;
            }
            long fire = FeedCore(index, sample);
            TrackStampRefs(index, sample);   // R49: the trackers advance after the machine
            if (fire < 0)
            {
                return -1;
            }
            if (_hasLastFire && fire - _lastFire < _holdoffSamples)
            {
                return -1;   // suppressed by holdoff: LOST, never queued
            }
            _hasLastFire = true;
            _lastFire = fire;
            return fire;
        }

        /// <summary>R49 (S12-05): update the stamp trackers — the LAST
        /// sample strictly below/above each stamping level. Called after
        /// the state machine so a crossing at i interpolates from the
        /// newest entry at or before i-1 (the seed call sites seed them
        /// with the first sample).</summary>
        private void TrackStampRefs(long index, double sample)
        {
            if (sample < _rule.Level)
            {
                _hasBelowLevel = true;
                _belowLevelIndex = index;
                _belowLevelValue = sample;
            }
            else if (sample > _rule.Level)
            {
                _hasAboveLevel = true;
                _aboveLevelIndex = index;
                _aboveLevelValue = sample;
            }
            if (sample > _rule.LowLevel)
            {
                _hasAboveLow = true;
                _aboveLowIndex = index;
                _aboveLowValue = sample;
            }
            if (sample < _rule.HighLevel)
            {
                _hasBelowHigh = true;
                _belowHighIndex = index;
                _belowHighValue = sample;
            }
            if (sample < _rule.LowLevel)
            {
                _hasBelowLow = true;
                _belowLowIndex = index;
                _belowLowValue = sample;
            }
            if (sample > _rule.HighLevel)
            {
                _hasAboveHigh = true;
                _aboveHighIndex = index;
                _aboveHighValue = sample;
            }
        }

        /// <summary>R49 (S12-05): THE STAMP — the first sample at/after
        /// the INTERPOLATED level crossing (ceiling), between the tracker
        /// entry (strictly on the crossing's start side) and the current
        /// sample. The old law's index when no tracker entry exists (a
        /// pathological start). With Hysteresis = 0 this is BIT-IDENTICAL
        /// to the old law: the tracker is the last sample on the start
        /// side, so the ceiling of the crossing position IS the first
        /// sample past the level — the exact sample the old law fired
        /// on.</summary>
        private static long StampAtLevel(long index, double sample, double level,
            bool hasPrev, long prevIndex, double prevValue)
        {
            if (!hasPrev) return index;
            double frac;
            if (prevValue < level && sample >= level)
            {
                double denom = sample - prevValue;
                if (denom <= 0) return index;
                frac = (level - prevValue) / denom;
            }
            else if (prevValue > level && sample <= level)
            {
                double denom = prevValue - sample;
                if (denom <= 0) return index;
                frac = (prevValue - level) / denom;
            }
            else
            {
                return index;   // no crossing between them — the old law's index
            }
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            double pos = prevIndex + frac;
            long stamp = (long)Math.Ceiling(pos);
            if (stamp < prevIndex + 1) stamp = prevIndex + 1;
            if (stamp > index) stamp = index;
            return stamp;
        }

        /// <summary>R127 (A-17): the FRACTIONAL crossing position —
        /// StampAtLevel's own interpolation without the ceiling. A
        /// fire index must be a sample; a DURATION must not be (the
        /// integer anchor read a 1.4-sample rise as 1 or 2). Span-
        /// scaled across a multi-sample tracker gap (samples parked
        /// exactly on the level); degenerate brackets fall back to
        /// the index — the old law.</summary>
        private static double FractionalCrossingPos(long index, double sample, double level,
            bool hasPrev, long prevIndex, double prevValue)
        {
            if (!hasPrev) return index;
            double frac;
            if (prevValue < level && sample >= level)
            {
                double denom = sample - prevValue;
                if (denom <= 0) return index;
                frac = (level - prevValue) / denom;
            }
            else if (prevValue > level && sample <= level)
            {
                double denom = prevValue - sample;
                if (denom <= 0) return index;
                frac = (prevValue - level) / denom;
            }
            else
            {
                return index;
            }
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            return prevIndex + frac * (index - prevIndex);
        }

        // ------------------------------------------------------------------

        private long FeedCore(long index, double sample)
        {
            if (!_seeded)
            {
                _seeded = true;
                _high = sample >= _rule.Level;
                _highLow = sample >= _rule.LowLevel;
                _highHigh = sample >= _rule.HighLevel;
                _lastActivity = index;
                TrackStampRefs(index, sample);   // R49: the seed seeds the trackers too
                return -1;
            }

            switch (_rule.Kind)
            {
                case WaveformRuleKind.Edge:
                {
                    bool rising = !_high && sample >= _rule.Level + _rule.Hysteresis;
                    bool falling = _high && sample <= _rule.Level - _rule.Hysteresis;
                    if (rising)
                    {
                        _high = true;
                        // R49 (S12-05): arm on the band, STAMP at the level
                        long stamp = StampAtLevel(index, sample, _rule.Level,
                            _hasBelowLevel, _belowLevelIndex, _belowLevelValue);
                        return _rule.Rising ? stamp : -1;
                    }
                    if (falling)
                    {
                        _high = false;
                        long stamp = StampAtLevel(index, sample, _rule.Level,
                            _hasAboveLevel, _aboveLevelIndex, _aboveLevelValue);
                        return _rule.Rising ? -1 : stamp;
                    }
                    return -1;
                }
                case WaveformRuleKind.NthEdge:
                {
                    // A live trigger re-arms forever: this fires at EVERY
                    // Nth crossing (the search view takes just the Nth in a
                    // gate - both documented, both honest).
                    bool rising = !_high && sample >= _rule.Level + _rule.Hysteresis;
                    bool falling = _high && sample <= _rule.Level - _rule.Hysteresis;
                    if (rising)
                    {
                        _high = true;
                        if (_rule.Rising || _rule.BothEdges)   // R129 (A-13): Both counts every crossing
                        {
                            _nthCount++;
                            if (_nthCount % _rule.NthEdge == 0)
                            {
                                return StampAtLevel(index, sample, _rule.Level,   // R49: stamp at the level
                                    _hasBelowLevel, _belowLevelIndex, _belowLevelValue);
                            }
                        }
                    }
                    else if (falling)
                    {
                        _high = false;
                        if (!_rule.Rising || _rule.BothEdges)   // R129 (A-13)
                        {
                            _nthCount++;
                            if (_nthCount % _rule.NthEdge == 0)
                            {
                                return StampAtLevel(index, sample, _rule.Level,   // R49
                                    _hasAboveLevel, _aboveLevelIndex, _aboveLevelValue);
                            }
                        }
                    }
                    return -1;
                }
                case WaveformRuleKind.Width:
                case WaveformRuleKind.Glitch:
                {
                    bool rising = !_high && sample >= _rule.Level + _rule.Hysteresis;
                    bool falling = _high && sample <= _rule.Level - _rule.Hysteresis;
                    if (rising) _high = true;
                    else if (falling) _high = false;
                    else return -1;
                    // R49 (S12-05): the crossing STAMPS at the level (the
                    // band only arms). The width runs level-stamp to
                    // level-stamp — the true level-to-level pulse, immune
                    // to the asymmetric H/slope bend the band-to-band
                    // width carried. With Hysteresis = 0 the stamps are
                    // bit-identical to the old crossing indices.
                    long stamp = StampAtLevel(index, sample, _rule.Level,
                        rising ? _hasBelowLevel : _hasAboveLevel,
                        rising ? _belowLevelIndex : _aboveLevelIndex,
                        rising ? _belowLevelValue : _aboveLevelValue);
                    // A crossing at `stamp` closes the pulse the previous
                    // crossing opened AND opens the next one - the state
                    // advances unconditionally, a fire never corrupts it.
                    long fire = -1;
                    if (_hasLastCross)
                    {
                        bool familyMatch = (_rule.Kind == WaveformRuleKind.Glitch && !_rule.GlitchPolarityEnabled)
                            || _rule.Polarity == WaveformPolarity.Either
                            || (_rule.Polarity == WaveformPolarity.Positive && _lastCrossRising)
                            || (_rule.Polarity == WaveformPolarity.Negative && !_lastCrossRising);
                        if (familyMatch)
                        {
                            double width = (stamp - _lastCrossIndex) / _sampleRateHz;
                            double tolMin = 1e-9 * Math.Max(1e-12, _rule.MinSeconds);
                            double tolMax = 1e-9 * Math.Max(1e-12, _rule.MaxSeconds);
                            bool hit;
                            if (_rule.Kind == WaveformRuleKind.Glitch)
                            {
                                hit = width <= _rule.MaxSeconds + tolMax;
                            }
                            else if (_rule.Mode == WaveformWidthMode.Inside)
                            {
                                hit = width >= _rule.MinSeconds - tolMin && width <= _rule.MaxSeconds + tolMax;
                            }
                            else
                            {
                                hit = width < _rule.MinSeconds - tolMin || width > _rule.MaxSeconds + tolMax;
                            }
                            if (hit)
                            {
                                fire = stamp;   // R49: fires AT the closing LEVEL stamp
                            }
                        }
                    }
                    _hasLastCross = true;
                    _lastCrossIndex = stamp;   // R49: the opener stamps at the level too
                    _lastCrossRising = rising;
                    return fire;
                }
                case WaveformRuleKind.Timeout:
                {
                    bool rising = !_high && sample >= _rule.Level + _rule.Hysteresis;
                    bool falling = _high && sample <= _rule.Level - _rule.Hysteresis;
                    if (rising || falling)
                    {
                        _high = rising;
                        _lastActivity = index;
                        _firedInterval = false;
                        return -1;
                    }
                    // A minimum duration cannot complete before it has
                    // elapsed; rounding to nearest can fire one sample early.
                    double count = _rule.MinSeconds * _sampleRateHz;
                    long limit = count >= long.MaxValue ? long.MaxValue : (long)Math.Ceiling(count);
                    if (!_firedInterval && index - _lastActivity >= limit)
                    {
                        _firedInterval = true;
                        return _lastActivity > long.MaxValue - limit
                            ? long.MaxValue
                            : _lastActivity + limit;   // the completion POINT
                    }
                    return -1;
                }
                case WaveformRuleKind.Runt:
                {
                    if (_rule.Polarity == WaveformPolarity.Negative)
                    {
                        bool riseHigh = !_highHigh
                            && sample >= _rule.HighLevel + _rule.Hysteresis;
                        bool fallHigh = _highHigh
                            && sample <= _rule.HighLevel - _rule.Hysteresis;
                        if (fallHigh)
                        {
                            _highHigh = false;
                            _runtOpen = true;
                            _runtTooDeep = sample <= _rule.LowLevel;
                        }
                        else if (riseHigh)
                        {
                            _highHigh = true;
                            if (_runtOpen)
                            {
                                // R49 (S12-05): the closing crossing STAMPS at
                                // the HighLevel (the band only armed)
                                long fire = !_runtTooDeep
                                    ? StampAtLevel(index, sample, _rule.HighLevel,
                                        _hasBelowHigh, _belowHighIndex, _belowHighValue)
                                    : -1;
                                _runtOpen = false;
                                return fire;
                            }
                        }
                        else if (_runtOpen && !_runtTooDeep
                            && sample <= _rule.LowLevel)
                        {
                            _runtTooDeep = true;
                        }
                    }
                    else
                    {
                        bool riseLow = !_highLow
                            && sample >= _rule.LowLevel + _rule.Hysteresis;
                        bool fallLow = _highLow
                            && sample <= _rule.LowLevel - _rule.Hysteresis;
                        if (riseLow)
                        {
                            _highLow = true;
                            _runtOpen = true;
                            _runtReached = sample >= _rule.HighLevel;
                        }
                        else if (fallLow)
                        {
                            _highLow = false;
                            if (_runtOpen)
                            {
                                // R49 (S12-05): the closing crossing STAMPS at
                                // the LowLevel (the band only armed)
                                long fire = !_runtReached
                                    ? StampAtLevel(index, sample, _rule.LowLevel,
                                        _hasAboveLow, _aboveLowIndex, _aboveLowValue)
                                    : -1;
                                _runtOpen = false;
                                return fire;
                            }
                        }
                        else if (_runtOpen && !_runtReached
                            && sample >= _rule.HighLevel)
                        {
                            _runtReached = true;
                        }
                    }
                    return -1;
                }
                case WaveformRuleKind.RiseTime:
                {
                    // R170 (S1 completion): the two-level machine. BOTH
                    // level machines advance in BOTH directions every
                    // sample (the mirror's own first draft tracked only
                    // the rising side - after the first edge the Low
                    // machine never re-armed and no later anchor could
                    // exist). The LATEST rising Low crossing re-anchors;
                    // the rising High crossing COMPLETES (the fire lands
                    // on the completing sample; the SEARCH anchors at the
                    // rise's start - the documented anchor honesty). A
                    // one-sample jump through both levels anchors AND
                    // completes on the same sample: the instant rise —
                    // its width is the sub-sample distance between the
                    // two fractional level crossings (R127/A-17), no
                    // longer a flat 0.
                    bool riseLow = !_highLow
                        && sample >= _rule.LowLevel + _rule.Hysteresis;
                    bool fallLow = _highLow
                        && sample <= _rule.LowLevel - _rule.Hysteresis;
                    bool riseHigh = !_highHigh
                        && sample >= _rule.HighLevel + _rule.Hysteresis;
                    bool fallHigh = _highHigh
                        && sample <= _rule.HighLevel - _rule.Hysteresis;
                    if (riseLow)
                    {
                        _highLow = true;
                        _rfAnchorPos = FractionalCrossingPos(index, sample, _rule.LowLevel,
                            _hasBelowLow, _belowLowIndex, _belowLowValue);
                    }
                    else if (fallLow)
                    {
                        _highLow = false;
                    }
                    if (riseHigh)
                    {
                        _highHigh = true;
                    }
                    else if (fallHigh)
                    {
                        _highHigh = false;
                    }
                    if (riseHigh && !double.IsNaN(_rfAnchorPos))
                    {
                        double anchorPos = _rfAnchorPos;
                        _rfAnchorPos = double.NaN;   // consumed
                        double rise = (FractionalCrossingPos(index, sample, _rule.HighLevel,
                            _hasBelowHigh, _belowHighIndex, _belowHighValue) - anchorPos) / _sampleRateHz;
                        bool hit = _rule.Mode == WaveformWidthMode.Inside
                            ? rise >= _rule.MinSeconds && rise <= _rule.MaxSeconds
                            : rise < _rule.MinSeconds || rise > _rule.MaxSeconds;
                        if (hit) return index;
                    }
                    return -1;
                }
                case WaveformRuleKind.FallTime:
                {
                    // The mirror: a falling High crossing anchors, the
                    // falling Low crossing completes; the instant drop is
                    // width 0 (both machines flip on the same sample).
                    bool fallHigh = _highHigh
                        && sample <= _rule.HighLevel - _rule.Hysteresis;
                    bool riseHigh = !_highHigh
                        && sample >= _rule.HighLevel + _rule.Hysteresis;
                    bool fallLow = _highLow
                        && sample <= _rule.LowLevel - _rule.Hysteresis;
                    bool riseLow = !_highLow
                        && sample >= _rule.LowLevel + _rule.Hysteresis;
                    if (fallHigh)
                    {
                        _highHigh = false;
                        _rfAnchorPos = FractionalCrossingPos(index, sample, _rule.HighLevel,
                            _hasAboveHigh, _aboveHighIndex, _aboveHighValue);
                    }
                    else if (riseHigh)
                    {
                        _highHigh = true;
                    }
                    if (fallLow)
                    {
                        _highLow = false;
                    }
                    else if (riseLow)
                    {
                        _highLow = true;
                    }
                    if (fallLow && !double.IsNaN(_rfAnchorPos))
                    {
                        double anchorPos = _rfAnchorPos;
                        _rfAnchorPos = double.NaN;
                        double fall = (FractionalCrossingPos(index, sample, _rule.LowLevel,
                            _hasAboveLow, _aboveLowIndex, _aboveLowValue) - anchorPos) / _sampleRateHz;
                        bool hit = _rule.Mode == WaveformWidthMode.Inside
                            ? fall >= _rule.MinSeconds && fall <= _rule.MaxSeconds
                            : fall < _rule.MinSeconds || fall > _rule.MaxSeconds;
                        if (hit) return index;
                    }
                    return -1;
                }
            }
            return -1;
        }

        /// <summary>seconds x sampleRate -> a sample count, guarded against
        /// overflow (never a cast of an out-of-range double).</summary>
        private static double SnapIntegralSamples(double value)
        {
            // A decimal UI duration times its rate may land one ulp to
            // either side of an integral sample (e.g. 0.07 * 100).
            if (value < 1 || double.IsInfinity(value)) return value;
            double nearest = Math.Round(value);
            return Math.Abs(value - nearest) <= 1e-15 * Math.Abs(value) ? nearest : value;
        }

        private static long SamplesFrom(double seconds, double sampleRateHz)
        {
            double d = SnapIntegralSamples(seconds * sampleRateHz);
            if (d >= long.MaxValue) return long.MaxValue;
            if (d <= 0) return 0;
            return (long)Math.Ceiling(d);   // minimum elapsed holdoff
        }

        // ---- the R152 rule contract, enforced on the stream path too ------

        private static void ValidateRule(WaveformRule rule)
        {
            if (double.IsNaN(rule.Level) || double.IsInfinity(rule.Level))
            {
                throw new ArgumentException("the level must be a finite number.");
            }
            if (double.IsNaN(rule.Hysteresis) || double.IsInfinity(rule.Hysteresis)
                || rule.Hysteresis < 0)
            {
                throw new ArgumentException("the hysteresis must be >= 0 and finite.");
            }
            switch (rule.Kind)
            {
                case WaveformRuleKind.Width:
                    if (double.IsNaN(rule.MinSeconds) || double.IsNaN(rule.MaxSeconds)
                        || rule.MinSeconds < 0 || rule.MinSeconds > rule.MaxSeconds)
                    {
                        throw new ArgumentException("the width bounds must be "
                            + "0 <= min <= max.");
                    }
                    break;
                case WaveformRuleKind.Glitch:
                    if (double.IsNaN(rule.MaxSeconds) || rule.MaxSeconds <= 0)
                    {
                        throw new ArgumentException("the glitch limit must be > 0.");
                    }
                    break;
                case WaveformRuleKind.Timeout:
                    if (double.IsNaN(rule.MinSeconds) || rule.MinSeconds <= 0)
                    {
                        throw new ArgumentException("the timeout must be > 0.");
                    }
                    break;
                case WaveformRuleKind.Runt:
                    if (double.IsNaN(rule.LowLevel) || double.IsNaN(rule.HighLevel)
                        || !(rule.LowLevel < rule.HighLevel))
                    {
                        throw new ArgumentException("the runt thresholds must satisfy "
                            + "low < high.");
                    }
                    break;
                case WaveformRuleKind.RiseTime:
                case WaveformRuleKind.FallTime:
                    if (double.IsNaN(rule.LowLevel) || double.IsNaN(rule.HighLevel)
                        || !(rule.LowLevel < rule.HighLevel))
                    {
                        throw new ArgumentException("the rise/fall thresholds must satisfy "
                            + "low < high.");
                    }
                    if (double.IsNaN(rule.MinSeconds) || double.IsNaN(rule.MaxSeconds)
                        || rule.MinSeconds < 0 || rule.MinSeconds > rule.MaxSeconds)
                    {
                        throw new ArgumentException("the rise/fall bounds must be "
                            + "0 <= min <= max.");
                    }
                    break;
                case WaveformRuleKind.NthEdge:
                    if (rule.NthEdge < 1)
                    {
                        throw new ArgumentException("n must be >= 1.");
                    }
                    break;
                case WaveformRuleKind.Edge:
                    break;
                default:
                    throw new ArgumentOutOfRangeException("rule", "unknown waveform rule kind.");
            }
        }
    }

    /// <summary>
    /// The A-then-B combo over ANY two stream triggers (any type may arm,
    /// any type may fire - the composition competitors do not offer). B
    /// fires only when its event index lies in the inclusive window
    /// [a, a + window] after an A fire.
    /// </summary>
    public sealed class SequenceTrigger : IStreamTrigger
    {
        private const long Unbounded = long.MaxValue;

        private readonly IStreamTrigger _armTrigger;
        private readonly IStreamTrigger _fireTrigger;
        private readonly long _windowSamples;
        private readonly long _holdoffSamples;
        private bool _armed;
        private long _armedAt;
        private long _deadline;
        private long _holdoffUntil;

        /// <summary>Build the combo. windowSeconds =
        /// double.PositiveInfinity means no window; 0 means B must fire on
        /// the same sample as A.</summary>
        public SequenceTrigger(IStreamTrigger armTrigger, IStreamTrigger fireTrigger,
            double windowSeconds, double sampleRateHz, double holdoffSeconds)
        {
            if (armTrigger == null)
            {
                throw new ArgumentNullException("armTrigger");
            }
            if (fireTrigger == null)
            {
                throw new ArgumentNullException("fireTrigger");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0)
            {
                throw new ArgumentException("the sample rate must be > 0.");
            }
            if (double.IsNaN(windowSeconds) || windowSeconds < 0)
            {
                throw new ArgumentException("the window must be >= 0 (pass "
                    + "double.PositiveInfinity for no window).");
            }
            if (double.IsNaN(holdoffSeconds) || double.IsInfinity(holdoffSeconds)
                || holdoffSeconds < 0)
            {
                throw new ArgumentException("the holdoff must be >= 0 and finite.");
            }
            _armTrigger = armTrigger;
            _fireTrigger = fireTrigger;
            _windowSamples = double.IsPositiveInfinity(windowSeconds)
                ? Unbounded
                : WindowSamplesFrom(windowSeconds, sampleRateHz);
            _holdoffSamples = SamplesFrom(holdoffSeconds, sampleRateHz);
            Reset();
        }

        public void Reset()
        {
            _armed = false;
            _deadline = 0;
            _holdoffUntil = long.MinValue;
            _armTrigger.Reset();
            _fireTrigger.Reset();
        }

        public long Feed(long index, double sample)
        {
            // Children retire their own edge state on missing data; the
            // composite arm/count must not survive the gap either. Keep
            // the existing holdoff on the monotonic sample clock.
            if (double.IsNaN(sample) || double.IsInfinity(sample))
            {
                _armTrigger.Feed(index, sample);
                _fireTrigger.Feed(index, sample);
                _armed = false;
                return -1;
            }
            // Both children are fed EVERY sample - their state machines
            // must stay coherent with the stream even while the sequencer
            // ignores their fires.
            long a = _armTrigger.Feed(index, sample);
            long b = _fireTrigger.Feed(index, sample);
            if (index < _holdoffUntil)
            {
                return -1;   // the sequencer is busy: fires ignored
            }
            if (_armed && index > _deadline)
            {
                _armed = false;   // expiry happens on the ARRIVAL index
            }
            if (a >= _holdoffUntil && a >= 0)
            {
                _armedAt = a;
                _armed = true;   // the LATEST A re-arms the window
                _deadline = AddClamped(a, _windowSamples);
            }
            if (_armed && b >= 0 && b >= _armedAt && b >= _holdoffUntil && b <= _deadline)
            {
                _holdoffUntil = AddClamped(b, _holdoffSamples);
                _armed = false;
                return b;
            }
            return -1;
        }

        private static long AddClamped(long value, long span)
        {
            if (span == long.MaxValue || value > long.MaxValue - span)
            {
                return long.MaxValue;
            }
            return value + span;
        }

        /// <summary>seconds x sampleRate -> a sample count, guarded against
        /// overflow (never a cast of an out-of-range double).</summary>
        private static long WindowSamplesFrom(double seconds, double sampleRateHz)
        {
            double d = SnapIntegralSamples(seconds * sampleRateHz);
            if (d >= long.MaxValue) return long.MaxValue;
            if (d <= 0) return 0;
            return (long)Math.Floor(d);
        }

        private static double SnapIntegralSamples(double value)
        {
            // A decimal UI duration times its rate may land one ulp to
            // either side of an integral sample (e.g. 0.07 * 100).
            if (value < 1 || double.IsInfinity(value)) return value;
            double nearest = Math.Round(value);
            return Math.Abs(value - nearest) <= 1e-15 * Math.Abs(value) ? nearest : value;
        }

        private static long SamplesFrom(double seconds, double sampleRateHz)
        {
            double d = SnapIntegralSamples(seconds * sampleRateHz);
            if (d >= long.MaxValue) return long.MaxValue;
            if (d <= 0) return 0;
            return (long)Math.Ceiling(d);   // minimum elapsed holdoff
        }
    }

    /// <summary>What the waveform must do with every zone.</summary>
    public enum ZoneCondition
    {
        /// <summary>Every zone must be intersected by at least one sample.</summary>
        MustEnter,
        /// <summary>No zone may be intersected by any sample.</summary>
        MustNotEnter
    }

    /// <summary>
    /// Zone-qualified triggering from the R123 mask vocabulary: every
    /// MaskSegment is a trigger zone whose times are relative to the
    /// candidate trigger sample (the mask tab's own convention - seconds
    /// from the trigger point). The envelope the user already drew for
    /// pass/fail doubles as the trigger zone.
    /// </summary>
    public static class ZoneTrigger
    {
        // Bounds are finite before multiplication, but seconds * sampleRate
        // can overflow. Ordered comparisons preserve the sign of infinity:
        // negative overflow clips left and positive overflow clips right.
        private static void WindowBounds(MaskSegment zone, int candidateIndex,
            double sampleRateHz, int i0, int i1, out int kStart, out int kEnd)
        {
            double kMin = candidateIndex + zone.StartSeconds * sampleRateHz;
            double kMax = candidateIndex + zone.EndSeconds * sampleRateHz;
            if (kMin > i1) kStart = i1 + 1;
            else if (kMin < i0) kStart = i0;
            else kStart = (int)Math.Ceiling(kMin - 1e-9);
            if (kMax < i0) kEnd = i0 - 1;
            else if (kMax > i1) kEnd = i1;
            else kEnd = (int)Math.Floor(kMax + 1e-9);
        }

        private static void ValidateGate(double[] samples, double sampleRateHz, int i0, int i1)
        {
            if (samples == null || samples.Length == 0)
            {
                throw new ArgumentException("the capture is empty.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0)
            {
                throw new ArgumentException("the sample rate must be > 0.");
            }
            if (i0 < 0 || i1 >= samples.Length || i0 > i1)
            {
                throw new ArgumentOutOfRangeException("i0/i1",
                    "the gate must be 0 <= i0 <= i1 < length (got " + i0 + ".." + i1
                    + " of " + samples.Length + ").");
            }
        }

        private static void ValidateCondition(ZoneCondition condition)
        {
            if (condition != ZoneCondition.MustEnter && condition != ZoneCondition.MustNotEnter)
            {
                throw new ArgumentOutOfRangeException("condition", "unknown zone condition.");
            }
        }

        private static void ValidateZones(IList<MaskSegment> zones)
        {
            if (zones == null || zones.Count == 0)
            {
                throw new ArgumentException("at least one zone is required.");
            }
            for (int z = 0; z < zones.Count; z++)
            {
                MaskSegment zone = zones[z];
                if (zone == null)
                {
                    throw new ArgumentException("zone " + z + " is null.");
                }
                if (double.IsNaN(zone.StartSeconds) || double.IsInfinity(zone.StartSeconds)
                    || double.IsNaN(zone.EndSeconds) || double.IsInfinity(zone.EndSeconds)
                    || double.IsNaN(zone.MinValue) || double.IsInfinity(zone.MinValue)
                    || double.IsNaN(zone.MaxValue) || double.IsInfinity(zone.MaxValue))
                {
                    throw new ArgumentException("zone " + z
                        + " has a non-finite bound.");
                }
                if (zone.EndSeconds <= zone.StartSeconds)
                {
                    throw new ArgumentException("zone " + z
                        + " must end after it starts.");
                }
                if (zone.MaxValue < zone.MinValue)
                {
                    throw new ArgumentException("zone " + z
                        + " must have max >= min.");
                }
            }
        }

        /// <summary>
        /// Does the candidate qualify? The zone [Start..End] seconds after
        /// the candidate is judged over the samples that lie inside BOTH
        /// the zone and the gate - a zone clipped by the gate is judged on
        /// its visible part, never a guess about samples that are not
        /// there. MustEnter: every zone intersected; MustNotEnter: none.
        /// A non-finite sample encountered while deciding a zone is refused;
        /// the on-demand scan can stop once its verdict is known, so it does
        /// not certify unobserved samples elsewhere in the gate or zone.
        /// </summary>
        public static bool Qualifies(double[] samples, double sampleRateHz,
            IList<MaskSegment> zones, ZoneCondition condition,
            int candidateIndex, int i0, int i1)
        {
            ValidateGate(samples, sampleRateHz, i0, i1);
            ValidateZones(zones);
            ValidateCondition(condition);
            if (candidateIndex < i0 || candidateIndex > i1)
            {
                throw new ArgumentOutOfRangeException("candidateIndex",
                    "the candidate must lie inside the gate (got " + candidateIndex
                    + " of " + i0 + ".." + i1 + ").");
            }
            foreach (MaskSegment zone in zones)
            {
                // Zone times are relative to the CANDIDATE; the judged
                // window is clamped to the gate (visible part only). The
                // 1e-9 tolerance absorbs double noise so a sample exactly
                // ON a zone boundary belongs to the zone (the WaveformMask
                // both-ends-inclusive convention).
                int kStart;
                int kEnd;
                WindowBounds(zone, candidateIndex, sampleRateHz, i0, i1, out kStart, out kEnd);
                bool intersected = false;
                for (int k = kStart; k <= kEnd && !intersected; k++)
                {
                    double value = samples[k];
                    if (double.IsNaN(value) || double.IsInfinity(value))
                    {
                        throw new ArgumentException("non-finite sample inside the observed zone.", "samples");
                    }
                    if (zone.MinValue <= value && value <= zone.MaxValue)
                    {
                        intersected = true;
                    }
                }
                if (condition == ZoneCondition.MustEnter && !intersected)
                {
                    return false;
                }
                if (condition == ZoneCondition.MustNotEnter && intersected)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// The first rule match that also satisfies the zone condition, or
        /// null. Candidates come from the engine WITHOUT the public FindAll
        /// cap (the 4096 cap is a public memory guarantee; this composition
        /// returns the first qualifier and so needs no cap of its own).
        /// This composition refuses non-finite samples anywhere in the
        /// requested gate before evaluating the waveform rule.
        /// </summary>
        public static WaveformMatch FindFirst(double[] samples, double sampleRateHz,
            WaveformRule rule, IList<MaskSegment> zones, ZoneCondition condition,
            int i0, int i1)
        {
            if (rule == null)
            {
                throw new ArgumentNullException("rule");
            }
            ValidateZones(zones);
            ValidateCondition(condition);
            ValidateGate(samples, sampleRateHz, i0, i1);
            // The rule evaluator can depend on every sample in the gate.
            // Reject corrupt data before it can carry state across a gap or
            // hide behind an early no-candidate result.
            for (int k = i0; k <= i1; k++)
            {
                if (double.IsNaN(samples[k]) || double.IsInfinity(samples[k]))
                {
                    throw new ArgumentException("non-finite sample inside the trigger gate.", "samples");
                }
            }
            List<WaveformMatch> candidates = WaveformRules.Evaluate(
                samples, sampleRateHz, rule, i0, i1);
            if (candidates.Count == 0) return null;
            // R49 (the V2 audit's S12-07): the OLD shape walked the zone
            // window for EVERY candidate — up to 4096 candidates x the zone
            // width (a 1M-sample zone meant ~4e9 comparisons). THE LAW: one
            // prefix-count array per zone over the gate; each candidate's
            // window is an O(1) any-query (prefix[kEnd+1] - prefix[kStart]
            // > 0). The verdicts are EXACTLY the brute-force loop's (the
            // same clamped windows, the same both-ends-inclusive band) —
            // the mirror pins the equivalence over randomized fixtures.
            // Qualifies remains the single-candidate, on-demand path;
            // FindFirst validates the whole gate once before rule evaluation.
            int gate = i1 - i0 + 1;
            var prefix = new int[gate + 1];
            var alive = new bool[candidates.Count];
            for (int ci = 0; ci < alive.Length; ci++) alive[ci] = true;
            for (int z = 0; z < zones.Count; z++)
            {
                MaskSegment zone = zones[z];
                for (int j = 0; j < gate; j++)
                {
                    double v = samples[i0 + j];
                    prefix[j + 1] = prefix[j] + (zone.MinValue <= v && v <= zone.MaxValue ? 1 : 0);
                }
                for (int ci = 0; ci < candidates.Count; ci++)
                {
                    if (!alive[ci]) continue;
                    int candidateIndex = candidates[ci].SampleIndex;
                    int kStart;
                    int kEnd;
                    WindowBounds(zone, candidateIndex, sampleRateHz, i0, i1, out kStart, out kEnd);
                    bool intersected = kStart <= kEnd
                        && prefix[kEnd - i0 + 1] - prefix[kStart - i0] > 0;
                    if (condition == ZoneCondition.MustEnter && !intersected) alive[ci] = false;
                    else if (condition == ZoneCondition.MustNotEnter && intersected) alive[ci] = false;
                }
            }
            for (int ci = 0; ci < candidates.Count; ci++)
            {
                if (alive[ci]) return candidates[ci];
            }
            return null;
        }
    }

    // ==================================================================
    // R170 (S1 completion): the A/B sequence with DELAY-BY-EVENTS
    // ==================================================================
    /// <summary>
    /// The A-then-B combo with delay-by-EVENTS: A arms, then the Nth
    /// (N &gt;= 1) B event fires. N = 1 IS edge-then-edge; N = k is
    /// delay-by-k-events — the scan's other missing combo arm (the
    /// time-window arm is SequenceTrigger; both compose over ANY two
    /// stream triggers).
    /// Discipline (the SequenceTrigger rules): both children are fed
    /// EVERY sample regardless; the LATEST A re-arms and RESETS the
    /// count; after a fire the sequencer ignores fires until the
    /// arrival index passes fire + holdoff (suppressed = LOST, never
    /// queued); a same-sample A+B counts (A is processed first).
    /// </summary>
    public sealed class EventCountTrigger : IStreamTrigger
    {
        private readonly IStreamTrigger _armTrigger;
        private readonly IStreamTrigger _fireTrigger;
        private readonly int _eventCount;
        private readonly long _holdoffSamples;
        private readonly bool _rearmResetsCount;
        private bool _armed;
        private long _armedAt;
        private int _count;
        private long _holdoffUntil;

        /// <summary>Build the combo. eventCount &gt;= 1; holdoffSeconds
        /// = 0 disables holdoff.</summary>
        public EventCountTrigger(IStreamTrigger armTrigger, IStreamTrigger fireTrigger,
            int eventCount, double sampleRateHz, double holdoffSeconds)
            : this(armTrigger, fireTrigger, eventCount, sampleRateHz, holdoffSeconds, true)
        {
        }

        /// <summary>Build the combo with explicit re-arm discipline. When
        /// <paramref name="rearmResetsCount"/> is false, an A edge arms the
        /// sequence once and subsequent A edges do not reset the B counter
        /// until N events have completed (required on single-channel periodic
        /// waveforms where A occurs on every cycle).</summary>
        public EventCountTrigger(IStreamTrigger armTrigger, IStreamTrigger fireTrigger,
            int eventCount, double sampleRateHz, double holdoffSeconds, bool rearmResetsCount)
        {
            if (armTrigger == null)
            {
                throw new ArgumentNullException("armTrigger");
            }
            if (fireTrigger == null)
            {
                throw new ArgumentNullException("fireTrigger");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0)
            {
                throw new ArgumentException("the sample rate must be > 0.");
            }
            if (eventCount < 1)
            {
                throw new ArgumentException("the event count must be >= 1 (got "
                    + eventCount + ").");
            }
            if (double.IsNaN(holdoffSeconds) || double.IsInfinity(holdoffSeconds)
                || holdoffSeconds < 0)
            {
                throw new ArgumentException("the holdoff must be >= 0 and finite.");
            }
            _armTrigger = armTrigger;
            _fireTrigger = fireTrigger;
            _eventCount = eventCount;
            _holdoffSamples = SamplesFrom(holdoffSeconds, sampleRateHz);
            _rearmResetsCount = rearmResetsCount;
            Reset();
        }

        public void Reset()
        {
            _armed = false;
            _count = 0;
            _holdoffUntil = long.MinValue;
            _armTrigger.Reset();
            _fireTrigger.Reset();
        }

        public long Feed(long index, double sample)
        {
            // Children retire their own edge state on missing data; the
            // composite arm/count must not survive the gap either. Keep
            // the existing holdoff on the monotonic sample clock.
            if (double.IsNaN(sample) || double.IsInfinity(sample))
            {
                _armTrigger.Feed(index, sample);
                _fireTrigger.Feed(index, sample);
                _armed = false;
                _count = 0;
                return -1;
            }
            // Both children are fed EVERY sample - their state machines
            // must stay coherent with the stream even while the sequencer
            // ignores their fires.
            long a = _armTrigger.Feed(index, sample);
            long b = _fireTrigger.Feed(index, sample);
            if (index < _holdoffUntil)
            {
                return -1;   // the sequencer is busy: fires ignored
            }
            if (a >= 0 && a >= _holdoffUntil && (!_armed || _rearmResetsCount))
            {
                _armed = true;
                _armedAt = a;
                _count = 0;   // arms (and resets count when configured for independent reset/clock)
            }
            if (_armed && b >= 0 && b >= _armedAt && b >= _holdoffUntil)
            {
                _count++;
                if (_count == _eventCount)
                {
                    _holdoffUntil = AddClamped(b, _holdoffSamples);
                    _armed = false;
                    _count = 0;
                    return b;
                }
            }
            return -1;
        }

        private static long AddClamped(long value, long span)
        {
            if (span == long.MaxValue || value > long.MaxValue - span)
            {
                return long.MaxValue;
            }
            return value + span;
        }

        private static double SnapIntegralSamples(double value)
        {
            // A decimal UI duration times its rate may land one ulp to
            // either side of an integral sample (e.g. 0.07 * 100).
            if (value < 1 || double.IsInfinity(value)) return value;
            double nearest = Math.Round(value);
            return Math.Abs(value - nearest) <= 1e-15 * Math.Abs(value) ? nearest : value;
        }

        private static long SamplesFrom(double seconds, double sampleRateHz)
        {
            double d = SnapIntegralSamples(seconds * sampleRateHz);
            if (d >= long.MaxValue) return long.MaxValue;
            if (d <= 0) return 0;
            return (long)Math.Ceiling(d);   // minimum elapsed holdoff
        }
    }
}

