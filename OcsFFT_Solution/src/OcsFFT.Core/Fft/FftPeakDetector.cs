// =====================================================================
// ENF OcsFFT — Core / Fft / FftPeakDetector.cs
// ---------------------------------------------------------------------------
// R241: THE PEAK DETECTOR — the software equivalent of FFTA's
// ffta_peak.c (FFTA_PeakDetectF32), ported behaviour-exact in double.
// The FULL FFTA config surface, which the R240 audit found missing:
//   * methods: Max (the single largest bin) / Threshold / Adaptive /
//     LocalMaximum — the scan methods all require the LOCAL-MAXIMUM
//     rule (mag[k] >= mag[k-1] && mag[k] > mag[k+1]: a shoulder next to
//     a tall tone is NOT a peak);
//   * the absolute threshold, plus the RELATIVE-TO-MAX floor
//     (thresholdRelativeToMax * maxMagnitude — kills window sidelobes);
//   * Adaptive: threshold = max(threshold, noiseFloor * multiplier);
//   * minDistanceBins: no two selected peaks closer than the rule;
//   * excludeDc, maxPeaks (capacity clamped at FFTA_MAX_PEAKS = 32),
//     the amplitude-sorted insertion.
// Frequencies are filled after selection (one division per PEAK, never
// per candidate bin — FFTA's own Cortex-M cost note, kept).
//
// R7-3 (the audit's dead-code family), voted on the C sources in
// libs/FFT_lib before a line moved: this class is NOT dead weight — it
// is the parity twin of FFTA_PeakDetectF32 (the R240/R241 architectural
// directive; the UI rides its own EXTRA form — SpectrumMarkers). Both
// of the audit's items are FFTA's OWN laws, ported exact (proven by the
// two independent twins in tools/mirrors/mirror_r73.py): the SCAN-ORDER
// tie-break — within minDistance the first-seen peak wins even against
// a stronger later one (ffta_peak.c's too_close_to_selected → continue);
// the NYQUIST EDGE — the last bin is never a local max (ffta_peak.c's
// is_local_max returns false at k+1 >= length; the Max method still
// finds it). No behavior change: changing either would BREAK parity.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Peak detection methods (the FFTA set).</summary>
    public enum PeakMethod
    {
        /// <summary>The single largest bin.</summary>
        Max = 0,
        /// <summary>Local maxima above an absolute threshold.</summary>
        Threshold,
        /// <summary>Threshold driven by the noise floor times a multiplier.</summary>
        Adaptive,
        /// <summary>All local maxima (the threshold still applies).</summary>
        LocalMaximum
    }

    /// <summary>The detector configuration (FFTA's PeakConfig).</summary>
    public struct PeakConfig
    {
        /// <summary>The method.</summary>
        public PeakMethod Method;
        /// <summary>The absolute threshold (linear magnitudes).</summary>
        public double Threshold;
        /// <summary>Relative-to-max floor: effective threshold =
        /// max(threshold, this * maxMagnitude). 0 = disabled (typical
        /// 0.0005..0.005 = -66..-46 dB below the strongest peak).</summary>
        public double ThresholdRelativeToMax;
        /// <summary>Adaptive multiplier: noiseFloor * this competes with the threshold.</summary>
        public double AdaptiveMultiplier;
        /// <summary>No two selected peaks closer than this many bins (0 = 1).</summary>
        public int MinDistanceBins;
        /// <summary>Skip bin 0 (DC).</summary>
        public bool ExcludeDc;
        /// <summary>The list capacity cap.</summary>
        public int MaxPeaks;
    }

    /// <summary>One detected peak (FFTA's FFTA_Peak).</summary>
    public sealed class FftPeak
    {
        /// <summary>Frequency in Hz (bin * fs / N).</summary>
        public double Frequency;
        /// <summary>Peak amplitude at the bin.</summary>
        public double AmplitudePeak;
        /// <summary>RMS amplitude (the bin value / sqrt(2); DC as-is).</summary>
        public double AmplitudeRms;
        /// <summary>Phase at the bin (rad; 0 when no phase array given).</summary>
        public double PhaseRad;
        /// <summary>The bin index.</summary>
        public int BinIndex;
        /// <summary>The sub-bin position (equals BinIndex here; refine with
        /// PeakInterpolation — FFTA's two-step flow, kept).</summary>
        public double InterpolatedBin;
    }

    public static class FftPeakDetector
    {
        /// <summary>FFTA_MAX_PEAKS — the hard capacity clamp.</summary>
        public const int MaxPeaksCapacity = 32;

        private static bool IsLocalMax(double[] mag, int k)
        {
            if (k <= 0 || k + 1 >= mag.Length) return false;
            return mag[k] >= mag[k - 1] && mag[k] > mag[k + 1];
        }

        private static bool TooClose(List<FftPeak> peaks, int k, int minDistance)
        {
            for (int i = 0; i < peaks.Count; i++)
            {
                int d = Math.Abs(peaks[i].BinIndex - k);
                if (d < minDistance) return true;
            }
            return false;
        }

        /// <summary>Detect peaks over a one-sided magnitude array (FFTA's
        /// exact flow). phase may be null (0 rad). Returns the amplitude-
        /// sorted list, at most min(cfg.MaxPeaks, 32) entries.</summary>
        public static List<FftPeak> Detect(double[] magnitude, double[] phase,
                                           int fftSize, double sampleRateHz,
                                           PeakConfig cfg, double noiseFloor)
        {
            var peaks = new List<FftPeak>();
            if (magnitude == null) throw new ArgumentNullException("magnitude");
            if (magnitude.Length == 0) return peaks;
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            int capacity = cfg.MaxPeaks;
            if (capacity > MaxPeaksCapacity) capacity = MaxPeaksCapacity;
            if (capacity <= 0) return peaks;

            int start = (cfg.ExcludeDc && magnitude.Length > 1) ? 1 : 0;
            int minDistance = cfg.MinDistanceBins <= 0 ? 1 : cfg.MinDistanceBins;

            if (cfg.Method == PeakMethod.Max)
            {
                int maxBin = start;
                for (int k = start + 1; k < magnitude.Length; k++)
                {
                    if (magnitude[k] > magnitude[maxBin]) maxBin = k;
                }
                peaks.Add(MakePeak(magnitude, phase, maxBin, fftSize, sampleRateHz));
                return peaks;
            }

            double threshold = cfg.Threshold;
            if (cfg.Method == PeakMethod.Adaptive)
            {
                double adaptive = noiseFloor * cfg.AdaptiveMultiplier;
                if (adaptive > threshold) threshold = adaptive;
            }
            if (cfg.ThresholdRelativeToMax > 0.0)
            {
                double maxMag = magnitude[start];
                for (int k = start + 1; k < magnitude.Length; k++)
                {
                    if (magnitude[k] > maxMag) maxMag = magnitude[k];
                }
                double rel = cfg.ThresholdRelativeToMax * maxMag;
                if (rel > threshold) threshold = rel;
            }

            for (int k = start; k < magnitude.Length; k++)
            {
                if (magnitude[k] <= threshold) continue;
                if (magnitude[k] == 0.0) continue;
                if (cfg.Method == PeakMethod.LocalMaximum
                    || cfg.Method == PeakMethod.Threshold
                    || cfg.Method == PeakMethod.Adaptive)
                {
                    if (!IsLocalMax(magnitude, k)) continue;
                }
                if (TooClose(peaks, k, minDistance)) continue;

                FftPeak p = MakePeak(magnitude, phase, k, fftSize, sampleRateHz);
                // Amplitude-sorted insertion at the capacity (FFTA's
                // insert_peak_sorted: the weakest falls off the end).
                int pos = peaks.Count;
                if (pos >= capacity)
                {
                    if (p.AmplitudePeak <= peaks[pos - 1].AmplitudePeak) continue;
                    pos--;
                }
                else
                {
                    peaks.Add(null);
                }
                while (pos > 0 && peaks[pos - 1].AmplitudePeak < p.AmplitudePeak)
                {
                    peaks[pos] = peaks[pos - 1];
                    pos--;
                }
                peaks[pos] = p;
            }
            return peaks;
        }

        private static FftPeak MakePeak(double[] mag, double[] phase, int k,
                                        int fftSize, double fs)
        {
            return new FftPeak
            {
                Frequency = (double)k * fs / fftSize,
                AmplitudePeak = mag[k],
                AmplitudeRms = k == 0 ? mag[k] : mag[k] * 0.7071067811865475,
                PhaseRad = phase != null ? phase[k] : 0.0,
                BinIndex = k,
                InterpolatedBin = k
            };
        }
    }
}
