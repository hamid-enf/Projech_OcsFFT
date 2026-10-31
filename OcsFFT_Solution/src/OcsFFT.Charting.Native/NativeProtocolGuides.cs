// Explicit lane-local protocol display metadata; no encoding or decoding.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public enum NativeProtocolSource { Encoder = 1, Decoder = 2 }
    public enum NativeProtocolShape { Frame, Bit, Marker, Cycle }
    /// <summary>Display filters only; never alter the underlying guide metadata.</summary>
    [Flags]
    public enum NativeProtocolDetails { None = 0, Bands = 1, Bits = 2, Markers = 4, All = Bands | Bits | Markers }

    /// <summary>All coordinates, categories and text are supplied by the
    /// caller. Bit boundaries are never inferred from a containing frame.</summary>
    public sealed class NativeProtocolGuide
    {
        public NativeProtocolSource Source { get; private set; }
        public NativeProtocolShape Shape { get; private set; }
        public int Lane { get; private set; }
        public double Start { get; private set; }
        public double End { get; private set; }
        public string Label { get; private set; }
        /// <summary>Caller-provided group identity; zero means unspecified.
        /// Membership is never inferred from overlapping time ranges.</summary>
        public int GroupId { get; private set; }

        public NativeProtocolGuide(NativeProtocolSource source, NativeProtocolShape shape, int lane,
            double start, double end, string label, int groupId = 0)
        {
            if (source != NativeProtocolSource.Encoder && source != NativeProtocolSource.Decoder)
                throw new ArgumentOutOfRangeException("source");
            if (shape != NativeProtocolShape.Frame && shape != NativeProtocolShape.Bit && shape != NativeProtocolShape.Marker && shape != NativeProtocolShape.Cycle)
                throw new ArgumentOutOfRangeException("shape");
            if (groupId < 0 || groupId > 999999) throw new ArgumentOutOfRangeException("groupId");
            if (lane < 0 || lane >= NativeChartDocument.MaxDigitalLanes || !NativeTrace.IsBounded(start)
                || !NativeTrace.IsBounded(end) || (shape == NativeProtocolShape.Marker ? start != end : end <= start))
                throw new ArgumentException("Invalid guide lane or explicit coordinates.");
            if (string.IsNullOrWhiteSpace(label) || label.Length > 24 || label != label.Trim())
                throw new ArgumentException("Guide label must be 1..24 trimmed characters.", "label");
            foreach (char c in label) if (char.IsControl(c)) throw new ArgumentException("Guide label has control characters.", "label");
            Source = source; Shape = shape; Lane = lane; Start = start; End = end; Label = label; GroupId = groupId;
        }
    }

    /// <summary>Immutable metadata bound to one immutable digital document.
    /// A guide is suppressed if its lane lacks continuous finite sample
    /// coverage across its interval; a marker exactly at a sample requires
    /// both adjacent segments when present. Suppression may hide valid data.
    /// It is not proof that physical acquisition was gap-free.</summary>
    public sealed class NativeProtocolGuides
    {
        public const int MaxGuides = 128;
        private readonly NativeProtocolGuide[] _items;
        private readonly bool[] _known;
        public NativeChartDocument Document { get; private set; }
        public int Count { get { return _items.Length; } }
        public int Suppressed { get; private set; }
        public NativeProtocolGuide At(int index) { return _items[index]; }
        public bool KnownAt(int index) { return _known[index]; }

        public NativeProtocolGuides(NativeChartDocument document, NativeProtocolGuide[] guides)
        {
            if (document == null) throw new ArgumentNullException("document");
            if (guides == null) throw new ArgumentNullException("guides");
            if (document.Layout != NativeChartLayout.DigitalLanes || guides.Length > MaxGuides)
                throw new ArgumentException("Protocol guides require a digital document and at most 128 entries.");
            var copy = (NativeProtocolGuide[])guides.Clone(); var known = new bool[copy.Length];
            int suppressed = 0;
            for (int i = 0; i < copy.Length; i++)
            {
                NativeProtocolGuide item = copy[i];
                if (item == null || item.Lane >= document.Count) throw new ArgumentException("Guide lane is not in its document.", "guides");
                known[i] = Covered(document.SeriesAt(item.Lane).Trace, item.Start, item.End, item.Shape == NativeProtocolShape.Marker);
                if (!known[i]) suppressed++;
            }
            Document = document; _items = copy; _known = known; Suppressed = suppressed;
        }
        private static bool SegmentKnown(NativeTrace trace, int left)
        {
            return left >= 0 && left + 1 < trace.Count && NativeTrace.IsFinite(trace.YAt(left))
                && NativeTrace.IsFinite(trace.YAt(left + 1)) && !trace.BreakBefore(left + 1);
        }
        private static bool Covered(NativeTrace trace, double start, double end, bool marker)
        {
            int n = trace.Count;
            if (start < trace.XAt(0) || end > trace.XAt(n - 1)) return false;
            // Upper bound locates the actual timestamp interval, without
            // assuming a uniform sample period or dividing the guide span.
            int lo = 0, hi = n;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (trace.XAt(mid) <= start) lo = mid + 1; else hi = mid;
            }
            int left = lo - 1;
            if (marker && trace.XAt(left) == start)
                return NativeTrace.IsFinite(trace.YAt(left)) && (left == 0 || SegmentKnown(trace, left - 1))
                    && (left == n - 1 || SegmentKnown(trace, left));
            if (marker) return SegmentKnown(trace, left);
            for (int i = left; i + 1 < n && trace.XAt(i) < end; i++)
                if (trace.XAt(i + 1) > start && !SegmentKnown(trace, i)) return false;
            return true;
        }
    }
}
