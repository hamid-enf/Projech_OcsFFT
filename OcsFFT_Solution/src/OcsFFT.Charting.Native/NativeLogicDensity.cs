// Pure, bounded LA overview. It is NOT a digital trace or measurement source.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>One index interval [First, After). Transitions count only
    /// within acquired segments; breaks are tracked separately, including
    /// breaks at the boundary between two bins. A bin with changes must be
    /// drawn as AMBIGUOUS density, never as an interpolated digital step.</summary>
    public sealed class NativeLogicDensityBin
    {
        private readonly int[] _edges;
        internal NativeLogicDensityBin(int first, int after, uint firstLevel, uint lastLevel,
            int seams, int[] edges)
        { First = first; After = after; FirstLevel = firstLevel; LastLevel = lastLevel;
          SeamCount = seams; _edges = edges; }
        public int First { get; private set; }
        public int After { get; private set; }
        public uint FirstLevel { get; private set; }
        public uint LastLevel { get; private set; }
        public int SeamCount { get; private set; }
        public int EdgesForLane(int lane) { return _edges[lane]; }
        public bool Ambiguous { get
        {
            if (SeamCount != 0) return true;
            foreach (int edges in _edges) if (edges != 0) return true;
            return false;
        } }
    }

    public sealed class NativeLogicDensity
    {
        private readonly NativeLogicDensityBin[] _bins;
        internal NativeLogicDensity(NativeLogicDensityBin[] bins, int first, int after, uint mask, int laneCount)
        { _bins = bins; First = first; After = after; LaneMask = mask; LaneCount = laneCount; }
        public int LaneCount { get; private set; }
        public int First { get; private set; }
        public int After { get; private set; }
        public uint LaneMask { get; private set; }
        public int BinCount { get { return _bins.Length; } }
        public NativeLogicDensityBin BinAt(int index) { return _bins[index]; }
    }

    public static class NativeLogicDensityProjection
    {
        public const int MaxBins = 2048;

        /// <summary>Merge adjacent source bins into no more than one bin per
        /// display column. Sum every lane transition and every seam BEFORE
        /// drawing; subpixel rectangles painted in source order can cover
        /// earlier seam/edge evidence with a later constant-level colour.
        /// Never call the result an exact edge timeline.</summary>
        public static NativeLogicDensity CollapseForDisplay(NativeLogicDensity source, int columns)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (columns < 1) throw new ArgumentOutOfRangeException("columns");
            int count = Math.Min(columns, source.BinCount);
            if (count == source.BinCount) return source;
            var result = new NativeLogicDensityBin[count];
            for (int c = 0; c < count; c++)
            {
                int firstBin = (int)((long)c * source.BinCount / count);
                int afterBin = (int)((long)(c + 1) * source.BinCount / count);
                int seams = 0;
                var edges = new int[source.LaneCount];
                for (int b = firstBin; b < afterBin; b++)
                {
                    NativeLogicDensityBin bin = source.BinAt(b);
                    seams += bin.SeamCount;
                    for (int lane = 0; lane < edges.Length; lane++) edges[lane] += bin.EdgesForLane(lane);
                }
                NativeLogicDensityBin first = source.BinAt(firstBin);
                NativeLogicDensityBin last = source.BinAt(afterBin - 1);
                result[c] = new NativeLogicDensityBin(first.First, last.After,
                    first.FirstLevel, last.LastLevel, seams, edges);
            }
            return new NativeLogicDensity(result, source.First, source.After, source.LaneMask, source.LaneCount);
        }

        /// <summary>Select the actual record indices under a time viewport,
        /// then count edges without a fixed source-sample ceiling. This is
        /// an overview, not a waveform or an edge-snapping data source.</summary>
        public static NativeLogicDensity BuildVisible(uint[] words, double sampleRateHz,
            int laneCount, uint laneMask, int segmentLength, int segmentOffset,
            int[] segmentStarts, double minSec, double maxSec, int maxBins)
        {
            if (words == null) throw new ArgumentNullException("words");
            if (!NativeTrace.IsFinite(sampleRateHz) || sampleRateHz <= 0
                || !NativeTrace.IsFinite(minSec) || !NativeTrace.IsFinite(maxSec)
                || maxSec <= minSec) throw new ArgumentException("Invalid LA time viewport.");
            int lo = 0, hi = words.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (mid / sampleRateHz < minSec) lo = mid + 1; else hi = mid;
            }
            int first = lo;
            hi = words.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (mid / sampleRateHz <= maxSec) lo = mid + 1; else hi = mid;
            }
            int count = lo - first;
            if (count < 2) throw new ArgumentException("Zoom to at least two visible source samples.");
            return Build(words, first, count, laneCount, laneMask,
                segmentLength, segmentOffset, segmentStarts, Math.Min(maxBins, count));
        }

        /// <summary>Summarise every source word in the selected interval;
        /// no edges or seams are silently omitted from the COUNTS. Exact
        /// timestamps of individual edges are not in this object. The UI
        /// must not use these bins for edge snapping or decode. Explicit
        /// seam indices, even an empty array, override uniform metadata.</summary>
        public static NativeLogicDensity Build(uint[] words, int first, int count,
            int laneCount, uint laneMask, int segmentLength, int segmentOffset,
            int[] segmentStarts, int binCount)
        {
            if (words == null) throw new ArgumentNullException("words");
            if (first < 0 || count < 1 || first > words.Length - count)
                throw new ArgumentOutOfRangeException("count");
            if (laneCount < 1 || laneCount > 16 || laneMask == 0
                || (laneMask & ~((1u << laneCount) - 1u)) != 0)
                throw new ArgumentException("Select valid captured lanes.", "laneMask");
            if (segmentStarts == null && segmentLength < 0)
                throw new ArgumentOutOfRangeException("segmentLength");
            if (binCount < 1 || binCount > MaxBins || binCount > count)
                throw new ArgumentOutOfRangeException("binCount");
            var activeLanes = new int[laneCount];
            int activeCount = 0;
            for (int lane = 0; lane < laneCount; lane++)
                if ((laneMask & (1u << lane)) != 0) activeLanes[activeCount++] = lane;
            var seams = new HashSet<int>();
            if (segmentStarts != null)
                foreach (int s in segmentStarts) if (s > first && s < first + count) seams.Add(s);
            var bins = new NativeLogicDensityBin[binCount];
            for (int b = 0; b < binCount; b++)
            {
                int lo = first + (int)((long)b * count / binCount);
                int hi = first + (int)((long)(b + 1) * count / binCount);
                int[] edges = new int[laneCount];
                int breaks = 0;
                for (int i = lo; i < hi; i++)
                {
                    if (i == first) continue;
                    bool seam = segmentStarts != null ? seams.Contains(i)
                        : segmentLength > 1 && ((long)i + segmentOffset) % segmentLength == 0;
                    if (seam) { breaks++; continue; }
                    uint changes = (words[i - 1] ^ words[i]) & laneMask;
                    // Only enabled lanes can change. An MSO with one visible
                    // lane must not pay sixteen checks per deep-record sample.
                    for (int j = 0; j < activeCount; j++)
                    {
                        int lane = activeLanes[j];
                        if ((changes & (1u << lane)) != 0) edges[lane]++;
                    }
                }
                bins[b] = new NativeLogicDensityBin(lo, hi, words[lo] & laneMask,
                    words[hi - 1] & laneMask, breaks, edges);
            }
            return new NativeLogicDensity(bins, first, first + count, laneMask, laneCount);
        }
    }
}
