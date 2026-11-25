// Explicit lane-local protocol display metadata; no encoding or decoding.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    public enum NativeProtocolSource { Encoder = 1, Decoder = 2 }
    public enum NativeProtocolShape { Frame, Bit, Marker, Cycle }
    /// <summary>A hit never picks arbitrarily among overlapping supplied items.</summary>
    public enum NativeProtocolHit { None, One, Ambiguous }
    /// <summary>How the upstream metadata justified the displayed lane.
    /// SourceRole is a caller-mapped source role, not a physical pin claim;
    /// DisplayConvention means the source did not supply a lane.</summary>
    public enum NativeProtocolLaneProvenance { Unspecified, SourceRole, DisplayConvention }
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
        public NativeProtocolLaneProvenance LaneProvenance { get; private set; }

        public NativeProtocolGuide(NativeProtocolSource source, NativeProtocolShape shape, int lane,
            double start, double end, string label, int groupId = 0,
            NativeProtocolLaneProvenance laneProvenance = NativeProtocolLaneProvenance.Unspecified)
        {
            if (source != NativeProtocolSource.Encoder && source != NativeProtocolSource.Decoder)
                throw new ArgumentOutOfRangeException("source");
            if (shape != NativeProtocolShape.Frame && shape != NativeProtocolShape.Bit && shape != NativeProtocolShape.Marker && shape != NativeProtocolShape.Cycle)
                throw new ArgumentOutOfRangeException("shape");
            if (groupId < 0 || groupId > 999999) throw new ArgumentOutOfRangeException("groupId");
            if (laneProvenance != NativeProtocolLaneProvenance.Unspecified
                && laneProvenance != NativeProtocolLaneProvenance.SourceRole
                && laneProvenance != NativeProtocolLaneProvenance.DisplayConvention)
                throw new ArgumentOutOfRangeException("laneProvenance");
            if (lane < 0 || lane >= NativeChartDocument.MaxDigitalLanes || !NativeTrace.IsBounded(start)
                || !NativeTrace.IsBounded(end) || (shape == NativeProtocolShape.Marker ? start != end : end <= start))
                throw new ArgumentException("Invalid guide lane or explicit coordinates.");
            if (string.IsNullOrWhiteSpace(label) || label.Length > 24 || label != label.Trim())
                throw new ArgumentException("Guide label must be 1..24 trimmed characters.", "label");
            foreach (char c in label) if (char.IsControl(c)) throw new ArgumentException("Guide label has control characters.", "label");
            Source = source; Shape = shape; Lane = lane; Start = start; End = end; Label = label; GroupId = groupId;
            LaneProvenance = laneProvenance;
        }
    }

    /// <summary>Clipped display fractions for one supplied bit. The two flags
    /// distinguish real endpoints from viewport clipping; local quality and
    /// source/lane filtering must be checked by the caller before drawing.</summary>
    public struct NativeProtocolBitProjection
    {
        public double StartFraction { get; private set; }
        public double EndFraction { get; private set; }
        public bool HasStartBoundary { get; private set; }
        public bool HasEndBoundary { get; private set; }

        public static bool TryCreate(NativeProtocolGuide bit, NativeViewport view, out NativeProtocolBitProjection projection)
        {
            projection = default(NativeProtocolBitProjection);
            if (bit == null || bit.Shape != NativeProtocolShape.Bit || !view.IsValid
                || bit.End <= view.XMin || bit.Start >= view.XMax) return false;
            double start = Math.Max(bit.Start, view.XMin), end = Math.Min(bit.End, view.XMax);
            double f0 = (start - view.XMin) / view.XSpan, f1 = (end - view.XMin) / view.XSpan;
            if (!NativeTrace.IsFinite(f0) || !NativeTrace.IsFinite(f1) || f0 < 0 || f1 > 1 || f0 >= f1) return false;
            projection = new NativeProtocolBitProjection { StartFraction = f0, EndFraction = f1,
                HasStartBoundary = bit.Start >= view.XMin, HasEndBoundary = bit.End <= view.XMax };
            return true;
        }
    }

    /// <summary>Clipped projection of one supplied frame; caps represent only
    /// its supplied endpoints, never viewport cuts. The caller must first
    /// check source/lane visibility and local coverage.</summary>
    public struct NativeProtocolFrameProjection
    {
        public double StartFraction { get; private set; }
        public double EndFraction { get; private set; }
        public bool HasStartBoundary { get; private set; }
        public bool HasEndBoundary { get; private set; }

        public static bool TryCreate(NativeProtocolGuide frame, NativeViewport view, out NativeProtocolFrameProjection projection)
        {
            projection = default(NativeProtocolFrameProjection);
            if (frame == null || frame.Shape != NativeProtocolShape.Frame || !view.IsValid
                || frame.End <= view.XMin || frame.Start >= view.XMax) return false;
            double start = Math.Max(frame.Start, view.XMin), end = Math.Min(frame.End, view.XMax);
            double frameStart = (start - view.XMin) / view.XSpan, frameEnd = (end - view.XMin) / view.XSpan;
            if (!NativeTrace.IsFinite(frameStart) || !NativeTrace.IsFinite(frameEnd) || frameStart < 0 || frameEnd > 1 || frameStart >= frameEnd) return false;
            projection = new NativeProtocolFrameProjection { StartFraction = frameStart, EndFraction = frameEnd,
                HasStartBoundary = frame.Start >= view.XMin, HasEndBoundary = frame.End <= view.XMax };
            return true;
        }
    }

    /// <summary>Project one supplied marker time only. Callers must check
    /// local coverage and the source/lane filters before drawing it.</summary>
    public static class NativeProtocolMarkerProjection
    {
        public static bool TryCreate(NativeProtocolGuide marker, NativeViewport view, out double fraction)
        {
            fraction = double.NaN;
            if (marker == null || marker.Shape != NativeProtocolShape.Marker || !view.IsValid
                || marker.Start < view.XMin || marker.Start > view.XMax) return false;
            double candidate = (marker.Start - view.XMin) / view.XSpan;
            if (!NativeTrace.IsFinite(candidate) || candidate < 0 || candidate > 1) return false;
            fraction = candidate; return true;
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
        private readonly int[] _cycleOrder;
        private readonly int[] _markerOrder;
        private readonly int[] _bitOrder;
        private readonly int[] _frameOrder;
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
            var cycles = new List<int>();
            for (int i = 0; i < copy.Length; i++)
                if (known[i] && copy[i].Shape == NativeProtocolShape.Cycle) cycles.Add(i);
            // Explicit chronological order, with stable deterministic ties.
            cycles.Sort(delegate(int a, int b)
            {
                int order = copy[a].Start.CompareTo(copy[b].Start);
                if (order == 0) order = copy[a].End.CompareTo(copy[b].End);
                if (order == 0) order = copy[a].Lane.CompareTo(copy[b].Lane);
                return order == 0 ? a.CompareTo(b) : order;
            });
            var markers = new List<int>();
            for (int i = 0; i < copy.Length; i++)
                if (known[i] && copy[i].Shape == NativeProtocolShape.Marker) markers.Add(i);
            markers.Sort(delegate(int a, int b)
            {
                int order = copy[a].Start.CompareTo(copy[b].Start);
                if (order == 0) order = copy[a].Lane.CompareTo(copy[b].Lane);
                return order == 0 ? a.CompareTo(b) : order;
            });
            Document = document; _items = copy; _known = known; _cycleOrder = cycles.ToArray();
            _markerOrder = markers.ToArray(); Suppressed = suppressed;
            var bits = new List<int>();
            for (int i = 0; i < copy.Length; i++)
                if (known[i] && copy[i].Shape == NativeProtocolShape.Bit) bits.Add(i);
            bits.Sort(delegate(int a, int b)
            {
                int order = copy[a].Start.CompareTo(copy[b].Start);
                if (order != 0) return order;
                double endA = copy[a].End, endB = copy[b].End;
                order = endA.CompareTo(endB);
                if (order != 0) return order;
                order = copy[a].Lane.CompareTo(copy[b].Lane);
                return order != 0 ? order : a.CompareTo(b);
            });
            _bitOrder = bits.ToArray();
            var frames = new List<int>();
            for (int i = 0; i < copy.Length; i++)
                if (known[i] && copy[i].Shape == NativeProtocolShape.Frame) frames.Add(i);
            frames.Sort(delegate(int a, int b)
            {
                NativeProtocolGuide left = copy[a], right = copy[b];
                int order = left.Start.CompareTo(right.Start);
                if (order == 0) order = left.End.CompareTo(right.End);
                if (order == 0) order = left.Lane.CompareTo(right.Lane);
                return order == 0 ? a.CompareTo(b) : order;
            });
            _frameOrder = frames.ToArray();
        }

        private bool ValidMarkerFilter(int sourceMask, int laneMask)
        {
            return sourceMask >= 0 && (sourceMask & ~3) == 0
                && laneMask >= 0 && (laneMask & ~Document.FullMask) == 0;
        }
        private bool MatchesMarker(int index, int sourceMask, int laneMask)
        {
            NativeProtocolGuide item = _items[index];
            return (sourceMask & (int)item.Source) != 0 && (laneMask & (1 << item.Lane)) != 0;
        }

        /// <summary>Count and enumerate explicit markers with known local
        /// coverage, in time/lane/input order. Filtering never implies signal
        /// continuity between separate markers.</summary>
        public int KnownMarkerCount(int sourceMask, int laneMask)
        {
            if (!ValidMarkerFilter(sourceMask, laneMask)) return 0;
            int count = 0;
            foreach (int index in _markerOrder) if (MatchesMarker(index, sourceMask, laneMask)) count++;
            return count;
        }
        public bool TryMarkerIndex(int sourceMask, int laneMask, int rank, out int index)
        {
            index = -1;
            if (rank < 0 || !ValidMarkerFilter(sourceMask, laneMask)) return false;
            foreach (int candidate in _markerOrder)
                if (MatchesMarker(candidate, sourceMask, laneMask))
                {
                    if (rank == 0) { index = candidate; return true; }
                    rank--;
                }
            return false;
        }
        public int MarkerRank(int sourceMask, int laneMask, int index)
        {
            if (!ValidMarkerFilter(sourceMask, laneMask)) return -1;
            int rank = 0;
            foreach (int candidate in _markerOrder)
                if (MatchesMarker(candidate, sourceMask, laneMask))
                {
                    if (candidate == index) return rank;
                    rank++;
                }
            return -1;
        }

        /// <summary>Recenter the existing X scale at one known explicit marker,
        /// within the same fit-relative navigation bounds; retain Y. A jump can
        /// cross unknown time and does not claim continuity.</summary>
        public bool TryMarkerView(int index, NativeViewport current, out NativeViewport result)
        {
            result = current;
            if (!current.IsValid || index < 0 || index >= _items.Length || !_known[index]
                || _items[index].Shape != NativeProtocolShape.Marker) return false;
            double time = _items[index].Start;
            double shift = time - (current.XMin + current.XSpan * .5);
            NativeViewport next;
            if (!NativeNavigation.TryPanX(current, Document.Fit.XMin, Document.Fit.XMax, shift, out next)
                || next.XMin > time || next.XMax < time) return false;
            result = next; return true;
        }

        private bool ValidCycleFilter(NativeProtocolSource source, int laneMask)
        {
            return (source == NativeProtocolSource.Encoder || source == NativeProtocolSource.Decoder)
                && laneMask >= 0 && (laneMask & ~Document.FullMask) == 0;
        }
        private bool MatchesCycle(int index, NativeProtocolSource source, int laneMask)
        { return _items[index].Source == source && (laneMask & (1 << _items[index].Lane)) != 0; }

        /// <summary>Only explicit cycles with known coverage and allowed source
        /// and lanes are navigable. No membership or cycle boundaries are inferred.</summary>
        public int KnownCycleCount(NativeProtocolSource source, int laneMask)
        {
            if (!ValidCycleFilter(source, laneMask)) return 0;
            int count = 0;
            foreach (int index in _cycleOrder) if (MatchesCycle(index, source, laneMask)) count++;
            return count;
        }
        public bool TryCycleIndex(NativeProtocolSource source, int laneMask, int rank, out int index)
        {
            index = -1;
            if (rank < 0 || !ValidCycleFilter(source, laneMask)) return false;
            foreach (int candidate in _cycleOrder)
                if (MatchesCycle(candidate, source, laneMask))
                {
                    if (rank == 0) { index = candidate; return true; }
                    rank--;
                }
            return false;
        }
        public int CycleRank(NativeProtocolSource source, int laneMask, int index)
        {
            if (!ValidCycleFilter(source, laneMask)) return -1;
            int rank = 0;
            foreach (int candidate in _cycleOrder)
                if (MatchesCycle(candidate, source, laneMask))
                {
                    if (candidate == index) return rank;
                    rank++;
                }
            return -1;
        }

        /// <summary>Create a bounded X-only view around an explicit known
        /// cycle with 12% padding. Y remains unchanged; refusal is atomic.</summary>
        public bool TryCycleView(int index, NativeViewport current, out NativeViewport result)
        {
            result = current;
            if (!current.IsValid || index < 0 || index >= _items.Length || !_known[index]
                || _items[index].Shape != NativeProtocolShape.Cycle) return false;
            NativeProtocolGuide item = _items[index]; NativeViewport fit = Document.Fit;
            double span = item.End - item.Start;
            double width = Math.Min(fit.XSpan, Math.Max(span * 1.24, Math.Max(NativeTrace.MinimumSpan, fit.XSpan / 10000.0)));
            double centre = item.Start + span * 0.5;
            double min = Math.Max(fit.XMin, Math.Min(fit.XMax - width, centre - width * 0.5));
            double max = Math.Min(fit.XMax, min + width);
            min = Math.Max(fit.XMin, max - width);
            NativeViewport view;
            if (min > item.Start || max < item.End || !NativeViewport.TryCreate(min, max, current.YMin, current.YMax, out view)) return false;
            result = view; return true;
        }
        /// <summary>Enumerate only supplied, locally known frame intervals,
        /// ordered by start/end/lane/input. Group identity is not inferred.</summary>
        public int KnownFrameCount(int sourceMask, int laneMask)
        {
            if (!ValidMarkerFilter(sourceMask, laneMask)) return 0;
            int count = 0;
            foreach (int candidate in _frameOrder) if (MatchesMarker(candidate, sourceMask, laneMask)) count++;
            return count;
        }
        public bool TryFrameIndex(int sourceMask, int laneMask, int rank, out int index)
        {
            index = -1;
            if (rank < 0 || !ValidMarkerFilter(sourceMask, laneMask)) return false;
            foreach (int candidate in _frameOrder)
                if (MatchesMarker(candidate, sourceMask, laneMask))
                {
                    if (rank == 0) { index = candidate; return true; }
                    rank--;
                }
            return false;
        }
        public int FrameRank(int sourceMask, int laneMask, int index)
        {
            if (!ValidMarkerFilter(sourceMask, laneMask)) return -1;
            int rank = 0;
            foreach (int candidate in _frameOrder)
                if (MatchesMarker(candidate, sourceMask, laneMask))
                {
                    if (candidate == index) return rank;
                    rank++;
                }
            return -1;
        }
        /// <summary>Find the first locally known bit or marker carrying the
        /// frame's explicit nonzero group ID, on the same source and lane.
        /// Ordering is the existing deterministic bit/marker ordering. Time
        /// containment is intentionally not used: a caller owns group meaning,
        /// and membership does not prove continuity or unique physical events.</summary>
        public bool TryFirstFrameGroupMember(int frameIndex, NativeProtocolShape shape, out int index)
        {
            index = -1;
            if (frameIndex < 0 || frameIndex >= _items.Length || !_known[frameIndex]) return false;
            NativeProtocolGuide frame = _items[frameIndex];
            if (frame.Shape != NativeProtocolShape.Frame || frame.GroupId == 0) return false;
            int[] order = shape == NativeProtocolShape.Bit ? _bitOrder
                : shape == NativeProtocolShape.Marker ? _markerOrder : null;
            if (order == null) return false;
            foreach (int candidate in order)
            {
                NativeProtocolGuide item = _items[candidate];
                if (item.GroupId == frame.GroupId && item.Source == frame.Source && item.Lane == frame.Lane)
                { index = candidate; return true; }
            }
            return false;
        }

        /// <summary>Fit one supplied frame with display-only context. Y is
        /// preserved; separate frames may be separated by unknown time.</summary>
        public bool TryFrameView(int index, NativeViewport current, out NativeViewport result)
        {
            result = current;
            if (!current.IsValid || index < 0 || index >= _items.Length) return false;
            if (!_known[index] || _items[index].Shape != NativeProtocolShape.Frame) return false;
            NativeProtocolGuide frame = _items[index]; NativeViewport fit = Document.Fit;
            double frameSpan = frame.End - frame.Start;
            double frameWidth = Math.Min(fit.XSpan, Math.Max(frameSpan * 1.24, Math.Max(NativeTrace.MinimumSpan, fit.XSpan / 10000.0)));
            double mid = frame.Start + frameSpan * 0.5;
            double first = Math.Max(fit.XMin, Math.Min(fit.XMax - frameWidth, mid - frameWidth * 0.5));
            double last = Math.Min(fit.XMax, first + frameWidth);
            first = Math.Max(fit.XMin, last - frameWidth);
            NativeViewport frameView;
            if (first > frame.Start || last < frame.End || !NativeViewport.TryCreate(first, last, current.YMin, current.YMax, out frameView)) return false;
            result = frameView; return true;
        }

        /// <summary>Enumerate only explicit known bit spans in start/end/lane/
        /// supplied-index order. Filtering and jumping never assert continuity
        /// between separate bits, even when their timestamps are adjacent.</summary>
        public int KnownBitCount(int sourceMask, int laneMask)
        {
            if (!ValidMarkerFilter(sourceMask, laneMask)) return 0;
            int count = 0;
            foreach (int candidate in _bitOrder) if (MatchesMarker(candidate, sourceMask, laneMask)) count++;
            return count;
        }
        public bool TryBitIndex(int sourceMask, int laneMask, int rank, out int index)
        {
            index = -1;
            if (rank < 0 || !ValidMarkerFilter(sourceMask, laneMask)) return false;
            foreach (int candidate in _bitOrder)
                if (MatchesMarker(candidate, sourceMask, laneMask))
                {
                    if (rank == 0) { index = candidate; return true; }
                    rank--;
                }
            return false;
        }
        public int BitRank(int sourceMask, int laneMask, int index)
        {
            if (!ValidMarkerFilter(sourceMask, laneMask)) return -1;
            int rank = 0;
            foreach (int candidate in _bitOrder)
                if (MatchesMarker(candidate, sourceMask, laneMask))
                {
                    if (candidate == index) return rank;
                    rank++;
                }
            return -1;
        }
        /// <summary>Center one supplied bit midpoint while preserving scale
        /// and Y. It may leave the interval clipped, and a jump can cross gaps.</summary>
        public bool TryBitView(int index, NativeViewport current, out NativeViewport result)
        {
            result = current;
            if (!current.IsValid || index < 0 || index >= _items.Length || !_known[index]
                || _items[index].Shape != NativeProtocolShape.Bit) return false;
            NativeProtocolGuide item = _items[index];
            double midpoint = item.Start + (item.End - item.Start) * .5;
            double shift = midpoint - (current.XMin + current.XSpan * .5);
            NativeViewport next, fit = Document.Fit;
            if (!NativeNavigation.TryPanX(current, fit.XMin, fit.XMax, shift, out next)
                || next.XMin > midpoint || next.XMax < midpoint) return false;
            result = next; return true;
        }

        /// <summary>Fit one explicit locally known bit with 12% context on
        /// each side where the original fit permits it. Preserve Y and refuse
        /// atomically if the true endpoints cannot both be represented.</summary>
        public bool TryBitFit(int index, NativeViewport current, out NativeViewport result)
        {
            result = current;
            if (!current.IsValid || index < 0 || index >= _items.Length || !_known[index]) return false;
            if (_items[index].Shape != NativeProtocolShape.Bit) return false;
            NativeProtocolGuide bit = _items[index]; NativeViewport fit = Document.Fit;
            double bitSpan = bit.End - bit.Start;
            double width = Math.Min(fit.XSpan, Math.Max(bitSpan * 1.24, Math.Max(NativeTrace.MinimumSpan, fit.XSpan / 10000.0)));
            double centre = bit.Start + bitSpan * 0.5;
            double leftEdge = Math.Max(fit.XMin, Math.Min(fit.XMax - width, centre - width * 0.5));
            double rightEdge = Math.Min(fit.XMax, leftEdge + width);
            leftEdge = Math.Max(fit.XMin, rightEdge - width);
            NativeViewport bitView;
            if (leftEdge > bit.Start || rightEdge < bit.End || !NativeViewport.TryCreate(leftEdge, rightEdge, current.YMin, current.YMax, out bitView)) return false;
            result = bitView; return true;
        }

        /// <summary>Inspect only caller-supplied known frames on a single
        /// visible lane and enabled sources. Intervals are [start,end); an
        /// overlap is ambiguous and a seam/gap hit is rejected. This is not
        /// a decoder, inferred frame membership or evidence of acquisition.</summary>
        public NativeProtocolHit HitFrame(int lane, int sourceMask, double hitTime,
            double viewMin, double viewMax, out int index)
        {
            index = -1;
            if (lane < 0 || lane >= Document.Count || sourceMask < 1 || (sourceMask & ~3) != 0
                || !NativeTrace.IsFinite(hitTime) || !NativeTrace.IsFinite(viewMin) || !NativeTrace.IsFinite(viewMax)
                || viewMax <= viewMin || hitTime < viewMin || hitTime > viewMax) return NativeProtocolHit.None;
            NativeTrace signal = Document.SeriesAt(lane).Trace;
            if (!Covered(signal, hitTime, hitTime, true)) return NativeProtocolHit.None;
            for (int i = 0; i < _items.Length; i++)
            {
                NativeProtocolGuide candidate = _items[i];
                if (candidate.Lane != lane || candidate.Shape != NativeProtocolShape.Frame || !_known[i]
                    || (sourceMask & (int)candidate.Source) == 0 || hitTime < candidate.Start || hitTime >= candidate.End) continue;
                if (index >= 0)
                {
                    index = -1;
                    return NativeProtocolHit.Ambiguous;
                }
                index = i;
            }
            return index < 0 ? NativeProtocolHit.None : NativeProtocolHit.One;
        }

        /// <summary>Inspect a supplied known bit under a visible time on one
        /// lane. Intervals are [start,end); at a shared boundary the bit that
        /// starts there owns it. A seam/gap at the hit is refused even when a
        /// neighbouring interval is otherwise known. Overlap is ambiguous,
        /// not an instruction to infer or silently choose a bit value.</summary>
        public NativeProtocolHit HitBit(int lane, int sourceMask, double time,
            double viewMin, double viewMax, out int index)
        {
            index = -1;
            if (lane < 0 || lane >= Document.Count || sourceMask < 1 || (sourceMask & ~3) != 0
                || !NativeTrace.IsFinite(time) || !NativeTrace.IsFinite(viewMin) || !NativeTrace.IsFinite(viewMax)
                || viewMax <= viewMin || time < viewMin || time > viewMax) return NativeProtocolHit.None;
            NativeTrace trace = Document.SeriesAt(lane).Trace;
            if (!Covered(trace, time, time, true)) return NativeProtocolHit.None;
            for (int i = 0; i < _items.Length; i++)
            {
                NativeProtocolGuide item = _items[i];
                if (item.Lane != lane || item.Shape != NativeProtocolShape.Bit || !_known[i]
                    || (sourceMask & (int)item.Source) == 0 || time < item.Start || time >= item.End) continue;
                if (index >= 0) { index = -1; return NativeProtocolHit.Ambiguous; }
                index = i;
            }
            return index < 0 ? NativeProtocolHit.None : NativeProtocolHit.One;
        }

        /// <summary>Find only supplied, known bit endpoints on one lane and
        /// allowed sources. The endpoint and the path from the target must be
        /// inside the visible X bounds and continuously covered. Equal-distance
        /// ties choose the earlier time, then the first supplied guide/endpoint.
        /// This is a display position, not a decoded or measured transition.</summary>
        public bool TryNearestBitBoundary(int lane, int sourceMask, double time, double maxDistance,
            double viewMin, double viewMax, out double boundary, out int guideIndex, out bool isStart)
        {
            boundary = double.NaN; guideIndex = -1; isStart = false;
            if (lane < 0 || lane >= Document.Count || sourceMask < 1 || (sourceMask & ~3) != 0
                || !NativeTrace.IsFinite(time) || !NativeTrace.IsFinite(maxDistance) || maxDistance < 0.0
                || !NativeTrace.IsFinite(viewMin) || !NativeTrace.IsFinite(viewMax) || viewMax < viewMin
                || time < viewMin || time > viewMax) return false;
            NativeTrace trace = Document.SeriesAt(lane).Trace; double best = maxDistance; bool found = false;
            for (int i = 0; i < _items.Length; i++)
            {
                NativeProtocolGuide item = _items[i];
                if (!_known[i] || item.Shape != NativeProtocolShape.Bit || item.Lane != lane
                    || (sourceMask & (int)item.Source) == 0) continue;
                for (int side = 0; side < 2; side++)
                {
                    double candidate = side == 0 ? item.Start : item.End;
                    double distance = Math.Abs(candidate - time);
                    if (candidate < viewMin || candidate > viewMax || distance > best
                        || (found && distance == best && candidate >= boundary)) continue;
                    double left = Math.Min(candidate, time), right = Math.Max(candidate, time);
                    if (!Covered(trace, left, right, left == right)) continue;
                    found = true; best = distance; boundary = candidate; guideIndex = i; isStart = side == 0;
                }
            }
            return found;
        }

        /// <summary>Find only supplied known marker points on the requested
        /// lane and enabled sources. The visible target-to-marker interval
        /// must be continuously covered; equal distances choose earlier time,
        /// then the first supplied marker. This is a position, not a measurement.</summary>
        public bool TryNearestMarker(int lane, int sourceMask, double time, double maxDistance,
            double viewMin, double viewMax, out double marker, out int guideIndex)
        {
            marker = double.NaN; guideIndex = -1;
            if (lane < 0 || lane >= Document.Count || sourceMask < 1 || (sourceMask & ~3) != 0
                || !NativeTrace.IsFinite(time) || !NativeTrace.IsFinite(maxDistance) || maxDistance < 0.0
                || !NativeTrace.IsFinite(viewMin) || !NativeTrace.IsFinite(viewMax) || viewMax < viewMin
                || time < viewMin || time > viewMax) return false;
            NativeTrace trace = Document.SeriesAt(lane).Trace; double best = maxDistance; bool found = false;
            for (int i = 0; i < _items.Length; i++)
            {
                NativeProtocolGuide item = _items[i];
                if (!_known[i] || item.Shape != NativeProtocolShape.Marker || item.Lane != lane
                    || (sourceMask & (int)item.Source) == 0) continue;
                double candidate = item.Start, distance = Math.Abs(candidate - time);
                if (candidate < viewMin || candidate > viewMax || distance > best
                    || (found && distance == best && candidate >= marker)) continue;
                double left = Math.Min(candidate, time), right = Math.Max(candidate, time);
                if (!Covered(trace, left, right, left == right)) continue;
                found = true; best = distance; marker = candidate; guideIndex = i;
            }
            return found;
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
