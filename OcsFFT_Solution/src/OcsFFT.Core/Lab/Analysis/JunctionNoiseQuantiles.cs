using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class JunctionNoiseQuantile
    {
        public bool ChargeEnabled { get; internal set; }
        public string Channel { get; internal set; }
        public double Fraction { get; internal set; }
        public double? FrequencyHz { get; internal set; }
        public double TotalVariance { get; internal set; }
    }
    public static class JunctionNoiseQuantiles
    {
        private static double Select(JunctionNoisePower power, int channel)
        {
            return channel == 0 ? power.A : channel == 1 ? power.B : power.Difference;
        }
        private static double? Locate(JunctionNoiseReport report, bool charged, int channel, double fraction)
        {
            double total = Select(charged ? report.Charged : report.Memoryless, channel);
            if (total == 0)
                return null;
            if (fraction == 0)
                return report.Request.Band.StartHz;
            if (fraction == 1)
                return report.Request.Band.StopHz;
            double target = total * fraction;
            for (int i = 1; i < report.Points.Count; i++)
            {
                var left = report.Points[i - 1];
                var right = report.Points[i];
                double before = Select(charged ? left.CumulativeCharged : left.CumulativeMemoryless, channel);
                double after = Select(charged ? right.CumulativeCharged : right.CumulativeMemoryless, channel);
                if (after < target || after == before)
                    continue;
                double width = right.FrequencyHz - left.FrequencyHz;
                double p0 = Select(charged ? left.Charged : left.Memoryless, channel);
                double p1 = Select(charged ? right.Charged : right.Memoryless, channel);
                // Solve the monotone integrated LINEAR PSD within this interval
                // by bounded bisection. Interpolating cumulative variance linearly
                // would be inconsistent with the retained trapezoidal model.
                double lo = 0, hi = 1;
                double needed = target - before;
                for (int iteration = 0; iteration < 64; iteration++)
                {
                    double mid = (lo + hi) / 2;
                    double area = width * mid * (p0 * (1 - mid / 2) + p1 * mid / 2);
                    if (area < needed)
                        lo = mid;
                    else
                        hi = mid;
                }
                return JunctionNoiseAlgebra.F(left.FrequencyHz + width * (lo + hi) / 2);
            }
            throw new InvalidOperationException("Noise variance quantile is not bracketed by the retained integral.");
        }
        public static IReadOnlyList<JunctionNoiseQuantile> Sample(JunctionNoiseReport report, IEnumerable<double> fractions,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || fractions == null)
                throw new ArgumentNullException();
            report.Validate(cancellation);
            var selected = new List<double>();
            var seen = new HashSet<double>();
            foreach (double fraction in fractions)
            {
                if (!double.IsFinite(fraction) || fraction < 0 || fraction > 1 || !seen.Add(fraction))
                    throw new ArgumentException("Quantile fractions must be finite distinct values in [0,1].");
                selected.Add(fraction);
                if (selected.Count > 128)
                    throw new ArgumentException("At most 128 requested quantiles.");
            }
            if (selected.Count == 0)
                throw new ArgumentException("Request at least one noise variance quantile.");
            selected.Sort();
            var rows = new List<JunctionNoiseQuantile>();
            foreach (bool charged in new[] { true, false })
                for (int channel = 0; channel < 3; channel++)
                    foreach (double fraction in selected)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        rows.Add(new JunctionNoiseQuantile
                        {
                            ChargeEnabled = charged,
                            Channel = channel == 0 ? "A" : channel == 1 ? "B" : "A-B",
                            Fraction = fraction,
                            FrequencyHz = Locate(report, charged, channel, fraction),
                            TotalVariance = Select(charged ? report.Charged : report.Memoryless, channel)
                        });
                    }
            return rows.AsReadOnly();
        }
        public static string ToCsv(JunctionNoiseReport report, CancellationToken cancellation = default(CancellationToken))
        {
            var rows = Sample(report, new[] { .1, .5, .9 }, cancellation);
            var csv = new StringBuilder("# Frequencies containing 10/50/90 percent of finite-band variance; piecewise-linear PSD only, NOT device bandwidth or probabilities of noise amplitude\n");
            csv.AppendLine("model,channel,variance_fraction,frequency_Hz,total_variance_V2");
            foreach (var row in rows)
                csv.Append(row.ChargeEnabled ? "charged" : "memoryless").Append(',').Append(row.Channel).Append(',')
                    .Append(row.Fraction.ToString("G17", CultureInfo.InvariantCulture)).Append(',')
                    .Append(row.FrequencyHz.HasValue ? row.FrequencyHz.Value.ToString("G17", CultureInfo.InvariantCulture) : "undefined").Append(',')
                    .Append(row.TotalVariance.ToString("G17", CultureInfo.InvariantCulture)).AppendLine();
            return csv.ToString();
        }
    }
}
