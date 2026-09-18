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
// All semantics were verified by the Python mirror (mirror63) BEFORE this
// file existed — timings, texts, restart and error paths are mirror-exact.
// =====================================================================

using System;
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
            int n = capture.SampleCount;
            bool inTransaction = false;
            bool isFirstByte = false;
            int bitCount = 0;
            int value = 0;
            int firstRise = 0;

            int i = 1;
            while (i < n)
            {
                bool sclBothHigh = capture.Level(scl.Value, i - 1) == 1
                    && capture.Level(scl.Value, i) == 1;
                bool sdaFalls = capture.Level(sda.Value, i - 1) == 1
                    && capture.Level(sda.Value, i) == 0;
                bool sdaRises = capture.Level(sda.Value, i - 1) == 0
                    && capture.Level(sda.Value, i) == 1;
                bool sclRises = capture.Level(scl.Value, i - 1) == 0
                    && capture.Level(scl.Value, i) == 1;

                if (sclBothHigh && sdaFalls)          // START / RESTART
                {
                    inTransaction = true;
                    isFirstByte = true;
                    bitCount = 0;
                    value = 0;
                    i++;
                    continue;
                }
                if (sclBothHigh && sdaRises)          // STOP
                {
                    inTransaction = false;
                    bitCount = 0;
                    value = 0;
                    i++;
                    continue;
                }
                if (inTransaction && sclRises)        // clock in a bit
                {
                    int bit = capture.Level(sda.Value, i);
                    if (bitCount == 0) firstRise = i;
                    if (bitCount == 8)                // the 9th clock = ACK/NACK
                    {
                        string baseText;
                        string kind;
                        if (isFirstByte)
                        {
                            baseText = "0x" + (value >> 1).ToString("X2", CultureInfo.InvariantCulture)
                                + ((value & 1) == 1 ? " R" : " W");
                            kind = "i2c-addr";
                        }
                        else
                        {
                            baseText = "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
                            if (value >= 0x20 && value <= 0x7E)
                            {
                                baseText += " '" + (char)value + "'";
                            }
                            kind = "i2c-data";
                        }
                        string ack = bit == 0 ? " · ACK" : " · NACK";
                        result.Rows.Add(new DecoderRow(firstRise / fs, (i + 1) / fs,
                            kind, baseText + ack));
                        result.Annotations.Add(new DecoderAnnotation(firstRise / fs, (i + 1) / fs,
                            sda.Value, baseText));
                        isFirstByte = false;
                        bitCount = 0;
                        value = 0;
                    }
                    else
                    {
                        value = (value << 1) | bit;
                        bitCount++;
                    }
                }
                i++;
            }
            return result;
        }
    }
}
