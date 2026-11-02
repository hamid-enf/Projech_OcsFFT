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
                if (mid / sampleRateHz < visibleMinSec) low = mid + 1; else high = mid;
            }
            int start = low; high = words.Length;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (mid / sampleRateHz <= visibleMaxSec) low = mid + 1; else high = mid;
            }
            int count = low - start;
            if (count < 2) throw new ArgumentException("Zoom to at least two visible capture samples.");
            if (count > NativeTrace.MaxSamples)
                throw new ArgumentException("Zoom until at most 8192 capture samples are visible; none are cropped.");

            var times = new double[count];
            var breaks = new bool[count];
            for (int i = 0; i < count; i++) times[i] = (start + i) / sampleRateHz;
            if (segmentStarts != null)
            {
                // Exact starts may be unsorted or repeated; the bitmap safely
                // normalizes them without allocating seams for the full record.
                foreach (int seam in segmentStarts)
                    if (seam > start && seam < start + count && seam > 0 && seam < words.Length)
                        breaks[seam - start] = true;
            }
            else if (segmentLength > 1)
            {
                for (int i = 1; i < count; i++)
                    if (((long)start + i + segmentOffset) % segmentLength == 0)
                        breaks[i] = true;
            }
            // Count each internal record break once, not once per displayed
            // lane. No elapsed duration or physical loss can be inferred.
            int recordBreaks = 0;
            for (int i = 1; i < breaks.Length; i++)
                if (breaks[i]) recordBreaks++;
            var series = new List<NativeChartSeries>();
            for (int lane = 0; lane < laneCount; lane++)
            {
                uint bit = 1u << lane;
                if ((laneMask & bit) == 0) continue;
                var values = new double[count];
                for (int i = 0; i < count; i++) values[i] = (words[start + i] & bit) != 0 ? 1.0 : 0.0;
                series.Add(new NativeChartSeries("D" + lane.ToString(CultureInfo.InvariantCulture),
                    new NativeTrace(times, values, breaks, NativeTraceMode.DigitalStep)));
            }
            return new NativeDigitalSnapshot(new NativeChartDocument(NativeChartLayout.DigitalLanes,
                series.ToArray(), -0.2, 1.2), sampleRateHz, start, count, recordBreaks);
        }
    }
}
