// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / ManchesterDecoder.cs
// ---------------------------------------------------------------------------
// R177 (decoder wave 2): the Manchester line-code decoder — the L1 tail's
// self-clocking row (the Kingst/sigrok long tail lists it in every
// catalog). One data lane (optionally a second one as tx, the UART
// pattern).
//
// The code (pinned from the primary definitions):
//   * EVERY bit has a transition at its MIDDLE; the direction of that
//     mid-bit transition IS the data. Boundary transitions (at bit
//     starts) carry NO data — they only return the line to the level
//     the next bit's first half needs (they occur exactly when two
//     consecutive bits are EQUAL);
//   * IEEE 802.3 (the Ethernet convention, our default): 0 = a HIGH-to-
//     LOW mid-bit transition, 1 = LOW-to-HIGH.
//   * G.E. Thomas (the 1949 original): the INVERSE - 0 = LOW-to-HIGH,
//     1 = HIGH-to-LOW. The two conventions differ only by polarity.
//
//   R661: these two were stated backwards here, in the engine below, and
//   in the self-test's own wire generator. Because the generator and the
//   decoder shared the mistake, every round trip passed. An archived
//   report vector disagreed and the disagreement was filed as a naming
//   dispute; it was a defect - picking IEEE 802.3 inverted every bit.
//
// START PHASE: generic Manchester has no universal frame preamble, so a
// raw capture may begin either at a mid-bit transition or at the boundary
// entering the first half-bit. The default preserves the original mid-bit
// assumption; the explicit "boundary" option skips the first edge and
// reacquires at the following mid-bit. No payload heuristic silently picks
// a phase when the wire itself carries no framing information.
//
// HONESTY RULES:
//   * a partial byte at a burst's end (fewer than 8 bits) is NEVER
//     invented — dropped, exactly like the UART engine's partial frames;
//   * bit rate needs at least 4 samples per bit at the capture rate —
//     below that the mid/boundary windows overlap and the decoder
//     refuses HONESTLY (an Error, never a guess);
//   * config problems (bad bitrate, convention, start phase, unmapped pin) go to
//     DecoderResult.Error BEFORE any decoding.
//
// All semantics were verified by the Python mirror (mirror_r177.py)
// BEFORE this file existed — bytes, spans, the inversion proof, the
// boundary runs, the resync and the error paths are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// Manchester decoder: one data pin (rx, required; tx optional on the
    /// next lane — the UART pattern). Options: bitrate (default 100000),
    /// convention (ieee8023|thomas, default ieee8023), and start phase
    /// (mid|boundary, default mid).
    /// </summary>
    public sealed class ManchesterDecoder : IDecoder
    {
        /// <summary>Pin role of the data line (required).</summary>
        public const string RxPin = "rx";
        /// <summary>Optional second data lane (the tx side).</summary>
        public const string TxPin = "tx";
        /// <summary>Option: the bit rate in bits per second.</summary>
        public const string BitrateOption = "bitrate";
        /// <summary>Option: ieee8023 (default) or thomas.</summary>
        public const string ConventionOption = "convention";
        /// <summary>Option: first observed edge is a data mid-bit (default) or frame boundary.</summary>
        public const string StartModeOption = "start";
        /// <summary>The default bit rate (the demo class).</summary>
        public const long DefaultBitrate = 100000;

        public string Name { get { return "Manchester"; } }
        public string Description
        {
            get
            {
                return "Manchester line code: the mid-bit transition carries the data (IEEE "
                    + "802.3: 0 = falling, 1 = rising; G.E. Thomas: the inverse). Boundary "
                    + "transitions carry none. Select the first-edge phase when the capture has no preamble.";
            }
        }
        public DecoderPin[] Pins
        {
            get
            {
                return new[]
                {
                    new DecoderPin(RxPin, true),
                    new DecoderPin(TxPin, false)
                };
            }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();
            // R713 (v2 audit B/M-1): count only what this window owns.
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

            int? rx = config.LaneOf(RxPin);
            if (rx == null)
            {
                result.Error = "Manchester needs the '" + RxPin + "' pin mapped to a lane.";
                return result;
            }
            if (rx.Value < 0 || rx.Value >= capture.LaneCount)
            {
                result.Error = "Manchester lane " + rx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }

            string convention = config.Option(ConventionOption, "ieee8023");
            if (convention != "ieee8023" && convention != "thomas")
            {
                result.Error = "Manchester convention must be ieee8023 or thomas, got '"
                    + convention + "'.";
                return result;
            }
            long bitrate;
            string bitrateText = config.Option(BitrateOption,
                DefaultBitrate.ToString(CultureInfo.InvariantCulture));
            if (!long.TryParse(bitrateText, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out bitrate) || bitrate <= 0)
            {
                result.Error = "Manchester bitrate must be a positive whole number, got '"
                    + bitrateText + "'.";
                return result;
            }
            string startMode = config.Option(StartModeOption, "mid");
            if (startMode != "mid" && startMode != "boundary")
            {
                result.Error = "Manchester start mode must be mid or boundary, got '"
                    + startMode + "'.";
                return result;
            }

            double spb = capture.SampleRateHz / bitrate;
            if (spb < 4.0)
            {
                result.Error = "Manchester bitrate " + bitrate.ToString(CultureInfo.InvariantCulture)
                    + " needs at least 4 samples per bit at the capture rate (got "
                    + spb.ToString("F2", CultureInfo.InvariantCulture) + ").";
                return result;
            }

            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            int firstSeam = seams.Length == 0 ? capture.SampleCount : seams[0];
            // R713 (v2 audit B/M-1): a seam in the guard overlap belongs to
            // one window. The decode still stops at the FIRST seam in the
            // slice -- only the reported count is ownership-filtered.
            long ownedSeams = 0;
            for (int si = 0; si < seams.Length; si++)
            {
                if (result.CountsSample(seams[si])) ownedSeams++;
            }
            if (ownedSeams != 0)
            {
                result.AddCountedWarning("Manchester capture has ", ownedSeams,
                    " discontinuity boundary/boundaries. Only complete bytes before the first gap are decoded; "
                    + "after a gap neither bit phase nor byte alignment is known, so later data is withheld. "
                    + "Missing duration is not known.");
            }
            int? tx = config.LaneOf(TxPin);
            if (tx != null)
            {
                if (tx.Value < 0 || tx.Value >= capture.LaneCount)
                {
                    result.Error = "Manchester lane " + tx.Value + " is outside this capture's 0.."
                        + (capture.LaneCount - 1) + " lanes.";
                    return result;
                }
                if (tx.Value == rx.Value)
                {
                    result.Error = "Manchester RX and TX must be different physical lanes.";
                    return result;
                }
            }
            // Validate both pins before producing any rows (all-or-nothing).
            DecodeLane(capture, rx.Value, "byte", "manchester-rx", convention, startMode, bitrate, firstSeam, result);
            if (tx != null)
                DecodeLane(capture, tx.Value, "byte", "manchester-tx", convention, startMode, bitrate, firstSeam, result);
            return result;
        }

        /// <summary>Decode one lane: walk the transitions, classify each as
        /// the expected mid-bit, a boundary, or an idle resync; group the
        /// bits into MSB-first bytes. Partial bytes are never invented. The
        /// configured start phase is reapplied after an idle resync.</summary>
        private static void DecodeLane(LogicCapture capture, int lane, string kind,
            string stream, string convention, string startMode, long bitrate, int firstSeam, DecoderResult result)
        {
            double fs = capture.SampleRateHz;
            double spb = fs / bitrate;
            double tolerance = spb / 4.0;
            int n = capture.SampleCount;
            double captureEnd = (n - 1) / fs;

            var bits = new List<int>();
            var mids = new List<long>();
            double nextMid = double.NaN;

            // A generic Manchester stream has no byte/frame delimiter. An
            // assumed first-edge phase cannot re-establish byte alignment
            // after a capture hole. Never read the cross-seam edge or guess a
            // new word boundary in a later segment.
            for (int i = 1; i < firstSeam; i++)
            {
                if (capture.Level(lane, i - 1) == capture.Level(lane, i)) continue;
                int rising = capture.Level(lane, i) == 1 ? 1 : 0;
                int bit;
                // R661: IEEE 802.3 is 0 = high-to-low, 1 = low-to-high;
                // G.E. Thomas is the reverse. These two were swapped here
                // AND in the generator that tested them, so every round
                // trip passed while every name was wrong.
                if (convention == "ieee8023")
                {
                    bit = rising == 1 ? 1 : 0;
                }
                else
                {
                    bit = rising == 1 ? 0 : 1;
                }

                if (double.IsNaN(nextMid))
                {
                    if (startMode == "boundary")
                    {
                        // The first edge enters the first half-bit; it carries
                        // no data. The next transition is the first mid-bit.
                        nextMid = i + spb / 2.0;
                        continue;
                    }
                    bits.Add(bit);
                    mids.Add(i);
                    nextMid = i + spb;
                }
                else if (Math.Abs(i - nextMid) <= tolerance)
                {
                    bits.Add(bit);
                    mids.Add(i);
                    // Lock the predicted midpoint to the observed transition,
                    // otherwise even a 1% clock offset walks out of tolerance.
                    nextMid = i + spb;
                }
                else if (Math.Abs(i - (nextMid - spb / 2.0)) <= tolerance)
                {
                    // a boundary transition: no data, the phase is unchanged
                }
                else
                {
                    EmitBurst(bits, mids, spb, fs,
                        firstSeam < n ? Math.Min(i / fs, firstSeam / fs) : captureEnd,
                        kind, stream, lane, result, firstSeam < n);
                    bits.Clear();
                    mids.Clear();
                    if (startMode == "boundary")
                    {
                        // A long idle gap starts another burst: discard its
                        // boundary edge and reacquire at the first mid-bit.
                        nextMid = i + spb / 2.0;
                    }
                    else
                    {
                        bits.Add(bit);
                        mids.Add(i);
                        nextMid = i + spb;
                    }
                }
            }
            EmitBurst(bits, mids, spb, fs,
                firstSeam < n ? firstSeam / fs : captureEnd,
                kind, stream, lane, result, firstSeam < n);
        }

        /// <summary>Emit every COMPLETE byte of one burst (MSB-first) and
        /// drop the honest partial remainder.</summary>
        private static void EmitBurst(List<int> bits, List<long> mids, double spb,
            double fs, double captureEnd, string kind, string stream, int lane, DecoderResult result,
            bool requireCompleteSpan)
        {
            for (int k = 0; k + 8 <= bits.Count; k += 8)
            {
                int value = 0;
                for (int j = 0; j < 8; j++)
                {
                    value = (value << 1) | bits[k + j];
                }
                double rawStart = (mids[k] - spb / 2.0) / fs;
                // Never hide a negative, capture-truncated start behind the
                // clamp when a complete observed byte was required.
                double expectedEnd = (mids[k + 7] + spb / 2.0) / fs;
                if (requireCompleteSpan && (rawStart < 0.0 || expectedEnd > captureEnd)) continue;
                double startSeconds = Math.Max(0.0, rawStart);
                double endSeconds = Math.Min(expectedEnd, captureEnd);
                string text = "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
                if (value >= 0x20 && value <= 0x7E)
                {
                    text += " '" + (char)value + "'";
                }
                result.Rows.Add(new DecoderRow(startSeconds, endSeconds, kind, text, lane,
                    stream));
                result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, text));
            }
        }
    }
}
