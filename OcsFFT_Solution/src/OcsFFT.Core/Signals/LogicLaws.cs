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
        public const int MinDepth = 16;
        public const int MaxDepth = 262144;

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

        /// <summary>The record ceiling of a mask: the port's memory is one
        /// budget, so a second buffer halves it. The firmware's own numbers
        /// (LA_PORT_SAMPLES / LA_PORT_SAMPLES2) — the app plans with the same
        /// law instead of discovering the refusal after an arm.</summary>
        public static int PortDepthCeiling(int groups)
        {
            return groups == GroupBoth ? 32768 : 65536;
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
