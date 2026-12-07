// =====================================================================
// ENF OcsFFT - Core / Signals / LaneMeasurements.cs
// ---------------------------------------------------------------------------
// R154 (Epoch 4.7): the DIGITAL MEASUREMENT PANEL core (the L4 gap from
// the 50-device scan: pulse-width/period statistics + edge counts). The
// beyond-competitors angle: the statistics are built on Stage 6.1's own
// transition layer (LogicAnalyzer.Edges) - the SAME crossings the R152
// engine's lane view produces (pinned by a cross-engine self-test) - so
// a width-trigger hit and the width statistics can never disagree; bench
// LAs keep two engines that drift.
//
// What Stage 6.1 already ships (LaneStats): edge counts, min/max pulse
// widths IN SAMPLES, frequency. What L4 adds here: MEAN and POPULATION
// STANDARD DEVIATION of the complete high/low widths and rise-to-rise
// periods, everything in SECONDS, the DUTY CYCLE, first/last edge times
// in seconds, and a deterministic one-line summary for the panel.
//
// Honesty rules (documented, tested):
//   * only COMPLETE pulses are judged - the leading level before the
//     first edge and any trailing pulse cut by the capture end are never
//     invented (the Stage 6.1 rule, kept verbatim); the counts say so;
//   * NaN = not measurable, never a fabricated zero (every min/max/
//     mean/std is NaN when its count is 0; the duty cycle is NaN when
//     there is no complete high pulse or no complete period);
//   * frequency follows the 6.1 formula exactly -
//     (risingCount - 1) / (lastRising - firstRising) / fs - and is 0.0
//     when fewer than two rising edges exist (the established
//     convention, not changed here);
//   * the duty cycle = highMeanSeconds / periodMeanSeconds * 100 (the
//     ratio-of-means estimator, documented; a clean square reads 50.0).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The per-lane timing report (NaN = not measurable).</summary>
    public sealed class LaneMeasurementReport
    {
        /// <summary>Total edges (rises + falls).</summary>
        public int EdgeCount;
        /// <summary>Rising edges (0 -> 1).</summary>
        public int RisingCount;
        /// <summary>Falling edges (1 -> 0).</summary>
        public int FallingCount;
        /// <summary>Complete high pulses (rising -> next falling).</summary>
        public int HighCount;
        /// <summary>Complete low pulses (falling -> next rising).</summary>
        public int LowCount;
        /// <summary>Complete rise-to-rise periods.</summary>
        public int PeriodCount;
        /// <summary>Shortest complete high pulse (NaN when HighCount == 0).</summary>
        public double HighMinSeconds;
        /// <summary>Longest complete high pulse (NaN when HighCount == 0).</summary>
        public double HighMaxSeconds;
        /// <summary>Mean complete high pulse (NaN when HighCount == 0).</summary>
        public double HighMeanSeconds;
        /// <summary>Population standard deviation of the high widths.</summary>
        public double HighStdSeconds;
        /// <summary>Shortest complete low pulse (NaN when LowCount == 0).</summary>
        public double LowMinSeconds;
        /// <summary>Longest complete low pulse (NaN when LowCount == 0).</summary>
        public double LowMaxSeconds;
        /// <summary>Mean complete low pulse (NaN when LowCount == 0).</summary>
        public double LowMeanSeconds;
        /// <summary>Population standard deviation of the low widths.</summary>
        public double LowStdSeconds;
        /// <summary>Shortest rise-to-rise period (NaN when PeriodCount == 0).</summary>
        public double PeriodMinSeconds;
        /// <summary>Longest rise-to-rise period (NaN when PeriodCount == 0).</summary>
        public double PeriodMaxSeconds;
        /// <summary>Mean rise-to-rise period (NaN when PeriodCount == 0).</summary>
        public double PeriodMeanSeconds;
        /// <summary>Population standard deviation of the periods.</summary>
        public double PeriodStdSeconds;
        /// <summary>(risingCount - 1) / (lastRising - firstRising) / fs; 0.0
        /// when fewer than two rising edges (the Stage 6.1 convention).</summary>
        public double FrequencyHz;
        /// <summary>R149: the SPAN-RATIO duty — the high SAMPLE count
        /// inside [firstRising, lastRising) over that span, in percent
        /// (NaN when fewer than two rising edges — never invented).
        /// The old mean-high/mean-period ratio counted a complete
        /// trailing high the rise-to-rise span never measured (the
        /// mirror's trailing-high case read 100 % for a 50 % lane).
        /// The width statistics above keep their per-pulse meaning;
        /// this is the record's duty, exactly the bits' own.</summary>
        public double DutyCyclePercent;
        /// <summary>R149: the duty's one-sample resolution over the
        /// measured span (100 / spanSamples percent; NaN with the
        /// duty). It is the count's granularity — a phase-locked
        /// rational rate can still bias the BITS themselves (the
        /// pre-sampling truth is not in the capture), so read the
        /// third decimal as resolution, not as a guarantee.</summary>
        public double DutyResolutionPercent;
        /// <summary>First edge time (NaN when the lane never toggles).</summary>
        public double FirstEdgeSeconds;
        /// <summary>Last edge time (NaN when the lane never toggles).</summary>
        public double LastEdgeSeconds;

        /// <summary>The deterministic one-line panel summary, e.g.
        /// "D3: 19 edges · 1000.0 Hz · duty 50.000 % · high 0.500 ms (mean
        /// 0.500, sd 0.000)". InvariantCulture; n/a when not measurable.</summary>
        public string Summary(string laneName)
        {
            string name = string.IsNullOrWhiteSpace(laneName) ? "lane" : laneName;
            return name + ": " + EdgeCount + " edges · "
                + FrequencyHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz · duty "
                + Format(DutyCyclePercent, "F3") + " % · high "
                + FormatMs(HighMinSeconds) + ".." + FormatMs(HighMaxSeconds)
                + " ms (mean " + FormatMs(HighMeanSeconds) + ", sd "
                + FormatMs(HighStdSeconds) + ")";
        }

        private static string FormatMs(double seconds)
        {
            if (double.IsNaN(seconds)) return "n/a";
            return (seconds * 1000.0).ToString("F3", CultureInfo.InvariantCulture);
        }

        private static string Format(double value, string format)
        {
            if (double.IsNaN(value)) return "n/a";
            return value.ToString(format, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>The digital measurement panel core (L4), built on Stage
    /// 6.1's transition layer.</summary>
    public static class LaneMeasurements
    {
        /// <summary>Mean period in seconds from the total high and low samples
        /// of a known number of complete cycles. Returns 0 when the inputs do
        /// not describe measurable complete cycles.</summary>
        public static double AverageCyclePeriodSeconds(int cycles, double highSamples,
            double lowSamples, double sampleRateHz)
        {
            if (cycles <= 0 || double.IsNaN(highSamples) || double.IsInfinity(highSamples)
                || double.IsNaN(lowSamples) || double.IsInfinity(lowSamples)
                || highSamples <= 0.0 || lowSamples <= 0.0
                || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0.0) return 0.0;
            double totalSamples = highSamples + lowSamples;
            if (double.IsInfinity(totalSamples)) return 0.0;
            return (totalSamples / cycles) / sampleRateHz;
        }

        /// <summary>R180: fast-path overload skipping the 5M-sample scan in O(1)
        /// when LogicFilter.EdgesOfAll already proved the lane has zero transitions.</summary>
        public static LaneMeasurementReport Measure(LogicCapture capture, int lane, int knownTotalEdges)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            if (lane < 0 || lane >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("lane");
            }
            if (knownTotalEdges == 0)
            {
                return new LaneMeasurementReport
                {
                    HighMinSeconds = double.NaN,
                    HighMaxSeconds = double.NaN,
                    HighMeanSeconds = double.NaN,
                    HighStdSeconds = double.NaN,
                    LowMinSeconds = double.NaN,
                    LowMaxSeconds = double.NaN,
                    LowMeanSeconds = double.NaN,
                    LowStdSeconds = double.NaN,
                    PeriodMinSeconds = double.NaN,
                    PeriodMaxSeconds = double.NaN,
                    PeriodMeanSeconds = double.NaN,
                    PeriodStdSeconds = double.NaN,
                    FrequencyHz = 0.0,
                    DutyCyclePercent = double.NaN,
                    DutyResolutionPercent = double.NaN,
                    FirstEdgeSeconds = double.NaN,
                    LastEdgeSeconds = double.NaN
                };
            }
            return Measure(capture, lane);
        }

        /// <summary>Measure one lane of a logic capture. Only COMPLETE
        /// pulses are judged; NaN = not measurable (see the class
        /// header). The lane bounds follow LogicAnalyzer.Edges.</summary>
        public static LaneMeasurementReport Measure(LogicCapture capture, int lane)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            int[] seams = LogicFilter.BuildSeamIndexArray(
                capture.SampleCount, capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            if (seams.Length > 0)
            {
                return MeasureSegmented(capture, lane, seams);
            }
            // R700 (LA audit M10): the unsegmented record is measured in a
            // single streaming pass -- see MeasureStreaming below for why
            // that is the same report, not a near one. The segmented path
            // above keeps the edge-list form: seams are rare and the
            // bookkeeping is not worth duplicating.
            return MeasureStreaming(capture, lane);
        }

        /// <summary>R700: the unsegmented body of Measure, in ONE pass over
        /// the words, allocating nothing.
        ///
        /// What it replaces, for a 5 M-sample record and sixteen visible
        /// lanes (the audit's M10, measured at 95 ms inside a 407 ms
        /// synchronous publish):
        ///
        ///   * LogicAnalyzer.Edges walked the record TWICE per lane -- once
        ///     to count the transitions and once to fill the exact arrays
        ///     (R688's allocation fix, which is right for callers that WANT
        ///     the edge list);
        ///   * the R149 duty then walked the samples a THIRD time, between
        ///     the first and last rising edge;
        ///   * and three List&lt;double&gt; of pulse widths grew by doubling,
        ///     then were walked four more times each (min, max, mean, std).
        ///
        /// Sixteen lanes is up to 48 full passes over the record plus the
        /// edge arrays and the width lists as garbage. The panel never
        /// looks at an individual edge: it renders counts, extrema, means,
        /// standard deviations, a frequency and a duty. All of those are
        /// accumulable, so none of that memory has to exist.
        ///
        /// THE DUTY IS NOT APPROXIMATED. R149 defines it over the span
        /// [firstRising, lastRising), and that span is by construction a
        /// whole number of alternating high and low runs, so the high
        /// sample total is exactly the sum of the complete high pulse
        /// widths that START inside it -- the same samples the old loop
        /// counted one word at a time, added in the same order. The only
        /// high run that can start inside the span and still be the wrong
        /// one is the run opening at lastRising itself, which is not known
        /// to be last until the walk ends; it is tracked and subtracted.
        ///
        /// The moments are Welford's, not sum-of-squares: the old code took
        /// a mean and then re-walked the list accumulating (value - mean)^2,
        /// which is the numerically stable form, and a naive Sum(x^2) would
        /// have been a quiet accuracy regression on a long record. Welford
        /// keeps that stability in one pass. A perfect square wave still
        /// reports a standard deviation of exactly zero.</summary>
        private static LaneMeasurementReport MeasureStreaming(LogicCapture capture, int lane)
        {
            if (lane < 0 || lane >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("lane");
            }
            uint[] words = capture.Words;
            double fs = capture.SampleRateHz;
            // words[0] below is unconditional, exactly as LogicAnalyzer
            // .Edges reads it: LogicCapture.Words is readonly and the
            // constructor refuses an empty record, so a zero-length
            // capture cannot reach here. No guard is added for it --
            // an unreachable branch is a lie about what can happen.
            var report = new LaneMeasurementReport();
            uint mask = 1u << lane;
            var high = new RunningMoments();
            var low = new RunningMoments();
            var period = new RunningMoments();

            long firstEdge = -1;
            long lastEdge = -1;
            long firstRising = -1;
            long lastRising = -1;
            long prevEdge = -1;
            long prevRising = -1;
            bool prevEdgeWasRising = false;
            // The high run that most recently CLOSED, so that the one
            // opening at lastRising can be taken back out of the span.
            long lastHighStart = -1;
            long lastHighWidth = 0;
            long highSamples = 0;

            bool prev = (words[0] & mask) != 0u;
            for (int i = 1; i < words.Length; i++)
            {
                bool level = (words[i] & mask) != 0u;
                if (level == prev)
                {
                    continue;
                }
                report.EdgeCount++;
                if (level) report.RisingCount++;
                if (firstEdge < 0) firstEdge = i;
                lastEdge = i;

                if (prevEdge >= 0)
                {
                    long widthSamples = i - prevEdge;
                    double width = widthSamples / fs;
                    if (prevEdgeWasRising)
                    {
                        high.Add(width);
                        highSamples += widthSamples;
                        lastHighStart = prevEdge;
                        lastHighWidth = widthSamples;
                    }
                    else
                    {
                        low.Add(width);
                    }
                }
                if (level)
                {
                    if (firstRising < 0) firstRising = i;
                    if (prevRising >= 0)
                    {
                        period.Add((i - prevRising) / fs);
                    }
                    prevRising = i;
                    lastRising = i;
                }
                prevEdge = i;
                prevEdgeWasRising = level;
                prev = level;
            }

            report.FallingCount = report.EdgeCount - report.RisingCount;
            report.HighCount = high.Count;
            report.LowCount = low.Count;
            report.PeriodCount = period.Count;
            report.HighMinSeconds = high.Min;
            report.HighMaxSeconds = high.Max;
            report.HighMeanSeconds = high.Mean;
            report.HighStdSeconds = high.Std;
            report.LowMinSeconds = low.Min;
            report.LowMaxSeconds = low.Max;
            report.LowMeanSeconds = low.Mean;
            report.LowStdSeconds = low.Std;
            report.PeriodMinSeconds = period.Min;
            report.PeriodMaxSeconds = period.Max;
            report.PeriodMeanSeconds = period.Mean;
            report.PeriodStdSeconds = period.Std;
            report.FrequencyHz = report.RisingCount >= 2 && lastRising > firstRising
                ? (report.RisingCount - 1)
                    / ((double)(lastRising - firstRising) / fs)
                : 0.0;
            if (report.RisingCount >= 2 && lastRising > firstRising)
            {
                // Exactly the samples the R149 span covers: drop the run
                // that opens ON lastRising, which lies outside it.
                if (lastHighStart == lastRising)
                {
                    highSamples -= lastHighWidth;
                }
                long spanSamples = lastRising - firstRising;
                report.DutyCyclePercent = 100.0 * highSamples / spanSamples;
                report.DutyResolutionPercent = 100.0 / spanSamples;
            }
            else
            {
                report.DutyCyclePercent = double.NaN;
                report.DutyResolutionPercent = double.NaN;
            }
            report.FirstEdgeSeconds = report.EdgeCount > 0
                ? capture.SampleIndexToTimeSeconds(firstEdge) : double.NaN;
            report.LastEdgeSeconds = report.EdgeCount > 0
                ? capture.SampleIndexToTimeSeconds(lastEdge) : double.NaN;
            return report;
        }

        /// <summary>R700: count, extrema, mean and population standard
        /// deviation of a stream of pulse widths, with no list behind it.
        /// Welford's recurrence, so this matches the two-pass
        /// mean-then-(value - mean)^2 form the lists used, including
        /// reporting exactly zero for a constant stream. Empty = NaN
        /// everywhere, which is the "not measurable" law.</summary>
        private struct RunningMoments
        {
            public int Count;
            private double _min;
            private double _max;
            private double _mean;
            private double _m2;

            public void Add(double value)
            {
                if (Count == 0)
                {
                    _min = value;
                    _max = value;
                }
                else
                {
                    if (value < _min) _min = value;
                    if (value > _max) _max = value;
                }
                Count++;
                double delta = value - _mean;
                _mean += delta / Count;
                _m2 += delta * (value - _mean);
            }

            public double Min { get { return Count == 0 ? double.NaN : _min; } }
            public double Max { get { return Count == 0 ? double.NaN : _max; } }
            public double Mean { get { return Count == 0 ? double.NaN : _mean; } }
            public double Std
            {
                get
                {
                    if (Count == 0) return double.NaN;
                    double variance = _m2 / Count;
                    return variance <= 0.0 ? 0.0 : Math.Sqrt(variance);
                }
            }
        }

        /// <summary>R700: the pre-streaming implementation, kept and kept
        /// REACHABLE as the equivalence oracle for MeasureStreaming. It is
        /// the edge-list form -- LogicAnalyzer.Edges, three List&lt;double&gt;
        /// of widths, and the R149 duty counted one sample at a time -- and
        /// the self-test cross-checks the two field by field on randomised
        /// records, so the fast path can never quietly drift away from the
        /// arithmetic that was reviewed. Internal, not private: the only
        /// caller is the self-test, in this same assembly.</summary>
        internal static LaneMeasurementReport MeasureEdgeList(LogicCapture capture, int lane)
        {
            EdgeList edges = LogicAnalyzer.Edges(capture, lane);
            double fs = capture.SampleRateHz;

            var report = new LaneMeasurementReport
            {
                EdgeCount = edges.Count
            };
            foreach (bool rising in edges.Rising)
            {
                if (rising) report.RisingCount++;
            }
            report.FallingCount = edges.Count - report.RisingCount;

            var highs = new List<double>();
            var lows = new List<double>();
            for (int e = 0; e + 1 < edges.Count; e++)
            {
                double width = (edges.Indices[e + 1] - edges.Indices[e]) / fs;
                if (edges.Rising[e]) highs.Add(width);   // rising -> falling
                else lows.Add(width);                    // falling -> rising
            }

            var periods = new List<double>();
            long firstRising = -1, lastRising = -1;
            for (int e = 0; e < edges.Count; e++)
            {
                if (!edges.Rising[e]) continue;
                if (firstRising < 0) firstRising = edges.Indices[e];
                if (lastRising >= 0)
                {
                    periods.Add((edges.Indices[e] - lastRising) / fs);
                }
                lastRising = edges.Indices[e];
            }

            report.HighCount = highs.Count;
            report.LowCount = lows.Count;
            report.PeriodCount = periods.Count;
            report.HighMinSeconds = MinOf(highs);
            report.HighMaxSeconds = MaxOf(highs);
            report.HighMeanSeconds = MeanOf(highs);
            report.HighStdSeconds = StdOf(highs);
            report.LowMinSeconds = MinOf(lows);
            report.LowMaxSeconds = MaxOf(lows);
            report.LowMeanSeconds = MeanOf(lows);
            report.LowStdSeconds = StdOf(lows);
            report.PeriodMinSeconds = MinOf(periods);
            report.PeriodMaxSeconds = MaxOf(periods);
            report.PeriodMeanSeconds = MeanOf(periods);
            report.PeriodStdSeconds = StdOf(periods);
            report.FrequencyHz = report.RisingCount >= 2 && lastRising > firstRising
                ? (report.RisingCount - 1)
                    / ((double)(lastRising - firstRising) / fs)
                : 0.0;
            // R149: the span-ratio duty (see the field law). Counted on
            // the words directly — the same bits LogicAnalyzer.Edges
            // walked, so the two can never disagree about the lane.
            if (report.RisingCount >= 2 && lastRising > firstRising)
            {
                uint mask = 1u << lane;
                long highSamples = 0;
                for (long i = firstRising; i < lastRising; i++)
                {
                    if ((capture.Words[i] & mask) != 0u) highSamples++;
                }
                long spanSamples = lastRising - firstRising;
                report.DutyCyclePercent = 100.0 * highSamples / spanSamples;
                report.DutyResolutionPercent = 100.0 / spanSamples;
            }
            else
            {
                report.DutyCyclePercent = double.NaN;
                report.DutyResolutionPercent = double.NaN;
            }
            report.FirstEdgeSeconds = edges.Count > 0
                ? capture.SampleIndexToTimeSeconds(edges.Indices[0]) : double.NaN;
            report.LastEdgeSeconds = edges.Count > 0
                ? capture.SampleIndexToTimeSeconds(edges.Indices[edges.Count - 1]) : double.NaN;
            return report;
        }

        /// <summary>R174.6 (his «add measurement» panel, and the rule that has
        /// held all along: the card and the table may never disagree): the
        /// SAME report, measured inside a SAMPLE WINDOW — the glass box on the
        /// chart.
        ///
        /// The two honesty rules of the whole-round table still hold, and one
        /// new one names what a window IS:
        ///   * complete pulses only — a pulse the window cuts is not in the
        ///     min/mean/max (it is still part of the window's proportion);
        ///   * NaN = not measurable — a window with no complete period has no
        ///     frequency (not 0 Hz), a window with no complete high pulse has
        ///     no high statistics (not 0 s);
        ///   * duty uses complete rising-to-rising cycles when present (the
        ///     same R149 law as Measure); otherwise the window's high fraction
        ///     is a fallback, labelled by its finite-sample resolution.</summary>
        public static LaneMeasurementReport MeasureRange(LogicCapture capture, int lane,
                                                          int firstSample, int lastSample)
        {
            if (capture == null)
            {
                throw new ArgumentNullException("capture");
            }
            if (lane < 0 || lane >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("lane");
            }
            int n = capture.SampleCount;
            if (n <= 0) throw new ArgumentException("The capture holds no samples.");
            int i0 = Math.Max(0, Math.Min(n - 1, firstSample));
            int i1 = Math.Max(i0, Math.Min(n - 1, lastSample));
            var report = new LaneMeasurementReport();
            // F-35: a 2-sample range ([0, 1]) can hold one edge and a duty
            // cycle. Rejecting it (i1 - i0 < 2) threw away a valid measurement;
            // only a single-sample range measures nothing.
            if (i1 - i0 < 1)
            {
                report.FrequencyHz = double.NaN;
                report.HighMinSeconds = report.HighMaxSeconds = report.HighMeanSeconds = report.HighStdSeconds = double.NaN;
                report.LowMinSeconds = report.LowMaxSeconds = report.LowMeanSeconds = report.LowStdSeconds = double.NaN;
                report.PeriodMinSeconds = report.PeriodMaxSeconds = report.PeriodMeanSeconds = report.PeriodStdSeconds = double.NaN;
                report.DutyCyclePercent = double.NaN;
                report.DutyResolutionPercent = double.NaN;
                report.FirstEdgeSeconds = double.NaN;
                report.LastEdgeSeconds = double.NaN;
                return report;
            }
            double fs = capture.SampleRateHz;
            int[] seams = LogicFilter.BuildSeamIndexArray(
                n, capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            int seamCursor = 0;
            while (seamCursor < seams.Length && seams[seamCursor] <= i0)
            {
                seamCursor++;
            }
            var edgeSamples = new List<int>();
            var edgeRising = new List<bool>();
            var edgeEpoch = new List<int>();
            int epoch = 0;
            int level = capture.Level(lane, i0);
            long highSamples = 0;
            for (int i = i0; i <= i1; i++)
            {
                int here = capture.Level(lane, i);
                if (here == 1) highSamples++;
                if (i > i0)
                {
                    if (seamCursor < seams.Length && i == seams[seamCursor])
                    {
                        // R179 / R182: DMA burst boundary — re-seed level without
                        // fabricating a transition or chaining pulses across dead time.
                        seamCursor++;
                        epoch++;
                        level = here;
                        continue;
                    }
                    if (here != level)
                    {
                        edgeSamples.Add(i);
                        edgeRising.Add(here == 1);
                        edgeEpoch.Add(epoch);
                    }
                }
                level = here;
            }
            report.EdgeCount = edgeSamples.Count;
            foreach (bool rising in edgeRising)
            {
                if (rising) report.RisingCount++;
            }
            report.FallingCount = report.EdgeCount - report.RisingCount;

            var highs = new List<double>();
            var lows = new List<double>();
            for (int e = 0; e + 1 < edgeSamples.Count; e++)
            {
                if (edgeEpoch[e] != edgeEpoch[e + 1]) continue;
                double width = (edgeSamples[e + 1] - edgeSamples[e]) / fs;
                if (edgeRising[e]) highs.Add(width);
                else lows.Add(width);
            }
            var periods = new List<double>();
            int previousRise = -1;
            int previousRiseEpoch = -1;
            for (int e = 0; e < edgeSamples.Count; e++)
            {
                if (!edgeRising[e]) continue;
                if (previousRise >= 0 && previousRiseEpoch == edgeEpoch[e])
                {
                    periods.Add((edgeSamples[e] - previousRise) / fs);
                }
                previousRise = edgeSamples[e];
                previousRiseEpoch = edgeEpoch[e];
            }
            report.HighCount = highs.Count;
            report.LowCount = lows.Count;
            report.PeriodCount = periods.Count;
            report.HighMinSeconds = MinOf(highs);
            report.HighMaxSeconds = MaxOf(highs);
            report.HighMeanSeconds = MeanOf(highs);
            report.HighStdSeconds = StdOf(highs);
            report.LowMinSeconds = MinOf(lows);
            report.LowMaxSeconds = MaxOf(lows);
            report.LowMeanSeconds = MeanOf(lows);
            report.LowStdSeconds = StdOf(lows);
            report.PeriodMinSeconds = MinOf(periods);
            report.PeriodMaxSeconds = MaxOf(periods);
            report.PeriodMeanSeconds = MeanOf(periods);
            report.PeriodStdSeconds = StdOf(periods);
            // When the window contains complete rising-to-rising cycles,
            // use exactly the same duty law as Measure. Idle before/after a
            // burst is not part of a cycle. Do not join cycles across gaps.
            long dutySpan = 0, dutyHigh = 0;
            int firstRiseInEpoch = -1;
            int riseEpoch = -1;
            for (int e = 0; e < edgeSamples.Count; e++)
            {
                if (!edgeRising[e]) continue;
                if (riseEpoch != edgeEpoch[e])
                {
                    firstRiseInEpoch = edgeSamples[e];
                    riseEpoch = edgeEpoch[e];
                }
                else if (edgeSamples[e] > firstRiseInEpoch)
                {
                    // Incremental intervals are disjoint: the next cycle
                    // starts at the previous rise, not the first rise.
                    int prevRise = firstRiseInEpoch;
                    for (int i = prevRise; i < edgeSamples[e]; i++)
                        if ((capture.Words[i] & (1u << lane)) != 0) dutyHigh++;
                    dutySpan += edgeSamples[e] - prevRise;
                    firstRiseInEpoch = edgeSamples[e];
                }
            }
            long spanSamples = dutySpan > 0 ? dutySpan : i1 - i0 + 1;
            report.DutyCyclePercent = 100.0 * (dutySpan > 0 ? dutyHigh : highSamples) / spanSamples;
            report.DutyResolutionPercent = 100.0 / spanSamples;
            bool wholeRecord = i0 == 0 && i1 == n - 1;
            if (wholeRecord && periods.Count == 0)
            {
                // A full-range query must agree with Measure: no complete
                // cycle means duty is undefined and frequency is zero.
                report.FrequencyHz = 0.0;
                report.DutyCyclePercent = double.NaN;
                report.DutyResolutionPercent = double.NaN;
            }
            else
                report.FrequencyHz = periods.Count > 0
                    ? 1.0 / MeanOf(periods) : double.NaN;
            report.FirstEdgeSeconds = edgeSamples.Count > 0 ? capture.SampleIndexToTimeSeconds(edgeSamples[0]) : double.NaN;
            report.LastEdgeSeconds = edgeSamples.Count > 0 ? capture.SampleIndexToTimeSeconds(edgeSamples[edgeSamples.Count - 1]) : double.NaN;
            return report;
        }

        private static LaneMeasurementReport MeasureSegmented(LogicCapture capture, int lane, int[] seams)
        {
            if (lane < 0 || lane >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("lane");
            }
            double fs = capture.SampleRateHz;
            int n = capture.SampleCount;
            uint mask = 1u << lane;

            var report = new LaneMeasurementReport();
            var highs = new List<double>();
            var lows = new List<double>();
            var periods = new List<double>();
            long totalHighInSpans = 0;
            long totalSpanSamples = 0;
            long totalSpanPeriods = 0;
            int globalFirstEdge = -1;
            int globalLastEdge = -1;

            int segStart = 0;
            for (int sIdx = 0; sIdx <= seams.Length; sIdx++)
            {
                int segEnd = sIdx < seams.Length ? seams[sIdx] : n;
                if (segEnd - segStart >= 2)
                {
                    var segEdges = new List<int>();
                    var segRising = new List<bool>();
                    int prev = (capture.Words[segStart] & mask) != 0u ? 1 : 0;
                    for (int i = segStart + 1; i < segEnd; i++)
                    {
                        int here = (capture.Words[i] & mask) != 0u ? 1 : 0;
                        if (here != prev)
                        {
                            segEdges.Add(i);
                            segRising.Add(here == 1);
                            prev = here;
                        }
                    }

                    if (segEdges.Count > 0)
                    {
                        if (globalFirstEdge < 0) globalFirstEdge = segEdges[0];
                        globalLastEdge = segEdges[segEdges.Count - 1];
                        report.EdgeCount += segEdges.Count;
                        int segRiseCount = 0;
                        int firstRise = -1, lastRise = -1;
                        for (int e = 0; e < segEdges.Count; e++)
                        {
                            if (segRising[e])
                            {
                                segRiseCount++;
                                if (firstRise < 0) firstRise = segEdges[e];
                                if (lastRise >= 0)
                                {
                                    periods.Add((segEdges[e] - lastRise) / fs);
                                }
                                lastRise = segEdges[e];
                            }
                        }
                        report.RisingCount += segRiseCount;
                        report.FallingCount += segEdges.Count - segRiseCount;

                        for (int e = 0; e + 1 < segEdges.Count; e++)
                        {
                            double w = (segEdges[e + 1] - segEdges[e]) / fs;
                            if (segRising[e]) highs.Add(w);
                            else lows.Add(w);
                        }

                        if (segRiseCount >= 2 && lastRise > firstRise)
                        {
                            long segHigh = 0;
                            for (int i = firstRise; i < lastRise; i++)
                            {
                                if ((capture.Words[i] & mask) != 0u) segHigh++;
                            }
                            totalHighInSpans += segHigh;
                            totalSpanSamples += lastRise - firstRise;
                            totalSpanPeriods += segRiseCount - 1;
                        }
                    }
                }
                segStart = segEnd;
            }

            report.HighCount = highs.Count;
            report.LowCount = lows.Count;
            report.PeriodCount = periods.Count;
            report.HighMinSeconds = MinOf(highs);
            report.HighMaxSeconds = MaxOf(highs);
            report.HighMeanSeconds = MeanOf(highs);
            report.HighStdSeconds = StdOf(highs);
            report.LowMinSeconds = MinOf(lows);
            report.LowMaxSeconds = MaxOf(lows);
            report.LowMeanSeconds = MeanOf(lows);
            report.LowStdSeconds = StdOf(lows);
            report.PeriodMinSeconds = MinOf(periods);
            report.PeriodMaxSeconds = MaxOf(periods);
            report.PeriodMeanSeconds = MeanOf(periods);
            report.PeriodStdSeconds = StdOf(periods);
            if (totalSpanSamples > 0 && totalSpanPeriods > 0)
            {
                report.FrequencyHz = totalSpanPeriods / (totalSpanSamples / fs);
                report.DutyCyclePercent = 100.0 * totalHighInSpans / totalSpanSamples;
                report.DutyResolutionPercent = 100.0 / totalSpanSamples;
            }
            else
            {
                report.FrequencyHz = 0.0;
                report.DutyCyclePercent = double.NaN;
                report.DutyResolutionPercent = double.NaN;
            }
            report.FirstEdgeSeconds = globalFirstEdge >= 0 ? capture.SampleIndexToTimeSeconds(globalFirstEdge) : double.NaN;
            report.LastEdgeSeconds = globalLastEdge >= 0 ? capture.SampleIndexToTimeSeconds(globalLastEdge) : double.NaN;
            return report;
        }

        // ---- NaN-honest statistics ---------------------------------------

        private static double MinOf(List<double> values)
        {
            if (values.Count == 0) return double.NaN;
            double best = values[0];
            for (int i = 1; i < values.Count; i++)
            {
                if (values[i] < best) best = values[i];
            }
            return best;
        }

        private static double MaxOf(List<double> values)
        {
            if (values.Count == 0) return double.NaN;
            double best = values[0];
            for (int i = 1; i < values.Count; i++)
            {
                if (values[i] > best) best = values[i];
            }
            return best;
        }

        private static double MeanOf(List<double> values)
        {
            if (values.Count == 0) return double.NaN;
            double sum = 0;
            foreach (double value in values) sum += value;
            return sum / values.Count;
        }

        /// <summary>Population standard deviation (divide by N).</summary>
        private static double StdOf(List<double> values)
        {
            if (values.Count == 0) return double.NaN;
            double mean = MeanOf(values);
            double sumSquares = 0;
            foreach (double value in values)
            {
                double delta = value - mean;
                sumSquares += delta * delta;
            }
            return Math.Sqrt(sumSquares / values.Count);
        }
    }
}
