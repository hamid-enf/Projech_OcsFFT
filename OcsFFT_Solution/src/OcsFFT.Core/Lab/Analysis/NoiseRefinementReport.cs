using System;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class NoiseRefinementReport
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
            var trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public string ToText(CancellationToken cancellation = default(CancellationToken))
        {
            var text = new StringBuilder();
            text.AppendLine("NESTED FREQUENCY-GRID NOISE REFINEMENT");
            text.AppendLine(RepeatedGridStabilityObserved
                ? "Two consecutive comparisons met every requested variance-change tolerance."
                : "Maximum requested levels reached WITHOUT two consecutive passing comparisons.");
            text.AppendLine("This is observed grid stability only, NOT a guaranteed quadrature error bound or physical accuracy certificate.");
            text.Append("Tolerance: |fine-coarse| <= ").Append(Number(Settings.AbsoluteVarianceTolerance))
                .Append(" V^2 + ").Append(Number(Settings.RelativeTolerance)).AppendLine(" * max(coarse,fine).");
            text.AppendLine("The same rule is applied separately to total, each source, each band, and each band/source variance.");
            text.AppendLine("Absolute tolerance is per compared quantity, not a shared total error budget. A loose absolute tolerance may hide weak sources.");
            text.Append("Requested schedule: ");
            foreach (int count in Settings.PointSchedule)
                text.Append(count).Append(' ');
            text.AppendLine();
            text.Append("Solved levels: ").Append(Levels.Count).Append("; actual solved samples: ").Append(ActualSolvedPoints)
                .Append("; maximum scheduled samples: ").Append(Settings.TotalScheduledPoints).AppendLine();
            text.Append("Preflight whole-schedule dense/bias work estimate: ").Append(Number(PlannedDenseWork)).AppendLine();
            text.AppendLine("The work estimate is a refusal guard, not measured wall time or memory usage.");
            foreach (var level in Levels)
            {
                cancellation.ThrowIfCancellationRequested();
                text.Append("\nLevel ").Append(level.Index).Append("; points ").Append(level.PointCount)
                    .Append("; variance ").Append(Number(level.Variance)).Append(" V^2; RMS ")
                    .Append(Number(level.RmsVolts)).AppendLine(" V");
                text.Append("Embedded coarse-grid difference: ").Append(Number(level.EmbeddedQuadratureDifference)).AppendLine(" V^2 (not an error bound)");
                if (!level.PassedComparison.HasValue)
                {
                    text.AppendLine("Baseline only; no preceding grid comparison.");
                    continue;
                }
                int failed = 0;
                NoiseRefinementDelta largest = null;
                foreach (var delta in level.Deltas)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (!delta.Passed)
                        failed++;
                    if (largest == null || delta.AbsoluteChange > largest.AbsoluteChange)
                        largest = delta;
                }
                text.Append("Comparison: ").Append(level.PassedComparison.Value ? "PASS" : "NOT MET")
                    .Append("; failed quantities ").Append(failed).Append(" / ").Append(level.Deltas.Count)
                    .Append("; consecutive passes ").Append(level.ConsecutivePassingComparisons).AppendLine();
                text.Append("Maximum shared-grid relative total PSD change: ")
                    .Append(Number(level.MaximumSharedGridRelativePsdChange)).AppendLine();
                if (largest != null)
                    text.Append("Largest absolute variance change: ").Append(largest.Quantity).Append(" / ")
                        .Append(largest.Primitive).Append(" / ").Append(largest.Mechanism).Append("; ")
                        .Append(Number(largest.AbsoluteChange)).AppendLine(" V^2");
                int shown = 0;
                foreach (var delta in level.Deltas)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (delta.Passed || shown >= 24)
                        continue;
                    shown++;
                    text.Append("  ").Append(delta.Quantity).Append("; owner ").Append(delta.Primitive)
                        .Append("; mechanism ").Append(delta.Mechanism).Append("; band ")
                        .Append(delta.BandIndex.HasValue ? (delta.BandIndex.Value + 1).ToString(CultureInfo.InvariantCulture) : "n/a")
                        .Append("; coarse/fine ").Append(Number(delta.CoarseVariance)).Append(" / ")
                        .Append(Number(delta.FineVariance)).Append("; change ").Append(Number(delta.AbsoluteChange))
                        .Append("; allowed ").Append(Number(delta.AllowedChange)).AppendLine(" V^2");
                }
                if (failed > shown)
                    text.AppendLine("Text failure list truncated at 24; CSV retains every comparison, including passes.");
            }
            text.AppendLine("\nINTERPRETATION AND REMAINING LIMITS");
            text.AppendLine("Each level performs a fresh deterministic bias/transfer solve on a nested logarithmic grid; no interpolation is substituted for new frequency solves.");
            text.AppendLine("Only the finest completed spectrum and bands are retained; comparisons preserve coarser integrated quantities, not all coarser raw spectra.");
            text.AppendLine("Identical shared-frequency samples must reproduce total PSD within 1e-8 relative; inconsistent observations refuse instead of being labeled convergence.");
            text.AppendLine("A narrow resonance can lie between all sampled grids. Repeated passing comparisons do not prove its absence.");
            text.AppendLine("No Richardson extrapolation, asymptotic convergence-order assumption, or automatic extension outside the selected band.");
            text.AppendLine("Noise-model omissions and low-frequency n=1 diffusion restrictions remain unchanged; this process adds numerical sampling, not missing physics.");
            text.AppendLine("Zero variance can meet a change tolerance, but remains zero modeled power only, not evidence of a noiseless physical circuit.");
            text.AppendLine("Cancellation, work limits, malformed ledgers or solve failure publish no partial refinement result.");
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            var csv = new StringBuilder();
            csv.AppendLine("# Nested logarithmic noise refinement; observed stability only, NOT a guaranteed error bound");
            csv.AppendLine("# Source and band variance comparisons inherit all finest-spectrum physical assumptions and exclusions");
            csv.AppendLine("relative_tolerance,absolute_variance_tolerance_V2,audit_bands,actual_solved_points,planned_points,planned_dense_work,two_consecutive_passes");
            csv.Append(Number(Settings.RelativeTolerance)).Append(',').Append(Number(Settings.AbsoluteVarianceTolerance))
                .Append(',').Append(Settings.AuditBands).Append(',').Append(ActualSolvedPoints).Append(',')
                .Append(Settings.TotalScheduledPoints).Append(',').Append(Number(PlannedDenseWork)).Append(',')
                .Append(RepeatedGridStabilityObserved ? "true" : "false").AppendLine();
            csv.AppendLine("level,points,variance_V2,RMS_V,embedded_quadrature_difference_V2,comparison_passed,consecutive_passes,shared_grid_max_relative_PSD_change");
            foreach (var level in Levels)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(level.Index).Append(',').Append(level.PointCount).Append(',').Append(Number(level.Variance))
                    .Append(',').Append(Number(level.RmsVolts)).Append(',').Append(Number(level.EmbeddedQuadratureDifference))
                    .Append(',').Append(level.PassedComparison.HasValue ? level.PassedComparison.Value ? "true" : "false" : "baseline")
                    .Append(',').Append(level.ConsecutivePassingComparisons).Append(',')
                    .Append(Number(level.MaximumSharedGridRelativePsdChange)).AppendLine();
            }
            csv.AppendLine("level,quantity,primitive,mechanism,band_1based,coarse_variance_V2,fine_variance_V2,absolute_change_V2,relative_change,allowed_change_V2,passed");
            foreach (var level in Levels)
                foreach (var delta in level.Deltas)
                {
                    cancellation.ThrowIfCancellationRequested();
                    csv.Append(level.Index).Append(',').Append(Cell(delta.Quantity)).Append(',')
                        .Append(Cell(delta.Primitive.Value)).Append(',').Append(Cell(delta.Mechanism)).Append(',')
                        .Append(delta.BandIndex.HasValue ? (delta.BandIndex.Value + 1).ToString(CultureInfo.InvariantCulture) : "")
                        .Append(',').Append(Number(delta.CoarseVariance)).Append(',').Append(Number(delta.FineVariance))
                        .Append(',').Append(Number(delta.AbsoluteChange)).Append(',').Append(Optional(delta.RelativeChange))
                        .Append(',').Append(Number(delta.AllowedChange)).Append(',').Append(delta.Passed ? "true" : "false").AppendLine();
                }
            csv.AppendLine("# Change tolerances do not bound true unsampled spectrum error; no out-of-band extrapolation");
            return csv.ToString();
        }
    }
}
