// =====================================================================
// ENF OcsFFT — Core / Signals / DecoderFleet.cs
// ---------------------------------------------------------------------------
// R605 — the rest of the decoders on the board, and the floor underneath
// them.
//
// R604 put SPI and UART on the device. This file answers the other
// fourteen and the three things that were missing beneath all of them.
//
// THE THREE TIERS, AND WHY THERE ARE THREE
// ----------------------------------------
// The honest answer to "put the decoders on the board" is not sixteen
// engines. It is ten engines, four layers and two refusals:
//
//   A  ENGINE ON THE BOARD (10)
//      SPI UART I2C Parallel PS/2 Manchester 1-Wire I2S JTAG NEC-IR.
//      Each is a small edge-driven state machine, which is exactly what
//      an MCU is good at and exactly what the link is bad at carrying.
//
//   B  LAYER ON A BOARD ENGINE (4)
//      SMBus is I2C plus a PEC byte. Modbus, LIN and DMX are UART plus
//      framing rules. Putting a second engine on the device for each of
//      them would cost SRAM and buy nothing: the expensive part - the
//      per-sample bit recovery - is already running down there. The
//      host assembles the layer from the primitive's frames.
//
//   C  HOST ONLY, SAID OUT LOUD (2)
//      CAN and CAN-FD. Destuffing a variable-length frame and checking
//      a 15-bit CRC is not something this round can put on the device
//      honestly, so it does not pretend to. The app names them.
//
// THE THREE DEFECTS THIS ROUND FOUND IN R604'S OWN CODE
// -----------------------------------------------------
//   D6  the integer bit cell CORRUPTS bytes. At 1 MS/s and 115200 baud
//       the true cell is 8.68 samples and the field held 8; by the stop
//       bit the sampling instant had walked three quarters of a CELL and
//       bit 7 returned bit 6's level - with a clean stop bit, so nothing
//       warned anybody. Fixed with a 16.16 cell.
//   D7  a saturated duration said nothing. Now it raises LONG.
//   D8  nothing bounded what could be armed. Four slots at 20 MS/s is
//       80 M dispatches a second against a 480 MHz core - six cycles
//       each. The board now COSTS a configuration and refuses the ones
//       it cannot run, before the capture rather than after.
//
// THE PERFORMANCE STORY
// ---------------------
// Every engine here is edge-driven, so a run of identical samples
// contains at most one decision. The LA's compressor already produces
// (word, run) pairs, so feeding runs costs nothing to produce and turns
// a per-SAMPLE cost into a per-EDGE one. The law that makes it safe is
// the one the batteries hammer: FeedRun(word, n) produces exactly the
// frames n calls to Feed(word) produce - same values, same absolute
// indices, same flags.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Where a decoder can run, and why.</summary>
    public enum HwDecodeTier
    {
        /// <summary>An engine of its own on the board.</summary>
        BoardEngine = 0,
        /// <summary>The host adds a layer to a board engine's frames.</summary>
        BoardLayer = 1,
        /// <summary>The host decodes it, and the app says so.</summary>
        HostOnly = 2
    }

    /// <summary>One row of the catalogue: which of the app's sixteen
    /// decoders this is, where it runs, and what it leans on.</summary>
    public sealed class HwDecoderEntry
    {
        public readonly string Name;
        public readonly HwDecodeTier Tier;
        /// <summary>The device protocol it needs armed; None for tier C.</summary>
        public readonly HwProtocol Primitive;
        /// <summary>Why it is where it is — shown to the user, not a comment.</summary>
        public readonly string Reason;

        public HwDecoderEntry(string name, HwDecodeTier tier, HwProtocol primitive, string reason)
        {
            Name = name;
            Tier = tier;
            Primitive = primitive;
            Reason = reason;
        }
    }

    /// <summary>The ten device protocols, matching ENF_DEC_PROTO_* exactly.</summary>
    public static class HwProtocols
    {
        public const int None = 0;
        public const int Spi = 1;
        public const int Uart = 2;
        public const int I2c = 3;
        public const int Parallel = 4;
        public const int Ps2 = 5;
        public const int Manchester = 6;
        public const int OneWire = 7;
        public const int I2s = 8;
        public const int Jtag = 9;
        public const int NecIr = 10;
        public const int Max = 10;

        /// <summary>The caps word a current flash advertises: a bit per
        /// protocol id, and bit 0 (None) never set.
        ///
        /// <para>R631: this is an ASSUMPTION about a current flash, not an
        /// answer from the board in front of the user. Anything shown to
        /// him must come from EnfDevice.QueryDecodeCaps; this constant may
        /// only be used where no board has answered, and only when the
        /// sentence SAYS that is what happened.</para></summary>
        public const int CurrentCaps = 0x07FE;

        /// <summary>The decode wire version a current flash speaks. Must
        /// equal ENF_DEC_WIRE_VERSION and EnfProtocol.DecodeWireVersion —
        /// Core cannot reference Transport, so the three are pinned
        /// together by mirror_r631_decode_caps_provenance.py instead of by
        /// the compiler. R630 took it from 1 to 2 when the slot record
        /// grew to carry the six fields the engines actually read.</summary>
        public const int CapsVersion = 2;
    }

    /// <summary>R605 — the catalogue, and the only place that decides
    /// where a decoder runs. Nothing else in the app may guess.</summary>
    public static class DecoderFleet
    {
        // The names here are the decoders' OWN IDecoder.Name strings. They
        // are not a parallel list someone has to remember to update: the
        // battery enumerates the real registry and fails if any decoder is
        // missing from this table or any entry here names a decoder that
        // does not exist. The first draft of this file guessed six of them
        // wrong ("DMX" for "DMX512", "Parallel" for "Parallel bus") and the
        // whole feature would have silently done nothing.
        private static readonly HwDecoderEntry[] _all = new HwDecoderEntry[]
        {
            new HwDecoderEntry("SPI", HwDecodeTier.BoardEngine, HwProtocol.Spi,
                "a clocked shift register — the board follows the observed clock"),
            new HwDecoderEntry("UART", HwDecodeTier.BoardEngine, HwProtocol.Uart,
                "centre-sampled on a 16.16 bit cell, so the cell no longer drifts"),
            new HwDecoderEntry("I2C", HwDecodeTier.BoardEngine, HwProtocol.I2c,
                "START/STOP and a bit per SCL edge; a NACK flags its own byte"),
            new HwDecoderEntry("Parallel bus", HwDecodeTier.BoardEngine, HwProtocol.Parallel,
                "the best ratio of all — N lanes become one value on one strobe"),
            new HwDecoderEntry("PS/2", HwDecodeTier.BoardEngine, HwProtocol.Ps2,
                "eleven bits on the falling clock, odd parity checked on the board"),
            new HwDecoderEntry("Manchester", HwDecodeTier.BoardEngine, HwProtocol.Manchester,
                "the clock is recovered from the mid-bit transitions, and said so"),
            new HwDecoderEntry("1-Wire", HwDecodeTier.BoardEngine, HwProtocol.OneWire,
                "the bit is the low duration; reset and presence are reported"),
            new HwDecoderEntry("I2S", HwDecodeTier.BoardEngine, HwProtocol.I2s,
                "word-select picks the channel and each sample is labelled"),
            new HwDecoderEntry("JTAG", HwDecodeTier.BoardEngine, HwProtocol.Jtag,
                "the board shifts TDI and TDO; the TAP state machine stays here"),
            new HwDecoderEntry("NEC-IR", HwDecodeTier.BoardEngine, HwProtocol.NecIr,
                "pulse distance, with the 9 ms lead-in recognised as a header"),

            new HwDecoderEntry("SMBus", HwDecodeTier.BoardLayer, HwProtocol.I2c,
                "I2C plus a PEC byte — the expensive half already runs on the board"),
            new HwDecoderEntry("Modbus RTU", HwDecodeTier.BoardLayer, HwProtocol.Uart,
                "UART plus 3.5-character framing, assembled from the board's bytes"),
            new HwDecoderEntry("Modbus ASCII", HwDecodeTier.BoardLayer, HwProtocol.Uart,
                "UART plus colon/CRLF framing and the LRC"),
            new HwDecoderEntry("LIN", HwDecodeTier.BoardLayer, HwProtocol.Uart,
                "UART plus break detection and the PID check"),
            new HwDecoderEntry("DMX512", HwDecodeTier.BoardLayer, HwProtocol.Uart,
                "UART at 250 k plus the break and mark-after-break"),

            new HwDecoderEntry("CAN", HwDecodeTier.HostOnly, HwProtocol.None,
                "bit stuffing and a 15-bit CRC over a variable-length frame — "
                + "not honest to claim on the device this round"),
            new HwDecoderEntry("CAN FD", HwDecodeTier.HostOnly, HwProtocol.None,
                "the same, with a second bit rate inside the frame"),
            new HwDecoderEntry("Activity", HwDecodeTier.HostOnly, HwProtocol.None,
                "needs no protocol engine — the packed lane wire already carries "
                + "everything it reads, so offloading it would save nothing"),
        };

        /// <summary>All eighteen, in catalogue order.</summary>
        public static IList<HwDecoderEntry> All { get { return Array.AsReadOnly(_all); } }

        /// <summary>The entry for a decoder name, or null when the name is
        /// not one of the app's sixteen.</summary>
        public static HwDecoderEntry Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            for (int i = 0; i < _all.Length; i++)
            {
                if (string.Equals(_all[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return _all[i];
                }
            }
            return null;
        }

        /// <summary>Where this decoder will ACTUALLY run, given what the
        /// board said it can do. Never a guess, and never silent: an old
        /// flash answers caps = 0 and every decoder falls back by name.</summary>
        public static string PlanFor(string name, int caps)
        {
            HwDecoderEntry entry = Find(name);
            if (entry == null) return "host (not one of this app's decoders)";
            if (entry.Tier == HwDecodeTier.HostOnly)
            {
                return "host (" + entry.Reason + ")";
            }
            int bit = 1 << (int)entry.Primitive;
            if ((caps & bit) == 0)
            {
                return "host (this firmware does not offer " + entry.Primitive + ")";
            }
            return entry.Tier == HwDecodeTier.BoardEngine
                ? "board"
                : "board + host layer";
        }

        /// <summary>The one sentence the Logic Analyzer shows beside a
        /// decoder, so the user never has to open a document to learn
        /// where his numbers came from.</summary>
        public static string Describe(string name, int caps)
        {
            HwDecoderEntry entry = Find(name);
            if (entry == null) return name + ": not one of this app's decoders";
            return entry.Name + ": " + PlanFor(name, caps) + " \u00b7 " + entry.Reason;
        }

        /// <summary>How many of the sixteen this firmware can help with.</summary>
        public static int OffloadableCount(int caps)
        {
            int n = 0;
            for (int i = 0; i < _all.Length; i++)
            {
                if (_all[i].Tier == HwDecodeTier.HostOnly) continue;
                if ((caps & (1 << (int)_all[i].Primitive)) != 0) n++;
            }
            return n;
        }
    }

    /// <summary>R605 — the bit cell as 16.16 fixed point, and the drift
    /// the integer version used to cost. This is D6, in one place.</summary>
    public static class BitCell
    {
        public const int Q16 = 65536;
        /// <summary>Three samples a bit, exactly — the floor at which a
        /// centre sample is meaningfully inside its own cell.</summary>
        public const int MinQ16 = 3 * Q16;

        /// <summary>The exact cell, rounded to nearest. Matches
        /// ENF_DecodeCellQ16 bit for bit.</summary>
        public static long Q16Of(long rateHz, long baud)
        {
            if (baud <= 0) return 0;
            return ((rateHz << 16) + (baud / 2)) / baud;
        }

        /// <summary>How far the WHOLE-SAMPLE cell's sampling instant has
        /// walked from the true one, in cells, by the time it reads the
        /// given bit index. The stop bit of an 8-bit frame is index 9.
        ///
        /// <para>This is not a rounding nit. Above 0.5 the decoder is
        /// reading the neighbouring bit, and because the stop bit moves
        /// with it there is often no framing error to warn anybody.</para></summary>
        public static double DriftCells(double rateHz, double baud, int bitIndex)
        {
            if (baud <= 0.0 || rateHz <= 0.0) return 0.0;
            double exact = rateHz / baud;
            int whole = (int)exact;
            if (whole < 1) return double.PositiveInfinity;
            double trueAt = exact * (bitIndex + 0.5);
            double intAt = bitIndex >= 1
                ? whole + (whole / 2) + (bitIndex - 1) * whole
                : (whole / 2);
            return Math.Abs(trueAt - intAt) / exact;
        }

        /// <summary>True when the whole-sample cell would read the wrong
        /// bit by the stop bit of an 8-bit frame.</summary>
        public static bool WholeCellCorrupts(double rateHz, double baud)
        {
            return DriftCells(rateHz, baud, 9) > 0.5;
        }
    }

    /// <summary>R605 D8 — what an armed configuration costs per sample,
    /// and whether this core can really run it. The board refuses an
    /// over-subscribed set BEFORE the capture; this is the host's copy of
    /// that arithmetic so the UI can refuse it even earlier, with the
    /// reason on screen.</summary>
    public static class DecodeBudget
    {
        /// <summary>STM32H743 in the 480 MHz configuration.</summary>
        public const long CoreHz = 480000000L;
        /// <summary>One lane read plus the branch after it.</summary>
        public const int CyclesPerWorkUnit = 6;

        /// <summary>R656 (B13) — work units one slot costs a sample,
        /// MEASURED rather than asserted.
        ///
        /// <para>R605 charged "lanesUsed + 1 + timed" and nothing had ever
        /// checked it against an engine. tools/offload_parity benchmarks
        /// the real firmware (min of 9 runs × 400 reps × 50,000 samples,
        /// frames held at zero so the number is the per-sample scanning
        /// cost this formula claims to model). The formula spans 3.3×
        /// across the fleet; the engine spans 1.5×. An 8-lane parallel
        /// slot was charged 3.33× a SPI slot and measured 0.88× — an
        /// over-charge of 277%, paid as a REFUSAL of a configuration the
        /// board runs comfortably.</para>
        ///
        /// <para>The reason is that a lane is not a read: every lane of a
        /// sample arrives in one 16-bit word, so lane_of() is a shift and
        /// a mask on a register already in hand. The charge is therefore
        /// flat, calibrated on the most expensive configuration measured
        /// (SPI with MISO and CS, 1.09×) and rounded up, so nothing is
        /// under-charged. Must equal ENF_DEC_WU_PER_SLOT; the two are
        /// pinned together by mirror_r656_offload_parity.py.</para>
        ///
        /// <para><paramref name="lanesUsed"/> is kept in the signature
        /// because callers pass it and because the NEXT measurement may
        /// find a lane count that does cost something; it is deliberately
        /// unused rather than removed, and the mirror asserts that it is
        /// unused so nobody "fixes" it back into the arithmetic.</para></summary>
        public const int WorkUnitsPerSlot = 4;

        /// <summary>The UART vote window — the one piece of genuinely
        /// extra per-sample work, measured at +0..14% of a slot.</summary>
        public const int WorkUnitsVote = 1;

        public static int WorkUnits(HwProtocol proto, int lanesUsed, bool timed)
        {
            if (proto == HwProtocol.None) return 0;
            return WorkUnitsPerSlot;
        }

        /// <summary>The same, read off a configuration the user built.</summary>
        public static int WorkUnits(HwDecodeConfig cfg)
        {
            if (cfg == null || cfg.Protocol == HwProtocol.None) return 0;
            int lanes;
            bool timed;
            switch (cfg.Protocol)
            {
                case HwProtocol.Spi:
                    lanes = 2;
                    if (cfg.MisoLane >= 0) lanes++;
                    if (cfg.CsLane >= 0) lanes++;
                    timed = false;
                    break;
                case HwProtocol.Uart: lanes = 1; timed = true; break;
                case HwProtocol.I2c: lanes = 2; timed = false; break;
                case HwProtocol.Parallel: lanes = 1 + Math.Max(1, cfg.Lanes); timed = false; break;
                case HwProtocol.Ps2: lanes = 2; timed = false; break;
                case HwProtocol.Manchester: lanes = 1; timed = true; break;
                case HwProtocol.OneWire: lanes = 1; timed = true; break;
                case HwProtocol.I2s: lanes = 3; timed = false; break;
                case HwProtocol.Jtag:
                    lanes = 2;
                    if (cfg.DataLane >= 0) lanes++;
                    if (cfg.TdoLane >= 0) lanes++;
                    timed = false;
                    break;
                case HwProtocol.NecIr: lanes = 1; timed = true; break;
                default: return 0;
            }
            // R656: `lanes` and `timed` no longer price the slot — the
            // measurement says they do not. They are still computed so the
            // switch keeps refusing a protocol it does not know, and so the
            // next person to measure has the wiring in front of them.
            int units = WorkUnits(cfg.Protocol, lanes, timed);
            if (cfg.Protocol == HwProtocol.Uart
                && VoteSpan(cfg.ResolvedCellQ16 / (double)BitCell.Q16) != 0)
            {
                units += WorkUnitsVote;
            }
            return units;
        }

        /// <summary>R656 — the UART vote span, the same law the board
        /// resolves in ENF_DEC_VOTE_SPAN and the same one UartBytes has
        /// used since R105: floor(samplesPerBit / 4), capped.</summary>
        public const int VoteSpanMax = 32;

        public static int VoteSpan(double samplesPerBit)
        {
            if (!(samplesPerBit > 0.0)) return 0;
            int span = (int)Math.Floor(samplesPerBit / 4.0);
            return span > VoteSpanMax ? VoteSpanMax : span;
        }

        /// <summary>Work units the core affords per sample at this rate.</summary>
        public static double Available(double rateHz)
        {
            if (rateHz <= 0.0) return double.PositiveInfinity;
            return (CoreHz / CyclesPerWorkUnit) / rateHz;
        }

        /// <summary>What a set of slots needs, with the run fast path's
        /// credit applied. Nothing is credited to a timed engine, so the
        /// number leans pessimistic — the only safe direction.</summary>
        public static double Needed(IList<HwDecodeConfig> slots, double meanRun)
        {
            if (slots == null) return 0.0;
            if (meanRun < 1.0) meanRun = 1.0;
            double need = 0.0;
            for (int i = 0; i < slots.Count; i++)
            {
                HwDecodeConfig cfg = slots[i];
                if (cfg == null || cfg.Protocol == HwProtocol.None) continue;
                bool timed = cfg.Protocol == HwProtocol.Uart
                    || cfg.Protocol == HwProtocol.Manchester
                    || cfg.Protocol == HwProtocol.OneWire
                    || cfg.Protocol == HwProtocol.NecIr;
                need += WorkUnits(cfg) / (timed ? 1.0 : meanRun);
            }
            return need;
        }

        public static bool Fits(IList<HwDecodeConfig> slots, double rateHz, double meanRun)
        {
            return Needed(slots, meanRun) <= Available(rateHz);
        }

        /// <summary>The sentence the app shows when it refuses, or when it
        /// agrees. Either way it carries the two numbers, because a
        /// verdict with no arithmetic behind it is not an answer.</summary>
        public static string Describe(IList<HwDecodeConfig> slots, double rateHz, double meanRun)
        {
            double need = Needed(slots, meanRun);
            double have = Available(rateHz);
            string verdict = need <= have ? "fits" : "DOES NOT FIT";
            return need.ToString("0.##", CultureInfo.InvariantCulture) + " of "
                + have.ToString("0.##", CultureInfo.InvariantCulture)
                + " work units per sample at "
                + (rateHz / 1e6).ToString("0.###", CultureInfo.InvariantCulture)
                + " MS/s \u00b7 " + verdict;
        }

        /// <summary>The highest capture rate at which this set still runs.
        /// Algebra, not a table — the UI quotes it when it refuses.</summary>
        public static double MaxRate(IList<HwDecodeConfig> slots, double meanRun)
        {
            double need = Needed(slots, meanRun);
            if (need <= 0.0) return double.PositiveInfinity;
            return (CoreHz / CyclesPerWorkUnit) / need;
        }
    }
}
