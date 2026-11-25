// =====================================================================
// ENF OcsFFT — Core / Signals / CorrelationMath.cs
// ---------------------------------------------------------------------
// R193 (batch 3 of the scan harvest, gap A8): CORRELATION AS A VIEW +
// COHERENCE + CEPSTRUM. The scan's finding: VIRTINS ships auto/cross
// correlation and coherence displays; Dewesoft's math library carries
// correlation + cepstrum; ARTA/MATLAB likewise. We had the
// cross-correlation DELAY (a single number in MeasurementMath) — no
// correlation FUNCTION, no coherence (the FRA companion), no cepstrum.
//
// THE CONTRACT (the twin of mirror_r193.py's C pins):
//   * CrossCorrelation(a, b, maxLag): the LINEAR correlation with
//     zero-padding outside the overlap, 'coeff'-normalized (divided by
//     sqrt(sum a^2 * sum b^2)) so the zero-lag autocorrelation of any
//     signal is exactly 1; POSITIVE lag = b lags a (the MeasurementMath
//     delay convention — a leading-silence delay peaks at +d with the
//     value exactly 1);
//   * Coherence(x, y, fs, frame, window): Welch-style averaged
//     |Sxy|^2 / (Sxx * Syy), 50% hop, 0..fs/2; a signal with ITSELF is
//     exactly 1 at every bin (the analytic anchor);
//   * Cepstrum(x): the real cepstrum Re(IFFT(log|FFT(x)|)), padded to
//     the next power of two; a zero-magnitude bin clamps at 1e-12 (the
//     log never reads -inf); a delta's cepstrum is exactly zero, an
//     echo's peaks at the echo quefrency.
//
// Refusals (ArgumentException, the messages exact — mirror_r193 C5):
//   "The signal must not be null or empty."
//   "The lag bound must be between 0 and the shorter signal's length
//   minus one."
//   "The signals must not be all-zero."
//   "The two signals must be the same length for coherence."
//   "The frame length must be a power of two of at least 16 that fits
//   the signals."
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One correlation sweep: the lags and the normalized
    /// values.</summary>
    public sealed class CorrelationResult
    {
        public int[] Lags;
        public double[] Values;
    }

    /// <summary>One coherence sweep: the frequencies (0..fs/2) and the
    /// 0..1 values.</summary>
    public sealed class CoherenceResult
    {
        public double[] FrequenciesHz;
        public double[] Values;

        /// <summary>R83 (S17c2-02, his V2 audit): how many 50%-overlap
        /// frames the coherence actually averaged — the count the verdict
        /// rests on. The positive bias of |ΣSxy|²/(ΣSxx·ΣSyy) decays as
        /// ~1/Averages: two independent noises read ~0.5 at 2 averages and
        /// ~1/16 at 16 — the count is part of the reading, never
        /// omitted.</summary>
        public int Averages;
    }

    /// <summary>The correlation / coherence / cepstrum engine.</summary>
    public static class CorrelationMath
    {
        /// <summary>The linear cross-correlation, 'coeff'-normalized:
        /// r[l] = sum a[n] b[n+l] / sqrt(sum a^2 * sum b^2), zero-padded
        /// outside the overlap. POSITIVE lag = b lags a.</summary>
        public static CorrelationResult CrossCorrelation(double[] a,
            double[] b, int maxLag)
        {
            if ((a == null || a.Length == 0) || (b == null || b.Length == 0))
            {
                throw new ArgumentException(
                    "The signal must not be null or empty.");
            }
            if (maxLag < 0
                || maxLag >= Math.Min(a.Length, b.Length))
            {
                throw new ArgumentException("The lag bound must be "
                    + "between 0 and the shorter signal's length minus "
                    + "one.");
            }
            // R107 (S17c2-03, his V2 audit): THE MEAN REMOVAL — the old
            // shape normalised by the TOTAL energies: a DC offset on both
            // signals glued the main peak to lag 0 (two UNRELATED offset
            // signals read as a near-perfect match — the DC cross-term was
            // the 'correlation'). The Pearson shape per lag: subtract each
            // mean before BOTH the correlation and the energies. r[0] of an
            // autocorrelation stays exactly 1; even symmetry survives; a
            // delayed copy keeps its lag.
            double ma = 0, mb = 0;
            for (int n = 0; n < a.Length; n++) ma += a[n];
            ma /= a.Length;
            for (int n = 0; n < b.Length; n++) mb += b[n];
            mb /= b.Length;
            double na = 0, nb = 0;
            for (int n = 0; n < a.Length; n++)
            {
                double v = a[n] - ma;
                na += v * v;
            }
            for (int n = 0; n < b.Length; n++)
            {
                double v = b[n] - mb;
                nb += v * v;
            }
            if (na == 0 || nb == 0)
            {
                throw new ArgumentException(
                    "The signals must not be all-zero.");
            }
            double norm = Math.Sqrt(na * nb);
            var result = new CorrelationResult();
            result.Lags = new int[2 * maxLag + 1];
            result.Values = new double[2 * maxLag + 1];
            int idx = 0;
            for (int lag = -maxLag; lag <= maxLag; lag++)
            {
                double acc = 0;
                int lo = Math.Max(0, -lag);
                int hi = Math.Min(a.Length - 1, b.Length - 1 - lag);
                for (int n = lo; n <= hi; n++)
                {
                    acc += (a[n] - ma) * (b[n + lag] - mb);
                }
                result.Lags[idx] = lag;
                result.Values[idx] = acc / norm;
                idx++;
            }
            return result;
        }

        /// <summary>The Welch-averaged magnitude-squared coherence:
        /// |Sxy|^2 / (Sxx * Syy) over 50%-overlapping windowed frames,
        /// 0..fs/2. A signal with itself reads exactly 1 at every
        /// bin.</summary>
        public static CoherenceResult Coherence(double[] x, double[] y,
            double sampleRateHz, int frameLength, WindowKind window)
        {
            if ((x == null || x.Length == 0) || (y == null || y.Length == 0))
            {
                throw new ArgumentException(
                    "The signal must not be null or empty.");
            }
            if (x.Length != y.Length)
            {
                throw new ArgumentException("The two signals must be the "
                    + "same length for coherence.");
            }
            if (frameLength < 16 || frameLength > x.Length
                || !FftEngine.IsPowerOfTwo(frameLength))
            {
                throw new ArgumentException("The frame length must be a "
                    + "power of two of at least 16 that fits the "
                    + "signals.");
            }
            // R83 (S17c2-02, his V2 audit): THE MINIMUM. A single-frame
            // coherence is EXACTLY 1 for ANY two signals (the identity
            // |X·conj(Y)|² = |X|²·|Y|²) — two independent noises read
            // "perfectly coherent" — and the positive bias decays only as
            // ~1/K (K = 2 ≈ 0.5). Fewer than 4 averaged frames is a plain
            // refusal, never a biased verdict sold as a measurement.
            int hopCount = frameLength / 2;
            int availableFrames = 1 + (x.Length - frameLength) / hopCount;
            if (availableFrames < 4)
            {
                throw new ArgumentException("The signals are too short for an "
                    + "honest coherence: " + availableFrames + " averaged frame"
                    + (availableFrames == 1 ? "" : "s") + " (at least 4 are required"
                    + " — a single frame reads exactly 1 for ANY two signals).");
            }
            // R83 (S17c2-02): the per-sample window is built ONCE (the old
            // Coefficients call was dead code, and WindowFunctions.Value
            // re-evaluated the cosine for every sample of every frame).
            var win = new double[frameLength];
            for (int k = 0; k < frameLength; k++)
            {
                win[k] = WindowFunctions.Value(window, k, frameLength);
            }
            int bins = frameLength / 2 + 1;
            var sxx = new double[bins];
            var syy = new double[bins];
            var sxyRe = new double[bins];
            var sxyIm = new double[bins];
            int hop = hopCount;
            int start = 0;
            int averages = 0;
            while (start + frameLength <= x.Length)
            {
                var xr = new double[frameLength];
                var xi = new double[frameLength];
                var yr = new double[frameLength];
                var yi = new double[frameLength];
                for (int k = 0; k < frameLength; k++)
                {
                    xr[k] = x[start + k] * win[k];
                    yr[k] = y[start + k] * win[k];
                }
                averages++;
                FftEngine.Forward(xr, xi);
                FftEngine.Forward(yr, yi);
                for (int k = 0; k < bins; k++)
                {
                    sxx[k] += xr[k] * xr[k] + xi[k] * xi[k];
                    syy[k] += yr[k] * yr[k] + yi[k] * yi[k];
                    // Sxy = X * conj(Y)
                    sxyRe[k] += xr[k] * yr[k] + xi[k] * yi[k];
                    sxyIm[k] += xi[k] * yr[k] - xr[k] * yi[k];
                }
                start += hop;
            }
            var result = new CoherenceResult();
            result.FrequenciesHz = new double[bins];
            result.Values = new double[bins];
            result.Averages = averages;
            for (int k = 0; k < bins; k++)
            {
                result.FrequenciesHz[k] = k * sampleRateHz / frameLength;
                double denom = sxx[k] * syy[k];
                if (denom == 0)
                {
                    result.Values[k] = 0;
                    continue;
                }
                double magSq = sxyRe[k] * sxyRe[k] + sxyIm[k] * sxyIm[k];
                result.Values[k] = magSq / denom;
            }
            return result;
        }

        /// <summary>The real cepstrum: Re(IFFT(log|FFT(x)|)), padded to
        /// the next power of two. A zero-magnitude bin clamps at 1e-12
        /// (the log never reads -inf — the honest guard, never an
        /// invented value).</summary>
        public static double[] Cepstrum(double[] x)
        {
            if (x == null || x.Length == 0)
            {
                throw new ArgumentException(
                    "The signal must not be null or empty.");
            }
            int n = FftEngine.NextPowerOfTwo(x.Length);
            var re = new double[n];
            var im = new double[n];
            for (int k = 0; k < x.Length; k++)
            {
                re[k] = x[k];
            }
            FftEngine.Forward(re, im);
            for (int k = 0; k < n; k++)
            {
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                if (mag < 1e-12)
                {
                    mag = 1e-12;
                }
                re[k] = Math.Log(mag);
                im[k] = 0;
            }
            FftEngine.Inverse(re, im);
            return re;
        }
    }
}
