using System;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>One Rub &amp; Buzz campaign point.</summary>
    public sealed class RubBuzzPoint
    {
        /// <summary>The stimulus frequency, Hz.</summary>
        public double FreqHz;
        /// <summary>The stimulus amplitude, volts.</summary>
        public double Level;
        /// <summary>H[1..KMax] — the lock-in harmonic amplitudes.</summary>
        public double[] H;
        /// <summary>The highest harmonic measured in band.</summary>
        public int HarmonicsMeasured;
        /// <summary>sqrt(sum Hk^2, k = KMin..measured)/H1 — NaN when
        /// no high harmonic sits in band (an honest absence).</summary>
        public double HighRatio;
        /// <summary>20*log10(HighRatio) — NaN when not measurable.</summary>
        public double HighDb;
        /// <summary>The all-harmonic THD percent (the context readout).</summary>
        public double ThdPercent;
    }

    /// <summary>The B6 tail's last piece (R204): the Rub &amp; Buzz
    /// fault detector — the production-line face (SoundCheck/Klippel).
    /// The stimulus is the stepped sine (the R201 machinery's
    /// convention: coherent lock-in over integer periods); the metric
    /// is the HIGH-ORDER harmonic distortion — the harmonics at and
    /// above the 7th, referenced to the fundamental. A "clean" driver
    /// (a cubic) shows an honest zero; a "buzz" (a loose part) is the
    /// x^7 term whose sin^7 expansion carries exactly H1/H3/H5/H7; a
    /// "rub" (the coil scrape) is deterministic LCG noise gated by
    /// excursion. HONEST SCOPE: the demo DUTs are computed models; the
    /// classical order floor KMin = 7 is stated, not derived; a real
    /// production line needs a real microphone and a limit file.</summary>
    public static class RubAndBuzz
    {
        /// <summary>The classical order floor: harmonics at and above
        /// the 7th carry the rub &amp; buzz signature.</summary>
        public const int KMin = 7;

        /// <summary>A pure sine, w = 2πf/fs computed once:
        /// x[i] = amp·sin(w·i) (the R201 convention).</summary>
        public static double[] SynthSine(int count, double fs,
            double freqHz, double amp)
        {
            if (double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            if (count <= 0)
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

        /// <summary>The clean DUT (the R201 healthy driver):
        /// y = x + a3·x³ — H3 only, no high harmonics.</summary>
        public static double[] ApplyCleanNonlinearity(double[] x,
            double alpha3)
        {
            if (x == null || x.Length == 0)
            {
                throw new ArgumentException("The stream is empty.");
            }
            var y = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                double t = x[i] * x[i] * x[i];
                y[i] = x[i] + alpha3 * t;
            }
            return y;
        }

        /// <summary>The buzz DUT (the loose part): y = x + a7·x⁷.
        /// sin⁷ = (35sin − 21sin3 + 7sin5 − sin7)/64, so the buzz
        /// carries exactly H1/H3/H5/H7 — the closed-form anchor.</summary>
        public static double[] ApplyBuzzNonlinearity(double[] x,
            double alpha7)
        {
            if (x == null || x.Length == 0)
            {
                throw new ArgumentException("The stream is empty.");
            }
            var y = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                double t = x[i] * x[i] * x[i] * x[i] * x[i] * x[i]
                    * x[i];
                y[i] = x[i] + alpha7 * t;
            }
            return y;
        }

        /// <summary>The rub DUT (the coil scrape): deterministic LCG
        /// noise added ONLY where |x| exceeds the threshold — the rub
        /// lives at high excursion. Same seed, same noise.</summary>
        public static double[] ApplyRubNonlinearity(double[] x,
            double threshold, double noiseAmp, long seed)
        {
            if (x == null || x.Length == 0)
            {
                throw new ArgumentException("The stream is empty.");
            }
            if (!(threshold > 0.0))
            {
                throw new ArgumentException(
                    "The rub threshold must be positive.");
            }
            if (!(noiseAmp > 0.0))
            {
                throw new ArgumentException(
                    "The rub noise amplitude must be positive.");
            }
            var y = new double[x.Length];
            ulong state = unchecked((ulong)seed);
            for (int i = 0; i < x.Length; i++)
            {
                double v = x[i];
                if (v > threshold || v < -threshold)
                {
                    state = state * 6364136223846793005UL
                        + 1442695040888963407UL;
                    y[i] = v + noiseAmp * ((state >> 33)
                        / 1073741824.0 - 1.0);
                }
                else
                {
                    y[i] = v;
                }
            }
            return y;
        }

        /// <summary>The coherent lock-in over one stream (the R201
        /// machinery, extended to kMax): the DC-free H1..HkMax
        /// amplitudes (harmonics at or above Nyquist are not
        /// measured), the THD percent, and the high-order ratio
        /// sqrt(sum Hk², k = KMin..measured)/H1 — NaN when no high
        /// harmonic sits in band (an honest absence, never a number).
        /// Requires n·f/fs to be an integer.</summary>
        public static RubBuzzPoint MeasureAt(double[] y, double fs,
            double freqHz, int kMax)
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
            if (kMax < 2 || kMax > 64)
            {
                throw new ArgumentException(
                    "The maximum harmonic order must sit between 2 and 64.");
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
            var p = new RubBuzzPoint
            {
                FreqHz = freqHz,
                H = new double[kMax + 1]
            };
            int measured = 0;
            for (int k = 1; k <= kMax; k++)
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
            if (measured < 2 || p.H[1] == 0.0)
            {
                p.ThdPercent = double.NaN;
            }
            else
            {
                double acc = 0.0;
                for (int k = 2; k <= measured; k++)
                {
                    acc += p.H[k] * p.H[k];
                }
                p.ThdPercent = 100.0 * Math.Sqrt(acc) / p.H[1];
            }
            if (measured < KMin || p.H[1] == 0.0)
            {
                p.HighRatio = double.NaN;
            }
            else
            {
                double acc = 0.0;
                for (int k = KMin; k <= measured; k++)
                {
                    acc += p.H[k] * p.H[k];
                }
                p.HighRatio = Math.Sqrt(acc) / p.H[1];
            }
            p.HighDb = p.HighRatio > 0.0
                ? 20.0 * Math.Log10(p.HighRatio)
                : double.NaN;
            return p;
        }

        /// <summary>One campaign step: synthesize n + settle samples at
        /// the stimulus, pass the demo DUT, and measure the last n.
        /// dut: 0 = clean (alpha3), 1 = buzz (alpha7), 2 = rub
        /// (threshold, noiseAmp, seed).</summary>
        public static RubBuzzPoint Step(int dut, double fs, int n,
            int settle, double freqHz, double amp, int kMax,
            double alpha3, double alpha7, double threshold,
            double noiseAmp, long seed)
        {
            double[] x = SynthSine(n + settle, fs, freqHz, amp);
            if (dut == 0)
            {
                x = ApplyCleanNonlinearity(x, alpha3);
            }
            else if (dut == 1)
            {
                x = ApplyBuzzNonlinearity(x, alpha7);
            }
            else
            {
                x = ApplyRubNonlinearity(x, threshold, noiseAmp, seed);
            }
            var sliced = new double[n];
            Array.Copy(x, settle, sliced, 0, n);
            RubBuzzPoint p = MeasureAt(sliced, fs, freqHz, kMax);
            p.Level = amp;
            return p;
        }

        /// <summary>The frequency campaign: `steps` log-spaced points
        /// from fMin to fMax, each ROUNDED to integer Hz (coherent
        /// with n = fs in the demo; a non-integer-period frequency is
        /// refused by MeasureAt itself).</summary>
        public static RubBuzzPoint[] SweepFrequency(int dut, double fs,
            double amp, double fMin, double fMax, int steps, int kMax,
            double alpha3, double alpha7, double threshold,
            double noiseAmp, long seed, int n, int settle)
        {
            var points = new RubBuzzPoint[steps];
            double logSpan = Math.Log10(fMax / fMin);
            for (int i = 0; i < steps; i++)
            {
                double exact = fMin * Math.Pow(10.0,
                    i * logSpan / (steps - 1.0));
                double f = Math.Round(exact);
                points[i] = Step(dut, fs, n, settle, f, amp, kMax,
                    alpha3, alpha7, threshold, noiseAmp, seed);
            }
            return points;
        }
    }
}
