// =====================================================================
// ENF OcsFFT - Core / Signals / LaneRules.cs
// ---------------------------------------------------------------------------
// R154 (Epoch 4.7): the LA ADOPTION of the R152/R153 engine - the logic
// analyzer is the THIRD instrument the one waveform-rules engine serves
// (the 50-device scan's L2 gap: bench LAs ship pulse-width triggering as
// a lane-specific engine; ours is the same engine, fed the lane).
//
//   * the ADAPTER: packed words (one uint per sample, bit k = lane k -
//     the LogicCapture/DigitalGroup convention) become the engine's
//     waveform view: 0/1 bits -> 0.0/1.0 doubles, GATE-BOUNDED (only the
//     judged span is materialized - memory honesty on deep captures);
//   * the LEVEL CONVENTION, ENFORCED: a lane rule needs a level STRICTLY
//     inside (0,1) - 0.5 recommended. The analog WaveformRule default
//     Level = 0 would silently call EVERY sample of a 0/1 lane high;
//     that misparse is refused in plain language, never guessed around.
//     With Level in (0,1) and Hysteresis 0 the engine's crossing rule
//     EQUALS the digital edge rule level[i] != level[i-1]
//     (LogicAnalyzer.Edges, Stage 6.1) - pinned by a direct cross-engine
//     self-test, so a width-trigger hit and the width statistics can
//     never disagree;
//   * match indices are ABSOLUTE sample indices into the word stream
//     (the gate only bounds the search) - marks land on the capture
//     timeline without translation;
//   * FindAll honors the engine's 4096 cap; Find returns the first match
//     or null (the LogicTrigger.Find role: trigger at capture time).
//
// Mirrored in Python BEFORE this file (mirror_r154.py); goldens identical.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// The R152/R153 engine serving digital lanes: extract a lane as the
    /// engine's waveform view, then trigger/search it with any rule.
    /// </summary>
    public static class LaneRules
    {
        /// <summary>Extract one lane of a packed word stream as 0.0/1.0
        /// doubles over the inclusive gate [i0..i1].</summary>
        public static double[] Extract(uint[] words, int laneCount, int lane,
            int i0, int i1)
        {
            if (words == null || words.Length == 0)
            {
                throw new ArgumentException("the word stream is empty.");
            }
            if (laneCount < 1 || laneCount > 32)
            {
                throw new ArgumentOutOfRangeException("laneCount",
                    "the lane count must be 1..32 (got " + laneCount + ").");
            }
            if (lane < 0 || lane >= laneCount)
            {
                throw new ArgumentOutOfRangeException("lane",
                    "the lane must be 0.." + (laneCount - 1) + " (got "
                    + lane + ").");
            }
            if (i0 < 0 || i1 >= words.Length || i0 > i1)
            {
                throw new ArgumentOutOfRangeException("i0/i1",
                    "the gate must be 0 <= i0 <= i1 < length (got " + i0
                    + ".." + i1 + " of " + words.Length + ").");
            }
            var view = new double[i1 - i0 + 1];
            uint mask = 1u << lane;
            for (int k = i0; k <= i1; k++)
            {
                view[k - i0] = (words[k] & mask) != 0u ? 1.0 : 0.0;
            }
            return view;
        }

        /// <summary>Extract one lane of a logic capture (convenience).</summary>
        public static double[] Extract(LogicCapture capture, int lane, int i0, int i1)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            return Extract(capture.Words, capture.LaneCount, lane, i0, i1);
        }

        /// <summary>Extract one lane of a digital group (convenience).</summary>
        public static double[] Extract(DigitalGroup group, int lane, int i0, int i1)
        {
            if (group == null)
            {
                throw new ArgumentNullException("group");
            }
            if (group.Words == null || group.Words.Length == 0)
            {
                throw new ArgumentException("the word stream is empty.");
            }
            return Extract(group.Words, group.LaneCount, lane, i0, i1);
        }

        /// <summary>All matches of the rule on one lane, capped at
        /// WaveformRules.MaxMatches. Match indices are ABSOLUTE sample
        /// indices into the word stream.</summary>
        public static List<WaveformMatch> FindAll(uint[] words, int laneCount,
            double sampleRateHz, int lane, WaveformRule rule, int i0, int i1)
        {
            double[] view = Prepare(words, laneCount, sampleRateHz, lane, rule, i0, i1);
            List<WaveformMatch> matches = WaveformRules.FindAll(
                view, sampleRateHz, rule, 0, view.Length - 1);
            foreach (WaveformMatch match in matches)
            {
                match.SampleIndex += i0;                 // absolute
                match.TimeSeconds = match.SampleIndex / sampleRateHz;
            }
            return matches;
        }

        /// <summary>All matches on one lane of a logic capture (convenience).</summary>
        public static List<WaveformMatch> FindAll(LogicCapture capture, int lane,
            WaveformRule rule, int i0, int i1)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            return FindAll(capture.Words, capture.LaneCount, capture.SampleRateHz,
                lane, rule, i0, i1);
        }

        /// <summary>All matches on one lane of a digital group (convenience).</summary>
        public static List<WaveformMatch> FindAll(DigitalGroup group, int lane,
            WaveformRule rule, int i0, int i1)
        {
            if (group == null)
            {
                throw new ArgumentNullException("group");
            }
            if (group.Words == null || group.Words.Length == 0)
            {
                throw new ArgumentException("the word stream is empty.");
            }
            return FindAll(group.Words, group.LaneCount, group.SampleRateHz,
                lane, rule, i0, i1);
        }

        /// <summary>The first match of the rule on one lane, or null (the
        /// LogicTrigger.Find role: the trigger position at capture time).
        /// The match index is ABSOLUTE.</summary>
        public static WaveformMatch Find(uint[] words, int laneCount,
            double sampleRateHz, int lane, WaveformRule rule, int i0, int i1)
        {
            double[] view = Prepare(words, laneCount, sampleRateHz, lane, rule, i0, i1);
            WaveformMatch match = WaveformRules.FindFirst(
                view, sampleRateHz, rule, 0, view.Length - 1);
            if (match != null)
            {
                match.SampleIndex += i0;                 // absolute
                match.TimeSeconds = match.SampleIndex / sampleRateHz;
            }
            return match;
        }

        /// <summary>The first match on one lane of a logic capture (convenience).</summary>
        public static WaveformMatch Find(LogicCapture capture, int lane,
            WaveformRule rule, int i0, int i1)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            return Find(capture.Words, capture.LaneCount, capture.SampleRateHz,
                lane, rule, i0, i1);
        }

        /// <summary>The first match on one lane of a digital group (convenience).</summary>
        public static WaveformMatch Find(DigitalGroup group, int lane,
            WaveformRule rule, int i0, int i1)
        {
            if (group == null)
            {
                throw new ArgumentNullException("group");
            }
            if (group.Words == null || group.Words.Length == 0)
            {
                throw new ArgumentException("the word stream is empty.");
            }
            return Find(group.Words, group.LaneCount, group.SampleRateHz,
                lane, rule, i0, i1);
        }

        // ------------------------------------------------------------------

        private static double[] Prepare(uint[] words, int laneCount,
            double sampleRateHz, int lane, WaveformRule rule, int i0, int i1)
        {
            if (words == null || words.Length == 0)
            {
                throw new ArgumentException("the word stream is empty.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0)
            {
                throw new ArgumentException("the sample rate must be > 0.");
            }
            ValidateLaneRule(rule);
            return Extract(words, laneCount, lane, i0, i1);
        }

        /// <summary>The lane-level contract: kinds that use Level need it
        /// STRICTLY inside (0,1) - the analog default 0 would silently
        /// call every sample of a 0/1 lane high. Enforced, never
        /// reinterpreted.</summary>
        private static void ValidateLaneRule(WaveformRule rule)
        {
            if (rule == null)
            {
                throw new ArgumentNullException("rule");
            }
            bool usesLevel = rule.Kind == WaveformRuleKind.Edge
                || rule.Kind == WaveformRuleKind.Width
                || rule.Kind == WaveformRuleKind.Glitch
                || rule.Kind == WaveformRuleKind.Timeout
                || rule.Kind == WaveformRuleKind.NthEdge;
            if (usesLevel && !(rule.Level > 0.0 && rule.Level < 1.0))
            {
                throw new ArgumentException("a lane rule needs a level "
                    + "strictly inside (0,1) - 0.5 is the convention (got "
                    + rule.Level.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + ").");
            }
            switch (rule.Kind)
            {
                case WaveformRuleKind.Width:
                    if (double.IsNaN(rule.MinSeconds) || double.IsNaN(rule.MaxSeconds)
                        || rule.MinSeconds < 0 || rule.MinSeconds > rule.MaxSeconds)
                    {
                        throw new ArgumentException("the width bounds must be "
                            + "0 <= min <= max.");
                    }
                    break;
                case WaveformRuleKind.Glitch:
                    if (double.IsNaN(rule.MaxSeconds) || rule.MaxSeconds <= 0)
                    {
                        throw new ArgumentException("the glitch limit must be > 0.");
                    }
                    break;
                case WaveformRuleKind.Timeout:
                    if (double.IsNaN(rule.MinSeconds) || rule.MinSeconds <= 0)
                    {
                        throw new ArgumentException("the timeout must be > 0.");
                    }
                    break;
                case WaveformRuleKind.NthEdge:
                    if (rule.NthEdge < 1)
                    {
                        throw new ArgumentException("n must be >= 1.");
                    }
                    break;
            }
        }
    }
}
