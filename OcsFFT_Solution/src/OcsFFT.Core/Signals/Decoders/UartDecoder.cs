// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / UartDecoder.cs
// ---------------------------------------------------------------------------
// Stage 6.2: the UART protocol decoder — the first real protocol decoder
// over the 6.1 extension point (IDecoder). Classic asynchronous serial:
// idle-high line, a LOW start bit, N LSB-first data bits (5..8), an
// optional parity bit (even/odd) and 1..2 HIGH stop bits.
//
// SAMPLING: centre-of-bit. Every bit is sampled at the middle of its bit
// period (start + (1.5 + k) * samplesPerBit), the noise-tolerant classic —
// edges may jitter by up to half a bit without corrupting the sample.
//
// HONESTY RULES (the same discipline as the rest of the core):
//   * a frame whose data/parity/stop samples run off the capture end is
//     NOT invented — decoding stops at the last complete frame;
//   * data-level problems (parity mismatch, stop bit low) are reported in
//     the row text — never thrown, never silently dropped;
//   * option/pin problems go to DecoderResult.Error before any decoding.
//
// All semantics were verified by the Python mirror (mirror62) BEFORE this
// file existed — timings, texts, resync and error paths are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// Asynchronous serial (UART) decoder: rx pin required, tx pin optional;
    /// both lanes decode independently when mapped.
    /// </summary>
    public sealed class UartDecoder : IDecoder
    {
        /// <summary>Pin role of the receive line (required).</summary>
        public const string RxPin = "rx";
        /// <summary>Pin role of the transmit line (optional, decoded too).</summary>
        public const string TxPin = "tx";
        /// <summary>Option: baud rate (default "9600").</summary>
        public const string BaudOption = "baud";
        /// <summary>Option: data bits 5..8 (default "8").</summary>
        public const string DataBitsOption = "data-bits";
        /// <summary>Option: stop bits 1..2 (default "1").</summary>
        public const string StopBitsOption = "stop-bits";
        /// <summary>Option: parity none/even/odd (default "none").</summary>
        public const string ParityOption = "parity";

        public string Name { get { return "UART"; } }
        public string Description
        {
            get { return "Asynchronous serial frames: start bit, LSB-first data bits, optional parity, stop bit(s). Centre-of-bit sampling."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(RxPin, true), new DecoderPin(TxPin, false) }; }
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
                result.Error = "UART needs the '" + RxPin + "' pin mapped to a lane.";
                return result;
            }
            if (rx.Value < 0 || rx.Value >= capture.LaneCount)
            {
                result.Error = RxPin + " lane " + rx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            int? tx = config.LaneOf(TxPin);
            if (tx == rx)
            {
                result.Error = "RX and TX must be different physical lanes.";
                return result;
            }
            if (tx != null && (tx.Value < 0 || tx.Value >= capture.LaneCount))
            {
                result.Error = TxPin + " lane " + tx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }

            string baudText = config.Option(BaudOption, "9600").Trim();
            long baud;
            if (!long.TryParse(baudText, NumberStyles.Integer, CultureInfo.InvariantCulture, out baud)
                || baud <= 0)
            {
                result.Error = "UART option '" + BaudOption + "' must be a positive whole number, got '"
                    + baudText + "'.";
                return result;
            }
            string dataBitsText = config.Option(DataBitsOption, "8").Trim();
            int dataBits;
            if (!int.TryParse(dataBitsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out dataBits)
                || dataBits < 5 || dataBits > 8)
            {
                result.Error = "UART option '" + DataBitsOption + "' must be 5..8, got '"
                    + dataBitsText + "'.";
                return result;
            }
            string stopBitsText = config.Option(StopBitsOption, "1").Trim();
            int stopBits;
            if (!int.TryParse(stopBitsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out stopBits)
                || stopBits < 1 || stopBits > 2)
            {
                result.Error = "UART option '" + StopBitsOption + "' must be 1..2, got '"
                    + stopBitsText + "'.";
                return result;
            }
            string parity = config.Option(ParityOption, "none").Trim();
            if (parity != "none" && parity != "even" && parity != "odd")
            {
                result.Error = "UART option '" + ParityOption + "' must be none/even/odd, got '"
                    + parity + "'.";
                return result;
            }

            double samplesPerBit = capture.SampleRateHz / baud;
            if (samplesPerBit < 2.0)
            {
                result.Error = "Baud " + baud + " needs at least 2 samples per bit at the capture rate (got "
                    + samplesPerBit.ToString("F2", CultureInfo.InvariantCulture) + ").";
                return result;
            }

            DecodeLane(capture, rx.Value, "uart-rx", baud, dataBits, stopBits, parity, result);
            if (tx != null)
            {
                DecodeLane(capture, tx.Value, "uart-tx", baud, dataBits, stopBits, parity, result);
            }
            return result;
        }

        /// <summary>Decode one lane. R155: the sampling algorithm lives in
        /// the SHARED byte engine (UartBytes - the same items Modbus frames);
        /// this method only formats the rows, byte-identically to the
        /// original inline implementation (the UART tests pin it).</summary>
        private static void DecodeLane(LogicCapture capture, int lane, string kind,
            long baud, int dataBits, int stopBits, string parity, DecoderResult result)
        {
            double fs = capture.SampleRateHz;
            // R713 (v2 audit B/M-2): the frames the walk had to refuse at a
            // segment end are no longer dropped in silence.
            UartFrameDrops drops;
            List<UartByte> items = UartBytes.Extract(capture, lane,
                baud, dataBits, stopBits, parity, result, out drops);
            UartBytes.AddFrameDropWarning(result, lane, drops);
            UartBytes.AddBitAnnotations(capture, lane, baud, dataBits, stopBits,
                parity, items, result);
            foreach (UartByte item in items)
            {
                double startSeconds = item.StartSample / fs;
                double endSeconds = item.EndSample / fs;
                string hex = "0x" + item.Value.ToString("X2", CultureInfo.InvariantCulture);
                if (item.Value >= 0x20 && item.Value <= 0x7E) hex += " '" + (char)item.Value + "'";

                if (item.StopHigh)
                {
                    string text = hex;
                    if (item.ParityBit >= 0 && item.ParityBit != item.WantParity)
                    {
                        text += " — parity error (want " + item.WantParity
                            + ", got " + item.ParityBit + ")";
                    }
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, kind, text, lane));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, hex));
                }
                else
                {
                    // R105 (S17b-04, his V2 audit): a held-low frame (all
                    // data zero, the parity bit zero when present, the stop
                    // low) is the sender's deliberate out-of-band BREAK —
                    // the old shape reported it as "0x00 — framing error".
                    // A GENUINE framing error keeps its text (nonzero
                    // data, or a parity 1 with the low stop).
                    // F-22: BREAK means ALL of it low - data, parity (when
                    // present) and EVERY stop bit. The old test only looked
                    // at data and parity, so an 8N2 frame with stop1=1 /
                    // stop2=0 was reported as a deliberate BREAK when it is
                    // a plain framing error.
                    bool isBreak = item.Value == 0
                        && (item.ParityBit < 0 || item.ParityBit == 0)
                        && item.AllStopsLow;
                    if (isBreak)
                    {
                        result.Rows.Add(new DecoderRow(startSeconds, endSeconds, kind, "BREAK", lane));
                        result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "BREAK"));
                    }
                    else
                    {
                        result.Rows.Add(new DecoderRow(startSeconds, endSeconds, kind,
                            hex + " — framing error (stop bit low)", lane));
                        result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                    }
                }
            }
        }
    }
}
