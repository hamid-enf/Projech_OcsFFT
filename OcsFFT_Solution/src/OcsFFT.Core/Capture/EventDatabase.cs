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
//   * two window semantics, both documented and both tested:
//       - Between(from, to): events whose START lies in the CLOSED window
//         (binary search — the hot path);
//       - Intersecting(from, to): events whose span [start..end] overlaps
//         the window, touching included (a linear pass — spans that
//         STARTED before the view must still render inside it);
//   * Density(): a start-based histogram for the timeline lane, with the
//     LAST bin closed so an event exactly at the window end is counted;
//   * the database is a VIEW: it trusts the capture's own Validate(); it
//     never mutates the capture.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>The indexed, queryable event view over one capture.</summary>
    public sealed class EventDatabase
    {
        private readonly List<CaptureEvent> _events;   // master, time-sorted (stable)
        private readonly double[] _times;              // parallel start times (binary search)
        private readonly double _maxSpanSeconds;       // R46 (S10b-06): the longest span — Intersecting's lookback bound
        private readonly Dictionary<string, List<CaptureEvent>> _byKind;
        private readonly Dictionary<string, List<CaptureEvent>> _bySource;
        private readonly Dictionary<int, List<CaptureEvent>> _byLane;
        private readonly Dictionary<int, List<CaptureEvent>> _byChannel;

        /// <summary>Index a capture: its events + its annotations (as virtual events).</summary>
        public EventDatabase(UnifiedCapture capture)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            _events = new List<CaptureEvent>();
            if (capture.Events != null)
            {
                foreach (CaptureEvent entry in capture.Events)
                {
                    if (entry != null) _events.Add(entry);
                }
            }
            if (capture.Annotations != null)
            {
                foreach (CaptureAnnotation point in capture.Annotations.Points)
                {
                    if (point == null) continue;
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

        /// <summary>Total indexed events (stored events + virtual annotations).</summary>
        public int Count
        {
            get { return _events.Count; }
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
            double from = fromSeconds.HasValue ? fromSeconds.Value : double.NegativeInfinity;
            double to = toSeconds.HasValue ? toSeconds.Value : double.PositiveInfinity;
            if (from > to) return result;
            foreach (CaptureEvent entry in candidates)
            {
                if (kind != null && entry.Kind != kind) continue;
                if (source != null && entry.Source != source) continue;
                if (lane.HasValue && entry.Lane != lane.Value) continue;
                if (channel.HasValue && entry.Channel != channel.Value) continue;
                if (entry.TimeSeconds < from || entry.TimeSeconds > to) continue;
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
    }
}
