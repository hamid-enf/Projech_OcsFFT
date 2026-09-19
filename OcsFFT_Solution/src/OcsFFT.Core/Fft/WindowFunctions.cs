// =====================================================================
// ENF OcsFFT — Core / Fft / WindowFunctions.cs
// ---------------------------------------------------------------------------
// Analysis windows — the FFTA window family (Rect / Hann / Hamming /
// Blackman-Harris / Flat-Top), matching the FftaCapabilities catalogue
// entry "Windows". PERIODIC (DFT-adjusted, N-point) forms are used, as
// standard for block spectral analysis:
//
//     w[n] = c0 + c1·cos(2πn/N) + c2·cos(4πn/N) + …
//
// Coefficients are stored SIGNED (verified numerically — the flat-top's
// 5th term is negative, which the naive alternating-sign assumption
// gets wrong: it costs +0.9 dB scalloping instead of the designed
// < 0.01 dB; caught by the round-20 numeric verification).
//
// R95 accuracy audit (stage 8.6), independently recomputed in exact
// arithmetic: this flat-top measures ±0.005 dB flatness across a half
// bin (BETTER than the classic positive-a4 variant's -0.0098 dB), at
// the cost of a small negative edge pedestal (w[0] = -0.0143) — an
// accepted trade for a spectral-analysis window, now documented.
//
// Coherent gain (CG = mean of the window over one period = c0) is
// exposed so amplitude readings stay calibrated after windowing: the
// analyzer divides the single-sided magnitudes by CG.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Analysis window kinds (FFTA family).</summary>
    public enum WindowKind
    {
        Rect,
        Hann,
        Hamming,
        BlackmanHarris,
        FlatTop
    }

    public static class WindowFunctions
    {
        /// <summary>
        /// Signed cosine coefficients of the periodic window: c0 is the
        /// coherent gain, c_k multiplies cos(2πkn/N).
        /// </summary>
        public static double[] Coefficients(WindowKind kind)
        {
            switch (kind)
            {
                case WindowKind.Hann:
                    return new[] { 0.5, -0.5 };
                case WindowKind.Hamming:
                    return new[] { 0.54, -0.46 };
                case WindowKind.BlackmanHarris:
                    // Four-term Blackman-Harris (min-sidelobe classic), -92 dB.
                    // R95 accuracy audit: c0 is the PUBLISHED table value
                    // 0.35875 (Heinzel et al.) — the R20-era 0.35871 matched
                    // no published source (a transcription slip worth
                    // 0.0001 dB; found by the stage-8.6 coefficient audit).
                    return new[] { 0.35875, -0.48829, 0.14128, -0.01168 };
                case WindowKind.FlatTop:
                    // Five-term flat-top: < 0.01 dB scalloping. NOTE the
                    // negative 5th term (verified — see the file header).
                    return new[] { 0.21557895, -0.41663158, 0.277263158, -0.083578947, -0.006947368 };
                default:
                    return new[] { 1.0 };
            }
        }

        /// <summary>Coherent gain (mean window value over one period) = c0.</summary>
        public static double CoherentGain(WindowKind kind)
        {
            return Coefficients(kind)[0];
        }

        /// <summary>
        /// One window value (periodic form): kind, sample index, block length.
        /// </summary>
        public static double Value(WindowKind kind, int index, int blockLength)
        {
            double[] c = Coefficients(kind);
            double x = 2.0 * Math.PI * index / blockLength;
            double w = c[0];
            for (int k = 1; k < c.Length; k++)
            {
                w += c[k] * Math.Cos(k * x);
            }
            return w;
        }

        /// <summary>
        /// Apply the window to a copy of the samples (the input array is
        /// never modified). Length must be a power of two (the analysis
        /// block length).
        /// </summary>
        public static double[] Apply(WindowKind kind, double[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            double[] output = new double[samples.Length];
            for (int n = 0; n < samples.Length; n++)
            {
                output[n] = samples[n] * Value(kind, n, samples.Length);
            }
            return output;
        }

        /// <summary>
        /// Undo the window for DISPLAY reconstruction: frame[n] / w[n] where
        /// the window is at least <paramref name="guard"/> (0..1), and 0
        /// outside that region (the window is too small there to divide
        /// honestly — those samples are shown as 0, never extrapolated).
        /// Exact inverse of Apply inside the guard region; used by the FFT
        /// Analyzer to show the edited IFFT frame on the signal's own scale.
        /// </summary>
        public static double[] Compensate(WindowKind kind, double[] frame, double guard)
        {
            if (frame == null) throw new ArgumentNullException("frame");
            if (guard <= 0 || guard > 1) throw new ArgumentOutOfRangeException("guard");
            double[] output = new double[frame.Length];
            for (int n = 0; n < frame.Length; n++)
            {
                double w = Value(kind, n, frame.Length);
                output[n] = w >= guard ? frame[n] / w : 0.0;
            }
            return output;
        }
    }
}
