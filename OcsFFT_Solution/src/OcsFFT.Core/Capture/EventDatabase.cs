// =====================================================================
// ENF OcsFFT — Core / Capture / EventDatabase.cs
// ---------------------------------------------------------------------------
// Epoch 1.2: the EVENT DATABASE — the indexed, queryable view over one
// capture's events. This is the substrate the roadmap promises for
// search, correlation and protocol-trigger: every consumer (the timeline
// lane in R99, the automation core in Epoch 3) queries THIS, never the
// raw list.
//
// Design rules:
//   * built from a UnifiedCapture in one shot; capture.Events are indexed
//     AS THEY ARE (they are normally already sorted — AddEvent/AddSpanEvent
//     guarantee it — but a hand-edited file is not, so the database
//     re-sorts, STABLY, by start time);
//   * ANNOTATIONS are included as VIRTUAL events (kind "annotation",
//     source "user"; regions become span events). They are NOT copied
//     into capture.Events — the file never stores them twice, and a
//     save/load round-trip rebuilds the same database;
//   * THE BIRTH DOOR (R101, S17a3-06): a start that is not finite cannot
//     be positioned in time — the constructor refuses it the index and
//     names the refusal count (NonFiniteStarts); the healthy events
//     survive (a view never kills healthy data);
//   * two window semantics, both documented and both tested:
//       - Between(from, to): events whose START lies in the CLOSED window
//         (binary search — the hot path);
//       - Intersecting(from, to): events whose span [start..end] overlaps
//         the window, touching included (R46's maxSpan lookback bounds the
//         scan — spans that STARTED before the view must still render
//         inside it);
//   * Density(): a start-based histogram for the timeline lane, with the
//     LAST bin closed so an event exactly at the window end is counted;
//   * the database is a VIEW: it trusts the capture's own Validate(); it
//     never mutates the capture.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>The indexed, queryable event view over one capture.</summary>
    public sealed class EventDatabase
    {
        private readonly List<CaptureEvent> _events;   // master, time-sorted (stable)
        private readonly double[] _times;              // parallel start times (binary search)
        private readonly double _maxSpanSeconds;       // R46 (S10b-06): the longest span — Intersecting's lookback bound
        private readonly int _nonFiniteStarts;         // R101 (S17a3-06): the birth door's refusal count (NaN or ±Inf starts)
        private readonly Dictionary<string, List<CaptureEvent>> _byKind;
        private readonly Dictionary<string, List<CaptureEvent>> _bySource;
        private readonly Dictionary<int, List<CaptureEvent>> _byLane;
        private readonly Dictionary<int, List<CaptureEvent>> _byChannel;
        private readonly double[] _singleGroupDiscontinuities;

        /// <summary>Index a capture: its events + its annotations (as virtual events).</summary>
        public EventDatabase(UnifiedCapture capture)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            _singleGroupDiscontinuities = SingleGroupDiscontinuities(capture);
            _events = new List<CaptureEvent>();
            int refusedStarts = 0;   // R101 (S17a3-06): the birth door's counter
            if (capture.Events != null)
            {
                foreach (CaptureEvent entry in capture.Events)
                {
                    if (entry == null) continue;
                    // R101 (S17a3-06) THE BIRTH DOOR: a start that is not
                    // finite cannot be positioned in time. OrderBy (CompareTo)
                    // sorts NaN FIRST while the binary search's `<` cannot see
                    // it at all — a NaN start would leak into every window
                    // from below the first finite time (the DEFAULT VIEW
                    // included), silently poisoning every query; a ±Inf start
                    // is a phantom in the census (counted everywhere, visible
                    // in no view). The door NAMES them (NonFiniteStarts) and
                    // refuses them the index — and never lets them kill the
                    // healthy events (the R94 family shape: a view never kills
                    // healthy data). Defense-in-depth: Validate rejects these
                    // at ingress; this door catches what a hand-edited
                    // payload or a future ingress forgets.
                    if (double.IsNaN(entry.TimeSeconds) || double.IsInfinity(entry.TimeSeconds))
                    {
                        refusedStarts++;
                        continue;
                    }
                    _events.Add(entry);
                }
            }
            if (capture.Annotations != null)
            {
                foreach (CaptureAnnotation point in capture.Annotations.Points)
                {
                    if (point == null) continue;
                    if (double.IsNaN(point.TimeSeconds) || double.IsInfinity(point.TimeSeconds))
                    {
                        refusedStarts++;   // R101: the same door guards the virtual annotation events
                        continue;
                    }
                    _events.Add(new CaptureEvent
                    {
                        TimeSeconds = point.TimeSeconds,
                        Kind = "annotation",
                        Source = "user",
                        Label = point.Label
                    });
                }
                foreach (CaptureRegion region in capture.Annotations.Regions)
                {
                    if (region == null) continue;
                    if (double.IsNaN(region.StartSeconds) || double.IsInfinity(region.StartSeconds))
                    {
                        refusedStarts++;   // R101: the region's START rides the same door (its end may stay open — +Inf end is a legal open span)
                        continue;
                    }
                    _events.Add(new CaptureEvent
                    {
                        TimeSeconds = region.StartSeconds,
                        EndSeconds = region.EndSeconds,
                        Kind = "annotation",
                        Source = "user",
                        Label = region.Label
                    });
                }
            }
            _nonFiniteStarts = refusedStarts;
            // OrderBy is documented stable; capture.Events is normally sorted
            // already, but interleaved decode feeds and hand-edited files are not.
            _events = _events.OrderBy(e => e.TimeSeconds).ToList();
            _times = new double[_events.Count];
            double maxSpan = 0.0;
            for (int i = 0; i < _events.Count; i++)
            {
                _times[i] = _events[i].TimeSeconds;
                // R46 (S10b-06): the longest span, once — the database is
                // immutable after construction. Negative spans (hand-edited
                // files) and NaN ends only SHRINK the needed lookback, so
                // they are skipped here by the plain > comparison.
                double? end = _events[i].EndSeconds;
                if (end.HasValue)
                {
                    double span = end.Value - _events[i].TimeSeconds;
                    if (span > maxSpan) maxSpan = span;
                }
            }
            _maxSpanSeconds = maxSpan;
            _byKind = new Dictionary<string, List<CaptureEvent>>();
            _bySource = new Dictionary<string, List<CaptureEvent>>();
            _byLane = new Dictionary<int, List<CaptureEvent>>();
            _byChannel = new Dictionary<int, List<CaptureEvent>>();
            foreach (CaptureEvent entry in _events)
            {
                AddIndex(_byKind, entry.Kind, entry);
                AddIndex(_bySource, entry.Source, entry);
                if (entry.Lane >= 0) AddIndex(_byLane, entry.Lane, entry);
                if (entry.Channel >= 0) AddIndex(_byChannel, entry.Channel, entry);
            }
        }

        // A decode event does not identify its source group. The single
        // digital-only group case is unambiguous; mixed/multiple groups need
        // explicit per-event provenance before applying a seam to a stream.
        private static double[] SingleGroupDiscontinuities(UnifiedCapture capture)
        {
            if (capture.Digital == null || capture.Digital.Count != 1
                || (capture.Analog != null && capture.Analog.Count > 0)) return new double[0];
            DigitalGroup group = capture.Digital[0];
            if (group == null || group.Words == null || group.SegmentStarts == null
                || group.SampleRateHz <= 0 || double.IsNaN(group.SampleRateHz)
                || double.IsInfinity(group.SampleRateHz)) return new double[0];
            int[] seams = LogicFilter.BuildSeamIndexArray(group.Words.Length, 0, 0, group.SegmentStarts);
            var times = new double[seams.Length];
            for (int i = 0; i < seams.Length; i++) times[i] = seams[i] / group.SampleRateHz;
            return times;
        }

        // True for a seam in (start, end] or (start, end). The distinction
        // lets a byte END exactly at a seam but not JOIN a following byte
        // whose start is that seam.
        internal bool HasDiscontinuity(double start, double end, bool includeEnd)
        {
            if (_singleGroupDiscontinuities.Length == 0 || end <= start) return false;
            int index = Array.BinarySearch(_singleGroupDiscontinuities, start);
            index = index >= 0 ? index + 1 : ~index;
            if (index >= _singleGroupDiscontinuities.Length) return false;
            return includeEnd ? _singleGroupDiscontinuities[index] <= end
                : _singleGroupDiscontinuities[index] < end;
        }

        /// <summary>Total indexed events (stored events + virtual annotations).</summary>
        public int Count
        {
            get { return _events.Count; }
        }

        /// <summary>R101 (S17a3-06): starts that were refused the index —
        /// NaN or ±Inf. A start that cannot be positioned belongs to no
        /// honest window (NaN breaks the `<` comparability the binary
        /// search lives on; ±Inf is a phantom in the census, visible in no
        /// view) — the door NAMES them (this counter) and the healthy
        /// events survive (the R94 family shape: a view never kills healthy
        /// data).</summary>
        public int NonFiniteStarts
        {
            get { return _nonFiniteStarts; }
        }

        /// <summary>The earliest event, or null when the database is empty.</summary>
        public CaptureEvent First
        {
            get { return _events.Count > 0 ? _events[0] : null; }
        }

        /// <summary>The latest-starting event, or null when the database is empty.</summary>
        public CaptureEvent Last
        {
            get { return _events.Count > 0 ? _events[_events.Count - 1] : null; }
        }

        /// <summary>Distinct event kinds, sorted.</summary>
        public List<string> Kinds
        {
            get { return SortedKeys(_byKind); }
        }

        /// <summary>Distinct event sources, sorted.</summary>
        public List<string> Sources
        {
            get { return SortedKeys(_bySource); }
        }

        /// <summary>Events of one kind (0 when the kind is absent).</summary>
        public int CountOfKind(string kind)
        {
            List<CaptureEvent> list;
            return kind != null && _byKind.TryGetValue(kind, out list) ? list.Count : 0;
        }

        /// <summary>Events of one source (0 when the source is absent).</summary>
        public int CountOfSource(string source)
        {
            List<CaptureEvent> list;
            return source != null && _bySource.TryGetValue(source, out list) ? list.Count : 0;
        }

        /// <summary>A copy of every event, in time order.</summary>
        public List<CaptureEvent> All()
        {
            return new List<CaptureEvent>(_events);
        }

        /// <summary>Events whose START lies in the CLOSED window [from..to],
        /// in time order. An inverted window is empty.</summary>
        public List<CaptureEvent> Between(double fromSeconds, double toSeconds)
        {
            var result = new List<CaptureEvent>();
            if (fromSeconds > toSeconds) return result;
            int hi = UpperBound(toSeconds);
            for (int i = LowerBound(fromSeconds); i < hi; i++)
            {
                result.Add(_events[i]);
            }
            return result;
        }

        /// <summary>Events whose span [start..end] overlaps the window
        /// [from..to] — touching counts, points use start == end. This is
        /// the render query: a frame that STARTED before the view but still
        /// crosses into it must appear.</summary>
        public List<CaptureEvent> Intersecting(double fromSeconds, double toSeconds)
        {
            var result = new List<CaptureEvent>();
            if (fromSeconds > toSeconds) return result;
            // R46 (S10b-06, the S17 read): the timeline strip re-prepares
            // per USER VIEW ACTION (the chart's UserViewChanged — every
            // wheel tick, pinch delta, pan and jump — plus each decode
            // refresh), and each re-prepare called THIS — a whole-list
            // walk per zoom tick on the UI thread. THE LAW: an event that
            // starts before the window can only reach it through its span,
            // and its end = start + span <= start + _maxSpanSeconds — so
            // every candidate carries start >= from - _maxSpanSeconds. The
            // scan runs [LowerBound(from - maxSpan), UpperBound(to)):
            // O(log N + candidates) instead of O(N). The degenerate case
            // (one span covering everything) degrades honestly to the
            // full scan — bounded by the data's own truth, never worse.
            // The predicate is UNCHANGED (the mirror pins exact equality
            // with the old scan over randomized fixtures).
            int hi = UpperBound(toSeconds);
            for (int i = LowerBound(fromSeconds - _maxSpanSeconds); i < hi; i++)
            {
                CaptureEvent entry = _events[i];
                double end = entry.EndSeconds.HasValue ? entry.EndSeconds.Value : entry.TimeSeconds;
                if (entry.TimeSeconds <= toSeconds && end >= fromSeconds)
                {
                    result.Add(entry);
                }
            }
            return result;
        }

        /// <summary>
        /// Combined filter — every argument is optional (null = do not filter).
        /// Time filtering is START-based (Between semantics); use Intersecting
        /// for span-aware windows. The smallest applicable index is the
        /// candidate base; an absent kind/source/lane/channel short-circuits
        /// to an empty result.
        /// </summary>
        public List<CaptureEvent> Query(string kind, string source, int? lane, int? channel,
                                        double? fromSeconds, double? toSeconds)
        {
            var result = new List<CaptureEvent>();
            List<CaptureEvent> candidates = _events;
            if (kind != null)
            {
                List<CaptureEvent> list;
                if (!_byKind.TryGetValue(kind, out list) || list.Count == 0) return result;
                if (list.Count < candidates.Count) candidates = list;
            }
            if (source != null)
            {
                List<CaptureEvent> list;
                if (!_bySource.TryGetValue(source, out list) || list.Count == 0) return result;
                if (list.Count < candidates.Count) candidates = list;
            }
            if (lane.HasValue)
            {
                List<CaptureEvent> list;
                if (!_byLane.TryGetValue(lane.Value, out list) || list.Count == 0) return result;
                if (list.Count < candidates.Count) candidates = list;
            }
            if (channel.HasValue)
            {
                List<CaptureEvent> list;
                if (!_byChannel.TryGetValue(channel.Value, out list) || list.Count == 0) return result;
                if (list.Count < candidates.Count) candidates = list;
            }
            // R101 (S17a3-06): a NaN bound keeps the OLD scan's comparison
            // law — `t < NaN` and `t > NaN` are both false, so a NaN bound
            // excluded NOTHING. The binary window below must agree with the
            // scan it replaces: NaN from == unbounded below, NaN to ==
            // unbounded above (pinned to the old shape, never silently
            // redefined to empty).
            double from = fromSeconds.HasValue && !double.IsNaN(fromSeconds.Value)
                ? fromSeconds.Value : double.NegativeInfinity;
            double to = toSeconds.HasValue && !double.IsNaN(toSeconds.Value)
                ? toSeconds.Value : double.PositiveInfinity;
            if (from > to) return result;
            // R101 (S17a3-06): every candidate list is time-sorted by
            // construction (the keyed indexes are appended during the walk
            // over the sorted master), so the window rides the SAME binary
            // search Between uses — on the CHOSEN list. O(log N + window)
            // in every shape, keyed or bare; the four predicates below are
            // UNCHANGED (the old whole-list scan is pinned equal by the
            // mirror over randomized fixtures), and the time check IS the
            // window: [LowerBoundIn(from), UpperBoundIn(to)) is exactly
            // {t >= from} AND {t <= to}.
            int lo = LowerBoundIn(candidates, from);
            int hi = UpperBoundIn(candidates, to);
            for (int i = lo; i < hi; i++)
            {
                CaptureEvent entry = candidates[i];
                if (kind != null && entry.Kind != kind) continue;
                if (source != null && entry.Source != source) continue;
                if (lane.HasValue && entry.Lane != lane.Value) continue;
                if (channel.HasValue && entry.Channel != channel.Value) continue;
                result.Add(entry);
            }
            return result;
        }

        /// <summary>The event closest in time (ties resolve to the EARLIER
        /// event), or null when the database is empty. The timeline
        /// click-to-event primitive.</summary>
        public CaptureEvent Nearest(double timeSeconds)
        {
            if (_events.Count == 0) return null;
            int pos = LowerBound(timeSeconds);
            int best = -1;
            double bestDelta = double.PositiveInfinity;
            for (int k = pos - 1; k <= pos; k++)
            {
                if (k < 0 || k >= _events.Count) continue;
                double delta = Math.Abs(_times[k] - timeSeconds);
                if (delta < bestDelta)   // strict: a tie keeps the earlier event
                {
                    bestDelta = delta;
                    best = k;
                }
            }
            return best >= 0 ? _events[best] : null;
        }

        /// <summary>F-43/timeline hit test: a span event whose [Start, End]
        /// CONTAINS the queried time is a hit anywhere inside it — clicking
        /// the middle of a long frame can never lose to a distant start.
        /// The tightest containing span wins; when none contains the time,
        /// falls back to <see cref="Nearest"/>. Scan is bounded by the
        /// database's own max span (a candidate must start at or after
        /// time - maxSpan), then by the already-found winner.</summary>
        public CaptureEvent NearestIncludingSpans(double timeSeconds)
        {
            if (_events.Count == 0) return null;
            CaptureEvent containing = null;
            double bestSpan = double.PositiveInfinity;
            int pos = LowerBound(timeSeconds);   // first index with start >= time
            for (int k = pos - 1; k >= 0; k--)
            {
                double start = _times[k];
                if (timeSeconds - start > bestSpan) break;   // cannot win
                if (_maxSpanSeconds >= 0.0 && timeSeconds - start > _maxSpanSeconds + 1e-9) break;
                CaptureEvent entry = _events[k];
                if (!entry.EndSeconds.HasValue) continue;
                if (entry.EndSeconds.Value < timeSeconds) continue;
                double span = entry.EndSeconds.Value - start;
                if (span < bestSpan) { bestSpan = span; containing = entry; }
            }
            return containing ?? Nearest(timeSeconds);
        }

        /// <summary>Case-insensitive substring search over labels, in time
        /// order. A blank needle finds nothing.</summary>
        public List<CaptureEvent> Search(string text)
        {
            var result = new List<CaptureEvent>();
            if (string.IsNullOrWhiteSpace(text)) return result;
            string needle = text.Trim().ToLowerInvariant();
            foreach (CaptureEvent entry in _events)
            {
                if (entry.Label != null && entry.Label.ToLowerInvariant().Contains(needle))
                {
                    result.Add(entry);
                }
            }
            return result;
        }

        /// <summary>START-based histogram for the timeline lane: bin i covers
        /// [from + i*w, from + (i+1)*w) with w = (to-from)/bins, and the LAST
        /// bin is CLOSED at to (an event exactly at the window end counts).</summary>
        public int[] Density(double fromSeconds, double toSeconds, int bins)
        {
            if (bins < 1)
            {
                throw new ArgumentOutOfRangeException("bins", "Bin count must be at least 1.");
            }
            if (double.IsNaN(fromSeconds) || double.IsNaN(toSeconds) || toSeconds <= fromSeconds)
            {
                throw new ArgumentException("The density window must be a positive time span.");
            }
            var counts = new int[bins];
            double width = (toSeconds - fromSeconds) / bins;
            int hi = UpperBound(toSeconds);
            for (int i = LowerBound(fromSeconds); i < hi; i++)
            {
                int bin = (int)((_times[i] - fromSeconds) / width);
                if (bin >= bins) bin = bins - 1;   // the event exactly at `to`
                if (bin < 0) bin = 0;              // FP guard for the event at `from`
                counts[bin]++;
            }
            return counts;
        }

        /// <summary>The one-line status summary, e.g. "7 events · decode 2 · error 1".</summary>
        public string Summary()
        {
            if (_events.Count == 0) return "no events";
            var parts = new List<string>();
            foreach (string kind in Kinds)
            {
                parts.Add(kind + " " + CountOfKind(kind));
            }
            return _events.Count + " events · " + string.Join(" · ", parts.ToArray());
        }

        // ------------------------------------------------------------------
        // internals
        // ------------------------------------------------------------------
        private static void AddIndex<TKey>(Dictionary<TKey, List<CaptureEvent>> index,
                                           TKey key, CaptureEvent entry)
        {
            List<CaptureEvent> list;
            if (!index.TryGetValue(key, out list))
            {
                list = new List<CaptureEvent>();
                index[key] = list;
            }
            list.Add(entry);
        }

        private static List<string> SortedKeys(Dictionary<string, List<CaptureEvent>> index)
        {
            var keys = new List<string>(index.Keys);
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        /// <summary>First index with _times[i] >= value.</summary>
        private int LowerBound(double value)
        {
            int lo = 0, hi = _times.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (_times[mid] < value) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>First index with _times[i] > value.</summary>
        private int UpperBound(double value)
        {
            int lo = 0, hi = _times.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (_times[mid] <= value) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>R101 (S17a3-06): LowerBound over a time-sorted
        /// CANDIDATE list — the master or any keyed index (all of them are
        /// appended during the walk over the sorted master, so each is
        /// time-sorted). First index with list[i].TimeSeconds >= value.</summary>
        private static int LowerBoundIn(List<CaptureEvent> list, double value)
        {
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (list[mid].TimeSeconds < value) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        /// <summary>R101 (S17a3-06): UpperBound over a time-sorted
        /// candidate list. First index with list[i].TimeSeconds > value.</summary>
        private static int UpperBoundIn(List<CaptureEvent> list, double value)
        {
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (list[mid].TimeSeconds <= value) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
    }
}
