// =====================================================================
// ENF OcsFFT — Core / Signals / ProtocolEncoderEngine.cs
// ---------------------------------------------------------------------------
// R189 / R189b — Hardware Timer + DMA Protocol Encoder, 64-Command TX Queue,
// Per-Command Bus-Idle Delay & Adjustable Repeat Interval / Rate Engine
//
// Compiles 1-wire, 2-wire, and 3-wire digital bus protocols into exact
// STM32H743 240 MHz timer + DMA2 compare tables (0% CPU jitter) paired
// 1-to-1 with OcsFFT's Logic Analyzer protocol decoders:
//
//   1-Wire (1 DMA timer pin — e.g. PH10 [TIM5] or PA8 [TIM1]):
//     * UART (8N1 / 8E1 / 8O1 — ASCII text or hex bytes)
//     * Modbus RTU (Addr + Func + Data + automatic CRC-16/MODBUS + >=1.8ms / 3.5-char idle)
//     * LIN 2.x (13-bit Sync Break + 0x55 + Protected ID + Data + Classic/Enhanced CS)
//     * 1-Wire (Reset/Presence + Write-0 60 us / Write-1 10 us slots + optional CRC-8)
//     * NEC IR (9 ms leader + 4.5 ms space + 32-bit Addr/~Addr/Cmd/~Cmd + 560 us stop)
//     * Manchester (IEEE 802.3 mid-bit transitions with resync-safe framing)
//     * CAN 2.0A Wire (SOF + 11-bit ID + DLC + Data + CRC-15 + bit stuffing + ACK + EOF)
//
//   2-Wire (2 independent DMA timers started within <10 ns via CmdPwmSyncStart):
//     * I2C Master Frame (START, 7-bit Addr + R/W, ACK, Data bytes, STOP)
//     * SMBus (I2C framing + automatic SMBus CRC-8 PEC byte)
//
//   3-Wire (3 independent DMA timers started within <10 ns via CmdPwmSyncStart):
//     * SPI Master Frame (SCLK, MOSI, active-low CS; Mode 0..3 CPOL/CPHA, 2 ticks/half-clk)
//     * I2S Philips Stereo (SCK/BCLK, WS, SD; 1-clock WS delay + 16-bit stereo words)
//
// Precision Timing & TX Command Queue (up to 64 commands):
//   * Per-Command Delay (us / ms / s / ticks): bakes short delays directly into
//     the <=4096-pt STM32 DMA2 compare table (0.000 ns jitter) and automatically
//     splits macro-delays (e.g. 25 ms sensor conversion wait) into parked-idle
//     DMA_NORMAL bursts with exact host Stopwatch pacing.
//   * Repeat Interval / Rate (ms / us / s / Hz / ticks): bakes short repeat
//     intervals directly into circular/burst hardware DMA (0% CPU) and paces
//     longer repeat intervals / Hz rates cleanly across both Nx and ∞ modes.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core.Signals
{
    public enum EncoderProtocolKind
    {
        Uart = 0,
        ModbusRtu = 1,
        Lin = 2,
        OneWire = 3,
        NecIr = 4,
        Manchester = 5,
        CanWire = 6,
        I2c = 7,
        Smbus = 8,
        Spi = 9,
        I2s = 10
    }

    public enum EncoderRepeatMode
    {
        SingleShot = 0,
        BurstCount = 1,
        ContinuousLoop = 2
    }

    public enum EncoderTimeUnit
    {
        Microseconds = 0,
        Milliseconds = 1,
        Seconds = 2,
        Ticks = 3,
        RateHz = 4
    }

    public sealed class ProtocolQueueCommand
    {
        /// <summary>Target 7-bit address (I2C/SMBus/NEC), Slave ID (Modbus),
        /// 6-bit Frame ID (LIN), or 11-bit ID (CAN).</summary>
        public int Address = 0x50;
        /// <summary>Read flag for I2C/SMBus, Enhanced-checksum flag for LIN,
        /// or Append-CRC8 flag for 1-Wire.</summary>
        public bool Flag;
        /// <summary>Register / Command code (SMBus / Modbus func / NEC cmd).</summary>
        public int SubCommand = 0x01;
        /// <summary>Hex byte list ("45 4E 46" or "0x00, 0x42") or UART text ("text:Hello ENF\r\n").</summary>
        public string Payload = "45 4E 46";
        /// <summary>Legacy/tick idle count after this command (used when PostDelayValue &lt;= 0
        /// or PostDelayUnit == Ticks).</summary>
        public int PostGapTicks = 8;
        /// <summary>R189b: Explicit post-command bus-idle delay value in PostDelayUnit
        /// (0 = use PostGapTicks).</summary>
        public double PostDelayValue;
        /// <summary>R189b: Physical unit for PostDelayValue (us, ms, s, or ticks).</summary>
        public EncoderTimeUnit PostDelayUnit = EncoderTimeUnit.Microseconds;

        public string DelayBadgeText()
        {
            if (PostDelayValue > 0.0 && PostDelayUnit != EncoderTimeUnit.Ticks)
            {
                string val = PostDelayValue.ToString("0.###", CultureInfo.InvariantCulture);
                switch (PostDelayUnit)
                {
                    case EncoderTimeUnit.Microseconds: return "+" + val + " us";
                    case EncoderTimeUnit.Milliseconds: return "+" + val + " ms";
                    case EncoderTimeUnit.Seconds: return "+" + val + " s";
                    default: break;
                }
            }
            int t = PostDelayValue > 0.0 && PostDelayUnit == EncoderTimeUnit.Ticks
                ? (int)Math.Round(PostDelayValue)
                : PostGapTicks;
            return "+" + Math.Max(0, t).ToString(CultureInfo.InvariantCulture) + "t";
        }

        public string Summary(EncoderProtocolKind kind)
        {
            string p = (Payload ?? string.Empty).Trim();
            if (p.Length > 26) p = p.Substring(0, 23) + "...";
            string dly = "  " + DelayBadgeText();
            switch (kind)
            {
                case EncoderProtocolKind.Uart:
                    return "UART [" + p + "]" + dly;
                case EncoderProtocolKind.ModbusRtu:
                    return "MB 0x" + (Address & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " Fn 0x" + (SubCommand & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " [" + p + "] +CRC16" + dly;
                case EncoderProtocolKind.Lin:
                    return "LIN ID 0x" + (Address & 0x3F).ToString("X2", CultureInfo.InvariantCulture)
                        + (Flag ? " Enh" : " Cls") + " [" + p + "]" + dly;
                case EncoderProtocolKind.OneWire:
                    return "1-Wire Reset + [" + p + "]" + (Flag ? " +CRC8" : "") + dly;
                case EncoderProtocolKind.NecIr:
                    return "NEC Addr 0x" + (Address & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " Cmd 0x" + (SubCommand & 0xFF).ToString("X2", CultureInfo.InvariantCulture) + dly;
                case EncoderProtocolKind.Manchester:
                    return "Manch [" + p + "]" + dly;
                case EncoderProtocolKind.CanWire:
                    return "CAN ID 0x" + (Address & 0x7FF).ToString("X3", CultureInfo.InvariantCulture)
                        + " [" + p + "] +CRC15" + dly;
                case EncoderProtocolKind.I2c:
                    return "I2C 0x" + (Address & 0x7F).ToString("X2", CultureInfo.InvariantCulture)
                        + (Flag ? " R" : " W") + " [" + p + "]" + dly;
                case EncoderProtocolKind.Smbus:
                    return "SMBus 0x" + (Address & 0x7F).ToString("X2", CultureInfo.InvariantCulture)
                        + " Cmd 0x" + (SubCommand & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " [" + p + "] +PEC" + dly;
                case EncoderProtocolKind.Spi:
                    return "SPI CS [" + p + "]" + dly;
                default:
                    return "I2S [" + p + "]" + dly;
            }
        }
    }

    public sealed class ProtocolBurstSegment
    {
        /// <summary>Lane-packed word per carrier tick (bit r = wire role r).</summary>
        public uint[] Words = new uint[0];
        /// <summary>Per-role duty fractions (0.0 or 1.0) of length Words.Length.</summary>
        public double[][] RoleDuties = new double[0][];
        /// <summary>Hardware RepeatCount for this segment (0 = infinite circular, &gt;=1 = finite DMA_NORMAL).</summary>
        public int HardwareRepeatCount = 1;
        /// <summary>R189b: Host-paced bus-idle wait (seconds) after this burst finishes
        /// when a macro-delay exceeds the 4,096-point DMA table.</summary>
        public double PostDelaySeconds;

        public int Points { get { return Words != null ? Words.Length : 0; } }
    }

    public sealed class ProtocolBitCell
    {
        public int StartTick;
        public int EndTick;
        public int BitValue;      // 0 or 1, or -1 for framing marker (S / P / Sp / RST / PRS / LDR / WS)
        public string Tag = "";   // "0", "1", "S", "P", "Sp", "ACK", "STF", "RST", "PRS", "LDR", "SPC", "WS"
        public int DataRoleIndex; // 0 for 1-wire, 1 (SDA/MOSI) for I2C/SMBus/SPI, 2 (SD) for I2S
    }

    public sealed class ProtocolCycleSpan
    {
        public int CommandIndex;
        public int StartTick;
        public int EndTick;
        public string Label = "";
        public bool IsFraming;
    }

    public sealed class ProtocolCommandSpan
    {
        public int CommandIndex;
        public int StartTick;
        public int EndTick;
        public string SummaryLabel = "";
        public string DecodedLabel = "";
        public bool VerifiedOk;
        // The command's immutable-by-convention payload for a synthetic SPI
        // byte-for-byte preview check; null for other protocols.
        internal byte[] ExpectedSpiBytes;
        /// <summary>True only when this command fits one atomic hardware DMA table. Oversized commands remain fully previewable/decode-verifiable but cannot be sent as a false multi-burst approximation.</summary>
        public bool HardwareAtomic;
    }

    public sealed class CompiledProtocolPlan
    {
        public EncoderProtocolKind Protocol;
        // SPI mode used to generate PreviewWords; the verifier must not
        // silently accept a different mode even when some bytes happen to match.
        internal int PreviewSpiCpol;
        internal int PreviewSpiCpha;
        public string[] Roles = new string[0];
        public int[] Outputs = new int[0];
        public int[] Timers = new int[0];
        public double NominalRateHz;
        public int TicksPerBit = 1;
        public double TargetCarrierHz;
        public PwmClockSolver.PwmClockPlan Clock;
        public EncoderRepeatMode RepeatMode;
        public int RequestedRepeatCount = 1;
        public int CommandCount;
        public bool SingleAtomicDmaBuffer;
        /// <summary>R189b: True when Nx or ∞ repeat is paced across passes on the host
        /// (e.g. macro inter-command delay or macro repeat interval &gt; 4,096 DMA ticks).</summary>
        public bool PacedRepeat;
        /// <summary>R189b: Requested idle interval between consecutive pass repeats (seconds).</summary>
        public double RepeatIntervalSeconds;
        /// <summary>R189b: Remaining host wait after the last segment of a pass before
        /// firing the next pass (0 when baked directly into the single DMA table).</summary>
        public double TailRepeatWaitSeconds;
        /// <summary>R189b: Sum of macro inter-command delays inside one pass (seconds).</summary>
        public double IntraPassMacroDelaySeconds;
        public readonly List<ProtocolBurstSegment> Segments = new List<ProtocolBurstSegment>();
        /// <summary>Single-pass template segments used when PacedRepeat == true.</summary>
        public readonly List<ProtocolBurstSegment> PassTemplateSegments = new List<ProtocolBurstSegment>();
        /// <summary>Full preview words across one compiled pass (bit r = role r).</summary>
        public uint[] PreviewWords = new uint[0];
        /// <summary>Idle level (0 or 1) per wire role for clean post-burst parking.</summary>
        public int[] IdleLevels = new int[0];
        /// <summary>True when LIN queue uses Enhanced (LIN 2.x) checksum so VerifyDecodeRoundTrip matches.</summary>
        public bool LinEnhancedChecksum;
        /// <summary>R190: Per-command start/end spans + decoded round-trip verdicts for chart preview.</summary>
        public readonly List<ProtocolCommandSpan> CommandSpans = new List<ProtocolCommandSpan>();
        /// <summary>R190: Per-byte/word/symbol cycle spans with protocol-standard start/end boundaries.</summary>
        public readonly List<ProtocolCycleSpan> CycleSpans = new List<ProtocolCycleSpan>();
        /// <summary>R190: Per-bit cells (0 / 1 / Start / Stop / ACK / Stuff) driving the Reference Clock &amp; dashed grid.</summary>
        public readonly List<ProtocolBitCell> BitCells = new List<ProtocolBitCell>();

        public int TotalCompiledTicks { get { return PreviewWords != null ? PreviewWords.Length : 0; } }

        public double ActualBitRateHz
        {
            get
            {
                return (Clock != null && !Clock.Refused && TicksPerBit > 0)
                    ? (Clock.Fout / TicksPerBit)
                    : 0.0;
            }
        }

        public double ActiveWireDurationSeconds
        {
            get
            {
                if (Clock == null || Clock.Refused || Clock.Fout <= 0.0) return 0.0;
                long ticks = 0;
                IList<ProtocolBurstSegment> src = PassTemplateSegments.Count > 0 ? PassTemplateSegments : Segments;
                for (int i = 0; i < src.Count; i++)
                {
                    ticks += src[i].Points;
                }
                return ticks / Clock.Fout;
            }
        }

        public double SinglePassDurationSeconds
        {
            get
            {
                return ActiveWireDurationSeconds + IntraPassMacroDelaySeconds + TailRepeatWaitSeconds;
            }
        }

        public double EffectiveRepeatRateHz
        {
            get
            {
                double p = SinglePassDurationSeconds;
                return p > 0.0 ? (1.0 / p) : 0.0;
            }
        }
    }

    public static class ProtocolEncoderEngine
    {
        public const int MaxQueueCommands = 64;
        public const int MaxDmaPoints = 4096;
        public const double DefaultTimerClockHz = 240000000.0;

        public static string DisplayName(EncoderProtocolKind kind)
        {
            switch (kind)
            {
                case EncoderProtocolKind.Uart: return "UART (8N1/Parity)";
                case EncoderProtocolKind.ModbusRtu: return "Modbus RTU (+CRC16)";
                case EncoderProtocolKind.Lin: return "LIN 2.x (+Break/PID/CS)";
                case EncoderProtocolKind.OneWire: return "1-Wire (Reset + Slots)";
                case EncoderProtocolKind.NecIr: return "NEC IR (Baseband)";
                case EncoderProtocolKind.Manchester: return "Manchester (IEEE 802.3)";
                case EncoderProtocolKind.CanWire: return "CAN 2.0A Wire (+Stuff/CRC15)";
                case EncoderProtocolKind.I2c: return "I2C Master (SCL + SDA)";
                case EncoderProtocolKind.Smbus: return "SMBus Master (+PEC CRC8)";
                case EncoderProtocolKind.Spi: return "SPI Master (SCLK + MOSI + CS)";
                default: return "I2S Philips Stereo (SCK + WS + SD)";
            }
        }

        public static string[] RolesFor(EncoderProtocolKind kind)
        {
            switch (kind)
            {
                case EncoderProtocolKind.I2c:
                case EncoderProtocolKind.Smbus:
                    return new[] { "SCL", "SDA" };
                case EncoderProtocolKind.Spi:
                    return new[] { "SCLK", "MOSI", "CS" };
                case EncoderProtocolKind.I2s:
                    return new[] { "SCK", "WS", "SD" };
                default:
                    return new[] { "TX" };
            }
        }

        public static int[] IdleLevelsFor(EncoderProtocolKind kind, int spiCpol)
        {
            switch (kind)
            {
                case EncoderProtocolKind.I2c:
                case EncoderProtocolKind.Smbus:
                    return new[] { 1, 1 };
                case EncoderProtocolKind.Spi:
                    return new[] { spiCpol != 0 ? 1 : 0, 0, 1 };
                case EncoderProtocolKind.I2s:
                    return new[] { 0, 1, 0 };
                default:
                    return new[] { 1 };
            }
        }

        public static double DefaultRateFor(EncoderProtocolKind kind)
        {
            switch (kind)
            {
                case EncoderProtocolKind.Uart: return 115200.0;
                case EncoderProtocolKind.ModbusRtu: return 115200.0;
                case EncoderProtocolKind.Lin: return 19200.0;
                case EncoderProtocolKind.OneWire: return 100000.0; // 10 us tick grid
                case EncoderProtocolKind.NecIr: return 1785.714;   // ~560 us unit tick
                case EncoderProtocolKind.Manchester: return 100000.0;
                case EncoderProtocolKind.CanWire: return 125000.0;
                case EncoderProtocolKind.I2c: return 100000.0;
                case EncoderProtocolKind.Smbus: return 100000.0;
                case EncoderProtocolKind.Spi: return 250000.0;
                default: return 100000.0;
            }
        }

        public static List<ProtocolQueueCommand> DefaultDemoQueue(EncoderProtocolKind kind)
        {
            var list = new List<ProtocolQueueCommand>();
            switch (kind)
            {
                case EncoderProtocolKind.Uart:
                    list.Add(new ProtocolQueueCommand { Payload = "text:ENF", PostDelayValue = 100, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 12 });
                    list.Add(new ProtocolQueueCommand { Payload = "text:OK\\r\\n", PostDelayValue = 200, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 24 });
                    break;
                case EncoderProtocolKind.ModbusRtu:
                    list.Add(new ProtocolQueueCommand { Address = 0x01, SubCommand = 0x03, Payload = "00 00 00 02", PostDelayValue = 2.0, PostDelayUnit = EncoderTimeUnit.Milliseconds, PostGapTicks = 230 });
                    list.Add(new ProtocolQueueCommand { Address = 0x01, SubCommand = 0x06, Payload = "00 10 12 34", PostDelayValue = 2.0, PostDelayUnit = EncoderTimeUnit.Milliseconds, PostGapTicks = 230 });
                    break;
                case EncoderProtocolKind.Lin:
                    list.Add(new ProtocolQueueCommand { Address = 0x10, Flag = false, Payload = "2A 01", PostDelayValue = 1.0, PostDelayUnit = EncoderTimeUnit.Milliseconds, PostGapTicks = 20 });
                    break;
                case EncoderProtocolKind.OneWire:
                    list.Add(new ProtocolQueueCommand { Flag = true, Payload = "33", PostDelayValue = 200, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 20 });
                    break;
                case EncoderProtocolKind.NecIr:
                    list.Add(new ProtocolQueueCommand { Address = 0x04, SubCommand = 0x1A, Payload = "", PostDelayValue = 12, PostDelayUnit = EncoderTimeUnit.Milliseconds, PostGapTicks = 22 });
                    break;
                case EncoderProtocolKind.Manchester:
                    list.Add(new ProtocolQueueCommand { Payload = "45 4E 46", PostDelayValue = 100, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 20 });
                    break;
                case EncoderProtocolKind.CanWire:
                    list.Add(new ProtocolQueueCommand { Address = 0x123, Payload = "45 4E 46", PostDelayValue = 100, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 12 });
                    break;
                case EncoderProtocolKind.I2c:
                    list.Add(new ProtocolQueueCommand { Address = 0x50, Flag = false, Payload = "00 42 A5", PostDelayValue = 50, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 20 });
                    list.Add(new ProtocolQueueCommand { Address = 0x50, Flag = true, Payload = "7F", PostDelayValue = 50, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 20 });
                    break;
                case EncoderProtocolKind.Smbus:
                    list.Add(new ProtocolQueueCommand { Address = 0x50, Flag = false, SubCommand = 0x01, Payload = "2A", PostDelayValue = 50, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 20 });
                    break;
                case EncoderProtocolKind.Spi:
                    list.Add(new ProtocolQueueCommand { Payload = "9F 45 4E", PostDelayValue = 20, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 20 });
                    list.Add(new ProtocolQueueCommand { Payload = "06", PostDelayValue = 20, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 20 });
                    break;
                default:
                    list.Add(new ProtocolQueueCommand { Payload = "12 34 56 78", PostDelayValue = 20, PostDelayUnit = EncoderTimeUnit.Microseconds, PostGapTicks = 8 });
                    break;
            }
            return list;
        }

        /// <summary>Parse either "text:Hello\r\n" or hex/decimal bytes ("45 4E 46" / "0x45, 0x4E").</summary>
        public static byte[] ParsePayloadBytes(string payload, bool defaultAsText)
        {
            if (string.IsNullOrEmpty(payload)) return new byte[0];
            string trimmed = payload.Trim();
            if (trimmed.StartsWith("text:", StringComparison.OrdinalIgnoreCase))
            {
                return UnescapeAsciiBytes(trimmed.Substring(5));
            }
            if (trimmed.StartsWith("hex:", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(4).Trim();
                defaultAsText = false;
            }
            if (defaultAsText)
            {
                return UnescapeAsciiBytes(payload);
            }
            if (trimmed.Length == 0) return new byte[0];
            string[] parts = trimmed.Split(new[] { ' ', ',', ';', '\t', '\r', '\n', '-' },
                StringSplitOptions.RemoveEmptyEntries);
            var bytes = new List<byte>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                if (tok.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    tok = tok.Substring(2);
                }
                byte b;
                if (!byte.TryParse(tok, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                {
                    throw new ArgumentException("Invalid hex byte '" + parts[i]
                        + "' (use hex pairs like '45 4E 46' or 'text:ENF').");
                }
                bytes.Add(b);
            }
            return bytes.ToArray();
        }

        private static byte[] UnescapeAsciiBytes(string s)
        {
            var list = new List<byte>(s != null ? s.Length : 0);
            if (string.IsNullOrEmpty(s)) return list.ToArray();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    if (n == 'r') { list.Add((byte)'\r'); i++; continue; }
                    if (n == 'n') { list.Add((byte)'\n'); i++; continue; }
                    if (n == 't') { list.Add((byte)'\t'); i++; continue; }
                    if (n == '0') { list.Add(0); i++; continue; }
                    if (n == '\\') { list.Add((byte)'\\'); i++; continue; }
                }
                list.Add((byte)(c & 0xFF));
            }
            return list.ToArray();
        }

        /// <summary>Validate pin &amp; timer assignments: each wire role must sit on
        /// its own distinct DMA-capable timer because STM32 timers have one UDE DMA
        /// request per timer (leaving the 4th DMA2 stream free for Port H Logic Analyzer).</summary>
        public static string ValidatePinAssignment(
            EncoderProtocolKind kind,
            int[] outputs,
            int[] outputTimers,
            bool[] outputPatternCapable,
            bool sharedTimerCapable = false,
            int[] outputChannels = null)
        {
            string[] roles = RolesFor(kind);
            if (outputs == null || outputs.Length != roles.Length)
            {
                return DisplayName(kind) + " requires " + roles.Length + " output pin(s).";
            }
            if (outputTimers == null || outputPatternCapable == null
                || outputTimers.Length != roles.Length
                || outputPatternCapable.Length != roles.Length)
            {
                return "Internal pin descriptor mismatch.";
            }
            for (int i = 0; i < roles.Length; i++)
            {
                if (outputs[i] < 0)
                {
                    return "Select an output pin for " + roles[i] + ".";
                }
                if (!outputPatternCapable[i])
                {
                    return roles[i] + " is assigned to TIM" + outputTimers[i]
                        + ", which has no hardware update-DMA request (choose PA8/TIM1, PB8/TIM16, PB9/TIM17, or PH10/TIM5).";
                }
                for (int j = 0; j < i; j++)
                {
                    if (outputs[i] == outputs[j])
                    {
                        return roles[j] + " and " + roles[i] + " cannot share the same output pin.";
                    }
                    if (outputTimers[i] == outputTimers[j])
                    {
                        // One physical compare register cannot encode two independent
                        // roles (TIM17 CH1 and CH1N alias). Old boards still require
                        // separate timers. New firmware can fan TIM1_UP out through
                        // DMAMUX to CCR1/2/3, with one counter for every wire.
                        if (!sharedTimerCapable || outputTimers[i] != 1
                            || outputChannels == null || outputChannels.Length != roles.Length)
                            return roles[j] + " and " + roles[i] + " share TIM"
                                + outputTimers[i] + ": this firmware requires separate timers for those pins.";
                        if (outputChannels[i] == outputChannels[j])
                            return roles[j] + " and " + roles[i]
                                + " share the same compare channel; choose independent timer channels.";
                    }
                }
            }
            return string.Empty;
        }

        public static double UnitToSeconds(double value, EncoderTimeUnit unit, double carrierHz)
        {
            if (value <= 0.0 || double.IsNaN(value) || double.IsInfinity(value)) return 0.0;
            switch (unit)
            {
                case EncoderTimeUnit.Microseconds: return value * 1e-6;
                case EncoderTimeUnit.Milliseconds: return value * 1e-3;
                case EncoderTimeUnit.Seconds: return value;
                case EncoderTimeUnit.Ticks: return carrierHz > 0.0 ? (value / carrierHz) : 0.0;
                default: return 0.0;
            }
        }

        public static CompiledProtocolPlan Compile(
            EncoderProtocolKind kind,
            IList<ProtocolQueueCommand> commands,
            double nominalRateHz,
            int uartParityMode,
            int spiCpol,
            int spiCpha,
            EncoderRepeatMode repeatMode,
            int repeatCount,
            int[] outputs,
            int[] outputTimers,
            bool[] outputPatternCapable)
        {
            return CompileWithTiming(kind, commands, nominalRateHz, uartParityMode, spiCpol, spiCpha,
                repeatMode, repeatCount, outputs, outputTimers, outputPatternCapable,
                false, DefaultTimerClockHz, 0.0, EncoderTimeUnit.Milliseconds);
        }

        public static CompiledProtocolPlan CompileWithTiming(
            EncoderProtocolKind kind,
            IList<ProtocolQueueCommand> commands,
            double nominalRateHz,
            int uartParityMode, // 0=None, 1=Even, 2=Odd
            int spiCpol,
            int spiCpha,
            EncoderRepeatMode repeatMode,
            int repeatCount,
            int[] outputs,
            int[] outputTimers,
            bool[] outputPatternCapable,
            bool allTimersWide32,
            double timerClockHz,
            double repeatIntervalValue,
            EncoderTimeUnit repeatIntervalUnit,
            bool sharedTimerCapable = false,
            int[] outputChannels = null)
        {
            if (commands == null || commands.Count == 0)
            {
                throw new ArgumentException("The TX command queue is empty — add at least 1 command.");
            }
            if (commands.Count > MaxQueueCommands)
            {
                throw new ArgumentException("The TX command queue holds at most "
                    + MaxQueueCommands + " commands (got " + commands.Count + ").");
            }
            string pinErr = ValidatePinAssignment(kind, outputs, outputTimers,
                outputPatternCapable, sharedTimerCapable, outputChannels);
            if (pinErr.Length != 0)
            {
                throw new ArgumentException(pinErr);
            }
            if (!(nominalRateHz > 0.0) || double.IsNaN(nominalRateHz) || double.IsInfinity(nominalRateHz))
            {
                throw new ArgumentException("Rate / Baud must be a positive number.");
            }
            if (repeatMode == EncoderRepeatMode.BurstCount && (repeatCount < 1 || repeatCount > 10000))
            {
                throw new ArgumentException("Repeat count must be 1..10000.");
            }
            if (repeatIntervalValue < 0.0 || double.IsNaN(repeatIntervalValue) || double.IsInfinity(repeatIntervalValue))
            {
                throw new ArgumentException("Repeat interval / rate must be >= 0.");
            }

            int ticksPerBit = TicksPerBitFor(kind);
            double carrierHz = CarrierHzFor(kind, nominalRateHz, ticksPerBit);
            bool useWide32 = RolesFor(kind).Length == 1 && allTimersWide32;
            PwmClockSolver.PwmClockPlan clk = PwmClockSolver.Solve(timerClockHz, carrierHz, useWide32);
            if (clk.Refused)
            {
                throw new ArgumentException("Timer clock cannot synthesize " + carrierHz.ToString("0.#", CultureInfo.InvariantCulture)
                    + " Hz: " + clk.Refusal);
            }

            string[] roles = RolesFor(kind);
            int[] idleLevels = IdleLevelsFor(kind, spiCpol);
            uint idleWord = PackIdleWord(idleLevels);
            int minPostTicks = MinPostCommandTicksFor(kind, clk.Fout);

            var commandTelemetry = new List<EncodedCommandTelemetry>(commands.Count);
            var commandGapTicksExact = new List<long>(commands.Count);
            for (int c = 0; c < commands.Count; c++)
            {
                ProtocolQueueCommand cmd = commands[c];
                if (cmd == null) throw new ArgumentException("Command #" + (c + 1) + " is null.");
                EncodedCommandTelemetry enc = EncodeSingleCommandWithTelemetry(kind, cmd, c, uartParityMode, spiCpol, spiCpha);
                long reqTicks = 0;
                if (cmd.PostDelayValue > 0.0 && cmd.PostDelayUnit != EncoderTimeUnit.Ticks)
                {
                    double sec = UnitToSeconds(cmd.PostDelayValue, cmd.PostDelayUnit, clk.Fout);
                    reqTicks = (long)Math.Round(sec * clk.Fout);
                }
                else if (cmd.PostDelayValue > 0.0 && cmd.PostDelayUnit == EncoderTimeUnit.Ticks)
                {
                    reqTicks = (long)Math.Round(cmd.PostDelayValue);
                }
                else
                {
                    reqTicks = Math.Max(0, cmd.PostGapTicks);
                }
                if (reqTicks < minPostTicks && c + 1 < commands.Count)
                {
                    reqTicks = minPostTicks;
                }
                else if (reqTicks < 2)
                {
                    reqTicks = Math.Max(2, minPostTicks > 8 ? 8 : minPostTicks);
                }
                commandTelemetry.Add(enc);
                commandGapTicksExact.Add(reqTicks);
            }

            var plan = new CompiledProtocolPlan
            {
                Protocol = kind,
                PreviewSpiCpol = spiCpol != 0 ? 1 : 0,
                PreviewSpiCpha = spiCpha != 0 ? 1 : 0,
                Roles = roles,
                Outputs = (int[])outputs.Clone(),
                Timers = (int[])outputTimers.Clone(),
                NominalRateHz = nominalRateHz,
                TicksPerBit = ticksPerBit,
                TargetCarrierHz = carrierHz,
                Clock = clk,
                RepeatMode = repeatMode,
                RequestedRepeatCount = repeatMode == EncoderRepeatMode.SingleShot
                    ? 1
                    : (repeatMode == EncoderRepeatMode.ContinuousLoop ? 0 : Math.Max(1, repeatCount)),
                CommandCount = commands.Count,
                IdleLevels = idleLevels,
                LinEnhancedChecksum = (kind == EncoderProtocolKind.Lin && commands.Count > 0 && commands[0] != null && commands[0].Flag)
            };

            // Pack commands into <= 4096-point hardware DMA segments while building the
            // continuous interactive preview + bit/cycle/command telemetry across 1..2048+ byte payloads.
            int leadTicks = LeadIdleTicksFor(kind, clk.Fout);
            var passSegments = new List<ProtocolBurstSegment>();
            var preview = new List<uint>();
            AppendRepeat(preview, idleWord, leadTicks);

            var cur = new List<uint>();
            AppendRepeat(cur, idleWord, leadTicks);
            double intraMacroSec = 0.0;
            int lastTrailTicks = 0; // idle already present after the final command

            for (int c = 0; c < commandTelemetry.Count; c++)
            {
                EncodedCommandTelemetry enc = commandTelemetry[c];
                uint[] core = enc.CoreWords;
                long gapTicks = commandGapTicksExact[c];
                bool isLastCmd = (c + 1 == commandTelemetry.Count);

                // Offset command/cycle/bit telemetry onto the continuous preview timeline
                int cmdPreviewStart = preview.Count;
                preview.AddRange(core);
                int cmdPreviewEnd = preview.Count;
                plan.CommandSpans.Add(new ProtocolCommandSpan
                {
                    CommandIndex = c,
                    StartTick = cmdPreviewStart,
                    EndTick = cmdPreviewEnd,
                    SummaryLabel = "#" + (c + 1).ToString(CultureInfo.InvariantCulture) + " " + commands[c].Summary(kind),
                    DecodedLabel = "",
                    VerifiedOk = false,
                    ExpectedSpiBytes = enc.ExpectedSpiBytes,
                    HardwareAtomic = enc.HardwareSlices.Count == 1 && enc.HardwareSlices[0].Length + leadTicks + 2 <= MaxDmaPoints
                });
                for (int ci = 0; ci < enc.Cycles.Count; ci++)
                {
                    ProtocolCycleSpan cy = enc.Cycles[ci];
                    plan.CycleSpans.Add(new ProtocolCycleSpan
                    {
                        CommandIndex = c,
                        StartTick = cmdPreviewStart + cy.StartTick,
                        EndTick = cmdPreviewStart + cy.EndTick,
                        Label = cy.Label,
                        IsFraming = cy.IsFraming
                    });
                }
                for (int bi = 0; bi < enc.Bits.Count; bi++)
                {
                    ProtocolBitCell bc = enc.Bits[bi];
                    plan.BitCells.Add(new ProtocolBitCell
                    {
                        StartTick = cmdPreviewStart + bc.StartTick,
                        EndTick = cmdPreviewStart + bc.EndTick,
                        BitValue = bc.BitValue,
                        Tag = bc.Tag,
                        DataRoleIndex = bc.DataRoleIndex
                    });
                }

                int previewGap = (int)Math.Min(Math.Max((long)(isLastCmd ? 4 : minPostTicks), gapTicks), 320L);
                AppendRepeat(preview, idleWord, previewGap);

                // Emit one or more <=4096-point hardware DMA slices for this command
                for (int si = 0; si < enc.HardwareSlices.Count; si++)
                {
                    uint[] slice = enc.HardwareSlices[si];
                    bool isLastSlice = (si + 1 == enc.HardwareSlices.Count);

                    if (cur.Count + slice.Length + 2 > MaxDmaPoints && cur.Count > leadTicks)
                    {
                        if (cur.Count < MaxDmaPoints) cur.Add(idleWord);
                        else cur[cur.Count - 1] = idleWord;
                        passSegments.Add(BuildSegment(cur.ToArray(), roles.Length, 1, 0.0));
                        cur.Clear();
                        AppendRepeat(cur, idleWord, Math.Min(leadTicks, Math.Max(1, MaxDmaPoints - slice.Length - 1)));
                    }

                    if (cur.Count + slice.Length + 1 > MaxDmaPoints)
                    {
                        cur.Clear();
                        cur.Add(idleWord);
                        cur.AddRange(slice);
                        if (cur.Count < MaxDmaPoints) cur.Add(idleWord);
                        else cur[cur.Count - 1] = idleWord;
                    }
                    else
                    {
                        cur.AddRange(slice);
                    }

                    if (!isLastSlice)
                    {
                        if (cur.Count < MaxDmaPoints) cur.Add(idleWord);
                        else cur[cur.Count - 1] = idleWord;
                        passSegments.Add(BuildSegment(cur.ToArray(), roles.Length, 1, 0.0));
                        cur.Clear();
                        AppendRepeat(cur, idleWord, Math.Min(leadTicks, 4));
                    }
                }

                if (!isLastCmd)
                {
                    int nextFirstSliceLen = commandTelemetry[c + 1].HardwareSlices[0].Length;
                    if (gapTicks <= MaxDmaPoints && (cur.Count + (int)gapTicks + nextFirstSliceLen + 2 <= MaxDmaPoints))
                    {
                        AppendRepeat(cur, idleWord, (int)gapTicks);
                    }
                    else
                    {
                        int trailTicks = Math.Min(8, Math.Max(1, MaxDmaPoints - cur.Count));
                        AppendRepeat(cur, idleWord, trailTicks);
                        double remSec = Math.Max(0.0, (gapTicks - trailTicks) / clk.Fout);
                        intraMacroSec += remSec;
                        passSegments.Add(BuildSegment(cur.ToArray(), roles.Length, 1, remSec));
                        cur.Clear();
                        AppendRepeat(cur, idleWord, leadTicks);
                    }
                }
                else
                {
                    int minTrail = Math.Min(Math.Max(2, minPostTicks > 16 ? 8 : minPostTicks), Math.Max(1, MaxDmaPoints - cur.Count));
                    AppendRepeat(cur, idleWord, minTrail);
                    lastTrailTicks = minTrail;
                }
            }

            if (cur.Count > leadTicks)
            {
                if (cur[cur.Count - 1] != idleWord)
                {
                    if (cur.Count < MaxDmaPoints) cur.Add(idleWord);
                    else cur[cur.Count - 1] = idleWord;
                }
                passSegments.Add(BuildSegment(cur.ToArray(), roles.Length, 1, 0.0));
            }

            plan.PreviewWords = preview.ToArray();
            plan.IntraPassMacroDelaySeconds = intraMacroSec;

            // Compute active pass duration before repeat gap
            long activePassTicks = 0;
            for (int i = 0; i < passSegments.Count; i++) activePassTicks += passSegments[i].Points;
            double activePassPlusIntraSec = (activePassTicks / clk.Fout) + intraMacroSec;

            // Resolve Repeat Interval / Rate (applies to BurstCount Nx and ContinuousLoop ∞)
            double repeatGapSec = 0.0;
            if (repeatMode != EncoderRepeatMode.SingleShot && repeatIntervalValue > 0.0)
            {
                if (repeatIntervalUnit == EncoderTimeUnit.RateHz)
                {
                    double targetPeriodSec = 1.0 / repeatIntervalValue;
                    repeatGapSec = Math.Max(0.0, targetPeriodSec - activePassPlusIntraSec);
                }
                else
                {
                    repeatGapSec = UnitToSeconds(repeatIntervalValue, repeatIntervalUnit, clk.Fout);
                }
            }
            long repeatGapTicks = (long)Math.Round(repeatGapSec * clk.Fout);
            if (repeatMode != EncoderRepeatMode.SingleShot)
            {
                // Every loop boundary (including a multi-segment/host-paced
                // pass) must honor the final command's own Post Delay and the
                // protocol minimum. The last hardware segment already has
                // lastTrailTicks idle cells; only the remaining silence is
                // inserted between passes. Do not report an unclamped rate.
                long lastRequested = commandGapTicksExact[commandGapTicksExact.Count - 1];
                long needed = Math.Max((long)minPostTicks, lastRequested) - lastTrailTicks;
                if (needed > repeatGapTicks) repeatGapTicks = needed;
            }
            plan.RepeatIntervalSeconds = repeatGapTicks / clk.Fout;

            for (int i = 0; i < passSegments.Count; i++)
            {
                plan.PassTemplateSegments.Add(passSegments[i]);
            }

            if (repeatMode == EncoderRepeatMode.SingleShot)
            {
                plan.SingleAtomicDmaBuffer = (passSegments.Count == 1);
                plan.PacedRepeat = false;
                for (int i = 0; i < passSegments.Count; i++)
                {
                    plan.Segments.Add(passSegments[i]);
                }
                return plan;
            }

            // Can one entire pass + repeatGapTicks sit inside ONE single <= 4096-point DMA table?
            if (passSegments.Count == 1 && (passSegments[0].Points + repeatGapTicks) <= MaxDmaPoints)
            {
                uint[] baseWords = passSegments[0].Words;
                uint[] paddedWords = baseWords;
                if (repeatGapTicks > 0)
                {
                    var padList = new List<uint>(baseWords.Length + (int)repeatGapTicks);
                    padList.AddRange(baseWords);
                    AppendRepeat(padList, idleWord, (int)repeatGapTicks);
                    paddedWords = padList.ToArray();
                }

                plan.PassTemplateSegments.Clear();
                plan.PassTemplateSegments.Add(BuildSegment(paddedWords, roles.Length, 1, 0.0));

                if (repeatMode == EncoderRepeatMode.ContinuousLoop)
                {
                    plan.SingleAtomicDmaBuffer = true;
                    plan.PacedRepeat = false;
                    plan.TailRepeatWaitSeconds = 0.0;
                    plan.Segments.Add(BuildSegment(paddedWords, roles.Length, 0, 0.0));
                    return plan;
                }

                // BurstCount (Nx)
                int totalWanted = Math.Max(1, repeatCount);
                int maxHwRepsPerBurst = Math.Max(1, (MaxDmaPoints + 1) / Math.Max(1, paddedWords.Length));
                if (totalWanted <= maxHwRepsPerBurst)
                {
                    plan.SingleAtomicDmaBuffer = true;
                    plan.PacedRepeat = false;
                    plan.TailRepeatWaitSeconds = 0.0;
                    plan.Segments.Add(BuildSegment(paddedWords, roles.Length, totalWanted, 0.0));
                    return plan;
                }

                plan.SingleAtomicDmaBuffer = false;
                plan.PacedRepeat = false;
                int rem = totalWanted;
                while (rem > 0)
                {
                    int take = Math.Min(rem, maxHwRepsPerBurst);
                    plan.Segments.Add(BuildSegment(paddedWords, roles.Length, take, 0.0));
                    rem -= take;
                }
                return plan;
            }

            // Macro repeat interval or multi-segment queue: pace passes cleanly via PassTemplateSegments + Stopwatch!
            plan.SingleAtomicDmaBuffer = false;
            plan.PacedRepeat = true;
            // Use the clamped boundary gap (final command Post Delay / protocol minimum),
            // not the original UI value. Otherwise Max/0 silently drops that silence.
            plan.TailRepeatWaitSeconds = plan.RepeatIntervalSeconds;
            for (int i = 0; i < passSegments.Count; i++)
            {
                plan.Segments.Add(passSegments[i]);
            }
            return plan;
        }

        private static ProtocolBurstSegment BuildSegment(uint[] words, int roleCount, int hwRepeat, double postDelaySec)
        {
            var duties = new double[roleCount][];
            for (int r = 0; r < roleCount; r++)
            {
                var d = new double[words.Length];
                for (int i = 0; i < words.Length; i++)
                {
                    d[i] = ((words[i] >> r) & 1u) != 0u ? 1.0 : 0.0;
                }
                duties[r] = d;
            }
            return new ProtocolBurstSegment
            {
                Words = words,
                RoleDuties = duties,
                HardwareRepeatCount = hwRepeat,
                PostDelaySeconds = postDelaySec
            };
        }

        private static int TicksPerBitFor(EncoderProtocolKind kind)
        {
            switch (kind)
            {
                case EncoderProtocolKind.Uart:
                case EncoderProtocolKind.ModbusRtu:
                case EncoderProtocolKind.Lin:
                case EncoderProtocolKind.CanWire:
                    return 1;
                case EncoderProtocolKind.Manchester:
                    return 2; // 2 half-bits per bit
                case EncoderProtocolKind.I2c:
                case EncoderProtocolKind.Smbus:
                    return 4; // 4 quarter-cells per SCL cycle (START/STOP + data setup + SCL high)
                case EncoderProtocolKind.Spi:
                    return 4; // 2 ticks per half-clock (SpiPattern samplesPerBit = 2)
                case EncoderProtocolKind.I2s:
                    return 2; // 2 half-clocks per SCK cycle
                case EncoderProtocolKind.OneWire:
                    return 1; // 1 tick = 10 us at 100 kHz carrier
                case EncoderProtocolKind.NecIr:
                    return 1; // 1 tick = 560 us unit pulse
                default:
                    return 1;
            }
        }

        private static double CarrierHzFor(EncoderProtocolKind kind, double rateHz, int ticksPerBit)
        {
            if (kind == EncoderProtocolKind.OneWire)
            {
                return rateHz; // default 100,000 Hz = 10 us slot resolution
            }
            if (kind == EncoderProtocolKind.NecIr)
            {
                return 1000000.0 / 560.0; // exact 560 us NEC unit carrier (1785.714 Hz)
            }
            return rateHz * ticksPerBit;
        }

        private static int LeadIdleTicksFor(EncoderProtocolKind kind, double carrierHz)
        {
            switch (kind)
            {
                case EncoderProtocolKind.ModbusRtu:
                    return carrierHz > 19200.0
                        ? Math.Min(512, Math.Max(42, (int)Math.Ceiling(0.00185 * carrierHz)))
                        : 42;
                case EncoderProtocolKind.Manchester:
                    return 6;
                default:
                    return 4;
            }
        }

        private static int MinPostCommandTicksFor(EncoderProtocolKind kind, double carrierHz)
        {
            switch (kind)
            {
                case EncoderProtocolKind.ModbusRtu:
                    // Above 19,200 baud Modbus RTU spec mandates fixed t3.5 >= 1.75 ms silence
                    return carrierHz > 19200.0
                        ? Math.Min(1024, Math.Max(42, (int)Math.Ceiling(0.00185 * carrierHz)))
                        : 42;
                case EncoderProtocolKind.Lin:
                    return 12;
                case EncoderProtocolKind.OneWire:
                    return 12;
                case EncoderProtocolKind.NecIr:
                    return 12;
                case EncoderProtocolKind.Manchester:
                    return 8;
                case EncoderProtocolKind.CanWire:
                    return 6;
                case EncoderProtocolKind.I2c:
                case EncoderProtocolKind.Smbus:
                    return 8;
                case EncoderProtocolKind.Spi:
                    return 8;
                default:
                    return 4;
            }
        }

        private static uint PackIdleWord(int[] idleLevels)
        {
            uint w = 0u;
            for (int r = 0; r < idleLevels.Length; r++)
            {
                if (idleLevels[r] != 0) w |= (1u << r);
            }
            return w;
        }

        private static void AppendRepeat(List<uint> outWords, uint word, int count)
        {
            for (int i = 0; i < count; i++) outWords.Add(word);
        }

        private sealed class EncodedCommandTelemetry
        {
            public uint[] CoreWords = new uint[0];
            public readonly List<ProtocolCycleSpan> Cycles = new List<ProtocolCycleSpan>();
            public readonly List<ProtocolBitCell> Bits = new List<ProtocolBitCell>();
            public readonly List<uint[]> HardwareSlices = new List<uint[]>();
            public byte[] ExpectedSpiBytes;
        }

        private static string FormatByteCycleLabel(string prefix, byte v)
        {
            string hex = "0x" + v.ToString("X2", CultureInfo.InvariantCulture);
            if (v >= 0x20 && v <= 0x7E)
            {
                return prefix + " " + hex + " '" + ((char)v) + "'";
            }
            if (v == 0x0D) return prefix + " " + hex + " \\r";
            if (v == 0x0A) return prefix + " " + hex + " \\n";
            if (v == 0x09) return prefix + " " + hex + " \\t";
            return prefix + " " + hex;
        }

        private static void AddBitCell(List<ProtocolBitCell> bits, int s, int e, int val, string tag, int role)
        {
            bits.Add(new ProtocolBitCell
            {
                StartTick = s,
                EndTick = e,
                BitValue = val,
                Tag = tag,
                DataRoleIndex = role
            });
        }

        private static void AddCycleSpan(List<ProtocolCycleSpan> cycles, int cmdIdx, int s, int e, string label, bool isFraming)
        {
            cycles.Add(new ProtocolCycleSpan
            {
                CommandIndex = cmdIdx,
                StartTick = s,
                EndTick = e,
                Label = label,
                IsFraming = isFraming
            });
        }

        private static EncodedCommandTelemetry EncodeSingleCommandWithTelemetry(
            EncoderProtocolKind kind,
            ProtocolQueueCommand cmd,
            int cmdIdx,
            int uartParityMode,
            int spiCpol,
            int spiCpha)
        {
            var res = new EncodedCommandTelemetry();
            var w = new List<uint>();
            const int maxBytesPerCommand = 4096;

            switch (kind)
            {
                case EncoderProtocolKind.Uart:
                {
                    byte[] bytes = ParsePayloadBytes(cmd.Payload, true);
                    if (bytes.Length == 0) throw new ArgumentException("UART command payload is empty.");
                    if (bytes.Length > maxBytesPerCommand) throw new ArgumentException("UART command exceeds 4,096 bytes.");
                    for (int i = 0; i < bytes.Length; i++)
                    {
                        int c0 = w.Count;
                        AppendUartByteWithTelemetry(w, res.Bits, bytes[i], uartParityMode);
                        AddCycleSpan(res.Cycles, cmdIdx, c0, w.Count,
                            FormatByteCycleLabel("B" + i.ToString(CultureInfo.InvariantCulture), bytes[i]), false);
                    }
                    // Slice hardware DMA every 360 bytes (<= 3,960 ticks) so 1,000+ char commands stream cleanly
                    const int bytesPerSlice = 360;
                    if (bytes.Length <= bytesPerSlice)
                    {
                        res.HardwareSlices.Add(w.ToArray());
                    }
                    else
                    {
                        for (int off = 0; off < bytes.Length; off += bytesPerSlice)
                        {
                            int n = Math.Min(bytesPerSlice, bytes.Length - off);
                            var sw = new List<uint>(n * 11);
                            for (int k = 0; k < n; k++) AppendUartByte(sw, bytes[off + k], uartParityMode);
                            res.HardwareSlices.Add(sw.ToArray());
                        }
                    }
                    break;
                }
                case EncoderProtocolKind.ModbusRtu:
                {
                    byte[] body = ParsePayloadBytes(cmd.Payload, false);
                    if (body.Length > 252) throw new ArgumentException("Modbus RTU ADU data supports at most 252 bytes.");
                    var frame = new List<int>(2 + body.Length + 2);
                    frame.Add(cmd.Address & 0xFF);
                    frame.Add(cmd.SubCommand & 0xFF);
                    for (int i = 0; i < body.Length; i++) frame.Add(body[i]);
                    int crc = Modbus.Crc16(frame, frame.Count);
                    frame.Add(crc & 0xFF);
                    frame.Add((crc >> 8) & 0xFF);
                    for (int i = 0; i < frame.Count; i++)
                    {
                        int c0 = w.Count;
                        byte bv = (byte)frame[i];
                        AppendUartByteWithTelemetry(w, res.Bits, bv, 0);
                        string lbl = "";
                        bool isFrm = false;
                        if (i == 0) { lbl = "Addr 0x" + bv.ToString("X2", CultureInfo.InvariantCulture); isFrm = true; }
                        else if (i == 1) { lbl = "Fn 0x" + bv.ToString("X2", CultureInfo.InvariantCulture); isFrm = true; }
                        else if (i == frame.Count - 2) { lbl = "CRC-L 0x" + bv.ToString("X2", CultureInfo.InvariantCulture); isFrm = true; }
                        else if (i == frame.Count - 1) { lbl = "CRC-H 0x" + bv.ToString("X2", CultureInfo.InvariantCulture); isFrm = true; }
                        else { lbl = FormatByteCycleLabel("D" + (i - 2).ToString(CultureInfo.InvariantCulture), bv); }
                        AddCycleSpan(res.Cycles, cmdIdx, c0, w.Count, lbl, isFrm);
                    }
                    res.HardwareSlices.Add(w.ToArray());
                    break;
                }
                case EncoderProtocolKind.Lin:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length < 1 || data.Length > 8)
                    {
                        throw new ArgumentException("LIN frame requires 1..8 data bytes.");
                    }
                    int pid = Lin.ProtectedId(cmd.Address & 0x3F);
                    var dataInts = new int[data.Length];
                    for (int i = 0; i < data.Length; i++) dataInts[i] = data[i];
                    int cs = Lin.Checksum(cmd.Flag, pid, dataInts);

                    int brk0 = w.Count;
                    for (int k = 0; k < 13; k++)
                    {
                        AddBitCell(res.Bits, w.Count, w.Count + 1, 0, "0", 0);
                        w.Add(0u);
                    }
                    for (int k = 0; k < 2; k++)
                    {
                        AddBitCell(res.Bits, w.Count, w.Count + 1, 1, "1", 0);
                        w.Add(1u);
                    }
                    AddCycleSpan(res.Cycles, cmdIdx, brk0, w.Count, "Break (13b)", true);

                    int s0 = w.Count;
                    AppendUartByteWithTelemetry(w, res.Bits, 0x55, 0);
                    AddCycleSpan(res.Cycles, cmdIdx, s0, w.Count, "Sync 0x55", true);

                    int p0 = w.Count;
                    AppendUartByteWithTelemetry(w, res.Bits, (byte)pid, 0);
                    AddCycleSpan(res.Cycles, cmdIdx, p0, w.Count, "PID 0x" + pid.ToString("X2", CultureInfo.InvariantCulture), true);

                    for (int i = 0; i < data.Length; i++)
                    {
                        int d0 = w.Count;
                        AppendUartByteWithTelemetry(w, res.Bits, data[i], 0);
                        AddCycleSpan(res.Cycles, cmdIdx, d0, w.Count,
                            FormatByteCycleLabel("D" + i.ToString(CultureInfo.InvariantCulture), data[i]), false);
                    }

                    int cs0 = w.Count;
                    AppendUartByteWithTelemetry(w, res.Bits, (byte)cs, 0);
                    AddCycleSpan(res.Cycles, cmdIdx, cs0, w.Count, "CS 0x" + (cs & 0xFF).ToString("X2", CultureInfo.InvariantCulture), true);
                    res.HardwareSlices.Add(w.ToArray());
                    break;
                }
                case EncoderProtocolKind.OneWire:
                {
                    byte[] raw = ParsePayloadBytes(cmd.Payload, false);
                    if (raw.Length == 0) throw new ArgumentException("1-Wire command requires at least 1 byte (e.g. 33 or CC 44).");
                    if (raw.Length > maxBytesPerCommand) throw new ArgumentException("1-Wire command exceeds 4,096 bytes.");
                    var all = new List<int>(raw.Length + 1);
                    for (int i = 0; i < raw.Length; i++) all.Add(raw[i]);
                    if (cmd.Flag)
                    {
                        all.Add(OneWire.RomCrc8(all));
                    }
                    // Reset 500 us (50t) + wait 20 us (2t) + Presence 100 us (10t) + recov 100 us (10t)
                    AddBitCell(res.Bits, 0, 50, -1, "RST", 0);
                    AppendRepeat(w, 0u, 50);
                    AppendRepeat(w, 1u, 2);
                    AddCycleSpan(res.Cycles, cmdIdx, 0, 52, "Reset 500µs", true);

                    AddBitCell(res.Bits, 52, 62, -1, "PRS", 0);
                    AppendRepeat(w, 0u, 10);
                    AppendRepeat(w, 1u, 10);
                    AddCycleSpan(res.Cycles, cmdIdx, 52, 72, "Presence", true);

                    for (int bi = 0; bi < all.Count; bi++)
                    {
                        int v = all[bi];
                        int bStart = w.Count;
                        for (int b = 0; b < 8; b++)
                        {
                            int slot0 = w.Count;
                            int bit = (v >> b) & 1;
                            if (bit != 0)
                            {
                                AppendRepeat(w, 0u, 1); // 10 us low
                                AppendRepeat(w, 1u, 6); // 60 us high
                            }
                            else
                            {
                                AppendRepeat(w, 0u, 6); // 60 us low
                                AppendRepeat(w, 1u, 1); // 10 us recovery
                            }
                            AddBitCell(res.Bits, slot0, w.Count, bit, bit == 1 ? "1" : "0", 0);
                        }
                        bool isCrc = cmd.Flag && (bi == all.Count - 1);
                        string lbl = isCrc
                            ? ("CRC8 0x" + (v & 0xFF).ToString("X2", CultureInfo.InvariantCulture))
                            : FormatByteCycleLabel("B" + bi.ToString(CultureInfo.InvariantCulture), (byte)v);
                        AddCycleSpan(res.Cycles, cmdIdx, bStart, w.Count, lbl, isCrc);
                    }
                    if (w.Count + 2 <= MaxDmaPoints)
                    {
                        res.HardwareSlices.Add(w.ToArray());
                    }
                    else
                    {
                        // Slice at exact 56-tick byte boundaries after Reset+Presence
                        int pos = 0;
                        int firstEnd = Math.Min(w.Count, 72 + 64 * 56);
                        var firstSlice = new uint[firstEnd];
                        w.CopyTo(0, firstSlice, 0, firstEnd);
                        res.HardwareSlices.Add(firstSlice);
                        pos = firstEnd;
                        while (pos < w.Count)
                        {
                            int take = Math.Min(w.Count - pos, 68 * 56);
                            var sub = new uint[take];
                            w.CopyTo(pos, sub, 0, take);
                            res.HardwareSlices.Add(sub);
                            pos += take;
                        }
                    }
                    break;
                }
                case EncoderProtocolKind.NecIr:
                {
                    int addr = cmd.Address & 0xFF;
                    int command = cmd.SubCommand & 0xFF;
                    int[] necBytes = { addr, (~addr) & 0xFF, command, (~command) & 0xFF };
                    string[] necNames = { "Addr", "~Addr", "Cmd", "~Cmd" };
                    AddBitCell(res.Bits, 0, 16, -1, "LDR", 0);
                    AppendRepeat(w, 0u, 16);
                    AddBitCell(res.Bits, 16, 24, -1, "SPC", 0);
                    AppendRepeat(w, 1u, 8);
                    AddCycleSpan(res.Cycles, cmdIdx, 0, 24, "Leader 9ms+4.5ms", true);
                    for (int bi = 0; bi < 4; bi++)
                    {
                        int v = necBytes[bi];
                        int b0 = w.Count;
                        for (int b = 0; b < 8; b++)
                        {
                            int s0 = w.Count;
                            int bit = (v >> b) & 1;
                            AppendRepeat(w, 0u, 1);
                            AppendRepeat(w, 1u, bit != 0 ? 3 : 1);
                            AddBitCell(res.Bits, s0, w.Count, bit, bit == 1 ? "1" : "0", 0);
                        }
                        AddCycleSpan(res.Cycles, cmdIdx, b0, w.Count,
                            necNames[bi] + " 0x" + v.ToString("X2", CultureInfo.InvariantCulture), (bi & 1) == 1);
                    }
                    AddBitCell(res.Bits, w.Count, w.Count + 1, -1, "Sp", 0);
                    AppendRepeat(w, 0u, 1);
                    res.HardwareSlices.Add(w.ToArray());
                    break;
                }
                case EncoderProtocolKind.Manchester:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length == 0) throw new ArgumentException("Manchester command requires at least 1 byte.");
                    if (data.Length > maxBytesPerCommand) throw new ArgumentException("Manchester command exceeds 4,096 bytes.");
                    bool first = true;
                    uint lastHalf = 1u;
                    for (int bi = 0; bi < data.Length; bi++)
                    {
                        int v = data[bi];
                        int byteStart = -1;
                        for (int b = 7; b >= 0; b--)
                        {
                            int bit = (v >> b) & 1;
                            uint firstHalf = bit == 0 ? 0u : 1u;
                            uint secondHalf = bit == 0 ? 1u : 0u;
                            if (first)
                            {
                                AddCycleSpan(res.Cycles, cmdIdx, w.Count, w.Count + 4, "Pre-Sync", true);
                                AppendRepeat(w, firstHalf, 4);
                                first = false;
                            }
                            if (byteStart < 0) byteStart = w.Count;
                            int bitStart = w.Count;
                            w.Add(firstHalf);
                            w.Add(secondHalf);
                            AddBitCell(res.Bits, bitStart, w.Count, bit, bit == 1 ? "1" : "0", 0);
                            lastHalf = secondHalf;
                        }
                        AddCycleSpan(res.Cycles, cmdIdx, byteStart, w.Count,
                            FormatByteCycleLabel("B" + bi.ToString(CultureInfo.InvariantCulture), (byte)v), false);
                    }
                    AppendRepeat(w, lastHalf, 4);
                    const int manchBytesPerSlice = 220;
                    if (data.Length <= manchBytesPerSlice)
                    {
                        res.HardwareSlices.Add(w.ToArray());
                    }
                    else
                    {
                        for (int off = 0; off < data.Length; off += manchBytesPerSlice)
                        {
                            int n = Math.Min(manchBytesPerSlice, data.Length - off);
                            var sw = new List<uint>(n * 16 + 12);
                            bool sf = true;
                            uint sl = 1u;
                            for (int k = 0; k < n; k++)
                            {
                                int sv = data[off + k];
                                for (int b = 7; b >= 0; b--)
                                {
                                    int bit = (sv >> b) & 1;
                                    uint fh = bit == 0 ? 0u : 1u;
                                    uint sh = bit == 0 ? 1u : 0u;
                                    if (sf) { AppendRepeat(sw, fh, 4); sf = false; }
                                    sw.Add(fh);
                                    sw.Add(sh);
                                    sl = sh;
                                }
                            }
                            AppendRepeat(sw, sl, 4);
                            res.HardwareSlices.Add(sw.ToArray());
                        }
                    }
                    break;
                }
                case EncoderProtocolKind.CanWire:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length > 8) throw new ArgumentException("CAN 2.0A DLC supports 0..8 bytes.");
                    var rawBits = new List<int>();
                    rawBits.Add(0); // SOF (idx 0)
                    AppendMsbBits(rawBits, cmd.Address & 0x7FF, 11); // idx 1..11
                    rawBits.Add(0); // RTR (12)
                    rawBits.Add(0); // IDE (13)
                    rawBits.Add(0); // r0  (14)
                    AppendMsbBits(rawBits, data.Length, 4); // DLC (15..18)
                    for (int i = 0; i < data.Length; i++) AppendMsbBits(rawBits, data[i], 8);
                    int crcStartRaw = rawBits.Count;
                    int crc15 = CanWire.Crc15(rawBits);
                    AppendMsbBits(rawBits, crc15, 15);

                    var rawStartTick = new int[rawBits.Count];
                    var rawEndTick = new int[rawBits.Count];
                    int run = 0;
                    int lastBit = -1;
                    for (int i = 0; i < rawBits.Count; i++)
                    {
                        int bit = rawBits[i];
                        if (run == 5)
                        {
                            int stuff = 1 - lastBit;
                            AddBitCell(res.Bits, w.Count, w.Count + 1, stuff, "STF", 0);
                            w.Add((uint)stuff);
                            lastBit = stuff;
                            run = 1;
                        }
                        rawStartTick[i] = w.Count;
                        AddBitCell(res.Bits, w.Count, w.Count + 1, bit, i == 0 ? "SOF" : (bit == 1 ? "1" : "0"), 0);
                        w.Add((uint)bit);
                        rawEndTick[i] = w.Count;
                        if (bit == lastBit) run++;
                        else { lastBit = bit; run = 1; }
                    }

                    AddCycleSpan(res.Cycles, cmdIdx, rawStartTick[1], rawEndTick[11],
                        "ID 0x" + (cmd.Address & 0x7FF).ToString("X3", CultureInfo.InvariantCulture), true);
                    AddCycleSpan(res.Cycles, cmdIdx, rawStartTick[12], rawEndTick[18],
                        "DLC=" + data.Length.ToString(CultureInfo.InvariantCulture), true);
                    for (int bi = 0; bi < data.Length; bi++)
                    {
                        int r0 = 19 + bi * 8;
                        int r1 = r0 + 7;
                        AddCycleSpan(res.Cycles, cmdIdx, rawStartTick[r0], rawEndTick[r1],
                            FormatByteCycleLabel("D" + bi.ToString(CultureInfo.InvariantCulture), data[bi]), false);
                    }
                    AddCycleSpan(res.Cycles, cmdIdx, rawStartTick[crcStartRaw], rawEndTick[crcStartRaw + 14],
                        "CRC15 0x" + crc15.ToString("X4", CultureInfo.InvariantCulture), true);

                    int eof0 = w.Count;
                    AddBitCell(res.Bits, w.Count, w.Count + 1, 1, "1", 0);
                    w.Add(1u); // CRC delimiter
                    AddBitCell(res.Bits, w.Count, w.Count + 1, 0, "ACK", 0);
                    w.Add(0u); // ACK slot
                    AddBitCell(res.Bits, w.Count, w.Count + 1, 1, "1", 0);
                    w.Add(1u); // ACK delimiter
                    for (int k = 0; k < 7; k++)
                    {
                        AddBitCell(res.Bits, w.Count, w.Count + 1, 1, "1", 0);
                        w.Add(1u);
                    }
                    AddCycleSpan(res.Cycles, cmdIdx, eof0, w.Count, "ACK+EOF", true);
                    res.HardwareSlices.Add(w.ToArray());
                    break;
                }
                case EncoderProtocolKind.I2c:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length > maxBytesPerCommand) throw new ArgumentException("I2C command exceeds 4,096 bytes.");
                    byte addrByte = (byte)(((cmd.Address & 0x7F) << 1) | (cmd.Flag ? 1 : 0));
                    AppendI2cTransactionWithTelemetry(w, res.Cycles, res.Bits, cmdIdx, addrByte, data, false, 0);
                    const int i2cBytesPerSlice = 100;
                    if (data.Length <= i2cBytesPerSlice)
                    {
                        res.HardwareSlices.Add(w.ToArray());
                    }
                    else
                    {
                        for (int off = 0; off < data.Length; off += i2cBytesPerSlice)
                        {
                            int n = Math.Min(i2cBytesPerSlice, data.Length - off);
                            var sub = new byte[n];
                            Array.Copy(data, off, sub, 0, n);
                            var sw = new List<uint>(36 * (n + 2));
                            AppendI2cTransaction(sw, addrByte, sub);
                            res.HardwareSlices.Add(sw.ToArray());
                        }
                    }
                    break;
                }
                case EncoderProtocolKind.Smbus:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length > 64) throw new ArgumentException("SMBus block payload supports at most 64 bytes.");
                    byte addrByte = (byte)(((cmd.Address & 0x7F) << 1) | (cmd.Flag ? 1 : 0));
                    var pecInput = new int[2 + data.Length];
                    pecInput[0] = addrByte;
                    pecInput[1] = cmd.SubCommand & 0xFF;
                    for (int i = 0; i < data.Length; i++) pecInput[2 + i] = data[i];
                    int pec = SmbusDecoder.Crc8(pecInput);
                    var fullPayload = new byte[1 + data.Length + 1];
                    fullPayload[0] = (byte)(cmd.SubCommand & 0xFF);
                    for (int i = 0; i < data.Length; i++) fullPayload[1 + i] = data[i];
                    fullPayload[fullPayload.Length - 1] = (byte)(pec & 0xFF);
                    AppendI2cTransactionWithTelemetry(w, res.Cycles, res.Bits, cmdIdx, addrByte, fullPayload, true, pec & 0xFF);
                    res.HardwareSlices.Add(w.ToArray());
                    break;
                }
                case EncoderProtocolKind.Spi:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length == 0) throw new ArgumentException("SPI command requires at least 1 byte.");
                    if (data.Length > maxBytesPerCommand) throw new ArgumentException("SPI command exceeds 4,096 bytes.");
                    res.ExpectedSpiBytes = (byte[])data.Clone();
                    uint[] spiWords = SpiPattern.ToWords(data, 2, spiCpol != 0 ? 1 : 0, spiCpha != 0 ? 1 : 0);
                    w.AddRange(spiWords);
                    // SpiPattern(samplesPerBit=2): 2 idle words (CS=1) + 2 CS-setup words (CS=0) = 4 lead words before bit 0
                    AddCycleSpan(res.Cycles, cmdIdx, 2, 4, "CS↓", true);
                    int spiOff = 4;
                    for (int bi = 0; bi < data.Length; bi++)
                    {
                        int bStart = spiOff;
                        byte v = data[bi];
                        for (int b = 7; b >= 0; b--)
                        {
                            int bit = (v >> b) & 1;
                            AddBitCell(res.Bits, spiOff, spiOff + 4, bit, bit == 1 ? "1" : "0", 1);
                            spiOff += 4;
                        }
                        AddCycleSpan(res.Cycles, cmdIdx, bStart, spiOff,
                            FormatByteCycleLabel("MOSI B" + bi.ToString(CultureInfo.InvariantCulture), v), false);
                    }
                    // 127 * 32 data ticks + 8 CS/idle ticks + the
                    // four-tick lead and two reserved tail ticks fit 4096.
                    // Longer commands stay previewable but HardwareAtomic
                    // remains false; the UI must not transmit sliced CS frames.
                    const int spiBytesPerSlice = 127;
                    if (data.Length <= spiBytesPerSlice)
                    {
                        res.HardwareSlices.Add(w.ToArray());
                    }
                    else
                    {
                        for (int off = 0; off < data.Length; off += spiBytesPerSlice)
                        {
                            int n = Math.Min(spiBytesPerSlice, data.Length - off);
                            var sub = new byte[n];
                            Array.Copy(data, off, sub, 0, n);
                            res.HardwareSlices.Add(SpiPattern.ToWords(sub, 2, spiCpol != 0 ? 1 : 0, spiCpha != 0 ? 1 : 0));
                        }
                    }
                    break;
                }
                default:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length < 2) throw new ArgumentException("I2S requires at least 2 bytes (16-bit word).");
                    if (data.Length > maxBytesPerCommand) throw new ArgumentException("I2S command exceeds 4,096 bytes.");
                    int sampleCount = data.Length / 2;
                    if (sampleCount < 2) sampleCount = 2;
                    var samples = new int[sampleCount];
                    for (int s = 0; s < sampleCount; s++)
                    {
                        int b0 = (2 * s < data.Length) ? data[2 * s] : 0;
                        int b1 = (2 * s + 1 < data.Length) ? data[2 * s + 1] : 0;
                        samples[s] = (b0 << 8) | b1;
                    }
                    AppendI2sFrameWithTelemetry(w, res.Cycles, res.Bits, cmdIdx, samples, 16);
                    const int wordsPerSlice = 100;
                    if (samples.Length <= wordsPerSlice)
                    {
                        res.HardwareSlices.Add(w.ToArray());
                    }
                    else
                    {
                        for (int off = 0; off < samples.Length; off += wordsPerSlice)
                        {
                            int n = Math.Min(wordsPerSlice, samples.Length - off);
                            var sub = new int[n];
                            Array.Copy(samples, off, sub, 0, n);
                            var sw = new List<uint>(n * 36 + 20);
                            AppendI2sFrame(sw, sub, 16);
                            res.HardwareSlices.Add(sw.ToArray());
                        }
                    }
                    break;
                }
            }
            res.CoreWords = w.ToArray();
            return res;
        }

        private static void AppendUartByteWithTelemetry(List<uint> w, List<ProtocolBitCell> bits, byte value, int parityMode)
        {
            AddBitCell(bits, w.Count, w.Count + 1, -1, "S", 0);
            w.Add(0u);
            int ones = 0;
            for (int b = 0; b < 8; b++)
            {
                int bit = (value >> b) & 1;
                ones += bit;
                AddBitCell(bits, w.Count, w.Count + 1, bit, bit == 1 ? "1" : "0", 0);
                w.Add((uint)bit);
            }
            if (parityMode == 1)
            {
                int p = ones & 1;
                AddBitCell(bits, w.Count, w.Count + 1, p, "P", 0);
                w.Add((uint)p);
            }
            else if (parityMode == 2)
            {
                int p = (ones & 1) ^ 1;
                AddBitCell(bits, w.Count, w.Count + 1, p, "P", 0);
                w.Add((uint)p);
            }
            AddBitCell(bits, w.Count, w.Count + 1, -1, "Sp", 0);
            w.Add(1u);
        }

        private static void AppendUartByte(List<uint> w, byte value, int parityMode)
        {
            w.Add(0u); // start bit
            int ones = 0;
            for (int b = 0; b < 8; b++)
            {
                int bit = (value >> b) & 1;
                ones += bit;
                w.Add((uint)bit);
            }
            if (parityMode == 1) // Even
            {
                w.Add((uint)(ones & 1));
            }
            else if (parityMode == 2) // Odd
            {
                w.Add((uint)((ones & 1) ^ 1));
            }
            w.Add(1u); // stop bit
        }

        private static void AppendMsbBits(List<int> dst, int val, int bitCount)
        {
            for (int b = bitCount - 1; b >= 0; b--)
            {
                dst.Add((val >> b) & 1);
            }
        }

        private static void AppendI2cTransactionWithTelemetry(
            List<uint> w,
            List<ProtocolCycleSpan> cycles,
            List<ProtocolBitCell> bits,
            int cmdIdx,
            byte addrByte,
            byte[] data,
            bool isSmbus,
            int smbusPec)
        {
            int st0 = w.Count;
            EmitI2cCell(w, 1, 1);
            EmitI2cCell(w, 1, 0);
            EmitI2cCell(w, 0, 0);
            AddBitCell(bits, st0, w.Count, -1, "S", 1);
            AddCycleSpan(cycles, cmdIdx, st0, w.Count, "START", true);

            int a0 = w.Count;
            AppendI2cByteCellsWithTelemetry(w, bits, addrByte);
            int addr7 = (addrByte >> 1) & 0x7F;
            bool isRead = (addrByte & 1) != 0;
            AddCycleSpan(cycles, cmdIdx, a0, w.Count,
                "Addr 0x" + addr7.ToString("X2", CultureInfo.InvariantCulture) + (isRead ? " R" : " W") + " +ACK", true);

            if (data != null)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    int b0 = w.Count;
                    AppendI2cByteCellsWithTelemetry(w, bits, data[i]);
                    string lbl = "";
                    bool isFrm = false;
                    if (isSmbus && i == 0)
                    {
                        lbl = "Cmd 0x" + data[i].ToString("X2", CultureInfo.InvariantCulture) + " +ACK";
                        isFrm = true;
                    }
                    else if (isSmbus && i == data.Length - 1)
                    {
                        lbl = "PEC 0x" + (smbusPec & 0xFF).ToString("X2", CultureInfo.InvariantCulture) + " +ACK";
                        isFrm = true;
                    }
                    else
                    {
                        int dIdx = isSmbus ? (i - 1) : i;
                        lbl = FormatByteCycleLabel("B" + dIdx.ToString(CultureInfo.InvariantCulture), data[i]) + " +ACK";
                    }
                    AddCycleSpan(cycles, cmdIdx, b0, w.Count, lbl, isFrm);
                }
            }

            int sp0 = w.Count;
            EmitI2cCell(w, 0, 0);
            EmitI2cCell(w, 1, 0);
            EmitI2cCell(w, 1, 1);
            EmitI2cCell(w, 1, 1);
            AddBitCell(bits, sp0, w.Count, -1, "P", 1);
            AddCycleSpan(cycles, cmdIdx, sp0, w.Count, "STOP", true);
        }

        private static void AppendI2cByteCellsWithTelemetry(List<uint> w, List<ProtocolBitCell> bits, byte val)
        {
            for (int b = 7; b >= 0; b--)
            {
                int bit = (val >> b) & 1;
                int s0 = w.Count;
                EmitI2cCell(w, 0, bit);
                EmitI2cCell(w, 1, bit);
                EmitI2cCell(w, 1, bit);
                EmitI2cCell(w, 0, bit);
                AddBitCell(bits, s0, w.Count, bit, bit == 1 ? "1" : "0", 1);
            }
            int ack0 = w.Count;
            EmitI2cCell(w, 0, 0);
            EmitI2cCell(w, 1, 0);
            EmitI2cCell(w, 1, 0);
            EmitI2cCell(w, 0, 0);
            AddBitCell(bits, ack0, w.Count, 0, "ACK", 1);
        }

        private static void AppendI2cTransaction(List<uint> w, byte addrByte, byte[] data)
        {
            EmitI2cCell(w, 1, 1);
            EmitI2cCell(w, 1, 0); // START: SDA falls while SCL high
            EmitI2cCell(w, 0, 0);
            AppendI2cByteCells(w, addrByte);
            if (data != null)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    AppendI2cByteCells(w, data[i]);
                }
            }
            EmitI2cCell(w, 0, 0);
            EmitI2cCell(w, 1, 0);
            EmitI2cCell(w, 1, 1); // STOP: SDA rises while SCL high
            EmitI2cCell(w, 1, 1);
        }

        private static void AppendI2cByteCells(List<uint> w, byte val)
        {
            for (int b = 7; b >= 0; b--)
            {
                int bit = (val >> b) & 1;
                EmitI2cCell(w, 0, bit);
                EmitI2cCell(w, 1, bit);
                EmitI2cCell(w, 1, bit);
                EmitI2cCell(w, 0, bit);
            }
            // ACK bit slot (0 = ACK)
            EmitI2cCell(w, 0, 0);
            EmitI2cCell(w, 1, 0);
            EmitI2cCell(w, 1, 0);
            EmitI2cCell(w, 0, 0);
        }

        private static void EmitI2cCell(List<uint> w, int scl, int sda)
        {
            w.Add((uint)((scl != 0 ? 1 : 0) | ((sda != 0 ? 1 : 0) << 1)));
        }

        private static void AppendI2sFrameWithTelemetry(
            List<uint> w,
            List<ProtocolCycleSpan> cycles,
            List<ProtocolBitCell> bits,
            int cmdIdx,
            int[] samples,
            int wordBits)
        {
            for (int c = 0; c < 4; c++)
            {
                EmitI2s(w, 0, 1, 0);
                EmitI2s(w, 1, 1, 0);
            }
            int lastWs = 1;
            for (int s = 0; s < samples.Length; s++)
            {
                int curWs = (s % 2 == 0) ? 0 : 1;
                lastWs = curWs;
                int word0 = w.Count;
                AddBitCell(bits, w.Count, w.Count + 2, -1, "WS", 2);
                EmitI2s(w, 0, curWs, 0);
                EmitI2s(w, 1, curWs, 0);
                int val = samples[s];
                for (int b = wordBits - 1; b >= 0; b--)
                {
                    int sd = (val >> b) & 1;
                    int b0 = w.Count;
                    EmitI2s(w, 0, curWs, sd);
                    EmitI2s(w, 1, curWs, sd);
                    AddBitCell(bits, b0, w.Count, sd, sd == 1 ? "1" : "0", 2);
                }
                AddCycleSpan(cycles, cmdIdx, word0, w.Count,
                    (curWs == 0 ? "Left" : "Right") + " 0x" + (val & 0xFFFF).ToString("X4", CultureInfo.InvariantCulture), false);
            }
            int trailWs = 1 - lastWs;
            for (int c = 0; c < 3; c++)
            {
                EmitI2s(w, 0, trailWs, 0);
                EmitI2s(w, 1, trailWs, 0);
            }
            EmitI2s(w, 0, 1, 0);
        }

        private static void AppendI2sFrame(List<uint> w, int[] samples, int bits)
        {
            // Role 0 = SCK, Role 1 = WS (0 = Left, 1 = Right), Role 2 = SD
            // Philips I2S standard (pinned by I2sDecoder):
            //   - Lead SCK cycles at opposite WS (1) so first Left (0) word sees a clean WS edge;
            //   - Each word starts with 1 delay SCK cycle at curWs (consumed, not sampled),
            //     followed by `bits` data SCK cycles MSB-first at curWs;
            //   - Trailing SCK cycles flip WS so the final word closes cleanly.
            for (int c = 0; c < 4; c++)
            {
                EmitI2s(w, 0, 1, 0);
                EmitI2s(w, 1, 1, 0);
            }
            int lastWs = 1;
            for (int s = 0; s < samples.Length; s++)
            {
                int curWs = (s % 2 == 0) ? 0 : 1;
                lastWs = curWs;
                // 1-clock Philips WS setup delay slot
                EmitI2s(w, 0, curWs, 0);
                EmitI2s(w, 1, curWs, 0);
                int val = samples[s];
                for (int b = bits - 1; b >= 0; b--)
                {
                    int sd = (val >> b) & 1;
                    EmitI2s(w, 0, curWs, sd);
                    EmitI2s(w, 1, curWs, sd);
                }
            }
            int trailWs = 1 - lastWs;
            for (int c = 0; c < 3; c++)
            {
                EmitI2s(w, 0, trailWs, 0);
                EmitI2s(w, 1, trailWs, 0);
            }
            EmitI2s(w, 0, 1, 0);
        }

        private static void EmitI2s(List<uint> w, int sck, int ws, int sd)
        {
            w.Add((uint)((sck & 1) | ((ws & 1) << 1) | ((sd & 1) << 2)));
        }

        /// <summary>Decode the synthetic, oversampled preview with the product
        /// decoders. For SPI the resulting MOSI words are compared with the
        /// requested bytes. This is not a measured waveform or hardware proof.</summary>
        public static DecoderResult VerifyDecodeRoundTrip(
            CompiledProtocolPlan plan, int uartParityMode, int spiCpol, int spiCpha)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            uint[] src = plan.PreviewWords ?? new uint[0];
            int oversample = src.Length > 32768 ? 4 : 8;
            var sampled = new uint[src.Length * oversample];
            for (int i = 0; i < src.Length; i++)
            {
                uint v = src[i];
                int baseIdx = i * oversample;
                for (int k = 0; k < oversample; k++)
                {
                    sampled[baseIdx + k] = v;
                }
            }

            double sampleRate = plan.Clock.Fout * oversample;
            var capture = new LogicCapture(sampled, sampleRate, Math.Max(4, plan.Roles.Length));
            var cfg = new DecoderConfig();

            IDecoder decoder = null;
            switch (plan.Protocol)
            {
                case EncoderProtocolKind.Uart:
                    decoder = new UartDecoder();
                    cfg.MapPin(UartDecoder.RxPin, 0);
                    cfg.SetOption(UartDecoder.BaudOption, ((int)Math.Round(plan.ActualBitRateHz)).ToString(CultureInfo.InvariantCulture));
                    cfg.SetOption(UartDecoder.ParityOption, uartParityMode == 1 ? "even" : (uartParityMode == 2 ? "odd" : "none"));
                    break;
                case EncoderProtocolKind.ModbusRtu:
                    decoder = new ModbusRtuDecoder();
                    cfg.MapPin(ModbusRtuDecoder.RxPin, 0);
                    cfg.SetOption(ModbusRtuDecoder.BaudOption, ((int)Math.Round(plan.ActualBitRateHz)).ToString(CultureInfo.InvariantCulture));
                    break;
                case EncoderProtocolKind.Lin:
                    decoder = new LinDecoder();
                    cfg.MapPin(LinDecoder.RxPin, 0);
                    cfg.SetOption(LinDecoder.BaudOption, ((int)Math.Round(plan.ActualBitRateHz)).ToString(CultureInfo.InvariantCulture));
                    cfg.SetOption(LinDecoder.LengthOption, "auto");
                    cfg.SetOption(LinDecoder.ChecksumOption, plan.LinEnhancedChecksum ? "enhanced" : "classic");
                    break;
                case EncoderProtocolKind.OneWire:
                    decoder = new OneWireDecoder();
                    cfg.MapPin(OneWireDecoder.DioPin, 0);
                    break;
                case EncoderProtocolKind.NecIr:
                    decoder = new NecIrDecoder();
                    cfg.MapPin(NecIrDecoder.IrPin, 0);
                    break;
                case EncoderProtocolKind.Manchester:
                    decoder = new ManchesterDecoder();
                    cfg.MapPin(ManchesterDecoder.RxPin, 0);
                    cfg.SetOption(ManchesterDecoder.BitrateOption, ((long)Math.Round(plan.ActualBitRateHz)).ToString(CultureInfo.InvariantCulture));
                    break;
                case EncoderProtocolKind.CanWire:
                    decoder = new CanWireDecoder();
                    cfg.MapPin(CanWireDecoder.RxPin, 0);
                    cfg.SetOption(CanWireDecoder.BitrateOption, ((long)Math.Round(plan.ActualBitRateHz)).ToString(CultureInfo.InvariantCulture));
                    break;
                case EncoderProtocolKind.I2c:
                    decoder = new I2cDecoder();
                    cfg.MapPin(I2cDecoder.SclPin, 0);
                    cfg.MapPin(I2cDecoder.SdaPin, 1);
                    break;
                case EncoderProtocolKind.Smbus:
                    decoder = new SmbusDecoder();
                    cfg.MapPin(SmbusDecoder.SclPin, 0);
                    cfg.MapPin(SmbusDecoder.SdaPin, 1);
                    cfg.SetOption(SmbusDecoder.PecOption, "on");
                    break;
                case EncoderProtocolKind.Spi:
                    decoder = new SpiDecoder();
                    cfg.MapPin(SpiDecoder.SclkPin, 0);
                    cfg.MapPin(SpiDecoder.MosiPin, 1);
                    cfg.MapPin(SpiDecoder.CsPin, 2);
                    cfg.SetOption(SpiDecoder.CpolOption, (spiCpol != 0 ? 1 : 0).ToString(CultureInfo.InvariantCulture));
                    cfg.SetOption(SpiDecoder.CphaOption, (spiCpha != 0 ? 1 : 0).ToString(CultureInfo.InvariantCulture));
                    break;
                default:
                    decoder = new I2sDecoder();
                    cfg.MapPin(I2sDecoder.SckPin, 0);
                    cfg.MapPin(I2sDecoder.WsPin, 1);
                    cfg.MapPin(I2sDecoder.SdPin, 2);
                    cfg.SetOption(I2sDecoder.WordBitsOption, "16");
                    break;
            }
            DecoderResult result = decoder.Decode(capture, cfg);
            bool spiModeMismatch = plan.Protocol == EncoderProtocolKind.Spi
                && (plan.PreviewSpiCpol != (spiCpol != 0 ? 1 : 0)
                    || plan.PreviewSpiCpha != (spiCpha != 0 ? 1 : 0));
            AttachCommandDecodeVerdicts(plan, result, spiModeMismatch);
            return result;
        }

        private static void AttachCommandDecodeVerdicts(CompiledProtocolPlan plan, DecoderResult decoded,
            bool spiModeMismatch)
        {
            if (plan == null || decoded == null || plan.Clock == null || plan.Clock.Fout <= 0.0) return;
            bool globalOk = string.IsNullOrEmpty(decoded.Error);
            for (int c = 0; c < plan.CommandSpans.Count; c++)
            {
                ProtocolCommandSpan span = plan.CommandSpans[c];
                double t0 = (span.StartTick - 1.5) / plan.Clock.Fout;
                double t1 = (span.EndTick + 2.5) / plan.Clock.Fout;
                int rowCount = 0;
                bool hasErr = !globalOk;
                bool isSpi = plan.Protocol == EncoderProtocolKind.Spi;
                byte[] expectedSpi = span.ExpectedSpiBytes;
                bool spiMismatch = isSpi && (spiModeMismatch || expectedSpi == null || expectedSpi.Length == 0);
                var sb = new StringBuilder();
                if (decoded.Rows != null)
                {
                    for (int r = 0; r < decoded.Rows.Count; r++)
                    {
                        DecoderRow row = decoded.Rows[r];
                        if (row == null) continue;
                        if (row.EndSeconds < t0 || row.StartSeconds > t1) continue;
                        string k = row.Kind ?? string.Empty;
                        if (isSpi)
                        {
                            // Match within the command's actual preview span,
                            // not the broader visual-overlap tolerance.
                            if (row.StartSeconds < span.StartTick / plan.Clock.Fout
                                || row.EndSeconds > span.EndTick / plan.Clock.Fout) continue;
                            if (k != "spi-mosi") continue;
                            string expectedHex = expectedSpi != null && rowCount < expectedSpi.Length
                                ? "0x" + expectedSpi[rowCount].ToString("X2", CultureInfo.InvariantCulture) : null;
                            string value = row.Text ?? string.Empty;
                            if (expectedHex == null || !value.StartsWith(expectedHex, StringComparison.Ordinal)
                                || (value.Length > expectedHex.Length && value[expectedHex.Length] != ' ')
                                || value.IndexOf(SpiDecoder.UncertaintyPrefix, StringComparison.Ordinal) >= 0)
                                spiMismatch = true;
                        }
                        if (k.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hasErr = true;
                        }
                        if (k == "start" || k == "stop" || k == "activity"
                            || k == "i2c-start" || k == "i2c-stop" || k == "i2c-restart") continue;
                        rowCount++;
                        if (sb.Length < 44 && !string.IsNullOrEmpty(row.Text))
                        {
                            if (sb.Length > 0) sb.Append(" \u00b7 ");
                            sb.Append(row.Text);
                        }
                    }
                }
                if (!isSpi && rowCount == 0 && decoded.Annotations != null)
                {
                    for (int a = 0; a < decoded.Annotations.Count; a++)
                    {
                        DecoderAnnotation ann = decoded.Annotations[a];
                        if (ann == null) continue;
                        if (ann.EndSeconds < t0 || ann.StartSeconds > t1) continue;
                        rowCount++;
                        if (sb.Length < 44 && !string.IsNullOrEmpty(ann.Label))
                        {
                            if (sb.Length > 0) sb.Append(" ");
                            sb.Append(ann.Label);
                        }
                    }
                }
                if (isSpi && (expectedSpi == null || rowCount != expectedSpi.Length)) spiMismatch = true;
                span.VerifiedOk = !hasErr && rowCount > 0 && !spiMismatch;
                string txt = sb.ToString();
                if (txt.Length > 46) txt = txt.Substring(0, 43) + "...";
                span.DecodedLabel = span.VerifiedOk
                    ? ("✓ " + (txt.Length > 0 ? txt : (rowCount.ToString(CultureInfo.InvariantCulture) + " items")))
                    : (hasErr ? "✗ Decode Err" : (spiMismatch ? "✗ SPI preview byte mismatch" : ""));
            }
        }
    }
}
