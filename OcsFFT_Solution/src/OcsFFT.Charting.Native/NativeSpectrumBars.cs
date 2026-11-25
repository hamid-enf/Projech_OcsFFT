// Display-only spectrum bucket maxima; never a replacement for source bins.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Find the greatest finite supplied bin in an X range. Ties
    /// retain the earlier original bin. Unknown values and seams are never
    /// synthesized; this is not an interpolated, global or calibrated peak.</summary>
    public static class NativeSpectrumInspector
    {
        /// <summary>Recenter an existing X scale on one original frequency
        /// bin where navigation bounds permit. UNKNOWN values remain unknown;
        /// Y, samples, bin identity and bandwidth are never changed or inferred.</summary>
        public static bool TryCenterBin(NativeTrace trace, int index, NativeViewport current, out NativeViewport result)
        {
            result = current;
            if (trace == null || trace.Mode != NativeTraceMode.Analog || trace.XAt(0) < 0
                || index < 0 || index >= trace.Count || !current.IsValid) return false;
            double frequency = trace.XAt(index);
            double shift = frequency - (current.XMin + current.XSpan * .5);
            NativeViewport next;
            if (!NativeNavigation.TryPanX(current, trace.XAt(0), trace.XAt(trace.Count - 1), shift, out next)
                || next.XMin > frequency || next.XMax < frequency) return false;
            result = next; return true;
        }

        public static bool TryMaxKnown(NativeTrace trace, double xMin, double xMax, out int index)
        {
            index = -1;
            if (trace == null || trace.Mode != NativeTraceMode.Analog || trace.XAt(0) < 0
                || !NativeTrace.IsFinite(xMin) || !NativeTrace.IsFinite(xMax) || xMax <= xMin) return false;
            double best = double.NegativeInfinity;
            for (int i = 0; i < trace.Count; i++)
            {
                double hz = trace.XAt(i), level = trace.YAt(i);
                if (hz < xMin) continue;
                if (hz > xMax) break;
                if (!NativeTrace.IsFinite(level)) continue;
                if (index < 0 || level > best) { index = i; best = level; }
            }
            return index >= 0;
        }
    }

    public struct NativeSpectrumBar
    {
        public bool HasValue, Gap;
        public double Peak;
    }

    /// <summary>At most 48 equal screen-range buckets. Each unmasked bar is
    /// the largest supplied finite bin in that X bucket. Gaps/seams mask every
    /// overlapping bucket and one neighbour on either side, conservatively;
    /// no unknown or hidden input is presented as a valid maximum.</summary>
    public sealed class NativeSpectrumBars
    {
        public const int MaxBins = 48;
        private readonly NativeSpectrumBar[] _bars;
        private NativeSpectrumBars(NativeSpectrumBar[] bars) { _bars = bars; }
        public int Count { get { return _bars.Length; } }
        public NativeSpectrumBar At(int index) { return _bars[index]; }

        public static NativeSpectrumBars Build(NativeTrace trace, NativeViewport view, int bins)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            if (trace.Mode != NativeTraceMode.Analog || !view.IsValid || bins < 1 || bins > MaxBins)
                throw new ArgumentException("Spectrum bars require analog bins, a valid view and 1..48 buckets.");
            var bars = new NativeSpectrumBar[bins];
            var gapDelta = new int[bins + 1];
            for (int i = 0; i < trace.Count; i++)
            {
                double x = trace.XAt(i), y = trace.YAt(i);
                if (NativeTrace.IsFinite(y) && x >= view.XMin && x <= view.XMax)
                {
                    int b = Bucket(x, view, bins);
                    if (!bars[b].HasValue || y > bars[b].Peak)
                    { bars[b].HasValue = true; bars[b].Peak = y; }
                }
                if (i == 0 || !(trace.BreakBefore(i) || !NativeTrace.IsFinite(trace.YAt(i - 1)) || !NativeTrace.IsFinite(y)))
                    continue;
                double from = trace.XAt(i - 1), to = x;
                if (to < view.XMin || from > view.XMax) continue;
                int first = Math.Max(0, Bucket(Math.Max(from, view.XMin), view, bins) - 1);
                int last = Math.Min(bins - 1, Bucket(Math.Min(to, view.XMax), view, bins) + 1);
                gapDelta[first]++; gapDelta[last + 1]--;
            }
            int gaps = 0;
            for (int b = 0; b < bins; b++)
            {
                gaps += gapDelta[b];
                if (gaps > 0) { bars[b].Gap = true; bars[b].HasValue = false; bars[b].Peak = 0.0; }
            }
            return new NativeSpectrumBars(bars);
        }

        private static int Bucket(double x, NativeViewport view, int bins)
        {
            double fraction = (x - view.XMin) / view.XSpan;
            return Math.Max(0, Math.Min(bins - 1, (int)(fraction * bins)));
        }
    }
}
