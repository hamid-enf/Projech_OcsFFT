// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / I2cDecoder.cs
// ---------------------------------------------------------------------------
// Stage 6.3: the I2C protocol decoder over the 6.1 extension point.
// Two-wire, open-drain, both lines idle-high:
//   START    — SDA falls while SCL is high
//   STOP     — SDA rises while SCL is high
//   RESTART  — a START during a transaction (address phase repeats)
//   data bit — SDA level sampled at an SCL RISING edge
//   byte     — 8 bits MSB-first + a 9th ACK clock (0 = ACK, 1 = NACK)
//   first byte after START = 7-bit address + R/W (1 = read)
//
// HONESTY RULES: a partial byte (fewer than 9 clocks at the capture end)
// is never invented; a missing final STOP does not erase bytes that were
// genuinely clocked; pin problems go to DecoderResult.Error before any
// decoding. Data-level problems (NACK) are reported in the row text.
//
// R177: the bit-level walk moved into the SHARED engine (I2cBytes.cs —
// the UartBytes pattern) so SMBus can judge the SAME bytes; this class
// formats the rows. Output is byte-identical to the pre-R177 decoder —
// the stage-6.3 tests and the 8.2 fuzz goldens are the regression net.
//
// All semantics were verified by the Python mirror (mirror63) BEFORE this
// file existed — timings, texts, restart and error paths are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// Inter-integrated-circuit bus decoder: SCL + SDA pins, both required,
    /// on two DIFFERENT lanes of the capture.
    /// </summary>
    public sealed class I2cDecoder : IDecoder
    {
        /// <summary>Pin role of the clock line (required).</summary>
        public const string SclPin = "scl";
        /// <summary>Pin role of the data line (required).</summary>
        public const string SdaPin = "sda";
        /// <summary>R103 (S17b-02): the event stream of every I2C byte row —
        /// ONE physical byte stream (address and data rows carry different
        /// KINDS for the trigger and the table, but the matcher's run must
        /// not break at the address->data boundary).</summary>
        public const string ByteStream = "i2c";

        public string Name { get { return "I2C"; } }
        public string Description
        {
            get { return "Two-wire bus: START/STOP conditions, 7-bit address + R/W, MSB-first bytes with ACK/NACK. Bits sampled at SCL rising edges."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(SclPin, true), new DecoderPin(SdaPin, true) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? scl = config.LaneOf(SclPin);
            if (scl == null)
            {
                result.Error = "I2C needs the '" + SclPin + "' pin mapped to a lane.";
                return result;
            }
            int? sda = config.LaneOf(SdaPin);
            if (sda == null)
            {
                result.Error = "I2C needs the '" + SdaPin + "' pin mapped to a lane.";
                return result;
            }
            if (scl.Value < 0 || scl.Value >= capture.LaneCount)
            {
                result.Error = SclPin + " lane " + scl.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (sda.Value < 0 || sda.Value >= capture.LaneCount)
            {
                result.Error = SdaPin + " lane " + sda.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (scl.Value == sda.Value)
            {
                result.Error = "I2C needs '" + SclPin + "' and '" + SdaPin
                    + "' on two DIFFERENT lanes (both mapped to " + scl.Value + ").";
                return result;
            }

            double fs = capture.SampleRateHz;

            // R177: the walk lives in the SHARED engine now (I2cBytes —
            // the UartBytes pattern); this decoder only formats the rows.
            // The existing I2C self-tests are the byte-identical
            // regression net for the extraction.
            List<I2cItem> items = I2cBytes.Extract(capture, scl.Value, sda.Value);
            I2cBytes.AddBitAnnotations(capture, scl.Value, sda.Value, items, result);
            foreach (I2cItem item in items)
            {
                // R105 (S17b-04, his V2 audit): THE INVISIBLE CONDITIONS —
                // the engine has carried START/RESTART/STOP items since
                // R177 (SMBus groups its transactions on them) but this
                // decoder SKIPPED them: the table was a flat byte list
                // with no transaction structure. Every condition renders
                // now — its own KIND (i2c-start/i2c-restart/i2c-stop), a
                // 1-sample span at the condition sample, an annotation on
                // the SDA lane. The BYTE stream is untouched: condition
                // rows carry NO i2c stream (their own kinds are their
                // event sources), so the matcher's runs and the address
                // trigger (which filters kind i2c-addr) see nothing new.
                if (item.Kind == I2cItem.KindStart || item.Kind == I2cItem.KindRestart
                    || item.Kind == I2cItem.KindStop)
                {
                    string conditionText = item.Kind == I2cItem.KindStart ? "START"
                        : item.Kind == I2cItem.KindRestart ? "RESTART" : "STOP";
                    string conditionKind = item.Kind == I2cItem.KindStart ? "i2c-start"
                        : item.Kind == I2cItem.KindRestart ? "i2c-restart" : "i2c-stop";
                    result.Rows.Add(new DecoderRow(item.ConditionSample / fs,
                        (item.ConditionSample + 1) / fs, conditionKind, conditionText));
                    result.Annotations.Add(new DecoderAnnotation(item.ConditionSample / fs,
                        (item.ConditionSample + 1) / fs, sda.Value, conditionText));
                    continue;
                }
                string baseText;
                string kind;
                if (item.IsAddress)
                {
                    baseText = "0x" + (item.Value >> 1).ToString("X2", CultureInfo.InvariantCulture)
                        + ((item.Value & 1) == 1 ? " R" : " W");
                    kind = "i2c-addr";
                }
                else
                {
                    baseText = "0x" + item.Value.ToString("X2", CultureInfo.InvariantCulture);
                    if (item.Value >= 0x20 && item.Value <= 0x7E)
                    {
                        baseText += " '" + (char)item.Value + "'";
                    }
                    kind = "i2c-data";
                }
                string ack = item.Acked ? " · ACK" : " · NACK";
                result.Rows.Add(new DecoderRow(item.StartSample / fs, item.EndSample / fs,
                    kind, baseText + ack, -1, ByteStream));   // R103: the stream unifies the source
                result.Annotations.Add(new DecoderAnnotation(item.StartSample / fs,
                    item.EndSample / fs, sda.Value, baseText));
            }
            result.AssignUnknownRowLanes(config.LaneOf(SdaPin));
            return result;
        }
    }
}
