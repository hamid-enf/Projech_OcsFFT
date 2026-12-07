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
        Uart = 2,
        // R605 - the rest of the fleet. The numbers are the wire contract
        // (ENF_DEC_PROTO_*) and the bit positions of the caps word, so
        // they may never be reordered.
        I2c = 3,
        Parallel = 4,
        Ps2 = 5,
        Manchester = 6,
        OneWire = 7,
        I2s = 8,
        Jtag = 9,
        NecIr = 10
    }

    /// <summary>What a frame carries (the twin of ENF_DEC_KIND_*).</summary>
    public enum HwFrameKind
    {
        Data = 0,
        Mosi = 1,
        Miso = 2,
        // R605 - a frame that does not say which wire it came off is a
        // frame the user has to guess about.
        Addr = 3,
        Start = 4,
        Stop = 5,
        Left = 6,
        Right = 7,
        Tdi = 8,
        Tdo = 9,
        Reset = 10,
        Presence = 11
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
        // R605 - the fleet's own verdicts. Every one of them is a thing
        // the user is watching FOR, so none of them may be swallowed.
        public const int FlagNack = 0x0008;    // I2C: the ACK slot was high
        public const int FlagParity = 0x0010;  // PS/2: odd parity failed
        public const int FlagLong = 0x0020;    // D7: the duration SATURATED
        public const int FlagSync = 0x0040;    // the clock was recovered
        public const int FlagRecon = 0x0080;   // the clock was DRAWN here

        public bool HasFraming { get { return (Flags & FlagFraming) != 0; } }
        public bool HasCsBreak { get { return (Flags & FlagCsBreak) != 0; } }
        public bool HasOverrun { get { return (Flags & FlagOverrun) != 0; } }

        /// <summary>The human sentence for this frame's flags, or empty.
        /// A flag that cannot be named is still named, by number — a
        /// decoded stream must never carry a condition nobody reads.</summary>
        /// <summary>R605 — the human name of what this frame carries. A
        /// decoded row that says "9" where it means "TDO" is a row the
        /// user has to decode a second time, by hand.</summary>
        public string KindLabel()
        {
            switch (Kind)
            {
                case HwFrameKind.Data: return "data";
                case HwFrameKind.Mosi: return "MOSI";
                case HwFrameKind.Miso: return "MISO";
                case HwFrameKind.Addr: return "address";
                case HwFrameKind.Start: return "START";
                case HwFrameKind.Stop: return "STOP";
                case HwFrameKind.Left: return "left";
                case HwFrameKind.Right: return "right";
                case HwFrameKind.Tdi: return "TDI";
                case HwFrameKind.Tdo: return "TDO";
                case HwFrameKind.Reset: return "reset";
                case HwFrameKind.Presence: return "presence";
                default:
                    return "device kind " + ((int)Kind).ToString(CultureInfo.InvariantCulture);
            }
        }

        public string DescribeFlags()
        {
            if (Flags == 0) return string.Empty;
            var parts = new List<string>();
            if (HasFraming) parts.Add("framing error (the stop bit was low)");
            if (HasCsBreak) parts.Add("chip select rose mid-word");
            if (HasOverrun) parts.Add("frames were lost before this one");
            if ((Flags & FlagNack) != 0) parts.Add("not acknowledged");
            if ((Flags & FlagParity) != 0) parts.Add("odd parity failed");
            if ((Flags & FlagLong) != 0)
                parts.Add("longer than 65,535 samples — the duration shown is clipped");
            if ((Flags & FlagSync) != 0) parts.Add("clock recovered from the data");
            if ((Flags & FlagRecon) != 0) parts.Add("clock drawn here, not measured");
            int known = FlagFraming | FlagCsBreak | FlagOverrun | FlagNack
                | FlagParity | FlagLong | FlagSync | FlagRecon;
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
        public int SamplesPerBit;         // UART only, whole samples

        // ---- R605 ------------------------------------------------------
        /// <summary>The bit cell in 16.16 samples. Non-zero wins over
        /// SamplesPerBit; zero means "take SamplesPerBit", so every R604
        /// configuration still means exactly what it meant. D6: the whole
        /// -sample field is not a rounding nit - at 1 MS/s and 115200 baud
        /// it reads bit 6 in bit 7's place, with a clean stop bit.</summary>
        public long CellQ16;
        public int BaseLane = -1;         // PARALLEL: the lowest data lane
        public int Lanes;                 // PARALLEL: how many data lanes
        public int WsLane = -1;           // I2S word select
        public int TmsLane = -1;          // JTAG
        public int TdoLane = -1;          // JTAG
        public bool Ieee = true;          // MANCHESTER: IEEE 802.3 polarity
        public bool ActiveLow = true;     // NEC IR: the burst pulls the line low
        public bool LatchOnRising = true; // PARALLEL
        public long ResetQ16;             // 1-WIRE: the reset threshold

        /// <summary>R660 (B26) — how long a slot may sit MID-WORD with
        /// nothing moving before its partial word is abandoned, in
        /// samples. 0 means never, which is what every caller got
        /// before this existed.
        ///
        /// It matters because every engine on the board is edge-driven.
        /// A master that stalls mid-byte — a knocked cable, a held
        /// reset — leaves its bits in the shift register indefinitely,
        /// and the engine later completes the word from the bits of a
        /// DIFFERENT transaction. Measured on SPI: four stale bits and
        /// four new ones were published as 0xF5, a byte that was never
        /// on the wire, carrying no flag, because to the engine it was
        /// an ordinary byte. That is fabrication, not loss, and it is
        /// the harder of the two to notice.
        ///
        /// The wire carries this on a log scale in one byte, so the
        /// value actually used is rounded UP to the next power of two
        /// between 16 and 32768 samples.</summary>
        public long IdleTimeoutSamples;

        /// <summary>The resolved cell: CellQ16 when set, otherwise
        /// SamplesPerBit widened. One place, so no caller has to ask which
        /// of the two fields was filled in.</summary>
        public long ResolvedCellQ16
        {
            get { return CellQ16 != 0 ? CellQ16 : (long)SamplesPerBit * BitCell.Q16; }
        }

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
            // PARALLEL has no data lane - it latches a bus from BaseLane +
            // Lanes. Requiring an unused -1/0xFF field refused every legal
            // parallel configuration, mirroring the firmware's F-20 fix.
            if (Protocol != HwProtocol.Parallel
                && (DataLane < 0 || DataLane >= boardLanes))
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
            // ---- R605: the fleet's own refusals, every one by name ----
            if (Protocol == HwProtocol.I2c || Protocol == HwProtocol.Ps2
                || Protocol == HwProtocol.I2s || Protocol == HwProtocol.Jtag)
            {
                if (ClockLane < 0 || ClockLane >= boardLanes)
                    return "the clock lane must be D0..D" + (boardLanes - 1)
                        + "; D" + ClockLane + " is not a lane this board samples";
                if (ClockLane == DataLane)
                    return "one wire cannot be both the clock and the data";
            }
            if (Protocol == HwProtocol.I2s)
            {
                if (WsLane < 0 || WsLane >= boardLanes)
                    return "I2S needs a word-select lane; D" + WsLane
                        + " is not a lane this board samples";
                if (WsLane == ClockLane || WsLane == DataLane)
                    return "word-select cannot share a wire with the clock or the data";
            }
            if (Protocol == HwProtocol.Jtag)
            {
                if (TdoLane >= boardLanes)
                    return "the TDO lane D" + TdoLane + " is not a lane this board samples";
                if (TmsLane >= boardLanes)
                    return "the TMS lane D" + TmsLane + " is not a lane this board samples";
            }
            if (Protocol == HwProtocol.Parallel)
            {
                if (ClockLane < 0 || ClockLane >= boardLanes)
                    return "a parallel bus needs a strobe lane; D" + ClockLane
                        + " is not a lane this board samples";
                if (Lanes < 1 || Lanes > 16)
                    return "a parallel bus is 1..16 lanes wide; " + Lanes + " is not";
                if (BaseLane < 0 || BaseLane + Lanes > boardLanes)
                    return "D" + BaseLane + ".." + "D" + (BaseLane + Lanes - 1)
                        + " runs off the end of this board's " + boardLanes + " lanes";
                if (ClockLane >= BaseLane && ClockLane < BaseLane + Lanes)
                    return "the strobe D" + ClockLane
                        + " is inside the data field it latches — it would latch itself";
            }
            if (Protocol == HwProtocol.OneWire)
            {
                if (ResetQ16 <= ResolvedCellQ16)
                    return "the 1-Wire reset threshold must be longer than a bit slot, "
                        + "or a reset and a write-0 cannot be told apart";
            }
            // The clockless four have no edge to lean on, so the configured
            // cell IS their clock. Under three samples a cell there is
            // nothing there to recover, and the fix is named.
            if (Protocol == HwProtocol.Uart || Protocol == HwProtocol.Manchester
                || Protocol == HwProtocol.OneWire || Protocol == HwProtocol.NecIr)
            {
                if (ResolvedCellQ16 < BitCell.MinQ16)
                    return "a " + Protocol + " bit cell needs at least 3 samples to read its centre; "
                        + "this capture rate gives "
                        + (ResolvedCellQ16 / (double)BitCell.Q16).ToString("0.##",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " — raise the sample rate or lower the bit rate";
            }
            return string.Empty;
        }
    }

    /// <summary>A host simulator for SPI and UART only. Other firmware
    /// engines must be used on the board; Configure rejects them explicitly.
    /// These two implementations need independent differential testing against
    /// the firmware before a byte-for-byte parity guarantee can be made.</summary>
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
            // R605 D6 - the walk is 16.16 now. The old whole-sample RxNext
            // went with it; leaving the field behind would have been a
            // permanently-zero number that looked like state.
            public long RxAtQ16;
            public long RxNextQ16;
            public long RxFrameEnd;
            public bool RxHolding;
            public int VoteSpan;
            public int VoteOnes;
            public int VoteTotal;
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
            // This simulation implements only SPI and UART. The firmware supports
            // more protocols, but treating them as UART fabricates valid-looking
            // frames. Never claim this is a twin of an engine we do not model.
            if (cfg.Protocol != HwProtocol.None && cfg.Protocol != HwProtocol.Spi
                && cfg.Protocol != HwProtocol.Uart)
                return "the host twin does not implement " + cfg.Protocol + "; use the board decoder";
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
        /// <summary>The per-slot scratch, two deep because SPI can publish
        /// MOSI and MISO from one sample. The twin of the C dispatcher's
        /// `ENF_DecodeFrame scratch[2]`.</summary>
        private readonly HwDecodeFrame[] _scratch = new HwDecodeFrame[2];

        public void Feed(int word, IList<HwDecodeFrame> into, int cap)
        {
            for (int i = 0; i < Slots; i++)
            {
                SlotState s = _slots[i];
                if (s == null) continue;
                // R606: SPI publishes TWO frames at a word boundary when a
                // MISO lane is wired - the firmware's slot_step has always
                // handed its engines a two-frame scratch for exactly this,
                // and this twin could only express one. Eight bits were
                // shifted into ShiftMiso and dropped, in both languages,
                // since R604.
                int got;
                switch (s.Cfg.Protocol)
                {
                    case HwProtocol.Spi: got = FeedSpi(s, word, _scratch); break;
                    case HwProtocol.Uart: got = FeedUart(s, word, _scratch); break;
                    default: throw new InvalidOperationException("Unsupported host decode protocol");
                }
                for (int k = 0; k < got; k++)
                {
                    HwDecodeFrame frame = _scratch[k];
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
            }
            _index++;
        }

        private int FeedSpi(SlotState s, int word, HwDecodeFrame[] scratch)
        {
            HwDecodeConfig c = s.Cfg;
            int n = 0;
            HwDecodeFrame frame = new HwDecodeFrame();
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
                return 0;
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
                    scratch[0] = frame;
                    n = 1;
                    if (c.MisoLane >= 0)
                    {
                        scratch[1] = frame;
                        scratch[1].Kind = HwFrameKind.Miso;
                        scratch[1].Value = s.ShiftMiso;
                        n = 2;
                    }
                }
                s.BitCount = 0;
                s.ShiftMosi = 0;
                s.ShiftMiso = 0;
            }
            s.PrevCs = selected;
            if (!selected) { s.PrevClk = clk; return n; }

            bool sampling;
            if (!c.SampleOnSecondEdge)
                sampling = !c.ClockIdleHigh ? (!s.PrevClk && clk) : (s.PrevClk && !clk);
            else
                sampling = !c.ClockIdleHigh ? (s.PrevClk && !clk) : (!s.PrevClk && clk);
            s.PrevClk = clk;
            if (!sampling) return n;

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
            if (s.BitCount < c.Bits) return n;
            if (!emitted)
            {
                frame.StartSample = s.WordStart;
                frame.DurationSamples = Clamp16(_index - s.WordStart + 1);
                frame.Slot = c.Slot;
                frame.Kind = HwFrameKind.Mosi;
                frame.Value = s.ShiftMosi;
                frame.Flags = 0;
                scratch[0] = frame;
                n = 1;
                // R606: the other direction of the same word. Same start,
                // same duration - one transaction, read on two wires.
                if (c.MisoLane >= 0)
                {
                    scratch[1] = frame;
                    scratch[1].Kind = HwFrameKind.Miso;
                    scratch[1].Value = s.ShiftMiso;
                    n = 2;
                }
            }
            s.BitCount = 0;
            return n;
        }

        private int FeedUart(SlotState s, int word, HwDecodeFrame[] scratch)
        {
            HwDecodeConfig c = s.Cfg;
            HwDecodeFrame frame = new HwDecodeFrame();
            bool rx = Lane(word, c.DataLane);
            if (!s.HavePrev) { s.PrevData = rx; s.HavePrev = true; return 0; }
            if (s.RxHolding)
            {
                s.RxAt++;
                if (s.RxAt < s.RxFrameEnd) { s.PrevData = rx; return 0; }
                // Just like firmware, the sample ending the hold may also
                // carry the start edge of the next back-to-back frame.
                s.RxHolding = false;
            }
            if (!s.RxBusy)
            {
                if (s.PrevData && !rx)
                {
                    s.RxBusy = true;
                    s.RxStart = _index;
                    s.RxAt = 0;
                    s.RxBits = 0;
                    s.RxValue = 0;
                    // R605 D6 - 1.5 cells after the edge, computed in
                    // 16.16 because the cell is almost never a whole
                    // number of samples. The truncated version walked
                    // 0.74 of a CELL by the stop bit at 1 MS/s / 115200
                    // and returned bit 6 in bit 7's place.
                    s.RxAtQ16 = 0;
                    s.RxNextQ16 = c.ResolvedCellQ16 + (c.ResolvedCellQ16 >> 1);
                    s.RxFrameEnd = c.ResolvedCellQ16 * (2L + c.Bits) / BitCell.Q16;
                    s.VoteSpan = (int)Math.Min(DecodeBudget.VoteSpanMax,
                        (c.ResolvedCellQ16 / 4) / BitCell.Q16);
                    s.VoteOnes = s.VoteTotal = 0;
                }
                s.PrevData = rx;
                return 0;
            }
            s.PrevData = rx;
            s.RxAt++;
            s.RxAtQ16 += BitCell.Q16;
            // A falling edge is not a start bit until its centre is still low.
            long half = (c.ResolvedCellQ16 / 2 + BitCell.Q16 / 2) / BitCell.Q16;
            if (s.RxAt == half && rx) { s.RxBusy = false; return 0; }
            long centre = (s.RxNextQ16 + BitCell.Q16 / 2) / BitCell.Q16;
            if (s.VoteSpan == 0)
            {
                if (s.RxAt < centre) return 0;
            }
            else
            {
                long open = Math.Max(1, centre - s.VoteSpan);
                if (s.RxAt < open) return 0;
                if (s.RxAt <= centre + s.VoteSpan)
                {
                    s.VoteTotal++;
                    if (rx) s.VoteOnes++;
                    if (s.RxAt < centre + s.VoteSpan) return 0;
                }
                if (s.VoteTotal != 0) rx = 2 * s.VoteOnes > s.VoteTotal;
                s.VoteTotal = s.VoteOnes = 0;
            }
            if (s.RxBits < c.Bits)
            {
                if (rx) s.RxValue |= (1 << s.RxBits);
                s.RxBits++;
                s.RxNextQ16 += c.ResolvedCellQ16;
                return 0;
            }
            frame.StartSample = s.RxStart;
            frame.Flags = rx ? 0 : HwDecodeFrame.FlagFraming;
            // A vote closes after the centre; the frame's duration still
            // describes the centre, not the width of the voting window.
            frame.DurationSamples = ClampDuration(s.RxStart + centre > _index
                ? _index - s.RxStart + 1 : centre + 1, ref frame.Flags);
            frame.Slot = c.Slot;
            frame.Kind = HwFrameKind.Data;
            frame.Value = s.RxValue;
            s.RxBusy = false;
            s.RxHolding = s.RxAt < s.RxFrameEnd;
            scratch[0] = frame;
            return 1;
        }

        private static int Clamp16(long v)
        {
            if (v < 0) return 0;
            return v > 65535L ? 65535 : (int)v;
        }

        /// <summary>R605 D7 — saturate AND say so. R604 clipped in silence,
        /// which turned a 300,000-sample transaction into a confident
        /// "65535" with nothing on the row to mark it.</summary>
        public static int ClampDuration(long span, ref int flags)
        {
            if (span > 65535L)
            {
                flags |= HwDecodeFrame.FlagLong;
                return 65535;
            }
            return span < 0 ? 0 : (int)span;
        }

        /// <summary>R605 — feed ONE word that held for <paramref name="run"/>
        /// consecutive samples, the shape the LA's compressor already makes.
        ///
        /// <para>Every engine here is edge-driven, so a run contains at most
        /// one decision — the first sample — and the rest can only move the
        /// clock. THE CONTRACT: this writes byte-for-byte the frames that
        /// <paramref name="run"/> calls to Feed would write, including their
        /// absolute indices. A run of 0 emits nothing and does not move the
        /// clock.</para>
        ///
        /// <para>Returns the number of frames actually WRITTEN to
        /// <paramref name="sink"/> - not the number decoded. A frame the
        /// capacity refused is counted as a drop, exactly as the firmware's
        /// ENF_DecodeFeedRun counts it, so the two never disagree.</para>
        /// </summary>
        private bool HasTimedSlot()
        {
            for (int i = 0; i < Slots; i++)
                if (_slots[i] != null && _slots[i].Cfg.Protocol == HwProtocol.Uart) return true;
            return false;
        }

        public int FeedRun(int word, long run, IList<HwDecodeFrame> sink, int capacity)
        {
            if (run <= 0) return 0;
            // Feed reports through the sink, not a return value, so count
            // the difference rather than inventing a second contract.
            int before = sink == null ? 0 : sink.Count;
            // Timed UART can cross multiple bit centres in one constant run.
            // Until a verified event-skip implementation exists, advance its
            // state at every sample. Exactness matters more than RLE speed.
            if (HasTimedSlot())
            {
                for (long i = 0; i < run; i++) Feed(word, sink, capacity);
            }
            else
            {
                Feed(word, sink, capacity);
                _index += run - 1;
            }
            return (sink == null ? 0 : sink.Count) - before;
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

        // ---- R606 : the READ envelope ---------------------------------
        //
        // Encode above writes 16 bytes or 2, and NOTHING in those bytes
        // says which it wrote. That cost nothing for as long as nobody
        // read the stream back - the batteries only ever compared one
        // encoder against the other - and it became the blocker the
        // moment the transport glue had to parse a reply.
        //
        // The frame encoder is NOT changed. The framing goes in the
        // reply, where it belongs, at a cost of one bit a frame:
        //
        //   off 0  dropped      u32 LE
        //   off 4  count        u16 LE
        //   off 6  payloadBytes u16 LE
        //   off 8  bitmap       ceil(count/8) B, bit i set = frame i FULL
        //   off 8+bm            the frames, as the encoder wrote them
        //
        // Bit SET = FULL on purpose: frame 0 can never be compact, so
        // bit 0 is always 1 and a zeroed buffer is REFUSED rather than
        // read as a valid all-compact reply.

        /// <summary>The reply header: dropped u32, count u16, payload u16.</summary>
        public const int ReplyHeaderBytes = 8;

        /// <summary>The twin of ENF_DecodeBuildReply. Used by the batteries
        /// and by the device simulator; the board builds the real one.</summary>
        public static byte[] EncodeReply(IList<HwDecodeFrame> frames, long dropped)
        {
            int count = frames == null ? 0 : frames.Count;
            byte[] payload = Encode(frames);
            var tags = new bool[count];
            // Re-run the decision the encoder made. CanCompact is the same
            // predicate Encode uses, so the two cannot drift.
            bool haveBase = false;
            long lastStart = 0;
            int lastSlot = 0;
            HwFrameKind lastKind = HwFrameKind.Data;
            for (int i = 0; i < count; i++)
            {
                HwDecodeFrame f = frames[i];
                if (CanCompact(f, haveBase, lastStart, lastSlot, lastKind))
                {
                    tags[i] = false;
                    lastStart = f.StartSample;
                    continue;
                }
                tags[i] = true;
                haveBase = true;
                lastStart = f.StartSample;
                lastSlot = f.Slot;
                lastKind = f.Kind;
            }
            int bmLen = (count + 7) / 8;
            var body = new byte[ReplyHeaderBytes + bmLen + payload.Length];
            body[0] = (byte)(dropped & 0xFF);
            body[1] = (byte)((dropped >> 8) & 0xFF);
            body[2] = (byte)((dropped >> 16) & 0xFF);
            body[3] = (byte)((dropped >> 24) & 0xFF);
            body[4] = (byte)(count & 0xFF);
            body[5] = (byte)((count >> 8) & 0xFF);
            body[6] = (byte)(payload.Length & 0xFF);
            body[7] = (byte)((payload.Length >> 8) & 0xFF);
            for (int i = 0; i < count; i++)
            {
                if (tags[i])
                {
                    body[ReplyHeaderBytes + (i >> 3)] |= (byte)(1 << (i & 7));
                }
            }
            Buffer.BlockCopy(payload, 0, body,
                ReplyHeaderBytes + bmLen, payload.Length);
            return body;
        }

        /// <summary>Parse a CmdDecodeRead reply. Returns null and names the
        /// reason in <paramref name="refusal"/> rather than handing back
        /// frames it is not sure of - a desynchronised stream decodes into
        /// values that are confident and wrong, which is the one outcome a
        /// protocol analyzer must never produce.</summary>
        public static List<HwDecodeFrame> DecodeReply(byte[] body, int length,
            out long dropped, out string refusal)
        {
            dropped = 0;
            refusal = string.Empty;
            if (body == null || length < ReplyHeaderBytes)
            {
                refusal = "a decode reply is at least " + ReplyHeaderBytes
                    + " bytes; this one is "
                    + (body == null ? 0 : length);
                return null;
            }
            if (length > body.Length) length = body.Length;
            dropped = (long)body[0] | ((long)body[1] << 8)
                | ((long)body[2] << 16) | ((long)body[3] << 24);
            int count = body[4] | (body[5] << 8);
            int payBytes = body[6] | (body[7] << 8);
            int bmLen = (count + 7) / 8;
            if (length != ReplyHeaderBytes + bmLen + payBytes)
            {
                refusal = "the reply is " + length + " bytes; its header "
                    + "describes " + (ReplyHeaderBytes + bmLen + payBytes);
                return null;
            }
            if (count > 0 && (body[ReplyHeaderBytes] & 1) == 0)
            {
                refusal = "frame 0 is marked COMPACT, and a compact frame "
                    + "has nothing to delta against";
                return null;
            }
            int full = 0;
            for (int i = 0; i < count; i++)
            {
                if ((body[ReplyHeaderBytes + (i >> 3)] & (1 << (i & 7))) != 0)
                {
                    full++;
                }
            }
            int need = full * HardwareDecodeTwin.FrameFullBytes
                + (count - full) * HardwareDecodeTwin.FrameCompactBytes;
            if (need != payBytes)
            {
                refusal = "the bitmap describes " + full + " full and "
                    + (count - full) + " compact frames, which need " + need
                    + " bytes; the header says " + payBytes;
                return null;
            }
            var frames = new List<HwDecodeFrame>(count);
            int at = ReplyHeaderBytes + bmLen;
            long lastStart = 0;
            int lastSlot = 0;
            int lastKind = 0;
            for (int i = 0; i < count; i++)
            {
                if ((body[ReplyHeaderBytes + (i >> 3)] & (1 << (i & 7))) != 0)
                {
                    long s = 0;
                    for (int b = 0; b < 8; b++)
                    {
                        s |= (long)body[at + b] << (8 * b);
                    }
                    var f = new HwDecodeFrame();
                    f.StartSample = s;
                    f.DurationSamples = body[at + 8] | (body[at + 9] << 8);
                    f.Slot = body[at + 10];
                    f.Kind = (HwFrameKind)body[at + 11];
                    f.Value = body[at + 12] | (body[at + 13] << 8);
                    f.Flags = body[at + 14] | (body[at + 15] << 8);
                    frames.Add(f);
                    at += HardwareDecodeTwin.FrameFullBytes;
                    lastStart = s;
                    lastSlot = f.Slot;
                    lastKind = (int)f.Kind;
                }
                else
                {
                    var f = new HwDecodeFrame();
                    f.StartSample = lastStart + body[at];
                    f.DurationSamples = 0;   // the one field COMPACT drops
                    f.Slot = lastSlot;
                    f.Kind = (HwFrameKind)lastKind;
                    f.Value = body[at + 1];
                    f.Flags = 0;
                    frames.Add(f);
                    at += HardwareDecodeTwin.FrameCompactBytes;
                    lastStart = f.StartSample;
                }
            }
            return frames;
        }

        /// <summary>How many bytes a reply of this shape occupies. The host
        /// uses it to size its request so the board never has to truncate.</summary>
        public static int ReplyBytes(int count, int fullCount)
        {
            if (count < 0) count = 0;
            if (fullCount < 0) fullCount = 0;
            if (fullCount > count) fullCount = count;
            return ReplyHeaderBytes + (count + 7) / 8
                + fullCount * HardwareDecodeTwin.FrameFullBytes
                + (count - fullCount) * HardwareDecodeTwin.FrameCompactBytes;
        }

        /// <summary>The most frames a 1024-byte ctl reply can carry if every
        /// one of them is FULL: 63. Derived, never typed in.</summary>
        public static int MaxFramesAllFull(int capBytes)
        {
            int n = 0;
            while (ReplyBytes(n + 1, n + 1) <= capBytes) n++;
            return n;
        }

        /// <summary>The most frames a 1024-byte ctl reply can carry when only
        /// frame 0 is FULL: 471.</summary>
        public static int MaxFramesMostlyCompact(int capBytes)
        {
            int n = 0;
            while (ReplyBytes(n + 1, 1) <= capBytes) n++;
            return n;
        }
    }

    /// <summary>The bandwidth arithmetic, in one place, so every readout in
    /// the app quotes the SAME number and nobody has to guess again.</summary>
    public static class DigitalWireBudget
    {
        /// <summary>The established UDP-based stream budget in bytes per second
        /// (10 MB/s for 100 Mbit/s Ethernet). It is not a measured TCP
        /// throughput guarantee.</summary>
        public const long LinkBytesPerSecond = 10L * 1000L * 1000L;

        public static int LaneBits(int laneMask)
        {
            int n = 0;
            // F-10: signed >> sign-extends forever on a negative mask (-1 is
            // the ALL-LANES wildcard), so the old loop never terminated.
            // Widen once and mask to 16 wires.
            uint m = ((uint)laneMask) & 0xFFFFu;
            while (m != 0) { n += (int)(m & 1u); m >>= 1; }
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
