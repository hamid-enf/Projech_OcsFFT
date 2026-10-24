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

namespace Enf.OcsFFT.Core.Signals
{
    public static class LogicLaws
    {
        public const int MinRateHz = 1000;
        public const int MaxRateHz = 10000000;
        public const int DefaultRateHz = 1000000;
        public const int MinDepth = 16;
        public const int MaxDepth = 262144;

        /// <summary>R174.11: canonical preset ladder for the Logic Analyzer rate
        /// combo (index 0 = 1 MS/s default, index 3 = 10 MS/s board ceiling).
        /// Kept in Core so preset lookup never mutates a UI ComboBox.</summary>
        public static readonly int[] PresetRatesHz = new int[]
        {
            1000000,
            2000000,
            5000000,
            10000000,
            500000,
            200000,
            100000,
            50000,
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

        /// <summary>R161: the two capture groups (the board census's PLAN A).
        /// Port H's high byte is D0..D7; Port D's PD2..PD7 are D8..D13.</summary>
        public const int GroupH = 0x01;
        public const int GroupD = 0x02;
        public const int GroupBoth = 0x03;
        public const int GroupLanes = 14;

        /// <summary>At least one group, and never a bit the board cannot read.</summary>
        public static bool AcceptGroups(int groups)
        {
            return groups == GroupH || groups == GroupD || groups == GroupBoth;
        }

        /// <summary>The lanes a group mask actually samples (8 / 6 / 14).</summary>
        public static int LanesFor(int groups)
        {
            int lanes = 0;
            if ((groups & GroupH) != 0) lanes += 8;
            if ((groups & GroupD) != 0) lanes += 6;
            return lanes;
        }

        /// <summary>R174.2: which MCU pin a captured lane IS. The port reads
        /// GPIOH's high byte (PH8..PH15) as D0..D7 and GPIOD's PD2..PD7 as
        /// D8..D13; PD0/PD1 are the SDRAM's and are never touched. Lanes
        /// above the census are named as what they are — not on this board.
        /// ONE home: the analyzer's rail, its Lanes page, the CSV and the VCD
        /// all read these helpers.</summary>
        public static string PinName(int lane)
        {
            if (lane < 0) return "?";
            if (lane < 8)
            {
                return "PH" + (8 + lane).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (lane < GroupLanes)
            {
                return "PD" + (lane - 6).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return "not on this board";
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

        /// <summary>The lane map, mirrored: D0..D7 = PH8..PH15, D8..D13 =
        /// PD2..PD7. A group that was not captured reads zero.</summary>
        public static ushort PackWord(ushort portH, ushort portD, int groups)
        {
            ushort word = 0;
            if ((groups & GroupH) != 0) word |= (ushort)((portH >> 8) & 0x00FF);
            if ((groups & GroupD) != 0) word |= (ushort)(((portD >> 2) & 0x003F) << 8);
            return word;
        }

        public static bool AcceptRate(int rateHz)
        {
            return rateHz >= MinRateHz && rateHz <= MaxRateHz;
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
            if (!AcceptRate(rateHz))
            {
                return "the sample rate must be " + MinRateHz + ".." + MaxRateHz + " Hz (asked "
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
