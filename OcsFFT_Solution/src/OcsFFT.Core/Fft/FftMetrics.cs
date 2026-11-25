// =====================================================================
// ENF OcsFFT — Core / Fft / FftMetrics.cs
// ---------------------------------------------------------------------------
// R241: THE METRICS SET — the software equivalent of FFTA's
// ffta_metrics.c (FFTA_ComputeMetricsF32 + FFTA_CrestFactorF32), ported
// formula-exact in double (FFTA's own double-accumulator path). The R240
// audit found the C# side had THD/SNR/SINAD/SFDR scattered across three
// files with three conventions; FFTA's set is ONE coherent report:
//   THD / THD% / THDdB from the FOUND harmonics (order >= 2);
//   SNR  = 10·log10(signalPower / noisePower)   (signal = A1²/2);
//   SINAD = 10·log10(signalPower / (noise + distortion));
//   SNDR = SINAD (the ADC convention, same number, both names);
//   ENOB = (SINAD − 1.76) / 6.02;
//   SFDR = 20·log10(A1 / largestSpur)  — the spur scan SKIPS the
//     excluded bins (a harmonic is not a spur);
//   CrestFactor = peak/RMS of the TIME samples;
//   NoiseFloor = the MEAN magnitude over the un-excluded bins.
// THE EXCLUSION LAW (the audit's real find): ±exclusionBins around DC,
// the fundamental and every FOUND harmonic are excluded from the noise
// and spur scans — FFTA builds a bitmap for O(1) per-bin tests.
//
// GPT-F12 (the report's ENOB item): the no-signal +∞ was the PORT'S
// OWN INVENTION, not the C's law — ffta_metrics.c has NO else on
// signalPower: when there is no fundamental the C leaves SNR/SINAD/
// SNDR/ENOB UNWRITTEN (and writes SFDR's ternary +∞, which this round
// votes to diverge from: no signal is not an infinitely clean
// spectrum). The R241 port wrote +∞ into all four — an all-zero input
// read as a flawless ADC. THE LAW NOW: the report carries a STATUS
// (FftMetricsStatus); an absent metric reads NaN and the status names
// why; +∞ is written ONLY on the Valid path, and only when a valid
// fundamental exists and the measured denominator is genuinely zero
// (an ideal tone — the report's one allowed +∞).
//
// R7-3..R7-5 (the audit's dead-code family), voted on the C sources in
// libs/FFT_lib before a line moved: this class is NOT dead weight — it
// is the parity twin of FFTA_ComputeMetricsF32 (the R240/R241
// architectural directive; the UI rides its own EXTRA forms — the
// presets and DistortionMetrics). The R7-3..R7-5 round's own find, fixed
// here: the two bin conversions now ride lroundf's exact law (half away
// from zero — Math.Round's default half-to-even picked the wrong bin at
// exactly x.5-bin targets, mis-excluding the spur the C excludes).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;   // GPT-F12: the boundary's own error text names its numbers

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The metrics configuration (FFTA's MetricsConfig).</summary>
    public struct FftMetricsConfig
    {
        /// <summary>How many found harmonics feed the distortion sums.</summary>
        public int HarmonicCount;
        /// <summary>The exclusion half-width in bins around DC, the
        /// fundamental and every found harmonic.</summary>
        public int ExclusionBins;
        /// <summary>S14-04 (the V2 audit's ENBW item): the window's ENBW
        /// in bins — the noise power (the per-bin 0.5*amp^2 sum) is
        /// DIVIDED by it before SNR/SINAD/ENOB. By Parseval the sum over
        /// non-excluded bins is ENBW*sigma^2, not sigma^2: the undivided
        /// sum OVER-REPORTED noise by 10*log10(ENBW) (+1.73 dB Hann,
        /// +2.99 dB BH, +5.74 dB FlatTop) and under-reported ENOB by up
        /// to 0.95 bit. Values <= 0 read as 1.0 — the C-parity identity
        /// (the C-twin surface keeps its numbers bit-for-bit unless the
        /// caller names the window).</summary>
        public double EnbwBins;
        /// <summary>S14-05: the FULL-SCALE voltage for ENOB. The standard
        /// ENOB is full-scale-referred: (SINAD - 1.76 + 20*log10(FS/A))/6.02.
        /// The signal-referred formula (the C's own) understates ENOB by
        /// 20*log10(FS/A)/6.02 bit for any tone below full scale (a
        /// -6 dBFS tone loses exactly 1 bit). Values <= 0 keep the
        /// signal-referred law (the C parity).</summary>
        public double FullScaleVolts;
    }

    /// <summary>GPT-F12: the report's validity — an absent metric reads
    /// NaN and this status names why (the old law wrote +∞ into
    /// SNR/SINAD/SNDR/ENOB when there was no signal: an error
    /// masquerading as a flawless ADC).</summary>
    public enum FftMetricsStatus
    {
        /// <summary>Every metric in the report was measured (a zero
        /// denominator is a genuine +∞ here — an ideal tone).</summary>
        Valid,
        /// <summary>The fundamental amplitude is 0 — the C itself leaves
        /// SNR/SINAD/SNDR/ENOB UNWRITTEN in this case (ffta_metrics.c has
        /// no else); our twin of 'unwritten' is NaN + this status.</summary>
        NoFundamental,
        /// <summary>A magnitude bin is NaN/Inf — the DATA is broken (not
        /// the caller): the metrics that rode the spectrum scan read NaN;
        /// the Thd family, whose inputs are argument-validated, still
        /// computes.</summary>
        InvalidSpectrum,
        /// <summary>The fundamental frequency is finite but outside
        /// [0, Nyquist] — no bin represents it (the old cast wrapped; the
        /// C's uint32 cast wraps too). The fundamental-referenced ratios
        /// are absent; NoiseFloor/CrestFactor still measure.</summary>
        OutOfBand,
        /// <summary>The spectrum holds no bin above DC — nothing can be
        /// measured at all (shadowed by the fftSize-consistency refusal
        /// for consistent inputs; the boundary's own guard).</summary>
        InsufficientBins,
        /// <summary>The exclusion ate every bin above DC — the noise power
        /// is UNMEASURED (not zero): SNR/SINAD/ENOB/SFDR/NoiseFloor read
        /// NaN; Thd still computes (it never touches the noise scan).</summary>
        NoNoiseBins
    }

    /// <summary>The full metrics report (FFTA_Result's metric fields).</summary>
    public sealed class FftMetricsResult
    {
        /// <summary>GPT-F12: the report's validity — an absent metric
        /// reads NaN and this names why.</summary>
        public FftMetricsStatus Status;
        /// <summary>Total harmonic distortion (ratio).</summary>
        public double Thd;
        /// <summary>THD in percent.</summary>
        public double ThdPercent;
        /// <summary>THD in dB (negative; -inf when there is no fundamental).</summary>
        public double ThdDb;
        /// <summary>Signal-to-noise ratio (dB).</summary>
        public double Snr;
        /// <summary>Signal to noise + distortion (dB).</summary>
        public double Sinad;
        /// <summary>Same as SINAD (the ADC's name for it).</summary>
        public double Sndr;
        /// <summary>Effective number of bits = (SINAD - 1.76) / 6.02.</summary>
        public double Enob;
        /// <summary>Spurious-free dynamic range (dB).</summary>
        public double Sfdr;
        /// <summary>S14-05: the DATASHEET SFDR — the worst spur INCLUDING
        /// the harmonic groups (Sfdr above excludes them, the C-twin's own
        /// semantics; the datasheet number is almost always a harmonic).
        /// NaN exactly when Sfdr is (the status layer owns the absent
        /// case).</summary>
        public double SfdrTotal;
        /// <summary>peak/RMS of the time samples.</summary>
        public double CrestFactor;
        /// <summary>The MEAN magnitude over the un-excluded bins.</summary>
        public double NoiseFloor;

        /// <summary>R653 (A07): NoiseFloor with the window's ENBW divided
        /// out. The mean magnitude carries sqrt(ENBW) because the power
        /// carries ENBW, so the raw field reads +1.76 dB high under Hann
        /// against Rect ON THE SAME NOISE. S14-04 already divided the
        /// SNR's noise power; the number the operator READS was never
        /// divided. This one is. NaN when the floor is unmeasured.</summary>
        public double NoiseFloorEnbw;
    }

    public static class FftMetrics
    {
        /// <summary>FFTA_CrestFactorF32 — peak/RMS with double accumulators.</summary>
        public static double CrestFactor(double[] samples)
        {
            if (samples == null || samples.Length == 0) return 0.0;
            double sumSq = 0.0;
            double peak = 0.0;
            for (int i = 0; i < samples.Length; i++)
            {
                double a = Math.Abs(samples[i]);
                if (a > peak) peak = a;
                sumSq += (double)samples[i] * samples[i];
            }
            double rms = Math.Sqrt(sumSq / samples.Length);
            return rms > 0.0 ? peak / rms : 0.0;
        }

        private static double Db10(double x)
        {
            return x > 0 ? 10.0 * Math.Log10(x) : double.NegativeInfinity;
        }

        private static double Db20(double x)
        {
            return x > 0 ? 20.0 * Math.Log10(x) : double.NegativeInfinity;
        }

        /// <summary>AC power of a peak amplitude: A²/2.</summary>
        private static double AcPower(double peakAmp)
        {
            return 0.5 * peakAmp * peakAmp;
        }

        /// <summary>The full report. timeSamples may be null (crest = 0);
        /// magnitude is the one-sided array; harmonics come from
        /// FftHarmonics.Extract (Found drives everything).</summary>
        public static FftMetricsResult Compute(double[] timeSamples,
                                               double[] magnitude,
                                               IList<FftHarmonic> harmonics,
                                               double fundamentalAmplitude,
                                               double fundamentalFrequency,
                                               double sampleRateHz,
                                               int fftSize,
                                               FftMetricsConfig cfg)
        {
            if (magnitude == null || magnitude.Length == 0)
                throw new ArgumentException("The magnitude array is empty.");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");

            // GPT-F12: THE ARGUMENT BOUNDARY (the report's own list; the
            // C refuses too — FFTA_ERR_BAD_CONFIG on a zero FFTSize or an
            // empty spectrum). fftSize > 0 AND CONSISTENT with the
            // one-sided magnitude: N/2 + 1 bins of an even N.
            if (fftSize < 2 || fftSize % 2 != 0 || magnitude.Length != fftSize / 2 + 1)
            {
                throw new ArgumentException("The magnitude array must be the one-sided fftSize/2+1 bins of an even fftSize >= 2 — got "
                    + magnitude.Length.ToString(CultureInfo.InvariantCulture) + " bins for fftSize "
                    + fftSize.ToString(CultureInfo.InvariantCulture) + ".");
            }
            if (cfg.ExclusionBins < 0)
            {
                throw new ArgumentException("The exclusion half-width cannot be negative.");
            }
            if (cfg.HarmonicCount < 0 || cfg.HarmonicCount > FftHarmonics.MaxHarmonicsCapacity)
            {
                throw new ArgumentException("The harmonic count must be 0.." + FftHarmonics.MaxHarmonicsCapacity
                    + " (FftHarmonics.MaxHarmonicsCapacity — the extractor's own capacity).");
            }
            // NaN/Inf are never a frequency. A FINITE frequency outside
            // [0, Nyquist] is not a throw — it is the OutOfBand status
            // (no bin represents it; the C's uint32 cast wraps such a
            // frequency into a huge index, silently excluding a wrong
            // bin — the honest verdict is 'absent').
            if (double.IsNaN(fundamentalFrequency) || double.IsInfinity(fundamentalFrequency))
            {
                throw new ArgumentException("The fundamental frequency is NaN or infinite.");
            }
            // An amplitude is finite and non-negative — 0 means 'no
            // fundamental' (a status), anything below 0 is not an
            // amplitude at all.
            NumericGuard.NonNegativeFinite(fundamentalAmplitude, "fundamentalAmplitude");
            int harmonicCount = harmonics != null ? harmonics.Count : 0;
            if (cfg.HarmonicCount > 0 && harmonicCount > cfg.HarmonicCount)
            {
                harmonicCount = cfg.HarmonicCount;
            }
            // Every FOUND harmonic: a finite frequency and a finite
            // non-negative amplitude (they feed the distortion sums and
            // the exclusion centres).
            for (int i = 0; i < harmonicCount; i++)
            {
                FftHarmonic hv = harmonics[i];
                if (!hv.Found) continue;
                if (double.IsNaN(hv.Frequency) || double.IsInfinity(hv.Frequency))
                {
                    throw new ArgumentException("A found harmonic carries a NaN/Inf frequency (index "
                        + i.ToString(CultureInfo.InvariantCulture) + ").");
                }
                NumericGuard.NonNegativeFinite(hv.AmplitudePeak,
                    "harmonics[" + i.ToString(CultureInfo.InvariantCulture) + "].AmplitudePeak");
            }

            var result = new FftMetricsResult();
            double df = sampleRateHz / fftSize;
            int spectrumLength = magnitude.Length;
            double nyquist = sampleRateHz * 0.5;
            bool outOfBand = fundamentalFrequency < 0 || fundamentalFrequency > nyquist;

            // GPT-F12: the spectrum's own validity — a non-finite bin is a
            // measurement fault (the InvalidSpectrum status), never a
            // caller error: the metrics that rode the spectrum scan read
            // NaN; the Thd family, whose inputs are argument-validated,
            // still computes; the status names the break.
            bool spectrumInvalid = false;
            for (int k = 0; k < spectrumLength; k++)
            {
                if (double.IsNaN(magnitude[k]) || double.IsInfinity(magnitude[k]))
                {
                    spectrumInvalid = true;
                    break;
                }
            }

            // R7-5: lroundf's law — half AWAY FROM ZERO (the C's bin
            // conversion; half-to-even excluded the WRONG bin at exactly
            // x.5-bin fundamentals — proven in tools/mirrors/mirror_r73.py).
            // GPT-F12: the cast only runs IN BAND now — an out-of-band
            // fundamental gets NO centre (it has no bin to exclude).
            int fundamentalBin;
            if (outOfBand)
            {
                fundamentalBin = -1;
            }
            else
            {
                fundamentalBin = (int)Math.Round(fundamentalFrequency / df, MidpointRounding.AwayFromZero);
                if (fundamentalBin >= spectrumLength) fundamentalBin = spectrumLength - 1;
            }

            // The exclusion centres: DC, the fundamental, every FOUND harmonic.
            int maxCentres = FftHarmonics.MaxHarmonicsCapacity + 2;
            var centres = new int[maxCentres];
            int centreCount = 0;
            centres[centreCount++] = 0;
            if (fundamentalBin >= 0) centres[centreCount++] = fundamentalBin;   // GPT-F12: skipped when out of band
            for (int i = 0; i < harmonicCount && centreCount < maxCentres; i++)
            {
                FftHarmonic h = harmonics[i];
                if (h.Found)
                {
                    // R7-5: the same away-from-zero law (Extract's
                    // frequencies invert to exact integer bins, so this
                    // site sees a fraction only from hand-built inputs).
                    // GPT-F12: the cast only runs IN BAND — the C's
                    // uint32 cast wraps an out-of-band harmonic into a
                    // huge index (a wrong exclusion); ours skips its
                    // centre, and its amplitude still feeds the
                    // distortion sums (it was FOUND — its power is real).
                    if (h.Frequency >= 0 && h.Frequency <= nyquist)
                    {
                        centres[centreCount++] = (int)Math.Round(h.Frequency / df, MidpointRounding.AwayFromZero);
                    }
                }
            }

            // The distortion sums (orders >= 2, found only).
            double distortionSq = 0.0;
            double distortionPower = 0.0;
            for (int i = 0; i < harmonicCount; i++)
            {
                FftHarmonic h = harmonics[i];
                if (h.Order >= 2 && h.Found)
                {
                    distortionSq += h.AmplitudePeak * h.AmplitudePeak;
                    distortionPower += AcPower(h.AmplitudePeak);
                }
            }

            double fundAmp = fundamentalAmplitude;
            if (outOfBand)
            {
                // GPT-F12: the fundamental has no bin in this spectrum —
                // the distortion RATIO is absent (NaN), never a number.
                result.Thd = double.NaN;
                result.ThdPercent = double.NaN;
                result.ThdDb = double.NaN;
            }
            else if (fundAmp > 0)
            {
                result.Thd = Math.Sqrt(distortionSq) / fundAmp;
                result.ThdPercent = 100.0 * result.Thd;
                result.ThdDb = Db20(result.Thd);
            }
            else
            {
                // The C's exact else (ffta_metrics.c writes 0/0/-INFINITY
                // when fundAmp <= 0) — kept, documented.
                result.Thd = 0;
                result.ThdPercent = 0;
                result.ThdDb = double.NegativeInfinity;
            }

            // The exclusion bitmap: ±exclusionBins around every centre.
            var excluded = new bool[spectrumLength];
            for (int e = 0; e < centreCount; e++)
            {
                int lo = centres[e] > cfg.ExclusionBins ? centres[e] - cfg.ExclusionBins : 0;
                int hi = centres[e] + cfg.ExclusionBins < spectrumLength
                    ? centres[e] + cfg.ExclusionBins
                    : spectrumLength - 1;
                for (int k = lo; k <= hi; k++) excluded[k] = true;
            }

            // One pass: noise power/mean + the largest spur (excluded bins skipped).
            double largestSpur = 0.0;
            double noisePower = 0.0;
            double noiseAmpSum = 0.0;
            int noiseCount = 0;
            for (int k = 1; k < spectrumLength; k++)
            {
                if (excluded[k]) continue;
                double amp = magnitude[k];
                noisePower += 0.5 * amp * amp;
                noiseAmpSum += amp;
                noiseCount++;
                if (amp > largestSpur) largestSpur = amp;
            }
            result.NoiseFloor = noiseCount > 0 ? noiseAmpSum / noiseCount : double.NaN;
            // R653 (A07): the window-independent companion (sqrt because
            // this field is a MAGNITUDE mean, not a power sum).
            double enbwFloor = cfg.EnbwBins > 0 ? cfg.EnbwBins : 1.0;
            result.NoiseFloorEnbw = result.NoiseFloor / Math.Sqrt(enbwFloor);   // GPT-F12: unmeasured is NaN, never a claimed 0

            // S14-05: the datasheet SFDR — one more pass over ALL bins
            // above DC, excluding ONLY the fundamental's group (centres[1]
            // when in band): the worst spur INCLUDING the harmonics.
            double totalSpur = 0.0;
            if (centreCount >= 2)
            {
                for (int k = 1; k < spectrumLength; k++)
                {
                    if (Math.Abs(k - centres[1]) <= cfg.ExclusionBins) continue;
                    if (magnitude[k] > totalSpur) totalSpur = magnitude[k];
                }
            }

            // GPT-F12: THE STATUS LAYER — the report's own design. An
            // absent metric reads NaN and the status names why; +∞ is
            // written ONLY on the Valid path, and only when a valid
            // fundamental exists and the measured denominator is
            // genuinely zero (an ideal tone — the report's one allowed
            // +∞). The masquerade this closes: the old else wrote +∞
            // into SNR/SINAD/SNDR/ENOB when signalPower <= 0 — an
            // all-zero input read as a flawless ADC.
            double signalPower = AcPower(fundAmp);
            if (spectrumInvalid) result.Status = FftMetricsStatus.InvalidSpectrum;
            else if (spectrumLength < 2) result.Status = FftMetricsStatus.InsufficientBins;
            else if (outOfBand) result.Status = FftMetricsStatus.OutOfBand;
            else if (!(signalPower > 0)) result.Status = FftMetricsStatus.NoFundamental;
            else if (noiseCount == 0) result.Status = FftMetricsStatus.NoNoiseBins;
            else result.Status = FftMetricsStatus.Valid;

            if (result.Status == FftMetricsStatus.Valid)
            {
                // S14-04: the noise power rides the window's ENBW (the
                // per-bin sum is ENBW*sigma^2 by Parseval; <= 0 = the
                // C-parity identity 1.0)
                double enbw = cfg.EnbwBins > 0 ? cfg.EnbwBins : 1.0;
                double noisePowerEnbw = noisePower / enbw;
                result.Snr = noisePowerEnbw > 0 ? Db10(signalPower / noisePowerEnbw) : double.PositiveInfinity;
                double nd = noisePowerEnbw + distortionPower;
                result.Sinad = nd > 0 ? Db10(signalPower / nd) : double.PositiveInfinity;
                result.Sndr = result.Sinad;
                // S14-05: the FULL-SCALE-referred ENOB (<= 0 keeps the
                // signal-referred C law)
                double fsRef = cfg.FullScaleVolts > 0 && fundAmp > 0
                    ? Db20(cfg.FullScaleVolts / fundAmp)
                    : 0.0;
                result.Enob = !double.IsInfinity(result.Sinad)
                    ? (result.Sinad - 1.76 + fsRef) / 6.02
                    : double.PositiveInfinity;
                result.Sfdr = largestSpur > 0 && fundAmp > 0
                    ? Db20(fundAmp / largestSpur)
                    : double.PositiveInfinity;
                result.SfdrTotal = totalSpur > 0 && fundAmp > 0
                    ? Db20(fundAmp / totalSpur)
                    : double.PositiveInfinity;
            }
            else
            {
                // Absent, never a superior number. The C itself leaves
                // these fields UNWRITTEN when there is no signal
                // (ffta_metrics.c has no else on signalPower — the +∞ was
                // the R241 port's own invention, laundered as parity);
                // 'unwritten' in a class-based API is NaN + the status.
                // The SFDR ternary's +∞-on-no-signal (which the C DOES
                // write) is voted away by this round: no signal is not an
                // infinitely clean spectrum.
                result.Snr = result.Sinad = result.Sndr = result.Enob = result.Sfdr = result.SfdrTotal = double.NaN;
            }
            result.CrestFactor = timeSamples != null ? CrestFactor(timeSamples) : 0.0;
            return result;
        }
    }
}
