// Experimental, display-only slice of the existing MSO aligned analog view.
// This adapter has no acquisition authority and does not reconstruct clocks.
using System;
using System.Globalization;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Immutable, display-only digital slice of the existing aligned
    /// MSO view. It is not a physical timing or continuity guarantee.</summary>
    public sealed class NativeDigitalSnapshot
    {
        internal NativeDigitalSnapshot(NativeChartDocument document, double rate, int start, int count, int breaks)
        { Document = document; SampleRateHz = rate; FirstSampleIndex = start; SampleCount = count; RecordBreaks = breaks; }
        public NativeChartDocument Document { get; private set; }
        public double SampleRateHz { get; private set; }
        public int FirstSampleIndex { get; private set; }
        public int SampleCount { get; private set; }
        /// <summary>Explicit internal breaks between copied record samples,
        /// not elapsed gap time, physical loss, or a count per lane.</summary>
        public int RecordBreaks { get; private set; }
        public int LaneCount { get { return Document.Count; } }
    }

    public static class NativeMsoSlice
    {
        /// <summary>Copy all original aligned-view samples whose source
        /// index/fs lies within the visible interval. No resampling or silent
        /// cropping. A multi-burst view is refused: its gaps do not have an
        /// independently verified analog-grid time. The caller must keep the
        /// arrays stable until the snapshot has been constructed.</summary>
        public static NativeTimeSnapshot FromVisibleAnalog(double[][] analog, double sampleRateHz,
            int segmentLength, double visibleMinSec, double visibleMaxSec)
        {
            if (segmentLength != 0)
                throw new ArgumentException("Multi-burst or invalid segment timing is not supported; no boundaries are joined.", "segmentLength");
            if (!NativeTrace.IsFinite(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (!NativeTrace.IsFinite(visibleMinSec) || !NativeTrace.IsFinite(visibleMaxSec)
                || visibleMaxSec <= visibleMinSec)
                throw new ArgumentException("The visible time interval must be finite and increasing.");
            if (analog == null || analog.Length < 1 || analog.Length > NativeChartDocument.MaxAnalogSeries
                || analog[0] == null)
                throw new ArgumentException("One to four aligned analog channels are required.", "analog");
            int total = analog[0].Length;
            if (total < 2) throw new ArgumentException("The MSO view has fewer than two samples.", "analog");
            for (int c = 1; c < analog.Length; c++)
                if (analog[c] == null || analog[c].Length != total)
                    throw new ArgumentException("Every aligned analog channel must have the same length.", "analog");

            int start, count;
            FindVisibleRange(total, sampleRateHz, visibleMinSec, visibleMaxSec, out start, out count);
            var names = new string[analog.Length];
            var values = new double[analog.Length][];
            for (int c = 0; c < analog.Length; c++)
            {
                names[c] = "CH" + (c + 1).ToString(CultureInfo.InvariantCulture);
                values[c] = new double[count];
                Array.Copy(analog[c], start, values[c], 0, count);
            }
            return new NativeTimeSnapshot(sampleRateHz, start, names, values, null);
        }

        /// <summary>Copy the original aligned digital words at every visible
        /// sample instant, unpacking only the caller-authorized lanes. This
        /// display view may already be ZOH-aligned; it does not establish the
        /// board's raw sampling grid or synthesize unknown burst timing.</summary>
        public static NativeDigitalSnapshot FromVisibleDigital(uint[] words, double sampleRateHz,
            int laneCount, int segmentLength, double visibleMinSec, double visibleMaxSec)
        {
            if (segmentLength != 0)
                throw new ArgumentException("Multi-burst or invalid segment timing is not supported; no boundaries are joined.", "segmentLength");
            if (!NativeTrace.IsFinite(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (!NativeTrace.IsFinite(visibleMinSec) || !NativeTrace.IsFinite(visibleMaxSec)
                || visibleMaxSec <= visibleMinSec)
                throw new ArgumentException("The visible time interval must be finite and increasing.");
            if (words == null || words.Length < 2)
                throw new ArgumentException("The MSO view has fewer than two digital samples.", "words");
            if (laneCount < 1 || laneCount > NativeChartDocument.MaxDigitalLanes)
                throw new ArgumentOutOfRangeException("laneCount");
            int start, count;
            FindVisibleRange(words.Length, sampleRateHz, visibleMinSec, visibleMaxSec, out start, out count);
            var times = new double[count];
            for (int i = 0; i < count; i++) times[i] = (start + i) / sampleRateHz;
            var series = new NativeChartSeries[laneCount];
            for (int lane = 0; lane < laneCount; lane++)
            {
                var values = new double[count];
                uint mask = 1u << lane;
                for (int i = 0; i < count; i++) values[i] = (words[start + i] & mask) != 0 ? 1.0 : 0.0;
                series[lane] = new NativeChartSeries("D" + lane.ToString(CultureInfo.InvariantCulture),
                    new NativeTrace(times, values, null, NativeTraceMode.DigitalStep));
            }
            var doc = new NativeChartDocument(NativeChartLayout.DigitalLanes, series, -0.2, 1.2);
            return new NativeDigitalSnapshot(doc, sampleRateHz, start, count, 0);
        }

        private static void FindVisibleRange(int total, double sampleRateHz,
            double visibleMinSec, double visibleMaxSec, out int start, out int count)
        {
            // Compare the exact i/fs coordinates drawn, rather than rounded
            // endpoint multiplication (e.g. 7/48000 * 48000 can exceed 7).
            int low = 0, high = total;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (mid / sampleRateHz < visibleMinSec) low = mid + 1;
                else high = mid;
            }
            start = low;
            low = start; high = total;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (mid / sampleRateHz <= visibleMaxSec) low = mid + 1;
                else high = mid;
            }
            count = low - start;
            if (count < 2)
                throw new ArgumentException("Zoom to at least two visible MSO sample instants within the view.");
            if (count > NativeTrace.MaxSamples)
                throw new ArgumentException("Zoom until at most 8192 MSO sample instants are visible; no samples are cropped.");
        }
    }
}
