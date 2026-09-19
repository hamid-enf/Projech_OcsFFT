// =====================================================================
// ENF OcsFFT — Core / Signals / MathEngine.cs
// ---------------------------------------------------------------------------
// Epoch 1.3 (R100): the MATH ENGINE — capture-domain channel math.
//   * FORMULAS: "CH1 + CH2", "abs(CH1 - CH2) * 2", "max(CH1, CH2)" —
//     the generalized ExpressionEvaluator (R100) resolves channel names
//     as per-sample variables; t/n/fs keep their stage-3.7 meaning, so
//     mixed expressions work; every syntax error carries its position;
//   * FILTERS: MovingAverage (centered, partial windows at the edges),
//     one-pole RC LowPass / its complement HighPass, BandPass = the
//     cascade LPF(HPF(x)). All pure array transforms — a math CHAIN is
//     calling them in sequence (documented composition).
//
// Honesty rules (the data-integrity doctrine):
//   * every channel must share ONE length — mismatch is an error, never
//     a silent truncation;
//   * channel names may not collide with the evaluator's reserved words
//     (t/n/fs/pi/e — they would be shadowed and quietly misread);
//   * IEEE honesty carries over: 1/0 = +Inf, 0/0 = NaN flow through
//     formulas unmasked;
//   * the RC filter's initial condition is y[0] = x[0] (documented, so a
//     chain of filters is reproducible); cutoffs must respect Nyquist.
//
// Goldens in MathEngineTests were derived from a Python mirror of the
// EXACT algorithms before the C# was written (the R96 rule).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Capture-domain channel math: formulas over named channels + filters.</summary>
    public static class MathEngine
    {
        /// <summary>Identifiers the evaluator always reserves (a channel of
        /// one of these names would be shadowed — rejected up front).</summary>
        public static readonly string[] ReservedNames = { "t", "n", "fs", "pi", "e" };

        // ------------------------------------------------------------------
        // Formulas
        // ------------------------------------------------------------------
        /// <summary>
        /// Evaluate a channel formula: every channel must hold the SAME
        /// number of samples; entry i evaluates with each channel's i-th
        /// sample, t = i/fs, n = i. Returns the computed trace (length =
        /// the common channel length).
        /// </summary>
        public static double[] Evaluate(string expression, Dictionary<string, double[]> channels,
            double sampleRateHz)
        {
            if (expression == null) throw new FormatException("Expression is null.");
            if (channels == null || channels.Count == 0)
            {
                throw new ArgumentException("A math expression needs at least one channel.");
            }
            if (double.IsNaN(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive.");
            }
            var names = new List<string>();
            var rows = new List<double[]>();
            int length = -1;
            foreach (KeyValuePair<string, double[]> entry in channels)
            {
                if (string.IsNullOrWhiteSpace(entry.Key))
                {
                    throw new ArgumentException("Channel names must not be blank.");
                }
                if (Array.IndexOf(ReservedNames, entry.Key) >= 0)
                {
                    throw new ArgumentException("Channel name '" + entry.Key
                        + "' is reserved (t, n, fs, pi, e).");
                }
                if (entry.Value == null || entry.Value.Length == 0)
                {
                    throw new ArgumentException("Channel '" + entry.Key + "' needs at least one sample.");
                }
                if (length < 0)
                {
                    length = entry.Value.Length;
                }
                else if (entry.Value.Length != length)
                {
                    throw new ArgumentException("Channels must share one length: '" + entry.Key
                        + "' holds " + entry.Value.Length.ToString(CultureInfo.InvariantCulture)
                        + " samples, the first channel holds "
                        + length.ToString(CultureInfo.InvariantCulture) + ".");
                }
                names.Add(entry.Key);
                rows.Add(entry.Value);
            }
            return ExpressionEvaluator.SampleChannels(expression, names.ToArray(),
                rows.ToArray(), sampleRateHz, length);
        }

        // ------------------------------------------------------------------
        // Filters (pure array transforms — chain by calling in sequence)
        // ------------------------------------------------------------------
        /// <summary>
        /// Centered moving average. The window covers [i - left, i + right]
        /// with left = w/2, right = w - 1 - left (w = 3 is symmetric; an
        /// even w leans one sample left). Edges average the available
        /// samples (partial windows, never a shorter output); w &gt;= n
        /// yields the whole-array mean everywhere.
        /// </summary>
        public static double[] MovingAverage(double[] samples, int windowSamples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (windowSamples < 1)
            {
                throw new ArgumentException("The window must be at least 1 sample.");
            }
            int n = samples.Length;
            var result = new double[n];
            int left = windowSamples / 2;
            int right = windowSamples - 1 - left;
            for (int i = 0; i < n; i++)
            {
                int lo = i - left; if (lo < 0) lo = 0;
                int hi = i + right; if (hi > n - 1) hi = n - 1;
                double sum = 0.0;
                for (int k = lo; k <= hi; k++) sum += samples[k];
                result[i] = sum / (hi - lo + 1);
            }
            return result;
        }

        /// <summary>
        /// One-pole RC low-pass: a = 1 - exp(-2*pi*fc/fs), y[0] = x[0],
        /// y[i] = y[i-1] + a*(x[i] - y[i-1]). The initial condition is
        /// documented so filter chains are reproducible.
        /// </summary>
        public static double[] LowPass(double[] samples, double cutoffHz, double sampleRateHz)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            ValidateCutoff(cutoffHz, sampleRateHz);
            double a = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / sampleRateHz);
            var result = new double[samples.Length];
            if (samples.Length == 0) return result;
            result[0] = samples[0];
            for (int i = 1; i < samples.Length; i++)
            {
                result[i] = result[i - 1] + a * (samples[i] - result[i - 1]);
            }
            return result;
        }

        /// <summary>The RC high-pass: the input minus its low-pass (the
        /// exact complement — DC is removed to exactly 0).</summary>
        public static double[] HighPass(double[] samples, double cutoffHz, double sampleRateHz)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            double[] low = LowPass(samples, cutoffHz, sampleRateHz);
            var result = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                result[i] = samples[i] - low[i];
            }
            return result;
        }

        /// <summary>Band-pass = the cascade low-pass(high-pass(x)): the band
        /// (lowHz, highHz) with 0 &lt; lowHz &lt; highHz &lt; Nyquist.</summary>
        public static double[] BandPass(double[] samples, double lowHz, double highHz,
            double sampleRateHz)
        {
            if (double.IsNaN(lowHz) || double.IsNaN(highHz) || !(lowHz < highHz))
            {
                throw new ArgumentException("The band needs 0 < low cutoff < high cutoff.");
            }
            return LowPass(HighPass(samples, lowHz, sampleRateHz), highHz, sampleRateHz);
        }

        private static void ValidateCutoff(double cutoffHz, double sampleRateHz)
        {
            if (double.IsNaN(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive.");
            }
            if (double.IsNaN(cutoffHz) || cutoffHz <= 0)
            {
                throw new ArgumentException("The cutoff must be positive.");
            }
            if (cutoffHz >= sampleRateHz / 2.0)
            {
                throw new ArgumentException("The cutoff must stay below Nyquist (fs/2 = "
                    + (sampleRateHz / 2.0).ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz).");
            }
        }
    }
}
