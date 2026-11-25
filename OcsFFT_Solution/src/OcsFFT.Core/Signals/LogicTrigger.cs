// =====================================================================
// ENF OcsFFT — Core / Signals / LogicTrigger.cs
// ---------------------------------------------------------------------------
// Stage 6.5: the PATTERN TRIGGER — the last core item of phase 6. A
// trigger condition is one qualifier per lane:
//
//   X  ignore (don't care)      0  low level
//   1  high level               ↑  rising edge (0 -> 1)
//   ↓  falling edge (1 -> 0)
//
// A sample MATCHES when every qualified lane holds at that same sample.
// Level qualifiers may match at the search start (sample 0 included);
// EDGE qualifiers need a predecessor — the capture's first sample is
// never an edge, the same rule as the edge lists (6.1).
//
// Find returns the FIRST matching sample index, or -1 when the pattern
// never holds — nothing is invented. An all-X pattern is a config error
// (a trigger needs a condition) and throws ArgumentException.
//
// All semantics were verified by the Python mirror (mirror65) BEFORE
// this file existed.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One lane's trigger qualifier.</summary>
    public enum LogicQualifier
    {
        /// <summary>Don't care (X).</summary>
        Ignore = 0,
        /// <summary>Low level (0).</summary>
        Low = 1,
        /// <summary>High level (1).</summary>
        High = 2,
        /// <summary>Rising edge (0 -> 1).</summary>
        Rising = 3,
        /// <summary>Falling edge (1 -> 0).</summary>
        Falling = 4,
        /// <summary>R189: Either edge (0 -> 1 or 1 -> 0).</summary>
        Either = 5
    }

    /// <summary>A trigger pattern: one optional qualifier per lane.</summary>
    public sealed class LogicPattern
    {
        private readonly LogicQualifier[] _lanes = new LogicQualifier[LogicCapture.MaxLanes];

        /// <summary>Qualify a lane (0..15). Setting overwrites; Ignore clears.</summary>
        public void SetLane(int lane, LogicQualifier qualifier)
        {
            if (lane < 0 || lane >= LogicCapture.MaxLanes)
            {
                throw new ArgumentOutOfRangeException("lane", "Lane must be 0.." + (LogicCapture.MaxLanes - 1) + ".");
            }
            if (qualifier < LogicQualifier.Ignore || qualifier > LogicQualifier.Either)
                throw new ArgumentOutOfRangeException("qualifier", "Unknown logic trigger qualifier.");
            _lanes[lane] = qualifier;
        }

        /// <summary>The lane's qualifier (Ignore when never set).</summary>
        public LogicQualifier QualifierOf(int lane)
        {
            if (lane < 0 || lane >= LogicCapture.MaxLanes)
            {
                throw new ArgumentOutOfRangeException("lane", "Lane must be 0.." + (LogicCapture.MaxLanes - 1) + ".");
            }
            return _lanes[lane];
        }

        /// <summary>True when no lane is qualified (all X).</summary>
        public bool IsEmpty
        {
            get
            {
                for (int i = 0; i < _lanes.Length; i++)
                {
                    if (_lanes[i] != LogicQualifier.Ignore) return false;
                }
                return true;
            }
        }

        /// <summary>True when any qualified lane wants an edge.</summary>
        public bool HasEdgeQualifier
        {
            get
            {
                for (int i = 0; i < _lanes.Length; i++)
                {
                    if (_lanes[i] == LogicQualifier.Rising
                        || _lanes[i] == LogicQualifier.Falling
                        || _lanes[i] == LogicQualifier.Either)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        internal LogicQualifier[] Lanes
        {
            get { return _lanes; }
        }
    }

    /// <summary>The pattern trigger search.</summary>
    public static class LogicTrigger
    {
        /// <summary>
        /// The first sample at or after <paramref name="from"/> where the
        /// whole pattern holds; -1 when it never holds. Level-only patterns
        /// may match at the search start (sample 0 included); edge
        /// qualifiers need a predecessor, so they start one sample later.
        /// </summary>
        public static int Find(LogicCapture capture, LogicPattern pattern, int from)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (pattern == null) throw new ArgumentNullException("pattern");
            if (pattern.IsEmpty)
            {
                throw new ArgumentException("A trigger pattern needs at least one lane qualified (not all X).");
            }
            if (from < 0) throw new ArgumentOutOfRangeException("from");

            int n = capture.SampleCount;
            LogicQualifier[] lanes = pattern.Lanes;
            // Honesty: a qualifier on a lane the capture does not carry is
            // a CONFIG error, never silently ignored.
            for (int lane = capture.LaneCount; lane < lanes.Length; lane++)
            {
                if (lanes[lane] != LogicQualifier.Ignore)
                {
                    throw new ArgumentOutOfRangeException("pattern",
                        "The pattern qualifies lane " + lane + " but the capture carries only "
                        + capture.LaneCount + " lanes.");
                }
            }
            if (from >= n) return -1;
            int start = pattern.HasEdgeQualifier && from == 0 ? 1 : from;

            // R106 (S17b3-02, his V2 audit): the old walk called
            // capture.Level PER SAMPLE PER LANE (two range/index checks
            // each; N x lanes calls at the 50M x 16 scale). THE MASK LAW:
            // the qualifiers fold into four bitmasks ONCE — one word read
            // per sample: high -> (w & mustOne) == mustOne; low ->
            // (w & mustZero) == 0; rising -> (~prev & w & rise) == rise;
            // falling -> (prev & ~w & fall) == fall. First-match
            // semantics identical (the mirror's 2000-case equivalence).
            uint mustOne = 0, mustZero = 0, riseMask = 0, fallMask = 0;
            uint eitherMask = 0;
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                LogicQualifier q = lanes[lane];
                uint bit = 1u << lane;
                if (q == LogicQualifier.Low) mustZero |= bit;
                else if (q == LogicQualifier.High) mustOne |= bit;
                else if (q == LogicQualifier.Rising) riseMask |= bit;
                else if (q == LogicQualifier.Falling) fallMask |= bit;
                else if (q == LogicQualifier.Either) eitherMask |= bit;
            }
            uint[] words = capture.Words;
            bool needsEdge = (riseMask | fallMask | eitherMask) != 0u;
            int[] seams = needsEdge ? LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts) : null;
            int seamIndex = needsEdge ? Array.BinarySearch(seams, start) : 0;
            if (needsEdge && seamIndex < 0) seamIndex = ~seamIndex;
            uint prev = start > 0 ? words[start - 1] : 0;
            for (int s = start; s < n; s++)
            {
                uint w = words[s];
                if (needsEdge && seamIndex < seams.Length && seams[seamIndex] == s)
                {
                    // Samples on opposite sides of a gap do not establish
                    // an edge. The first new sample may still seed the next.
                    seamIndex++;
                    prev = w;
                    continue;
                }
                if ((w & mustOne) == mustOne
                    && (w & mustZero) == 0
                    && (~prev & w & riseMask) == riseMask
                    && (prev & ~w & fallMask) == fallMask
                    && ((prev ^ w) & eitherMask) == eitherMask)
                {
                    return s;
                }
                prev = w;
            }
            return -1;
        }

        /// <summary>R189: find the LAST matching sample across the whole capture.</summary>
        public static int FindLast(LogicCapture capture, LogicPattern pattern)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            return FindLast(capture, pattern, 0, capture.SampleCount - 1);
        }

        /// <summary>R189: find the LAST matching sample at or below <paramref name="maxIndex"/>.</summary>
        public static int FindLast(LogicCapture capture, LogicPattern pattern, int maxIndex)
        {
            return FindLast(capture, pattern, 0, maxIndex);
        }

        /// <summary>R189: find the LAST matching sample at or below <paramref name="maxIndex"/>
        /// (with at least <paramref name="minIndex"/> pre-samples before it) so oscilloscope-style
        /// Live Triggered mode ("Align on T") locks cleanly onto the freshest trigger event.</summary>
        public static int FindLast(LogicCapture capture, LogicPattern pattern, int minIndex, int maxIndex)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (pattern == null) throw new ArgumentNullException("pattern");
            if (pattern.IsEmpty) return -1;
            uint mustOne, mustZero, riseMask, fallMask, eitherMask;
            CompileMasks(pattern, capture.LaneCount,
                out mustOne, out mustZero, out riseMask, out fallMask, out eitherMask);
            int n = capture.SampleCount;
            int lo = Math.Max(0, minIndex);
            if (pattern.HasEdgeQualifier && lo == 0) lo = 1;
            int hi = Math.Min(n - 1, maxIndex);
            if (hi < lo) return -1;
            uint[] words = capture.Words;
            bool needsEdge = (riseMask | fallMask | eitherMask) != 0u;
            int[] seams = needsEdge ? LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts) : null;
            int seamIndex = needsEdge ? Array.BinarySearch(seams, hi) : -1;
            if (needsEdge && seamIndex < 0) seamIndex = ~seamIndex - 1;
            for (int s = hi; s >= lo; s--)
            {
                if (needsEdge && seamIndex >= 0 && seams[seamIndex] == s)
                {
                    seamIndex--;
                    continue; // no predecessor is observed across this gap
                }
                uint w = words[s];
                uint prev = s > 0 ? words[s - 1] : w;
                if (MatchesCompiled(prev, w, s > 0, mustOne, mustZero, riseMask, fallMask, eitherMask))
                {
                    return s;
                }
            }
            return -1;
        }

        /// <summary>R189: compile a pattern into 5 bitmasks once for zero-allocation streaming trigger scans.</summary>
        public static void CompileMasks(LogicPattern pattern, int laneCount,
            out uint mustOne, out uint mustZero, out uint riseMask, out uint fallMask, out uint eitherMask)
        {
            mustOne = 0;
            mustZero = 0;
            riseMask = 0;
            fallMask = 0;
            eitherMask = 0;
            if (pattern == null) return;
            if (laneCount < 1 || laneCount > LogicCapture.MaxLanes)
                throw new ArgumentOutOfRangeException("laneCount");
            LogicQualifier[] lanes = pattern.Lanes;
            for (int lane = laneCount; lane < lanes.Length; lane++)
                if (lanes[lane] != LogicQualifier.Ignore)
                    throw new ArgumentOutOfRangeException("pattern",
                        "Trigger qualifies lane " + lane + " outside the captured lane count " + laneCount + ".");
            int cap = laneCount;
            for (int lane = 0; lane < cap; lane++)
            {
                LogicQualifier q = lanes[lane];
                uint bit = 1u << lane;
                if (q == LogicQualifier.Low) mustZero |= bit;
                else if (q == LogicQualifier.High) mustOne |= bit;
                else if (q == LogicQualifier.Rising) riseMask |= bit;
                else if (q == LogicQualifier.Falling) fallMask |= bit;
                else if (q == LogicQualifier.Either) eitherMask |= bit;
            }
        }

        /// <summary>R189: O(1) single-sample match against precompiled trigger bitmasks.</summary>
        public static bool MatchesCompiled(uint prev, uint cur, bool hasPrev,
            uint mustOne, uint mustZero, uint riseMask, uint fallMask, uint eitherMask)
        {
            if ((riseMask != 0u || fallMask != 0u || eitherMask != 0u) && !hasPrev)
            {
                return false;
            }
            return (cur & mustOne) == mustOne
                && (cur & mustZero) == 0u
                && (~prev & cur & riseMask) == riseMask
                && (prev & ~cur & fallMask) == fallMask
                && ((prev ^ cur) & eitherMask) == eitherMask;
        }
    }
}
