// =====================================================================
// ENF OcsFFT — Core / Signals / LogicAnalyzer.cs
// ---------------------------------------------------------------------------
// Stage 6.1: the LOGIC ANALYZER core — a finite digital capture plus the
// edge/transition layer that timing measurements and the protocol decoders
// are built on (phase 6). Semantics verified by the independent Python
// mirror (mirror61) BEFORE this file was written:
//
//   * a capture is words[sample] (uint, bit k = lane k level) + fs;
//   * an EDGE at index i = the FIRST SAMPLE of the NEW level (the same
//     rule the digital lane triggers use — "lane D1 rising fires at 2"),
//     i.e. level[i] != level[i-1]; the capture's first sample is never
//     an edge;
//   * pulse widths only between OPPOSITE, COMPLETE edge pairs (the first
//     level before the first edge and any trailing incomplete pulse are
//     not invented);
//   * frequency = (risingCount - 1) / (lastRising - firstRising) / fs —
//     measured between rising edges, 0.0 when fewer than two;
//   * snap-to-edge: the NEAREST edge, ties resolved to the EARLIER edge
//     (deterministic), -1 when the lane has no edges.
// =====================================================================

using System;
using System.Runtime.CompilerServices;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A finite digital capture: one uint per sample, bit k = lane k.</summary>
    public sealed class LogicCapture
    {
        /// <summary>Maximum lanes (the channel catalogue's digital lines — 16, the bench standard).</summary>
        public const int MaxLanes = ChannelCatalog.DigitalInputCount;

        /// <summary>Bus words, one per sample step.</summary>
        public readonly uint[] Words;
        /// <summary>Sample rate in Hz.</summary>
        public readonly double SampleRateHz;
        /// <summary>Active lane count (bit 0..LaneCount-1).</summary>
        public readonly int LaneCount;
        /// <summary>R179: when > 0, Words consists of concatenated hardware DMA
        /// bursts of length SegmentLength (separated by readout dead time).
        /// Seam indices (where (sample + SegmentOffset) % SegmentLength == 0)
        /// are never treated as genuine intra-burst hardware transitions.</summary>
        public int SegmentLength;
        /// <summary>R179: sample phase offset of Words[0] modulo SegmentLength
        /// when a rotating ring dropped older samples.</summary>
        public int SegmentOffset;
        /// <summary>R182: exact relative burst-start seam indices in [1 .. SampleCount - 1]
        /// recorded by LiveRecord across fixed or variable-length hardware bursts.
        /// When non-null, takes precedence over uniform SegmentLength / SegmentOffset.</summary>
        public int[] SegmentStarts;
        /// <summary>R647 (B05): how many samples are MISSING before each
        /// seam, one entry per entry of the seam array the exporters
        /// build — LogicGap.Unknown (-1) where nobody counted, which is
        /// the default for every capture. A list whose length does not
        /// match the seam count is ignored outright: a silent
        /// misalignment would re-time every sample after it. 64-bit,
        /// because a dead time is a sample count and a sample count on a
        /// long record is not an int.</summary>
        public long[] SegmentGapSamples;
        /// <summary>R647 (B05): the acquisition index of Words[0]. Zero —
        /// the default — means this record starts where the acquisition
        /// started. A live record frozen after the ring wrapped starts
        /// later than that, and the ring counted exactly how much
        /// later.</summary>
        public long StartSampleIndex;
        /// <summary>Optional elapsed origin. Null preserves the older
        /// StartSampleIndex contract; -1 explicitly means a previous gap had
        /// unknown duration, so exports must use retained time instead.</summary>
        public long? ElapsedStartSampleIndex;
        public long AxisStartSampleIndex
        {
            get { return ElapsedStartSampleIndex ?? StartSampleIndex; }
        }

        public LogicCapture(uint[] words, double sampleRateHz, int laneCount)
        {
            if (words == null || words.Length == 0)
            {
                throw new ArgumentException("A logic capture needs at least one sample.");
            }
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (laneCount < 1 || laneCount > MaxLanes)
            {
                throw new ArgumentOutOfRangeException("laneCount", "Lane count must be 1.." + MaxLanes + ".");
            }
            Words = words;
            SampleRateHz = sampleRateHz;
            LaneCount = laneCount;
        }

        /// <summary>Number of samples.</summary>
        public int SampleCount { get { return Words.Length; } }

        /// <summary>Time on the same axis as CSV/VCD: acquisition time only
        /// when all intervening gaps are known; otherwise retained time.</summary>
        public double SampleIndexToTimeSeconds(long sample)
        {
            if (sample < 0 || sample >= SampleCount) throw new ArgumentOutOfRangeException("sample");
            int[] seams = LogicFilter.BuildSeamIndexArray(
                SampleCount, SegmentLength, SegmentOffset, SegmentStarts);
            long[] gaps = LogicGap.Aligned(seams, SegmentGapSamples) ? SegmentGapSamples : null;
            return LogicGap.AxisIndex(AxisStartSampleIndex, (int)sample, seams, gaps) / SampleRateHz;
        }

        /// <summary>Level (0/1) of a lane at a sample.
        ///
        /// R702 (LA storage audit M7): the CHECKS ARE UNCHANGED -- same
        /// conditions, same order, same exception types and parameter
        /// names. Only the construction of the two exceptions has moved
        /// out of line, which is the BCL's own ThrowHelper pattern.
        ///
        /// The reason is the inliner's size budget, and it is worth
        /// stating because the audit proposed something else. M7 asks for
        /// the opposite fix: hoist `uint[] w` and `uint laneBit` into
        /// every validated decoder loop and index the array directly,
        /// across sixty-eight call sites in eight decoders. Measured here
        /// in C over a UART-shaped scan, the whole prize is the difference
        /// between a CALLED accessor and an INLINED one:
        ///
        ///     5 000 000 samples   call 12.40 ms   inlined 3.62 ms
        ///                         direct read 3.66 ms
        ///     -> call/direct 3.39x,  inlined/direct 0.99x
        ///
        /// If the accessor is inlined, reading the array by hand is worth
        /// nothing at all -- the two forms compile to the same work. So
        /// the entire benefit M7 is after is obtained by making this
        /// method reliably inlineable, and that helps all NINETY-SIX call
        /// sites in the solution rather than the sixty-eight the audit
        /// listed, without rewriting a single bounds-sensitive decode loop
        /// or changing which exception an out-of-range index raises.
        ///
        /// Two `throw new ArgumentOutOfRangeException(...)` statements,
        /// with their string literals, are most of this method's IL. Those
        /// are cold paths that only make the body look expensive to the
        /// inliner, so they are built by non-inlined factories and thrown
        /// from here, where the control flow stays obvious.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Level(int lane, int sample)
        {
            if (lane < 0 || lane >= LaneCount) throw LaneOutOfRange();
            if (sample < 0 || sample >= Words.Length) throw SampleOutOfRange();
            return (int)((Words[sample] >> lane) & 1u);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArgumentOutOfRangeException LaneOutOfRange()
        {
            return new ArgumentOutOfRangeException("lane");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ArgumentOutOfRangeException SampleOutOfRange()
        {
            return new ArgumentOutOfRangeException("sample");
        }
    }

    /// <summary>The transition list of one lane (indices into the capture).</summary>
    public sealed class EdgeList
    {
        /// <summary>Sample index of each edge (the first sample of the new level).</summary>
        public readonly long[] Indices;
        /// <summary>true = rising, per edge.</summary>
        public readonly bool[] Rising;
        public EdgeList(long[] indices, bool[] rising)
        {
            Indices = indices;
            Rising = rising;
        }
        /// <summary>Edge count.</summary>
        public int Count { get { return Indices.Length; } }
    }

    /// <summary>Per-lane timing statistics (null = not measurable, never invented).</summary>
    public sealed class LaneStats
    {
        public int EdgeCount;
        public int RisingCount;
        public int FallingCount;
        /// <summary>High samples / total samples over the whole capture.</summary>
        public double HighFraction;
        /// <summary>Measured between the first and last RISING edge; 0.0 when fewer than two.</summary>
        public double FrequencyHz;
        /// <summary>Shortest COMPLETE high pulse in samples; null when none.</summary>
        public int? MinHighSamples;
        public int? MaxHighSamples;
        /// <summary>Shortest COMPLETE low pulse in samples; null when none.</summary>
        public int? MinLowSamples;
        public int? MaxLowSamples;
        /// <summary>Shortest rising-to-rising period in samples; null when none.</summary>
        public int? MinPeriodSamples;
        public int? MaxPeriodSamples;
        /// <summary>First edge sample, -1 when the lane never toggles.</summary>
        public long FirstEdgeSample;
        /// <summary>Last edge sample, -1 when the lane never toggles.</summary>
        public long LastEdgeSample;
    }

    public static class LogicAnalyzer
    {
        /// <summary>
        /// The transition list of a lane: index i is an edge when
        /// level[i] != level[i-1] (the first sample is never an edge).
        /// </summary>
        public static EdgeList Edges(LogicCapture capture, int lane)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (lane < 0 || lane >= capture.LaneCount) throw new ArgumentOutOfRangeException("lane");
            uint[] words = capture.Words;
            uint mask = 1u << lane;
            int[] seams = LogicFilter.BuildSeamIndexArray(
                words.Length, capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            // R688 (LA audit C1 / M5): count first, then fill exact arrays.
            //
            // This used to grow a List<long> and a List<bool> from their
            // default capacity of four and then call ToArray() on both. A
            // lane carrying 4.5 million edges -- the audit's dense 5 M case
            // -- therefore walked the doubling ladder about twenty times,
            // allocating roughly twice the final size along the way, and
            // then allocated the final size AGAIN for the copy. Every one
            // of those blocks is past the 85 000-byte large-object
            // threshold, so the garbage is LOH garbage, on the UI thread,
            // inside a synchronous publish.
            //
            // Counting first costs one extra read of the same array, which
            // is already hot in cache from the pass before it, and turns
            // roughly 3x the bytes allocated and 2x left as garbage into
            // exactly one allocation per array, correctly sized.
            //
            // The two loops below are deliberately the same shape, seam
            // handling included: if they ever disagree the second would
            // overrun or underfill, so they are written to be compared by
            // eye rather than trusted.
            int count = 0;
            {
                int seamScan = 0;
                bool scanPrev = (words[0] & mask) != 0u;
                for (int i = 1; i < words.Length; i++)
                {
                    bool level = (words[i] & mask) != 0u;
                    if (seamScan < seams.Length && i == seams[seamScan])
                    {
                        seamScan++;
                        scanPrev = level;
                        continue;
                    }
                    if (level != scanPrev)
                    {
                        count++;
                        scanPrev = level;
                    }
                }
            }

            var indexArray = new long[count];
            var risingArray = new bool[count];
            int at = 0;
            int seamCursor = 0;
            bool prev = (words[0] & mask) != 0u;
            for (int i = 1; i < words.Length; i++)
            {
                bool level = (words[i] & mask) != 0u;
                if (seamCursor < seams.Length && i == seams[seamCursor])
                {
                    seamCursor++;
                    prev = level;
                    continue;
                }
                if (level != prev)
                {
                    indexArray[at] = i;
                    risingArray[at] = level;
                    at++;
                    prev = level;
                }
            }
            return new EdgeList(indexArray, risingArray);
        }

        /// <summary>Per-lane statistics (see LaneStats; nulls = not measurable).</summary>
        public static LaneStats Statistics(LogicCapture capture, int lane)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (lane < 0 || lane >= capture.LaneCount) throw new ArgumentOutOfRangeException("lane");
            int[] seams = LogicFilter.BuildSeamIndexArray(
                capture.Words.Length, capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            if (seams.Length > 0)
            {
                return StatisticsSegmented(capture, lane, seams);
            }

            EdgeList edges = Edges(capture, lane);
            int risingCount = 0;
            foreach (bool r in edges.Rising) { if (r) risingCount++; }
            var stats = new LaneStats
            {
                EdgeCount = edges.Count,
                RisingCount = risingCount,
                FallingCount = edges.Count - risingCount,
                FirstEdgeSample = edges.Count > 0 ? edges.Indices[0] : -1,
                LastEdgeSample = edges.Count > 0 ? edges.Indices[edges.Count - 1] : -1
            };

            uint[] words = capture.Words;
            uint mask = 1u << lane;
            long highs = 0;
            for (int i = 0; i < words.Length; i++)
            {
                if ((words[i] & mask) != 0u) highs++;
            }
            stats.HighFraction = (double)highs / words.Length;

            // Complete opposite-edge pulse widths + rising-to-rising periods.
            int? minHigh = null, maxHigh = null, minLow = null, maxLow = null;
            for (int e = 0; e + 1 < edges.Count; e++)
            {
                long width = edges.Indices[e + 1] - edges.Indices[e];
                if (edges.Rising[e])   // rising -> falling = high pulse
                {
                    if (minHigh == null || width < minHigh.Value) minHigh = (int)width;
                    if (maxHigh == null || width > maxHigh.Value) maxHigh = (int)width;
                }
                else                   // falling -> rising = low pulse
                {
                    if (minLow == null || width < minLow.Value) minLow = (int)width;
                    if (maxLow == null || width > maxLow.Value) maxLow = (int)width;
                }
            }
            stats.MinHighSamples = minHigh;
            stats.MaxHighSamples = maxHigh;
            stats.MinLowSamples = minLow;
            stats.MaxLowSamples = maxLow;

            long firstRising = -1, lastRising = -1;
            int? minPeriod = null, maxPeriod = null;
            for (int e = 0; e < edges.Count; e++)
            {
                if (!edges.Rising[e]) continue;
                if (firstRising < 0) firstRising = edges.Indices[e];
                if (lastRising >= 0)
                {
                    long period = edges.Indices[e] - lastRising;
                    if (minPeriod == null || period < minPeriod.Value) minPeriod = (int)period;
                    if (maxPeriod == null || period > maxPeriod.Value) maxPeriod = (int)period;
                }
                lastRising = edges.Indices[e];
            }
            stats.MinPeriodSamples = minPeriod;
            stats.MaxPeriodSamples = maxPeriod;
            stats.FrequencyHz = risingCount >= 2 && lastRising > firstRising
                ? (risingCount - 1) / ((double)(lastRising - firstRising) / capture.SampleRateHz)
                : 0.0;
            return stats;
        }

        private static LaneStats StatisticsSegmented(LogicCapture capture, int lane, int[] seams)
        {
            uint[] words = capture.Words;
            int n = words.Length;
            uint mask = 1u << lane;

            long highs = 0;
            int totalEdges = 0;
            int totalRising = 0;
            long firstEdge = -1;
            long lastEdge = -1;
            int? minHigh = null;
            int? maxHigh = null;
            int? minLow = null;
            int? maxLow = null;
            int? minPeriod = null;
            int? maxPeriod = null;
            long totalSpanSamples = 0;
            long totalSpanPeriods = 0;

            int segStart = 0;
            for (int sIdx = 0; sIdx <= seams.Length; sIdx++)
            {
                int segEnd = sIdx < seams.Length ? seams[sIdx] : n;
                if (segEnd > segStart)
                {
                    var segEdges = new System.Collections.Generic.List<int>();
                    var segRise = new System.Collections.Generic.List<bool>();
                    bool prev = (words[segStart] & mask) != 0u;
                    if (prev) highs++;
                    for (int i = segStart + 1; i < segEnd; i++)
                    {
                        bool level = (words[i] & mask) != 0u;
                        if (level) highs++;
                        if (level != prev)
                        {
                            segEdges.Add(i);
                            segRise.Add(level);
                            prev = level;
                        }
                    }

                    if (segEdges.Count > 0)
                    {
                        if (firstEdge < 0) firstEdge = segEdges[0];
                        lastEdge = segEdges[segEdges.Count - 1];
                        totalEdges += segEdges.Count;

                        for (int e = 0; e + 1 < segEdges.Count; e++)
                        {
                            int width = segEdges[e + 1] - segEdges[e];
                            if (segRise[e])
                            {
                                if (minHigh == null || width < minHigh.Value) minHigh = width;
                                if (maxHigh == null || width > maxHigh.Value) maxHigh = width;
                            }
                            else
                            {
                                if (minLow == null || width < minLow.Value) minLow = width;
                                if (maxLow == null || width > maxLow.Value) maxLow = width;
                            }
                        }

                        int segRisingCount = 0;
                        int firstSegRise = -1;
                        int lastSegRise = -1;
                        for (int e = 0; e < segEdges.Count; e++)
                        {
                            if (!segRise[e]) continue;
                            segRisingCount++;
                            if (firstSegRise < 0) firstSegRise = segEdges[e];
                            if (lastSegRise >= 0)
                            {
                                int p = segEdges[e] - lastSegRise;
                                if (minPeriod == null || p < minPeriod.Value) minPeriod = p;
                                if (maxPeriod == null || p > maxPeriod.Value) maxPeriod = p;
                            }
                            lastSegRise = segEdges[e];
                        }
                        totalRising += segRisingCount;
                        if (segRisingCount >= 2 && lastSegRise > firstSegRise)
                        {
                            totalSpanSamples += (lastSegRise - firstSegRise);
                            totalSpanPeriods += (segRisingCount - 1);
                        }
                    }
                }
                segStart = segEnd;
            }

            return new LaneStats
            {
                EdgeCount = totalEdges,
                RisingCount = totalRising,
                FallingCount = totalEdges - totalRising,
                HighFraction = (double)highs / n,
                MinHighSamples = minHigh,
                MaxHighSamples = maxHigh,
                MinLowSamples = minLow,
                MaxLowSamples = maxLow,
                MinPeriodSamples = minPeriod,
                MaxPeriodSamples = maxPeriod,
                FirstEdgeSample = firstEdge,
                LastEdgeSample = lastEdge,
                FrequencyHz = totalSpanPeriods > 0 && totalSpanSamples > 0
                    ? totalSpanPeriods / ((double)totalSpanSamples / capture.SampleRateHz)
                    : 0.0
            };
        }

        /// <summary>
        /// The edge NEAREST to a sample (ties resolve to the EARLIER edge);
        /// -1 when the lane has no edges.
        /// </summary>
        public static long SnapToEdge(EdgeList edges, long sample)
        {
            if (edges == null) throw new ArgumentNullException("edges");
            if (edges.Count == 0) return -1;
            // R106 (S17b3-02, his V2 audit): Indices is SORTED (the walk
            // appends in sample order) — the old linear scan was O(E) per
            // marker move. THE BINARY LAW: find the first edge at or above
            // the sample and compare the two neighbours. THE TIE LAW: an
            // equidistant pair keeps the SMALLER index (the old strict-<
            // first-wins), the ends clamp to the first/last edge.
            long[] indices = edges.Indices;
            int lo = 0, hi = indices.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (indices[mid] < sample) lo = mid + 1; else hi = mid;
            }
            if (lo <= 0) return indices[0];
            if (lo >= indices.Length) return indices[indices.Length - 1];
            long below = indices[lo - 1];
            long above = indices[lo];
            return (sample - below) <= (above - sample) ? below : above;
        }

        /// <summary>|b - a| in seconds.</summary>
        public static double SecondsBetween(LogicCapture capture, long a, long b)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            return Math.Abs(b - a) / capture.SampleRateHz;
        }

        /// <summary>R669 (A-PC-02): the elapsed time between two retained
        /// samples ACROSS the record's measured seams.
        ///
        /// SecondsBetween above answers a different question than the one
        /// the marker readout was asking. It returns the time that was
        /// RECORDED between a and b. Across a seam the two differ by the
        /// whole hole: a burst record that dropped 3 s between two
        /// captures still holds those two captures back to back, so the
        /// subtraction says the edges are microseconds apart while they
        /// happened seconds apart. The exporters have known this since
        /// R667 — LogicGap.ElapsedIndex walks the seams and both CSV and
        /// VCD stamp with it — and the screen did not, so the same pair
        /// of edges had two different answers in the same product, and
        /// the one the operator saw first was the wrong one.
        ///
        /// Returns NaN when a seam between the two samples was NEVER
        /// MEASURED. That is the honest answer and the reason this is a
        /// separate method: an unmeasured hole makes the true interval
        /// unknowable, and the recorded interval is a LOWER BOUND, not a
        /// measurement. A caller that wants the bound can still ask
        /// SecondsBetween for it, by name.</summary>
        public static double ElapsedSecondsBetween(LogicCapture capture, long a, long b,
            int[] seams, long[] gaps)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (b < a) { long t = a; a = b; b = t; }
            long span = b - a;
            if (seams != null && seams.Length > 0)
            {
                // F-34: the gap information is required only when a seam
                // actually falls inside (a, b]. When none does, an unknown
                // holes array says nothing about this interval and must not
                // poison an otherwise exact subtraction.
                bool anyInRange = false;
                for (int i = 0; i < seams.Length; i++)
                    if (seams[i] > a && seams[i] <= b) { anyInRange = true; break; }
                if (anyInRange)
                {
                    if (gaps == null || gaps.Length != seams.Length
                        || !Enf.OcsFFT.Core.Capture.LogicGap.Aligned(seams, gaps))
                        return double.NaN;
                    for (int i = 0; i < seams.Length; i++)
                    {
                        if (seams[i] <= a || seams[i] > b) continue;   // the hole is outside (a, b]
                        if (!Enf.OcsFFT.Core.Capture.LogicGap.IsKnown(gaps[i])) return double.NaN;
                        span += gaps[i];
                    }
                }
            }
            return span / capture.SampleRateHz;
        }
    }
}
