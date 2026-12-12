using System;
using System.Collections.Generic;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class MixedNoiseComparison
    {
        private static void Matching(DiffusionNoiseReport a, DiffusionNoiseReport b)
        {
            if (a.Points.Count != b.Points.Count || a.SourceSpectra.Count != b.SourceSpectra.Count)
                throw new ArgumentException("Mixed-noise factorial spectra have different grid/source counts.");
            for (int i = 0; i < a.Points.Count; i++)
                if (a.Points[i].FrequencyHz != b.Points[i].FrequencyHz)
                    throw new ArgumentException("Mixed-noise factorial spectra use different frequencies.");
            for (int i = 0; i < a.SourceSpectra.Count; i++)
                if (a.SourceSpectra[i].Primitive != b.SourceSpectra[i].Primitive || a.SourceSpectra[i].Mechanism != b.SourceSpectra[i].Mechanism)
                    throw new ArgumentException("Mixed-noise factorial source identity/order changed.");
        }
        internal static IReadOnlyList<MixedNoiseSourceChange> Sources(IReadOnlyList<DiffusionNoiseReport> spectra,
            out double residual, CancellationToken token)
        {
            var result = new List<MixedNoiseSourceChange>();
            double sum = 0;
            for (int i = 0; i < spectra[0].SourceSpectra.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var a = spectra[0].SourceSpectra[i];
                double cc = a.IntegratedVariance;
                double ch = spectra[1].SourceSpectra[i].IntegratedVariance;
                double hc = spectra[2].SourceSpectra[i].IntegratedVariance;
                double hh = spectra[3].SourceSpectra[i].IntegratedVariance;
                double source = MixedNoiseArithmetic.SourceAllocation(cc, ch, hc, hh);
                double transfer = MixedNoiseArithmetic.TransferAllocation(cc, ch, hc, hh);
                double change = MixedNoiseArithmetic.Finite(hh - cc);
                sum = MixedNoiseArithmetic.Finite(sum + change);
                result.Add(new MixedNoiseSourceChange
                {
                    Primitive = a.Primitive,
                    Mechanism = a.Mechanism,
                    AmbientVariance = cc,
                    SourceChangedVariance = ch,
                    TransferChangedVariance = hc,
                    HeatedVariance = hh,
                    SignedChange = change,
                    SourceLawAllocation = source,
                    TransferAllocation = transfer,
                    AllocationClosure = MixedNoiseArithmetic.Closure(source + transfer, change, MixedNoiseArithmetic.SumScale(cc, ch, hc, hh)),
                    HeatedToAmbientRatio = MixedNoiseArithmetic.Ratio(hh, cc)
                });
            }
            residual = MixedNoiseArithmetic.Closure(sum, spectra[3].Variance - spectra[0].Variance,
                MixedNoiseArithmetic.SumScale(spectra[0].Variance, spectra[1].Variance, spectra[2].Variance, spectra[3].Variance));
            return result.AsReadOnly();
        }
        internal static IReadOnlyList<MixedNoiseFrequencyChange> Frequencies(IReadOnlyList<DiffusionNoiseReport> spectra,
            out double residual, CancellationToken token)
        {
            var result = new List<MixedNoiseFrequencyChange>();
            double integral = 0;
            for (int i = 0; i < spectra[0].Points.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                double cc = spectra[0].Points[i].OutputPowerDensity;
                double ch = spectra[1].Points[i].OutputPowerDensity;
                double hc = spectra[2].Points[i].OutputPowerDensity;
                double hh = spectra[3].Points[i].OutputPowerDensity;
                var row = new MixedNoiseFrequencyChange
                {
                    FrequencyHz = spectra[0].Points[i].FrequencyHz,
                    AmbientDensity = cc,
                    SourceChangedDensity = ch,
                    TransferChangedDensity = hc,
                    HeatedDensity = hh,
                    SignedChange = MixedNoiseArithmetic.Finite(hh - cc),
                    SourceLawAllocation = MixedNoiseArithmetic.SourceAllocation(cc, ch, hc, hh),
                    TransferAllocation = MixedNoiseArithmetic.TransferAllocation(cc, ch, hc, hh)
                };
                MixedNoiseArithmetic.Closure(row.SourceLawAllocation + row.TransferAllocation, row.SignedChange,
                    MixedNoiseArithmetic.SumScale(cc, ch, hc, hh));
                if (i > 0)
                {
                    double halfWidth = (row.FrequencyHz - result[i - 1].FrequencyHz) / 2;
                    integral = MixedNoiseArithmetic.Finite(integral + halfWidth * result[i - 1].SignedChange + halfWidth * row.SignedChange);
                }
                result.Add(row);
            }
            residual = MixedNoiseArithmetic.Closure(integral, spectra[3].Variance - spectra[0].Variance,
                MixedNoiseArithmetic.SumScale(spectra[0].Variance, spectra[1].Variance, spectra[2].Variance, spectra[3].Variance));
            return result.AsReadOnly();
        }
        internal static MixedNoiseBandChange Band(IReadOnlyList<DiffusionNoiseReport> spectra, double start, double stop)
        {
            double cc = MixedNoiseArithmetic.IntegrateBand(spectra[0].Points, start, stop);
            double ch = MixedNoiseArithmetic.IntegrateBand(spectra[1].Points, start, stop);
            double hc = MixedNoiseArithmetic.IntegrateBand(spectra[2].Points, start, stop);
            double hh = MixedNoiseArithmetic.IntegrateBand(spectra[3].Points, start, stop);
            MixedNoiseArithmetic.Closure(MixedNoiseArithmetic.SourceAllocation(cc, ch, hc, hh) +
                MixedNoiseArithmetic.TransferAllocation(cc, ch, hc, hh), hh - cc,
                MixedNoiseArithmetic.SumScale(cc, ch, hc, hh));
            return new MixedNoiseBandChange
            {
                StartHz = start,
                StopHz = stop,
                AmbientVariance = cc,
                SourceChangedVariance = ch,
                TransferChangedVariance = hc,
                HeatedVariance = hh,
                SignedChange = MixedNoiseArithmetic.Finite(hh - cc),
                SourceLawAllocation = MixedNoiseArithmetic.SourceAllocation(cc, ch, hc, hh),
                TransferAllocation = MixedNoiseArithmetic.TransferAllocation(cc, ch, hc, hh)
            };
        }
        internal static MixedNoiseScenario Create(int index, IReadOnlyList<MixedNoiseEmitter> emitters,
            IReadOnlyList<DiffusionNoiseReport> spectra, MixedNoiseMapSettings settings, CancellationToken token)
        {
            if (spectra.Count != 4)
                throw new ArgumentException("Mixed-noise comparison requires all four source-law/transfer combinations.");
            for (int i = 1; i < spectra.Count; i++)
                Matching(spectra[0], spectra[i]);
            double sourceClosure;
            double frequencyClosure;
            var sources = Sources(spectra, out sourceClosure, token);
            var frequencies = Frequencies(spectra, out frequencyClosure, token);
            var coldAudit = NoiseBandAudit.Logarithmic(spectra[0], settings.AuditBands, token);
            var hotAudit = NoiseBandAudit.Logarithmic(spectra[3], settings.AuditBands, token);
            var bands = new List<MixedNoiseBandChange>();
            foreach (var band in coldAudit.Bands)
                bands.Add(Band(spectra, band.StartHz, band.StopHz));
            var limits = new List<MixedNoiseLimitResult>();
            bool passed = true;
            foreach (var limit in settings.Limits)
            {
                var band = Band(spectra, limit.StartHz, limit.StopHz);
                double rms = Math.Sqrt(band.HeatedVariance);
                double margin = MixedNoiseArithmetic.Finite(limit.MaximumRmsVolts - rms);
                passed &= margin >= 0;
                limits.Add(new MixedNoiseLimitResult
                {
                    Name = limit.Name,
                    StartHz = limit.StartHz,
                    StopHz = limit.StopHz,
                    AmbientRmsVolts = Math.Sqrt(band.AmbientVariance),
                    HeatedRmsVolts = rms,
                    MaximumRmsVolts = limit.MaximumRmsVolts,
                    MarginVolts = margin,
                    Passed = margin >= 0
                });
            }
            double sourceTotal = 0;
            double transferTotal = 0;
            foreach (var source in sources)
            {
                sourceTotal = MixedNoiseArithmetic.Finite(sourceTotal + source.SourceLawAllocation);
                transferTotal = MixedNoiseArithmetic.Finite(transferTotal + source.TransferAllocation);
            }
            double change = MixedNoiseArithmetic.Finite(spectra[3].Variance - spectra[0].Variance);
            double closure = MixedNoiseArithmetic.Closure(sourceTotal + transferTotal, change,
                MixedNoiseArithmetic.SumScale(spectra[0].Variance, spectra[1].Variance, spectra[2].Variance, spectra[3].Variance));
            return new MixedNoiseScenario
            {
                ScenarioIndex = index,
                Emitters = emitters,
                Ambient = spectra[0],
                SourceChanged = spectra[1],
                TransferChanged = spectra[2],
                Heated = spectra[3],
                AmbientAudit = coldAudit,
                HeatedAudit = hotAudit,
                Sources = sources,
                Frequencies = frequencies,
                Bands = bands.AsReadOnly(),
                Limits = limits.AsReadOnly(),
                VarianceChange = change,
                SourceLawAllocation = sourceTotal,
                TransferAllocation = transferTotal,
                SourceClosureResidual = sourceClosure,
                FrequencyClosureResidual = frequencyClosure,
                AllocationClosureResidual = closure,
                HeatedToAmbientVarianceRatio = MixedNoiseArithmetic.Ratio(spectra[3].Variance, spectra[0].Variance),
                SampledLimitsMet = passed
            };
        }
    }
}
