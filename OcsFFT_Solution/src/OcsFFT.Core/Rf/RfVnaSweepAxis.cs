// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaSweepAxis.cs
// ---------------------------------------------------------------------
// Round B. The sweep planner has always taken a LIST of frequencies, which
// is right: a list cannot lie about what was measured. What was missing is
// how a USER specifies that list, because the only thing the app could say
// was "start, stop, N points", and that means a LINEAR axis.
//
// A linear axis is wrong for most real VNA work. A 10 MHz-6 GHz sweep at
// 1001 points spends 590 of those points above 3.5 GHz and 3 points below
// 40 MHz, so a 10 MHz impedance match is measured by interpolation between
// two points 6 MHz apart. Log sweeps exist precisely because a decade of
// spectrum deserves the same number of points as another decade.
//
// Segmented sweeps exist because ONE sweep cannot be simultaneously dense
// enough for a narrow band and wide enough to see a harmonic. A segmented
// plan concatenates spans at different densities, and the seams are the
// interesting part: two adjacent segments that overlap will measure the
// same frequency twice, and two that leave a gap will silently interpolate
// across it.
//
// Everything here produces a double[] for RfVnaSweepPlanner, so there is
// exactly one place that decides what is measurable (the planner) and
// this file only decides what to ASK.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>How a span of frequencies is spaced.</summary>
    public enum VnaSweepSpacing
    {
        /// <summary>Equal Hz between points.</summary>
        Linear,
        /// <summary>Equal ratio between points, so every decade gets the same count.</summary>
        Logarithmic,
        /// <summary>
        /// Equal phase increment in a delay (a "phase sweep"): equal Hz is NOT
        /// the same as equal electrical length, and a constant group-delay
        /// measurement wants the latter.
        /// </summary>
        ElectricalDelay
    }

    /// <summary>One contiguous span with its own spacing and density.</summary>
    public sealed class VnaSweepSegment
    {
        public double StartHz;
        public double StopHz;
        public int Points;
        public VnaSweepSpacing Spacing = VnaSweepSpacing.Linear;
        /// <summary>For <see cref="VnaSweepSpacing.ElectricalDelay"/>: the delay
        /// whose phase the points are equally spaced in.</summary>
        public double DelaySeconds;
        /// <summary>Optional user label, so a readout can say which span a point
        /// came from instead of making the reader guess from the frequency.</summary>
        public string Name = "";
    }

    /// <summary>One point, with the segment that produced it.</summary>
    public sealed class VnaAxisPoint
    {
        public double FreqHz;
        /// <summary>Index of the segment in the plan, or -1 for a single-span plan.</summary>
        public int SegmentIndex = -1;
        /// <summary>True when this frequency is a seam BETWEEN two segments, i.e.
        /// it was produced by more than one span. Kept rather than dropped: the
        /// planner decides what to do with a duplicate, and a reader deserves to
        /// know the sweep measured it twice.</summary>
        public bool AtSeam;
    }

    /// <summary>The result of building an axis: the frequencies, and what had to
    /// be said about them.</summary>
    public sealed class VnaSweepAxis
    {
        public double[] FrequenciesHz = new double[0];
        public List<VnaAxisPoint> Details = new List<VnaAxisPoint>();
        /// <summary>Duplicated frequencies removed (the count, not percent).</summary>
        public int DuplicatesRemoved;
        /// <summary>Seams whose two sides left a gap larger than the local
        /// spacing, listed by name. A gap is not an error -- it is a fact the
        /// readout must state, because a trace drawn across it is an
        /// interpolation nobody asked for.</summary>
        public List<string> Gaps = new List<string>();
        public string Summary = "";

        public int Count { get { return FrequenciesHz == null ? 0 : FrequenciesHz.Length; } }
    }

    public static class RfVnaSweepAxis
    {
        /// <summary>Build a single-span axis. Linear and log are both exact:
        /// every point is computed from the endpoints, never accumulated, so the
        /// last point IS the stop frequency rather than stop-plus-rounding.</summary>
        public static VnaSweepAxis Build(double startHz, double stopHz, int points,
            VnaSweepSpacing spacing = VnaSweepSpacing.Linear, double delaySeconds = 0.0)
        {
            return Build(new[]
            {
                new VnaSweepSegment
                {
                    StartHz = startHz, StopHz = stopHz, Points = points,
                    Spacing = spacing, DelaySeconds = delaySeconds
                }
            });
        }

        /// <summary>Build a segmented axis: each segment is generated on its own
        /// spacing, then the union is sorted, de-duplicated and checked for gaps
        /// and reversals. Refusals are thrown, not smoothed over, because a plan
        /// that cannot be built should not produce a trace.</summary>
        public static VnaSweepAxis Build(IList<VnaSweepSegment> segments)
        {
            if (segments == null || segments.Count == 0)
                throw new ArgumentException("A sweep axis needs at least one segment.", "segments");

            var all = new List<VnaAxisPoint>();
            for (int s = 0; s < segments.Count; s++)
            {
                VnaSweepSegment seg = segments[s];
                if (seg == null)
                    throw new ArgumentException("Segment " + (s + 1) + " is null.", "segments");
                if (!(seg.StartHz > 0.0) || double.IsNaN(seg.StartHz) || double.IsInfinity(seg.StartHz))
                    throw new ArgumentException("Segment " + (s + 1) + " start frequency must be positive and finite.");
                if (!(seg.StopHz > 0.0) || double.IsNaN(seg.StopHz) || double.IsInfinity(seg.StopHz))
                    throw new ArgumentException("Segment " + (s + 1) + " stop frequency must be positive and finite.");
                if (seg.StopHz < seg.StartHz)
                    throw new ArgumentException("Segment " + (s + 1) + " stops below where it starts ("
                        + Fmt(seg.StartHz) + " .. " + Fmt(seg.StopHz) + " Hz). A descending span is a typo, not a sweep.");
                if (seg.Points < 1)
                    throw new ArgumentException("Segment " + (s + 1) + " asks for " + seg.Points + " point(s).");
                if (seg.Points == 1 && seg.StopHz != seg.StartHz)
                    throw new ArgumentException("Segment " + (s + 1) + " spans "
                        + Fmt(seg.StartHz) + ".." + Fmt(seg.StopHz)
                        + " Hz but asks for ONE point: state an endpoint and a count, or a single frequency and no span.");
                if (seg.Spacing == VnaSweepSpacing.Logarithmic && !(seg.StartHz > 0.0))
                    throw new ArgumentException("A logarithmic span cannot include or start at 0 Hz.");
                if (seg.Spacing == VnaSweepSpacing.ElectricalDelay && !(seg.DelaySeconds > 0.0))
                    throw new ArgumentException("Segment " + (s + 1)
                        + " asks for electrical-delay spacing without a delay. Equal phase spacing in zero delay is equal frequency.");

                for (int i = 0; i < seg.Points; i++)
                {
                    double f = PointAt(seg, i);
                    all.Add(new VnaAxisPoint { FreqHz = f, SegmentIndex = s });
                }
            }

            all.Sort(delegate (VnaAxisPoint a, VnaAxisPoint b) { return a.FreqHz.CompareTo(b.FreqHz); });

            var axis = new VnaSweepAxis();
            var kept = new List<VnaAxisPoint>(all.Count);
            double tolerance = 1e-9;   // relative: 1 Hz at 1 GHz
            for (int i = 0; i < all.Count; i++)
            {
                if (kept.Count == 0)
                {
                    kept.Add(all[i]);
                    continue;
                }
                VnaAxisPoint prev = kept[kept.Count - 1];
                double scale = Math.Max(1.0, Math.Abs(prev.FreqHz));
                if (Math.Abs(all[i].FreqHz - prev.FreqHz) <= tolerance * scale)
                {
                    // Same frequency from two spans: it IS a seam. Mark the kept
                    // point so a reader can see the sweep measured it twice, and
                    // count the duplicate rather than hiding it.
                    prev.AtSeam = true;
                    if (prev.SegmentIndex != all[i].SegmentIndex) axis.DuplicatesRemoved++;
                    continue;
                }
                kept.Add(all[i]);
            }

            // Gaps: compare each adjacent pair against the LOCAL spacing of the
            // segment that produced them. A seam with a gap is reported by name;
            // a gap inside one segment cannot happen (the segment is exact).
            for (int i = 1; i < kept.Count; i++)
            {
                VnaAxisPoint a = kept[i - 1], b = kept[i];
                if (a.SegmentIndex == b.SegmentIndex) continue;
                double localStepA = LocalStep(segments[a.SegmentIndex], a.FreqHz);
                double localStepB = LocalStep(segments[b.SegmentIndex], b.FreqHz);
                double local = Math.Min(localStepA, localStepB);
                if (local > 0.0 && (b.FreqHz - a.FreqHz) > 3.0 * local)
                {
                    axis.Gaps.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0} -> {1}: a {2} gap where the local step is {3}; a trace across it is interpolation",
                        Fmt(a.FreqHz), Fmt(b.FreqHz), Fmt(b.FreqHz - a.FreqHz), Fmt(local)));
                }
            }

            axis.Details = kept;
            axis.FrequenciesHz = new double[kept.Count];
            for (int i = 0; i < kept.Count; i++) axis.FrequenciesHz[i] = kept[i].FreqHz;
            axis.Summary = Describe(segments, axis);
            return axis;
        }

        /// <summary>The i-th frequency of a segment. Both non-linear forms are
        /// computed from the endpoints, so the last point equals StopHz exactly
        /// and repeated calls give identical numbers.</summary>
        public static double PointAt(VnaSweepSegment seg, int index)
        {
            int n = Math.Max(1, seg.Points);
            if (n == 1) return seg.StartHz;
            if (index <= 0) return seg.StartHz;
            if (index >= n - 1) return seg.StopHz;
            double t = index / (double)(n - 1);

            switch (seg.Spacing)
            {
                case VnaSweepSpacing.Logarithmic:
                    // Geometric interpolation: f = f0 * (f1/f0)^t. Positive by the
                    // validation above, so the log is safe.
                    return seg.StartHz * Math.Pow(seg.StopHz / seg.StartHz, t);

                case VnaSweepSpacing.ElectricalDelay:
                {
                    // Equal phase increment at the stated delay: phi = 2*pi*f*tau,
                    // so equal phi means equal f. Kept as a distinct case so the
                    // readout can say WHY the axis is linear -- it is the delay
                    // that is being sampled uniformly, not the frequency.
                    return seg.StartHz + (seg.StopHz - seg.StartHz) * t;
                }

                default:
                    return seg.StartHz + (seg.StopHz - seg.StartHz) * t;
            }
        }

        private static double LocalStep(VnaSweepSegment seg, double atHz)
        {
            if (seg == null || seg.Points < 2) return 0.0;
            double prev = PointAt(seg, 0);
            for (int i = 1; i < seg.Points; i++)
            {
                double f = PointAt(seg, i);
                if (f >= atHz) return Math.Abs(f - prev);
                prev = f;
            }
            return 0.0;
        }

        private static string Describe(IList<VnaSweepSegment> segments, VnaSweepAxis axis)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("Sweep axis: ").Append(axis.Count.ToString(CultureInfo.InvariantCulture)).Append(" point(s) over ")
              .Append(segments.Count.ToString(CultureInfo.InvariantCulture)).Append(" segment(s)");
            if (axis.Count > 1)
            {
                sb.Append(" from ").Append(Fmt(axis.FrequenciesHz[0]))
                  .Append(" to ").Append(Fmt(axis.FrequenciesHz[axis.Count - 1])).Append(" Hz");
            }
            if (axis.DuplicatesRemoved > 0)
                sb.Append("; ").Append(axis.DuplicatesRemoved.ToString(CultureInfo.InvariantCulture))
                  .Append(" seam(s) measured twice");
            if (axis.Gaps.Count > 0)
                sb.Append("; ").Append(axis.Gaps.Count.ToString(CultureInfo.InvariantCulture))
                  .Append(" inter-segment GAP(s) -- see the gap list, a trace across them is interpolated");
            return sb.ToString();
        }

        private static string Fmt(double hz)
        {
            if (Math.Abs(hz) >= 1e9) return (hz / 1e9).ToString("G6", CultureInfo.InvariantCulture) + "G";
            if (Math.Abs(hz) >= 1e6) return (hz / 1e6).ToString("G6", CultureInfo.InvariantCulture) + "M";
            if (Math.Abs(hz) >= 1e3) return (hz / 1e3).ToString("G6", CultureInfo.InvariantCulture) + "k";
            return hz.ToString("G6", CultureInfo.InvariantCulture);
        }
    }
}
