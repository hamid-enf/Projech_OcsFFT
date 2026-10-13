// =====================================================================
// ENF OcsFFT — Core / Audio / SteppedDistortion.cs
// ---------------------------------------------------------------------
// R201 (the B5 completion): THE STEPPED-DISTORTION CAMPAIGN — THD vs
// frequency and vs level, the REW/ARTA stepped-sine suite the scan
// found missing (we had only the FFT window's one-shot THD+N read).
//
// THE MEASUREMENT IS THE COHERENT LOCK-IN (not an FFT): the campaign
// synthesizes each step itself, so every step carries an INTEGER
// number of periods, and the Fourier coefficients are then EXACT
// finite sums — a_k = (2/n)·Σ y[i]·sin(k w i), b_k likewise — with no
// window, no leakage, no FFT bit-drift between the twins. A
// non-coherent frequency is REFUSED, never smeared.
//
// THE DEMO DUT (the construction, mirror-pinned): a MEMORYLESS
// cubic y = x + a2·x² + a3·x³ followed by a ONE-POLE lowpass — the
// closed forms are exact: with x = A·sin(wt),
//   H1_raw = A + 3·a3·A³/4,  H2_raw = a2·A²/2,  H3_raw = a3·A³/4,
//   DC = a2·A²/2, and the one-pole magnitude is the DIGITAL one,
//   rho(f) = k / sqrt(1 − 2(1−k)cos(2πf/fs) + (1−k)²)  with
//   k = 1 − e^(−2πfc/fs) — NOT the continuous 1/sqrt(1+(f/fc)²)
//   (the 1e-6 difference between them was a mirror catch).
//
// DESIGN HONESTY:
//   * harmonics at or above the Nyquist rate are NOT measured (never
//     aliased guesses) — the point reports how many were in band;
//   * a step with NO in-band harmonic reads THD = NaN — an honest
//     absence, never a fake perfect 0;
//   * each step synthesizes n + settle samples and measures the last
//     n — the settle prefix is sliced away (the FRA window's rule);
//   * the level sweep's endpoints are built t-FIRST so they land
//     exactly ((aMax−aMin)·i/(steps−1) accumulates a ulp).
//
// The twin is mirror_r201.py — 12/12 pins green before this file
// existed (and it caught three author errors first: the 4/8 level
// ratios, the continuous-vs-digital one-pole magnitude, and the
// missing 10 kHz grid point).
//
// Refusals (ArgumentException, the messages exact — mirror-pinned):
//   "The sample rate must be positive."
//   "The measurement needs an integer number of periods - coherent sampling."
//   "The stream is empty."
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>One stepped-sweep point: the stimulus, the lock-in
    /// harmonics, and the THD.</summary>
    public sealed class SteppedPoint
    {
        /// <summary>The stimulus frequency (Hz).</summary>
        public double FreqHz;
        /// <summary>The stimulus amplitude (V).</summary>
        public double Level;
        /// <summary>The measured DC term (V).</summary>
        public double Dc;
        /// <summary>The lock-in harmonic amplitudes, index 1..5
        /// (index 0 unused).</summary>
        public double[] H = new double[6];
        /// <summary>The highest harmonic index that sat in band
        /// (1 = fundamental only — THD is then NaN).</summary>
        public int HarmonicsMeasured;
        /// <summary>THD in percent over the in-band harmonics;
        /// NaN when none is measurable.</summary>
        public double ThdPercent;
    }

    /// <summary>The stepped-sine distortion campaign: synthesis, the
    /// memoryless-cubic + one-pole demo DUT, the coherent lock-in
    /// measurement, and the frequency/level sweeps.</summary>
    public static class SteppedDistortion
    {
        /// <summary>A pure sine, w = 2πf/fs computed once:
        /// x[i] = amp·sin(w·i).</summary>
        public static double[] SynthSine(int count, double fs,
            double freqHz, double amp)
        {
            if (double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (count < 0)
            {
                throw new ArgumentException("The stream is empty.");
            }
            var x = new double[count];
            double w = 2.0 * Math.PI * freqHz / fs;
            for (int i = 0; i < count; i++)
            {
                x[i] = amp * Math.Sin(w * i);
            }
            return x;
        }

        /// <summary>The memoryless cubic DUT: t = x²;
        /// y = x + a2·t + a3·t·x (the exact term order).</summary>
        public static double[] ApplyMemorylessNonlinearity(double[] x,
            double alpha2, double alpha3)
        {
            if (x == null || x.Length == 0)
            {
                throw new ArgumentException("The stream is empty.");
            }
            var y = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                double t = x[i] * x[i];
                y[i] = x[i] + alpha2 * t + alpha3 * t * x[i];
            }
            return y;
        }

        /// <summary>The one-pole lowpass: k = 1 − e^(−2πfc/fs);
        /// y[i] = y[i−1] + k·(x[i] − y[i−1]), y[−1] = 0.</summary>
        public static double[] OnePoleLowpass(double[] x, double fs,
            double cutoffHz)
        {
            if (x == null || x.Length == 0)
            {
                throw new ArgumentException("The stream is empty.");
            }
            double k = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / fs);
            var y = new double[x.Length];
            double state = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                state = state + k * (x[i] - state);
                y[i] = state;
            }
            return y;
        }

        /// <summary>The coherent lock-in over one stream: the DC term,
        /// the H1..H5 amplitudes (harmonics above the Nyquist rate are
        /// not measured), and the THD percent — NaN when no harmonic is
        /// in band. Requires n·f/fs to be an integer.</summary>
        public static SteppedPoint MeasureAt(double[] y, double fs,
            double freqHz)
        {
            if (double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (y == null || y.Length == 0)
            {
                throw new ArgumentException("The stream is empty.");
            }
            int n = y.Length;
            if (Math.Abs(n * freqHz / fs
                - Math.Round(n * freqHz / fs)) > 1e-9)
            {
                throw new ArgumentException(
                    "The measurement needs an integer number of periods "
                    + "- coherent sampling.");
            }
            double w = 2.0 * Math.PI * freqHz / fs;
            double nyquist = fs / 2.0;
            var p = new SteppedPoint
            {
                FreqHz = freqHz,
                H = new double[6]
            };
            double dc = 0.0;
            for (int i = 0; i < n; i++)
            {
                dc += y[i];
            }
            p.Dc = dc / n;
            int measured = 0;
            for (int k = 1; k <= 5; k++)
            {
                if (k * freqHz >= nyquist)
                {
                    break;
                }
                double wk = w * k;
                double a = 0.0;
                double b = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double ang = wk * i;
                    a += y[i] * Math.Sin(ang);
                    b += y[i] * Math.Cos(ang);
                }
                p.H[k] = Math.Sqrt((2.0 * a / n) * (2.0 * a / n)
                    + (2.0 * b / n) * (2.0 * b / n));
                measured = k;
            }
            p.HarmonicsMeasured = measured;
            if (measured < 2)
            {
                p.ThdPercent = double.NaN;   // no harmonic in band
            }
            else
            {
                double noise = 0.0;
                for (int k = 2; k <= measured; k++)
                {
                    noise += p.H[k] * p.H[k];
                }
                p.ThdPercent = p.H[1] > 0.0
                    ? 100.0 * Math.Sqrt(noise) / p.H[1]
                    : double.NaN;
            }
            return p;
        }

        /// <summary>One campaign step: synthesize n + settle samples at
        /// the stimulus, pass the demo DUT (memoryless cubic, then the
        /// one-pole when cutoffHz &gt; 0), and measure the last n.</summary>
        public static SteppedPoint Step(double fs, int n, int settle,
            double freqHz, double amp, double alpha2, double alpha3,
            double cutoffHz)
        {
            double[] x = SynthSine(n + settle, fs, freqHz, amp);
            x = ApplyMemorylessNonlinearity(x, alpha2, alpha3);
            if (cutoffHz > 0.0)
            {
                x = OnePoleLowpass(x, fs, cutoffHz);
            }
            var sliced = new double[n];
            Array.Copy(x, settle, sliced, 0, n);
            SteppedPoint p = MeasureAt(sliced, fs, freqHz);
            p.Level = amp;
            return p;
        }

        /// <summary>The frequency campaign: `steps` log-spaced points
        /// from fMin to fMax, each ROUNDED to integer Hz (coherent with
        /// n = fs in the demo; a non-integer-period frequency is refused
        /// by MeasureAt itself).</summary>
        public static SteppedPoint[] SweepFrequency(double fs, double amp,
            double fMin, double fMax, int steps, double alpha2,
            double alpha3, double cutoffHz, int n, int settle)
        {
            var points = new SteppedPoint[steps];
            double logSpan = Math.Log10(fMax / fMin);
            for (int i = 0; i < steps; i++)
            {
                double exact = fMin * Math.Pow(10.0,
                    i * logSpan / (steps - 1.0));
                double f = Math.Round(exact);
                points[i] = Step(fs, n, settle, f, amp, alpha2, alpha3,
                    cutoffHz);
            }
            return points;
        }

        /// <summary>The level campaign: `steps` linear points from aMin
        /// to aMax at one frequency — built t-FIRST so the endpoints
        /// land exactly.</summary>
        public static SteppedPoint[] SweepLevel(double fs, double freqHz,
            double aMin, double aMax, int steps, double alpha2,
            double alpha3, double cutoffHz, int n, int settle)
        {
            var points = new SteppedPoint[steps];
            for (int i = 0; i < steps; i++)
            {
                double t = i / (double)(steps - 1);
                double amp = aMin + (aMax - aMin) * t;
                points[i] = Step(fs, n, settle, freqHz, amp, alpha2,
                    alpha3, cutoffHz);
            }
            return points;
        }
    }
}
