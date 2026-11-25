// ENF Chart Lab — per-series geometry. No acquisition or measurement data.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeProjectedSeries
    {
        private readonly List<NativeSegment> _segments;
        public int SeriesIndex { get; private set; }
        public int Count { get { return _segments.Count; } }
        public NativeSegment SegmentAt(int index) { return _segments[index]; }

        internal NativeProjectedSeries(int seriesIndex, List<NativeSegment> segments)
        {
            SeriesIndex = seriesIndex;
            _segments = segments;
        }
    }

    public sealed class NativeProjectionSet
    {
        private readonly NativeProjectedSeries[] _layers;
        public int Count { get { return _layers.Length; } }
        public int TotalSegments { get; private set; }
        public NativeProjectedSeries LayerAt(int index) { return _layers[index]; }

        internal NativeProjectionSet(List<NativeProjectedSeries> layers)
        {
            _layers = layers.ToArray();
            foreach (NativeProjectedSeries layer in _layers) TotalSegments += layer.Count;
        }
    }

    public static class NativeDocumentProjection
    {
        /// <summary>Build every visible series before publishing any result.
        /// Mask bits correspond to document series indices; empty is allowed.</summary>
        public static NativeProjectionSet Build(NativeChartDocument document, NativeViewport view, int visibleMask)
        {
            if (document == null) throw new ArgumentNullException("document");
            if (!view.IsValid) throw new ArgumentException("Invalid chart viewport.", "view");
            if (visibleMask < 0 || (visibleMask & ~document.FullMask) != 0)
                throw new ArgumentOutOfRangeException("visibleMask");
            var layers = new List<NativeProjectedSeries>();
            for (int i = 0; i < document.Count; i++)
            {
                if ((visibleMask & (1 << i)) == 0) continue;
                List<NativeSegment> segments = NativeProjection.Build(document.SeriesAt(i).Trace, view);
                layers.Add(new NativeProjectedSeries(i, segments));
            }
            return new NativeProjectionSet(layers);
        }
    }
}
