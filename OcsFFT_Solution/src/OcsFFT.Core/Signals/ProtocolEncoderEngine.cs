// =====================================================================
// ENF OcsFFT — Core / Signals / ProtocolEncoderEngine.cs
// ---------------------------------------------------------------------------
// R189 — Hardware Timer + DMA Protocol Encoder & 64-Command TX Queue Engine
//
// Compiles 1-wire, 2-wire, and 3-wire digital bus protocols into exact
// STM32H743 240 MHz timer + DMA2 compare tables (0% CPU jitter) paired
// 1-to-1 with OcsFFT's Logic Analyzer protocol decoders:
//
//   1-Wire (1 DMA timer pin — e.g. PH10 [TIM5] or PA8 [TIM1]):
//     * UART (8N1 / 8E1 / 8O1 — ASCII text or hex bytes)
//     * Modbus RTU (Addr + Func + Data + automatic CRC-16/MODBUS + 3.5-char idle)
//     * LIN 2.x (13-bit Sync Break + 0x55 + Protected ID + Data + Classic/Enhanced CS)
//     * 1-Wire (Reset/Presence + Write-0 60 us / Write-1 6 us slots + optional CRC-8)
//     * NEC IR (9 ms leader + 4.5 ms space + 32-bit Addr/~Addr/Cmd/~Cmd + 560 us stop)
//     * Manchester (IEEE 802.3 / G.E. Thomas mid-bit transitions)
//     * CAN 2.0A Wire (SOF + 11-bit ID + DLC + Data + CRC-15 + bit stuffing + ACK + EOF)
//
//   2-Wire (2 independent DMA timers started within <10 ns via CmdPwmSyncStart):
//     * I2C Master Frame (START, 7-bit Addr + R/W, ACK, Data bytes, STOP)
//     * SMBus (I2C framing + automatic SMBus CRC-8 PEC byte)
//
//   3-Wire (3 independent DMA timers started within <10 ns via CmdPwmSyncStart):
//     * SPI Master Frame (SCLK, MOSI, active-low CS; Mode 0..3 CPOL/CPHA)
//     * I2S Philips Stereo (SCK/BCLK, WS, SD; 16-bit stereo words)
//
// Transmission Modes:
//   * SingleShot (1x)     — DMA_NORMAL plays once and parks every wire on bus idle
//   * BurstCount (Nx)     — DMA_NORMAL / multi-burst plays exact N repetitions then parks
//   * ContinuousLoop (∞)  — DMA_CIRCULAR loops hardware table continuously (0% CPU)
//
// TX Command Queue (up to 64 commands):
//   * Packs queued commands + inter-command idle gaps into ONE atomic <= 4096-pt
//     hardware DMA table whenever total ticks <= 4096 (0 ns inter-command jitter),
//     and automatically partitions into sequential hardware bursts when a large
//     64-command script exceeds 4096 ticks.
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
        /// <summary>Idle ticks inserted after this command before the next queued command.</summary>
        public int PostGapTicks = 8;

        public string Summary(EncoderProtocolKind kind)
        {
            string p = (Payload ?? string.Empty).Trim();
            if (p.Length > 28) p = p.Substring(0, 25) + "...";
            switch (kind)
            {
                case EncoderProtocolKind.Uart:
                    return "UART [" + p + "] +" + PostGapTicks.ToString(CultureInfo.InvariantCulture) + "t";
                case EncoderProtocolKind.ModbusRtu:
                    return "MB Slave 0x" + (Address & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " Fn 0x" + (SubCommand & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " [" + p + "] +CRC16";
                case EncoderProtocolKind.Lin:
                    return "LIN ID 0x" + (Address & 0x3F).ToString("X2", CultureInfo.InvariantCulture)
                        + (Flag ? " Enh" : " Cls") + " [" + p + "]";
                case EncoderProtocolKind.OneWire:
                    return "1-Wire Reset + [" + p + "]" + (Flag ? " +CRC8" : "");
                case EncoderProtocolKind.NecIr:
                    return "NEC Addr 0x" + (Address & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " Cmd 0x" + (SubCommand & 0xFF).ToString("X2", CultureInfo.InvariantCulture);
                case EncoderProtocolKind.Manchester:
                    return "Manch [" + p + "] +" + PostGapTicks.ToString(CultureInfo.InvariantCulture) + "t";
                case EncoderProtocolKind.CanWire:
                    return "CAN ID 0x" + (Address & 0x7FF).ToString("X3", CultureInfo.InvariantCulture)
                        + " [" + p + "] +CRC15";
                case EncoderProtocolKind.I2c:
                    return "I2C 0x" + (Address & 0x7F).ToString("X2", CultureInfo.InvariantCulture)
                        + (Flag ? " R" : " W") + " [" + p + "]";
                case EncoderProtocolKind.Smbus:
                    return "SMBus 0x" + (Address & 0x7F).ToString("X2", CultureInfo.InvariantCulture)
                        + " Cmd 0x" + (SubCommand & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
                        + " [" + p + "] +PEC";
                case EncoderProtocolKind.Spi:
                    return "SPI CS [" + p + "] +" + PostGapTicks.ToString(CultureInfo.InvariantCulture) + "t";
                default:
                    return "I2S [" + p + "]";
            }
        }
    }

    public sealed class ProtocolBurstSegment
    {
        /// <summary>Lane-packed word per carrier tick (bit r = wire role r).</summary>
        public uint[] Words = new uint[0];
        /// <summary>Per-role duty fractions (0.0 or 1.0) of length Words.Length.</summary>
        public double[][] RoleDuties = new double[0][];
        /// <summary>Hardware RepeatCount for this segment (0 = infinite circular, >=1 = finite DMA_NORMAL).</summary>
        public int HardwareRepeatCount = 1;

        public int Points { get { return Words != null ? Words.Length : 0; } }
    }

    public sealed class CompiledProtocolPlan
    {
        public EncoderProtocolKind Protocol;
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
        public readonly List<ProtocolBurstSegment> Segments = new List<ProtocolBurstSegment>();
        /// <summary>Full preview words across the compiled queue (bit r = role r).</summary>
        public uint[] PreviewWords = new uint[0];
        /// <summary>Idle level (0 or 1) per wire role for clean post-burst parking.</summary>
        public int[] IdleLevels = new int[0];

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
        public double SinglePassDurationSeconds
        {
            get
            {
                return (Clock != null && !Clock.Refused && Clock.Fout > 0.0)
                    ? (TotalCompiledTicks / Clock.Fout)
                    : 0.0;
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
                    list.Add(new ProtocolQueueCommand { Payload = "text:ENF", PostGapTicks = 6 });
                    list.Add(new ProtocolQueueCommand { Payload = "text:OK\\r\\n", PostGapTicks = 8 });
                    break;
                case EncoderProtocolKind.ModbusRtu:
                    list.Add(new ProtocolQueueCommand { Address = 0x01, SubCommand = 0x03, Payload = "00 00 00 02", PostGapTicks = 40 });
                    list.Add(new ProtocolQueueCommand { Address = 0x01, SubCommand = 0x06, Payload = "00 10 12 34", PostGapTicks = 40 });
                    break;
                case EncoderProtocolKind.Lin:
                    list.Add(new ProtocolQueueCommand { Address = 0x10, Flag = false, Payload = "2A 01", PostGapTicks = 12 });
                    break;
                case EncoderProtocolKind.OneWire:
                    list.Add(new ProtocolQueueCommand { Flag = true, Payload = "33", PostGapTicks = 20 });
                    break;
                case EncoderProtocolKind.NecIr:
                    list.Add(new ProtocolQueueCommand { Address = 0x04, SubCommand = 0x1A, Payload = "", PostGapTicks = 20 });
                    break;
                case EncoderProtocolKind.Manchester:
                    list.Add(new ProtocolQueueCommand { Payload = "45 4E 46", PostGapTicks = 8 });
                    break;
                case EncoderProtocolKind.CanWire:
                    list.Add(new ProtocolQueueCommand { Address = 0x123, Payload = "45 4E 46", PostGapTicks = 12 });
                    break;
                case EncoderProtocolKind.I2c:
                    list.Add(new ProtocolQueueCommand { Address = 0x50, Flag = false, Payload = "00 42 A5", PostGapTicks = 8 });
                    list.Add(new ProtocolQueueCommand { Address = 0x50, Flag = true, Payload = "7F", PostGapTicks = 8 });
                    break;
                case EncoderProtocolKind.Smbus:
                    list.Add(new ProtocolQueueCommand { Address = 0x50, Flag = false, SubCommand = 0x01, Payload = "2A", PostGapTicks = 10 });
                    break;
                case EncoderProtocolKind.Spi:
                    list.Add(new ProtocolQueueCommand { Payload = "9F 45 4E", PostGapTicks = 8 });
                    list.Add(new ProtocolQueueCommand { Payload = "06", PostGapTicks = 8 });
                    break;
                default:
                    list.Add(new ProtocolQueueCommand { Payload = "12 34 56 78", PostGapTicks = 4 });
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
            bool[] outputPatternCapable)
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
                        return roles[j] + " and " + roles[i] + " are both on TIM" + outputTimers[i]
                            + " (one timer has one update-DMA channel). Assign each wire to a separate timer (e.g. PA8 [TIM1], PB8 [TIM16], PB9 [TIM17], PH10 [TIM5]).";
                    }
                }
            }
            return string.Empty;
        }

        public static CompiledProtocolPlan Compile(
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
            bool allTimersWide32 = false,
            double timerClockHz = DefaultTimerClockHz)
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
            string pinErr = ValidatePinAssignment(kind, outputs, outputTimers, outputPatternCapable);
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

            var commandBlobs = new List<uint[]>(commands.Count);
            for (int c = 0; c < commands.Count; c++)
            {
                ProtocolQueueCommand cmd = commands[c];
                if (cmd == null) throw new ArgumentException("Command #" + (c + 1) + " is null.");
                uint[] cmdWords = EncodeSingleCommand(kind, cmd, uartParityMode, spiCpol, spiCpha, idleWord);
                if (cmdWords.Length > MaxDmaPoints)
                {
                    throw new ArgumentException("Command #" + (c + 1) + " compiles to "
                        + cmdWords.Length + " timer ticks, exceeding the 4,096-point hardware DMA ceiling.");
                }
                commandBlobs.Add(cmdWords);
            }

            var plan = new CompiledProtocolPlan
            {
                Protocol = kind,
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
                IdleLevels = idleLevels
            };

            // Pack commands sequentially into <= 4096-point hardware DMA tables
            var rawSegments = new List<uint[]>();
            var cur = new List<uint>();
            AppendRepeat(cur, idleWord, LeadIdleTicksFor(kind));

            for (int c = 0; c < commandBlobs.Count; c++)
            {
                uint[] blob = commandBlobs[c];
                if (cur.Count + blob.Length + 2 > MaxDmaPoints && cur.Count > LeadIdleTicksFor(kind))
                {
                    AppendRepeat(cur, idleWord, 2);
                    rawSegments.Add(cur.ToArray());
                    cur.Clear();
                    AppendRepeat(cur, idleWord, LeadIdleTicksFor(kind));
                }
                if (cur.Count + blob.Length + 1 > MaxDmaPoints)
                {
                    // Single large command near 4096 ceiling: minimal lead/trail idle
                    cur.Clear();
                    cur.Add(idleWord);
                    cur.AddRange(blob);
                    if (cur.Count < MaxDmaPoints) cur.Add(idleWord);
                    else cur[cur.Count - 1] = idleWord;
                    rawSegments.Add(cur.ToArray());
                    cur.Clear();
                    AppendRepeat(cur, idleWord, LeadIdleTicksFor(kind));
                    continue;
                }
                cur.AddRange(blob);
            }
            if (cur.Count > LeadIdleTicksFor(kind))
            {
                if (cur.Count < MaxDmaPoints) cur.Add(idleWord);
                else cur[cur.Count - 1] = idleWord;
                rawSegments.Add(cur.ToArray());
            }

            // Build full preview stream
            var preview = new List<uint>();
            for (int s = 0; s < rawSegments.Count; s++)
            {
                preview.AddRange(rawSegments[s]);
            }
            plan.PreviewWords = preview.ToArray();

            if (rawSegments.Count == 1)
            {
                uint[] segWords = rawSegments[0];
                if (repeatMode == EncoderRepeatMode.ContinuousLoop)
                {
                    plan.SingleAtomicDmaBuffer = true;
                    plan.Segments.Add(BuildSegment(segWords, roles.Length, 0));
                }
                else
                {
                    int totalWanted = repeatMode == EncoderRepeatMode.SingleShot ? 1 : Math.Max(1, repeatCount);
                    int maxHwRepsPerBurst = Math.Max(1, (MaxDmaPoints + 1) / Math.Max(1, segWords.Length));
                    if (totalWanted <= maxHwRepsPerBurst)
                    {
                        plan.SingleAtomicDmaBuffer = true;
                        plan.Segments.Add(BuildSegment(segWords, roles.Length, totalWanted));
                    }
                    else
                    {
                        plan.SingleAtomicDmaBuffer = false;
                        int rem = totalWanted;
                        while (rem > 0)
                        {
                            int take = Math.Min(rem, maxHwRepsPerBurst);
                            plan.Segments.Add(BuildSegment(segWords, roles.Length, take));
                            rem -= take;
                        }
                    }
                }
            }
            else
            {
                plan.SingleAtomicDmaBuffer = false;
                if (repeatMode == EncoderRepeatMode.ContinuousLoop)
                {
                    throw new ArgumentException("The " + commands.Count
                        + "-command queue compiles to " + plan.PreviewWords.Length
                        + " ticks (> 4,096 single circular DMA buffer). Use 1x Single-Shot or Nx Burst mode (which streams multi-segment queues automatically), or shorten the queue for Continuous ∞ loop.");
                }
                int passes = repeatMode == EncoderRepeatMode.SingleShot ? 1 : Math.Max(1, repeatCount);
                for (int r = 0; r < passes; r++)
                {
                    for (int s = 0; s < rawSegments.Count; s++)
                    {
                        plan.Segments.Add(BuildSegment(rawSegments[s], roles.Length, 1));
                    }
                }
            }

            return plan;
        }

        private static ProtocolBurstSegment BuildSegment(uint[] words, int roleCount, int hwRepeat)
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
                HardwareRepeatCount = hwRepeat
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
                case EncoderProtocolKind.I2s:
                    return 2; // 2 half-clocks per SCLK/SCK cycle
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

        private static int LeadIdleTicksFor(EncoderProtocolKind kind)
        {
            switch (kind)
            {
                case EncoderProtocolKind.ModbusRtu:
                    return 40; // >= 3.5 character times (> 38.5 bit times)
                case EncoderProtocolKind.NecIr:
                    return 4;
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

        private static uint[] EncodeSingleCommand(
            EncoderProtocolKind kind,
            ProtocolQueueCommand cmd,
            int uartParityMode,
            int spiCpol,
            int spiCpha,
            uint idleWord)
        {
            var w = new List<uint>();
            int gap = Math.Max(2, Math.Min(512, cmd.PostGapTicks));

            switch (kind)
            {
                case EncoderProtocolKind.Uart:
                {
                    byte[] bytes = ParsePayloadBytes(cmd.Payload, true);
                    if (bytes.Length == 0) throw new ArgumentException("UART command payload is empty.");
                    for (int i = 0; i < bytes.Length; i++)
                    {
                        AppendUartByte(w, bytes[i], uartParityMode);
                    }
                    AppendRepeat(w, 1u, gap);
                    break;
                }
                case EncoderProtocolKind.ModbusRtu:
                {
                    byte[] body = ParsePayloadBytes(cmd.Payload, false);
                    var frame = new List<int>(2 + body.Length + 2);
                    frame.Add(cmd.Address & 0xFF);
                    frame.Add(cmd.SubCommand & 0xFF);
                    for (int i = 0; i < body.Length; i++) frame.Add(body[i]);
                    int crc = Modbus.Crc16(frame, frame.Count);
                    frame.Add(crc & 0xFF);
                    frame.Add((crc >> 8) & 0xFF);
                    for (int i = 0; i < frame.Count; i++)
                    {
                        AppendUartByte(w, (byte)frame[i], 0);
                    }
                    AppendRepeat(w, 1u, Math.Max(40, gap)); // >= 3.5-char silence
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
                    AppendRepeat(w, 0u, 13); // 13-bit dominant Sync Break
                    AppendRepeat(w, 1u, 2);  // Break delimiter
                    AppendUartByte(w, 0x55, 0);
                    AppendUartByte(w, (byte)pid, 0);
                    for (int i = 0; i < data.Length; i++) AppendUartByte(w, data[i], 0);
                    AppendUartByte(w, (byte)cs, 0);
                    AppendRepeat(w, 1u, gap);
                    break;
                }
                case EncoderProtocolKind.OneWire:
                {
                    byte[] raw = ParsePayloadBytes(cmd.Payload, false);
                    if (raw.Length == 0) throw new ArgumentException("1-Wire command requires at least 1 byte (e.g. 33 or CC 44).");
                    var all = new List<int>(raw.Length + 1);
                    for (int i = 0; i < raw.Length; i++) all.Add(raw[i]);
                    if (cmd.Flag)
                    {
                        all.Add(OneWire.RomCrc8(all));
                    }
                    // 10 us per tick at 100 kHz: Reset 500 us (50t) + wait 20 us (2t) + Presence 100 us (10t) + recov 100 us (10t)
                    AppendRepeat(w, 0u, 50);
                    AppendRepeat(w, 1u, 2);
                    AppendRepeat(w, 0u, 10);
                    AppendRepeat(w, 1u, 10);
                    for (int bi = 0; bi < all.Count; bi++)
                    {
                        int v = all[bi];
                        for (int b = 0; b < 8; b++)
                        {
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
                        }
                    }
                    AppendRepeat(w, 1u, Math.Max(8, gap));
                    break;
                }
                case EncoderProtocolKind.NecIr:
                {
                    int addr = cmd.Address & 0xFF;
                    int command = cmd.SubCommand & 0xFF;
                    int[] necBytes = { addr, (~addr) & 0xFF, command, (~command) & 0xFF };
                    // 1 tick = 560 us: Leader 9 ms = 16 ticks LOW, Space 4.5 ms = 8 ticks HIGH
                    AppendRepeat(w, 0u, 16);
                    AppendRepeat(w, 1u, 8);
                    for (int bi = 0; bi < 4; bi++)
                    {
                        int v = necBytes[bi];
                        for (int b = 0; b < 8; b++) // LSB first
                        {
                            int bit = (v >> b) & 1;
                            AppendRepeat(w, 0u, 1);                 // 560 us burst LOW
                            AppendRepeat(w, 1u, bit != 0 ? 3 : 1);  // 1680 us (3t) for 1, 560 us (1t) for 0
                        }
                    }
                    AppendRepeat(w, 0u, 1); // trailing 560 us stop burst
                    AppendRepeat(w, 1u, Math.Max(10, gap));
                    break;
                }
                case EncoderProtocolKind.Manchester:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length == 0) throw new ArgumentException("Manchester command requires at least 1 byte.");
                    bool first = true;
                    for (int bi = 0; bi < data.Length; bi++)
                    {
                        int v = data[bi];
                        for (int b = 7; b >= 0; b--)
                        {
                            int bit = (v >> b) & 1;
                            uint firstHalf = bit == 0 ? 0u : 1u;  // IEEE 802.3: 0 = rising (0->1), 1 = falling (1->0)
                            uint secondHalf = bit == 0 ? 1u : 0u;
                            if (first)
                            {
                                w.Add(firstHalf);
                                first = false;
                            }
                            w.Add(firstHalf);
                            w.Add(secondHalf);
                        }
                    }
                    uint last = w.Count > 0 ? w[w.Count - 1] : 1u;
                    AppendRepeat(w, last, Math.Max(6, gap));
                    AppendRepeat(w, 1u, 4);
                    break;
                }
                case EncoderProtocolKind.CanWire:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length > 8) throw new ArgumentException("CAN 2.0A DLC supports 0..8 bytes.");
                    var rawBits = new List<int>();
                    rawBits.Add(0); // SOF
                    AppendMsbBits(rawBits, cmd.Address & 0x7FF, 11);
                    rawBits.Add(0); // RTR = data
                    rawBits.Add(0); // IDE = standard
                    rawBits.Add(0); // r0
                    AppendMsbBits(rawBits, data.Length, 4);
                    for (int i = 0; i < data.Length; i++) AppendMsbBits(rawBits, data[i], 8);
                    int crc15 = CanWire.Crc15(rawBits);
                    AppendMsbBits(rawBits, crc15, 15);

                    int run = 0;
                    int lastBit = -1;
                    for (int i = 0; i < rawBits.Count; i++)
                    {
                        int bit = rawBits[i];
                        if (run == 5)
                        {
                            int stuff = 1 - lastBit;
                            w.Add((uint)stuff);
                            lastBit = stuff;
                            run = 1;
                        }
                        w.Add((uint)bit);
                        if (bit == lastBit) run++;
                        else { lastBit = bit; run = 1; }
                    }
                    w.Add(1u); // CRC delimiter
                    w.Add(0u); // ACK slot (dominant)
                    w.Add(1u); // ACK delimiter
                    AppendRepeat(w, 1u, 7 + Math.Max(3, gap)); // EOF (7) + intermission
                    break;
                }
                case EncoderProtocolKind.I2c:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    byte addrByte = (byte)(((cmd.Address & 0x7F) << 1) | (cmd.Flag ? 1 : 0));
                    AppendI2cTransaction(w, addrByte, data);
                    AppendRepeat(w, idleWord, gap);
                    break;
                }
                case EncoderProtocolKind.Smbus:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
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
                    AppendI2cTransaction(w, addrByte, fullPayload);
                    AppendRepeat(w, idleWord, gap);
                    break;
                }
                case EncoderProtocolKind.Spi:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length == 0) throw new ArgumentException("SPI command requires at least 1 byte.");
                    uint[] spiWords = SpiPattern.ToWords(data, 1, spiCpol != 0 ? 1 : 0, spiCpha != 0 ? 1 : 0);
                    w.AddRange(spiWords);
                    AppendRepeat(w, idleWord, gap);
                    break;
                }
                default:
                {
                    byte[] data = ParsePayloadBytes(cmd.Payload, false);
                    if (data.Length < 2) throw new ArgumentException("I2S requires at least 2 bytes (16-bit word).");
                    int sampleCount = data.Length / 2;
                    if (sampleCount < 2)
                    {
                        sampleCount = 2; // L + R stereo pair
                    }
                    var samples = new int[sampleCount];
                    for (int s = 0; s < sampleCount; s++)
                    {
                        int b0 = (2 * s < data.Length) ? data[2 * s] : 0;
                        int b1 = (2 * s + 1 < data.Length) ? data[2 * s + 1] : 0;
                        samples[s] = (short)((b0 << 8) | b1);
                    }
                    AppendI2sFrame(w, samples, 16);
                    AppendRepeat(w, idleWord, gap);
                    break;
                }
            }
            return w.ToArray();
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

        private static void AppendI2cTransaction(List<uint> w, byte addrByte, byte[] data)
        {
            // 4 quarter-ticks per SCL bit:
            //   START: (SCL=1,SDA=1) -> (SCL=1,SDA=0) -> (SCL=0,SDA=0)
            //   Each bit: Q0(SCL=0,SDA=d), Q1(SCL=1,SDA=d), Q2(SCL=1,SDA=d), Q3(SCL=0,SDA=d)
            //   STOP:  (SCL=0,SDA=0) -> (SCL=1,SDA=0) -> (SCL=1,SDA=1)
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

        private static void AppendI2sFrame(List<uint> w, int[] samples, int bits)
        {
            // Role 0 = SCK, Role 1 = WS (0 = Left, 1 = Right), Role 2 = SD
            // Philips I2S 1-bit delay: WS transitions 1 SCK cycle before MSB
            EmitI2s(w, 0, 1, 0);
            EmitI2s(w, 1, 1, 0);
            int prevWs = 0; // first word is Left (WS=0), announced 1 SCK before MSB
            EmitI2s(w, 0, prevWs, 0);
            EmitI2s(w, 1, prevWs, 0);
            for (int s = 0; s < samples.Length; s++)
            {
                int curWs = (s % 2 == 0) ? 0 : 1;
                int nextWs = ((s + 1) % 2 == 0) ? 0 : 1;
                int val = samples[s];
                for (int b = bits - 1; b >= 0; b--)
                {
                    int sd = (val >> b) & 1;
                    int wsLine = (b == 0) ? nextWs : curWs;
                    EmitI2s(w, 0, wsLine, sd);
                    EmitI2s(w, 1, wsLine, sd);
                }
            }
            // Complete trailing word's MSB setup + park
            EmitI2s(w, 0, 1, 0);
            EmitI2s(w, 1, 1, 0);
        }

        private static void EmitI2s(List<uint> w, int sck, int ws, int sd)
        {
            w.Add((uint)((sck & 1) | ((ws & 1) << 1) | ((sd & 1) << 2)));
        }

        /// <summary>Feed the compiled hardware DMA table through a simulated oversampled
        /// LogicCapture (8x per carrier tick, mirroring LA capture) and decode with the
        /// real OcsFFT protocol decoder to prove 100% end-to-end framing validity.</summary>
        public static DecoderResult VerifyDecodeRoundTrip(
            CompiledProtocolPlan plan, int uartParityMode, int spiCpol, int spiCpha)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            const int oversample = 8;
            uint[] src = plan.PreviewWords ?? new uint[0];
            var sampled = new uint[src.Length * oversample];
            for (int i = 0; i < src.Length; i++)
            {
                uint v = src[i];
                int baseIdx = i * oversample;
                for (int k = 0; k < oversample; k++) sampled[baseIdx + k] = v;
            }
            double sampleRate = plan.Clock.Fout * oversample;
            var capture = new LogicCapture(sampled, sampleRate, Math.Max(4, plan.Roles.Length));
            var cfg = new DecoderConfig();

            IDecoder decoder;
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
            return decoder.Decode(capture, cfg);
        }
    }
}
