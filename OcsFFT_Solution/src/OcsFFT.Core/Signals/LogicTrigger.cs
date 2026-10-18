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
        Falling = 4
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
        internal bool HasEdgeQualifier
        {
            get
            {
                for (int i = 0; i < _lanes.Length; i++)
                {
                    if (_lanes[i] == LogicQualifier.Rising || _lanes[i] == LogicQualifier.Falling)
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
            if (from >= n) return -1;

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
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                LogicQualifier q = lanes[lane];
                uint bit = 1u << lane;
                if (q == LogicQualifier.Low) mustZero |= bit;
                else if (q == LogicQualifier.High) mustOne |= bit;
                else if (q == LogicQualifier.Rising) riseMask |= bit;
                else if (q == LogicQualifier.Falling) fallMask |= bit;
            }
            uint[] words = capture.Words;
            uint prev = start > 0 ? words[start - 1] : 0;
            for (int s = start; s < n; s++)
            {
                uint w = words[s];
                if ((w & mustOne) == mustOne
                    && (w & mustZero) == 0
                    && (~prev & w & riseMask) == riseMask
                    && (prev & ~w & fallMask) == fallMask)
                {
                    return s;
                }
                prev = w;
            }
            return -1;
        }
    }
}
