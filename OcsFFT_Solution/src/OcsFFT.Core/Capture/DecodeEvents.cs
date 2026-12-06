// =====================================================================
// ENF OcsFFT — Core / Capture / DecodeEvents.cs
// ---------------------------------------------------------------------------
// Epoch 1.2: the decoder -> event adapter. Protocol decoders already
// produce rows (table) and annotations (lane overlays); this adapter turns
// a DecoderResult into typed CaptureEvents so decoded traffic lands in
// the same searchable database as triggers, measurements and user notes.
//
// Mapping (nothing is lost):
//   * row start/end  -> event time / optional span end (EndSeconds only
//     when the row actually spans time);
//   * row kind       -> event SOURCE ("uart-rx", "spi-mosi", ... — finer
//     than the protocol name, so rx/tx and mosi/miso stay separable in
//     queries); the `source` argument is only the fallback for blank kinds;
//     R103 (S17b-02): a row's STREAM, when set, OVERRIDES the kind — I2C's
//     address+data rows are ONE byte stream ("i2c"), not two sources (the
//     matcher's run must not break at the address->data boundary);
//   * row text       -> event label;
//   * annotation lane -> event lane, paired by EXACT start time (rows and
//     annotations are emitted together by every decoder, so the starts
//     match bit-for-bit; rows without a partner keep lane -1);
//   * event kind is always "decode"; a FAILED decode (DecoderResult.Error)
//     produces an empty list — a failed decode indexes nothing, honestly.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Turn protocol decoder output into typed capture events.</summary>
    public static class DecodeEvents
    {
        /// <summary>The event kind every decoded row becomes.</summary>
        public const string Kind = "decode";

        /// <summary>
        /// Convert a decode result into events (time order, no capture
        /// attached). A failed decode returns an empty list.
        /// </summary>
        public static List<CaptureEvent> FromDecoderResult(string source, DecoderResult result)
        {
            return FromDecoderResult(source, result, null);
        }

        /// <summary>Convert rows while assigning an optional caller-owned frame
        /// scope. Distinct decoder results in the same capture need distinct
        /// scopes; null retains the historical source-based scope. The event
        /// Source itself is not changed.</summary>
        public static List<CaptureEvent> FromDecoderResult(string source, DecoderResult result,
            string frameScope)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                throw new ArgumentException("Decoder source name must not be blank.");
            }
            if (result == null) throw new ArgumentNullException("result");
            if (frameScope != null && string.IsNullOrWhiteSpace(frameScope))
                throw new ArgumentException("Frame scope must not be blank.");
            string frameOwner = frameScope ?? source;
            var events = new List<CaptureEvent>();
            if (result.Error != null) return events;   // failed decode: nothing to index

            var laneByStart = new Dictionary<double, int>();
            foreach (DecoderAnnotation annotation in result.Annotations)
            {
                if (annotation == null || laneByStart.ContainsKey(annotation.StartSeconds)) continue;
                laneByStart[annotation.StartSeconds] = annotation.Lane;
            }

            foreach (DecoderRow row in result.Rows)
            {
                if (row == null) continue;
                // A malformed end used to collapse into the same null used by
                // a legitimate point event. That made a suspect decoder row
                // searchable as a verified byte. Preserve the row visibly but
                // mark its timing uncertain; an open +Infinity end stays open.
                bool invalidEnd = double.IsNaN(row.EndSeconds) || double.IsInfinity(row.EndSeconds)
                    || row.EndSeconds < row.StartSeconds;
                double? frameStart = row.TransactionStartSeconds;
                // Only an observed, finite, non-negative assertion at or
                // before the row can provide an explicit frame identity.
                bool invalidFrame = frameStart.HasValue && (double.IsNaN(frameStart.Value)
                    || double.IsInfinity(frameStart.Value) || frameStart.Value < 0.0
                    || frameStart.Value > row.StartSeconds);
                string label = row.Text;
                if (invalidEnd) label += " [uncertain: decoder end="
                    + row.EndSeconds.ToString("R", CultureInfo.InvariantCulture) + "]";
                if (invalidFrame) label += " [uncertain: decoder frame start="
                    + frameStart.Value.ToString("R", CultureInfo.InvariantCulture) + "]";
                var entry = new CaptureEvent
                {
                    TimeSeconds = row.StartSeconds,
                    Kind = Kind,
                    // R103 (S17b-02): the STREAM overrides the kind as the
                    // event source — I2C's address and data bytes are ONE
                    // physical byte stream (a pattern spanning address +
                    // data must match); stream-less rows keep the kind
                    // ("uart-rx"/"spi-mosi" stay separable — the granularity
                    // this mapping was built for).
                    Source = row.Stream ?? (string.IsNullOrWhiteSpace(row.Kind) ? source : row.Kind),
                    Label = label,
                    // These decoder row ends already represent the first
                    // sample outside the byte/frame. SPI edge timestamps,
                    // in contrast, are inclusive and retain the +1 law.
                    // R748 (LA logic audit L4): the three ERROR kinds end on
                    // a COUNT, not on an observed sample index.
                    //   dmx-error  ends at failStart + failLength
                    //              (DmxDecoder builds failLength = run.Length,
                    //               and run.Length = j - i is a count)
                    //   nec-error  ends at run.Start + run.Length  (same law)
                    //   error      ends at UartByte.EndSample = start + bits*spb,
                    //              or at LowRun.End = first sample PAST the run
                    //              (LIN/Modbus ASCII/RTU and 1-Wire all use it)
                    // Leaving them out of this list made every error row
                    // claim ONE sample the wire never carried: the recorded
                    // interval overran the failure by exactly one sample, so
                    // a "does anything cover this sample?" query answered YES
                    // on the first idle sample after a failure.
                    //
                    // ps2-desync, activity and note stay INCLUSIVE on
                    // purpose -- their ends really are observed sample
                    // indices (lastSkipped edge, LastEdgeSample, n-1).
                    EndIsExclusive = row.Kind == "dmx-error" || row.Kind == "nec-error"
                        || row.Kind == "error"
                        || row.Kind == "uart-rx" || row.Kind == "uart-tx"
                        || row.Kind == "rtu" || row.Kind == "rtu-tx"
                        || row.Kind == "ascii" || row.Kind == "ascii-tx"
                        || row.Kind == "lin" || row.Kind == "can" || row.Kind == "canfd"
                        || row.Kind == "bus" || row.Stream == "i2c"
                        || row.Kind == "ps2-byte" || row.Kind == "i2s-word"
                        || row.Kind == "jtag-ir" || row.Kind == "jtag-dr"
                        || row.Kind == "jtag-reset" || row.Kind == "jtag-resync"
                        || row.Kind == "dmx-frame" || row.Kind == "dmx-slot"
                        || row.Kind == "smbus" || row.Kind == "smbus-empty"
                        || row.Kind == "smbus-unrecognized"
                        || row.Kind == "nec-frame" || row.Kind == "nec-repeat"
                        || (source == "1-Wire" && (row.Kind == "reset" || row.Kind == "byte")),
                    // Scope the actually observed CS assertion to this caller's
                    // decoder result, not to an estimated bit boundary. An
                    // explicit scope keeps multiple instances apart even when
                    // their human-readable source and CS timestamps coincide.
                    FrameGroup = frameStart.HasValue && !invalidFrame
                        ? frameOwner.Length.ToString(CultureInfo.InvariantCulture) + ":" + frameOwner
                            + "@" + frameStart.Value.ToString("R", CultureInfo.InvariantCulture)
                        : null
                };
                if (row.EndSeconds > row.StartSeconds)
                {
                    entry.EndSeconds = row.EndSeconds;
                }
                int lane;
                if (row.Lane >= 0)
                {
                    // R81 (S17a4-01, his V2 audit): the row carries its OWN
                    // lane. The map below is keyed by the EXACT StartSeconds
                    // double, first-wins — in full-duplex SPI the MOSI and
                    // MISO bytes share one StartSeconds and every MISO row
                    // collapsed onto the FIRST lane (the lane axis lied,
                    // lane-scoped queries returned both streams, and the
                    // matcher's verdict named the wrong lane for MISO).
                    entry.Lane = row.Lane;
                }
                else if (laneByStart.TryGetValue(row.StartSeconds, out lane))
                {
                    entry.Lane = lane;
                }
                events.Add(entry);
            }
            return events;
        }

        /// <summary>
        /// Convert and append a decode result to a capture (sorted inserts;
        /// lane associations carried over). Returns how many events were added.
        /// </summary>
        public static int AddTo(UnifiedCapture capture, string source, DecoderResult result)
        {
            return AddTo(capture, source, result, null);
        }

        /// <summary>Append with an optional caller-owned frame scope. Supply a
        /// distinct scope for each decoder result sharing the same capture;
        /// null keeps the original source-based grouping behavior.</summary>
        public static int AddTo(UnifiedCapture capture, string source, DecoderResult result,
            string frameScope)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            List<CaptureEvent> incoming = FromDecoderResult(source, result, frameScope);
            if (incoming.Count == 0) return 0;
            bool incomingOrdered;
            if (CanMerge(capture.Events, incoming, out incomingOrdered))
            {
                // The decoder may emit an entire MOSI track before MISO.
                // Repeated sorted insertion then shifts the same tail for
                // every event. A stable batch merge retains EVERY event and
                // exactly preserves existing-first and arrival-order ties.
                // The UI can already supply chronological rows: do not sort
                // them again, and append whole batches after the existing tail.
                List<CaptureEvent> sorted = incomingOrdered
                    ? incoming : incoming.OrderBy(e => e.TimeSeconds).ToList();
                if (capture.Events.Count == 0
                    || capture.Events[capture.Events.Count - 1].TimeSeconds <= sorted[0].TimeSeconds)
                {
                    capture.Events.AddRange(sorted);
                    return incoming.Count;
                }
                var merged = new List<CaptureEvent>(capture.Events.Count + sorted.Count);
                int oldIndex = 0, newIndex = 0;
                while (oldIndex < capture.Events.Count && newIndex < sorted.Count)
                {
                    if (capture.Events[oldIndex].TimeSeconds <= sorted[newIndex].TimeSeconds)
                        merged.Add(capture.Events[oldIndex++]);
                    else merged.Add(sorted[newIndex++]);
                }
                while (oldIndex < capture.Events.Count) merged.Add(capture.Events[oldIndex++]);
                while (newIndex < sorted.Count) merged.Add(sorted[newIndex++]);
                // Keep the public list identity; existing event objects also
                // remain the very same instances.
                capture.Events.Clear();
                capture.Events.AddRange(merged);
                return incoming.Count;
            }

            // Public callers can hand-edit the existing list or provide an
            // invalid row. Preserve historical insertion, validation, error
            // and partial-insertion behavior instead of silently repairing it.
            int added = 0;
            foreach (CaptureEvent entry in incoming)
            {
                CaptureEvent stored;
                if (entry.EndSeconds.HasValue)
                {
                    stored = capture.AddSpanEvent(entry.TimeSeconds, entry.EndSeconds.Value,
                                                  entry.Kind, entry.Source, entry.Label);
                }
                else
                {
                    stored = capture.AddEvent(entry.TimeSeconds, entry.Kind, entry.Source, entry.Label);
                }
                stored.Lane = entry.Lane;
                stored.FrameGroup = entry.FrameGroup;
                stored.EndIsExclusive = entry.EndIsExclusive;
                added++;
            }
            return added;
        }

        private static bool CanMerge(List<CaptureEvent> existing, List<CaptureEvent> incoming,
            out bool incomingOrdered)
        {
            incomingOrdered = true;
            if (existing == null) return false;
            double last = double.NegativeInfinity;
            foreach (CaptureEvent entry in existing)
            {
                if (entry == null || double.IsNaN(entry.TimeSeconds)
                    || double.IsInfinity(entry.TimeSeconds) || entry.TimeSeconds < last) return false;
                last = entry.TimeSeconds;
            }
            double incomingLast = double.NegativeInfinity;
            foreach (CaptureEvent entry in incoming)
            {
                if (entry == null || double.IsNaN(entry.TimeSeconds) || double.IsInfinity(entry.TimeSeconds)
                    || entry.TimeSeconds < 0.0 || string.IsNullOrWhiteSpace(entry.Kind)
                    || (entry.EndSeconds.HasValue && (double.IsNaN(entry.EndSeconds.Value)
                        || entry.EndSeconds.Value < entry.TimeSeconds))) return false;
                if (entry.TimeSeconds < incomingLast) incomingOrdered = false;
                incomingLast = entry.TimeSeconds;
            }
            return true;
        }
    }
}
