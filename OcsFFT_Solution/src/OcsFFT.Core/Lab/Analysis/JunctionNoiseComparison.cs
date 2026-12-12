using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class JunctionNoiseComparisonPoint
    {
        public double FrequencyHz { get; internal set; }
        public double ChargedA { get; internal set; }
        public double ChargedB { get; internal set; }
        public double ChargedDifference { get; internal set; }
        public double? AChangePercent { get; internal set; }
        public double? BChangePercent { get; internal set; }
        public double? DifferenceChangePercent { get; internal set; }
        public double? AChangeDb { get; internal set; }
        public double? BChangeDb { get; internal set; }
        public double? DifferenceChangeDb { get; internal set; }
        public double? DifferenceToUncorrelatedRatio { get; internal set; }
        public double? RealCorrelation { get; internal set; }
        public double? CovariancePhaseChangeDegrees { get; internal set; }
    }
    public static class JunctionNoiseComparison
    {
        private static double? Percent(double a, double b)
        {
            return b > 0 ? (double?)JunctionNoiseAlgebra.F(100 * (a - b) / b) : null;
        }
        private static double? Db(double a, double b)
        {
            return a > 0 && b > 0 ? (double?)JunctionNoiseAlgebra.F(10 * (Math.Log10(a) - Math.Log10(b))) : null;
        }
        public static IReadOnlyList<JunctionNoiseComparisonPoint> Sample(JunctionNoiseReport report,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            report.Validate(cancellation);
            var rows = new List<JunctionNoiseComparisonPoint>();
            foreach (var point in report.Points)
            {
                cancellation.ThrowIfCancellationRequested();
                var c = point.Charged;
                var m = point.Memoryless;
                double? phase = null;
                if (c.CrossPhaseDegrees.HasValue && m.CrossPhaseDegrees.HasValue)
                {
                    double delta = c.CrossPhaseDegrees.Value - m.CrossPhaseDegrees.Value;
                    if (delta > 180) delta -= 360;
                    if (delta <= -180) delta += 360;
                    phase = delta;
                }
                double sum = JunctionNoiseAlgebra.F(c.A + c.B);
                double? correlation = null;
                if (c.A > 0 && c.B > 0)
                {
                    double value = JunctionNoiseAlgebra.F(c.Cross.Real / Math.Sqrt(c.A) / Math.Sqrt(c.B));
                    if (Math.Abs(value) > 1 + 1e-8)
                        throw new InvalidOperationException("Real cross correlation outside passive covariance range.");
                    correlation = Math.Max(-1, Math.Min(1, value));
                }
                rows.Add(new JunctionNoiseComparisonPoint
                {
                    FrequencyHz = point.FrequencyHz,
                    ChargedA = c.A,
                    ChargedB = c.B,
                    ChargedDifference = c.Difference,
                    AChangePercent = Percent(c.A, m.A),
                    BChangePercent = Percent(c.B, m.B),
                    DifferenceChangePercent = Percent(c.Difference, m.Difference),
                    AChangeDb = Db(c.A, m.A),
                    BChangeDb = Db(c.B, m.B),
                    DifferenceChangeDb = Db(c.Difference, m.Difference),
                    DifferenceToUncorrelatedRatio = sum > 0 ? (double?)(c.Difference / sum) : null,
                    RealCorrelation = correlation,
                    CovariancePhaseChangeDegrees = phase
                });
            }
            return rows.AsReadOnly();
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string O(double? value)
        {
            return value.HasValue ? N(value.Value) : "undefined";
        }
        public static string ToCsv(JunctionNoiseReport report, CancellationToken cancellation = default(CancellationToken))
        {
            var rows = Sample(report, cancellation);
            var csv = new StringBuilder("# Model comparisons, NOT calibrated error or physical uncertainty. Power ratios use 10log10, zero cases undefined without invented floor.\n");
            csv.AppendLine("frequency_Hz,charged_A_V2_per_Hz,charged_B_V2_per_Hz,charged_difference_V2_per_Hz,A_change_percent,B_change_percent,difference_change_percent,A_change_dB,B_change_dB,difference_change_dB,difference_to_uncorrelated_ratio,real_correlation,principal_cross_phase_change_deg");
            foreach (var row in rows)
                csv.Append(N(row.FrequencyHz)).Append(',').Append(N(row.ChargedA)).Append(',').Append(N(row.ChargedB)).Append(',')
                    .Append(N(row.ChargedDifference)).Append(',').Append(O(row.AChangePercent)).Append(',').Append(O(row.BChangePercent)).Append(',')
                    .Append(O(row.DifferenceChangePercent)).Append(',').Append(O(row.AChangeDb)).Append(',').Append(O(row.BChangeDb)).Append(',')
                    .Append(O(row.DifferenceChangeDb)).Append(',').Append(O(row.DifferenceToUncorrelatedRatio)).Append(',')
                    .Append(O(row.RealCorrelation)).Append(',').Append(O(row.CovariancePhaseChangeDegrees)).AppendLine();
            return csv.ToString();
        }
    }
}
