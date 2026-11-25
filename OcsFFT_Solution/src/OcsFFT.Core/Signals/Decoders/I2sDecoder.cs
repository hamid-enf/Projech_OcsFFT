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
//   * wait for an observed WS transition in each continuous segment;
//     partial words are dropped and a seam never invents an edge;
//   * a data/WS change on the sampling edge marks the word uncertain;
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
            bool wordUncertain = false;
            bool sawUncertain = false;
            int value = 0;
            int bitCount = 0;
            long startRise = 0;
            long lastRise = 0;
            int prevRiseWs = -1;
            bool havePrevRiseWs = false;
            int seamIndex = 0;

            for (int i = 1; i < n; i++)
            {
                if (seamIndex < seams.Length && i == seams[seamIndex])
                {
                    // Neither the edge at the seam nor a partial word across
                    // it was observed. Reacquire on a later WS transition.
                    seamIndex++;
                    bitPos = -1;
                    wordOpen = false;
                    wordUncertain = false;
                    bitCount = 0;
                    havePrevRiseWs = false;
                    continue;
                }
                if (capture.Level(sck.Value, i - 1) != 0 || capture.Level(sck.Value, i) != 1)
                {
                    continue;
                }
                int wsNow = capture.Level(ws.Value, i);
                bool wsTied = capture.Level(ws.Value, i - 1) != wsNow;
                bool dataTied = capture.Level(sd.Value, i - 1) != capture.Level(sd.Value, i);
                if (!havePrevRiseWs)
                {
                    // The first clock in a segment does not establish where
                    // its word began. Wait until a WS transition is observed.
                    prevRiseWs = wsNow;
                    havePrevRiseWs = true;
                    continue;
                }
                if (wsNow != prevRiseWs)
                {
                    // In Philips I2S, WS changes one clock before the NEW
                    // word's MSB. With no slot padding this very edge can be
                    // the PREVIOUS word's final data bit; don't throw it away.
                    if (format == "i2s" && wordOpen && bitPos >= 0 && bitCount < wordBits)
                        SampleWord(i, dataTied || wsTied);
                    CloseWord();
                    wordWs = wsNow;
                    wordOpen = true;
                    wordUncertain = wsTied;
                    if (wsTied) sawUncertain = true;
                    bitPos = format == "i2s" ? -1 : 0;
                }
                if (wordOpen)
                {
                    if (bitPos == -1)
                    {
                        bitPos = 0;    // new word's one-clock delay slot
                    }
                    else if (bitPos < wordBits)
                    {
                        SampleWord(i, dataTied || wsTied);
                    }
                }
                prevRiseWs = wsNow;
            }
            CloseWord();
            if (seams.Length > 0)
                result.Warnings.Add("I2S capture discontinuity: partial words were dropped and decoding waits for a new WS transition.");
            if (sawUncertain)
                result.Warnings.Add("I2S clock, data or WS changed in the same sample; physical edge order and affected word values are uncertain.");
            if (omittedGuides > 0)
                result.Warnings.Add("I2S bit guides omitted for uncertain words, missing clock-cell boundaries, "
                    + "discontinuous segments or the display cap.");
            if (result.BitAnnotations.Count >= ObservedClockBitGuide.MaxAnnotations)
                result.Warnings.Add("I2S bit guides are capped at the first "
                    + ObservedClockBitGuide.MaxAnnotations + "; later cells may be missing, even in Live.");
            result.AssignUnknownRowLanes(config.LaneOf(SdPin));
            return result;

            void SampleWord(int sampleEdge, bool tied)
            {
                if (bitCount == 0)
                {
                    startRise = sampleEdge;
                    value = 0;
                }
                wordEdges[bitCount] = sampleEdge;
                value = (value << 1) | capture.Level(sd.Value, sampleEdge);
                bitCount++;
                lastRise = sampleEdge;
                bitPos++;
                if (tied) { wordUncertain = true; sawUncertain = true; }
                if (bitCount == wordBits) CloseWord();
            }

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
                    string hex = "0x" + unchecked((uint)value).ToString("X", CultureInfo.InvariantCulture);
                    int signedValue = (value << (32 - wordBits)) >> (32 - wordBits);
                    string uncertainty = wordUncertain ? " [uncertain: clock/data or WS transition]" : "";
                    result.Rows.Add(new DecoderRow(startRise / fs, (lastRise + 1) / fs,
                        "i2s-word", channel + " " + hex + " · "
                        + signedValue.ToString(CultureInfo.InvariantCulture) + uncertainty));
                    result.Annotations.Add(new DecoderAnnotation(startRise / fs,
                        (lastRise + 1) / fs, sd.Value, channel + " " + hex
                            + (wordUncertain ? "?" : "")));
                    if (!wordUncertain && ObservedClockBitGuide.SameSegment(capture, wordEdges[0],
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
                wordUncertain = false;
                bitCount = 0;
            }
        }
    }
}
