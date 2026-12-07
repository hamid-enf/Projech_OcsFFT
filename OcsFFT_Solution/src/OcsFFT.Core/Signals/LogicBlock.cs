// =====================================================================
// ENF OcsFFT — Core / Signals / LogicBlock.cs
// ---------------------------------------------------------------------------
// R160 (the last big gap: the Logic Analyzer's real source). The firmware's
// logic engine answers LOGIC_BLOCK with a RUN-LENGTH block:
//
//   [seq u16][flags u8][first u32][samples u32][rate u32][pairs u16]
//   then pairs x (offset u16, word u16)                      — all LE
//
// `offset` is inside the block and is limited to u16; pair count alone does
// not bound a long quiet run. Cut before a transition beyond 65535 and start
// a new block at that sample. `first` carries the absolute u32 start (whose
// own wrap still requires separate session/index handling). Flags bit 0 =
// the run-length law; a future flag may carry a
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
    /// <summary>Hardware GPIO PUPDR input bias per logic lane (2 bits per lane on the wire).</summary>
    public enum LogicPullMode : byte
    {
        Floating = 0,
        PullUp = 1,
        PullDown = 2
    }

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

        /// <summary>R604: the block carries a PACKED sample stream rather
        /// than run-length pairs. The board measures both encodings of the
        /// same block and sends the smaller, so this flag is a measurement,
        /// not a mode the user has to choose.</summary>
        public bool IsPacked { get { return (Flags & 0x02) != 0; } }

        /// <summary>R604: the lanes the packed body carries (packed blocks
        /// only). Zero on a run-length block.</summary>
        public int LaneMask;

        /// <summary>R604: bits per packed sample = popcount(LaneMask).</summary>
        public int PackedBits;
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
        /// <summary>R705 (LA acquisition audit m-1/m-2): the most samples one
        /// block may claim.
        ///
        /// An RLE block's sample count is NOT coupled to its payload size the
        /// way a packed block's is. A packed body must actually be present --
        /// <c>ReadPackedBody</c> requires <c>PackedBytes(Samples, bits)</c>
        /// bytes -- but run-length pairs are tiny and independent, so a
        /// seventeen-byte header carrying ONE pair could claim any count up to
        /// int.MaxValue and <c>Expand()</c> would allocate it: a four-gigabyte
        /// ushort[] from twenty-one bytes on the wire.
        ///
        /// The board cannot produce that. Both firmware legs bound the count:
        /// the push leg caps it with <c>room = 65535u - samples</c> in
        /// port_logic_stream_peek_rle, and the poll leg at
        /// ENF_LOGIC_BLOCK_SCAN_MAX = 8192. The audit's own observed maxima
        /// were 36 000 (push) and 600 (poll). So the ceiling costs nothing a
        /// real capture uses, and turns a corrupt or hostile sender from an
        /// allocation into a refusal -- which is the residual exposure m-2
        /// named and left open.</summary>
        public const int MaxBlockSamples = 65535;
        public const int FlagRunLength = 0x01;
        public const int FlagPacked = 0x02;

        /// <summary>R604: a packed block's header is three bytes longer —
        /// the lane mask and the width ride with it, so the host never has
        /// to remember which mask was in force when a block was built.</summary>
        public const int PackedHeaderBytes = 20;

        /// <summary>R604: the packed body, LSB-first, `PackedBits` bits per
        /// sample. Null on a run-length block.</summary>
        public byte[] PackedBody;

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
            if (header.IsPacked)
            {
                // R604 — the packed flavour. `pairs` is zero on the wire so
                // a pre-R604 reader sees a well-formed EMPTY block instead
                // of reading the body as garbage pairs, and the unknown flag
                // bit makes it refuse by name rather than draw nonsense.
                if (payload.Length < PackedHeaderBytes)
                {
                    throw new ArgumentException("A packed logic block needs "
                        + PackedHeaderBytes + " header bytes; the payload holds "
                        + payload.Length + ".");
                }
                header.LaneMask = payload[17] | (payload[18] << 8);
                header.PackedBits = payload[19];
                block.ReadPackedBody(payload);
                return block;
            }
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
            // R705: and the transport's own ceiling, because nothing else
            // bounds an RLE block's length against its payload.
            if (Header.Samples > MaxBlockSamples)
                throw new ArgumentException("A logic block claims " + Header.Samples
                    + " samples; the wire carries at most " + MaxBlockSamples
                    + " per block, so this header did not come from the board.");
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

        /// <summary>R604: read and validate a packed block's body.</summary>
        private void ReadPackedBody(byte[] payload)
        {
            if ((Header.Flags & ~(FlagRunLength | FlagPacked)) != 0)
                throw new ArgumentException("Unsupported logic block flags; this build reads the run-length and packed formats only.");
            if (Header.RateHz == 0)
                throw new ArgumentException("A logic block needs a non-zero sample rate.");
            if (Header.Samples > int.MaxValue)
                throw new ArgumentException("Logic block sample count exceeds the representable expansion length.");
            // R705: the packed path was already bounded -- the body bytes must
            // be present below -- but the two encodings come off the same emit
            // path with the same ceiling, so they answer to the same law.
            if (Header.Samples > MaxBlockSamples)
                throw new ArgumentException("A logic block claims " + Header.Samples
                    + " samples; the wire carries at most " + MaxBlockSamples
                    + " per block, so this header did not come from the board.");
            if (Header.LaneMask == 0 || Header.PackedBits <= 0 || Header.PackedBits > 16)
                throw new ArgumentException("A packed logic block needs a lane mask and a 1..16 bit width.");
            if (LogicLaws.LaneBits(Header.LaneMask) != Header.PackedBits)
                throw new ArgumentException("The packed width " + Header.PackedBits
                    + " does not match its lane mask 0x"
                    + Header.LaneMask.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)
                    + " — the block would decode onto the wrong pins.");
            int need = LogicLaws.PackedBytes((int)Header.Samples, Header.PackedBits);
            if (payload.Length - PackedHeaderBytes < need)
                throw new ArgumentException("The packed logic block is cut: "
                    + Header.Samples + " samples need " + need + " bytes, the payload holds "
                    + (payload.Length - PackedHeaderBytes) + ".");
            PackedBody = new byte[need];
            Array.Copy(payload, PackedHeaderBytes, PackedBody, 0, need);
        }

        /// <summary>R604: expand a packed body back to canonical lane words.
        /// A lane outside the mask reads zero — the same law an un-captured
        /// group already obeys, so a lane nobody sampled is a flat low line
        /// and never a level the user might believe.</summary>
        public ushort[] ExpandPacked()
        {
            if (!Header.IsPacked || PackedBody == null)
                throw new ArgumentException("This block does not carry a packed body.");
            int count = (int)Header.Samples;
            int bits = Header.PackedBits;
            var words = new ushort[count];
            int acc = 0;
            int held = 0;
            int at = 0;
            for (int i = 0; i < count; i++)
            {
                while (held < bits)
                {
                    int b = at < PackedBody.Length ? PackedBody[at] : 0;
                    at++;
                    acc |= b << held;
                    held += 8;
                }
                int v = acc & ((1 << bits) - 1);
                acc >>= bits;
                held -= bits;
                words[i] = LogicLaws.ExpandLanes((ushort)v, Header.LaneMask);
            }
            return words;
        }

        /// <summary>R604: the samples of this block whatever its encoding —
        /// the one door the rest of the app uses, so nothing downstream has
        /// to know which wire the board chose.</summary>
        public ushort[] ExpandAny()
        {
            return Header.IsPacked ? ExpandPacked() : Expand();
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
            // R705 (LA acquisition audit m-1): there is no tail left to fill,
            // and the loop that used to be here could never run.
            //
            // m-1 reads this method as "fills the tail with the last pair's
            // level when the pairs do not cover Samples", and points at that
            // loop. The stretch is real -- the last run DOES reach Samples
            // however far the pairs describe -- but it happens above, in the
            // final iteration: `until` is `count` when p is the last pair, so
            // `at` is `count` before the loop exits. ValidateRle guarantees
            // the rest (Pairs[0].Key == 0, offsets strictly increasing and all
            // below Samples, and Samples == 0 only with no pairs), so the loop
            // is entered with count >= 1 and leaves with at == count every
            // time. Exhausting every valid block up to eight samples found 219
            // of them and not one where the old tail loop executed.
            //
            // What actually made the stretch dangerous was that Samples had no
            // ceiling: see MaxBlockSamples. The length is now bounded by the
            // wire, so the run that reaches the end is one the board could
            // have sent.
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

        /// <summary>R189: active-lane-masked RLE compaction. A transition
        /// beyond u16 cannot fit in one block and is refused rather than
        /// silently wrapping; use CompactMaskedPrefix to continue in blocks.</summary>
        public static List<KeyValuePair<ushort, ushort>> CompactMasked(ushort[] words, ushort laneMask)
        {
            if (words == null || words.Length == 0) return new List<KeyValuePair<ushort, ushort>>();
            int covered;
            List<KeyValuePair<ushort, ushort>> pairs = CompactMaskedPrefix(
                words, 0, words.Length, laneMask, int.MaxValue, out covered);
            if (covered != words.Length)
                throw new ArgumentException("A logic transition exceeds the u16 block offset; compact prefixes into separate blocks.", "words");
            return pairs;
        }

        /// <summary>Compact a representable prefix. `covered` is the exact
        /// number of consumed samples; resume at start + covered. A cut occurs
        /// BEFORE the first transition that cannot fit the pair count or u16
        /// offset. Quiet spans may exceed 65536 because they need no offset.
        /// This does not assign absolute indices or split/advance epochs.</summary>
        public static List<KeyValuePair<ushort, ushort>> CompactMaskedPrefix(
            ushort[] words, int start, int count, ushort laneMask, int maxPairs, out int covered)
        {
            if (words == null) throw new ArgumentNullException("words");
            if (start < 0 || start > words.Length) throw new ArgumentOutOfRangeException("start");
            if (count < 0 || count > words.Length - start) throw new ArgumentOutOfRangeException("count");
            if (maxPairs < 1) throw new ArgumentOutOfRangeException("maxPairs");
            var pairs = new List<KeyValuePair<ushort, ushort>>();
            covered = 0;
            ushort mask = laneMask != 0 ? laneMask : (ushort)0xFFFF;
            ushort previous = 0;
            bool have = false;
            for (int i = 0; i < count; i++)
            {
                ushort here = (ushort)(words[start + i] & mask);
                if (have && here == previous) continue;
                if (i > ushort.MaxValue || pairs.Count >= maxPairs)
                {
                    covered = i;
                    return pairs;
                }
                pairs.Add(new KeyValuePair<ushort, ushort>((ushort)i, here));
                previous = here;
                have = true;
            }
            covered = count;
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
        /// against LogicLaws.ExplainMode (through 40 MS/s normal; exact 48 MS/s
        /// requires Max-Perf) and appends TLV 0x58 when maxPerf is true.</summary>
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

        /// <summary>SET_LOGIC with an explicit active RLE mask and per-lane
        /// hardware GPIO PUPDR pull configuration (2 bits per lane).</summary>
        public static byte[] BuildConfig(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups, bool maxPerf,
            ushort laneMask, uint pullCfg, bool forceIncludePull = false)
        {
            return BuildConfigCore(rateHz, depth, triggerMask, triggerValue, preSamples,
                groups, maxPerf, laneMask, true, pullCfg, forceIncludePull || pullCfg != 0u);
        }

        public static uint PackPullConfig(IReadOnlyList<LogicPullMode> modes)
        {
            // F-33: a null mode list used to fall back to 0u (every lane
            // Floating) with no error, indistinguishable from "the user
            // chose Floating everywhere". Refuse instead.
            if (modes == null) throw new ArgumentNullException("modes");
            uint packed = 0u;
            int n = Math.Min(16, modes.Count);
            for (int lane = 0; lane < n; lane++)
            {
                uint m = (uint)modes[lane] & 0x3u;
                if (m == 0x3u) throw new ArgumentOutOfRangeException("modes", "Reserved pull mode 3 is invalid.");
                packed |= (m << (2 * lane));
            }
            return packed;
        }

        public static LogicPullMode UnpackPullMode(uint pullCfg, int lane)
        {
            if (lane < 0 || lane >= 16) return LogicPullMode.Floating;
            uint m = (pullCfg >> (2 * lane)) & 0x3u;
            return m == 1u ? LogicPullMode.PullUp
                 : (m == 2u ? LogicPullMode.PullDown : LogicPullMode.Floating);
        }

        private static byte[] BuildConfigCore(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups, bool maxPerf,
            ushort laneMask, bool includeLaneMask, uint pullCfg = 0u, bool includePullCfg = false)
        {
            // The protocol rejects TLV 0x5A = 0; omitting it would silently
            // retain or restore a nonzero mask. Refuse rather than misrepresent
            // an all-off selection as a valid hardware capture.
            if (laneMask == 0)
                throw new ArgumentOutOfRangeException("laneMask", "At least one logic lane must be enabled.");
            for (int ln = 0; ln < 16; ln++)
            {
                if (((pullCfg >> (2 * ln)) & 0x3u) == 0x3u)
                    throw new ArgumentOutOfRangeException("pullCfg", "Reserved pull mode 0b11 is invalid on lane D" + ln + ".");
            }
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
            if (includePullCfg)
            {
                payload.Add(0x5F); payload.Add(4);      // TagLogicPull: 2 bits/lane GPIO PUPDR bias
                payload.Add((byte)(pullCfg & 0xFF));
                payload.Add((byte)((pullCfg >> 8) & 0xFF));
                payload.Add((byte)((pullCfg >> 16) & 0xFF));
                payload.Add((byte)((pullCfg >> 24) & 0xFF));
            }
            return payload.ToArray();
        }
    }
}
