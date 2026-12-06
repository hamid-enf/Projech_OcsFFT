// =====================================================================
// ENF OcsFFT — Core / Signals / LogicCaptureSlicer.cs
// ---------------------------------------------------------------------------
// A decode window is a smaller LogicCapture, but it is not a new acquisition.
// Copy the samples AND the metadata that defines their place on the retained
// and elapsed axes. In particular, gaps before the window become part of its
// elapsed origin; gaps inside it stay aligned with its local seam list.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Creates seam-honest LogicCapture views for bounded decode windows.</summary>
    public static class LogicCaptureSlicer
    {
        /// <summary>
        /// Copy <paramref name="source"/> samples in [start, end) into a new
        /// capture. <paramref name="absoluteSeams"/> must be the sorted seam
        /// index produced by LogicFilter.BuildSeamIndexArray for source; a
        /// caller may supply an exact-length destination buffer for reuse.
        /// The slice preserves local gap lengths and both sample-axis origins.
        /// </summary>
        public static LogicCapture Slice(LogicCapture source, long start, long end,
            int[] absoluteSeams, uint[] destinationWords)
        {
            if (source == null) return null;
            if (start < 0L) start = 0L;
            if (end > source.SampleCount) end = source.SampleCount;
            long length = end - start;
            if (length < 2L) return null;
            if (start == 0L && length == source.SampleCount) return source;

            int sampleCount = (int)length;
            if (destinationWords == null)
                destinationWords = new uint[sampleCount];
            else if (destinationWords.Length != sampleCount)
                throw new ArgumentException("The destination must have exactly one word per sliced sample.",
                    "destinationWords");
            Array.Copy(source.Words, (int)start, destinationWords, 0, sampleCount);

            int[] seams = absoluteSeams ?? LogicFilter.BuildSeamIndexArray(
                source.SampleCount, source.SegmentLength, source.SegmentOffset, source.SegmentStarts);
            var localSeams = new List<int>();
            var localGaps = LogicGap.Aligned(seams, source.SegmentGapSamples)
                ? new List<long>() : null;
            int first = Array.BinarySearch(seams, (int)(start + 1L));
            if (first < 0) first = ~first;
            for (int i = first; i < seams.Length && seams[i] < end; i++)
            {
                localSeams.Add((int)(seams[i] - start));
                if (localGaps != null)
                {
                    long gap = source.SegmentGapSamples[i];
                    localGaps.Add(LogicGap.IsKnown(gap) ? gap : LogicGap.Unknown);
                }
            }

            return new LogicCapture(destinationWords, source.SampleRateHz, source.LaneCount)
            {
                SegmentLength = 0,
                SegmentOffset = 0,
                SegmentStarts = localSeams.ToArray(),
                SegmentGapSamples = localGaps != null && localGaps.Count > 0
                    ? localGaps.ToArray() : null,
                StartSampleIndex = AddIndex(source.StartSampleIndex, start),
                ElapsedStartSampleIndex = ElapsedOriginAt(source, seams, start)
            };
        }

        private static long ElapsedOriginAt(LogicCapture source, int[] seams, long start)
        {
            long origin = AddIndex(source.AxisStartSampleIndex, start);
            if (origin == LogicGap.Unknown) return LogicGap.Unknown;

            bool aligned = LogicGap.Aligned(seams, source.SegmentGapSamples);
            for (int i = 0; i < seams.Length && seams[i] <= start; i++)
            {
                if (!aligned || !LogicGap.IsKnown(source.SegmentGapSamples[i]))
                    return LogicGap.Unknown;
                origin = AddIndex(origin, source.SegmentGapSamples[i]);
                if (origin == LogicGap.Unknown) return LogicGap.Unknown;
            }
            return origin;
        }

        private static long AddIndex(long origin, long offset)
        {
            if (origin < 0L || offset < 0L || origin > long.MaxValue - offset)
                return LogicGap.Unknown;
            return origin + offset;
        }
    }
}
