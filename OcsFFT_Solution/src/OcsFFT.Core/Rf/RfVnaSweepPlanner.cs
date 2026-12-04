// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaSweepPlanner.cs
// ---------------------------------------------------------------------
// What a real sweep needs and a plot does not: how many averages, how
// many cycles per point, whether the record is coherent, and what the
// phase noise actually is.
//
// THE PROBLEM THIS SOLVES. One sine fit on one capture gives an answer
// whose error depends on whatever noise happened to be in that record.
// A VNA averages, and the reason it averages is that the standard error
// of the mean falls as 1/sqrt(n). If the engine reports an uncertainty
// that ignored the averaging, the number would be less trustworthy than
// it looks; if it ignored that averaging HAS a limit, the sweep would
// run forever.
//
// COHERENCE. Fitting a sine at a frequency that is not an exact multiple
// of the record's frequency resolution leaks energy between bins and
// biases the amplitude. The sweep planner therefore states, per point,
// whether the record is coherent (an integer number of cycles) and how
// far from coherent it is when it is not. A non-coherent point is not
// forbidden — a DDS set to 1 kHz into a 48 kHz ADC is not coherent — but
// the caller is told, and the residual it already reports is the honest
// measure of what that cost.
//
// NO FREQUENCY CEILING. The planner asks the DEVICE what it can do (a
// callback, or a stated maximum), and works within that. Nothing here
// carries a limit of its own: a faster board that answers "no ceiling"
// gets a plan for any frequency.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>What the device says it can do. Supplied by the caller (the
    /// device layer), never hard-coded here.</summary>
    public sealed class VnaDeviceLimits
    {
        /// <summary>Highest frequency the device can synthesise and sample.
        /// double.PositiveInfinity means "ask the hardware, I impose nothing".</summary>
        public double MaxFrequencyHz = double.PositiveInfinity;
        /// <summary>Sample rates the acquisition can produce, in Hz.</summary>
        public double[] SampleRatesHz = new double[0];
        /// <summary>Frames per capture the device can hold.</summary>
        public int MaxSamplesPerCapture = 262144;
        /// <summary>DAC update rate (for DDS-style synthesis).</summary>
        public double DacUpdateRateHz = 240e6;

        /// <summary>
        /// A sample rate that puts <paramref name="freqHz"/> comfortably below
        /// Nyquist and still leaves at least <paramref name="minCycles"/> cycles
        /// in <paramref name="targetSamples"/>. Returns 0 when the device cannot
        /// do it — a refusal the planner reports rather than working around.
        /// </summary>
        public double ChooseSampleRate(double freqHz, int targetSamples, double minCycles)
        {
            if (SampleRatesHz == null || SampleRatesHz.Length == 0) return 0.0;
            double need = freqHz * 2.5;             // 2.5x Nyquist: room for the anti-alias filter
            double best = 0.0;
            for (int i = 0; i < SampleRatesHz.Length; i++)
            {
                double fs = SampleRatesHz[i];
                if (!(fs > 0)) continue;
                if (fs < need) continue;             // would alias
                double cycles = targetSamples * freqHz / fs;
                if (cycles < minCycles) continue;    // too few cycles in the record
                if (best == 0.0 || fs < best) best = fs;   // the slowest rate that works keeps the record coherent-ish
            }
            return best;
        }
    }

    /// <summary>One point of a planned sweep.</summary>
    public sealed class VnaSweepPoint
    {
        public double FreqHz;
        public double SampleRateHz;
        public int SamplesPerCapture;
        public int Averages;
        /// <summary>Whole cycles in one record (0 when not evaluated).</summary>
        public double CyclesInRecord;
        /// <summary>True when the record holds an integer number of cycles.</summary>
        public bool IsCoherent;
        /// <summary>Distance from the nearest coherent frequency, in Hz.</summary>
        public double CoherenceErrorHz;
        /// <summary>Why this point cannot be measured, empty when it can.</summary>
        public string Refusal = "";

        public bool IsMeasurable { get { return Refusal.Length == 0; } }
    }

    /// <summary>A planned sweep and the reasoning behind its parameters.</summary>
    public sealed class VnaSweepPlan
    {
        public List<VnaSweepPoint> Points = new List<VnaSweepPoint>();
        /// <summary>Points the device could not do, in frequency order.</summary>
        public List<string> Refusals = new List<string>();
        /// <summary>Expected standard error of one averaged point, relative to a
        /// single capture, for the average count actually planned (1/sqrt(n)).</summary>
        public double AveragingGain;
        public string Summary = "";

        public int MeasurableCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Points.Count; i++) if (Points[i].IsMeasurable) n++;
                return n;
            }
        }
    }

    /// <summary>Turn a frequency list and a stated noise floor into a plan.</summary>
    public static class RfVnaSweepPlanner
    {
        /// <summary>
        /// Plan a sweep.
        /// </summary>
        /// <param name="frequenciesHz">The points to measure. Not limited here.</param>
        /// <param name="limits">What the device reported. Never null in practice;
        /// an unlimited instance is a legitimate answer.</param>
        /// <param name="singleCaptureNoiseRms">The residual the engine typically
        /// sees on one capture, in the units of the measurement (linear).</param>
        /// <param name="targetRelativeUncertainty">The standard error the user will
        /// accept, relative to the measurement itself. 0 means "one average".</param>
        /// <param name="maxAverages">A cap, because a sweep that never ends is not a
        /// measurement. Chosen by the caller; this code does not pick a number of
        /// its own for any frequency.</param>
        public static VnaSweepPlan Plan(
            double[] frequenciesHz,
            VnaDeviceLimits limits,
            double singleCaptureNoiseRms,
            double targetRelativeUncertainty,
            int maxAverages)
        {
            if (frequenciesHz == null || frequenciesHz.Length == 0)
                throw new ArgumentException("A sweep needs at least one frequency point.");
            if (limits == null) limits = new VnaDeviceLimits();
            if (maxAverages < 1) maxAverages = 1;

            var plan = new VnaSweepPlan { Points = new List<VnaSweepPoint>(frequenciesHz.Length) };
            int targetSamples = Math.Min(limits.MaxSamplesPerCapture, 16384);
            if (targetSamples < 256) targetSamples = 256;

            for (int i = 0; i < frequenciesHz.Length; i++)
            {
                double f = frequenciesHz[i];
                var p = new VnaSweepPoint { FreqHz = f, Averages = 1 };
                if (!(f > 0) || double.IsNaN(f) || double.IsInfinity(f))
                {
                    p.Refusal = "the frequency must be positive and finite";
                    plan.Refusals.Add(Fmt(f) + " Hz: " + p.Refusal);
                    plan.Points.Add(p);
                    continue;
                }
                // The ceiling, when there is one, comes from the device.
                if (f > limits.MaxFrequencyHz)
                {
                    p.Refusal = string.Format(CultureInfo.InvariantCulture,
                        "the device reports a maximum of {0:G6} Hz", limits.MaxFrequencyHz);
                    plan.Refusals.Add(Fmt(f) + " Hz: " + p.Refusal);
                    plan.Points.Add(p);
                    continue;
                }

                double fs = limits.ChooseSampleRate(f, targetSamples, 8.0);
                if (fs <= 0.0)
                {
                    p.Refusal = "no available sample rate gives both Nyquist margin and at least 8 cycles in the record";
                    plan.Refusals.Add(Fmt(f) + " Hz: " + p.Refusal);
                    plan.Points.Add(p);
                    continue;
                }
                p.SampleRateHz = fs;
                p.SamplesPerCapture = targetSamples;

                // Coherence: how many whole cycles fit, and how far the requested
                // frequency is from the nearest one.
                double exactCycles = targetSamples * f / fs;
                double nearest = Math.Round(exactCycles);
                p.CyclesInRecord = exactCycles;
                p.IsCoherent = Math.Abs(exactCycles - nearest) < 1e-6;
                p.CoherenceErrorHz = Math.Abs(exactCycles - nearest) * fs / targetSamples;

                // Averages from the noise the caller stated, not a constant.
                if (singleCaptureNoiseRms > 0.0 && targetRelativeUncertainty > 0.0)
                {
                    double need = singleCaptureNoiseRms / targetRelativeUncertainty;
                    double n = need * need;                 // n = (sigma/target)^2
                    if (double.IsNaN(n) || n < 1.0) n = 1.0;
                    if (n > maxAverages) n = maxAverages;
                    p.Averages = (int)Math.Ceiling(n);
                }
                plan.Points.Add(p);
            }

            // The gain the average count actually buys, as 1/sqrt(n).
            int maxA = 1;
            for (int i = 0; i < plan.Points.Count; i++) if (plan.Points[i].Averages > maxA) maxA = plan.Points[i].Averages;
            plan.AveragingGain = 1.0 / Math.Sqrt(maxA);

            int coherent = 0;
            for (int i = 0; i < plan.Points.Count; i++) if (plan.Points[i].IsCoherent) coherent++;
            plan.Summary = string.Format(CultureInfo.InvariantCulture,
                "{0} point(s) planned, {1} measurable, {2} refused; {3} of {0} coherent at the chosen sample rate; "
                + "up to {4} averages (standard error x{5:G3}). The frequency ceiling, when one exists, "
                + "comes from the device limits supplied to this planner, not from this code.",
                plan.Points.Count, plan.MeasurableCount, plan.Refusals.Count, coherent, maxA, plan.AveragingGain);
            return plan;
        }

        /// <summary>
        /// The nearest frequency to <paramref name="freqHz"/> whose record at
        /// <paramref name="sampleRateHz"/> holds an exact integer number of cycles.
        /// Offered because a coherent point is measurably cleaner, and the caller
        /// can decide to move the stimulus by a hair rather than accept leakage.
        /// </summary>
        public static double NearestCoherentFrequency(double freqHz, double sampleRateHz, int samples)
        {
            if (!(freqHz > 0) || !(sampleRateHz > 0) || samples < 2)
                throw new ArgumentException("A coherent frequency needs a positive frequency, sample rate and at least two samples.");
            double cycles = Math.Round(samples * freqHz / sampleRateHz);
            if (cycles < 1.0) cycles = 1.0;
            return cycles * sampleRateHz / samples;
        }

        /// <summary>
        /// The standard error of the mean of n captures, given the per-capture
        /// standard deviation. This is the arithmetic behind AveragingGain, kept
        /// public so a report can show the derivation rather than the outcome.
        /// </summary>
        public static double StandardErrorOfMean(double perCaptureStdDev, int n)
        {
            if (n < 1) n = 1;
            if (double.IsNaN(perCaptureStdDev) || perCaptureStdDev < 0.0) return double.NaN;
            return perCaptureStdDev / Math.Sqrt(n);
        }

        private static string Fmt(double v)
        {
            return v.ToString("G6", CultureInfo.InvariantCulture);
        }
    }
}
