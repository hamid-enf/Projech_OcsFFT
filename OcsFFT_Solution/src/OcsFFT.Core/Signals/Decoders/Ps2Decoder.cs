// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / Ps2Decoder.cs
// ---------------------------------------------------------------------
// R188 (the decoder exotic tail, wave 1): the PS/2 keyboard/mouse
// protocol, DEVICE-TO-HOST direction only in v1 (the host-to-device
// direction rides line-pull states the LA cannot see honestly —
// documented, not faked).
//
//   sampling: the DATA line is sampled at every CLOCK falling edge
//             (the device changes data while the clock is high, so
//             the falling edge is the stable sampling point);
//   frame:    11 bits — start(0), D0..D7 LSB first, ODD parity
//             (the 1-count of data+parity is odd), stop(1);
//   idle:     both lines sit high; a falling edge that samples 1
//             while idle means the capture began mid-frame — the
//             edge is skipped, COUNTED, and one summary row reports
//             the resync at the end (never a silent drop).
//
// HONESTY RULES (the IDecoder discipline):
//   * data-level problems (a wrong parity bit, a low stop bit) stay
//     in the row text — never thrown, never dropped;
//   * a capture cut mid-frame never invents the partial byte;
//   * the rate guard: a clock period under 4 samples refuses the
//     whole decode (the data setup around a falling edge needs at
//     least two samples per clock phase).
//
// All semantics were verified by the Python mirror (mirror_r188.py,
// 20/20 pins) BEFORE this file existed — timings, texts and the
// resync path are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// The PS/2 device-to-host decoder: clock and data pins, both
    /// required, no options.
    /// </summary>
    public sealed class Ps2Decoder : IDecoder
    {
        /// <summary>Pin role of the clock line (required).</summary>
        public const string ClkPin = "clk";
        /// <summary>Pin role of the data line (required).</summary>
        public const string DatPin = "dat";

        public string Name { get { return "PS/2"; } }
        public string Description
        {
            get
            {
                return "PS/2 keyboard/mouse frames (device to host): start, 8 LSB-first "
                    + "data bits, odd parity, stop — sampled on every clock falling edge.";
            }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(ClkPin, true), new DecoderPin(DatPin, true) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? clk = config.LaneOf(ClkPin);
            int? dat = config.LaneOf(DatPin);
            if (clk == null)
            {
                result.Error = "PS/2 needs the '" + ClkPin + "' pin mapped to a lane.";
                return result;
            }
            if (dat == null)
            {
                result.Error = "PS/2 needs the '" + DatPin + "' pin mapped to a lane.";
                return result;
            }
            if (clk.Value < 0 || clk.Value >= capture.LaneCount)
            {
                result.Error = ClkPin + " lane " + clk.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (dat.Value < 0 || dat.Value >= capture.LaneCount)
            {
                result.Error = DatPin + " lane " + dat.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            if (clk.Value == dat.Value)
            {
                result.Error = "The clock and data lanes must differ.";
                return result;
            }

            double fs = capture.SampleRateHz;
            uint[] words = capture.Words;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            int omittedGuides = 0;

            // A level change at a retained-sample seam is not an observed
            // clock edge; the missing physical interval has unknown duration.
            var falling = new List<int>();
            int edgeSeam = 0;
            for (int i = 1; i < words.Length; i++)
            {
                if (edgeSeam < seams.Length && i == seams[edgeSeam])
                {
                    edgeSeam++;
                    continue;
                }
                if (((words[i - 1] >> clk.Value) & 1) == 1 && ((words[i] >> clk.Value) & 1) == 0)
                {
                    falling.Add(i);
                }
            }
            if (seams.Length > 0)
                result.Warnings.Add("PS/2 capture has discontinuities: partial frames stop at seams; later frame alignment is uncertain and missing time is unknown.");
            if (falling.Count >= 2)
            {
                var periods = new List<int>();
                int rateSeam = 0;
                for (int e = 1; e < falling.Count; e++)
                {
                    while (rateSeam < seams.Length && seams[rateSeam] <= falling[e - 1]) rateSeam++;
                    if (rateSeam < seams.Length && seams[rateSeam] <= falling[e]) continue;
                    int period = falling[e] - falling[e - 1];
                    periods.Add(period);
                }
                periods.Sort();
                int periodEstimate = periods.Count == 0 ? int.MaxValue
                    : periods[periods.Count < 4 ? periods.Count / 2 : periods.Count / 4];
                if (periodEstimate < 4)
                {
                    result.Error = "the clock is too fast for this rate (a period spans "
                        + periodEstimate.ToString(CultureInfo.InvariantCulture)
                        + " sample(s) \u2014 4+ needed).";
                    return result;
                }
            }

            int frameStart = -1;
            int frameFirstEdge = -1;
            int bitCount = 0;
            int dataBits = 0;
            int parityBit = 0;
            int stopBit = 0;
            int firstSkipped = -1;
            int lastSkipped = -1;
            int skippedCount = 0;
            int frameSeam = 0;
            bool alignmentUncertain = false, frameSamplingUncertain = false;
            int samplingUncertainFrames = 0;
            for (int e = 0; e < falling.Count; e++)
            {
                int edge = falling[e];
                while (frameSeam < seams.Length && seams[frameSeam] <= edge)
                {
                    // Never sew incomplete frames or desync summaries over
                    // a gap. Subsequent apparent start bits remain provisional.
                    frameStart = -1;
                    if (skippedCount > 0)
                    {
                        AddSkipped(result, firstSkipped, lastSkipped, skippedCount, fs);
                        firstSkipped = lastSkipped = -1;
                        skippedCount = 0;
                    }
                    alignmentUncertain = true;
                    frameSeam++;
                }
                int bit = (int)((words[edge] >> dat.Value) & 1);
                bool simultaneous = ((words[edge - 1] ^ words[edge]) & (1u << dat.Value)) != 0;
                if (frameStart < 0)
                {
                    if (bit == 0)
                    {
                        frameStart = edge;
                        frameFirstEdge = e;
                        bitCount = 1;
                        dataBits = 0;
                        parityBit = 0;
                        stopBit = 0;
                        frameSamplingUncertain = simultaneous;
                    }
                    else
                    {
                        if (firstSkipped < 0) firstSkipped = edge;
                        lastSkipped = edge;
                        skippedCount++;
                    }
                    continue;
                }
                frameSamplingUncertain |= simultaneous;
                bitCount++;
                if (bitCount <= 9)
                {
                    dataBits |= bit << (bitCount - 2);
                }
                else if (bitCount == 10)
                {
                    parityBit = bit;
                }
                else
                {
                    stopBit = bit;
                    // F-27: pending resync edges are chronologically BEFORE
                    // this frame; flush the desync summary now so it does not
                    // land in the table AFTER the byte it predates.
                    if (skippedCount > 0)
                    {
                        AddSkipped(result, firstSkipped, lastSkipped, skippedCount, fs);
                        firstSkipped = lastSkipped = -1;
                        skippedCount = 0;
                    }
                    int ones = 0;
                    for (int b = 0; b < 8; b++)
                    {
                        if (((dataBits >> b) & 1) == 1) ones++;
                    }
                    int wantParity = ones % 2 == 0 ? 1 : 0;
                    string text = Hex(dataBits) + " \u00b7 "
                        + dataBits.ToString(CultureInfo.InvariantCulture);
                    if (parityBit != wantParity)
                    {
                        text += " \u00b7 parity!";
                    }
                    if (stopBit != 1)
                    {
                        text += " \u00b7 stop!";
                    }
                    string uncertainty = "";
                    if (alignmentUncertain) uncertainty += " [uncertain: frame alignment]";
                    if (frameSamplingUncertain)
                    {
                        uncertainty += " [uncertain: clock/data transition]";
                        samplingUncertainFrames++;
                    }
                    result.Rows.Add(new DecoderRow(frameStart / fs, (edge + 1) / fs,
                        "ps2-byte", text + uncertainty));
                    result.Annotations.Add(new DecoderAnnotation(frameStart / fs,
                        (edge + 1) / fs, dat.Value, Hex(dataBits) + uncertainty));
                    if (!alignmentUncertain && !frameSamplingUncertain
                        && ObservedClockBitGuide.SameSegment(capture, frameStart, edge, seams))
                    {
                        // The first falling edge can follow an arbitrarily
                        // long idle-high interval; do not stretch its start
                        // guide back to a previous transaction's clock.
                        for (int cell = 1; cell < 11; cell++)
                        {
                            string label = cell <= 8
                                ? "b" + (cell - 1).ToString(CultureInfo.InvariantCulture)
                                : (cell == 9 ? "P" : "STOP");
                            if (!ObservedClockBitGuide.TryAdd(capture, clk.Value, dat.Value,
                                falling[frameFirstEdge + cell], false, label, seams, result)) omittedGuides++;
                        }
                    }
                    else omittedGuides += 10;
                    frameStart = -1;
                }
            }
            if (skippedCount > 0) AddSkipped(result, firstSkipped, lastSkipped, skippedCount, fs);
            if (samplingUncertainFrames > 0)
                result.Warnings.Add("PS/2 clock and data change in the same sample; physical edge order and the affected frame values are uncertain.");
            if (omittedGuides > 0)
                result.Warnings.Add("PS/2 bit guides omitted for uncertain frames, missing clock-cell boundaries, "
                    + "discontinuous segments or the display cap.");
            if (result.BitAnnotations.Count >= ObservedClockBitGuide.MaxAnnotations)
                result.Warnings.Add("PS/2 bit guides are capped at the first "
                    + ObservedClockBitGuide.MaxAnnotations + "; later cells may be missing, even in Live.");
            // Surface typed decoder faults on the actual wire, not just in
            // the text table. The point marker is never a fabricated frame.
            var markedErrors = new HashSet<double>();
            foreach (DecoderAnnotation a in result.Annotations)
                if (a.Label == "ERR") markedErrors.Add(a.StartSeconds);
            foreach (DecoderRow fault in result.Rows)
                if (fault.Kind == "ps2-desync" && markedErrors.Add(fault.StartSeconds))
                    result.Annotations.Add(new DecoderAnnotation(fault.StartSeconds,
                        fault.StartSeconds, dat.Value, "ERR"));
            result.AssignUnknownRowLanes(config.LaneOf(DatPin));
            return result;
        }

        private static void AddSkipped(DecoderResult result, int first, int last, int count, double fs)
        {
            result.Rows.Add(new DecoderRow(first / fs, last / fs, "ps2-desync",
                count.ToString(CultureInfo.InvariantCulture) + " clock edge(s) skipped while resyncing"));
        }

        private static string Hex(int value)
        {
            return "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
        }
    }
}
