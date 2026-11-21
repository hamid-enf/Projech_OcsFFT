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

        private readonly ProtocolPattern _start;
        private readonly ProtocolPattern _end;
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
        {
            if (start == null || start.Validate() != null) throw new ArgumentException("A valid start byte condition is required.", "start");
            if (end != null && end.Validate() != null) throw new ArgumentException("Invalid end byte condition.", "end");
            if (sampleRateHz <= 0 || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");
            _start = start;
            _end = end;
            _rate = sampleRateHz;
            _keep = Math.Max(start.Bytes.Length, end == null ? 0 : end.Bytes.Length) + 2;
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
            ProtocolPattern pattern = Started ? _end : _start;
            if (pattern == null || (!string.IsNullOrEmpty(pattern.Source) && pattern.Source != entry.Source))
                return false;
            // Reuse the established parser, temporal wall and scoped matching
            // rules. A short independent event capture is enough: real seams
            // are handled by Gap, not invented by this event-only window.
            var capture = new UnifiedCapture();
            foreach (CaptureEvent item in run.Events) capture.Events.Add(item);
            var database = new EventDatabase(capture);
            List<ProtocolMatch> matches = ProtocolMatcher.Find(database,
                new ProtocolPattern { Bytes = pattern.Bytes, Source = entry.Source });
            foreach (ProtocolMatch match in matches)
            {
                if (!Started)
                {
                    StartMatch = match;
                    StartSample = Math.Max(0L, (long)Math.Floor(match.StartSeconds * _rate));
                    // A start and end on the same event are not a valid pair.
                    return false;
                }
                if (match.StartSeconds <= StartMatch.EndSeconds) continue;
                EndMatch = match;
                EndExclusiveSample = Math.Max(StartSample + 1L,
                    (long)Math.Ceiling(match.EndSeconds * _rate) + 1L);
                return true;
            }
            return false;
        }
    }
}
