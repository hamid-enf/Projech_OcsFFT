// =====================================================================
// ENF OcsFFT — Core / Signals / EdgeTrigger.cs
// ---------------------------------------------------------------------------
// Edge-trigger detection (the first trigger type of the Phase-4 trigger
// engine; pulse-width/window/runt follow in later stages).
//
// The crossing rule is a pure function of ONE (previous, current) pair,
// so the decision is identical no matter how the stream is chunked —
// the same house rule as every other Signals/ class (self-tested).
//
// Threshold semantics (documented, scope-standard): a rising edge is
// previous < level AND current >= level; falling is the mirror image.
// The sample exactly AT the level belongs to the high side.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Trigger edge direction.</summary>
    public enum TriggerEdge
    {
        /// <summary>previous &lt; level and current &gt;= level.</summary>
        Rising = 0,

        /// <summary>previous &gt;= level and current &lt; level.</summary>
        Falling = 1,

        /// <summary>Either direction.</summary>
        Both = 2
    }

    public static class EdgeTrigger
    {
        /// <summary>True when the (previous -> current) step crosses the level in the requested direction.</summary>
        public static bool IsCrossing(double previous, double current, double level, TriggerEdge edge)
        {
            switch (edge)
            {
                case TriggerEdge.Rising:
                    return previous < level && current >= level;

                case TriggerEdge.Falling:
                    return previous >= level && current < level;

                default:
                    return (previous < level && current >= level)
                        || (previous >= level && current < level);
            }
        }

        /// <summary>
        /// First index i in [fromIndex, samples.Length) where the pair
        /// (samples[i-1], samples[i]) crosses the level. Returns -1 when no
        /// crossing exists. Index 0 can never be a result (it has no
        /// previous sample); fromIndex is clamped up to 1.
        /// </summary>
        public static int Find(double[] samples, int fromIndex, double level, TriggerEdge edge)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (fromIndex < 1) fromIndex = 1;

            for (int i = fromIndex; i < samples.Length; i++)
            {
                if (IsCrossing(samples[i - 1], samples[i], level, edge))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
