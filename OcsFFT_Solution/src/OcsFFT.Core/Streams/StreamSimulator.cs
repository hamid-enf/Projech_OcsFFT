// =====================================================================
// ENF OcsFFT — Core / Streams / StreamSimulator.cs
// ---------------------------------------------------------------------------
// Stage 8.1: the synthetic real-time stream harness. A deterministic,
// virtual-time producer of framed bytes with fault knobs — the test bed
// for the Phase 8 hardening stages and the dry run of the Phase 9
// transport protocol.
//
// Determinism: event times follow fixed schedules (frames every 1/fps,
// gaps and disconnects on their own cycles); the seeded Random draws
// payload content and fault dice in a fixed per-frame order. Two
// simulators with the same config emit byte-identical event streams no
// matter how the consumer POLLS AdvanceTo (one call or a thousand).
//
// Fault model (per generated frame, drawn in this order):
//   drop      — the frame is never emitted (its sequence number is
//               consumed, so the receiver sees the gap);
//   corrupt   — one random bit of the ENCODED frame flips (any byte,
//               magic included — exercises both the checksum and the
//               resync paths of FrameDecoder);
//   duplicate — the frame is emitted twice;
//   reorder   — the frame is held and emitted AFTER the next emitted
//               frame (adjacent swap; a held frame is not also
//               duplicated — one fault per frame).
// Gaps and disconnect windows simply skip the frames whose time falls
// inside them (the receiver sees silence).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Streams
{
    /// <summary>The simulator knobs (all rates are probabilities, 0..1).</summary>
    public sealed class StreamSimulatorConfig
    {
        public int Seed = 1;
        public double FramesPerSecond = 50.0;
        public int PayloadMin = 4;
        public int PayloadMax = 32;
        public int FrameType = 0x0A;
        public double GapEverySeconds;          // 0 = never
        public double GapSeconds;
        public double DisconnectEverySeconds;   // 0 = never
        public double DisconnectForSeconds;
        public double CorruptRate;
        public double DuplicateRate;
        public double DropRate;
        public double ReorderRate;

        public StreamSimulatorConfig Clone()
        {
            return (StreamSimulatorConfig)MemberwiseClone();
        }
    }

    /// <summary>One simulated arrival: a framed byte burst or a control event.</summary>
    public sealed class SimulatedEvent
    {
        public readonly double AtSeconds;
        /// <summary>The frame's WIRE sequence number, 0..65535 — it wraps at
        /// 65,536 (-1 for control events).</summary>
        public readonly int Sequence;
        /// <summary>The encoded frame bytes (null for control events).</summary>
        public readonly byte[] FrameBytes;
        public readonly bool IsDisconnect;
        public readonly bool IsReconnect;
        public readonly bool IsCorrupted;
        public readonly bool IsDuplicate;
        public readonly bool IsReordered;

        internal SimulatedEvent(double atSeconds, int sequence, byte[] frameBytes,
            bool isDisconnect, bool isReconnect, bool isCorrupted,
            bool isDuplicate, bool isReordered)
        {
            AtSeconds = atSeconds;
            Sequence = sequence;
            FrameBytes = frameBytes;
            IsDisconnect = isDisconnect;
            IsReconnect = isReconnect;
            IsCorrupted = isCorrupted;
            IsDuplicate = isDuplicate;
            IsReordered = isReordered;
        }
    }

    /// <summary>
    /// Deterministic virtual-time stream producer. AdvanceTo drains every
    /// event with time &lt;= the argument exactly once, in time order.
    /// </summary>
    public sealed class StreamSimulator
    {
        private readonly StreamSimulatorConfig _config;
        private readonly Random _rng;
        private long _frameIndex;   // R86: EXACT frame times = index / fps
        private double _nextDisconnectAt;
        private double _reconnectAt;
        private int _sequence;
        private SimulatedEvent _reorderPending;

        /// <summary>Frame events emitted so far (duplicates count individually).</summary>
        public long FramesEmitted { get; private set; }

        public StreamSimulator(StreamSimulatorConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            // R19/V2 S2-10: NaN fails every < and > comparison — the
            // negated forms reject it (a NaN FramesPerSecond used to
            // spin AdvanceTo forever; a NaN rate slipped past the range
            // check).
            if (!(config.FramesPerSecond > 0))
            {
                throw new ValidationError("FramesPerSecond must be > 0");
            }
            if (!(config.PayloadMin >= 0) || config.PayloadMax > FrameCodec.MaxPayload
                || config.PayloadMin > config.PayloadMax)
            {
                throw new ValidationError("PayloadMin/PayloadMax out of range");
            }
            ValidateRate("CorruptRate", config.CorruptRate);
            ValidateRate("DuplicateRate", config.DuplicateRate);
            ValidateRate("DropRate", config.DropRate);
            ValidateRate("ReorderRate", config.ReorderRate);
            if (!(config.GapEverySeconds >= 0) || !(config.GapSeconds >= 0)
                || !(config.DisconnectEverySeconds >= 0) || !(config.DisconnectForSeconds >= 0))
            {
                throw new ValidationError("gap/disconnect timings must be >= 0");
            }
            _config = config.Clone();
            _rng = new Random(config.Seed);
            _frameIndex = 0;
            _nextDisconnectAt = config.DisconnectEverySeconds > 0
                ? config.DisconnectEverySeconds
                : double.PositiveInfinity;
            _reconnectAt = double.PositiveInfinity;
        }

        private static void ValidateRate(string name, double rate)
        {
            // R19/V2 S2-10: NaN passes "rate < 0 || rate > 1" (both false) —
            // the negated conjunctive form rejects it with the same name.
            if (!(rate >= 0.0 && rate <= 1.0))
            {
                throw new ValidationError(name + " must be within 0..1");
            }
        }

        /// <summary>
        /// Drain every event up to (and including) toSeconds, in time order.
        /// Safe to call with any polling pattern — the schedule is absolute.
        /// R86: frame times are the EXACT index / fps (no accumulation
        /// drift), and control events WIN time ties (a disconnect at t
        /// silences the frame at t; a reconnect at t is live for it).
        /// </summary>
        public List<SimulatedEvent> AdvanceTo(double toSeconds)
        {
            var events = new List<SimulatedEvent>();
            while (true)
            {
                // R86: EXACT frame time — index / fps rounds ONCE. The old
                // `_nextFrameAt += step` accumulation drifted (20 x 0.1 ->
                // 2.0000000000000004; 500 x 0.02 -> 9.999999999999876) and
                // flipped which boundary frames AdvanceTo includes — ENF's
                // run caught it as 501 != 500.
                double frameAt = _frameIndex / _config.FramesPerSecond;
                double controlAt = Math.Min(_nextDisconnectAt, _reconnectAt);
                // R86: control events WIN time ties.
                if (controlAt <= frameAt)
                {
                    if (controlAt > toSeconds) break;
                    if (controlAt == _nextDisconnectAt)
                    {
                        events.Add(new SimulatedEvent(controlAt, -1, null, true, false, false, false, false));
                        _reconnectAt = controlAt + _config.DisconnectForSeconds;
                        _nextDisconnectAt += _config.DisconnectEverySeconds;
                    }
                    else
                    {
                        events.Add(new SimulatedEvent(controlAt, -1, null, false, true, false, false, false));
                        _reconnectAt = double.PositiveInfinity;
                    }
                }
                else
                {
                    if (frameAt > toSeconds) break;
                    EmitFrameAt(frameAt, events);
                    _frameIndex++;
                }
            }
            return events;
        }

        private void EmitFrameAt(double atSeconds, List<SimulatedEvent> events)
        {
            if (InGap(atSeconds)) return;
            // Disconnected: silence until the reconnect instant (half-open).
            if (_reconnectAt != double.PositiveInfinity && atSeconds < _reconnectAt) return;

            int length = _rng.Next(_config.PayloadMin, _config.PayloadMax + 1);
            var payload = new byte[length];
            _rng.NextBytes(payload);
            // R91: the wire sequence is a 16-bit field — it WRAPS at 65,536
            // (the stream's policy, like TCP/HDLC). The codec rightly refuses
            // raw counters > 65535 (programmer error at the encode boundary),
            // and ENF's soak run crashed at frame 65,536 of a million: the
            // simulator was passing its raw counter. The internal _sequence
            // keeps counting (drop-consumes-seq semantics unchanged); only
            // the WIRE value wraps.
            int wireSequence = _sequence % 65536;
            byte[] frame = FrameCodec.Encode(_config.FrameType, wireSequence, payload);

            // Fault dice — fixed draw order, independent of the polling pattern.
            if (_rng.NextDouble() < _config.DropRate)
            {
                _sequence++;   // the sequence is consumed: the gap is visible
                return;
            }
            bool corrupted = false;
            if (_rng.NextDouble() < _config.CorruptRate)
            {
                int byteIndex = _rng.Next(frame.Length);
                int bit = _rng.Next(8);
                frame[byteIndex] ^= (byte)(1 << bit);
                corrupted = true;
            }
            bool duplicate = _rng.NextDouble() < _config.DuplicateRate;
            bool reorder = _rng.NextDouble() < _config.ReorderRate;

            var frameEvent = new SimulatedEvent(atSeconds, wireSequence, frame,
                false, false, corrupted, false, false);
            _sequence++;

            if (_reorderPending != null)
            {
                // A held frame is waiting: this frame goes first, then the held one.
                events.Add(frameEvent);
                FramesEmitted++;
                if (duplicate)
                {
                    events.Add(new SimulatedEvent(atSeconds, frameEvent.Sequence, frame,
                        false, false, corrupted, true, false));
                    FramesEmitted++;
                }
                SimulatedEvent held = _reorderPending;
                _reorderPending = null;
                events.Add(new SimulatedEvent(atSeconds, held.Sequence, held.FrameBytes,
                    false, false, held.IsCorrupted, false, true));
                FramesEmitted++;
                return;
            }
            if (reorder)
            {
                _reorderPending = frameEvent;   // one fault per frame: no duplicate stack
                return;
            }
            events.Add(frameEvent);
            FramesEmitted++;
            if (duplicate)
            {
                events.Add(new SimulatedEvent(atSeconds, frameEvent.Sequence, frame,
                    false, false, corrupted, true, false));
                FramesEmitted++;
            }
        }

        private bool InGap(double atSeconds)
        {
            if (_config.GapEverySeconds <= 0) return false;
            double cycle = _config.GapEverySeconds + _config.GapSeconds;
            double phase = atSeconds % cycle;
            return phase >= _config.GapEverySeconds
                && phase < _config.GapEverySeconds + _config.GapSeconds;
        }
    }
}
