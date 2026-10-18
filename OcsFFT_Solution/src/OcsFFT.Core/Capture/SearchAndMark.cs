// =====================================================================
// ENF OcsFFT - Core / Capture / SearchAndMark.cs
// ---------------------------------------------------------------------------
// R153 (Epoch 4.7): SEARCH & MARK (the S3 gap from the 50-device scan).
// Bench scopes (the Tektronix Search & Mark pattern) mark waveform events
// on their own private list; ours land on the EVENT DATABASE TIMELINE -
// the same substrate the decoders, the CAN bridge and the annotations
// already write to - so every consumer (the timeline lane, the automation
// core, the export path) sees the marks for free.
//
//   * Run: one WaveformRule over one capture channel becomes typed events
//     (kind "search", source "rules", the channel index set, the caller's
//     label or the default). The events enter through capture.AddEvent, so
//     the time-sorted invariant and the .enfcap round-trip are the
//     capture's own, not a new one;
//   * the FindAll 4096 cap is honored (memory honesty on the timeline -
//     a 10M-sample chatter capture must not flood the event list);
//   * EventDatabase.Nearest is the click-to-zoom primitive: clicking the
//     timeline near a mark selects it (already shipped, now it serves
//     marks too);
//   * Clear removes ONLY the marks - decode/measurement/annotation events
//     survive (a search never destroys the user's data).
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Search & Mark: rule hits as events on the capture timeline.</summary>
    public static class SearchAndMark
    {
        /// <summary>The event kind a mark carries (CountOfKind feed).</summary>
        public const string EventKind = "search";

        /// <summary>The event source a mark carries.</summary>
        public const string EventSource = "rules";

        /// <summary>The label used when the caller passes none.</summary>
        public const string DefaultLabel = "waveform rule hit";

        /// <summary>
        /// Run one rule over one analog channel and mark every hit on the
        /// capture's event timeline. The channel's own sample rate fixes
        /// the time scale. Returns the events that were added (capped at
        /// WaveformRules.MaxMatches - the memory-honesty convention).
        /// </summary>
        public static List<CaptureEvent> Run(UnifiedCapture capture, int channelIndex,
            WaveformRule rule, string label)
        {
            bool ignored;
            return Run(capture, channelIndex, rule, label, out ignored);
        }

        /// <summary>R96 (S17a4-06, his catch): the HONEST cap — the same
        /// run with the truncation NAMED: out truncated is true when the
        /// rule fired more times than the 4096-mark budget kept (the old
        /// shape cut silently and the user believed "all of them"; the
        /// cap itself stays — the timeline's memory honesty is a law, the
        /// fix names the cut, never removes the budget). The flag is the
        /// Core law; a UI caller's one-liner hint rides it.</summary>
        public static List<CaptureEvent> Run(UnifiedCapture capture, int channelIndex,
            WaveformRule rule, string label, out bool truncated)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            if (channelIndex < 0 || channelIndex >= capture.Analog.Count)
            {
                throw new ArgumentOutOfRangeException("channelIndex",
                    "the channel index must be 0 <= i < " + capture.Analog.Count
                    + " (got " + channelIndex + ").");
            }
            if (rule == null)
            {
                throw new ArgumentNullException("rule");
            }
            AnalogChannel channel = capture.Analog[channelIndex];
            if (channel.Samples == null || channel.Samples.Length == 0)
            {
                throw new ArgumentException("the capture is empty.");
            }
            if (double.IsNaN(channel.SampleRateHz) || double.IsInfinity(channel.SampleRateHz)
                || channel.SampleRateHz <= 0)
            {
                throw new ArgumentException("the sample rate must be > 0.");
            }
            string text = string.IsNullOrWhiteSpace(label) ? DefaultLabel : label;
            List<WaveformMatch> matches = WaveformRules.FindAll(
                channel.Samples, channel.SampleRateHz, rule,
                0, channel.Samples.Length - 1, out truncated);
            var added = new List<CaptureEvent>(matches.Count);
            foreach (WaveformMatch match in matches)
            {
                CaptureEvent entry = capture.AddEvent(
                    match.TimeSeconds, EventKind, EventSource, text);
                entry.Channel = channelIndex;
                added.Add(entry);
            }
            return added;
        }

        /// <summary>
        /// Remove every mark this class added (kind "search"). Decode,
        /// measurement, annotation and every other event survives - a
        /// search never destroys the user's data. Returns how many marks
        /// were removed.
        /// </summary>
        public static int Clear(UnifiedCapture capture)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            return capture.Events.RemoveAll(
                delegate(CaptureEvent entry) { return entry.Kind == EventKind; });
        }
    }
}
