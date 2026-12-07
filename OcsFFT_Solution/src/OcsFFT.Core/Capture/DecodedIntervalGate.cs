// Host-side LA display/record interval decision. Not a hardware trigger.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Incremental byte-condition matcher over chronological decoded events.
    /// The acquisition/decoder caller must feed EVERY event in order, call Gap
    /// at each known discontinuity, and stop rather than skip an evicted input
    /// window. It must not feed a rolling, lossy UI decode table.</summary>
    public sealed class DecodedIntervalGate
    {
        private sealed class Run
        {
            public string Source;
            public string Frame;
            public int Lane;
            public double LastFeedSeconds;
            public readonly List<CaptureEvent> Events = new List<CaptureEvent>();
        }

        private readonly DecodedGateCondition _start;
        private readonly DecodedGateCondition _end;
        private readonly double _rate;
        // F-29 keyed the scratch runs by (lane, source, frame group) so an
        // interleaved A/B/A stream keeps every group's partial sequence.
        // v14 bounds the same state from the other side: 100k distinct
        // single-byte CS frames must not grow the map without limit. Both
        // laws hold when the per-frame map is BOUNDED (LRU eviction) and
        // "active stream" counts DISTINCT (lane, source) streams, not
        // frame contexts — one SPI bus, one active stream, many frames.
        private const int MaxFrameContexts = 8;
        private readonly Dictionary<string, Run> _runs = new Dictionary<string, Run>();
        public int ActiveStreamCount
        {
            get
            {
                var streams = new HashSet<string>(StringComparer.Ordinal);
                foreach (Run run in _runs.Values)
                    streams.Add(run.Lane.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + ":" + run.Source);
                return streams.Count;
            }
        }
        private readonly int _keep;

        public ProtocolMatch StartMatch { get; private set; }
        public ProtocolMatch EndMatch { get; private set; }
        public long StartSample { get; private set; }
        public long EndExclusiveSample { get; private set; }
        public bool Started { get { return StartMatch != null; } }
        public bool Complete { get { return EndMatch != null; } }
        public bool RequiresEnd { get { return _end != null; } }

        public DecodedIntervalGate(ProtocolPattern start, ProtocolPattern end, double sampleRateHz)
            : this(DecodedGateCondition.FromBytes(start),
                end == null ? null : DecodedGateCondition.FromBytes(end), sampleRateHz)
        {
        }

        public DecodedIntervalGate(DecodedGateCondition start, DecodedGateCondition end, double sampleRateHz)
        {
            if (start == null) throw new ArgumentNullException("start");
            if (sampleRateHz <= 0 || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");
            _start = start;
            _end = end;
            _rate = sampleRateHz;
            _keep = Math.Max(start.Bytes == null ? 1 : start.Bytes.Bytes.Length,
                end == null || end.Bytes == null ? 1 : end.Bytes.Bytes.Length) + 2;
        }

        /// <summary>A seam breaks byte sequences, but not an already opened
        /// raw recording interval. The raw record separately owns its seam and
        /// measured/unknown gap length.</summary>
        public void Gap()
        {
            _runs.Clear();
        }

        /// <summary>Feed one chronologically ordered, absolute-time decoder event.
        /// Other decoder instances and byte streams never combine into one
        /// synthetic word. Returns true only when this event closes the interval.</summary>
        public bool Feed(CaptureEvent entry)
        {
            if (Complete || entry == null || entry.Kind != DecodeEvents.Kind) return false;
            // F-29: the key must carry the frame group, not just lane:source.
            // Two interleaved FrameGroups on the same lane (two devices, one
            // decoder stream) previously wiped each other's partial matches
            // on EVERY event - run.Frame != entry.FrameGroup replaced the
            // stored Run, so an interleaved A/B/A stream never accumulated
            // the bytes its start pattern needed. Keying by all three keeps
            // each group's sequence independent; a closed CS frame cannot
            // reappear chronologically within its own key.
            string key = entry.Lane.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ":" + entry.Source + ":" + (entry.FrameGroup ?? string.Empty);
            Run run;
            if (!_runs.TryGetValue(key, out run) || run.Frame != entry.FrameGroup)
            {
                run = new Run { Source = entry.Source, Lane = entry.Lane, Frame = entry.FrameGroup };
                _runs[key] = run; // a closed CS frame cannot reappear chronologically
            }
            run.LastFeedSeconds = entry.TimeSeconds;
            while (_runs.Count > MaxFrameContexts)
            {
                // Evict the stalest frame context (the one furthest from a
                // possible future match in a chronological feed). Eviction
                // fails closed: a match for that frame is lost, never faked.
                string oldestKey = null;
                double oldestFeed = double.MaxValue;
                foreach (KeyValuePair<string, Run> candidate in _runs)
                {
                    if (string.Equals(candidate.Key, key, StringComparison.Ordinal)) continue;
                    if (candidate.Value.LastFeedSeconds < oldestFeed)
                    {
                        oldestFeed = candidate.Value.LastFeedSeconds;
                        oldestKey = candidate.Key;
                    }
                }
                if (oldestKey == null) break;   // only the fresh entry remains
                _runs.Remove(oldestKey);
            }
            run.Events.Add(entry);
            if (run.Events.Count > _keep) run.Events.RemoveAt(0);
            DecodedGateCondition condition = Started ? _end : _start;
            if (condition == null) return false;
            ProtocolPattern pattern = condition.Bytes;
            if (pattern == null)
            {
                if (!condition.Matches(entry)) return false;
                return Accept(new ProtocolMatch { StartSeconds = entry.TimeSeconds,
                    EndSeconds = entry.EndSeconds ?? entry.TimeSeconds,
                    EndIsExclusive = entry.EndIsExclusive });
            }
            if (!string.IsNullOrEmpty(pattern.Source) && pattern.Source != entry.Source) return false;
            // Reuse the established parser, temporal wall and scoped matching
            // rules. A short independent event capture is enough: real seams
            // are handled by Gap, not invented by this event-only window.
            var capture = new UnifiedCapture();
            foreach (CaptureEvent item in run.Events) capture.Events.Add(item);
            var database = new EventDatabase(capture);
            List<ProtocolMatch> matches = ProtocolMatcher.Find(database,
                new ProtocolPattern { Bytes = pattern.Bytes, Source = entry.Source });
            foreach (ProtocolMatch match in matches)
                if (Accept(match)) return true;
            return false;
        }

        private bool Accept(ProtocolMatch match)
        {
            if (!Started)
            {
                StartMatch = match;
                StartSample = Math.Max(0L, (long)Math.Floor(match.StartSeconds * _rate + 1e-7));
                return false;
            }
            // A following byte may begin EXACTLY where the start byte ends
            // (the self-test does this across a known gap). Double addition
            // can make 0.012 + 0.001 slightly greater than 0.013; reject
            // actual overlap, not a rounding artifact at the shared edge.
            if (match.StartSeconds + 1e-7 / _rate < StartMatch.EndSeconds) return false;
            EndMatch = match;
            EndExclusiveSample = Math.Max(StartSample + 1L,
                (long)Math.Ceiling(match.EndSeconds * _rate - 1e-7)
                    + (match.EndIsExclusive ? 0L : 1L));
            return true;
        }
    }
}
