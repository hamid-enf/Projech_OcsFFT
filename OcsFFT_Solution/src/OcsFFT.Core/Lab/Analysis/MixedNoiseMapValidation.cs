using System;
using System.Collections.Generic;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class MixedNoiseMapReport
    {
        private static void Same(double actual, double expected, string name)
        {
            if (!double.IsFinite(actual) || !double.IsFinite(expected) || actual != expected)
                throw new InvalidOperationException("Mixed-noise retained " + name + " changed or is nonfinite.");
        }
        private static void Spectrum(DiffusionNoiseReport spectrum, IReadOnlyList<MixedNoiseEmitter> emitters,
            ElectrothermalMapBand band, CancellationToken token)
        {
            if (spectrum == null || spectrum.Points.Count != band.Points || spectrum.SourceSpectra.Count != emitters.Count)
                throw new InvalidOperationException("Mixed-noise retained spectrum lacks complete points/sources.");
            var frequencies = band.Frequencies();
            double variance = 0;
            for (int source = 0; source < emitters.Count; source++)
            {
                token.ThrowIfCancellationRequested();
                var row = spectrum.SourceSpectra[source];
                if (row.Primitive != emitters[source].Primitive || row.Mechanism != emitters[source].Mechanism || row.OutputDensities.Count != band.Points)
                    throw new InvalidOperationException("Mixed-noise source identity or spectral coverage changed.");
                double integral = 0;
                for (int i = 0; i < band.Points; i++)
                {
                    double density = row.OutputDensities[i];
                    if (!double.IsFinite(density) || density < 0)
                        throw new InvalidOperationException("Mixed-noise retained source PSD is not finite/nonnegative.");
                    if (i > 0)
                    {
                        double halfWidth = (frequencies[i] - frequencies[i - 1]) / 2;
                        integral += halfWidth * row.OutputDensities[i - 1] + halfWidth * density;
                    }
                }
                MixedNoiseArithmetic.Closure(integral, row.IntegratedVariance, integral + row.IntegratedVariance);
                variance += integral;
            }
            MixedNoiseArithmetic.Closure(variance, spectrum.Variance, variance + spectrum.Variance);
            double cumulative = 0;
            for (int i = 0; i < band.Points; i++)
            {
                double density = 0;
                foreach (var source in spectrum.SourceSpectra)
                    density += source.OutputDensities[i];
                Same(spectrum.Points[i].FrequencyHz, frequencies[i], "spectrum frequency");
                Same(spectrum.Points[i].OutputPowerDensity, density, "source PSD sum");
                if (i > 0)
                {
                    double halfWidth = (frequencies[i] - frequencies[i - 1]) / 2;
                    cumulative += halfWidth * spectrum.Points[i - 1].OutputPowerDensity + halfWidth * density;
                }
                MixedNoiseArithmetic.Closure(spectrum.Points[i].CumulativeVariance, cumulative,
                    spectrum.Points[i].CumulativeVariance + cumulative);
            }
        }
        public void Validate(CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            if (OperatingMap == null || Settings == null || Scenarios == null || Extrema == null ||
                Scenarios.Count != OperatingMap.Scenarios.Count || Scenarios.Count == 0)
                throw new InvalidOperationException("Mixed-noise map lacks complete operating result/settings/scenarios.");
            OperatingMap.Validate(cancellation);
            int passed = 0;
            int failed = 0;
            int transfers = 0;
            for (int i = 0; i < Scenarios.Count; i++)
            {
                var scenario = Scenarios[i];
                if (scenario.ScenarioIndex != i || scenario.Emitters == null || scenario.Emitters.Count == 0)
                    throw new InvalidOperationException("Mixed-noise scenario order/source identities changed.");
                foreach (var emitter in scenario.Emitters)
                {
                    if (emitter.Primitive.IsEmpty || string.IsNullOrWhiteSpace(emitter.Mechanism) ||
                        string.IsNullOrWhiteSpace(emitter.TemperatureBasis) || emitter.AmbientKelvin <= 0 || emitter.HeatedKelvin <= 0 ||
                        !double.IsFinite(emitter.AmbientKelvin) || !double.IsFinite(emitter.HeatedKelvin) ||
                        !double.IsFinite(emitter.AmbientInputDensity) || emitter.AmbientInputDensity < 0 ||
                        !double.IsFinite(emitter.HeatedInputDensity) || emitter.HeatedInputDensity < 0)
                        throw new InvalidOperationException("Invalid mixed-noise emitter density/temperature attribution.");
                }
                var spectra = new[] { scenario.Ambient, scenario.SourceChanged, scenario.TransferChanged, scenario.Heated };
                foreach (var spectrum in spectra)
                {
                    Spectrum(spectrum, scenario.Emitters, OperatingMap.Request.Band, cancellation);
                    Same(spectrum.AmbientCelsius, OperatingMap.Scenarios[i].AmbientCelsius, "scenario ambient");
                    Same(spectrum.ReceiverPoleHz, Settings.ReceiverPoleHz, "receiver pole");
                    if (spectrum.Measured != OperatingMap.Measured || spectrum.Reference != OperatingMap.Reference)
                        throw new InvalidOperationException("Mixed-noise measurement terminal attribution changed.");
                }
                ValidateFactorization(scenario, cancellation);
                AuditGrid(i, cancellation);
                Readbacks(i, cancellation);
                var rebuilt = MixedNoiseComparison.Create(i, scenario.Emitters, spectra, Settings, cancellation);
                Same(scenario.VarianceChange, rebuilt.VarianceChange, "signed variance change");
                Same(scenario.SourceLawAllocation, rebuilt.SourceLawAllocation, "source-law allocation");
                Same(scenario.TransferAllocation, rebuilt.TransferAllocation, "transfer allocation");
                Same(scenario.SourceClosureResidual, rebuilt.SourceClosureResidual, "source closure residual");
                Same(scenario.FrequencyClosureResidual, rebuilt.FrequencyClosureResidual, "frequency closure residual");
                Same(scenario.AllocationClosureResidual, rebuilt.AllocationClosureResidual, "allocation closure residual");
                if (scenario.HeatedToAmbientVarianceRatio != rebuilt.HeatedToAmbientVarianceRatio ||
                    scenario.SampledLimitsMet != rebuilt.SampledLimitsMet || scenario.Sources.Count != rebuilt.Sources.Count ||
                    scenario.Frequencies.Count != rebuilt.Frequencies.Count || scenario.Limits.Count != rebuilt.Limits.Count || scenario.Bands.Count != rebuilt.Bands.Count)
                    throw new InvalidOperationException("Mixed-noise compared attribution/limits changed.");
                for (int j = 0; j < scenario.Sources.Count; j++)
                {
                    var a = scenario.Sources[j];
                    var b = rebuilt.Sources[j];
                    if (a.Primitive != b.Primitive || a.Mechanism != b.Mechanism || a.HeatedToAmbientRatio != b.HeatedToAmbientRatio)
                        throw new InvalidOperationException("Mixed-noise compared source identity/ratio changed.");
                    Same(a.AmbientVariance, b.AmbientVariance, "ambient source variance");
                    Same(a.HeatedVariance, b.HeatedVariance, "heated source variance");
                    Same(a.SourceChangedVariance, b.SourceChangedVariance, "crossed source variance");
                    Same(a.TransferChangedVariance, b.TransferChangedVariance, "crossed transfer variance");
                    Same(a.SourceLawAllocation, b.SourceLawAllocation, "source allocation");
                    Same(a.TransferAllocation, b.TransferAllocation, "transfer allocation");
                    Same(a.SignedChange, b.SignedChange, "source signed change");
                }
                for (int j = 0; j < scenario.Frequencies.Count; j++)
                {
                    var a = scenario.Frequencies[j];
                    var b = rebuilt.Frequencies[j];
                    Same(a.FrequencyHz, b.FrequencyHz, "comparison frequency");
                    Same(a.AmbientDensity, b.AmbientDensity, "ambient PSD");
                    Same(a.SourceChangedDensity, b.SourceChangedDensity, "crossed source PSD");
                    Same(a.TransferChangedDensity, b.TransferChangedDensity, "crossed transfer PSD");
                    Same(a.HeatedDensity, b.HeatedDensity, "heated PSD");
                    Same(a.SignedChange, b.SignedChange, "signed PSD change");
                    Same(a.SourceLawAllocation, b.SourceLawAllocation, "frequency source allocation");
                    Same(a.TransferAllocation, b.TransferAllocation, "frequency transfer allocation");
                }
                for (int j = 0; j < scenario.Bands.Count; j++)
                {
                    var a = scenario.Bands[j];
                    var b = rebuilt.Bands[j];
                    Same(a.StartHz, b.StartHz, "band start");
                    Same(a.StopHz, b.StopHz, "band stop");
                    Same(a.AmbientVariance, b.AmbientVariance, "ambient band variance");
                    Same(a.HeatedVariance, b.HeatedVariance, "heated band variance");
                    Same(a.SourceChangedVariance, b.SourceChangedVariance, "crossed source band");
                    Same(a.TransferChangedVariance, b.TransferChangedVariance, "crossed transfer band");
                    Same(a.SignedChange, b.SignedChange, "signed band change");
                    Same(a.SourceLawAllocation, b.SourceLawAllocation, "band source allocation");
                    Same(a.TransferAllocation, b.TransferAllocation, "band transfer allocation");
                }
                for (int j = 0; j < scenario.Limits.Count; j++)
                {
                    var a = scenario.Limits[j];
                    var b = rebuilt.Limits[j];
                    if (a.Name != b.Name || a.Passed != b.Passed)
                        throw new InvalidOperationException("Mixed-noise RMS limit identity/classification changed.");
                    Same(a.StartHz, b.StartHz, "limit start");
                    Same(a.StopHz, b.StopHz, "limit stop");
                    Same(a.AmbientRmsVolts, b.AmbientRmsVolts, "ambient limit RMS");
                    Same(a.HeatedRmsVolts, b.HeatedRmsVolts, "heated limit RMS");
                    Same(a.MaximumRmsVolts, b.MaximumRmsVolts, "limit bound");
                    Same(a.MarginVolts, b.MarginVolts, "limit margin");
                }
                if (scenario.SampledLimitsMet)
                    passed++;
                else
                    failed++;
                transfers += 2 * (1 + scenario.Emitters.Count) * OperatingMap.Request.Band.Points;
            }
            if (passed != PassedScenarios || failed != FailedScenarios || transfers != TransferSolves ||
                !double.IsFinite(PlannedDenseWork) || PlannedDenseWork <= 0 || PlannedDenseWork > 2e8)
                throw new InvalidOperationException("Mixed-noise map summary counts/work changed.");
            var extrema = MixedNoiseMap.Summarize(Scenarios);
            if (extrema.Count != Extrema.Count)
                throw new InvalidOperationException("Mixed-noise extrema count changed.");
            for (int i = 0; i < extrema.Count; i++)
            {
                if (extrema[i].Quantity != Extrema[i].Quantity || extrema[i].MinimumScenario != Extrema[i].MinimumScenario ||
                    extrema[i].MaximumScenario != Extrema[i].MaximumScenario)
                    throw new InvalidOperationException("Mixed-noise extremum attribution changed.");
                Same(Extrema[i].Minimum, extrema[i].Minimum, "sampled minimum");
                Same(Extrema[i].Maximum, extrema[i].Maximum, "sampled maximum");
            }
        }
    }
}
