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
            public readonly List<CaptureEvent> Events = new List<CaptureEvent>();
        }

        private readonly DecodedGateCondition _start;
        private readonly DecodedGateCondition _end;
        private readonly double _rate;
        private readonly List<Run> _runs = new List<Run>();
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
            Run run = null;
            foreach (Run candidate in _runs)
            {
                if (candidate.Source == entry.Source && candidate.Lane == entry.Lane
                    && candidate.Frame == entry.FrameGroup)
                {
                    run = candidate;
                    break;
                }
            }
            if (run == null)
            {
                run = new Run { Source = entry.Source, Lane = entry.Lane, Frame = entry.FrameGroup };
                _runs.Add(run);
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
                    EndSeconds = entry.EndSeconds.Value });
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
                (long)Math.Ceiling(match.EndSeconds * _rate - 1e-7) + 1L);
            return true;
        }
    }
}
