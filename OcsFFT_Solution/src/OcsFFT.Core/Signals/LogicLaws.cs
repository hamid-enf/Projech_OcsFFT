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
        public static string Explain(int rateHz, int depth, ushort mask, ushort value, int pre)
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
