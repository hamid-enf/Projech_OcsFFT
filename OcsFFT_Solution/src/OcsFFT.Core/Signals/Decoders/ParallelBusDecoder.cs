// =====================================================================
// ENF OcsFFT - Core / Signals / Decoders / ParallelBusDecoder.cs
// ---------------------------------------------------------------------------
// R155 (Epoch 4.7): the PARALLEL BUS decoder (the L1 scan's missing
// breadth item). Pins read a bus the way a bench pod physically wires
// it: CONSECUTIVE lanes starting at d0 (bit 0 = the LSB), width 1..16.
//
//   * FREE-RUNNING (no clock mapped): one row per VALUE CHANGE -
//     consecutive identical values collapse into one span (a bus view,
//     not a sample dump);
//   * CLOCKED (the optional clk pin): the bus is sampled on the clock's
//     rising or falling edges - the Stage 6.1 edge rule (the first
//     sample is never an edge) - so the bus view and LogicAnalyzer.Edges
//     agree by construction; consecutive identical samples collapse;
//   * formats: hex (width-rounded digits), dec, bin;
//   * the row list caps at 4096 with a VISIBLE note row - never a
//     silent truncation (the WaveformMask/WaveformRules memory-honesty
//     convention);
//   * every config problem is a plain-language DecoderResult.Error -
//     never a throw (the house decoder rule).
//
// Row texts/spans are the Python mirror's output (mirror_r155.py).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The parallel-bus value decoder over consecutive lanes.</summary>
    public sealed class ParallelBusDecoder : IDecoder
    {
        /// <summary>Pin role of bit 0's lane (the bus occupies width consecutive lanes from here).</summary>
        public const string D0Pin = "d0";
        /// <summary>Optional pin role of the clock lane.</summary>
        public const string ClkPin = "clk";
        /// <summary>Option: bus width 1..16 (default "8").</summary>
        public const string WidthOption = "width";
        /// <summary>Option: clock edge rising/falling (default "rising").</summary>
        public const string EdgeOption = "edge";
        /// <summary>Option: value format hex/dec/bin (default "hex").</summary>
        public const string FormatOption = "format";

        /// <summary>The row cap (memory honesty on deep captures; a visible
        /// note row states the truncation).</summary>
        public const int RowCap = 4096;

        public string Name { get { return "Parallel bus"; } }
        public string Description
        {
            get { return "A width-bit bus on consecutive lanes from d0: free-running value changes, or clocked sampling on an optional clock lane."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(D0Pin, true), new DecoderPin(ClkPin, false) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            return Decode(capture, config, null);
        }

        /// <summary>Refuse a bus or clock that includes a disabled lane.
        /// Null preserves all lanes; a short mask fails closed.</summary>
        public DecoderResult Decode(LogicCapture capture, DecoderConfig config, bool[] laneMask)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? d0 = config.LaneOf(D0Pin);
            if (d0 == null)
            {
                result.Error = "The parallel bus needs the '" + D0Pin + "' pin mapped to a lane.";
                return result;
            }
            if (d0.Value < 0 || d0.Value >= capture.LaneCount)
            {
                result.Error = D0Pin + " lane " + d0.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            int? clk = config.LaneOf(ClkPin);
            if (clk != null && (clk.Value < 0 || clk.Value >= capture.LaneCount))
            {
                result.Error = ClkPin + " lane " + clk.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }

            string widthText = config.Option(WidthOption, "8").Trim();
            int width;
            if (!int.TryParse(widthText, NumberStyles.Integer, CultureInfo.InvariantCulture, out width)
                || width < 1 || width > 16)
            {
                result.Error = "The 'width' option must be 1..16 (got '" + widthText + "').";
                return result;
            }
            if (d0.Value + width > capture.LaneCount)
            {
                result.Error = "The bus needs lanes " + d0.Value + ".." + (d0.Value + width - 1)
                    + " but this capture has " + capture.LaneCount + " lanes.";
                return result;
            }
            if (laneMask != null)
            {
                for (int lane = d0.Value; lane < d0.Value + width; lane++)
                {
                    if (lane >= laneMask.Length || !laneMask[lane])
                    {
                        result.Error = "Bus lane D" + lane + " is not enabled.";
                        return result;
                    }
                }
                if (clk != null && (clk.Value >= laneMask.Length || !laneMask[clk.Value]))
                {
                    result.Error = "Clock lane D" + clk.Value + " is not enabled.";
                    return result;
                }
            }
            string format = config.Option(FormatOption, "hex").Trim();
            if (format != "hex" && format != "dec" && format != "bin")
            {
                result.Error = "The 'format' option must be hex/dec/bin (got '" + format + "').";
                return result;
            }
            string edge = config.Option(EdgeOption, "rising").Trim();
            if (edge != "rising" && edge != "falling")
            {
                result.Error = "The 'edge' option must be rising/falling (got '" + edge + "').";
                return result;
            }

            int mask = (1 << width) - 1;
            uint[] words = capture.Words;
            int n = words.Length;

            // The value spans: (first sample, value), consecutive repeats collapsed.
            var spans = new List<KeyValuePair<long, int>>();
            if (clk == null)
            {
                int last = -1;
                for (int i = 0; i < n; i++)
                {
                    int value = (int)((words[i] >> d0.Value) & mask);
                    if (value != last)
                    {
                        spans.Add(new KeyValuePair<long, int>(i, value));
                        last = value;
                    }
                }
            }
            else
            {
                bool prev = ((words[0] >> clk.Value) & 1u) != 0u;
                int last = -1;
                for (int i = 1; i < n; i++)
                {
                    bool level = ((words[i] >> clk.Value) & 1u) != 0u;
                    bool isEdge = edge == "rising" ? (!prev && level) : (prev && !level);
                    if (isEdge)
                    {
                        int value = (int)((words[i] >> d0.Value) & mask);
                        if (value != last)
                        {
                            spans.Add(new KeyValuePair<long, int>(i, value));
                            last = value;
                        }
                    }
                    prev = level;
                }
            }

            double fs = capture.SampleRateHz;
            bool capped = false;
            for (int k = 0; k < spans.Count; k++)
            {
                if (result.Rows.Count == RowCap)
                {
                    capped = true;
                    break;
                }
                long endSample = k + 1 < spans.Count ? spans[k + 1].Key : n;
                string text = FormatValue(spans[k].Value, width, format);
                result.Rows.Add(new DecoderRow(spans[k].Key / fs, endSample / fs, "bus", text));
                result.Annotations.Add(new DecoderAnnotation(spans[k].Key / fs,
                    endSample / fs, d0.Value, text));
            }
            if (capped && result.Rows.Count > 0)
            {
                // The VISIBLE truncation note (never silent).
                result.Rows.Add(new DecoderRow(result.Rows[result.Rows.Count - 1].StartSeconds,
                    (n - 1) / fs, "note",
                    "row cap reached (" + RowCap + ") — the rest of the capture was not decoded"));
            }
            return result;
        }

        private static string FormatValue(int value, int width, string format)
        {
            switch (format)
            {
                case "dec":
                    return value.ToString(CultureInfo.InvariantCulture);
                case "bin":
                {
                    var chars = new char[width];
                    for (int k = width - 1; k >= 0; k--)
                    {
                        chars[width - 1 - k] = (char)('0' + ((value >> k) & 1));
                    }
                    return "0b" + new string(chars);
                }
                default:
                    return "0x" + value.ToString("X" + ((width + 3) / 4),
                        CultureInfo.InvariantCulture);
            }
        }
    }
}
