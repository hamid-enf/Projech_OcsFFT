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
        /// must be > 0 and below Nyquist; amplitudes must be >= 0.</summary>
        public static double[] Synthesize(double sampleRateHz, int length,
                                          IList<double> freqsHz, IList<double> amps,
                                          IList<double> phasesDeg)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (length < 1) throw new ArgumentOutOfRangeException("length");
            if (freqsHz == null || amps == null || phasesDeg == null)
                throw new ArgumentNullException("freqsHz");
            if (freqsHz.Count != amps.Count || freqsHz.Count != phasesDeg.Count)
                throw new ArgumentException("The frequency, amplitude and phase tables must match.");
            double nyquist = sampleRateHz / 2;
            for (int k = 0; k < freqsHz.Count; k++)
            {
                if (freqsHz[k] <= 0 || freqsHz[k] >= nyquist)
                    throw new ArgumentOutOfRangeException("freqsHz",
                        "Spectral line " + k + " must be > 0 and below Nyquist (" +
                        nyquist.ToString("0.##") + " Hz).");
                if (amps[k] < 0)
                    throw new ArgumentOutOfRangeException("amps",
                        "Spectral line " + k + " amplitude must be >= 0.");
            }

            var table = new double[length];
            double twoPi = 2.0 * Math.PI;
            for (int k = 0; k < freqsHz.Count; k++)
            {
                double w = twoPi * freqsHz[k] / sampleRateHz;
                double a = amps[k];
                double ph = phasesDeg[k] * Math.PI / 180.0;
                for (int n = 0; n < length; n++)
                {
                    table[n] += a * Math.Cos(w * n + ph);
                }
            }
            return table;
        }
    }
}
