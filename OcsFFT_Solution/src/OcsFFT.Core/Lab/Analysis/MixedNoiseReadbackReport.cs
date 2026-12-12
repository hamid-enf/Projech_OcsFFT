using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class MixedNoiseMapReport
    {
        public string ReadbackToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            var csv = new StringBuilder("# Single sinusoid at EACH selected frequency, not simultaneous tones. Signal RMS from peak phasor; same ideal receiver weighting as finite-band noise.\n");
            csv.AppendLine("scenario,frequency_Hz,cold_signal_RMS_V,hot_signal_RMS_V,cold_band_noise_RMS_V,hot_band_noise_RMS_V,cold_SNR_power,hot_SNR_power,cold_SNR_dB,hot_SNR_dB");
            for (int i = 0; i < Scenarios.Count; i++)
                foreach (var row in Readbacks(i, cancellation).Signals)
                    csv.Append(i).Append(',').Append(N(row.FrequencyHz)).Append(',').Append(N(row.AmbientSignalRmsVolts)).Append(',')
                        .Append(N(row.HeatedSignalRmsVolts)).Append(',').Append(N(row.AmbientBandNoiseRmsVolts)).Append(',')
                        .Append(N(row.HeatedBandNoiseRmsVolts)).Append(',').Append(O(row.AmbientSignalToNoisePowerRatio)).Append(',')
                        .Append(O(row.HeatedSignalToNoisePowerRatio)).Append(',').Append(O(row.AmbientSignalToNoiseDecibels)).Append(',')
                        .Append(O(row.HeatedSignalToNoiseDecibels)).AppendLine();
            csv.AppendLine("scenario,group,sources,cold_variance,hot_variance,source_law_allocation,transfer_allocation,fraction_hot_variance");
            for (int i = 0; i < Scenarios.Count; i++)
                foreach (var row in Readbacks(i, cancellation).Partitions)
                    csv.Append(i).Append(',').Append(Cell(row.Group)).Append(',').Append(row.Sources).Append(',')
                        .Append(N(row.AmbientVariance)).Append(',').Append(N(row.HeatedVariance)).Append(',').Append(N(row.SourceLawAllocation))
                        .Append(',').Append(N(row.TransferAllocation)).Append(',').Append(O(row.FractionOfHeatedVariance)).AppendLine();
            csv.AppendLine("# Dominance changes are sampled brackets, not solved source crossover frequencies. Exact ties retain first stable source; all-zero samples have no dominant source.");
            csv.AppendLine("scenario,left_frequency_Hz,right_frequency_Hz,left_source,left_mechanism,right_source,right_mechanism");
            for (int i = 0; i < Scenarios.Count; i++)
                foreach (var row in Readbacks(i, cancellation).DominanceChanges)
                    csv.Append(i).Append(',').Append(N(row.LeftFrequencyHz)).Append(',').Append(N(row.RightFrequencyHz)).Append(',')
                        .Append(Cell(row.LeftSource.Value)).Append(',').Append(Cell(row.LeftMechanism)).Append(',')
                        .Append(Cell(row.RightSource.Value)).Append(',').Append(Cell(row.RightMechanism)).AppendLine();
            csv.AppendLine("# Grid diagnostics describe the sampled PSD only; cancellation can hide local curvature in global fine/coarse difference. Neither local nor global difference bounds missing spectral features or physical model error.");
            csv.AppendLine("scenario,sum_abs_local_quadrature_differences,abs_global_difference,max_chord_deviation_PSD,max_relative_chord_deviation,undefined_log_slopes");
            for (int i = 0; i < Scenarios.Count; i++)
            {
                var row = AuditGrid(i, cancellation);
                csv.Append(i).Append(',').Append(N(row.SumAbsoluteIntervalDifferences)).Append(',').Append(N(row.AbsoluteGlobalDifference)).Append(',')
                    .Append(N(row.MaximumChordDeviationDensity)).Append(',').Append(O(row.MaximumRelativeChordDeviation)).Append(',')
                    .Append(row.UndefinedSlopeCount).AppendLine();
            }
            csv.AppendLine("scenario,left_Hz,middle_Hz,right_Hz,fine_variance,coarse_variance,signed_difference,chord_deviation_PSD,relative_chord_deviation,left_log_slope,right_log_slope");
            for (int i = 0; i < Scenarios.Count; i++)
                foreach (var row in AuditGrid(i, cancellation).Intervals)
                    csv.Append(i).Append(',').Append(N(row.StartHz)).Append(',').Append(N(row.MiddleHz)).Append(',').Append(N(row.StopHz)).Append(',')
                        .Append(N(row.FineVariance)).Append(',').Append(N(row.CoarseVariance)).Append(',').Append(N(row.SignedQuadratureDifference)).Append(',')
                        .Append(N(row.ChordDeviationDensity)).Append(',').Append(O(row.RelativeChordDeviation)).Append(',')
                        .Append(O(row.LeftLogSlope)).Append(',').Append(O(row.RightLogSlope)).AppendLine();
            csv.Append(NeighborsToCsv(cancellation));
            return csv.ToString();
        }
    }
}
