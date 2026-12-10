// =====================================================================
// ENF OcsFFT — Transport / SimulatedEnfBoard.Datagrams.cs
// ---------------------------------------------------------------------------
// R286 — THE WIRE, EXACTLY, WITH NO BOARD BEHIND IT.
//
// The bench has no hardware above 10 MS/s, so every architecture claim about
// higher rates was untestable. This file is the answer to that: a datagram
// encoder that produces the SAME BYTES the firmware's packer produces, so the
// scope can be driven at 30 MS/s through its real transport, its real parser,
// its real planar store and its real chart — with the Ethernet link and the
// board's ADC both replaced by arithmetic.
//
// WHY BYTE-EXACT AND NOT "FRAMES":
// A simulator that hands the device finished frames would test the chart and
// nothing else. The interesting question at 30 MS/s is what the HOST does with
// ~20,000 datagrams per second through the decode path, and that path starts
// at the ENFS header. So every byte here is laid out by the firmware's own
// rules (firmware/enf/enf_stream.c, stream_packed_raw and the legacy RAW
// branch), and the host's existing decoder is the referee:
//
//   [0..3]   'E' 'N' 'F' 'S'
//   [4]      proto version
//   [5]      sid
//   [6..7]   flags  (bit0 = timestamp present, bit5 = sample index present,
//                    bits 1.. = format << 1)
//   [8..11]  dseq
//   [12..19] first-sample timestamp, microseconds
//   [20..27] first grid sample index  (u64, when bit5)
//   then nch chunks: [channel id][u16 data-byte length][payload]
//
// The legacy RAW payload is ONE BYTE PER SAMPLE for 8-bit (signed, exactly what
// `engine_sample_raw_block` writes) and two little-endian bytes for 16-bit.
// That is the shape every number in this repository's logs was carried in, so
// the simulator speaks it rather than inventing a friendlier one.
//
// THE ONE THING THIS CANNOT PROVE, STATED UP FRONT: it cannot tell you the
// real analog front end is clean at 30 MS/s, or that a Gigabit PHY would
// deliver these bytes. It proves the SOFTWARE chain is ready for them — which
// is exactly the question a bench without hardware can answer.
// =====================================================================

using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>R286: one grid window of every channel, as the board would send
    /// it. Immutable by construction — the sender fills <see cref="Blocks"/>
    /// once per window and hands the array to the encoder.</summary>
    public sealed class SimulatedWindow
    {
        /// <summary>First grid sample index of this window (the wire's
        /// sample-index field, and the axis the host keys on).</summary>
        public long FirstSample;
        /// <summary>Samples per channel in this window. 1 for RAW, K for an
        /// aggregate transfer.</summary>
        public int Count;
        /// <summary>One block per active channel, in channel-mask order.
        /// 8-bit blocks hold signed bytes; 16-bit blocks hold little-endian
        /// int16. See <see cref="SimulatedEnfBoard"/> for the packing law.</summary>
        public byte[][] Blocks;
    }

    public static class SimulatedEnfWire
    {
        /// <summary>The board's UDP payload ceiling (enf.h ENF_MTU_PAYLOAD).
        /// A datagram that would exceed it is a build error, not a runtime
        /// surprise — the firmware has the same cap and the host's receive
        /// buffer is sized from it.</summary>
        public const int MtuPayload = 1472;

        /// <summary>28 = 12-byte base header + 8-byte timestamp + 8-byte
        /// sample index. The firmware's ENF_DATA_HEADER_BYTES.</summary>
        public const int DataHeaderBytes = 28;

        /// <summary>The host's parser rejects a data datagram it cannot frame;
        /// an empty channel block is legal but pointless, so the encoder never
        /// emits one.</summary>
        public const int MinChunkPayload = 1;

        /// <summary>How many samples per channel fit in one datagram for a
        /// given channel count and sample width.
        ///
        /// This is the firmware's ceiling, not a tuning knob: each channel
        /// chunk costs 3 header bytes plus its payload, so
        ///   nch * (3 + count * width) + 28 &lt;= 1472
        /// Solving for count gives the number below. Sent with the same
        /// geometry, so the simulator's datagram RATE per megasample is the
        /// board's own — which is the number every bandwidth claim rests on.
        /// </summary>
        public static int MaxSamplesPerDatagram(int channelCount, int bytesPerSample)
        {
            if (channelCount <= 0) throw new ArgumentOutOfRangeException("channelCount");
            if (bytesPerSample != 1 && bytesPerSample != 2)
                throw new ArgumentOutOfRangeException("bytesPerSample", "1 (8-bit) or 2 (16-bit)");
            int usable = MtuPayload - DataHeaderBytes - channelCount * 3;
            if (usable < MinChunkPayload * channelCount) return 0;
            return usable / (channelCount * bytesPerSample);
        }

        /// <summary>R287: the same ceiling for a CONVERTER WIDTH, packed or not.
        ///
        /// At 10/12/14 bits a sample costs 10/12/14 BITS, so the count is
        /// floor(usable * 8 / (channels * bits)) -- sharing one packing rule with
        /// <see cref="EnfPackedAdc.EncodedLength"/>, which is what decides the
        /// chunk length on the wire. Using the 8/16-bit function here would
        /// under-fill a 12-bit datagram by a quarter and make the simulator
        /// report a datagram rate the firmware would never produce.
        /// </summary>
        public static int MaxSamplesPerDatagramForWidth(int channelCount, int bits)
        {
            if (channelCount <= 0) throw new ArgumentOutOfRangeException("channelCount");
            if (bits != 8 && bits != 10 && bits != 12 && bits != 14 && bits != 16)
                throw new ArgumentOutOfRangeException("bits");
            int usable = MtuPayload - DataHeaderBytes - channelCount * 3;
            if (usable < MinChunkPayload * channelCount) return 0;
            long bitsAvailable = (long)usable * 8L;
            return (int)(bitsAvailable / ((long)channelCount * bits));
        }

        /// <summary>Encode one window as the board would. <paramref name="dseq"/>
        /// is the session datagram sequence; <paramref name="sid"/> the session
        /// id; <paramref name="format"/> one of <see cref="EnfProtocol.FmtI8"/>,
        /// <see cref="EnfProtocol.FmtI16"/> or <see cref="EnfProtocol.FmtPackedRaw"/>;
        /// <paramref name="channelIds"/> the wire channel ids (0,1,2) in the same
        /// order as <paramref name="window"/>.Blocks.</summary>
        public static byte[] Encode(SimulatedWindow window, byte sid, uint dseq,
                                   int format, byte[] channelIds, long timestampMicros)
        {
            if (window == null) throw new ArgumentNullException("window");
            if (channelIds == null) throw new ArgumentNullException("channelIds");
            if (window.Blocks == null || window.Blocks.Length == 0)
                throw new ArgumentException("a window needs at least one channel block", "window");
            if (window.Blocks.Length != channelIds.Length)
                throw new ArgumentException("one channel id per block", "channelIds");
            if (window.Count <= 0)
                throw new ArgumentException("a window needs at least one sample", "window");

            int total = DataHeaderBytes;
            for (int i = 0; i < window.Blocks.Length; i++)
            {
                byte[] block = window.Blocks[i];
                if (block == null) throw new ArgumentException("a channel block is null", "window");
                if (block.Length > 0xFFFF)
                    throw new ArgumentException("a channel block exceeds the u16 chunk length", "window");
                total += 3 + block.Length;
            }
            if (total > MtuPayload)
                throw new ArgumentException("the encoded datagram exceeds ENF_MTU_PAYLOAD ("
                    + total + " > " + MtuPayload + "); size the window from "
                    + "MaxSamplesPerDatagram", "window");

            byte[] dg = new byte[total];
            dg[0] = (byte)'E'; dg[1] = (byte)'N'; dg[2] = (byte)'F'; dg[3] = (byte)'S';
            dg[4] = EnfProtocol.ProtoVer;
            dg[5] = sid;
            // bit0 timestamp + bit5 sample index, then the format in bits 1..
            // Exactly the firmware's `0x0001u | 0x0020u | (fmt << 1)`.
            ushort flags = (ushort)(0x0001 | 0x0020 | (format << 1));
            dg[6] = (byte)(flags & 0xFF);
            dg[7] = (byte)((flags >> 8) & 0xFF);
            WriteU32(dg, 8, dseq);
            WriteU64(dg, 12, unchecked((ulong)timestampMicros));
            WriteU64(dg, 20, unchecked((ulong)window.FirstSample));

            int off = DataHeaderBytes;
            for (int i = 0; i < window.Blocks.Length; i++)
            {
                byte[] block = window.Blocks[i];
                dg[off] = channelIds[i];
                dg[off + 1] = (byte)(block.Length & 0xFF);
                dg[off + 2] = (byte)((block.Length >> 8) & 0xFF);
                Buffer.BlockCopy(block, 0, dg, off + 3, block.Length);
                off += 3 + block.Length;
            }
            return dg;
        }

        /// <summary>The timestamp law, with the firmware's own integers.
        ///
        /// enf_stream.c grid_timestamp() computes seconds and microseconds
        /// SEPARATELY and then adds them, precisely so a long epoch cannot
        /// overflow n*1e6. Reproduced here for the same reason: a 30 MS/s run
        /// reaches n = 3e7 after one second, and n*1e6 leaves the 64-bit range
        /// only after ~584,000 years — but n*1e9 in a 32-bit expression would
        /// have broken within minutes, and a simulator that is merely "close"
        /// on the axis would make every gap measurement in the log fiction.
        /// </summary>
        public static long GridTimestamp(ulong t0Micros, ulong n, uint rateHz)
        {
            if (rateHz == 0) return unchecked((long)t0Micros);
            ulong seconds = n / rateHz;
            ulong fraction = ((n % rateHz) * 1000000UL) / rateHz;
            if (seconds > (ulong.MaxValue - t0Micros) / 1000000UL) return long.MaxValue;
            ulong baseValue = t0Micros + seconds * 1000000UL;
            return fraction > ulong.MaxValue - baseValue
                ? long.MaxValue : unchecked((long)(baseValue + fraction));
        }

        private static void WriteU32(byte[] b, int off, uint v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
            b[off + 2] = (byte)((v >> 16) & 0xFF);
            b[off + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteU64(byte[] b, int off, ulong v)
        {
            WriteU32(b, off, (uint)(v & 0xFFFFFFFFUL));
            WriteU32(b, off + 4, (uint)(v >> 32));
        }
    }
}
