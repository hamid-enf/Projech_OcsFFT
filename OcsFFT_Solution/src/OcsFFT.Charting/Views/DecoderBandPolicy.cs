// =====================================================================
// Viewport policy for decoder bands. It filters per instance and never
// joins a run over an unobserved interval. Pure data; WPF paints the result.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Views
{
    internal static class DecoderBandPolicy
    {
        private static DecoderGuideOptions Options(LaneBand band, IList<DecoderGuideOptions> options)
        {
            return band != null && options != null && band.DecoderInstance >= 0
                && band.DecoderInstance < options.Count ? options[band.DecoderInstance] : null;
        }

        public static bool ShowBitGrid(LaneBand band, IList<DecoderGuideOptions> options, bool global)
        {
            DecoderGuideOptions option = Options(band, options);
            return global && (option == null || option.BitGrid);
        }

        public static bool ShowBitValue(LaneBand band, IList<DecoderGuideOptions> options, bool global)
        {
            DecoderGuideOptions option = Options(band, options);
            return global && (option == null || option.BitValues);
        }

        public static bool ShowBand(LaneBand band, IList<DecoderGuideOptions> options,
            bool grid, bool values, bool words)
        {
            if (band == null) return false;
            if (band.IsEventMarker) return true; // error evidence is never hidden by word/bit guide toggles
            DecoderGuideOptions option = Options(band, options);
            return band.IsBitCell
                ? ShowBitGrid(band, options, grid) || ShowBitValue(band, options, values)
                : words && (option == null || option.WordSpans);
        }

        // Gap times are sorted and refer to the same axis as the bands.
        // End exactly at a gap is allowed; spanning over it is not.
        public static bool CrossesGap(double start, double end, IList<double> gaps)
        {
            if (gaps == null || end <= start) return false;
            int lo = 0, hi = gaps.Count;
            double eps = 1e-12 * Math.Max(1.0, Math.Max(Math.Abs(start), Math.Abs(end)));
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (gaps[mid] <= start + eps) lo = mid + 1;
                else hi = mid;
            }
            return lo < gaps.Count && gaps[lo] < end - eps;
        }

        private static bool GapAtJoin(double left, double right, IList<double> gaps)
        {
            if (gaps == null) return false;
            double eps = 1e-12 * Math.Max(1.0, Math.Max(Math.Abs(left), Math.Abs(right)));
            int lo = 0, hi = gaps.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (gaps[mid] < left - eps) lo = mid + 1;
                else hi = mid;
            }
            return lo < gaps.Count && gaps[lo] <= right + eps;
        }

        public static List<LaneBand> BuildLod(IList<LaneBand> bands, IList<DecoderGuideOptions> options,
            bool grid, bool values, bool words, int lanes, double viewMin, double viewMax,
            double minBandSeconds, Color errorColor, IList<double> gaps)
        {
            var byTrack = new Dictionary<long, List<LaneBand>>();
            if (bands == null) return new List<LaneBand>();
            foreach (LaneBand band in bands)
            {
                if (band == null || band.Lane < 0 || band.Lane >= lanes
                    || double.IsNaN(band.StartSeconds) || double.IsInfinity(band.StartSeconds)
                    || double.IsNaN(band.EndSeconds) || double.IsInfinity(band.EndSeconds)
                    || band.EndSeconds < band.StartSeconds || !ShowBand(band, options, grid, values, words)
                    || CrossesGap(band.StartSeconds, band.EndSeconds, gaps)
                    || band.EndSeconds < viewMin || band.StartSeconds > viewMax) continue;
                // Word and bit bands can share a visual row, but are never
                // merged together or treated as the same kind of evidence.
                long key = ((long)band.Lane << 33) | ((long)(uint)band.Track << 1)
                    | (band.IsBitCell ? 1L : 0L);
                List<LaneBand> list;
                if (!byTrack.TryGetValue(key, out list))
                {
                    list = new List<LaneBand>();
                    byTrack[key] = list;
                }
                list.Add(band);
            }
            var result = new List<LaneBand>();
            foreach (KeyValuePair<long, List<LaneBand>> pair in byTrack)
            {
                List<LaneBand> laneBands = pair.Value;
                laneBands.Sort(delegate(LaneBand x, LaneBand y)
                {
                    return x.StartSeconds.CompareTo(y.StartSeconds);
                });
                int i = 0;
                while (i < laneBands.Count)
                {
                    if (laneBands[i].EndSeconds - laneBands[i].StartSeconds >= minBandSeconds)
                    {
                        result.Add(laneBands[i++]);
                        continue;
                    }
                    int runStart = i;
                    int count = 0;
                    bool hasError = false;
                    double lastEnd = double.NegativeInfinity;
                    while (i < laneBands.Count
                        && laneBands[i].EndSeconds - laneBands[i].StartSeconds < minBandSeconds)
                    {
                        LaneBand next = laneBands[i];
                        double tolerance = 1e-12 * Math.Max(1.0, Math.Abs(lastEnd));
                        if (count > 0 && (next.DecoderInstance != laneBands[runStart].DecoderInstance
                            || next.StartSeconds > lastEnd + tolerance
                            || GapAtJoin(lastEnd, next.StartSeconds, gaps))) break;
                        count++;
                        if (next.IsError) hasError = true;
                        lastEnd = Math.Max(lastEnd, next.EndSeconds);
                        i++;
                    }
                    LaneBand first = laneBands[runStart];
                    if (count == 1) result.Add(first);
                    else result.Add(new LaneBand(first.Lane, first.StartSeconds, lastEnd,
                        count + "×", hasError ? errorColor : first.Color, hasError,
                        first.Track, first.Source, first.IsBitCell, first.DecoderInstance));
                }
            }
            return result;
        }

        /// <summary>Bound WPF objects without filling gaps to make a merge.
        /// The complete indexed bands remain available to zoom/hover.</summary>
        public static List<LaneBand> Limit(List<LaneBand> bands, int budget)
        {
            if (bands == null || budget <= 0) return new List<LaneBand>();
            if (bands.Count <= budget) return bands;
            var limited = new List<LaneBand>(budget);
            for (int i = 0; i < budget; i++)
                limited.Add(bands[(int)((long)i * bands.Count / budget)]);
            return limited;
        }
    }
}
