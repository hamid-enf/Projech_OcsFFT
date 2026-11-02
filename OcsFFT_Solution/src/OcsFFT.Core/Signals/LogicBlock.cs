// =====================================================================
// ENF OcsFFT — Core / Signals / LogicBlock.cs
// ---------------------------------------------------------------------------
// R160 (the last big gap: the Logic Analyzer's real source). The firmware's
// logic engine answers LOGIC_BLOCK with a RUN-LENGTH block:
//
//   [seq u16][flags u8][first u32][samples u32][rate u32][pairs u16]
//   then pairs x (offset u16, word u16)                      — all LE
//
// `offset` is inside the block (the u16 is plenty for 240 pairs); `first` is
// the absolute sample the block starts at, so a deep record never wraps a
// 16-bit field. Flags bit 0 = the run-length law; a future flag may carry a
// raw block, and an unknown flag is REFUSED here rather than mis-read.
//
// This file is the host's half of the wire — the mirror (mirror_r160) builds
// blocks with the SAME laws from the C source, so a disagreement shows up
// before a board is plugged in.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The block header (the numbers before the pairs).</summary>
    public sealed class LogicBlockHeader
    {
        public int Seq;
        public int Flags;
        public uint First;
        public uint Samples;
        public uint RateHz;
        public int Pairs;

        public bool IsRunLength { get { return (Flags & 0x01) != 0; } }
    }

    /// <summary>A parsed block: its header and its (offset, word) pairs.</summary>
    public sealed class LogicBlock
    {
        /// <summary>17 bytes of header (the firmware's ENF_LOGIC_BLOCK_HEADER).</summary>
        public const int HeaderBytes = 17;
        /// <summary>The firmware's UART LOGIC_BLOCK pair ceiling (17 + 240*4 = 977 &lt; 1024).</summary>
        public const int MaxPairs = 240;
        /// <summary>R186a: the firmware's autonomous UDP EvLogicStream pair ceiling
        /// (ENF_LOGIC_STREAM_MAX_PAIRS = 340; 7 + 17 + 340*4 = 1384 &lt; 1440-byte UDP payload).</summary>
        public const int MaxStreamPairs = 340;
        public const int FlagRunLength = 0x01;

        public readonly LogicBlockHeader Header;
        /// <summary>The pairs in block order (offset inside the block).</summary>
        public List<KeyValuePair<ushort, ushort>> Pairs { get; private set; } =
            new List<KeyValuePair<ushort, ushort>>();

        private LogicBlock(LogicBlockHeader header)
        {
            Header = header;
        }

        /// <summary>Parse a LOGIC_BLOCK response payload (enforces the 240-pair UART ceiling).</summary>
        public static LogicBlock Parse(byte[] payload)
        {
            return Parse(payload, MaxPairs);
        }

        /// <summary>Parse a LOGIC_BLOCK or EvLogicStream payload up to <paramref name="maxPairs"/> pairs.
        /// A short or self-contradictory block throws with the byte count named — the
        /// transport turns that into its own honest error.</summary>
        public static LogicBlock Parse(byte[] payload, int maxPairs)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            if (maxPairs < 1) throw new ArgumentOutOfRangeException("maxPairs");
            if (payload.Length < HeaderBytes)
            {
                throw new ArgumentException("A logic block needs at least " + HeaderBytes
                    + " header bytes, got " + payload.Length + ".");
            }
            var header = new LogicBlockHeader
            {
                Seq = payload[0] | (payload[1] << 8),
                Flags = payload[2],
                First = (uint)(payload[3] | (payload[4] << 8) | (payload[5] << 16) | (payload[6] << 24)),
                Samples = (uint)(payload[7] | (payload[8] << 8) | (payload[9] << 16) | (payload[10] << 24)),
                RateHz = (uint)(payload[11] | (payload[12] << 8) | (payload[13] << 16) | (payload[14] << 24)),
                Pairs = payload[15] | (payload[16] << 8)
            };
            if (header.Pairs < 0 || header.Pairs > maxPairs)
            {
                throw new ArgumentException("A logic block carries at most " + maxPairs
                    + " pairs, the header says " + header.Pairs + ".");
            }
            if (header.RateHz == 0)
            {
                throw new ArgumentException("A logic block needs a non-zero sample rate.");
            }
            long need = (long)HeaderBytes + (long)header.Pairs * 4;
            if (payload.Length < need)
            {
                throw new ArgumentException("The logic block is cut: " + header.Pairs
                    + " pairs need " + need + " bytes, the payload holds " + payload.Length + ".");
            }
            var block = new LogicBlock(header);
            int at = HeaderBytes;
            for (int i = 0; i < header.Pairs; i++)
            {
                ushort offset = (ushort)(payload[at] | (payload[at + 1] << 8));
                ushort word = (ushort)(payload[at + 2] | (payload[at + 3] << 8));
                block.Pairs.Add(new KeyValuePair<ushort, ushort>(offset, word));
                at += 4;
            }
            // Validate before returning to a transport that may commit the
            // sequence and sample index. A malformed run must not become
            // fabricated levels or advance the stream cursor.
            block.ValidateRle();
            return block;
        }

        private void ValidateRle()
        {
            if (!Header.IsRunLength || (Header.Flags & ~FlagRunLength) != 0)
                throw new ArgumentException("Unsupported logic block flags; only the known RLE format is readable.");
            if (Header.RateHz == 0)
                throw new ArgumentException("A logic block needs a non-zero sample rate.");
            if (Header.Samples > int.MaxValue)
                throw new ArgumentException("Logic block sample count exceeds the representable expansion length.");
            if (Header.Pairs != Pairs.Count)
                throw new ArgumentException("Logic block pair count does not match its data.");
            if (Header.Samples == 0 && Pairs.Count == 0) return;
            if (Header.Samples == 0 || Pairs.Count == 0 || Pairs[0].Key != 0)
                throw new ArgumentException("A nonempty RLE block requires a first value at offset zero.");
            int previous = -1;
            for (int i = 0; i < Pairs.Count; i++)
            {
                int offset = Pairs[i].Key;
                if (offset <= previous || (uint)offset >= Header.Samples)
                    throw new ArgumentException("Logic RLE offsets must increase strictly within the sample span.");
                previous = offset;
            }
        }

        /// <summary>Expand the run-length pairs into a full span of words
        /// (length = Samples). A block that is not run-length is refused —
        /// a raw block needs a flag law this build does not have yet.</summary>
        public ushort[] Expand()
        {
            // Header and Pairs are public/mutable for existing consumers, so
            // repeat the same structural validation before allocating/using them.
            ValidateRle();
            int count = (int)Header.Samples;
            var words = new ushort[count];
            if (Pairs.Count == 0) return words;
            int at = 0;
            ushort value = Pairs[0].Value;
            for (int p = 0; p < Pairs.Count; p++)
            {
                int until = p + 1 < Pairs.Count ? Pairs[p + 1].Key : count;
                if (until > count) until = count;
                if (p == 0) value = Pairs[0].Value;
                else value = Pairs[p].Value;
                for (int i = at; i < until; i++)
                {
                    words[i] = value;
                }
                at = until;
                if (at >= count) break;
            }
            // the tail keeps the last pair's level (a partial block is the
            // port's honest cut, not missing data)
            for (int i = at; i < count; i++)
            {
                words[i] = value;
            }
            return words;
        }

        /// <summary>Frame a block exactly as the firmware does (17-byte header
        /// + pairs). The self-test parses what this writes: parser and framer
        /// cannot disagree without a red card.</summary>
        public static byte[] BuildBlock(int seq, int flags, uint first, uint samples,
            uint rateHz, IList<KeyValuePair<ushort, ushort>> pairs)
        {
            if (pairs == null) throw new ArgumentNullException("pairs");
            if (pairs.Count > MaxPairs)
            {
                throw new ArgumentOutOfRangeException("pairs", "A block carries at most " + MaxPairs + " pairs.");
            }
            var buffer = new byte[HeaderBytes + pairs.Count * 4];
            buffer[0] = (byte)(seq & 0xFF); buffer[1] = (byte)((seq >> 8) & 0xFF);
            buffer[2] = (byte)(flags & 0xFF);
            Write32(buffer, 3, first);
            Write32(buffer, 7, samples);
            Write32(buffer, 11, rateHz);
            buffer[15] = (byte)(pairs.Count & 0xFF); buffer[16] = (byte)((pairs.Count >> 8) & 0xFF);
            int at = HeaderBytes;
            for (int i = 0; i < pairs.Count; i++)
            {
                buffer[at] = (byte)(pairs[i].Key & 0xFF); buffer[at + 1] = (byte)((pairs[i].Key >> 8) & 0xFF);
                buffer[at + 2] = (byte)(pairs[i].Value & 0xFF); buffer[at + 3] = (byte)((pairs[i].Value >> 8) & 0xFF);
                at += 4;
            }
            return buffer;
        }

        /// <summary>Compaction — the firmware's law: the first sample, then
        /// every change, with the offset counted INSIDE the block.</summary>
        public static List<KeyValuePair<ushort, ushort>> Compact(ushort[] words)
        {
            return CompactMasked(words, 0xFFFF);
        }

        /// <summary>R189: active-lane-masked RLE compaction (mirrors firmware
        /// ENF_LogicCompactMasked so toggling disabled lanes never fracture runs).</summary>
        public static List<KeyValuePair<ushort, ushort>> CompactMasked(ushort[] words, ushort laneMask)
        {
            var pairs = new List<KeyValuePair<ushort, ushort>>();
            if (words == null || words.Length == 0) return pairs;
            ushort mask = laneMask != 0 ? laneMask : (ushort)0xFFFF;
            ushort prev = (ushort)(words[0] & mask);
            pairs.Add(new KeyValuePair<ushort, ushort>(0, prev));
            for (int i = 1; i < words.Length; i++)
            {
                ushort here = (ushort)(words[i] & mask);
                if (here != prev)
                {
                    pairs.Add(new KeyValuePair<ushort, ushort>((ushort)i, here));
                    prev = here;
                }
            }
            return pairs;
        }

        private static void Write32(byte[] buffer, int at, uint value)
        {
            buffer[at] = (byte)(value & 0xFF);
            buffer[at + 1] = (byte)((value >> 8) & 0xFF);
            buffer[at + 2] = (byte)((value >> 16) & 0xFF);
            buffer[at + 3] = (byte)((value >> 24) & 0xFF);
        }

        /// <summary>The request payload for LOGIC_BLOCK (6 bytes).</summary>
        public static byte[] BuildRequest(uint from, int pairs)
        {
            if (pairs < 1) pairs = 1;
            if (pairs > MaxPairs) pairs = MaxPairs;
            var payload = new byte[6];
            payload[0] = (byte)(from & 0xFF);
            payload[1] = (byte)((from >> 8) & 0xFF);
            payload[2] = (byte)((from >> 16) & 0xFF);
            payload[3] = (byte)((from >> 24) & 0xFF);
            payload[4] = (byte)(pairs & 0xFF);
            payload[5] = (byte)((pairs >> 8) & 0xFF);
            return payload;
        }

        /// <summary>The SET_LOGIC payload: rate, depth, trigger, pre — the
        /// four TLVs the firmware parses (tags 0x50..0x53).</summary>
        public static byte[] BuildConfig(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups = LogicLaws.GroupBoth)
        {
            return BuildConfig(rateHz, depth, triggerMask, triggerValue, preSamples, groups, false);
        }

        /// <summary>R187: Max-Performance-aware SET_LOGIC builder — validates
        /// against LogicLaws.ExplainMode (10 MS/s normal, 20 MS/s when maxPerf
        /// is active) and appends TLV 0x58 (TagLogicMaxPerf = 1) when maxPerf is true.</summary>
        public static byte[] BuildConfig(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups, bool maxPerf)
        {
            // Keep the original canonical payload for direct legacy callers.
            // Omitting the TLV retains the device's existing mask.
            return BuildConfigCore(rateHz, depth, triggerMask, triggerValue, preSamples,
                groups, maxPerf, 0xFFFF, false);
        }

        /// <summary>SET_LOGIC with an explicit active RLE mask. Even 0xFFFF
        /// must be sent: omitted TLVs leave the previous device mask intact.</summary>
        public static byte[] BuildConfig(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups, bool maxPerf, ushort laneMask)
        {
            return BuildConfigCore(rateHz, depth, triggerMask, triggerValue, preSamples,
                groups, maxPerf, laneMask, true);
        }

        private static byte[] BuildConfigCore(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups, bool maxPerf, ushort laneMask, bool includeLaneMask)
        {
            // The protocol rejects TLV 0x5A = 0; omitting it would silently
            // retain or restore a nonzero mask. Refuse rather than misrepresent
            // an all-off selection as a valid hardware capture.
            if (laneMask == 0)
                throw new ArgumentOutOfRangeException("laneMask", "At least one logic lane must be enabled.");
            string refusal = LogicLaws.ExplainMode(rateHz, depth, triggerMask, triggerValue,
                preSamples, groups, maxPerf);
            if (refusal.Length != 0)
            {
                throw new ArgumentException("SET_LOGIC refused: " + refusal + ".");
            }
            var payload = new List<byte>();
            payload.Add(0x50); payload.Add(4);
            payload.Add((byte)(rateHz & 0xFF)); payload.Add((byte)((rateHz >> 8) & 0xFF));
            payload.Add((byte)((rateHz >> 16) & 0xFF)); payload.Add((byte)((rateHz >> 24) & 0xFF));
            payload.Add(0x51); payload.Add(4);
            payload.Add((byte)(depth & 0xFF)); payload.Add((byte)((depth >> 8) & 0xFF));
            payload.Add((byte)((depth >> 16) & 0xFF)); payload.Add((byte)((depth >> 24) & 0xFF));
            payload.Add(0x52); payload.Add(4);
            payload.Add((byte)(triggerMask & 0xFF)); payload.Add((byte)((triggerMask >> 8) & 0xFF));
            payload.Add((byte)(triggerValue & 0xFF)); payload.Add((byte)((triggerValue >> 8) & 0xFF));
            payload.Add(0x53); payload.Add(2);
            payload.Add((byte)(preSamples & 0xFF)); payload.Add((byte)((preSamples >> 8) & 0xFF));
            payload.Add(0x56); payload.Add(1);          // R161: the capture groups
            payload.Add((byte)(groups & 0xFF));
            if (maxPerf)
            {
                payload.Add(0x58); payload.Add(1);      // R187: inline TagLogicMaxPerf = 1
                payload.Add(1);
            }
            if (includeLaneMask)
            {
                payload.Add(0x5A); payload.Add(2);      // R189: active RLE lane bitmask
                payload.Add((byte)(laneMask & 0xFF));
                payload.Add((byte)((laneMask >> 8) & 0xFF));
            }
            return payload.ToArray();
        }
    }
}
