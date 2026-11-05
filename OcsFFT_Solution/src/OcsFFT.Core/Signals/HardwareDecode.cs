// =====================================================================
// ENF OcsFFT — Core / Signals / HardwareDecode.cs
// ---------------------------------------------------------------------------
// R604 — THE HOST TWIN of the decoders that now run on the board, and the
// arithmetic of the wire they share.
//
// HIS TWO ORDERS, IN HIS WORDS
// ----------------------------
//  (1) «به جای اینکه بیایم دیکد رو روی بخش نرم افزار انجام بدیم، به جاش
//      بیایم دیکد رو روی خود سخت افزار انجام بدیم ... صرفاً بایت های
//      دیتای اصلی رو میفرستیم»
//  (2) «همون ترفندی که برای ADC زدیم ... اگر دیتا کمتر از 4 بیت هست،
//      جمعش میکنیم تو 1 بایت»
//
// WHY A TWIN EXISTS AT ALL
// ------------------------
// The standing law of this round: EVERY DEVICE DECODER MUST HAVE A HOST
// TWIN that can produce the same frames from the same samples. Without
// it there is no way to tell a board bug from a protocol surprise, and
// the user is asked to trust a black box. With it, the same capture can
// be decoded both ways and the two answers compared — which is exactly
// how the firmware battery (firmware/enf/tests) and this file were made
// to agree before anything was flashed.
//
// WHAT THE NUMBERS ACTUALLY ARE (measured, in the mirror)
// -------------------------------------------------------
//   20 MS/s of raw 16-bit words        40.0 MB/s   — four times the link
//   20 MS/s packed onto 3 lanes         7.5 MB/s   — fits
//   20 MS/s packed onto 7 lanes        17.5 MB/s   — still does not fit
//   a 1 Mbit/s SPI bus, decoded        250.0 kB/s  — thirty times less
//                                                    than the same bus
//                                                    packed, and forty
//                                                    such buses fit
//
// He is therefore right on both counts: the Max-Perf 20 MS/s line cannot
// be honoured by the raw wire, packing makes it reachable on a narrow
// bus, and decoding on the board is what makes it comfortable.
//
// THE HONESTY RAIL
// ----------------
// A waveform rebuilt from frames is a DRAWING. It is named Reconstructed,
// it carries the frames' own sample indices, and it is never offered as a
// measurement. The raw window stays available on demand. The device never
// reports a cadence it did not observe: SPI follows the OBSERVED clock
// edges, and only UART — which has no clock line — uses the configured
// bit cell, and says so.
//
// The arithmetic of this file and of firmware/enf/enf_logic_decode.c is
// tools/mirrors/mirror_r604_digital_bandwidth.py.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Which protocol a device decoder slot is running.</summary>
    public enum HwProtocol
    {
        None = 0,
        Spi = 1,
        Uart = 2
    }

    /// <summary>What a frame carries (the twin of ENF_DEC_KIND_*).</summary>
    public enum HwFrameKind
    {
        Data = 0,
        Mosi = 1,
        Miso = 2
    }

    /// <summary>One decoded word, keyed on an ABSOLUTE SAMPLE INDEX.
    ///
    /// <para>Never a timestamp. The board knows samples; only the host
    /// knows what a second is worth, and a time computed on the board
    /// would be a second source of truth for the same instant. This is
    /// the same law R603 had to restore on the live chart.</para></summary>
    public struct HwDecodeFrame
    {
        public long StartSample;
        public int DurationSamples;
        public int Slot;
        public HwFrameKind Kind;
        public int Value;
        public int Flags;

        public const int FlagFraming = 0x0001;
        public const int FlagCsBreak = 0x0002;
        public const int FlagOverrun = 0x0004;

        public bool HasFraming { get { return (Flags & FlagFraming) != 0; } }
        public bool HasCsBreak { get { return (Flags & FlagCsBreak) != 0; } }
        public bool HasOverrun { get { return (Flags & FlagOverrun) != 0; } }

        /// <summary>The human sentence for this frame's flags, or empty.
        /// A flag that cannot be named is still named, by number — a
        /// decoded stream must never carry a condition nobody reads.</summary>
        public string DescribeFlags()
        {
            if (Flags == 0) return string.Empty;
            var parts = new List<string>();
            if (HasFraming) parts.Add("framing error (the stop bit was low)");
            if (HasCsBreak) parts.Add("chip select rose mid-word");
            if (HasOverrun) parts.Add("frames were lost before this one");
            int known = FlagFraming | FlagCsBreak | FlagOverrun;
            int rest = Flags & ~known;
            if (rest != 0)
            {
                parts.Add("unknown device flag 0x"
                    + rest.ToString("X4", CultureInfo.InvariantCulture));
            }
            return string.Join(", ", parts.ToArray());
        }
    }

    /// <summary>How the host asks the board to decode. Lane numbers are LA
    /// lane indices (D0..D6 on this board), never pin numbers.</summary>
    public sealed class HwDecodeConfig
    {
        public HwProtocol Protocol = HwProtocol.None;
        public int Slot;
        public int ClockLane = -1;
        public int DataLane = -1;
        public int MisoLane = -1;
        public int CsLane = -1;
        public bool ClockIdleHigh;        // CPOL
        public bool SampleOnSecondEdge;   // CPHA
        public int Bits = 8;
        public bool MsbFirst = true;
        public bool CsActiveHigh;
        public int SamplesPerBit;         // UART only

        /// <summary>The refusal, by name, or empty when the slot is legal.
        /// The twin of ENF_DecodeConfigure's ENF_ST_PARAM ladder — the two
        /// must refuse the SAME configurations or the host would offer a
        /// setting the board rejects.</summary>
        public string Refusal(int boardLanes)
        {
            if (Protocol == HwProtocol.None) return string.Empty;
            if (Slot < 0 || Slot >= HardwareDecodeTwin.Slots)
                return "the board has " + HardwareDecodeTwin.Slots
                    + " decoder slots; slot " + Slot + " does not exist";
            if (Bits < 1 || Bits > 16)
                return "a word is 1..16 bits wide; " + Bits + " cannot be shifted";
            if (DataLane < 0 || DataLane >= boardLanes)
                return "the data lane must be D0..D" + (boardLanes - 1)
                    + "; D" + DataLane + " is not a lane this board samples";
            if (Protocol == HwProtocol.Spi)
            {
                if (ClockLane < 0 || ClockLane >= boardLanes)
                    return "the clock lane must be D0..D" + (boardLanes - 1)
                        + "; D" + ClockLane + " is not a lane this board samples";
                if (ClockLane == DataLane)
                    return "one wire cannot be both the clock and the data";
                if (CsLane >= boardLanes)
                    return "the chip-select lane D" + CsLane + " is not a lane this board samples";
                if (MisoLane >= boardLanes)
                    return "the MISO lane D" + MisoLane + " is not a lane this board samples";
            }
            if (Protocol == HwProtocol.Uart)
            {
                if (SamplesPerBit < 3)
                    return "a UART bit cell needs at least 3 samples to read its centre; "
                        + "this capture rate gives " + SamplesPerBit
                        + " — raise the sample rate or lower the baud";
            }
            return string.Empty;
        }
    }

    /// <summary>The host's copy of the board's decoders, bit for bit.
    ///
    /// <para>This is not a convenience re-implementation: it is the
    /// REFERENCE the device is checked against. firmware/enf/tests runs
    /// the C and this runs the C#, both against the arithmetic in
    /// tools/mirrors/mirror_r604_digital_bandwidth.py.</para></summary>
    public sealed class HardwareDecodeTwin
    {
        public const int Slots = 4;
        public const int FrameFullBytes = 16;
        public const int FrameCompactBytes = 2;
        public const int DeltaMax = 255;

        private sealed class SlotState
        {
            public HwDecodeConfig Cfg;
            public bool HavePrev;
            public bool PrevClk;
            public bool PrevData;
            public bool PrevCs;
            public int BitCount;
            public int ShiftMosi;
            public int ShiftMiso;
            public long WordStart;
            public bool RxBusy;
            public long RxAt;
            public long RxNext;
            public int RxBits;
            public int RxValue;
            public long RxStart;
        }

        private readonly SlotState[] _slots = new SlotState[Slots];
        private long _index;
        private int _dropped;
        private bool _overrunPending;

        public long SamplesFed { get { return _index; } }
        public int DroppedFrames { get { return _dropped; } }

        public void Reset()
        {
            for (int i = 0; i < Slots; i++) _slots[i] = null;
            _index = 0;
            _dropped = 0;
            _overrunPending = false;
        }

        /// <summary>Arm a slot. Returns the refusal by name, or empty.</summary>
        public string Configure(HwDecodeConfig cfg, int boardLanes)
        {
            if (cfg == null) return "a decoder slot needs a configuration";
            string no = cfg.Refusal(boardLanes);
            if (no.Length != 0) return no;
            if (cfg.Slot < 0 || cfg.Slot >= Slots) return "no such decoder slot";
            _slots[cfg.Slot] = cfg.Protocol == HwProtocol.None
                ? null
                : new SlotState { Cfg = cfg };
            return string.Empty;
        }

        private static bool Lane(int word, int lane)
        {
            if (lane < 0 || lane >= 16) return false;
            return ((word >> lane) & 1) != 0;
        }

        /// <summary>Feed one sample word; append any frames it completed.
        /// The same contract as ENF_DecodeFeed, including the drop count:
        /// a frame with nowhere to go is COUNTED and the next one that
        /// fits announces the discontinuity.</summary>
        public void Feed(int word, IList<HwDecodeFrame> into, int cap)
        {
            for (int i = 0; i < Slots; i++)
            {
                SlotState s = _slots[i];
                if (s == null) continue;
                HwDecodeFrame frame;
                bool got = s.Cfg.Protocol == HwProtocol.Spi
                    ? FeedSpi(s, word, out frame)
                    : FeedUart(s, word, out frame);
                if (!got) continue;
                if (into == null || (cap >= 0 && into.Count >= cap))
                {
                    _dropped++;
                    _overrunPending = true;
                    continue;
                }
                if (_overrunPending)
                {
                    frame.Flags |= HwDecodeFrame.FlagOverrun;
                    _overrunPending = false;
                }
                into.Add(frame);
            }
            _index++;
        }

        private bool FeedSpi(SlotState s, int word, out HwDecodeFrame frame)
        {
            HwDecodeConfig c = s.Cfg;
            frame = new HwDecodeFrame();
            bool clk = Lane(word, c.ClockLane);
            bool mosi = Lane(word, c.DataLane);
            bool miso = c.MisoLane < 0 ? false : Lane(word, c.MisoLane);
            bool selected = true;
            if (c.CsLane >= 0)
            {
                bool raw = Lane(word, c.CsLane);
                selected = c.CsActiveHigh ? raw : !raw;
            }
            if (!s.HavePrev)
            {
                s.PrevClk = clk;
                s.PrevCs = selected;
                s.HavePrev = true;
                return false;
            }
            bool emitted = false;
            if (c.CsLane >= 0 && s.PrevCs && !selected)
            {
                if (s.BitCount > 0)
                {
                    frame.StartSample = s.WordStart;
                    frame.DurationSamples = Clamp16(_index - s.WordStart);
                    frame.Slot = c.Slot;
                    frame.Kind = HwFrameKind.Mosi;
                    frame.Value = s.ShiftMosi;
                    frame.Flags = HwDecodeFrame.FlagCsBreak;
                    emitted = true;
                }
                s.BitCount = 0;
                s.ShiftMosi = 0;
                s.ShiftMiso = 0;
            }
            s.PrevCs = selected;
            if (!selected) { s.PrevClk = clk; return emitted; }

            bool sampling;
            if (!c.SampleOnSecondEdge)
                sampling = !c.ClockIdleHigh ? (!s.PrevClk && clk) : (s.PrevClk && !clk);
            else
                sampling = !c.ClockIdleHigh ? (s.PrevClk && !clk) : (!s.PrevClk && clk);
            s.PrevClk = clk;
            if (!sampling) return emitted;

            if (s.BitCount == 0)
            {
                s.WordStart = _index;
                s.ShiftMosi = 0;
                s.ShiftMiso = 0;
            }
            if (c.MsbFirst)
            {
                s.ShiftMosi = ((s.ShiftMosi << 1) | (mosi ? 1 : 0)) & 0xFFFF;
                s.ShiftMiso = ((s.ShiftMiso << 1) | (miso ? 1 : 0)) & 0xFFFF;
            }
            else
            {
                if (mosi) s.ShiftMosi |= (1 << s.BitCount);
                if (miso) s.ShiftMiso |= (1 << s.BitCount);
            }
            s.BitCount++;
            if (s.BitCount < c.Bits) return emitted;
            if (!emitted)
            {
                frame.StartSample = s.WordStart;
                frame.DurationSamples = Clamp16(_index - s.WordStart + 1);
                frame.Slot = c.Slot;
                frame.Kind = HwFrameKind.Mosi;
                frame.Value = s.ShiftMosi;
                frame.Flags = 0;
                emitted = true;
            }
            s.BitCount = 0;
            return emitted;
        }

        private bool FeedUart(SlotState s, int word, out HwDecodeFrame frame)
        {
            HwDecodeConfig c = s.Cfg;
            frame = new HwDecodeFrame();
            bool rx = Lane(word, c.DataLane);
            if (!s.HavePrev) { s.PrevData = rx; s.HavePrev = true; return false; }
            if (!s.RxBusy)
            {
                if (s.PrevData && !rx)
                {
                    s.RxBusy = true;
                    s.RxStart = _index;
                    s.RxAt = 0;
                    s.RxBits = 0;
                    s.RxValue = 0;
                    s.RxNext = c.SamplesPerBit + (c.SamplesPerBit / 2);
                }
                s.PrevData = rx;
                return false;
            }
            s.PrevData = rx;
            s.RxAt++;
            if (s.RxAt < s.RxNext) return false;
            if (s.RxBits < c.Bits)
            {
                if (rx) s.RxValue |= (1 << s.RxBits);
                s.RxBits++;
                s.RxNext += c.SamplesPerBit;
                return false;
            }
            frame.StartSample = s.RxStart;
            frame.DurationSamples = Clamp16(_index - s.RxStart + 1);
            frame.Slot = c.Slot;
            frame.Kind = HwFrameKind.Data;
            frame.Value = s.RxValue;
            frame.Flags = rx ? 0 : HwDecodeFrame.FlagFraming;
            s.RxBusy = false;
            return true;
        }

        private static int Clamp16(long v)
        {
            if (v < 0) return 0;
            return v > 65535L ? 65535 : (int)v;
        }
    }

    /// <summary>The frame wire: FULL (16 B) and COMPACT (2 B), and the rule
    /// that decides. COMPACT may be used only when it can carry the WHOLE
    /// truth; every condition below is a reason the two-byte form would
    /// have to lie, and the device downgrades by itself.</summary>
    public static class HwFrameCodec
    {
        public static bool CanCompact(HwDecodeFrame f, bool haveBase, long lastStart,
            int lastSlot, HwFrameKind lastKind)
        {
            if (!haveBase) return false;
            if (f.StartSample < lastStart) return false;
            if (f.StartSample - lastStart > HardwareDecodeTwin.DeltaMax) return false;
            if (f.Value < 0 || f.Value > 0xFF) return false;
            if (f.Flags != 0) return false;
            if (f.Slot != lastSlot) return false;
            if (f.Kind != lastKind) return false;
            return true;
        }

        /// <summary>Encode a run of frames exactly as the board would, and
        /// report the bytes. Used for the honest bandwidth readout and as
        /// the twin the firmware battery is checked against.</summary>
        public static byte[] Encode(IList<HwDecodeFrame> frames)
        {
            var outBytes = new List<byte>();
            bool haveBase = false;
            long lastStart = 0;
            int lastSlot = 0;
            HwFrameKind lastKind = HwFrameKind.Data;
            if (frames == null) return new byte[0];
            for (int i = 0; i < frames.Count; i++)
            {
                HwDecodeFrame f = frames[i];
                if (CanCompact(f, haveBase, lastStart, lastSlot, lastKind))
                {
                    outBytes.Add((byte)(f.StartSample - lastStart));
                    outBytes.Add((byte)(f.Value & 0xFF));
                    lastStart = f.StartSample;
                    continue;
                }
                long s = f.StartSample;
                for (int b = 0; b < 8; b++) outBytes.Add((byte)((s >> (8 * b)) & 0xFF));
                outBytes.Add((byte)(f.DurationSamples & 0xFF));
                outBytes.Add((byte)((f.DurationSamples >> 8) & 0xFF));
                outBytes.Add((byte)f.Slot);
                outBytes.Add((byte)(int)f.Kind);
                outBytes.Add((byte)(f.Value & 0xFF));
                outBytes.Add((byte)((f.Value >> 8) & 0xFF));
                outBytes.Add((byte)(f.Flags & 0xFF));
                outBytes.Add((byte)((f.Flags >> 8) & 0xFF));
                haveBase = true;
                lastStart = f.StartSample;
                lastSlot = f.Slot;
                lastKind = f.Kind;
            }
            return outBytes.ToArray();
        }
    }

    /// <summary>The bandwidth arithmetic, in one place, so every readout in
    /// the app quotes the SAME number and nobody has to guess again.</summary>
    public static class DigitalWireBudget
    {
        /// <summary>The achievable payload of the 100 Mbit/s link, bytes per
        /// second. Not the line rate: the measured ceiling this bench has
        /// always quoted (R186's autonomous UDP push).</summary>
        public const long LinkBytesPerSecond = 10L * 1000L * 1000L;

        public static int LaneBits(int laneMask)
        {
            int n = 0;
            int m = laneMask;
            while (m != 0) { n += (m & 1); m >>= 1; }
            return n;
        }

        /// <summary>Today's wire if nothing compacts: a 16-bit word a sample.</summary>
        public static double RawBytesPerSecond(double sampleRateHz)
        {
            return sampleRateHz * 2.0;
        }

        /// <summary>His idea 2: popcount(mask) bits a sample.</summary>
        public static double PackedBytesPerSecond(double sampleRateHz, int laneMask)
        {
            return sampleRateHz * LaneBits(laneMask) / 8.0;
        }

        /// <summary>The run-length wire: four bytes an edge, whatever the width.</summary>
        public static double RleBytesPerSecond(double edgesPerSecond)
        {
            return edgesPerSecond * 4.0;
        }

        /// <summary>His idea 1: the decoded payload only.</summary>
        public static double DecodedBytesPerSecond(double framesPerSecond, bool compact)
        {
            return framesPerSecond * (compact
                ? HardwareDecodeTwin.FrameCompactBytes
                : HardwareDecodeTwin.FrameFullBytes);
        }

        /// <summary>The edge count at which packing and run-length cost the
        /// same. Below it the quiet bus should stay run-length; above it the
        /// busy bus should pack. The board measures both per block, so this
        /// is only ever used to EXPLAIN the choice, never to make it.</summary>
        public static double CrossoverEdgesPerSecond(double sampleRateHz, int laneMask)
        {
            return sampleRateHz * LaneBits(laneMask) / 32.0;
        }

        public static bool FitsLink(double bytesPerSecond)
        {
            return bytesPerSecond <= LinkBytesPerSecond;
        }

        /// <summary>The one sentence the Logic Analyzer shows, naming the
        /// rate, the width, the cost and whether it fits — because the
        /// Max-Perf 20 MS/s line was quoted for rounds without anyone
        /// writing down what it costs.</summary>
        public static string Describe(double sampleRateHz, int laneMask)
        {
            int bits = LaneBits(laneMask);
            double packed = PackedBytesPerSecond(sampleRateHz, laneMask);
            double raw = RawBytesPerSecond(sampleRateHz);
            string verdict = FitsLink(packed)
                ? "fits the ~10 MB/s link"
                : "DOES NOT FIT the ~10 MB/s link";
            return bits.ToString(CultureInfo.InvariantCulture) + " active lane(s) at "
                + (sampleRateHz / 1e6).ToString("0.###", CultureInfo.InvariantCulture)
                + " MS/s \u2014 packed "
                + (packed / 1e6).ToString("0.###", CultureInfo.InvariantCulture)
                + " MB/s (raw words would be "
                + (raw / 1e6).ToString("0.###", CultureInfo.InvariantCulture)
                + " MB/s) \u2014 " + verdict;
        }
    }
}
