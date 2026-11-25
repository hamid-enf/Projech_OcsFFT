// =====================================================================
// ENF OcsFFT — Core / Capture / UnifiedCapture.cs
// ---------------------------------------------------------------------------
// Epoch 1.1: the UNIFIED CAPTURE MODEL — one object that carries analog
// channels AND digital groups simultaneously (mixed-signal), with
// metadata, annotations and the EVENT HOOK (the Epoch-1.2 substrate).
// This is keystone #1 of the platform plan: events, correlation, session
// files and even the STM32H7 data layout encode what a Capture IS — so
// the model is designed BEFORE the wire protocol that will carry it.
//
// Design rules (the platform doctrine, ROADMAP.md §2):
//   * every block carries its OWN sample rate — a mixed-rate capture
//     (analog @ 48 kS/s, digital @ 1 MS/s) is honest, not forced;
//   * blocks are non-empty; a capture with ZERO blocks is legal (a
//     metadata-only capture — the session container will use that);
//   * channel/group names are UNIQUE across the whole capture (UI and
//     search key on names; duplicates would be silent bugs later);
//   * the event list is typed and kept time-sorted (stable for equal
//     times), but deliberately DUMB in 1.1 — the database/timeline is
//     Epoch 1.2; this is only the hook every consumer can rely on;
//   * R98 (1.2): events may be SPANS — an optional EndSeconds turns a
//     point into [TimeSeconds..EndSeconds] (protocol frames, regions);
//     points stay points, and the file-format change is additive;
//   * bridges to the v1 models (CaptureData / LogicCapture) share the
//     sample arrays — migration is incremental, nothing copies;
//   * honest errors: Validate() returns a plain-language message (the
//     CaptureAnnotations pattern), never silent defaults.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One analog channel of a unified capture (volts at the probe tip).</summary>
    public sealed class AnalogChannel
    {
        public string Name;
        public double[] Samples;
        public double SampleRateHz;
        /// <summary>Probe / engineering scale (x1, x10, ...; display multiplies by this).</summary>
        public double ProbeScale = 1.0;
        /// <summary>Engineering unit label ("V" default — the unit-engine hook).</summary>
        public string Unit = "V";
    }

    /// <summary>One digital group: packed lane words (bit 0 = lane 0).</summary>
    public sealed class DigitalGroup
    {
        public string Name;
        public uint[] Words;
        public int LaneCount;
        public double SampleRateHz;
        /// <summary>Sample indices where a new continuous segment starts.
        /// A seam marks unknown continuity, not its missing duration. Nonempty
        /// arrays are persisted in checksum-protected unified schema v3.</summary>
        public int[] SegmentStarts;
    }

    /// <summary>One typed event on the capture timeline (the Epoch-1.2 substrate).</summary>
    public sealed class CaptureEvent
    {
        public double TimeSeconds;
        /// <summary>Span end in seconds (null = a point event). When set the event
        /// covers [TimeSeconds..EndSeconds] — a protocol frame, a region, a violation
        /// window. R98; the file key "end" is additive, schema stays 2.</summary>
        public double? EndSeconds;
        /// <summary>In-memory decoder metadata: EndSeconds is the first
        /// sample AFTER the word, not the last observed edge. Not a session
        /// serialization change; ordinary timeline spans are unchanged.</summary>
        public bool EndIsExclusive;
        /// <summary>"trigger" | "decode" | "measurement" | "annotation" | "error" | "user" (extensible).</summary>
        public string Kind;
        /// <summary>What produced it ("uart", "spi", "user", ...).</summary>
        public string Source;
        /// <summary>Human-readable text.</summary>
        public string Label;
        /// <summary>Optional observed protocol transaction identity. Null is
        /// legacy/unknown, not evidence of a shared transaction.</summary>
        public string FrameGroup;
        /// <summary>Digital lane the event belongs to (-1 = none).</summary>
        public int Lane = -1;
        /// <summary>Analog channel index the event belongs to (-1 = none).</summary>
        public int Channel = -1;
    }

    /// <summary>
    /// The multi-domain capture: analog channels + digital groups + metadata
    /// + annotations + events. Immutable by convention after save/load.
    /// </summary>
    public sealed class UnifiedCapture
    {
        public DateTime CreatedUtc;
        public string SourceType = "";
        public Dictionary<string, object> SourceParams = new Dictionary<string, object>();
        public List<AnalogChannel> Analog = new List<AnalogChannel>();
        public List<DigitalGroup> Digital = new List<DigitalGroup>();
        /// <summary>Points/regions (null when absent — the v1 rule).</summary>
        public CaptureAnnotations Annotations;
        /// <summary>Time-sorted typed events (never null).</summary>
        public List<CaptureEvent> Events = new List<CaptureEvent>();
        /// <summary>How this capture was triggered (human-readable; null = unknown).</summary>
        public string TriggerDescription;
        /// <summary>Free-text operator notes.</summary>
        public string Notes;

        // The unified v2/v3 wire format has no analog-channel owner for
        // these v1-only integrity facts. Preserve them in memory for an
        // unchanged one-channel wrapper; never silently serialize them away.
        private AnalogChannel _v1Analog;
        private double[] _v1Samples;
        private double _v1Rate;
        private bool _v1Interrupted;
        private bool _v1Recovered;
        private bool _v1HasReportedLoss;
        private AcquisitionProvenance _v1Provenance;
        // Immutable CaptureGap objects in a private array: never expose this
        // array, since public raw/typed metadata can be edited after wrapping.
        private CaptureGap[] _v1Gaps;
        private long _v1GapTotal;
        private bool _v1GapTruncated;

        /// <summary>True only for an in-memory wrapper created from v1 analog.</summary>
        public bool HasV1AnalogOrigin { get { return _v1Analog != null; } }
        /// <summary>True for a known v1 interrupted prefix; false does not prove continuity.</summary>
        public bool V1Interrupted { get { return _v1Interrupted; } }
        /// <summary>V1 placeholder samples were not checksum-verified.</summary>
        public bool V1Recovered { get { return _v1Recovered; } }
        /// <summary>True if the original v1 data reported a gap or a truncated ledger.</summary>
        public bool V1HasReportedLoss { get { return _v1HasReportedLoss; } }
        /// <summary>V1 acquisition provenance, or null when absent/unknown.</summary>
        public AcquisitionProvenance V1Provenance { get { return _v1Provenance; } }
        internal bool HasUnserializableV1Integrity
        {
            get
            {
                // The original declaration is sticky. SourceParams is public
                // and may have acquired a new or malformed ledger after the
                // wrap, so recheck it before either projection or v2/v3 save.
                if (_v1Interrupted || _v1Recovered || _v1HasReportedLoss || _v1Provenance != null)
                    return true;
                if (_v1Analog == null || SourceParams == null) return false;
                if (_v1Samples == null)
                    return SourceParams.ContainsKey("gaps") || SourceParams.ContainsKey("gaps_total_missing")
                        || SourceParams.ContainsKey("gaps_truncated");
                try
                {
                    long total;
                    bool truncated;
                    CaptureGap[] gaps = CaptureFile.ParseGaps(SourceParams, _v1Samples.Length, out total, out truncated);
                    return gaps.Length != 0 || total != 0 || truncated;
                }
                catch (System.IO.InvalidDataException) { return true; }
            }
        }

        /// <summary>The primary rate: first analog channel, else first digital group, else 0.</summary>
        public double PrimarySampleRateHz
        {
            get
            {
                if (Analog.Count > 0) return Analog[0].SampleRateHz;
                if (Digital.Count > 0) return Digital[0].SampleRateHz;
                return 0.0;
            }
        }

        /// <summary>The longest block duration in seconds (0 for an empty capture).</summary>
        public double DurationSeconds
        {
            get
            {
                double best = 0.0;
                foreach (AnalogChannel channel in Analog)
                {
                    if (channel.SampleRateHz > 0)
                    {
                        best = Math.Max(best, channel.Samples.Length / channel.SampleRateHz);
                    }
                }
                foreach (DigitalGroup group in Digital)
                {
                    if (group.SampleRateHz > 0)
                    {
                        best = Math.Max(best, group.Words.Length / group.SampleRateHz);
                    }
                }
                return best;
            }
        }

        /// <summary>
        /// Add a validated event, keeping the list time-sorted (stable for
        /// equal times — arrival order is preserved). Returns the event.
        /// </summary>
        public CaptureEvent AddEvent(double timeSeconds, string kind, string source, string label)
        {
            if (double.IsNaN(timeSeconds) || double.IsInfinity(timeSeconds) || timeSeconds < 0.0)
            {
                // R101 (S17a3-06): the finite time law (see Validate) — the
                // insertion door and the validation door must agree, else a
                // legal insertion builds a capture that fails its own
                // Validate (the round-trip law).
                throw new ValidationError("Event time must be a finite, non-negative number of seconds.");
            }
            if (string.IsNullOrWhiteSpace(kind))
            {
                throw new ValidationError("Event kind must not be blank.");
            }
            var entry = new CaptureEvent
            {
                TimeSeconds = timeSeconds,
                Kind = kind,
                Source = source ?? "",
                Label = label ?? ""
            };
            InsertSorted(entry);
            return entry;
        }

        /// <summary>
        /// Add a validated SPAN event [startSeconds..endSeconds] (a protocol
        /// frame, a region, a violation window). Same sorting rules as
        /// AddEvent. Returns the event.
        /// </summary>
        public CaptureEvent AddSpanEvent(double startSeconds, double endSeconds, string kind, string source, string label)
        {
            if (double.IsNaN(startSeconds) || double.IsInfinity(startSeconds) || startSeconds < 0.0)
            {
                // R101 (S17a3-06): the finite time law (see Validate) — the
                // insertion door and the validation door must agree. The END
                // may stay +Inf: an open span is legal (the predicate is
                // coherent with it; the cost is R46's honest degenerate
                // lookback).
                throw new ValidationError("Event time must be a finite, non-negative number of seconds.");
            }
            if (double.IsNaN(endSeconds) || endSeconds < startSeconds)
            {
                throw new ValidationError("A span event must end at or after its start.");
            }
            if (string.IsNullOrWhiteSpace(kind))
            {
                throw new ValidationError("Event kind must not be blank.");
            }
            var entry = new CaptureEvent
            {
                TimeSeconds = startSeconds,
                EndSeconds = endSeconds,
                Kind = kind,
                Source = source ?? "",
                Label = label ?? ""
            };
            InsertSorted(entry);
            return entry;
        }

        /// <summary>Insert keeping the list time-sorted, stable for equal times.</summary>
        private void InsertSorted(CaptureEvent entry)
        {
            int index = Events.Count;
            while (index > 0 && Events[index - 1].TimeSeconds > entry.TimeSeconds)
            {
                index--;
            }
            Events.Insert(index, entry);
        }

        /// <summary>The events inside [fromSeconds, toSeconds] (closed interval, in order).</summary>
        public List<CaptureEvent> EventsBetween(double fromSeconds, double toSeconds)
        {
            var result = new List<CaptureEvent>();
            foreach (CaptureEvent entry in Events)
            {
                if (entry.TimeSeconds >= fromSeconds && entry.TimeSeconds <= toSeconds)
                {
                    result.Add(entry);
                }
            }
            return result;
        }

        /// <summary>Model validation: null when valid, a plain-language message otherwise.</summary>
        public string Validate()
        {
            if (Analog == null || Digital == null || Events == null)
            {
                return "The capture's Analog/Digital/Events lists must not be null.";
            }
            var names = new HashSet<string>();
            foreach (AnalogChannel channel in Analog)
            {
                if (channel == null) return "An analog channel entry is null.";
                if (string.IsNullOrWhiteSpace(channel.Name))
                {
                    return "Every analog channel needs a name.";
                }
                if (!names.Add(channel.Name))
                {
                    return "Channel/group names must be unique: '" + channel.Name + "' is used twice.";
                }
                if (channel.Samples == null || channel.Samples.Length == 0)
                {
                    return "Analog channel '" + channel.Name + "' needs at least one sample.";
                }
                if (double.IsNaN(channel.SampleRateHz) || double.IsInfinity(channel.SampleRateHz)
                    || channel.SampleRateHz <= 0)
                {
                    return "Analog channel '" + channel.Name + "' needs a positive sample rate.";
                }
                if (double.IsNaN(channel.ProbeScale) || double.IsInfinity(channel.ProbeScale)
                    || channel.ProbeScale <= 0)
                {
                    return "Analog channel '" + channel.Name + "' needs a positive probe scale.";
                }
                if (string.IsNullOrWhiteSpace(channel.Unit))
                {
                    return "Analog channel '" + channel.Name + "' needs a unit label.";
                }
                if (channel.Samples.Length > CaptureFile.MaxSamples)
                {
                    return "Analog channel '" + channel.Name + "' exceeds the " + CaptureFile.MaxSamples
                        + "-sample ceiling.";
                }
            }
            foreach (DigitalGroup group in Digital)
            {
                if (group == null) return "A digital group entry is null.";
                if (string.IsNullOrWhiteSpace(group.Name))
                {
                    return "Every digital group needs a name.";
                }
                if (!names.Add(group.Name))
                {
                    return "Channel/group names must be unique: '" + group.Name + "' is used twice.";
                }
                if (group.Words == null || group.Words.Length == 0)
                {
                    return "Digital group '" + group.Name + "' needs at least one sample.";
                }
                if (group.LaneCount < 1 || group.LaneCount > 32)
                {
                    return "Digital group '" + group.Name + "' lane count must be 1..32 (got "
                        + group.LaneCount + ").";
                }
                if (double.IsNaN(group.SampleRateHz) || double.IsInfinity(group.SampleRateHz)
                    || group.SampleRateHz <= 0)
                {
                    return "Digital group '" + group.Name + "' needs a positive finite sample rate.";
                }
                string segmentProblem = CaptureSegments.Validate(group.SegmentStarts, group.Words.Length);
                if (segmentProblem != null)
                {
                    return "Digital group '" + group.Name + "': " + segmentProblem;
                }
            }
            foreach (CaptureEvent entry in Events)
            {
                if (entry == null) return "An event entry is null.";
                // R101 (S17a3-06, the finite time law — the S17a4-03 shape,
                // events edition): the old arm (`IsNaN || < 0`) let +Inf
                // through — an event that never starts, entering by the
                // public API, riding Count/All/Summary and visible in no
                // window: a phantom in the census. A time is a time only
                // if it is FINITE and non-negative.
                if (double.IsNaN(entry.TimeSeconds) || double.IsInfinity(entry.TimeSeconds)
                    || entry.TimeSeconds < 0.0)
                {
                    return "Event times must be finite, non-negative seconds.";
                }
                if (string.IsNullOrWhiteSpace(entry.Kind))
                {
                    return "Every event needs a kind.";
                }
                if (entry.EndSeconds.HasValue
                    && (double.IsNaN(entry.EndSeconds.Value) || entry.EndSeconds.Value < entry.TimeSeconds))
                {
                    return "Span events must end at or after their start.";
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Bridges to the v1 models (arrays are SHARED, never copied)
        // ------------------------------------------------------------------

        /// <summary>Wrap a v1 analog capture as a one-channel unified capture.</summary>
        public static UnifiedCapture FromAnalog(CaptureData data)
        {
            if (data == null) throw new ArgumentNullException("data");
            var capture = new UnifiedCapture();
            capture.CreatedUtc = data.CreatedUtc;
            capture.SourceType = data.SourceType ?? "";
            // Preserve a typed-only v1 loss declaration in raw metadata. The
            // in-memory wrapper owns the original v1 channel, but v2/v3 do
            // not define an analog owner for that list when serialized.
            if (data.Samples == null)
            {
                if ((data.Gaps != null && data.Gaps.Length != 0) || data.GapsTotalMissing != 0 || data.GapsTruncated)
                    throw new ArgumentException("A typed gap ledger needs its analog sample grid.", "data");
                capture.SourceParams = data.SourceParams ?? new Dictionary<string, object>();
            }
            else capture.SourceParams = CaptureFile.SourceParamsForSave(data);
            if (data.Samples == null)
            {
                // With no sample grid a declared raw ledger cannot be
                // assigned or validated; keep it guarded until resolved.
                capture._v1HasReportedLoss = capture.SourceParams.ContainsKey("gaps")
                    || capture.SourceParams.ContainsKey("gaps_total_missing")
                    || capture.SourceParams.ContainsKey("gaps_truncated");
            }
            else
            {
                long total;
                bool truncated;
                CaptureGap[] gaps = CaptureFile.ParseGaps(capture.SourceParams, data.Samples.Length, out total, out truncated);
                capture._v1Gaps = gaps;
                capture._v1GapTotal = total;
                capture._v1GapTruncated = truncated;
                capture._v1HasReportedLoss = gaps.Length != 0 || total != 0 || truncated;
            }
            capture.Annotations = data.Annotations;
            var channel = new AnalogChannel
            {
                Name = "CH1",
                Samples = data.Samples,
                SampleRateHz = data.SampleRateHz
            };
            capture.Analog.Add(channel);
            capture._v1Analog = channel;
            capture._v1Samples = data.Samples;
            capture._v1Rate = data.SampleRateHz;
            capture._v1Interrupted = data.Interrupted;
            capture._v1Recovered = data.Recovered;
            capture._v1Provenance = data.Provenance;
            return capture;
        }

        // SourceParams is mutable (including nested lists). Compare the
        // CURRENT semantic ledger against the original v1 snapshot so a
        // deletion or alteration cannot silently create a clean projection.
        // This is not atomic against concurrent mutation by another thread.
        private void CheckV1GapSnapshot()
        {
            if (_v1Analog == null) return; // v2/v3 has no v1 analog gap owner
            if (_v1Gaps == null)
            {
                if (_v1HasReportedLoss || (SourceParams != null && (SourceParams.ContainsKey("gaps")
                    || SourceParams.ContainsKey("gaps_total_missing") || SourceParams.ContainsKey("gaps_truncated"))))
                    throw new ValidationError("Cannot project a v1 gap ledger without its original sample grid.");
                return;
            }
            long total;
            bool truncated;
            CaptureGap[] current;
            try { current = CaptureFile.ParseGaps(SourceParams, _v1Samples.Length, out total, out truncated); }
            catch (System.IO.InvalidDataException ex)
            {
                throw new ValidationError("Cannot project invalid v1 gap metadata: " + ex.Message);
            }
            bool same = total == _v1GapTotal && truncated == _v1GapTruncated && current.Length == _v1Gaps.Length;
            for (int i = 0; same && i < current.Length; i++)
                same = current[i].Index == _v1Gaps[i].Index && current[i].Missing == _v1Gaps[i].Missing;
            if (!same)
                throw new ValidationError("The v1 gap ledger changed since wrapping; project an explicitly amended capture instead.");
        }

        /// <summary>Project to the v1 analog model (the FIRST channel; ValidationError when none).
        /// An unchanged v1 wrapper carries its typed gap ledger back. V2/v3
        /// raw metadata is never assigned to a channel by this projection.</summary>
        public CaptureData ToAnalog()
        {
            if (Analog == null || Analog.Count == 0)
            {
                throw new ValidationError("This capture has no analog channels.");
            }
            AnalogChannel channel = Analog[0];
            if (HasUnserializableV1Integrity
                && (Analog.Count != 1 || Digital == null || Digital.Count != 0
                    || !object.ReferenceEquals(channel, _v1Analog)
                    || !object.ReferenceEquals(channel.Samples, _v1Samples)
                    || channel.SampleRateHz != _v1Rate))
                throw new ValidationError("Cannot assign v1 integrity metadata to a changed or multi-channel capture.");
            CheckV1GapSnapshot();
            return new CaptureData
            {
                SampleRateHz = channel.SampleRateHz,
                Samples = channel.Samples,
                CreatedUtc = CreatedUtc,
                SourceType = SourceType,
                SourceParams = SourceParams,
                Annotations = Annotations,
                Interrupted = _v1Interrupted,
                Recovered = _v1Recovered,
                Provenance = _v1Provenance,
                Gaps = _v1Gaps == null ? new CaptureGap[0] : (CaptureGap[])_v1Gaps.Clone(),
                GapsTotalMissing = _v1GapTotal,
                GapsTruncated = _v1GapTruncated,
                SchemaVersion = CaptureFile.SchemaVersion
            };
        }

        /// <summary>Wrap a logic capture as a one-group unified capture.</summary>
        public static UnifiedCapture FromLogic(LogicCapture logic, string groupName)
        {
            if (logic == null) throw new ArgumentNullException("logic");
            var capture = new UnifiedCapture();
            capture.SourceType = "logic";
            capture.Digital.Add(new DigitalGroup
            {
                Name = string.IsNullOrWhiteSpace(groupName) ? "LA" : groupName,
                Words = logic.Words,
                LaneCount = logic.LaneCount,
                SampleRateHz = logic.SampleRateHz,
                SegmentStarts = LogicFilter.BuildSeamIndexArray(logic.SampleCount,
                    logic.SegmentLength, logic.SegmentOffset, logic.SegmentStarts)
            });
            return capture;
        }

        /// <summary>Project to the v1 logic model (the FIRST group; ValidationError when none
        /// or when the group carries more lanes than LogicCapture supports).</summary>
        public LogicCapture ToLogic()
        {
            if (Digital == null || Digital.Count == 0)
            {
                throw new ValidationError("This capture has no digital groups.");
            }
            DigitalGroup group = Digital[0];
            if (group.LaneCount > LogicCapture.MaxLanes)
            {
                throw new ValidationError("Group '" + group.Name + "' carries " + group.LaneCount
                    + " lanes; LogicCapture supports at most " + LogicCapture.MaxLanes + ".");
            }
            return new LogicCapture(group.Words, group.SampleRateHz, group.LaneCount)
            {
                SegmentStarts = group.SegmentStarts == null ? null : (int[])group.SegmentStarts.Clone()
            };
        }
    }
}
