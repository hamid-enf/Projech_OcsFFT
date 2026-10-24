// =====================================================================
// ENF OcsFFT — Core / Signals / LogicFilter.cs
// ---------------------------------------------------------------------------
// R174.2 — the per-lane NOISE FILTER of the Logic Analyzer, one home.
//
// His order: «مثلا می‌گم روی فلان ورودی یک فیلتر نویز داشته باش که اگر داده
// توی اون محدوده بود دیگه تشخیصش نده … نویز رو نادیده بگیره و روی چارت همون
// خط پیوسته ادامه خط پیوسته‌ش باشه» — a per-lane minimum pulse width. A pulse
// narrower than the width is a glitch: it is absorbed into the level that was
// there before it, so the drawn line is one continuous level, and the decoder
// downstream sees the same clean line (one filtered record, never a picture
// that disagrees with the decode).
//
// THE LAW — and the two honesty points that make it checkable:
//   * ZERO TIMING BIAS. The decision is delayed by the width, never the edge:
//     when a level finally survives the width, the whole run is written from
//     ITS FIRST SAMPLE, so a real edge keeps its exact time. A filter that
//     shifted edges would silently move every decode by the width.
//   * A WIDTH OF 0 (or 1) IS OFF, byte for byte. The default filter is none,
//     and "none" must not touch a single sample — the raw record and the
//     filtered one are the same array.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R174.2: the per-lane glitch filter (minimum pulse width).</summary>
    public static class LogicFilter
    {
        /// <summary>The width in SAMPLES for a width in microseconds — the
        /// unit the panel takes (0 µs = off). Rounded down, never below 1,
        /// because a width of 0 samples means "off" and a width of half a
        /// sample cannot swallow anything anyway.</summary>
        public static int SamplesFor(double microseconds, int rateHz)
        {
            if (rateHz <= 0) return 0;
            if (double.IsNaN(microseconds) || double.IsInfinity(microseconds) || microseconds <= 0.0)
            {
                return 0;
            }
            double samples = Math.Floor(microseconds * 1e-6 * rateHz);
            if (samples < 1.0) return 1;
            if (samples > int.MaxValue) return int.MaxValue;
            return (int)samples;
        }

        /// <summary>True when every lane's width is off — the caller then
        /// hands the ORIGINAL array on (the raw record, never a copy).</summary>
        public static bool IsOff(int[] minSamples)
        {
            if (minSamples == null) return true;
            for (int i = 0; i < minSamples.Length; i++)
            {
                if (minSamples[i] > 1) return false;
            }
            return true;
        }

        /// <summary>Filter every lane whose width is above one sample. The
        /// lanes are independent (the width lives per lane, his «روی فلان
        /// ورودی»), and <paramref name="suppressed"/> counts the pulses the
        /// filter removed — the panel says the number it changed.
        ///
        /// The INPUT array is never modified: a filtered copy is returned,
        /// so the raw record stays available for the exports.</summary>
        public static uint[] Apply(uint[] words, int laneCount, int[] minSamples, out int suppressed)
        {
            suppressed = 0;
            if (words == null || words.Length == 0) return words;
            if (minSamples == null || IsOff(minSamples)) return words;
            if (laneCount > 32) laneCount = 32;
            var output = new uint[words.Length];
            Array.Copy(words, output, words.Length);
            int n = words.Length;
            for (int lane = 0; lane < laneCount && lane < minSamples.Length; lane++)
            {
                int min = minSamples[lane];
                if (min <= 1) continue;                 // this lane is off
                uint mask = 1u << lane;
                int level = (words[0] & mask) != 0u ? 1 : 0;
                int pendingStart = -1;                  // the run that is deciding
                int pendingLength = 0;
                for (int i = 1; i < n; i++)
                {
                    int sample = (words[i] & mask) != 0u ? 1 : 0;
                    if (sample == level)
                    {
                        if (pendingLength > 0)
                        {
                            suppressed++;               // the pulse died before the width
                            pendingLength = 0;
                            pendingStart = -1;
                        }
                        continue;
                    }
                    if (pendingLength == 0) pendingStart = i;
                    pendingLength++;
                    if (pendingLength >= min)
                    {
                        // the run IS real: write it from its FIRST sample, so
                        // the edge keeps its exact time (no bias, no shift)
                        for (int k = pendingStart; k <= i; k++)
                        {
                            if (sample == 1) output[k] |= mask;
                            else output[k] &= ~mask;
                        }
                        level = sample;
                        pendingLength = 0;
                        pendingStart = -1;
                    }
                    else
                    {
                        // still deciding: keep the old level on this sample
                        if (level == 1) output[i] |= mask;
                        else output[i] &= ~mask;
                    }
                }
                if (pendingLength > 0) suppressed++;
            }
            return output;
        }

        /// <summary>Transitions per lane — the number the filter must reduce,
        /// used by the panel's readout and by the self-test.</summary>
        public static int EdgesOf(uint[] words, int lane)
        {
            if (words == null || words.Length < 2) return 0;
            uint mask = 1u << lane;
            int edges = 0;
            int previous = (words[0] & mask) != 0u ? 1 : 0;
            for (int i = 1; i < words.Length; i++)
            {
                int level = (words[i] & mask) != 0u ? 1 : 0;
                if (level != previous)
                {
                    edges++;
                    previous = level;
                }
            }
            return edges;
        }

        /// <summary>R180: single-pass bitwise XOR edge counter across all lanes
        /// simultaneously (13x faster on 5,000,000-sample captures — prevents
        /// UI freeze when stopping Live LA).</summary>
        public static int[] EdgesOfAll(uint[] words, int laneCount)
        {
            if (laneCount < 0) laneCount = 0;
            if (laneCount > 32) laneCount = 32;
            var counts = new int[laneCount];
            if (words == null || words.Length < 2 || laneCount == 0) return counts;
            uint mask = laneCount >= 32 ? uint.MaxValue : ((1u << laneCount) - 1u);
            uint prev = words[0] & mask;
            for (int i = 1; i < words.Length; i++)
            {
                uint cur = words[i] & mask;
                uint diff = cur ^ prev;
                if (diff == 0u) continue;
                prev = cur;
                int lane = 0;
                while (diff != 0u && lane < laneCount)
                {
                    if ((diff & 1u) != 0u) counts[lane]++;
                    diff >>= 1;
                    lane++;
                }
            }
            return counts;
        }
    }
}
