// =====================================================================
// ENF OcsFFT — Core / Capture / SegmentedCollector.cs
// ---------------------------------------------------------------------------
// Epoch 1.5 (R105): SEGMENTED ACQUISITION (sequence mode for bursts) —
// trigger-driven segment collection over a continuous sample feed. Wrap
// any IStreamTrigger; Feed every sample once, in order:
//
//   ARMED    the trigger is fed; a rolling PRE-ring keeps the last
//            `preSamples` samples BEFORE the current one (the ring absorbs
//            the sample AFTER the trigger check — the trigger sample never
//            evicts a pre sample);
//   FILLING  on fire at index f: the segment starts at max(stream start,
//            f - pre) with the ring's contents, the trigger sample, then
//            post-1 more live samples;
//   DEADTIME after a completed segment, `rearmSamples` samples are ignored
//            (the pre-ring still rolls); then the trigger is Reset and
//            re-armed — the standard sequence-mode dead time;
//   FINISHED maxSegments reached ("segments"), the sample budget exhausted
//            ("budget"), or Stop(reason). A segment cut short by budget or
//            Stop is KEPT with Complete = false (no silent loss).
//
// The trigger sample sits at offset (TriggerIndex - StartIndex); a segment
// is Complete == false only when truncated by budget/stop. Reset clears
// the trigger's own memory, so the first sample after a re-arm can never
// fire (the "first sample is never an edge" convention).
// Goldens in SegmentedCollectorTests were derived from a Python mirror of
// the EXACT state machine before this file was written.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One collected segment of the stream.</summary>
    public sealed class AcquisitionSegment
    {
        /// <summary>Global feed index of Samples[0].</summary>
        public readonly long StartIndex;
        /// <summary>Global feed index of the trigger sample.</summary>
        public readonly long TriggerIndex;
        public readonly double[] Samples;
        /// <summary>False = truncated by the sample budget or Stop (kept anyway).</summary>
        public readonly bool Complete;

        internal AcquisitionSegment(long startIndex, long triggerIndex, double[] samples, bool complete)
        {
            StartIndex = startIndex;
            TriggerIndex = triggerIndex;
            Samples = samples;
            Complete = complete;
        }
    }

    /// <summary>Trigger-driven segmented acquisition over a continuous feed.</summary>
    public sealed class SegmentedCollector
    {
        private const int StateArmed = 0;
        private const int StateFilling = 1;
        private const int StateDeadTime = 2;

        private readonly IStreamTrigger _trigger;
        private readonly int _preSamples;
        private readonly int _postSamples;
        private readonly int _maxSegments;     // 0 = unlimited
        private readonly int _rearmSamples;
        private readonly long _maxSamples;     // 0 = unlimited

        private readonly object _gate = new object();
        private readonly List<AcquisitionSegment> _segments = new List<AcquisitionSegment>();
        private readonly double[] _preRing;
        private int _preCount;
        private int _preHead;              // R80: next write = the oldest when full
        private int _state = StateArmed;
        private int _remaining;
        private int _dead;
        private long _examined;
        private bool _finished;
        private string _stopReason;
        private double[] _current;
        private long _currentStart;
        private long _currentTrigger;

        public SegmentedCollector(IStreamTrigger trigger, int preSamples, int postSamples,
            int maxSegments, int rearmSamples, long maxSamples)
        {
            if (trigger == null) throw new ArgumentNullException("trigger");
            if (preSamples < 0)
            {
                throw new ArgumentException("Pre-trigger samples must be >= 0.");
            }
            if (postSamples < 1)
            {
                throw new ArgumentException("Post-trigger samples must be >= 1.");
            }
            if (maxSegments < 0 || rearmSamples < 0 || maxSamples < 0)
            {
                throw new ArgumentException("Segment count, re-arm and budget must be >= 0.");
            }
            _trigger = trigger;
            _preSamples = preSamples;
            _postSamples = postSamples;
            _maxSegments = maxSegments;
            _rearmSamples = rearmSamples;
            _maxSamples = maxSamples;
            _preRing = new double[preSamples];
        }

        /// <summary>Segments so far (a copy), oldest first.</summary>
        public List<AcquisitionSegment> Segments()
        {
            lock (_gate) { return new List<AcquisitionSegment>(_segments); }
        }

        public int SegmentCount
        {
            get { lock (_gate) { return _segments.Count; } }
        }
        public long Examined
        {
            get { lock (_gate) { return _examined; } }
        }
        public bool Finished
        {
            get { lock (_gate) { return _finished; } }
        }
        /// <summary>"segments" | "budget" | the Stop reason; null while running.</summary>
        public string StopReason
        {
            get { lock (_gate) { return _stopReason; } }
        }

        /// <summary>Feed one sample (global index, in order). Returns true when
        /// THIS call completed a segment.</summary>
        public bool Feed(long index, double sample)
        {
            lock (_gate) { return FeedLocked(index, sample); }
        }

        /// <summary>R80 (S17a3-02, his V2 audit): the batch feed — the gate
        /// is taken ONCE for a whole block (the per-sample lock was half
        /// the finding: a live pump feeding block-wise paid a lock per
        /// sample). The SAME state machine as the single-sample Feed;
        /// returns how many segments this call completed.</summary>
        public int Feed(long firstIndex, double[] block, int count)
        {
            if (block == null) throw new ArgumentNullException("block");
            if (count < 0 || count > block.Length)
            {
                throw new ArgumentOutOfRangeException("count",
                    "The block count must be 0.." + block.Length + ".");
            }
            int completed = 0;
            lock (_gate)
            {
                for (int i = 0; i < count; i++)
                {
                    if (_finished) break;
                    if (FeedLocked(firstIndex + i, block[i])) completed++;
                }
            }
            return completed;
        }

        private bool FeedLocked(long index, double sample)
        {
                if (_finished) return false;
                _examined++;
                bool completed = false;
                switch (_state)
                {
                    case StateArmed:
                    {
                        long fire = _trigger.Feed(index, sample);
                        if (fire >= 0)
                        {
                            int pre = _preCount < _preSamples ? _preCount : _preSamples;
                            var window = new double[pre + 1 + (_postSamples - 1)];
                            // R80 (S17a3-02): the head ring reads in TWO PARTS —
                            // the oldest sample sits at _preHead when the ring
                            // is full (chronological: head..end, then 0..head);
                            // the warm-up ring is still chronological from 0
                            // (the mirror's stream-start clamp: fewer fed than
                            // pre => take what exists).
                            if (pre == _preSamples && _preSamples > 0)
                            {
                                int tail = _preSamples - _preHead;
                                Array.Copy(_preRing, _preHead, window, 0, tail);
                                Array.Copy(_preRing, 0, window, tail, _preHead);
                            }
                            else
                            {
                                Array.Copy(_preRing, 0, window, 0, pre);
                            }
                            window[pre] = sample;
                            _current = window;
                            _currentStart = index - pre;
                            _currentTrigger = index;
                            _remaining = _postSamples - 1;
                            if (_remaining == 0)
                            {
                                CloseSegmentLocked();
                                completed = true;
                            }
                            else
                            {
                                _state = StateFilling;
                            }
                        }
                        break;
                    }
                    case StateFilling:
                        _current[_current.Length - _remaining] = sample;
                        _remaining--;
                        if (_remaining == 0)
                        {
                            CloseSegmentLocked();
                            completed = true;
                        }
                        break;
                    case StateDeadTime:
                        _dead--;
                        if (_dead <= 0)
                        {
                            _trigger.Reset();
                            _state = StateArmed;
                        }
                        break;
                }
                // The pre-ring rolls in EVERY state and absorbs the sample
                // AFTER the trigger check (a full ring holds the `pre`
                // samples BEFORE the current one — the mirror's off-by-one).
                if (_preSamples > 0)
                {
                    if (_preCount == _preSamples)
                    {
                        // R80 (S17a3-02, his V2 audit): O(1) — overwrite the
                        // oldest, advance the head. The old law shifted pre-1
                        // elements PER SAMPLE (O(pre): pre=10k ≈ 80 KB per
                        // sample ≈ 80 GB/s of traffic at 1 MS/s — beyond
                        // memory bandwidth; the collector lagged the live
                        // stream and the source overflowed).
                        _preRing[_preHead] = sample;
                        _preHead = (_preHead + 1) % _preSamples;
                    }
                    else
                    {
                        _preRing[_preCount++] = sample;
                    }
                }
                if (!_finished && _maxSamples > 0 && _examined >= _maxSamples)
                {
                    FinishLocked("budget");
                }
                return completed;
        }

        /// <summary>Stop collecting. A partially filled segment is closed and
        /// KEPT with Complete = false. The reason is echoed in StopReason.</summary>
        public void Stop(string reason)
        {
            lock (_gate)
            {
                if (_finished) return;
                FinishLocked(string.IsNullOrEmpty(reason) ? "stopped" : reason);
            }
        }

        private void CloseSegmentLocked()
        {
            _segments.Add(new AcquisitionSegment(_currentStart, _currentTrigger, _current, true));
            _current = null;
            if (_maxSegments > 0 && _segments.Count >= _maxSegments)
            {
                _finished = true;
                _stopReason = "segments";
                _state = StateDeadTime;   // terminal; never re-armed
                _dead = int.MaxValue;
                return;
            }
            _state = StateDeadTime;
            _dead = _rearmSamples;
            if (_dead == 0)
            {
                _trigger.Reset();
                _state = StateArmed;
            }
        }

        private void FinishLocked(string reason)
        {
            if (_state == StateFilling && _current != null && _current.Length > 0)
            {
                // In StateFilling _remaining >= 1, so `kept` is a strict
                // prefix of the window (and >= pre + 1 >= 1).
                int kept = _current.Length - _remaining;
                var partial = new double[kept];
                Array.Copy(_current, partial, kept);
                _segments.Add(new AcquisitionSegment(_currentStart, _currentTrigger, partial, false));
                _current = null;
            }
            _finished = true;
            _stopReason = reason;
        }
    }
}
