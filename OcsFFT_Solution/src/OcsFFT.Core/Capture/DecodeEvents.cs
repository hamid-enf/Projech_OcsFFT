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
            if (string.IsNullOrWhiteSpace(source))
            {
                throw new ArgumentException("Decoder source name must not be blank.");
            }
            if (result == null) throw new ArgumentNullException("result");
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
                    Label = row.Text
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
            if (capture == null) throw new ArgumentNullException("capture");
            int added = 0;
            foreach (CaptureEvent entry in FromDecoderResult(source, result))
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
                added++;
            }
            return added;
        }
    }
}
