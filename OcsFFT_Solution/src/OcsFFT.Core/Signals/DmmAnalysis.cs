// =====================================================================
// ENF OcsFFT — Core / Signals / DmmAnalysis.cs
// ---------------------------------------------------------------------
// R192 (batch 2 of the scan harvest, gap A4): THE DMM FACE — the
// always-on meter over any waveform. The scan's finding: Tek ships a
// free 4-digit DVM + 8-digit counter with every scope; TiePie's
// multimeter-with-gauge is a first-class instrument. We have the math
// (MeasurementMath) but no METER face — this engine is that face's
// Core half (the UI is the DMM / Logger window).
//
// The contract (the twin of mirror_r192.py's DMM half):
//   * Vdc  = the mean (the DC component);
//   * Vac  = the true AC RMS = the POPULATION standard deviation (the
//     DC-removed RMS — a meter's "VAC" reading, never the naive
//     peak-to-peak/2√2 of a sine assumption);
//   * Vrms = the true RMS = sqrt(mean(x²)) (DC + AC together);
//   * Vmax/Vmin/Vpp = the extremes of the window;
//   * FrequencyHz = the MEDIAN of the intervals between RISING
//     SCHMITT crossings, NaN with < 2 crossings — an honest absence,
//     never an invented frequency. R5-1 (the audit's median law,
//     RunningMeasurements' own): the old MEAN period borrowed every
//     dropout's gap and every glitch's extra crossing (thirty
//     flattened pulses of a 250 Hz square read 242.5 Hz; the median
//     outvotes the corrupt intervals and answers the true pace).
//     R43 (the R37 ledger's own leftover — S11-02/S11-03's family):
//     the raw midpoint rule with INTEGER stamps is retired; the
//     engine rides the live R282x Schmitt law (arm below mid, stamp
//     at mid + 5% of Vpp, the stamp INTERPOLATED sub-sample) — the
//     same engine as MeasurementMath.Frequency, one truth;
//   * CounterEdges = the count of the SCHMITT-qualified rising edges
//     (the debounced event counter — a noisy edge counts ONCE),
//     CounterHz = edges / window seconds.
//
// Refusals (ArgumentException, the messages exact):
//   "The sample array is null or empty."
//   "The sample rate must be positive."
//   "The samples must be finite."
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One DMM reading over a waveform window.</summary>
    public sealed class DmmReading
    {
        public double Vdc;
        public double Vac;
        public double Vrms;
        public double Vmin;
        public double Vmax;
        public double Vpp;
        /// <summary>NaN when fewer than 2 rising mid-crossings.</summary>
        public double FrequencyHz;
        public int CounterEdges;
        public double CounterHz;
    }

    /// <summary>The DMM engine: pure math, no UI, no state.</summary>
    public static class DmmAnalysis
    {
        /// <summary>Analyze one window. Throws ArgumentException with
        /// the contract message on any refusal.</summary>
        public static DmmReading Analyze(double[] samples, double fs)
        {
            if (samples == null || samples.Length == 0)
            {
                throw new ArgumentException(
                    "The sample array is null or empty.");
            }
            if (double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int n = samples.Length;
            double vmin = samples[0], vmax = samples[0];
            double sum = 0, sumSquares = 0;
            for (int i = 0; i < n; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    throw new ArgumentException("The samples must be finite.");
                }
                if (v < vmin) vmin = v;
                if (v > vmax) vmax = v;
                sum += v;
                sumSquares += v * v;
            }
            double mean = sum / n;
            double variance = 0;
            for (int i = 0; i < n; i++)
            {
                double d = samples[i] - mean;
                variance += d * d;
            }
            variance /= n;
            double mid = (vmin + vmax) / 2.0;
            // R43 (S11-02/S11-03's family, the R37 leftover): the R282x
            // Schmitt law — arm below mid, stamp at mid + 5% of Vpp, the
            // stamp INTERPOLATED. The raw midpoint rule fired on every
            // noise wiggle at the mid (a 10 Hz sine with 5 mV of noise
            // minted dozens of crossings per true edge and the median
            // read the NOISE period — tens of kHz), and the integer
            // stamps quantized a 100.4-sample period to 100/101. The
            // counter counts the DEBOUNCED edges now (a noisy edge is
            // ONE event).
            double band = 0.05 * (vmax - vmin);
            var rising = new List<double>();
            bool armed = false;
            double prev = samples[0];
            for (int i = 1; i < n; i++)
            {
                double s = samples[i];
                if (!armed)
                {
                    if (s < mid) armed = true;
                }
                else if (s >= mid + band)
                {
                    double denom = s - prev;
                    double f = denom > 0 ? (mid + band - prev) / denom : 0.0;
                    if (f < 0.0) f = 0.0;
                    if (f > 1.0) f = 1.0;
                    rising.Add(i - 1 + f);
                    armed = false;
                }
                prev = s;
            }
            int edges = rising.Count;
            var reading = new DmmReading
            {
                Vdc = mean,
                Vac = Math.Sqrt(variance),
                Vrms = Math.Sqrt(sumSquares / n),
                Vmin = vmin,
                Vmax = vmax,
                Vpp = vmax - vmin,
                CounterEdges = edges,
                CounterHz = edges / (n / fs)
            };
            if (edges >= 2)
            {
                // R5-1: the MEDIAN of the rising-crossing intervals —
                // the convention matches RunningMeasurements.MedianUp
                // Interval exactly (odd = the middle, even = the mean of
                // the two middles). The counter below keeps its own
                // semantics (edges / window) — the COUNTER counts, the
                // METER measures.
                double[] spans = new double[edges - 1];
                for (int k = 0; k < spans.Length; k++)
                {
                    spans[k] = rising[k + 1] - rising[k];
                }
                Array.Sort(spans);
                double median = (spans.Length % 2 == 1)
                    ? spans[spans.Length / 2]
                    : (spans[spans.Length / 2 - 1] + spans[spans.Length / 2]) / 2.0;
                reading.FrequencyHz = fs / median;
            }
            else
            {
                reading.FrequencyHz = double.NaN;
            }
            return reading;
        }
    }
}
