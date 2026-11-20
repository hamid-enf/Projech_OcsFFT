// Density of OBSERVED decoder-band starts, never a digital waveform.
// Unlike a uniform subset of 240 boxes, every accepted visible start is
// accounted for, including errors. Source rows and exact-time hover remain
// in the existing chart index. A cell is NOT a continuous word span.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Views
{
    public sealed class DecoderBandDensity
    {
        private readonly int[] _starts, _errors, _bits;
        internal DecoderBandDensity(int lanes, int bins)
        {
            LaneCount = lanes; BinCount = bins;
            _starts = new int[lanes * bins];
            _errors = new int[lanes * bins];
            _bits = new int[lanes * bins];
        }
        public int LaneCount { get; private set; }
        public int BinCount { get; private set; }
        public int TotalStarts { get; internal set; }
        public int ErrorStarts { get; internal set; }
        public int ExcludedCrossingGaps { get; internal set; }
        public int OccupiedCells { get; internal set; }
        public int Starts(int lane, int bin) { return _starts[lane * BinCount + bin]; }
        public int Errors(int lane, int bin) { return _errors[lane * BinCount + bin]; }
        public int BitCells(int lane, int bin) { return _bits[lane * BinCount + bin]; }
        internal void Add(int lane, int bin, bool error, bool bit)
        {
            int idx = lane * BinCount + bin;
            if (_starts[idx]++ == 0) OccupiedCells++;
            TotalStarts++;
            if (error) { _errors[idx]++; ErrorStarts++; }
            if (bit) _bits[idx]++;
        }
    }

    public static class DecoderBandDensityProjection
    {
        /// <summary>Count actual annotation STARTS in the time viewport.
        /// Bands whose interval crosses a known loss seam are refused,
        /// exactly as in the box renderer. Aggregation is by lane and
        /// time cell across decoder instances; it never draws a continuous
        /// rectangle from the first to the last event of a cell. The
        /// original bands keep their track, instance, labels and times.</summary>
        public static DecoderBandDensity Build(IList<LaneBand> bands,
            IList<DecoderGuideOptions> options, bool grid, bool values,
            bool words, int laneCount, bool[] visibleLanes, double viewMin, double viewMax,
            int binCount, IList<double> gapTimes)
        {
            if (laneCount < 1 || laneCount > 16 || binCount < 1 || binCount > 2048
                || double.IsNaN(viewMin) || double.IsInfinity(viewMin)
                || double.IsNaN(viewMax) || double.IsInfinity(viewMax)
                || !(viewMax > viewMin))
                throw new ArgumentException("Invalid decode density viewport.");
            var result = new DecoderBandDensity(laneCount, binCount);
            if (bands == null) return result;
            double span = viewMax - viewMin;
            foreach (LaneBand band in bands)
            {
                if (band == null || band.Lane < 0 || band.Lane >= laneCount
                    || (visibleLanes != null && band.Lane < visibleLanes.Length && !visibleLanes[band.Lane])
                    || !DecoderBandPolicy.ShowBand(band, options, grid, values, words)
                    || double.IsNaN(band.StartSeconds) || double.IsInfinity(band.StartSeconds)
                    || double.IsNaN(band.EndSeconds) || double.IsInfinity(band.EndSeconds)
                    || band.EndSeconds < band.StartSeconds) continue;
                // This is a histogram of starts, not intervals intersecting
                // the viewport. A word that began before the view must NOT
                // appear as a newly observed start at its left boundary.
                if (band.StartSeconds < viewMin || band.StartSeconds > viewMax) continue;
                if (DecoderBandPolicy.CrossesGap(band.StartSeconds, band.EndSeconds, gapTimes))
                { result.ExcludedCrossingGaps++; continue; }
                int bin = (int)Math.Min(binCount - 1,
                    Math.Floor((band.StartSeconds - viewMin) / span * binCount));
                result.Add(band.Lane, bin, band.IsError, band.IsBitCell);
            }
            return result;
        }
    }
}
