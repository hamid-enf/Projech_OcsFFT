// =====================================================================
// ENF OcsFFT — Core / Signals / WaveformRules.cs
// ---------------------------------------------------------------------------
// R152 (Epoch 4.7 opener, the PARITY+ sprint): the ONE waveform rule
// engine behind three features competitors ship separately — the scope's
// advanced TRIGGERS (S1), the Logic Analyzer's pulse-width trigger (L2)
// and waveform SEARCH & MARK (S3). Born from the 50-device world scans
// (docs/research/SCOPE_SUITE_FEATURE_SCAN.md): every bench scope in the
// top 50 ships width/glitch/timeout/runt/nth-edge; ours land as a single
// pure engine whose every match can feed the EventDatabase timeline.
//
// Semantics (mirrored in Python BEFORE this file; goldens identical):
//   * the GATE [i0, i1] is INCLUSIVE; i0's sample seeds the state;
//   * crossings carry HYSTERESIS (the Schmitt rule): a rising cross fires
//     at the FIRST sample >= Level + Hysteresis while in the Low state, a
//     falling cross at the first sample <= Level - Hysteresis while High;
//     Hysteresis 0 = the plain crossing. The chatter pin: +-50 mV around
//     the level gives 49 false edges at H = 0 and ZERO at H = 100 mV;
//   * EDGE: every crossing of the chosen direction;
//   * WIDTH: complete pulses of the chosen polarity (positive =
//     rising -> falling); the width is (end - start)/fs; Inside [min,max]
//     is INCLUSIVE, Outside is its exact complement; the match sits on the
//     pulse's FIRST sample (the trigger point); an incomplete pulse cut by
//     the gate is NOT judged (never a guess);
//   * GLITCH: a pulse (either polarity) with width <= MaxSeconds — the
//     narrow-pulse special case with its own user vocabulary;
//   * TIMEOUT: an interval with NO crossing in either direction for >=
//     MinSeconds — bounded by consecutive crossings or the gate edges;
//     the match sits at intervalStart + MinSeconds (capped to i1);
//   * RUNT (two thresholds Low < High): a positive runt rises through Low
//     but never reaches High before falling back through Low; a negative
//     runt falls through High but never falls below Low before rising
//     back. The CLEAN pulse is never flagged;
//   * NTH EDGE: the Nth crossing (N >= 1) of the chosen direction;
//   * FindAll caps at MaxMatches = 4096 (the WaveformMask memory-honesty
//     convention); FindFirst ignores the cap and returns the first match
//     or null — the trigger-arming primitive.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The rule families the engine evaluates.</summary>
    public enum WaveformRuleKind
    {
        /// <summary>Every crossing of one direction (the base rule).</summary>
        Edge,
        /// <summary>Pulse width inside or outside bounds.</summary>
        Width,
        /// <summary>A pulse no longer than the limit; polarity is selectable
        /// when explicitly enabled, otherwise legacy either-polarity applies.</summary>
        Glitch,
        /// <summary>No transition for at least a time.</summary>
        Timeout,
        /// <summary>Crosses one threshold, fails the second.</summary>
        Runt,
        /// <summary>The Nth crossing of one direction.</summary>
        NthEdge,
        /// <summary>
        /// R170 (S1 completion): the rise time between the Low and High
        /// crossings meets the bounds (Inside inclusive / Outside the
        /// complement — the Width semantics).
        /// </summary>
        RiseTime,
        /// <summary>The fall time between the High and Low crossings.</summary>
        FallTime
    }

    /// <summary>The pulse polarity a Width/Glitch rule judges.</summary>
    public enum WaveformPolarity
    {
        /// <summary>High pulses (rising then falling).</summary>
        Positive,
        /// <summary>Low pulses (falling then rising).</summary>
        Negative,
        /// <summary>Both families.</summary>
        Either
    }

    /// <summary>Width bounds semantics: inclusive inside, or the complement.</summary>
    public enum WaveformWidthMode
    {
        Inside,
        Outside
    }

    /// <summary>One rule configuration (all fields plain data).</summary>
    public sealed class WaveformRule
    {
        /// <summary>The rule family.</summary>
        public WaveformRuleKind Kind;
        /// <summary>The crossing threshold (Edge/Width/Glitch/Timeout/NthEdge).</summary>
        public double Level;
        /// <summary>The Schmitt band around the level (>= 0; 0 = plain).</summary>
        public double Hysteresis;
        /// <summary>Edge direction: true = rising.</summary>
        public bool Rising = true;
        /// <summary>NthEdge only (R129/A-13): count EVERY crossing
        /// (Schmitt crossings alternate by construction) — the honest
        /// "Both". False keeps the Rising-directed count.</summary>
        public bool BothEdges;
        /// <summary>Width: the inclusive lower bound (seconds); RiseTime/FallTime reuse it (Inside inclusive / Outside the complement).</summary>
        public double MinSeconds;
        /// <summary>Width/Glitch: the upper bound (seconds); RiseTime/FallTime reuse it.</summary>
        public double MaxSeconds;
        /// <summary>Width/Glitch polarity.</summary>
        public WaveformPolarity Polarity = WaveformPolarity.Positive;
        /// <summary>When true, Glitch honors Polarity. False preserves the
        /// original either-polarity behavior for existing rule callers.</summary>
        public bool GlitchPolarityEnabled;
        /// <summary>Width: Inside or Outside the bounds.</summary>
        public WaveformWidthMode Mode = WaveformWidthMode.Inside;
        /// <summary>Runt / RiseTime / FallTime: the lower threshold (Low &lt; High).</summary>
        public double LowLevel;
        /// <summary>Runt / RiseTime / FallTime: the upper threshold.</summary>
        public double HighLevel;
        /// <summary>NthEdge: which crossing (1-based; BothEdges counts both directions).</summary>
        public int NthEdge = 1;
    }

    /// <summary>One rule hit.</summary>
    public sealed class WaveformMatch
    {
        /// <summary>The sample the match sits on (the trigger point).</summary>
        public int SampleIndex;
        /// <summary>SampleIndex / sampleRate.</summary>
        public double TimeSeconds;
    }

    /// <summary>The unified waveform trigger/search engine.</summary>
    public static class WaveformRules
    {
        /// <summary>The FindAll cap (memory honesty on long captures).</summary>
        public const int MaxMatches = 4096;

        private sealed class Crossing
        {
            public int Index;
            public bool Rising;
        }

        /// <summary>All matches in the gate, capped at MaxMatches.</summary>
        public static List<WaveformMatch> FindAll(double[] samples, double sampleRateHz,
            WaveformRule rule, int i0, int i1)
        {
            bool ignored;
            return FindAll(samples, sampleRateHz, rule, i0, i1, out ignored);
        }

        /// <summary>R96 (S17a4-06, his catch): the HONEST cap — the same
        /// 4096 budget (the timeline's memory honesty), the truncation
        /// NAMED: out truncated is true when the gate produced more
        /// matches than the budget kept. The old shape cut silently — a
        /// 5000-hit capture returned 4096 marks and the user believed
        /// "all of them".</summary>
        public static List<WaveformMatch> FindAll(double[] samples, double sampleRateHz,
            WaveformRule rule, int i0, int i1, out bool truncated)
        {
            List<WaveformMatch> matches = Evaluate(samples, sampleRateHz, rule, i0, i1);
            truncated = matches.Count > MaxMatches;
            if (truncated)
            {
                matches.RemoveRange(MaxMatches, matches.Count - MaxMatches);
            }
            return matches;
        }

        /// <summary>The first match at/after i0, or null — the arming primitive.</summary>
        public static WaveformMatch FindFirst(double[] samples, double sampleRateHz,
            WaveformRule rule, int i0, int i1)
        {
            List<WaveformMatch> matches = Evaluate(samples, sampleRateHz, rule, i0, i1);
            return matches.Count > 0 ? matches[0] : null;
        }

        // ------------------------------------------------------------------

        // R153: internal (was private). The zone-qualified trigger iterates
        // candidates WITHOUT the public FindAll cap - the 4096 cap is a
        // PUBLIC memory guarantee, and this composition returns the first
        // qualifier, so it needs no cap of its own.
        internal static List<WaveformMatch> Evaluate(double[] samples, double sampleRateHz,
            WaveformRule rule, int i0, int i1)
        {
            Validate(samples, sampleRateHz, rule, i0, i1);
            var matches = new List<WaveformMatch>();
            switch (rule.Kind)
            {
                case WaveformRuleKind.Edge:
                {
                    foreach (Crossing c in Crossings(samples, i0, i1,
                        rule.Level, rule.Hysteresis, rule.Rising))
                    {
                        Add(matches, c.Index, sampleRateHz);
                    }
                    break;
                }
                case WaveformRuleKind.Width:
                case WaveformRuleKind.Glitch:
                {
                    foreach (Pulse pulse in Pulses(samples, i0, i1, rule.Level,
                        rule.Hysteresis, rule.Polarity,
                        rule.Kind == WaveformRuleKind.Glitch && !rule.GlitchPolarityEnabled))
                    {
                        double width = (pulse.End - pulse.Start) / sampleRateHz;
                        double tolMin = 1e-9 * Math.Max(1e-12, rule.MinSeconds);
                        double tolMax = 1e-9 * Math.Max(1e-12, rule.MaxSeconds);
                        bool hit;
                        if (rule.Kind == WaveformRuleKind.Glitch)
                        {
                            hit = width <= rule.MaxSeconds + tolMax;
                        }
                        else if (rule.Mode == WaveformWidthMode.Inside)
                        {
                            hit = width >= rule.MinSeconds - tolMin && width <= rule.MaxSeconds + tolMax;
                        }
                        else
                        {
                            hit = width < rule.MinSeconds - tolMin || width > rule.MaxSeconds + tolMax;
                        }
                        if (hit) Add(matches, pulse.Start, sampleRateHz);
                    }
                    break;
                }
                case WaveformRuleKind.Timeout:
                {
                    List<Crossing> all = AllCrossings(samples, i0, i1,
                        rule.Level, rule.Hysteresis);
                    // A valid timeout can exceed Int64 or be unbounded.
                    // Saturate before casting, as the stream path does;
                    // casting infinity/out-of-range directly can invent a hit.
                    // Round up: a minimum duration must actually elapse.
                    double count = rule.MinSeconds * sampleRateHz;
                    long limit = count >= long.MaxValue ? long.MaxValue : (long)Math.Ceiling(count);
                    int previous = i0;
                    for (int c = 0; c <= all.Count; c++)
                    {
                        int boundary = c < all.Count ? all[c].Index : i1;
                        if (boundary - previous >= limit)
                        {
                            int index = (int)Math.Min(previous + limit, i1);
                            Add(matches, index, sampleRateHz);
                        }
                        if (c < all.Count) previous = all[c].Index;
                    }
                    break;
                }
                case WaveformRuleKind.Runt:
                {
                    if (rule.Polarity == WaveformPolarity.Negative)
                    {
                        foreach (Crossing fall in Crossings(samples, i0, i1,
                            rule.HighLevel, rule.Hysteresis, false))
                        {
                            Crossing rise = NextCrossing(samples, i0, i1,
                                rule.HighLevel, rule.Hysteresis, fall.Index, true);
                            if (rise == null) break;
                            if (MinBelow(samples, fall.Index, rise.Index, rule.LowLevel))
                            {
                                Add(matches, fall.Index, sampleRateHz);
                            }
                        }
                    }
                    else
                    {
                        foreach (Crossing rise in Crossings(samples, i0, i1,
                            rule.LowLevel, rule.Hysteresis, true))
                        {
                            Crossing fall = NextCrossing(samples, i0, i1,
                                rule.LowLevel, rule.Hysteresis, rise.Index, false);
                            if (fall == null) break;
                            if (!Reaches(samples, rise.Index, fall.Index, rule.HighLevel))
                            {
                                Add(matches, rise.Index, sampleRateHz);
                            }
                        }
                    }
                    break;
                }
                case WaveformRuleKind.NthEdge:
                {
                    List<Crossing> directed = rule.BothEdges
                        ? AllCrossings(samples, i0, i1, rule.Level, rule.Hysteresis)
                        : Crossings(samples, i0, i1, rule.Level, rule.Hysteresis, rule.Rising);
                    if (directed.Count >= rule.NthEdge)
                    {
                        Add(matches, directed[rule.NthEdge - 1].Index, sampleRateHz);
                    }
                    break;
                }
                case WaveformRuleKind.RiseTime:
                {
                    // R170 (S1 completion): every RISING Low crossing
                    // anchors a measurement; the partner is the FIRST
                    // RISING High crossing at index >= the anchor —
                    // INCLUDING the anchor sample itself (a one-sample
                    // jump through both levels is the INSTANT rise —
                    // judged on its FRACTIONAL width since R127/A-17,
                    // the stream's own law). An anchor whose High
                    // crossing never arrives
                    // inside the gate is NOT judged (the gate-cut honesty).
                    List<Crossing> anchors = Crossings(samples, i0, i1,
                        rule.LowLevel, rule.Hysteresis, true);
                    for (int a = 0; a < anchors.Count; a++)
                    {
                        Crossing anchor = anchors[a];
                        int completion;
                        if (samples[anchor.Index] >= rule.HighLevel + rule.Hysteresis)
                        {
                            completion = anchor.Index;
                        }
                        else
                        {
                            Crossing high = NextCrossing(samples, i0, i1,
                                rule.HighLevel, rule.Hysteresis, anchor.Index, true);
                            if (high == null) break;
                            completion = high.Index;
                        }
                        // A second low crossing re-anchors the transition,
                        // matching the live state machine. The abandoned
                        // first attempt cannot borrow the later high edge.
                        if (a + 1 < anchors.Count && anchors[a + 1].Index <= completion) continue;
                        double rise = (CrossingPos(samples, i0, completion, rule.HighLevel, true)
                            - CrossingPos(samples, i0, anchor.Index, rule.LowLevel, true)) / sampleRateHz;
                        bool hit = rule.Mode == WaveformWidthMode.Inside
                            ? rise >= rule.MinSeconds && rise <= rule.MaxSeconds
                            : rise < rule.MinSeconds || rise > rule.MaxSeconds;
                        if (hit) Add(matches, anchor.Index, sampleRateHz);
                    }
                    break;
                }
                case WaveformRuleKind.FallTime:
                {
                    // The mirror: a FALLING High crossing anchors; the
                    // first FALLING Low crossing at index >= the anchor
                    // completes (the instant drop is width 0).
                    List<Crossing> anchors = Crossings(samples, i0, i1,
                        rule.HighLevel, rule.Hysteresis, false);
                    for (int a = 0; a < anchors.Count; a++)
                    {
                        Crossing anchor = anchors[a];
                        int completion;
                        if (samples[anchor.Index] <= rule.LowLevel - rule.Hysteresis)
                        {
                            completion = anchor.Index;
                        }
                        else
                        {
                            Crossing low = NextCrossing(samples, i0, i1,
                                rule.LowLevel, rule.Hysteresis, anchor.Index, false);
                            if (low == null) break;
                            completion = low.Index;
                        }
                        if (a + 1 < anchors.Count && anchors[a + 1].Index <= completion) continue;
                        double fall = (CrossingPos(samples, i0, completion, rule.LowLevel, false)
                            - CrossingPos(samples, i0, anchor.Index, rule.HighLevel, false)) / sampleRateHz;
                        bool hit = rule.Mode == WaveformWidthMode.Inside
                            ? fall >= rule.MinSeconds && fall <= rule.MaxSeconds
                            : fall < rule.MinSeconds || fall > rule.MaxSeconds;
                        if (hit) Add(matches, anchor.Index, sampleRateHz);
                    }
                    break;
                }
            }
            return matches;
        }

        // ---- the crossing state machine -----------------------------------

        private static List<Crossing> Crossings(double[] x, int i0, int i1,
            double level, double hysteresis, bool risingWanted)
        {
            var outList = new List<Crossing>();
            bool high = x[i0] >= level;
            for (int k = i0 + 1; k <= i1; k++)
            {
                if (!high && x[k] >= level + hysteresis)
                {
                    high = true;
                    if (risingWanted) outList.Add(new Crossing { Index = k, Rising = true });
                }
                else if (high && x[k] <= level - hysteresis)
                {
                    high = false;
                    if (!risingWanted) outList.Add(new Crossing { Index = k, Rising = false });
                }
            }
            return outList;
        }

        /// <summary>R127 (A-17): the FRACTIONAL position of the
        /// crossing whose first past-threshold sample is `index` —
        /// interpolated to the bare LEVEL between the last sample
        /// strictly on the start side (scanned back, the stream's
        /// tracker law) and `index`, span-scaled. Degenerate brackets
        /// (no start-side sample in the gate) return the index.</summary>
        private static double CrossingPos(double[] x, int i0, int index, double level, bool rising)
        {
            int p = index - 1;
            while (p > i0 && (rising ? x[p] >= level : x[p] <= level)) p--;
            if (p < i0 || (rising ? x[p] >= level : x[p] <= level)) return index;
            double pv = x[p];
            double s = x[index];
            double denom = rising ? s - pv : pv - s;
            if (denom <= 0) return index;
            double frac = rising ? (level - pv) / denom : (pv - level) / denom;
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            return p + frac * (index - p);
        }

        private static List<Crossing> AllCrossings(double[] x, int i0, int i1,
            double level, double hysteresis)
        {
            var outList = new List<Crossing>();
            bool high = x[i0] >= level;
            for (int k = i0 + 1; k <= i1; k++)
            {
                if (!high && x[k] >= level + hysteresis)
                {
                    high = true;
                    outList.Add(new Crossing { Index = k, Rising = true });
                }
                else if (high && x[k] <= level - hysteresis)
                {
                    high = false;
                    outList.Add(new Crossing { Index = k, Rising = false });
                }
            }
            return outList;
        }

        private static Crossing NextCrossing(double[] x, int i0, int i1, double level,
            double hysteresis, int afterIndex, bool risingWanted)
        {
            bool high = x[afterIndex] >= level;
            for (int k = afterIndex + 1; k <= i1; k++)
            {
                if (!high && x[k] >= level + hysteresis)
                {
                    high = true;
                    if (risingWanted) return new Crossing { Index = k, Rising = true };
                }
                else if (high && x[k] <= level - hysteresis)
                {
                    high = false;
                    if (!risingWanted) return new Crossing { Index = k, Rising = false };
                }
            }
            return null;
        }

        // ---- pulses ---------------------------------------------------------

        private sealed class Pulse
        {
            public int Start;
            public int End;
        }

        private static List<Pulse> Pulses(double[] x, int i0, int i1, double level,
            double hysteresis, WaveformPolarity polarity, bool eitherPolarity)
        {
            var pulses = new List<Pulse>();
            if (polarity == WaveformPolarity.Positive || eitherPolarity
                || polarity == WaveformPolarity.Either)
            {
                AppendPulses(pulses, x, i0, i1, level, hysteresis, true);
            }
            if (polarity == WaveformPolarity.Negative || eitherPolarity
                || polarity == WaveformPolarity.Either)
            {
                AppendPulses(pulses, x, i0, i1, level, hysteresis, false);
            }
            pulses.Sort(delegate(Pulse a, Pulse b)
            {
                return a.Start.CompareTo(b.Start);
            });
            return pulses;
        }

        private static void AppendPulses(List<Pulse> pulses, double[] x, int i0, int i1,
            double level, double hysteresis, bool positive)
        {
            List<Crossing> rising = Crossings(x, i0, i1, level, hysteresis, positive);
            for (int c = 0; c < rising.Count; c++)
            {
                Crossing opposite = NextCrossing(x, i0, i1, level, hysteresis,
                    rising[c].Index, !positive);
                if (opposite == null) break;   // cut by the gate: not judged
                pulses.Add(new Pulse { Start = rising[c].Index, End = opposite.Index });
            }
        }

        private static bool Reaches(double[] x, int from, int to, double threshold)
        {
            for (int k = from; k < to; k++)
            {
                if (x[k] >= threshold) return true;
            }
            return false;
        }

        private static bool MinBelow(double[] x, int from, int to, double threshold)
        {
            for (int k = from; k < to; k++)
            {
                if (x[k] <= threshold) return false;
            }
            return true;
        }

        private static void Add(List<WaveformMatch> matches, int index, double fs)
        {
            matches.Add(new WaveformMatch
            {
                SampleIndex = index,
                TimeSeconds = index / fs
            });
        }

        // ---- validation (plain language, never a silent misparse) -----------

        private static void Validate(double[] samples, double sampleRateHz,
            WaveformRule rule, int i0, int i1)
        {
            if (samples == null || samples.Length == 0)
            {
                throw new ArgumentException("the capture is empty.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0)
            {
                throw new ArgumentException("the sample rate must be > 0 (got "
                    + sampleRateHz.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            if (i0 < 0 || i1 >= samples.Length || i0 > i1)
            {
                throw new ArgumentOutOfRangeException("i0/i1",
                    "the gate must be 0 <= i0 <= i1 < length (got " + i0 + ".." + i1
                    + " of " + samples.Length + ").");
            }
            if (rule == null)
            {
                throw new ArgumentNullException("rule");
            }
            // No rule may carry edge/pulse/timeout state through unknown
            // observations. Refuse the whole gate rather than inventing
            // matches or silently dropping a part of the search.
            for (int i = i0; i <= i1; i++)
                if (double.IsNaN(samples[i]) || double.IsInfinity(samples[i]))
                    throw new ArgumentException("The search gate contains a non-finite sample at index " + i + ".");
            if (double.IsNaN(rule.Level) || double.IsInfinity(rule.Level))
            {
                throw new ArgumentException("the level must be a finite number.");
            }
            if (double.IsNaN(rule.Hysteresis) || double.IsInfinity(rule.Hysteresis)
                || rule.Hysteresis < 0)
            {
                throw new ArgumentException("the hysteresis must be >= 0 and finite.");
            }
            switch (rule.Kind)
            {
                case WaveformRuleKind.Width:
                    if (double.IsNaN(rule.MinSeconds) || double.IsNaN(rule.MaxSeconds)
                        || rule.MinSeconds < 0 || rule.MinSeconds > rule.MaxSeconds)
                    {
                        throw new ArgumentException("the width bounds must be "
                            + "0 <= min <= max (got "
                            + rule.MinSeconds.ToString("0.###",
                                System.Globalization.CultureInfo.InvariantCulture)
                            + " .. " + rule.MaxSeconds.ToString("0.###",
                                System.Globalization.CultureInfo.InvariantCulture) + ").");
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
                case WaveformRuleKind.Runt:
                    if (double.IsNaN(rule.LowLevel) || double.IsNaN(rule.HighLevel)
                        || !(rule.LowLevel < rule.HighLevel))
                    {
                        throw new ArgumentException("the runt thresholds must satisfy "
                            + "low < high.");
                    }
                    break;
                case WaveformRuleKind.RiseTime:
                case WaveformRuleKind.FallTime:
                    if (double.IsNaN(rule.LowLevel) || double.IsNaN(rule.HighLevel)
                        || !(rule.LowLevel < rule.HighLevel))
                    {
                        throw new ArgumentException("the rise/fall thresholds must satisfy "
                            + "low < high.");
                    }
                    if (double.IsNaN(rule.MinSeconds) || double.IsNaN(rule.MaxSeconds)
                        || rule.MinSeconds < 0 || rule.MinSeconds > rule.MaxSeconds)
                    {
                        throw new ArgumentException("the rise/fall bounds must be "
                            + "0 <= min <= max.");
                    }
                    break;
                case WaveformRuleKind.NthEdge:
                    if (rule.NthEdge < 1)
                    {
                        throw new ArgumentException("n must be >= 1 (got " + rule.NthEdge + ").");
                    }
                    break;
                case WaveformRuleKind.Edge:
                    break;
                default:
                    throw new ArgumentOutOfRangeException("rule", "unknown waveform rule kind.");
            }
        }
    }
}
