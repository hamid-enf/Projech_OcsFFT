// Experimental, display-only slice of the existing MSO aligned analog view.
// This adapter has no acquisition authority and does not reconstruct clocks.
using System;
using System.Globalization;

namespace Enf.OcsFFT.Charting.Native
{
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

            // Compare the same i/fs coordinates that the snapshot draws.
            // Multiplying endpoints by fs then applying ceil/floor can lose
            // exact visible boundary samples (e.g. 7/48000 * 48000 > 7).
            int low = 0, high = total;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (mid / sampleRateHz < visibleMinSec) low = mid + 1;
                else high = mid;
            }
            int start = low;
            low = start; high = total;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (mid / sampleRateHz <= visibleMaxSec) low = mid + 1;
                else high = mid;
            }
            int count = low - start;
            if (count < 2)
                throw new ArgumentException("Zoom to at least two visible MSO sample instants within the view.");
            if (count > NativeTrace.MaxSamples)
                throw new ArgumentException("Zoom until at most 8192 MSO sample instants are visible; no samples are cropped.");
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
    }
}
