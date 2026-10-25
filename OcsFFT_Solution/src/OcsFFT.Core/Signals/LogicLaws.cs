// =====================================================================
// ENF OcsFFT — Core / Signals / LogicLaws.cs
// ---------------------------------------------------------------------------
// R160: the logic engine's ACCEPTANCE laws, one home on the host. The C
// engine (enf_logic.c: ENF_LogicCheckRate / ENF_LogicDefaults /
// ENF_LogicCommand) refuses the same numbers with the same names, and the
// mirror (tools/mirrors/mirror_r160_logic_engine.py) pins them in Python.
// A number is REFUSED, never silently clamped — the board must not be asked
// for a rate it cannot honour and then report a capture at another rate.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Signals
{
    public static class LogicLaws
    {
        public const int MinRateHz = 1000;
        public const int StandardMinRateHz = 10000;
        public const int MaxRateHz = 10000000;
        public const int MaxPerfRateHz = 20000000;
        public const int TimerClockHz = 240000000;
        public const int DefaultRateHz = 1000000;
        public const int MinDepth = 16;
        public const int MaxDepth = 262144;

        /// <summary>R174.11 / R174.12: canonical preset ladder for the Logic
        /// Analyzer rate combo (index 0 = 1 MS/s default, index 3 = 10 MS/s
        /// normal ceiling, index 4 = 20 MS/s Max-Performance ceiling). Every
        /// preset in the standard 10 kS/s .. 20 MS/s bench range divides the
        /// 240 MHz TIM4 clock with ZERO remainder.</summary>
        public static readonly int[] PresetRatesHz = new int[]
        {
            1000000,
            2000000,
            5000000,
            10000000,
            20000000,
            500000,
            200000,
            100000,
            50000,
            20000,
            10000,
            1000
        };

        /// <summary>Preset rate at <paramref name="index"/> (out-of-range returns 1 MS/s).</summary>
        public static double PresetRateAt(int index)
        {
            if (index < 0 || index >= PresetRatesHz.Length) return DefaultRateHz;
            return PresetRatesHz[index];
        }

        /// <summary>Exact preset index for <paramref name="rateHz"/>, or -1 for a custom rate.</summary>
        public static int ExactPresetIndex(double rateHz)
        {
            for (int i = 0; i < PresetRatesHz.Length; i++)
            {
                if (Math.Abs(PresetRatesHz[i] - rateHz) < 0.5) return i;
            }
            return -1;
        }

        /// <summary>Pure nearest-preset lookup (never mutates UI state).</summary>
        public static int NearestPresetIndex(double rateHz)
        {
            int bestIndex = 0;
            double bestDelta = double.MaxValue;
            for (int i = 0; i < PresetRatesHz.Length; i++)
            {
                double delta = Math.Abs(PresetRatesHz[i] - rateHz);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    bestIndex = i;
                }
            }
            return bestIndex;
        }

        /// <summary>R161 / R174.12: the two capture groups on the real
        /// STM32H743IIT6 board (.ioc ground truth):
        ///   - Port H (7 inputs -> D0..D6): PH8, PH9, PH11, PH12, PH13, PH14, PH15.
        ///     PH10 is TIM5_CH1 PWM output and is NEVER sampled or reconfigured!
        ///   - Port D (6 inputs -> D7..D12): PD2..PD7 (FMC SDRAM pins untouched).
        /// Total real board lanes = 7 + 6 = 13 (D0..D12).</summary>
        public const int GroupH = 0x01;
        public const int GroupD = 0x02;
        public const int GroupBoth = 0x03;
        public const int GroupHLanes = 7;
        public const int GroupDLanes = 6;
        public const int GroupLanes = 13;
        /// <summary>R183: STM32H743 v1 board LA hardware profile — 7 real digital inputs
        /// on Port H (PH8, PH9, PH11..PH15; PH10 = TIM5_CH1 excluded; Port D retired
        /// from LA so capture runs 1-byte atomic GPIOH->IDR[15:8] DMA with zero skew).</summary>
        public const int Stm32BoardLanes = 7;
        public const int Stm32BoardGroups = GroupH;
        /// <summary>R183: 1-byte upper-IDR Port H single-shot DMA ceiling (2047 * 32 = 65,504
        /// samples, 32-byte D-cache line aligned and safely &lt;= 65,535 16-bit NDTR).</summary>
        public const int PortHByteSamples = 65504;

        /// <summary>R183: auto-detected hardware digital lane count from GET_INFO (tag 0x45),
        /// defaulting to 7 lanes on STM32H743 and scaling to 16+ on future FPGA boards.</summary>
        public static int DetectedBoardLanes(DeviceCapabilities caps)
        {
            if (caps != null && caps.LaChannelCount > 0) return Math.Min(16, caps.LaChannelCount);
            return Stm32BoardLanes;
        }

        /// <summary>R183: auto-detected hardware capture group mask from GET_INFO (tag 0x47),
        /// defaulting to GroupH (0x01) on STM32H743.</summary>
        public static int DetectedBoardGroups(DeviceCapabilities caps)
        {
            if (caps != null && caps.LaSupportedGroups > 0) return caps.LaSupportedGroups;
            return Stm32BoardGroups;
        }

        /// <summary>R183: true when digital lane <paramref name="lane"/> is wired on the
        /// connected board (or within an offline capture of width <paramref name="captureLanes"/>).</summary>
        public static bool BoardLaneExists(DeviceCapabilities caps, int lane, int captureLanes = 0)
        {
            int limit = Math.Max(DetectedBoardLanes(caps), captureLanes);
            return lane >= 0 && lane < limit;
        }

        /// <summary>R183: pin name reported by the connected board for <paramref name="lane"/>.</summary>
        public static string BoardPinName(DeviceCapabilities caps, int lane)
        {
            if (lane < 0) return "?";
            if (caps != null && caps.LaPinNames != null && lane < caps.LaPinNames.Count && !string.IsNullOrEmpty(caps.LaPinNames[lane]))
            {
                return caps.LaPinNames[lane];
            }
            int hwLanes = DetectedBoardLanes(caps);
            if (lane < hwLanes)
            {
                return lane < GroupLanes ? PinName(lane) : ("FPGA" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return "unwired (FPGA)";
        }

        /// <summary>R183: full lane label for the connected board ("D0 · PH8" or "D8 · unwired (FPGA)").</summary>
        public static string BoardLaneName(DeviceCapabilities caps, int lane, int captureLanes = 0)
        {
            if (captureLanes > DetectedBoardLanes(caps) && lane >= DetectedBoardLanes(caps) && lane < captureLanes)
            {
                return "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture) + " · file/synth";
            }
            return "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture) + " · " + BoardPinName(caps, lane);
        }

        /// <summary>R183: real STM32H743 / FPGA single-shot record capacity for <paramref name="groups"/>
        /// (65,504 samples in 1-byte Port H mode; 24,576 in two-port mode; 49,152 in Port D halfword mode).</summary>
        public static int BoardDepthCeiling(int groups, DeviceCapabilities caps = null)
        {
            if (caps != null && caps.MemorySamples > PortHByteSamples) return (int)Math.Min(MaxDepth, caps.MemorySamples);
            if (groups == GroupH) return PortHByteSamples;
            return groups == GroupBoth ? TwoGroupSamples : OneGroupSamples;
        }

        /// <summary>R183: concise human-readable hardware capability badge for Logic Analyzer &amp; MSO.</summary>
        public static string DescribeBoardLaCapability(DeviceCapabilities caps)
        {
            int lanes = DetectedBoardLanes(caps);
            int groups = DetectedBoardGroups(caps);
            if (caps == null)
            {
                return "HW Profile: STM32H743 · 7 Digital Inputs (Port H: PH8, PH9, PH11..PH15) · 1-Byte DMA · 65,504 pts";
            }
            string pins = "";
            if (caps.LaPinNames != null && caps.LaPinNames.Count > 0)
            {
                int show = Math.Min(caps.LaPinNames.Count, 8);
                var head = new List<string>(show);
                for (int i = 0; i < show; i++) head.Add(caps.LaPinNames[i]);
                pins = string.Join(",", head) + (caps.LaPinNames.Count > show ? "…" : "");
            }
            else
            {
                pins = lanes <= 7 ? "PH8,PH9,PH11..PH15" : ("D0..D" + (lanes - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (lanes <= 7 && (groups & GroupD) == 0)
            {
                return "Auto-Detected HW: " + lanes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " Lanes · Port H (" + pins + ") · 1-Byte Atomic DMA · 0 ns Skew · 65,504 pts";
            }
            return "Auto-Detected HW: " + lanes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " Digital Lanes (" + pins + ") · FPGA/Wide Bus Active";
        }

        /// <summary>At least one group, and never a bit the board cannot read.</summary>
        public static bool AcceptGroups(int groups)
        {
            return groups == GroupH || groups == GroupD || groups == GroupBoth;
        }

        /// <summary>The lanes a group mask actually samples (7 / 6 / 13).</summary>
        public static int LanesFor(int groups)
        {
            int lanes = 0;
            if ((groups & GroupH) != 0) lanes += GroupHLanes;
            if ((groups & GroupD) != 0) lanes += GroupDLanes;
            return lanes;
        }

        /// <summary>R174.12: which MCU pin a captured lane IS on STM32H743IIT6.
        /// Port H carries 7 inputs (D0=PH8, D1=PH9, D2..D6=PH11..PH15 — PH10 is
        /// TIM5_CH1 PWM output and is skipped); Port D carries 6 inputs
        /// (D7..D12=PD2..PD7; FMC SDRAM pins untouched).</summary>
        public static string PinName(int lane)
        {
            if (lane < 0) return "?";
            if (lane < 2)
            {
                return "PH" + (8 + lane).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (lane < GroupHLanes)
            {
                return "PH" + (9 + lane).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (lane < GroupLanes)
            {
                return "PD" + (lane - 5).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return "not on this board";
        }

        /// <summary>R174.12: which GPIO port owns <paramref name="lane"/> ("Port H", "Port D", or "N/C").</summary>
        public static string PortGroupName(int lane)
        {
            if (lane >= 0 && lane < GroupHLanes) return "Port H";
            if (lane >= GroupHLanes && lane < GroupLanes) return "Port D";
            return "N/C";
        }

        /// <summary>R174.12: compact left-rail port badge ("H" for the 7 Port H pins, "D" for the 6 Port D pins).</summary>
        public static string PortGroupBadge(int lane)
        {
            if (lane >= 0 && lane < GroupHLanes) return "H";
            if (lane >= GroupHLanes && lane < GroupLanes) return "D";
            return "\u2014";
        }

        /// <summary>The lane's full name: "D3 · PH11" (the middle dot is the
        /// literal character, never an escape — the panel shows it as typed).</summary>
        public static string LaneName(int lane)
        {
            return "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " · " + PinName(lane);
        }

        /// <summary>R174.2: the lanes this board actually samples.</summary>
        public static bool LaneExists(int lane)
        {
            return lane >= 0 && lane < GroupLanes;
        }

        /// <summary>R163: a PLANNING figure only. The board's real budget is
        /// whatever its port reports in the SET_LOGIC echo (tag 0x57) — his
        /// linker proved why guessing is wrong: two 128 KB records in .bss
        /// overflowed RAM_D1 by 129,376 bytes, so the shipping port keeps a
        /// 96 KB pool (49152 samples for one group, 24576 per port for two).
        /// Never clamp with this number; clamp with the echo.</summary>
        public const int OneGroupSamples = 49152;
        public const int TwoGroupSamples = 24576;

        /// <summary>The 96 KB pool those two numbers come from.</summary>
        public const int PortPoolBytes = 98304;

        /// <summary>R174.1 (his bench: «چه عمق ۱۰۰۰۰ بذارم چه هر چی، باز همون
        /// ۳۲ میلی‌ثانیه»): the LIVE loop armed the board's whole budget and
        /// ignored the depth combo, so every run lasted the same
        /// `budget / rate`. The chunk is the USER's depth, clamped by the
        /// board's own reported ceiling — one law, mirrored in Python.</summary>
        public static int LiveChunk(int requested, int depthMax)
        {
            int chunk = requested > 0 ? requested : TwoGroupSamples;
            if (depthMax > 0 && chunk > depthMax) chunk = depthMax;
            if (chunk < 512) chunk = 512;
            if (chunk > MaxDepth) chunk = MaxDepth;
            return chunk;
        }

        /// <summary>The record's own duration: the honest answer to "how long
        /// is 10 000 samples at this rate".</summary>
        public static double SecondsFor(int samples, int rateHz)
        {
            if (samples <= 0 || rateHz <= 0) return 0.0;
            return samples / (double)rateHz;
        }

        /// <summary>The planning fallback for a board that reports nothing.</summary>
        public static int PortDepthCeiling(int groups)
        {
            return groups == GroupBoth ? TwoGroupSamples : OneGroupSamples;
        }

        /// <summary>R174.12: the 13-pin lane map, mirrored bit-for-bit with
        /// enf_logic.c (ENF_LogicPackWord):
        ///   D0..D1  = PH8..PH9   (skipping PH10 = TIM5_CH1 PWM output!)
        ///   D2..D6  = PH11..PH15
        ///   D7..D12 = PD2..PD7   (FMC SDRAM pins masked off).
        /// A group that was not captured reads zero.</summary>
        public static ushort PackWord(ushort portH, ushort portD, int groups)
        {
            ushort word = 0;
            if ((groups & GroupH) != 0)
            {
                ushort hLow = (ushort)((portH >> 8) & 0x0003);
                ushort hHigh = (ushort)(((portH >> 11) & 0x001F) << 2);
                word |= (ushort)(hLow | hHigh);
            }
            if ((groups & GroupD) != 0)
            {
                word |= (ushort)(((portD >> 2) & 0x003F) << 7);
            }
            return word;
        }

        public static bool AcceptRate(int rateHz)
        {
            return rateHz >= MinRateHz && rateHz <= MaxRateHz;
        }

        /// <summary>R174.12: mode-aware rate ceiling (10 MS/s normal, 20 MS/s when
        /// competing DMA/SDRAM engines are hardware-quiesced via Max Performance).</summary>
        public static int CeilingForMode(bool maxPerf)
        {
            return maxPerf ? MaxPerfRateHz : MaxRateHz;
        }

        public static bool AcceptRateMode(int rateHz, bool maxPerf)
        {
            return rateHz >= MinRateHz && rateHz <= CeilingForMode(maxPerf);
        }

        /// <summary>R174.12: standard H7 bench dial window (10 kS/s .. 10 MS/s normal,
        /// 10 kS/s .. 20 MS/s in Max Performance).</summary>
        public static bool AcceptStandardBoardRate(int rateHz, bool maxPerf)
        {
            return rateHz >= StandardMinRateHz && rateHz <= CeilingForMode(maxPerf);
        }

        /// <summary>R174.12: exact STM32H743 TIM4 (240 MHz) integer-divisor solver,
        /// bit-identical to ENF_LogicSolveTimerRate in enf_logic.c.</summary>
        public static int SolveTimerRate(int requestedHz, out int psc, out int arr)
        {
            if (requestedHz <= 0)
            {
                psc = 0;
                arr = 0;
                return 0;
            }
            uint req = (uint)requestedHz;
            uint clk = (uint)TimerClockHz;
            uint total = (clk + (req / 2u)) / req;
            if (total < 2u) total = 2u;
            uint uPsc = (total - 1u) / 65536u;
            if (uPsc > 65535u) uPsc = 65535u;
            uint pscDiv = uPsc + 1u;
            uint period = (total + (pscDiv / 2u)) / pscDiv;
            if (period < 2u) period = 2u;
            if (period > 65536u) period = 65536u;
            psc = (int)uPsc;
            arr = (int)(period - 1u);
            uint actualTicks = pscDiv * period;
            return (int)((clk + (actualTicks / 2u)) / actualTicks);
        }

        public static int QuantizeTimerRate(int requestedHz)
        {
            int psc, arr;
            return SolveTimerRate(requestedHz, out psc, out arr);
        }

        public static bool AcceptDepth(int depth)
        {
            return depth >= MinDepth && depth <= MaxDepth;
        }

        public static bool AcceptPre(int preSamples, int depth)
        {
            return preSamples >= 0 && preSamples < depth;
        }

        /// <summary>A trigger value may only carry bits inside its mask — a
        /// bit outside would never be compared and would silently never fire.</summary>
        public static bool AcceptTrigger(ushort mask, ushort value)
        {
            return (value & ~mask) == 0;
        }

        /// <summary>The pre-trigger split a software trigger will show for a
        /// match at <paramref name="index"/> (the firmware's
        /// ENF_LogicFindTrigger): never negative.</summary>
        public static int TriggerStart(int index, int preSamples)
        {
            if (index < 0) return 0;
            return index > preSamples ? index - preSamples : 0;
        }

        /// <summary>R170: the settle margin a pull must give the engine
        /// BEYOND the record's own fill time (milliseconds).</summary>
        public const int SettleMarginMs = 25;

        /// <summary>R170 (his bench report: "Board capture failed — status
        /// 0x03 bad parameter … this flash predates the logic engine", right
        /// after a visit to Digital Output). The engine fills exactly
        /// depth/rate seconds; the old call site passed THAT number as the
        /// settle time, so STOP could arrive before the DMA had written a
        /// single sample — and an empty record is `ENF_ST_PARAM` from
        /// LOGIC_BLOCK, not a missing engine. This is the ONE settle law:
        /// the fill time, plus a quarter of it (at least
        /// <see cref="SettleMarginMs"/> ms) for the serial round-trips.
        /// The board is innocent; the PC's arithmetic was not.</summary>
        public static int SettleMsFor(int depth, int rateHz)
        {
            int rate = rateHz > 0 ? rateHz : MinRateHz;
            long fill = (long)depth * 1000L / rate;
            if (fill < 1L) fill = 1L;
            if (fill > 60000L) fill = 60000L;
            long margin = fill / 4L;
            if (margin < SettleMarginMs) margin = SettleMarginMs;
            return (int)Math.Min(60000L, fill + margin);
        }

        /// <summary>Why a configuration would be refused, or empty when it is
        /// accepted. The window prints this verbatim.</summary>
        public static string Explain(int rateHz, int depth, ushort mask, ushort value, int pre,
            int groups = GroupBoth)
        {
            return ExplainMode(rateHz, depth, mask, value, pre, groups, false);
        }

        public static string ExplainMode(int rateHz, int depth, ushort mask, ushort value, int pre,
            int groups, bool maxPerf)
        {
            int ceiling = CeilingForMode(maxPerf);
            if (!AcceptRateMode(rateHz, maxPerf))
            {
                return "the sample rate must be " + MinRateHz + ".." + ceiling + " Hz (asked "
                    + rateHz + ")";
            }
            if (!AcceptDepth(depth))
            {
                return "the depth must be " + MinDepth + ".." + MaxDepth + " samples (asked " + depth + ")";
            }
            if (!AcceptPre(pre, depth))
            {
                return "the pre-trigger samples must be fewer than the depth " + depth + " (asked " + pre + ")";
            }
            if (!AcceptGroups(groups))
            {
                return "the capture groups must be 0x01 (Port H), 0x02 (Port D) or 0x03 (both) — asked 0x"
                    + groups.ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
            }
            if (!AcceptTrigger(mask, value))
            {
                return "the trigger value 0x" + value.ToString("X2",
                    System.Globalization.CultureInfo.InvariantCulture) + " carries bits outside its mask 0x"
                    + mask.ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
            }
            return string.Empty;
        }
    }
}
