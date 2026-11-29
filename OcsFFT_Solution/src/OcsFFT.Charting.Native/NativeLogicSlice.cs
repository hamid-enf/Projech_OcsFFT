// Display-only Logic Analyzer slice. No acquisition, decoder or clock claim.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Charting.Native
{
    public static class NativeLogicSlice
    {
        /// <summary>Copy every visible filtered-record sample for only the
        /// authorized lane bits. Explicit seam indices (including an empty
        /// array) take precedence over uniform length/offset. Seams break the
        /// line: index/fs is a display coordinate, not elapsed wall-clock time
        /// across independently acquired bursts. Caller keeps input stable
        /// until the snapshot is built.</summary>
        public static NativeDigitalSnapshot FromVisibleWords(uint[] words, double sampleRateHz,
            int laneCount, uint laneMask, int segmentLength, int segmentOffset, int[] segmentStarts,
            double visibleMinSec, double visibleMaxSec)
        {
            return FromVisibleWords(words, sampleRateHz, laneCount, laneMask,
                segmentLength, segmentOffset, segmentStarts,
                visibleMinSec, visibleMaxSec, 0.0);
        }

        /// <summary>For a long visible interval, remove ONLY redundant
        /// constant-level samples. Both sides of every selected-lane change
        /// and capture seam, plus the first/last visible sample, survive at
        /// their exact source indices. If even those points exceed the native
        /// trace budget, refuse rather than silently erase pulses or gaps.
        /// This is a bounded display projection, not a resampled capture;
        /// SampleCount still reports the original visible sample count.</summary>
        public static NativeDigitalSnapshot FromVisibleWordsEdgePreserving(uint[] words, double sampleRateHz,
            int laneCount, uint laneMask, int segmentLength, int segmentOffset, int[] segmentStarts,
            double visibleMinSec, double visibleMaxSec, double t0Seconds)
        {
            string refusal;
            NativeDigitalSnapshot snapshot;
            if (!TryBuild(words, sampleRateHz, laneCount, laneMask, segmentLength, segmentOffset,
                segmentStarts, visibleMinSec, visibleMaxSec, t0Seconds, true, false, out snapshot, out refusal))
                throw new ArgumentException(refusal);
            return snapshot;
        }

        /// <summary>Non-throwing edge-preserving slice probe for live/long
        /// chart projection so high-density frames drop straight to counted
        /// density without raising and catching exceptions at 30 Hz.</summary>
        public static bool TryFromVisibleWordsEdgePreserving(uint[] words, double sampleRateHz,
            int laneCount, uint laneMask, int segmentLength, int segmentOffset, int[] segmentStarts,
            double visibleMinSec, double visibleMaxSec, double t0Seconds, out NativeDigitalSnapshot snapshot)
        {
            string unused;
            return TryBuild(words, sampleRateHz, laneCount, laneMask, segmentLength, segmentOffset,
                segmentStarts, visibleMinSec, visibleMaxSec, t0Seconds, true, true, out snapshot, out unused);
        }

        /// <summary>Like the zero-origin slice, but the supplied samples
        /// start at t0 on the visible timeline. A Live window usually holds
        /// only a tail of the record: searching/plotting index/fs without
        /// t0 would put that tail at time zero and silently show the wrong
        /// viewport. Seam indices remain relative to the supplied words.</summary>
        public static NativeDigitalSnapshot FromVisibleWords(uint[] words, double sampleRateHz,
            int laneCount, uint laneMask, int segmentLength, int segmentOffset, int[] segmentStarts,
            double visibleMinSec, double visibleMaxSec, double t0Seconds)
        {
            string refusal;
            NativeDigitalSnapshot snapshot;
            if (!TryBuild(words, sampleRateHz, laneCount, laneMask, segmentLength, segmentOffset,
                segmentStarts, visibleMinSec, visibleMaxSec, t0Seconds, false, false, out snapshot, out refusal))
                throw new ArgumentException(refusal);
            return snapshot;
        }

        private static bool TryBuild(uint[] words, double sampleRateHz,
            int laneCount, uint laneMask, int segmentLength, int segmentOffset, int[] segmentStarts,
            double visibleMinSec, double visibleMaxSec, double t0Seconds, bool compressConstantRuns,
            bool suppressOverflowThrow, out NativeDigitalSnapshot snapshot, out string refusal)
        {
            snapshot = null;
            refusal = null;
            if (!NativeTrace.IsFinite(t0Seconds) || Math.Abs(t0Seconds) > NativeTrace.CoordinateLimit)
                throw new ArgumentOutOfRangeException("t0Seconds");
            if (words == null || words.Length < 2)
                throw new ArgumentException("Capture at least two samples first.", "words");
            if (!NativeTrace.IsFinite(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (!NativeTrace.IsFinite(visibleMinSec) || !NativeTrace.IsFinite(visibleMaxSec)
                || visibleMaxSec <= visibleMinSec)
                throw new ArgumentException("The visible interval must be finite and increasing.");
            if (laneCount < 1 || laneCount > NativeChartDocument.MaxDigitalLanes)
                throw new ArgumentOutOfRangeException("laneCount");
            uint available = (1u << laneCount) - 1u;
            if (laneMask == 0 || (laneMask & ~available) != 0)
                throw new ArgumentException("Choose at least one authorized captured lane.", "laneMask");
            if (segmentStarts == null && segmentLength < 0)
                throw new ArgumentOutOfRangeException("segmentLength");

            // Binary-search the same index/fs coordinates we draw. Multiplying
            // endpoints by fs can round past an exactly visible sample.
            int low = 0, high = words.Length;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (t0Seconds + mid / sampleRateHz < visibleMinSec) low = mid + 1; else high = mid;
            }
            int start = low; high = words.Length;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (t0Seconds + mid / sampleRateHz <= visibleMaxSec) low = mid + 1; else high = mid;
            }
            int count = low - start;
            if (count < 2)
            {
                refusal = "Zoom to at least two visible capture samples.";
                if (suppressOverflowThrow) return false;
                throw new ArgumentException(refusal);
            }
            if (!compressConstantRuns && count > NativeTrace.MaxSamples)
            {
                refusal = "Zoom until at most 8192 capture samples are visible; none are cropped.";
                if (suppressOverflowThrow) return false;
                throw new ArgumentException(refusal);
            }

            // The only points that may be omitted are interior samples of
            // constant runs with no capture break. Keep the sample BEFORE a
            // transition: a digital step must hold the old level until the
            // exact timestamp of the new sample. For a seam, keep both sides
            // even if their levels agree: otherwise the gap could move.
            // Points are shared by all lanes, so no lane can lose an edge.
            var seams = new HashSet<int>();
            if (segmentStarts != null)
            {
                foreach (int seam in segmentStarts)
                    if (seam > start && seam < start + count && seam > 0 && seam < words.Length)
                        seams.Add(seam);
            }
            var indices = new List<int>(Math.Min(count, NativeTrace.MaxSamples));
            indices.Add(start);
            int recordBreaks = 0;
            for (int source = start + 1; source < start + count; source++)
            {
                bool seam = segmentStarts != null ? seams.Contains(source)
                    : segmentLength > 1 && ((long)source + segmentOffset) % segmentLength == 0;
                if (seam) recordBreaks++;
                if (!compressConstantRuns || seam || ((words[source - 1] ^ words[source]) & laneMask) != 0)
                {
                    if (indices[indices.Count - 1] != source - 1) indices.Add(source - 1);
                    indices.Add(source);
                    if (indices.Count > NativeTrace.MaxSamples)
                    {
                        refusal = "Visible edges and capture seams exceed 8192 trace points; zoom in rather than hiding them.";
                        if (suppressOverflowThrow) return false;
                        throw new ArgumentException(refusal);
                    }
                }
            }
            int last = start + count - 1;
            if (indices[indices.Count - 1] != last) indices.Add(last);
            if (indices.Count > NativeTrace.MaxSamples)
            {
                refusal = "Visible edges and capture seams exceed 8192 trace points; zoom in rather than hiding them.";
                if (suppressOverflowThrow) return false;
                throw new ArgumentException(refusal);
            }

            var times = new double[indices.Count];
            var breaks = new bool[indices.Count];
            for (int i = 0; i < indices.Count; i++)
            {
                int source = indices[i];
                times[i] = t0Seconds + source / sampleRateHz;
                if (i > 0)
                {
                    // There can be no skipped seams: the scan retained both
                    // sides of each one, so this marker is at its true index.
                    breaks[i] = segmentStarts != null ? seams.Contains(source)
                        : segmentLength > 1 && ((long)source + segmentOffset) % segmentLength == 0;
                }
            }
            var series = new List<NativeChartSeries>();
            for (int lane = 0; lane < laneCount; lane++)
            {
                uint bit = 1u << lane;
                if ((laneMask & bit) == 0) continue;
                var values = new double[indices.Count];
                for (int i = 0; i < indices.Count; i++) values[i] = (words[indices[i]] & bit) != 0 ? 1.0 : 0.0;
                series.Add(new NativeChartSeries("D" + lane.ToString(CultureInfo.InvariantCulture),
                    new NativeTrace(times, values, breaks, NativeTraceMode.DigitalStep)));
            }
            snapshot = new NativeDigitalSnapshot(new NativeChartDocument(NativeChartLayout.DigitalLanes,
                series.ToArray(), -0.2, 1.2), sampleRateHz, start, count, recordBreaks);
            return true;
        }
    }
}
