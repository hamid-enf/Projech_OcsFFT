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
        /// <summary>Optional validity gate. Unmapped preserves ungated behaviour.</summary>
        public const string EnablePin = "en";
        /// <summary>Option: enable polarity high/low (default "high").</summary>
        public const string EnableLevelOption = "enable_level";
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
            get { return "A width-bit bus on consecutive lanes from d0: free-running or clocked, with an optional enable gate."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(D0Pin, true), new DecoderPin(ClkPin, false),
                new DecoderPin(EnablePin, false) }; }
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
            // R713 (v2 audit B/M-1): count only what this window owns.
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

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

            int? enable = config.LaneOf(EnablePin);
            if (enable != null && (enable.Value < 0 || enable.Value >= capture.LaneCount))
            {
                result.Error = EnablePin + " lane " + enable.Value + " is outside this capture's 0.."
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
            if (clk != null && clk.Value >= d0.Value && clk.Value < d0.Value + width)
            {
                result.Error = "The clock lane must differ from all bus data lanes.";
                return result;
            }
            if (enable != null && ((enable.Value >= d0.Value && enable.Value < d0.Value + width)
                || (clk != null && enable.Value == clk.Value)))
            {
                result.Error = "The enable lane must differ from the bus lanes and clock.";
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
                if (enable != null && (enable.Value >= laneMask.Length || !laneMask[enable.Value]))
                {
                    result.Error = "Enable lane D" + enable.Value + " is not enabled.";
                    return result;
                }
            }
            string enableLevel = config.Option(EnableLevelOption, "high").Trim();
            if (enableLevel != "high" && enableLevel != "low")
            {
                result.Error = "The 'enable_level' option must be high/low (got '" + enableLevel + "').";
                return result;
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

            // A seam is not an observed bus or clock transition. End the
            // old span at the boundary; free-running values can start from
            // the first retained sample, but clocked values need a new edge
            // observed wholly inside the next segment. Keep at most RowCap
            // completed spans: an additional span proves the visible cap.
            int[] seams = LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts);
            if (seams.Length > 0)
                result.Warnings.Add("Parallel bus has discontinuities: spans stop at known seams and clock edges across gaps are not inferred; missing time is unknown.");
            var spans = new List<BusSpan>();
            int activeStart = -1, activeValue = -1, seamCursor = 0;
            bool activeUncertain = false;
            bool previousClock = clk != null && ((words[0] >> clk.Value) & 1u) != 0u;
            int coincidentEnableEdges = 0, coincidentDataEdges = 0;
            int omittedGuides = 0;      // R655 (R-06): cells the guide refused
            bool capped = false;
            for (int i = 0; i < n; i++)
            {
                bool boundary = seamCursor < seams.Length && i == seams[seamCursor];
                if (boundary)
                {
                    seamCursor++;
                    if (activeStart >= 0)
                    {
                        if (spans.Count < RowCap)
                            spans.Add(new BusSpan(activeStart, i, activeValue, activeUncertain));
                        else capped = true;
                        activeStart = -1;
                        if (capped) break;
                    }
                }
                bool observed = clk == null;
                if (clk != null)
                {
                    bool level = ((words[i] >> clk.Value) & 1u) != 0u;
                    observed = i > 0 && !boundary
                        && (edge == "rising" ? (!previousClock && level) : (previousClock && !level));
                    previousClock = level;
                    if (observed && enable != null
                        && ((words[i - 1] ^ words[i]) & (1u << enable.Value)) != 0)
                    {
                        // At this resolution the gate and sampling-edge order
                        // is unknown; omit this ambiguous value rather than guess.
                        observed = false;
                        coincidentEnableEdges++;
                    }
                }
                bool enabled = enable == null
                    || ((((words[i] >> enable.Value) & 1u) != 0u) == (enableLevel == "high"));
                if (!enabled && activeStart >= 0)
                {
                    if (spans.Count < RowCap)
                        spans.Add(new BusSpan(activeStart, i, activeValue, activeUncertain));
                    else capped = true;
                    activeStart = -1;
                    if (capped) break;
                }
                if (!observed || !enabled) continue;
                int value = (int)((words[i] >> d0.Value) & mask);
                // R655 (R-06, «پوشش تمام پروتکل‌ها»): one cell per data
                // lane per STROBE, bounded by the observed opposite clock
                // edges around this sampling edge. The parallel bus is
                // the clearest case of the gap this round found: it is
                // the one decoder whose whole value is "N lanes on one
                // strobe", and the chart could not show which strobe a
                // lane's level belonged to. Unclocked buses get nothing
                // here on purpose -- with no clock on the wire there is
                // no observed boundary to draw, and inventing one would
                // be the span division B-7 forbids.
                if (clk != null
                    && result.BitAnnotations.Count < ObservedClockBitGuide.MaxAnnotations)
                {
                    for (int lane = 0; lane < width; lane++)
                    {
                        if (!ObservedClockBitGuide.TryAdd(capture, clk.Value,
                                d0.Value + lane, i, edge == "rising",
                                "D" + lane.ToString(CultureInfo.InvariantCulture),
                                seams, result)
                            && result.CountsSample(i))   // R713
                        {
                            omittedGuides++;
                        }
                    }
                }
                else if (clk != null && result.CountsSample(i))
                    omittedGuides += width;
                // A bus level changing in the sampling interval is visible,
                // but the physical order of clock and data is not. Separate
                // certainty changes even for equal adjacent sampled values.
                bool uncertain = clk != null
                    && (((words[i - 1] ^ words[i]) >> d0.Value) & (uint)mask) != 0;
                if (uncertain) coincidentDataEdges++;
                if (activeStart < 0 || value != activeValue || uncertain != activeUncertain)
                {
                    if (activeStart >= 0)
                    {
                        if (spans.Count < RowCap)
                            spans.Add(new BusSpan(activeStart, i, activeValue, activeUncertain));
                        else capped = true;
                    }
                    if (spans.Count >= RowCap) { capped = true; break; }
                    activeStart = i;
                    activeValue = value;
                    activeUncertain = uncertain;
                }
            }
            if (!capped && activeStart >= 0)
            {
                if (spans.Count < RowCap) spans.Add(new BusSpan(activeStart, n, activeValue, activeUncertain));
                else capped = true;
            }

            // R655 (R-06): the cells the guide refused, named.
            // R627: omitted cells are a COUNT -- they add across merged
            // decode windows -- so they ride the counted channel.
            if (omittedGuides > 0)
                result.AddCountedWarning("Parallel bus bit guides omitted for ", omittedGuides,
                    " cell(s): a boundary clock edge was missing in the same "
                    + "continuous segment, or the display cap was reached.");
            if (clk == null)
                result.Warnings.Add("Parallel bus has no clock lane mapped, so no bit "
                    + "cells are drawn: with nothing on the wire to bound them, any "
                    + "cell here would be a division of a span rather than a measurement.");
            if (coincidentEnableEdges > 0)
                result.Warnings.Add("Parallel bus enable and clock changed in the same sample; physical edge order is unknown, so ambiguous samples were omitted.");
            if (coincidentDataEdges > 0)
                result.Warnings.Add("Parallel bus data and clock changed in the same sample; physical edge order is unknown, so affected values are uncertain.");
            double fs = capture.SampleRateHz;
            for (int k = 0; k < spans.Count; k++)
            {
                BusSpan span = spans[k];
                string text = FormatValue(span.Value, width, format)
                    + (span.Uncertain ? " [uncertain: clock/data transition]" : "");
                result.Rows.Add(new DecoderRow(span.Start / fs, span.End / fs, "bus", text, d0.Value)
                { OwnedLaneMask = (uint)mask << d0.Value });
                result.Annotations.Add(new DecoderAnnotation(span.Start / fs, span.End / fs, d0.Value, text));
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

        private struct BusSpan
        {
            public readonly int Start, End, Value;
            public readonly bool Uncertain;
            public BusSpan(int start, int end, int value, bool uncertain)
            { Start = start; End = end; Value = value; Uncertain = uncertain; }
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
