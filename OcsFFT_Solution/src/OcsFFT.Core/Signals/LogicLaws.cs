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

        /// <summary>Legacy two-group wire vocabulary, retained for portable
        /// protocol/file compatibility. It is NOT the current board profile:
        /// the STM32H743 LA exposes Port H only (D0..D6).</summary>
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

        /// <summary>Whether these capabilities identify the current fixed
        /// STM32H743 profile. A missing device uses that profile offline.
        /// Other explicitly described devices may advertise wider buses.</summary>
        public static bool IsStm32BoardProfile(DeviceCapabilities caps)
        {
            if (caps == null) return true;
            // Board identity wins over a conflicting display-model label.
            if (!string.IsNullOrEmpty(caps.DeviceId)
                && (caps.DeviceId.IndexOf("H743", StringComparison.OrdinalIgnoreCase) >= 0
                    || caps.DeviceId.IndexOf("EWB-NANO-FULL V6", StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            if (string.IsNullOrEmpty(caps.Model)) return true; // unknown identity fails closed
            return caps.Model.IndexOf("H743", StringComparison.OrdinalIgnoreCase) >= 0
                || caps.Model.IndexOf("EWB-NANO-FULL V6", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Hardware lane count, bounded by the software catalogue.
        /// Conflicting older STM32 descriptors cannot revive retired Port D.</summary>
        public static int DetectedBoardLanes(DeviceCapabilities caps)
        {
            int lanes = caps != null && caps.LaChannelCount > 0
                ? Math.Min(16, caps.LaChannelCount) : Stm32BoardLanes;
            return IsStm32BoardProfile(caps) ? Math.Min(Stm32BoardLanes, lanes) : lanes;
        }

        /// <summary>Hardware group mask. The current STM32 is H-only even if
        /// an older descriptor advertises retired groups.</summary>
        public static int DetectedBoardGroups(DeviceCapabilities caps)
        {
            if (IsStm32BoardProfile(caps)) return Stm32BoardGroups;
            if (caps != null && caps.LaSupportedGroups > 0) return caps.LaSupportedGroups;
            return Stm32BoardGroups;
        }

        /// <summary>Usable width is the board census intersected with a loaded
        /// capture's width. Zero captureLanes means no capture width is set.
        /// This is a view/selection limit; stored sample words are not masked.</summary>
        public static int AvailableBoardLanes(DeviceCapabilities caps, int captureLanes = 0)
        {
            int lanes = DetectedBoardLanes(caps);
            return captureLanes > 0 ? Math.Min(lanes, captureLanes) : lanes;
        }

        /// <summary>Mask used when exporting a selected subset of a capture.
        /// Null preserves the legacy full word; a short non-null mask fails
        /// closed. This masks output only, never the stored session words.</summary>
        public static uint ExportWordMask(bool[] laneMask, int laneCount)
        {
            if (laneMask == null) return uint.MaxValue;
            uint wordMask = 0u;
            int limit = Math.Min(32, Math.Min(Math.Max(0, laneCount), laneMask.Length));
            for (int lane = 0; lane < limit; lane++)
                if (laneMask[lane]) wordMask |= 1u << lane;
            return wordMask;
        }

        /// <summary>True only if the lane exists both in the active board
        /// profile and, when supplied, in the loaded capture.</summary>
        public static bool BoardLaneExists(DeviceCapabilities caps, int lane, int captureLanes = 0)
        {
            return lane >= 0 && lane < AvailableBoardLanes(caps, captureLanes);
        }

        /// <summary>Pin name reported by the board; never expose stale pin
        /// names outside its effective hardware census.</summary>
        public static string BoardPinName(DeviceCapabilities caps, int lane)
        {
            if (lane < 0) return "?";
            if (!BoardLaneExists(caps, lane)) return "not available on board";
            if (IsStm32BoardProfile(caps)) return LegacyTwoGroupPinName(lane);
            if (caps != null && caps.LaPinNames != null && lane < caps.LaPinNames.Count
                && !string.IsNullOrEmpty(caps.LaPinNames[lane]))
            {
                return caps.LaPinNames[lane];
            }
            // An unidentified future pin is a logical lane, not a claim that
            // it is wired to any of the retired STM32 Port D pins.
            return "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Full board label. A capture can remove a lane from the
        /// view, but can never make an unwired lane active.</summary>
        public static string BoardLaneName(DeviceCapabilities caps, int lane, int captureLanes = 0)
        {
            if (caps == null && captureLanes <= 0) return LaneName(lane);
            string pin = BoardPinName(caps, lane);
            if (BoardLaneExists(caps, lane) && !BoardLaneExists(caps, lane, captureLanes))
            {
                pin += " (not in capture)";
            }
            return "D" + lane.ToString(System.Globalization.CultureInfo.InvariantCulture) + " · " + pin;
        }

        /// <summary>R183: real STM32H743 / FPGA single-shot record capacity for <paramref name="groups"/>
        /// (65,504 samples in 1-byte Port H mode; 24,576 in two-port mode; 49,152 in Port D halfword mode).</summary>
        public static int BoardDepthCeiling(int groups, DeviceCapabilities caps = null)
        {
            if (!AcceptGroups(groups) || (groups & ~DetectedBoardGroups(caps)) != 0) return 0;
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
            if (IsStm32BoardProfile(caps))
            {
                pins = "PH8,PH9,PH11..PH15";
            }
            else if (caps.LaPinNames != null && caps.LaPinNames.Count > 0)
            {
                int show = Math.Min(Math.Min(caps.LaPinNames.Count, lanes), 8);
                var head = new List<string>(show);
                for (int i = 0; i < show; i++) head.Add(caps.LaPinNames[i]);
                pins = string.Join(",", head) + (caps.LaPinNames.Count > show ? "…" : "");
            }
            else
            {
                pins = "D0..D" + (lanes - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (IsStm32BoardProfile(caps) && lanes <= 7 && (groups & GroupD) == 0)
            {
                return "Auto-Detected HW: " + lanes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " Lanes · Port H (" + pins + ") · 1-Byte Atomic DMA · 0 ns Skew · 65,504 pts";
            }
            return "Auto-Detected HW: " + lanes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " Digital Lanes (" + pins + ") · Advertised board profile";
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

        /// <summary>Extent of the word produced by the selected groups.
        /// A complete board selection uses its advertised lane count. A board
        /// descriptor does not define per-group lane topology, regardless of
        /// its width, so a partial selection is refused rather than guessed.</summary>
        public static int CaptureLaneExtent(DeviceCapabilities caps, int groups)
        {
            int supported = DetectedBoardGroups(caps);
            if (!AcceptGroups(groups) || (groups & ~supported) != 0) return 0;
            int lanes = DetectedBoardLanes(caps);
            return groups == supported ? lanes : 0;
        }

        /// <summary>Pin name for the default/current board profile.</summary>
        public static string PinName(int lane)
        {
            return BoardPinName(null, lane);
        }

        /// <summary>Historical two-group protocol mapping, not the current
        /// STM32 board's LA wiring. Kept for portable legacy records/boards.</summary>
        public static string LegacyTwoGroupPinName(int lane)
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
            return "not in legacy two-group map";
        }

        /// <summary>Legacy two-group protocol port for a lane (not a board capability check).</summary>
        public static string PortGroupName(int lane)
        {
            if (lane >= 0 && lane < GroupHLanes) return "Port H";
            if (lane >= GroupHLanes && lane < GroupLanes) return "Port D";
            return "N/C";
        }

        /// <summary>Legacy two-group protocol badge (not a board capability check).</summary>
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

        /// <summary>The lanes sampled by the default/current board.</summary>
        public static bool LaneExists(int lane)
        {
            return BoardLaneExists(null, lane);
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

        // =================================================================
        // R705d (LA acquisition audit M-5): THE WALL IS EDGES PER SECOND.
        //
        // M-5 measured the push leg at 20 MS/s against an `alternate`
        // pattern -- one transition every sample, the case RLE cannot
        // compress -- and got 78.56 MB/s = 628 Mbit/s, 3.4 bytes per
        // sample. The same 20 MS/s with `quiet`/`uart`/`spi`/`busy`
        // (one edge per eight samples) cost 2.08 MB for 4 M samples and
        // ran clean.
        //
        // Its conclusion is the part worth keeping: "The wall is not a
        // sample-rate limit. It is RLE's inability to compress a dense
        // signal multiplied by the rate. Any user-facing guidance
        // expressed as 'max sample rate' is wrong; the honest bound is
        // edges per second."
        //
        // So this is not a new clamp. Nothing here limits anything --
        // the limits that exist are the firmware's, and they already
        // work. This is the arithmetic that lets a caller say the true
        // thing instead of the false one, and it is a LAW rather than a
        // comment because the false version ("max 20 MS/s") is what the
        // UI would otherwise keep implying.
        // =================================================================

        /// <summary>M-5's measured cost of one RLE pair on the wire: a
        /// 16-bit offset and a 16-bit value.</summary>
        public const int RlePairBytes = 4;

        /// <summary>The datagram payload a block must fit in (the
        /// firmware's ENF_MTU_PAYLOAD, UDP without fragmentation).</summary>
        public const int StreamMtuPayload = 1472;

        /// <summary>The firmware's own pairs-per-datagram cap
        /// (ENF_LOGIC_STREAM_MAX_PAIRS): 12+3+7+17 + 340*4 = 1399 B, sized
        /// against a 1440-byte MTU rather than the 1472 above. It binds
        /// before the MTU does, which is why M-5 measured ~340 samples per
        /// datagram in the dense case and not the ~358 the MTU would
        /// allow.</summary>
        public const int StreamMaxPairsPerDatagram = 340;

        /// <summary>Per-datagram overhead M-5's wire measurement attributes
        /// to framing: 12 bytes of datagram header + 3 + 7 of event and
        /// tag framing, plus the 17-byte logic block header.</summary>
        public const int StreamDatagramOverheadBytes = 12 + 3 + 7 + 17;

        /// <summary>100 Mbit/s Ethernet, the link M-5's cap is quoted
        /// against. Bits, not bytes.</summary>
        public const long FastEthernetBitsPerSecond = 100000000L;

        /// <summary>R705d (M-5): bytes per second the push leg must move for
        /// a capture at <paramref name="rateHz"/> whose signal changes once
        /// every <paramref name="samplesPerEdge"/> samples.
        ///
        /// This is the honest axis. At one edge per sample it reproduces
        /// M-5's dense case; at one edge per eight it reproduces the sparse
        /// one. A caller that wants to warn a user should compare THIS
        /// against the link, not the sample rate against a constant.</summary>
        public static double StreamBytesPerSecond(double rateHz, double samplesPerEdge)
        {
            if (rateHz <= 0.0) return 0.0;
            if (samplesPerEdge < 1.0) samplesPerEdge = 1.0;

            // Pairs per second: one RLE pair per edge. A run of identical
            // samples costs nothing beyond the pair that starts it, which
            // is exactly why the density and not the rate sets the cost.
            double pairsPerSecond = rateHz / samplesPerEdge;

            // Each datagram carries as many pairs as fit beside the header,
            // so the framing is amortised over that many pairs rather than
            // charged per pair.
            double pairsPerDatagram = (StreamMtuPayload - StreamDatagramOverheadBytes)
                / (double)RlePairBytes;
            if (pairsPerDatagram > StreamMaxPairsPerDatagram)
                pairsPerDatagram = StreamMaxPairsPerDatagram;
            if (pairsPerDatagram < 1.0) pairsPerDatagram = 1.0;

            double datagramsPerSecond = pairsPerSecond / pairsPerDatagram;
            return pairsPerSecond * RlePairBytes
                + datagramsPerSecond * StreamDatagramOverheadBytes;
        }

        /// <summary>R705d (M-5): the highest sample rate a link of
        /// <paramref name="linkBitsPerSecond"/> can carry at a given edge
        /// density. THIS is the number user-facing guidance should quote,
        /// and it is a function of the signal, not a constant.
        ///
        /// At one edge per sample on 100 Mbit this returns M-5's ~3.2 MS/s;
        /// at one edge per eight samples it clears 20 MS/s, which is why the
        /// same dial position is fine for UART and fatal for a toggling
        /// clock.</summary>
        public static double MaxRateForLink(double samplesPerEdge, long linkBitsPerSecond)
        {
            if (linkBitsPerSecond <= 0L) return 0.0;
            if (samplesPerEdge < 1.0) samplesPerEdge = 1.0;

            // StreamBytesPerSecond is linear in rateHz at a fixed density,
            // so one probe gives the slope and the answer is exact -- no
            // search, and no dependence on where the probe is taken.
            double probeRate = 1000000.0;
            double bytesAtProbe = StreamBytesPerSecond(probeRate, samplesPerEdge);
            if (bytesAtProbe <= 0.0) return 0.0;

            double bytesPerSecondAvailable = linkBitsPerSecond / 8.0;
            return probeRate * (bytesPerSecondAvailable / bytesAtProbe);
        }

        /// <summary>R705d (M-5): does this capture fit the link? The
        /// question "is 20 MS/s allowed" has no answer; this one does.</summary>
        public static bool StreamFitsLink(double rateHz, double samplesPerEdge,
            long linkBitsPerSecond)
        {
            return StreamBytesPerSecond(rateHz, samplesPerEdge) * 8.0
                <= linkBitsPerSecond;
        }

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

        // -----------------------------------------------------------------
        // R695 (LA audit M-1): how often the poll leg has to come back.
        //
        // The poll fallback (CmdLogicStreamRead, 0x22) reads a circular DMA
        // ring that the board keeps overwriting. One read returns at most
        // StreamSliceMaxSamples, and each read is a synchronous serial round
        // trip, so the host's whole duty cycle has to fit inside the time the
        // ring takes to lap. It did not: the loop slept a flat 8 ms whenever
        // a pass found nothing.
        //
        // 8 ms is not a small overshoot. At 20 MS/s a 65 504-sample ring laps
        // in 3.28 ms, so one sleep is 2.4 complete laps -- the audit measured
        // 3 795 992 of 4 000 000 samples lost, 95 %, in exactly that
        // configuration. At 1 MS/s the same 8 ms is harmless, which is why
        // the constant survived: it is correct for the rate somebody tested
        // and catastrophic two presets up.
        //
        // These two helpers replace the constants with the ring's own
        // arithmetic. They are pure so the self-test can check them against
        // the rates the UI actually offers.

        /// <summary>Largest number of raw samples one LOGIC_STREAM_READ can
        /// return (ENF_LOGIC_BLOCK_SCAN_MAX in firmware/enf/enf.h).</summary>
        public const int StreamSliceMaxSamples = 8192;

        /// <summary>Longest the poll loop may idle before asking again, in
        /// milliseconds, for a ring of <paramref name="depth"/> samples being
        /// filled at <paramref name="rateHz"/>.
        ///
        /// The budget is a quarter of one lap: three quarters of the ring is
        /// left as headroom for the round trip itself and for the scheduler.
        /// Clamped to [0, 8] ms -- 8 preserves today's behaviour at the low
        /// rates where it was never a problem, and 0 means "do not sleep at
        /// all", which is the honest answer when a lap is shorter than a
        /// timer tick.</summary>
        public static int PollIdleMsFor(int depth, int rateHz)
        {
            if (depth <= 0 || rateHz <= 0) return 8;
            long lapMs = (long)depth * 1000L / rateHz;
            long budget = lapMs / 4L;
            if (budget > 8L) budget = 8L;
            if (budget < 0L) budget = 0L;
            return (int)budget;
        }

        /// <summary>How many back-to-back reads one pass of the poll loop
        /// should be willing to make.
        ///
        /// A fixed four reads is 32 768 samples: a whole ring at 1 MS/s and
        /// barely half a lap at 20 MS/s. Sizing it to the ring means a single
        /// pass can always drain one lap, which is the only budget that keeps
        /// up with a writer that laps. Clamped to [4, 64] -- never fewer than
        /// the four it used to do, and never so many that one pass monopolises
        /// the worker.</summary>
        public static int PollDrainReadsFor(int depth, int rateHz)
        {
            if (depth <= 0) return 4;
            long reads = ((long)depth + StreamSliceMaxSamples - 1L)
                       / StreamSliceMaxSamples;
            if (reads < 4L) reads = 4L;
            if (reads > 64L) reads = 64L;
            return (int)reads;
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

        // =================================================================
        // R604 — LANE COMPACTION (his idea 2).
        //
        // «شاید من نیاز نداشته باشم که همزمان 7 بیتش فعال باشه و پهنای باند
        //  اشغال کنم» — and he is right: today a sample costs a 16-bit word
        // whether one lane is alive or thirteen. Compaction squeezes the
        // ACTIVE lanes down to contiguous low bits, in lane order, so the
        // wire pays popcount(mask) bits a sample and nothing for the lanes
        // nobody asked for.
        //
        // A lane outside the mask reads ZERO on the way back — the same law
        // ENF_LogicPackWord already uses for an un-captured group, so a lane
        // that was not sampled is a flat low line the host can NAME, never a
        // random level it might believe.
        //
        // The twin of ENF_LogicCompactLanes / ENF_LogicExpandLanes.
        // =================================================================

        /// <summary>How many bits one sample costs on the packed wire.</summary>
        public static int LaneBits(int laneMask)
        {
            int n = 0;
            int m = laneMask & 0xFFFF;
            while (m != 0) { n += (m & 1); m >>= 1; }
            return n;
        }

        /// <summary>Squeeze the active lanes of <paramref name="word"/> down
        /// to contiguous low bits, in lane order.</summary>
        public static ushort CompactLanes(ushort word, int laneMask)
        {
            int outWord = 0;
            int bit = 0;
            for (int i = 0; i < 16; i++)
            {
                if (((laneMask >> i) & 1) == 0) continue;
                if (((word >> i) & 1) != 0) outWord |= (1 << bit);
                bit++;
            }
            return (ushort)outWord;
        }

        /// <summary>The exact inverse: put each packed bit back on its lane.</summary>
        public static ushort ExpandLanes(ushort compact, int laneMask)
        {
            int outWord = 0;
            int bit = 0;
            for (int i = 0; i < 16; i++)
            {
                if (((laneMask >> i) & 1) == 0) continue;
                if (((compact >> bit) & 1) != 0) outWord |= (1 << i);
                bit++;
            }
            return (ushort)outWord;
        }

        /// <summary>The packed body length: ceil(count * bits / 8).</summary>
        public static int PackedBytes(int count, int bits)
        {
            if (bits <= 0 || count <= 0) return 0;
            long need = ((long)count * bits + 7) / 8;
            return need > int.MaxValue ? 0 : (int)need;
        }

        /// <summary>The edge count at which the packed and run-length wires
        /// cost the same. The BOARD measures both per block and sends the
        /// smaller; this only ever explains the choice.</summary>
        public static double CrossoverEdges(int samples, int laneMask)
        {
            return samples * (double)LaneBits(laneMask) / 32.0;
        }
    }
}
