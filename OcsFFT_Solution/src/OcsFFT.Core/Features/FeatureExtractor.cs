// =====================================================================
// ENF OcsFFT — Core / Features / FeatureExtractor.cs
// ---------------------------------------------------------------------
// LX-02: Public entry point for deterministic feature extraction across
// time, spectral, and optional Hilbert analytic domains.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Features
{
    public static class FeatureExtractor
    {
        public static FeatureSet Compute(double[] samples, double sampleRateHz,
            FeatureOptions options = null, string signalUnit = "V")
        {
            if (samples == null) throw new ArgumentNullException("samples");
            FeatureOptions opt = options ?? FeatureOptions.Default;

            var clean = new double[samples.Length];
            int used = 0;
            int skipped = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double v = samples[i];
                if (!double.IsNaN(v) && !double.IsInfinity(v))
                {
                    clean[used++] = v;
                }
                else
                {
                    skipped++;
                }
            }

            if (used < clean.Length)
            {
                var trimmed = new double[used];
                Array.Copy(clean, trimmed, used);
                clean = trimmed;
            }

            var set = new FeatureSet
            {
                SamplesUsed = used,
                NonFiniteSkipped = skipped,
                MinN = 4,
                SampleRateHz = sampleRateHz,
                SignalUnit = signalUnit ?? ""
            };

            if (used < 4)
            {
                set.InsufficientReason = "Need at least 4 finite samples (got " + used + ").";
                return set;
            }

            TimeDomainFeatures.Compute(clean, used, sampleRateHz, signalUnit ?? "", opt, set);
            if (opt.IncludeSpectral)
            {
                SpectralFeatures.Compute(clean, used, sampleRateHz, opt, set);
            }
            if (opt.IncludeHilbert)
            {
                HilbertFeatures.Compute(clean, used, sampleRateHz, signalUnit ?? "", set);
            }

            return set;
        }
    }
}
