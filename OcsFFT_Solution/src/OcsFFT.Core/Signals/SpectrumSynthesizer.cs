// =====================================================================
// ENF OcsFFT — Core / Signals / SpectrumSynthesizer.cs
// ---------------------------------------------------------------------------
// R222 (SL-12): THE SPECTRUM SHAPER — draw a target spectrum, get the
// waveform. The user pins sparse spectral lines (frequency, amplitude,
// phase); the synthesizer emits the EXACT time waveform:
//     y[n] = Σ_k  A_k · cos(2π f_k n / fs + φ_k)
// For arbitrary sparse lines this is mathematically identical to the
// inverse DFT of the conjugate-symmetric spectrum those lines define —
// with NO bin quantization (every frequency lands exactly where asked,
// not on the nearest FFT grid point). A dense free-draw spectrum editor
// (mouse-painted magnitude envelopes, minimum-phase reconstruction) is a
// future row — honestly not built, never faked.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    public static class SpectrumSynthesizer
    {
        /// <summary>Synthesize the time waveform for sparse spectral lines.
        /// freqsHz/amps/phasesDeg must be equal length; every frequency
        /// must be finite, > 0 and below Nyquist; amplitudes must be finite
        /// and >= 0 and phases finite. Frequencies are not quantized; repeating
        /// a non-coherent table may jump at the loop seam.</summary>
        public static double[] Synthesize(double sampleRateHz, int length,
                                          IList<double> freqsHz, IList<double> amps,
                                          IList<double> phasesDeg)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (length < 1) throw new ArgumentOutOfRangeException("length");
            if (freqsHz == null || amps == null || phasesDeg == null)
                throw new ArgumentNullException("freqsHz");
            if (freqsHz.Count != amps.Count || freqsHz.Count != phasesDeg.Count)
                throw new ArgumentException("The frequency, amplitude and phase tables must match.");
            double nyquist = sampleRateHz / 2;
            double amplitudeBound = 0.0;
            for (int k = 0; k < freqsHz.Count; k++)
            {
                if (double.IsNaN(freqsHz[k]) || double.IsInfinity(freqsHz[k])
                    || freqsHz[k] <= 0 || freqsHz[k] >= nyquist)
                    throw new ArgumentOutOfRangeException("freqsHz",
                        "Spectral line " + k + " must be > 0 and below Nyquist (" +
                        nyquist.ToString("0.##") + " Hz).");
                if (double.IsNaN(amps[k]) || double.IsInfinity(amps[k]) || amps[k] < 0)
                    throw new ArgumentOutOfRangeException("amps",
                        "Spectral line " + k + " amplitude must be finite and >= 0.");
                if (double.IsNaN(phasesDeg[k]) || double.IsInfinity(phasesDeg[k]))
                    throw new ArgumentOutOfRangeException("phasesDeg",
                        "Spectral line " + k + " phase must be finite.");
                amplitudeBound += amps[k];
                if (double.IsInfinity(amplitudeBound))
                    throw new ArgumentOutOfRangeException("amps", "The sum of line amplitudes is too large.");
            }

            var table = new double[length];
            double twoPi = 2.0 * Math.PI;
            for (int k = 0; k < freqsHz.Count; k++)
            {
                // Divide before multiplying to avoid overflow for large finite
                // rates; reduce degrees before conversion for the same reason.
                double w = twoPi * (freqsHz[k] / sampleRateHz);
                double a = amps[k];
                double ph = (phasesDeg[k] % 360.0) * Math.PI / 180.0;
                for (int n = 0; n < length; n++)
                {
                    table[n] += a * Math.Cos(w * n + ph);
                }
            }
            return table;
        }
    }
}
