// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / SpiDecoder.cs
// ---------------------------------------------------------------------------
// Stage 6.4: the SPI protocol decoder over the 6.1 extension point — the
// last protocol decoder of phase 6. Four-wire, master-driven:
//   SCLK  — the clock (idle level = CPOL)
//   MOSI  — master out, slave in (optional)
//   MISO  — master in, slave out (optional; at least ONE of mosi/miso
//           must be mapped)
//   CS    — chip select, ACTIVE LOW (optional; without it bytes group
//           continuously from the first sampling edge)
//
//   CPOL 0/1   — clock idle level (leading edge = rising when CPOL=0,
//                falling when CPOL=1)
//   CPHA 0/1   — 0: bits sampled at LEADING edges; 1: at TRAILING edges
//   bit order  — msb (default) or lsb
//
// HONESTY RULES: a byte broken by CS going high is never invented (the
// partial group resets); a capture that ends mid-byte keeps only the
// complete bytes; option/pin problems go to DecoderResult.Error before
// any decoding.
//
// All semantics were verified by the Python mirror (mirror64) BEFORE this
// file existed — all four modes, the phase-negative check, timings, texts
// and the CS-gating paths are mirror-exact.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// Serial-peripheral-bus decoder: SCLK required, MOSI/MISO optional
    /// (at least one), CS optional and active low.
    /// </summary>
    public sealed class SpiDecoder : IDecoder
    {
        /// <summary>Pin role of the clock line (required).</summary>
        public const string SclkPin = "sclk";
        /// <summary>Pin role of the master-out line (optional).</summary>
        public const string MosiPin = "mosi";
        /// <summary>Pin role of the master-in line (optional).</summary>
        public const string MisoPin = "miso";
        /// <summary>Pin role of the chip-select line (optional, active low).</summary>
        public const string CsPin = "cs";
        /// <summary>Option: clock idle level 0/1 (default "0").</summary>
        public const string CpolOption = "cpol";
        /// <summary>Option: sample on leading (0) or trailing (1) edge (default "0").</summary>
        public const string CphaOption = "cpha";
        /// <summary>Option: bit order msb/lsb (default "msb").</summary>
        public const string BitOrderOption = "bit-order";

        public string Name { get { return "SPI"; } }
        public string Description
        {
            get { return "Four-wire bus: SCLK + MOSI/MISO + active-low CS. CPOL/CPHA modes 0..3, MSB or LSB first. Bits sampled at the mode's clock edges."; }
        }
        public DecoderPin[] Pins
        {
            get
            {
                return new[]
                {
                    new DecoderPin(SclkPin, true),
                    new DecoderPin(MosiPin, false),
                    new DecoderPin(MisoPin, false),
                    new DecoderPin(CsPin, false)
                };
            }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? sclk = config.LaneOf(SclkPin);
            if (sclk == null)
            {
                result.Error = "SPI needs the '" + SclkPin + "' pin mapped to a lane.";
                return result;
            }
            int? mosi = config.LaneOf(MosiPin);
            int? miso = config.LaneOf(MisoPin);
            int? cs = config.LaneOf(CsPin);
            if (mosi == null && miso == null)
            {
                result.Error = "SPI needs at least one of '" + MosiPin + "' or '"
                    + MisoPin + "' mapped to a lane.";
                return result;
            }

            string laneError = CheckLane(capture, SclkPin, sclk.Value)
                ?? CheckLane(capture, MosiPin, mosi) ?? CheckLane(capture, MisoPin, miso)
                ?? CheckLane(capture, CsPin, cs);
            if (laneError != null)
            {
                result.Error = laneError;
                return result;
            }
            string clash = CheckDistinct(SclkPin, sclk, MosiPin, mosi)
                ?? CheckDistinct(SclkPin, sclk, MisoPin, miso)
                ?? CheckDistinct(SclkPin, sclk, CsPin, cs)
                ?? CheckDistinct(MosiPin, mosi, MisoPin, miso)
                ?? CheckDistinct(MosiPin, mosi, CsPin, cs)
                ?? CheckDistinct(MisoPin, miso, CsPin, cs);
            if (clash != null)
            {
                result.Error = clash;
                return result;
            }

            int cpol;
            if (!ParseZeroOne(config, CpolOption, out cpol))
            {
                result.Error = "SPI option '" + CpolOption + "' must be 0 or 1, got '"
                    + config.Option(CpolOption, "0").Trim() + "'.";
                return result;
            }
            int cpha;
            if (!ParseZeroOne(config, CphaOption, out cpha))
            {
                result.Error = "SPI option '" + CphaOption + "' must be 0 or 1, got '"
                    + config.Option(CphaOption, "0").Trim() + "'.";
                return result;
            }
            string bitOrder = config.Option(BitOrderOption, "msb").Trim();
            if (bitOrder != "msb" && bitOrder != "lsb")
            {
                result.Error = "SPI option '" + BitOrderOption + "' must be msb or lsb, got '"
                    + bitOrder + "'.";
                return result;
            }

            if (mosi != null)
            {
                DecodeLane(capture, sclk.Value, mosi.Value, "spi-mosi", cs, cpol, cpha,
                    bitOrder == "msb", result);
            }
            if (miso != null)
            {
                DecodeLane(capture, sclk.Value, miso.Value, "spi-miso", cs, cpol, cpha,
                    bitOrder == "msb", result);
            }
            return result;
        }

        private static string CheckLane(LogicCapture capture, string role, int? lane)
        {
            if (lane == null) return null;
            if (lane.Value < 0 || lane.Value >= capture.LaneCount)
            {
                return role + " lane " + lane.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
            }
            return null;
        }

        private static string CheckDistinct(string roleA, int? laneA, string roleB, int? laneB)
        {
            if (laneA == null || laneB == null || laneA.Value != laneB.Value) return null;
            return "SPI pins '" + roleA + "' and '" + roleB + "' must sit on two DIFFERENT lanes (both mapped to "
                + laneA.Value + ").";
        }

        private static bool ParseZeroOne(DecoderConfig config, string key, out int value)
        {
            string text = config.Option(key, "0").Trim();
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }
            return value == 0 || value == 1;
        }

        /// <summary>Decode one data lane (the mirror64 algorithm, line by line).</summary>
        private static void DecodeLane(LogicCapture capture, int sclk, int lane, string kind,
            int? cs, int cpol, int cpha, bool msbFirst, DecoderResult result)
        {
            double fs = capture.SampleRateHz;
            int n = capture.SampleCount;

            int bitCount = 0;
            int value = 0;
            int start = 0;

            for (int i = 1; i < n; i++)
            {
                bool rising = capture.Level(sclk, i - 1) == 0 && capture.Level(sclk, i) == 1;
                bool falling = capture.Level(sclk, i - 1) == 1 && capture.Level(sclk, i) == 0;
                bool leading = cpol == 0 ? rising : falling;
                bool trailing = cpol == 0 ? falling : rising;
                if (!(cpha == 0 ? leading : trailing)) continue;

                if (cs != null && capture.Level(cs.Value, i) == 1)
                {
                    bitCount = 0;   // deselected mid-byte: drop the partial
                    value = 0;
                    continue;
                }

                int bit = capture.Level(lane, i);
                if (bitCount == 0) start = i;
                if (msbFirst)
                {
                    value = (value << 1) | bit;
                }
                else
                {
                    value |= bit << bitCount;
                }
                bitCount++;
                if (bitCount == 8)
                {
                    string hex = "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
                    string text = hex;
                    if (value >= 0x20 && value <= 0x7E)
                    {
                        text += " '" + (char)value + "'";
                    }
                    // R81 (S17a4-01): the row carries its OWN lane — MOSI and
                    // MISO bytes are simultaneous (same StartSeconds) and the
                    // adapter's time-keyed map collapsed both onto MOSI.
                    result.Rows.Add(new DecoderRow(start / fs, i / fs, kind, text, lane));
                    result.Annotations.Add(new DecoderAnnotation(start / fs, i / fs, lane, hex));
                    bitCount = 0;
                    value = 0;
                }
            }
        }
    }
}
