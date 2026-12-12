using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class JunctionNoiseBand
    {
        public double StartHz { get; internal set; }
        public double StopHz { get; internal set; }
        public int InteriorSamples { get; internal set; }
        public JunctionNoisePower Charged { get; internal set; }
        public JunctionNoisePower Memoryless { get; internal set; }
        public double? RelativeAVarianceChangePercent { get; internal set; }
        public double? RelativeBVarianceChangePercent { get; internal set; }
        public double? RelativeDifferenceVarianceChangePercent { get; internal set; }
    }
    public static class JunctionNoiseBands
    {
        private static JunctionNoisePower Interpolate(JunctionNoisePower left, JunctionNoisePower right, double fraction)
        {
            if (fraction < 0 || fraction > 1 || !double.IsFinite(fraction))
                throw new ArgumentException("Noise spectral interpolation outside bracket.");
            double other = 1 - fraction;
            return JunctionNoiseAlgebra.Power(other * left.A + fraction * right.A, other * left.B + fraction * right.B,
                other * left.Cross + fraction * right.Cross, other * left.Difference + fraction * right.Difference);
        }
        private static JunctionNoisePower At(JunctionNoiseReport report, double frequency, bool charged)
        {
            for (int i = 0; i < report.Points.Count; i++)
            {
                var point = report.Points[i];
                if (point.FrequencyHz == frequency)
                    return charged ? point.Charged : point.Memoryless;
                if (point.FrequencyHz > frequency && i > 0)
                {
                    var left = report.Points[i - 1];
                    double fraction = (frequency - left.FrequencyHz) / (point.FrequencyHz - left.FrequencyHz);
                    return Interpolate(charged ? left.Charged : left.Memoryless, charged ? point.Charged : point.Memoryless, fraction);
                }
            }
            throw new ArgumentException("Band boundary outside retained junction noise spectrum.");
        }
        private static JunctionNoisePower Integrate(JunctionNoiseReport report, double start, double stop, bool charged)
        {
            var total = JunctionNoiseAlgebra.Empty();
            var previous = At(report, start, charged);
            double last = start;
            foreach (var point in report.Points)
                if (point.FrequencyHz > start && point.FrequencyHz < stop)
                {
                    var power = charged ? point.Charged : point.Memoryless;
                    total = JunctionNoiseAlgebra.Trapezoid(total, previous, power, point.FrequencyHz - last);
                    previous = power;
                    last = point.FrequencyHz;
                }
            return JunctionNoiseAlgebra.Trapezoid(total, previous, At(report, stop, charged), stop - last);
        }
        private static double? Relative(double charged, double memoryless)
        {
            return memoryless > 0 ? (double?)JunctionNoiseAlgebra.F(100 * (charged - memoryless) / memoryless) : null;
        }
        public static IReadOnlyList<JunctionNoiseBand> Logarithmic(JunctionNoiseReport report, int count,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || count < 1 || count > 128)
                throw new ArgumentException("Use 1..128 logarithmic junction noise audit bands.");
            report.Validate(cancellation);
            var rows = new List<JunctionNoiseBand>();
            double first = report.Request.Band.StartHz;
            double stop = report.Request.Band.StopHz;
            double logStart = Math.Log(first);
            double logStop = Math.Log(stop);
            double left = first;
            for (int i = 0; i < count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double right = i == count - 1 ? stop : Math.Exp(logStart + (logStop - logStart) * (i + 1) / count);
                if (right <= left)
                    throw new ArgumentException("Audit band edges are numerically indistinct.");
                var charged = Integrate(report, left, right, true);
                var memoryless = Integrate(report, left, right, false);
                int interior = 0;
                foreach (var point in report.Points)
                    if (point.FrequencyHz > left && point.FrequencyHz < right)
                        interior++;
                rows.Add(new JunctionNoiseBand
                {
                    StartHz = left,
                    StopHz = right,
                    InteriorSamples = interior,
                    Charged = charged,
                    Memoryless = memoryless,
                    RelativeAVarianceChangePercent = Relative(charged.A, memoryless.A),
                    RelativeBVarianceChangePercent = Relative(charged.B, memoryless.B),
                    RelativeDifferenceVarianceChangePercent = Relative(charged.Difference, memoryless.Difference)
                });
                left = right;
            }
            CheckClosure(rows, report);
            return rows.AsReadOnly();
        }
        private static void CheckClosure(IReadOnlyList<JunctionNoiseBand> rows, JunctionNoiseReport report)
        {
            var charged = new List<JunctionNoisePower>();
            var memoryless = new List<JunctionNoisePower>();
            foreach (var row in rows)
            {
                charged.Add(row.Charged);
                memoryless.Add(row.Memoryless);
            }
            foreach (bool model in new[] { true, false })
            {
                var sum = JunctionNoiseAlgebra.Sum(model ? charged : memoryless);
                var expected = model ? report.Charged : report.Memoryless;
                double scale = Math.Max(expected.A, expected.B);
                foreach (var difference in new[] { sum.A - expected.A, sum.B - expected.B,
                    sum.Cross.Real - expected.Cross.Real, sum.Cross.Imaginary - expected.Cross.Imaginary, sum.Difference - expected.Difference })
                    if (scale == 0 ? difference != 0 : Math.Abs(difference) / scale > 1e-8)
                        throw new InvalidOperationException("Piecewise-linear subband covariance fails whole-band closure.");
            }
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string O(double? value)
        {
            return value.HasValue ? N(value.Value) : "undefined";
        }
        public static string ToCsv(JunctionNoiseReport report, int count, CancellationToken cancellation = default(CancellationToken))
        {
            var rows = Logarithmic(report, count, cancellation);
            var csv = new StringBuilder("# Subbands integrate piecewise-LINEAR frequency PSD/cross PSD; interpolated boundaries add no new physics or convergence evidence\n");
            csv.AppendLine("start_Hz,stop_Hz,interior_samples,model,A_variance_V2,B_variance_V2,cross_real_V2,cross_imag_V2,difference_variance_V2,coherence,relative_A_change_percent,relative_B_change_percent,relative_difference_change_percent");
            foreach (var row in rows)
                foreach (bool charged in new[] { true, false })
                {
                    var power = charged ? row.Charged : row.Memoryless;
                    csv.Append(N(row.StartHz)).Append(',').Append(N(row.StopHz)).Append(',').Append(row.InteriorSamples).Append(',')
                        .Append(charged ? "charged" : "memoryless").Append(',').Append(N(power.A)).Append(',').Append(N(power.B)).Append(',')
                        .Append(N(power.Cross.Real)).Append(',').Append(N(power.Cross.Imaginary)).Append(',').Append(N(power.Difference)).Append(',')
                        .Append(O(power.Coherence)).Append(',').Append(O(row.RelativeAVarianceChangePercent)).Append(',')
                        .Append(O(row.RelativeBVarianceChangePercent)).Append(',').Append(O(row.RelativeDifferenceVarianceChangePercent)).AppendLine();
                }
            return csv.ToString();
        }
    }
}
