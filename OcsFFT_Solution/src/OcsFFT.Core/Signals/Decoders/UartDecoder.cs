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

            DecodeLane(capture, rx.Value, "uart-rx", dataBits, stopBits, parity, samplesPerBit, result);
            if (tx != null)
            {
                DecodeLane(capture, tx.Value, "uart-tx", dataBits, stopBits, parity, samplesPerBit, result);
            }
            return result;
        }

        /// <summary>Decode one lane (the mirror62 algorithm, line by line).</summary>
        private static void DecodeLane(LogicCapture capture, int lane, string kind,
            int dataBits, int stopBits, string parity, double spb, DecoderResult result)
        {
            double fs = capture.SampleRateHz;
            int n = capture.SampleCount;
            bool hasParity = parity != "none";

            int s = 1;
            while (s < n)
            {
                // A start candidate is a 1 -> 0 transition (idle-high line).
                if (capture.Level(lane, s - 1) != 1 || capture.Level(lane, s) != 0)
                {
                    s++;
                    continue;
                }
                int start = s;

                // Centre of the start bit; if it is high this was a glitch.
                long centre = (long)Math.Floor(start + 0.5 * spb + 0.5);
                if (centre >= n) break;
                if (capture.Level(lane, (int)centre) != 0)
                {
                    s++;
                    continue;
                }

                int value = 0;
                bool incomplete = false;
                for (int k = 0; k < dataBits; k++)
                {
                    long idx = (long)Math.Floor(start + (1.5 + k) * spb + 0.5);
                    if (idx >= n) { incomplete = true; break; }
                    if (capture.Level(lane, (int)idx) == 1) value |= 1 << k;
                }
                if (incomplete) break;   // frame runs off the capture end

                int parityBit = -1;
                if (hasParity)
                {
                    long pidx = (long)Math.Floor(start + (1.5 + dataBits) * spb + 0.5);
                    if (pidx >= n) break;
                    parityBit = capture.Level(lane, (int)pidx);
                }

                double baseOffset = 1.5 + dataBits + (hasParity ? 1 : 0);
                bool stopHigh = true;
                bool stopComplete = true;
                for (int j = 0; j < stopBits; j++)
                {
                    long sidx = (long)Math.Floor(start + (baseOffset + j) * spb + 0.5);
                    if (sidx >= n) { stopComplete = false; break; }
                    if (capture.Level(lane, (int)sidx) != 1) stopHigh = false;
                }
                if (!stopComplete) break;

                double startSeconds = start / fs;
                double frameEnd = start + (1 + dataBits + (hasParity ? 1 : 0) + stopBits) * spb;
                // R89: the guards above verify bit CENTRES inside the capture
                // (the last is the stop centre), so a fully verified frame can
                // still NOMINALLY end half a bit beyond the final sample — the
                // decoder never observed that time. The declared span stays
                // inside the capture (the 8.2 fuzz audit caught a row ending
                // 4 samples past n at 10 samples/bit; the byte itself is real).
                if (frameEnd > n) frameEnd = n;
                double endSeconds = frameEnd / fs;
                string hex = "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
                if (value >= 0x20 && value <= 0x7E) hex += " '" + (char)value + "'";

                if (stopHigh)
                {
                    string text = hex;
                    if (hasParity)
                    {
                        int ones = 0;
                        for (int k = 0; k < dataBits; k++)
                        {
                            if ((value & (1 << k)) != 0) ones++;
                        }
                        int want = parity == "even" ? ones % 2 : 1 - ones % 2;
                        if (parityBit != want)
                        {
                            text += " — parity error (want " + want + ", got " + parityBit + ")";
                        }
                    }
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, kind, text));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, hex));
                    long resume = (long)Math.Floor(frameEnd);
                    if (resume > n) resume = n;
                    s = (int)resume;
                }
                else
                {
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, kind,
                        hex + " — framing error (stop bit low)"));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds, lane, "ERR"));
                    long resume = (long)Math.Floor(start + (1 + dataBits + (hasParity ? 1 : 0)) * spb) + 1;
                    if (resume > n) resume = n;
                    s = (int)resume;
                }
            }
        }
    }
}
