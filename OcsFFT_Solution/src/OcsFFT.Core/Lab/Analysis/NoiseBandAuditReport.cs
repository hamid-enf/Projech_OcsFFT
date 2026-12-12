using System;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class NoiseBandAudit
    {
        private static string Number(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Optional(double? value)
        {
            return value.HasValue ? Number(value.Value) : "undefined";
        }
        private static string Cell(string value)
        {
            value = value ?? "";
            string trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public string ToText()
        {
            var text = new StringBuilder();
            text.AppendLine("SAMPLED NOISE BAND / GRID AUDIT");
            text.Append("Band: ").Append(Number(StartHz)).Append(" .. ").Append(Number(StopHz)).AppendLine(" Hz");
            text.Append("Original points: ").Append(OriginalPointCount).Append("; attributed sources: ").Append(SourceCount).AppendLine();
            text.Append("Variance: ").Append(Number(Variance)).Append(" V^2; RMS: ").Append(Number(RmsVolts)).AppendLine(" V");
            text.Append("Band partition closure residual: ").Append(Number(PartitionResidual)).AppendLine(" V^2");
            text.Append("Maximum pointwise source closure residual: ").Append(Number(SourceClosureResidual)).AppendLine(" V^2/Hz");
            text.Append("Power centroid: ").Append(Optional(PowerCentroidHz)).AppendLine(" Hz");
            text.Append("Observed grid peak: ").Append(Optional(ObservedPeakHz)).Append(" Hz; PSD ")
                .Append(Number(ObservedPeakDensity)).AppendLine(" V^2/Hz");
            text.Append("Finite-band variance / observed peak PSD: ").Append(Optional(PeakEquivalentBandwidthHz)).AppendLine(" Hz");
            text.AppendLine("This peak-equivalent width is NOT a calibrated receiver ENBW or an unbounded noise bandwidth.");
            text.AppendLine("\nBAND PARTITION (linear-Hz piecewise-linear PSD integration)");
            for (int i = 0; i < Bands.Count; i++)
            {
                var band = Bands[i];
                text.Append(i + 1).Append(": ").Append(Number(band.StartHz)).Append(" .. ").Append(Number(band.StopHz))
                    .Append(" Hz; variance ").Append(Number(band.Variance)).Append(" V^2; RMS ")
                    .Append(Number(band.RmsVolts)).Append(" V; total fraction ").Append(Optional(band.FractionOfTotal))
                    .Append("; intersected original intervals ").Append(band.IntersectedGridIntervals).AppendLine();
                foreach (var source in band.Sources)
                    text.Append("  ").Append(source.Primitive).Append(" / ").Append(source.Mechanism)
                        .Append(": ").Append(Number(source.Variance)).Append(" V^2; band fraction ")
                        .Append(Optional(source.FractionOfBand)).AppendLine();
            }
            text.AppendLine("\nCUMULATIVE MODELED POWER QUANTILES (not confidence intervals)");
            foreach (var quantile in Quantiles)
                text.Append(Number(quantile.Fraction)).Append(": ").Append(Optional(quantile.FrequencyHz)).AppendLine(" Hz");
            int recommended = 0;
            foreach (var interval in Intervals)
                if (interval.ReviewRecommended)
                    recommended++;
            text.Append("\nIntervals recommended for review: ").Append(recommended).Append(" / ").Append(Intervals.Count).AppendLine();
            int displayed = 0;
            foreach (var interval in Intervals)
            {
                if (!interval.ReviewRecommended || displayed >= 32)
                    continue;
                displayed++;
                text.Append("  ").Append(Number(interval.StartHz)).Append(" .. ").Append(Number(interval.StopHz))
                    .Append(" Hz; power fraction ").Append(Optional(interval.FractionOfTotal))
                    .Append("; endpoint contrast ").Append(Number(interval.EndpointContrast))
                    .Append("; suggested geometric midpoint ").Append(Number(interval.SuggestedMidpointHz)).AppendLine(" Hz");
            }
            if (recommended > displayed)
                text.AppendLine("Text lists first 32 review intervals; CSV retains ALL original intervals.");
            text.AppendLine("Review flags: endpoint contrast >0.5, interval power fraction >0.1, or frequency ratio >2.");
            text.AppendLine("These are transparent sampling heuristics, NOT error bounds, convergence evidence, or proof that unflagged intervals are resolved.");
            text.AppendLine("No circuit was re-solved and no new frequency was sampled. Suggested midpoints are suggestions only.");
            text.AppendLine("Narrow hidden resonances and omitted noise physics cannot be detected from this sampled ledger.");
            text.AppendLine("All source independence, bias, temperature, receiver weighting and validity restrictions of the original spectrum remain in force.");
            text.AppendLine("Fractions partition included modeled variance only. RMS contributions do not add; variances do.");
            text.AppendLine("Zero total power has undefined quantiles, centroid, peak and fractions. No out-of-band extrapolation is performed.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv = new StringBuilder();
            csv.AppendLine("# Sampled noise band audit; piecewise-linear PSD over linear Hz; no circuit re-solve");
            csv.AppendLine("# Review flags are sampling heuristics, not convergence or physical accuracy certificates");
            csv.AppendLine("# Inherits all original spectrum model exclusions, temperature, receiver and independence assumptions");
            csv.AppendLine("start_Hz,stop_Hz,points,sources,total_variance_V2,RMS_V,partition_residual_V2,pointwise_closure_residual_V2_per_Hz,power_centroid_Hz,observed_peak_Hz,observed_peak_PSD_V2_per_Hz,finite_band_peak_equivalent_width_Hz");
            csv.Append(Number(StartHz)).Append(',').Append(Number(StopHz)).Append(',').Append(OriginalPointCount)
                .Append(',').Append(SourceCount).Append(',').Append(Number(Variance)).Append(',').Append(Number(RmsVolts))
                .Append(',').Append(Number(PartitionResidual)).Append(',').Append(Number(SourceClosureResidual))
                .Append(',').Append(Optional(PowerCentroidHz)).Append(',').Append(Optional(ObservedPeakHz))
                .Append(',').Append(Number(ObservedPeakDensity)).Append(',').Append(Optional(PeakEquivalentBandwidthHz)).AppendLine();
            csv.AppendLine("band,start_Hz,stop_Hz,variance_V2,RMS_V,fraction_of_total,intersected_grid_intervals");
            for (int i = 0; i < Bands.Count; i++)
            {
                var band = Bands[i];
                csv.Append(i + 1).Append(',').Append(Number(band.StartHz)).Append(',').Append(Number(band.StopHz))
                    .Append(',').Append(Number(band.Variance)).Append(',').Append(Number(band.RmsVolts))
                    .Append(',').Append(Optional(band.FractionOfTotal)).Append(',').Append(band.IntersectedGridIntervals).AppendLine();
            }
            csv.AppendLine("band,primitive,mechanism,variance_V2,RMS_V,fraction_of_band");
            for (int i = 0; i < Bands.Count; i++)
                foreach (var source in Bands[i].Sources)
                    csv.Append(i + 1).Append(',').Append(Cell(source.Primitive.Value)).Append(',').Append(Cell(source.Mechanism))
                        .Append(',').Append(Number(source.Variance)).Append(',').Append(Number(source.RmsVolts))
                        .Append(',').Append(Optional(source.FractionOfBand)).AppendLine();
            csv.AppendLine("cumulative_power_fraction,frequency_Hz");
            foreach (var quantile in Quantiles)
                csv.Append(Number(quantile.Fraction)).Append(',').Append(Optional(quantile.FrequencyHz)).AppendLine();
            csv.AppendLine("interval_start_Hz,interval_stop_Hz,variance_V2,fraction_of_total,endpoint_contrast,log_frequency_width,suggested_midpoint_Hz,review_recommended");
            foreach (var interval in Intervals)
                csv.Append(Number(interval.StartHz)).Append(',').Append(Number(interval.StopHz))
                    .Append(',').Append(Number(interval.Variance)).Append(',').Append(Optional(interval.FractionOfTotal))
                    .Append(',').Append(Number(interval.EndpointContrast)).Append(',').Append(Number(interval.LogarithmicWidth))
                    .Append(',').Append(Number(interval.SuggestedMidpointHz)).Append(',').Append(interval.ReviewRecommended ? "true" : "false").AppendLine();
            csv.AppendLine("# All bands partition the finite sampled band; undefined entries are intentional for zero modeled power");
            return csv.ToString();
        }
    }
}
