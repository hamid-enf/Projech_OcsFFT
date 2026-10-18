// =====================================================================
// ENF OcsFFT — Core / Signals / DigitalTrigger.cs
// ---------------------------------------------------------------------------
// Stage 4.3b: digital-side triggering — lane edges and bus-pattern matches
// over the 10-bit word stream (one uint per sample step, bits = D0..D9).
//
// Same stateful contract as the analog IStreamTrigger, typed for words:
//     long fireIndex = trigger.Feed(absoluteIndex, word);   // -1 = no fire
// Chunk-invariant by construction; Reset() = honest re-arm.
//
// Semantics (documented + mirror-verified, see DigitalTriggerTests):
//   * DigitalEdgeTrigger — the lane bit's 0->1 / 1->0 transitions
//     (Rising / Falling / Both). The first sample has no previous -> no
//     fire (the analog EdgeTrigger crossing rule, applied to one bit).
//   * BusPatternTrigger — masked comparison (word & mask) vs (value &
//     mask), Equal or NotEqual. Fires when the comparison BECOMES true
//     (previous word false, current true): consecutive matching words
//     fire once. A match already true on the first sample never fires
//     (its entry was not observed) — the same honesty rule as RuntTrigger.
//   * 16-bit domain: lanes 0..15 (D0..D15), value/mask within 0xFFFF —
//     anything wider is rejected with a plain-language error.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A stateful trigger over the digital word stream.</summary>
    public interface IWordStreamTrigger
    {
        long Feed(long index, uint word);
        void Reset();
    }

    /// <summary>Bus-pattern comparison mode.</summary>
    public enum BusPatternMode
    {
        Equal,
        NotEqual
    }

    // --------------------------------------------------------------------
    // Lane edge trigger
    // --------------------------------------------------------------------
    /// <summary>Fires on the selected lane's bit transition (Rising/Falling/Both).</summary>
    public sealed class DigitalEdgeTrigger : IWordStreamTrigger
    {
        private readonly int _lane;
        private readonly TriggerEdge _edge;
        private bool _hasPrev;
        private uint _prev;

        public DigitalEdgeTrigger(int lane, TriggerEdge edge)
        {
            if (lane < 0 || lane >= Enf.OcsFFT.Core.Channels.ChannelCatalog.DigitalInputCount)
            {
                throw new ArgumentException("Lane must be 0.."
                    + (Enf.OcsFFT.Core.Channels.ChannelCatalog.DigitalInputCount - 1)
                    + " (D0..D" + (Enf.OcsFFT.Core.Channels.ChannelCatalog.DigitalInputCount - 1)
                    + "), got " + lane + ".");
            }
            _lane = lane;
            _edge = edge;
        }

        public void Reset()
        {
            _hasPrev = false;
            _prev = 0;
        }

        public long Feed(long index, uint word)
        {
            long result = -1;
            if (_hasPrev)
            {
                uint bit = 1u << _lane;
                bool wasHigh = (_prev & bit) != 0;
                bool isHigh = (word & bit) != 0;
                if (wasHigh != isHigh)
                {
                    if (_edge == TriggerEdge.Rising)
                    {
                        if (!wasHigh && isHigh) result = index;
                    }
                    else if (_edge == TriggerEdge.Falling)
                    {
                        if (wasHigh && !isHigh) result = index;
                    }
                    else
                    {
                        result = index;
                    }
                }
            }
            _prev = word;
            _hasPrev = true;
            return result;
        }
    }

    // --------------------------------------------------------------------
    // Bus pattern trigger
    // --------------------------------------------------------------------
    /// <summary>
    /// Fires when the masked word comparison (word &amp; mask) vs
    /// (value &amp; mask) BECOMES true. Consecutive matches fire once; a
    /// first-sample match never fires (unobserved entry).
    /// </summary>
    public sealed class BusPatternTrigger : IWordStreamTrigger
    {
        private readonly uint _value;
        private readonly uint _mask;
        private readonly BusPatternMode _mode;
        private bool _hasPrev;
        private bool _prevMatch;

        public BusPatternTrigger(uint value, uint mask, BusPatternMode mode)
        {
            if ((value & ~Channels.ChannelCatalog.DigitalInputMask) != 0
                || (mask & ~Channels.ChannelCatalog.DigitalInputMask) != 0)
            {
                throw new ArgumentException("Bus pattern value/mask must stay within the 16-bit bus (0xFFFF).");
            }
            _value = value;
            _mask = mask;
            _mode = mode;
        }

        public void Reset()
        {
            _hasPrev = false;
            _prevMatch = false;
        }

        public long Feed(long index, uint word)
        {
            long result = -1;
            bool match = Matches(word);
            if (_hasPrev && !_prevMatch && match)
            {
                result = index;
            }
            _prevMatch = match;
            _hasPrev = true;
            return result;
        }

        private bool Matches(uint word)
        {
            if (_mode == BusPatternMode.Equal)
            {
                return (word & _mask) == (_value & _mask);
            }
            return (word & _mask) != (_value & _mask);
        }
    }

    // --------------------------------------------------------------------
    // Triggered acquisition over the word stream
    // --------------------------------------------------------------------
    /// <summary>Result of one triggered word capture.</summary>
    public sealed class TriggeredWordResult
    {
        /// <summary>The captured window (pre ++ post); the honest tail when not triggered.</summary>
        public uint[] Window;

        /// <summary>True when the trigger fired and the window is centred on it.</summary>
        public bool Triggered;

        /// <summary>Index of the trigger word inside Window; -1 when not triggered.</summary>
        public int TriggerIndexInWindow;

        /// <summary>Words examined until the trigger (or exhaustion).</summary>
        public long Examined;
    }

    /// <summary>
    /// Cut one window out of the word stream around the first trigger fire
    /// (the proven TriggeredAcquisition structure, typed for words).
    /// </summary>
    /// <summary>R106 (S17b3-03, his V2 audit): the WORD-STREAM SOURCE
    /// contract. The acquisition used to take the CONCRETE
    /// DigitalBusGenerator — no hardware word stream could ever land on
    /// it. Any source that can hand out words in chunks implements this
    /// (the demos today; the hardware digital input the day it exists —
    /// open-list item 5). An empty array is the source's honest end.</summary>
    public interface IWordSource
    {
        /// <summary>Generate the next up-to-<paramref name="count"/> words;
        /// an empty array ends the stream.</summary>
        uint[] Generate(int count);
    }

    public static class TriggeredWordAcquisition
    {
        /// <summary>R106: the source is the INTERFACE (the demos, a canned
        /// list, the hardware stream — the acquisition never knows).</summary>
        public static TriggeredWordResult Capture(
            IWordSource source, IWordStreamTrigger trigger,
            int preTrigger, int postTrigger,
            int chunkSize, Func<bool> cancel)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (trigger == null) throw new ArgumentNullException("trigger");
            if (postTrigger < 1) throw new ArgumentOutOfRangeException("postTrigger");
            if (chunkSize < 1) chunkSize = 1;
            if (preTrigger < 0) preTrigger = 0;

            var result = new TriggeredWordResult
            {
                Window = new uint[0],
                Triggered = false,
                TriggerIndexInWindow = -1,
                Examined = 0
            };

            // Honest re-arm: every capture starts from the trigger's initial state.
            trigger.Reset();

            // R106 (S17b3-02, his V2 audit): the old shape ran two
            // Queue<uint> rings (an Enqueue/Dequeue pair per word). THE
            // RING LAW: circular arrays (head/count), zero allocation in
            // the steady state, the drain in ORDER — the queue semantics
            // exactly (the mirror's every-(pre,post,chunk) equivalence).
            uint[] preBuf = new uint[Math.Max(1, preTrigger)];
            int preHead = 0, preCount = 0;
            uint[] tailBuf = new uint[Math.Max(1, preTrigger + postTrigger)];
            int tailHead = 0, tailCount = 0;
            long examined = 0;

            while (true)
            {
                if (cancel != null && cancel()) break;

                uint[] chunk = source.Generate(chunkSize);
                if (chunk.Length == 0) break;

                foreach (uint word in chunk)
                {
                    RingPush(tailBuf, ref tailHead, ref tailCount,
                        preTrigger + postTrigger, word);
                }

                int local = -1;
                for (int i = 0; i < chunk.Length; i++)
                {
                    if (trigger.Feed(examined + i, chunk[i]) >= 0)
                    {
                        local = i;
                        break;
                    }
                }

                if (local < 0)
                {
                    foreach (uint word in chunk)
                    {
                        RingPush(preBuf, ref preHead, ref preCount, preTrigger, word);
                    }
                    examined += chunk.Length;
                    continue;
                }

                // ---- Trigger found at absolute index examined + local.

                if (local > 0)
                {
                    for (int i = 0; i < local; i++)
                    {
                        RingPush(preBuf, ref preHead, ref preCount, preTrigger, chunk[i]);
                    }
                }

                var window = new List<uint>(preTrigger + postTrigger);
                RingDrain(preBuf, preHead, preCount, window);
                int triggerIndexInWindow = window.Count;
                for (int i = local; i < chunk.Length && window.Count < preTrigger + postTrigger; i++)
                {
                    window.Add(chunk[i]);
                }
                while (window.Count < preTrigger + postTrigger)
                {
                    if (cancel != null && cancel()) break;
                    uint[] next = source.Generate(chunkSize);
                    if (next.Length == 0) break; // exhausted — honest short post
                    for (int i = 0; i < next.Length && window.Count < preTrigger + postTrigger; i++)
                    {
                        window.Add(next[i]);
                    }
                }

                result.Window = window.ToArray();
                result.Triggered = true;
                result.TriggerIndexInWindow = triggerIndexInWindow;
                result.Examined = examined + local + 1;
                return result;
            }

            var tailOut = new List<uint>(tailCount);
            RingDrain(tailBuf, tailHead, tailCount, tailOut);
            result.Window = tailOut.ToArray();
            result.Examined = examined;
            return result;
        }

        /// <summary>R106: the circular-array ring — push overwrites the
        /// oldest when full; capacity 0 keeps nothing (the queue's own
        /// semantics, allocation-free).</summary>
        private static void RingPush(uint[] buffer, ref int head, ref int count,
            int capacity, uint word)
        {
            if (capacity <= 0) return;
            if (count < capacity)
            {
                buffer[(head + count) % capacity] = word;
                count++;
            }
            else
            {
                buffer[head] = word;
                head = (head + 1) % capacity;
            }
        }

        /// <summary>R106: drain the ring IN ORDER (oldest first).</summary>
        private static void RingDrain(uint[] buffer, int head, int count, List<uint> into)
        {
            for (int i = 0; i < count; i++)
            {
                into.Add(buffer[(head + i) % buffer.Length]);
            }
        }
    }
}
