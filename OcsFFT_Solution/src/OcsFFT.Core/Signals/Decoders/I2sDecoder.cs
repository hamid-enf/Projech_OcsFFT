// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / I2sDecoder.cs
// ---------------------------------------------------------------------------
// R177 (decoder wave 2): the Inter-IC Sound bus decoder — the L1 tail's
// audio row (also the substrate of the future audio pack, D10).
//
// The wire (Philips I2S specification, February 1986):
//   * three lines — SCK (the bit clock), WS (word select / LRCLK) and
//     SD (serial data); the receiver LATCHES SD on the SCK RISING edge;
//   * MSB first, always (transmitter and receiver may differ in word
//     length — the MSB position is the fixed anchor);
//   * PHILIPS format: WS = 0 -> LEFT, WS = 1 -> RIGHT, and the MSB is
//     valid at the SECOND rising edge after the WS transition (the
//     one-clock delay: WS changes one clock period before the MSB);
//   * LEFT-JUSTIFIED format: the MSB is valid at the FIRST rising edge
//     after the WS transition, and the WS polarity INVERTS — WS = 1 ->
//     LEFT, WS = 0 -> RIGHT (the two formats differ in both delay and
//     channel map; both facts are pinned by the mirror goldens).
//
// HONESTY RULES:
//   * a word whose bits run off the capture end is NEVER invented —
//     only complete words become rows (the UART convention);
//   * slot padding (e.g. 16-bit words in 32-bit slots) is IGNORED, not
//     folded into the next word — extra clocks inside one WS phase
//     after a completed word simply carry no data;
//   * a capture that starts mid-word yields a partial first word —
//     honestly dropped, never guessed;
//   * config problems (missing pins, pins sharing a lane, a bad format,
//     word bits outside 4..32) go to DecoderResult.Error BEFORE any
//     decoding — never a silent misdecode (the R120 doctrine).
//
// All semantics were verified by the Python mirror (mirror_r177.py)
// BEFORE this file existed — words, spans, both delay directions and
// the error paths are mirror-exact.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// Inter-IC Sound decoder: SCK + WS + SD pins, all required, on three
    /// DIFFERENT lanes. Options: format (i2s|left, default i2s) and
    /// word-bits (4..32, default 16).
    /// </summary>
    public sealed class I2sDecoder : IDecoder
    {
        /// <summary>Pin role of the bit clock (required).</summary>
        public const string SckPin = "sck";
        /// <summary>Pin role of the word select / LR clock (required).</summary>
        public const string WsPin = "ws";
        /// <summary>Pin role of the serial data line (required).</summary>
        public const string SdPin = "sd";
        /// <summary>Option: the format — "i2s" (Philips) or "left".</summary>
        public const string FormatOption = "format";
        /// <summary>Option: bits per word, 4..32 (default 16).</summary>
        public const string WordBitsOption = "word-bits";
        /// <summary>The default word length (the CD/DAT class).</summary>
        public const int DefaultWordBits = 16;

        public string Name { get { return "I2S"; } }
        public string Description
        {
            get
            {
                return "Inter-IC Sound: SCK + WS + SD, MSB-first words latched at SCK rising "
                    + "edges. Philips format (one-clock delay, WS low = left) or left-justified "
                    + "(no delay, WS high = left).";
            }
        }
        public DecoderPin[] Pins
        {
            get
            {
                return new[]
                {
                    new DecoderPin(SckPin, true),
                    new DecoderPin(WsPin, true),
                    new DecoderPin(SdPin, true)
                };
            }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? sck = config.LaneOf(SckPin);
            int? ws = config.LaneOf(WsPin);
            int? sd = config.LaneOf(SdPin);
            if (sck == null)
            {
                result.Error = "I2S needs the '" + SckPin + "' pin mapped to a lane.";
                return result;
            }
            if (ws == null)
            {
                result.Error = "I2S needs the '" + WsPin + "' pin mapped to a lane.";
                return result;
            }
            if (sd == null)
            {
                result.Error = "I2S needs the '" + SdPin + "' pin mapped to a lane.";
                return result;
            }
            int[] lanes = { sck.Value, ws.Value, sd.Value };
            for (int k = 0; k < lanes.Length; k++)
            {
                if (lanes[k] < 0 || lanes[k] >= capture.LaneCount)
                {
                    result.Error = "I2S lane " + lanes[k] + " is outside this capture's 0.."
                        + (capture.LaneCount - 1) + " lanes.";
                    return result;
                }
            }
            if (sck.Value == ws.Value || sck.Value == sd.Value || ws.Value == sd.Value)
            {
                result.Error = "I2S needs '" + SckPin + "', '" + WsPin + "' and '" + SdPin
                    + "' on three DIFFERENT lanes.";
                return result;
            }

            string format = config.Option(FormatOption, "i2s");
            if (format != "i2s" && format != "left")
            {
                result.Error = "I2S format must be i2s or left, got '" + format + "'.";
                return result;
            }
            int wordBits;
            string wordBitsText = config.Option(WordBitsOption,
                DefaultWordBits.ToString(CultureInfo.InvariantCulture));
            if (!int.TryParse(wordBitsText, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out wordBits) || wordBits < 4 || wordBits > 32)
            {
                result.Error = "I2S word bits must be a whole number 4..32, got '"
                    + wordBitsText + "'.";
                return result;
            }

            double fs = capture.SampleRateHz;
            int n = capture.SampleCount;
            int[] seams = LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts);
            int[] wordEdges = new int[wordBits];
            int omittedGuides = 0;

            int bitPos = -1;          // -1 = the pending i2s delay slot
            int wordWs = 0;
            bool wordOpen = false;
            int value = 0;
            int bitCount = 0;
            long startRise = 0;
            long lastRise = 0;
            int prevRiseWs = -1;
            bool havePrevRiseWs = false;

            for (int i = 1; i < n; i++)
            {
                if (capture.Level(sck.Value, i - 1) != 0 || capture.Level(sck.Value, i) != 1)
                {
                    continue;          // only SCK rising edges matter
                }
                int wsNow = capture.Level(ws.Value, i);
                if (!havePrevRiseWs || wsNow != prevRiseWs)
                {
                    CloseWord();
                    wordWs = wsNow;
                    wordOpen = true;
                    bitPos = format == "i2s" ? -1 : 0;
                }
                if (wordOpen)
                {
                    if (bitPos == -1)
                    {
                        bitPos = 0;    // the i2s delay slot: consumed, not sampled
                    }
                    else if (bitPos < wordBits)
                    {
                        if (bitPos == 0)
                        {
                            startRise = i;
                            value = 0;
                            bitCount = 0;
                        }
                        wordEdges[bitCount] = i;
                        value = (value << 1) | capture.Level(sd.Value, i);
                        bitCount++;
                        lastRise = i;
                        bitPos++;
                        if (bitPos == wordBits)
                        {
                            CloseWord();
                        }
                    }
                    // bitPos >= wordBits: slot padding - ignored
                }
                prevRiseWs = wsNow;
                havePrevRiseWs = true;
            }
            CloseWord();
            if (omittedGuides > 0)
                result.Warnings.Add("I2S bit guides omitted where both clock-cell boundaries "
                    + "were not observed within one continuous segment or the display cap was reached.");
            if (result.BitAnnotations.Count >= ObservedClockBitGuide.MaxAnnotations)
                result.Warnings.Add("I2S bit guides are capped at the first "
                    + ObservedClockBitGuide.MaxAnnotations + "; later cells may be missing, even in Live.");
            return result;

            void CloseWord()
            {
                if (wordOpen && bitCount == wordBits)
                {
                    string channel;
                    if (format == "i2s")
                    {
                        channel = wordWs == 0 ? "L" : "R";
                    }
                    else
                    {
                        channel = wordWs == 1 ? "L" : "R";
                    }
                    string hex = "0x" + value.ToString("X", CultureInfo.InvariantCulture);
                    result.Rows.Add(new DecoderRow(startRise / fs, (lastRise + 1) / fs,
                        "i2s-word", channel + " " + hex + " · "
                        + value.ToString(CultureInfo.InvariantCulture)));
                    result.Annotations.Add(new DecoderAnnotation(startRise / fs,
                        (lastRise + 1) / fs, sd.Value, channel + " " + hex));
                    if (ObservedClockBitGuide.SameSegment(capture, wordEdges[0],
                        wordEdges[wordBits - 1], seams))
                    {
                        for (int b = 0; b < wordBits; b++)
                        {
                            string label = "b" + (wordBits - b - 1).ToString(CultureInfo.InvariantCulture);
                            if (!ObservedClockBitGuide.TryAdd(capture, sck.Value, sd.Value,
                                wordEdges[b], true, label, seams, result)) omittedGuides++;
                        }
                    }
                    else omittedGuides += wordBits;
                }
                bitPos = -1;
                wordOpen = false;
                bitCount = 0;
            }
        }
    }
}
