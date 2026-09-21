// =====================================================================
// ENF OcsFFT — Core / Motor / MotorAnalysis.cs
// ---------------------------------------------------------------------------
// R137 (E4.1, the Motor pack opens): the TACHOMETER + steady-state ORDER
// analysis — the NVH classics on a drive test bench:
//   · RPM from an encoder/tach channel: hysteresis rising-edge
//     detection (low/high levels; a tach that starts HIGH gets NO
//     invented edge at sample 0 — the first crossing was before the
//     capture), then per-revolution RPM from every ppr-th edge.
//   · ORDER amplitudes: the components at N x the rotation frequency,
//     measured by direct projection (no bin rounding — exact at any
//     frequency). Phase convention: the component reads
//     A·cos(2πft − φ) with φ = atan2(−Im, Re) in degrees.
// Non-synchronous components (bearing faults, gearbox mesh, hum) sit
// BETWEEN orders — the 137 Hz probe in the mirror proves they never
// leak into an order slot.
// Goldens mirrored in Python BEFORE this code (1920 RPM fixture).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Motor
{
    /// <summary>The RPM profile of one tach capture.</summary>
    public sealed class RpmProfile
    {
        /// <summary>Rising edges detected (sample indices).</summary>
        public int PulseCount;
        public int PulsesPerRevolution;
        /// <summary>Complete revolutions (a trailing partial rev has no
        /// closing edge and is never counted).</summary>
        public int CompleteRevolutions;
        public double MeanRpm;
        public double MinRpm;
        public double MaxRpm;
        /// <summary>One RPM per complete revolution (oldest first).</summary>
        public double[] RpmPerRevolution = new double[0];
    }

    /// <summary>Tachometer analysis: edges -> revolutions -> RPM.</summary>
    public static class RpmAnalysis
    {
        /// <summary>Hysteresis rising-edge detector. An edge fires when the
        /// signal crosses >= highLevel while armed; it re-arms only after
        /// falling <= lowLevel. The capture starts armed only when the
        /// first sample is already low — a tach that starts high gets no
        /// invented edge at index 0.</summary>
        public static int[] DetectRisingEdges(double[] samples,
            double lowLevel, double highLevel)
        {
            if (samples == null || samples.Length == 0)
            {
                throw new ArgumentException("The tach capture is empty.");
            }
            if (!(lowLevel < highLevel))
            {
                throw new ArgumentException("Hysteresis needs lowLevel < highLevel "
                    + "(got " + lowLevel.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " and " + highLevel.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            var edges = new System.Collections.Generic.List<int>();
            bool armed = samples[0] <= lowLevel;
            for (int i = 0; i < samples.Length; i++)
            {
                double value = samples[i];
                if (double.IsNaN(value))
                {
                    throw new ArgumentException("The tach capture holds a NaN sample "
                        + "at index " + i + ".");
                }
                if (armed && value >= highLevel)
                {
                    edges.Add(i);
                    armed = false;
                }
                else if (!armed && value <= lowLevel)
                {
                    armed = true;
                }
            }
            return edges.ToArray();
        }

        /// <summary>The RPM profile from edge indices (strictly
        /// increasing) and the pulses-per-revolution count.</summary>
        public static RpmProfile FromEdges(int[] edgeIndices,
            double sampleRateHz, int pulsesPerRevolution)
        {
            if (edgeIndices == null || edgeIndices.Length == 0)
            {
                throw new ArgumentException("No encoder edges — nothing to "
                    + "measure. Check the tach levels.");
            }
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (pulsesPerRevolution < 1)
            {
                throw new ArgumentOutOfRangeException("pulsesPerRevolution",
                    "Pulses per revolution must be >= 1.");
            }
            for (int i = 1; i < edgeIndices.Length; i++)
            {
                if (edgeIndices[i] <= edgeIndices[i - 1])
                {
                    throw new ArgumentException("Edge indices must be strictly "
                        + "increasing (position " + i + ").");
                }
            }
            int complete = (edgeIndices.Length - 1) / pulsesPerRevolution;
            if (complete < 1)
            {
                throw new ArgumentException("Fewer than one complete revolution ("
                    + edgeIndices.Length + " edge(s), "
                    + pulsesPerRevolution + " pulse(s)/rev — need at least "
                    + (pulsesPerRevolution + 1) + ").");
            }

            var profile = new RpmProfile
            {
                PulseCount = edgeIndices.Length,
                PulsesPerRevolution = pulsesPerRevolution,
                CompleteRevolutions = complete,
                RpmPerRevolution = new double[complete]
            };
            double min = double.MaxValue, max = double.MinValue;
            for (int k = 0; k < complete; k++)
            {
                // one revolution spans edges[ppr*k] .. edges[ppr*(k+1)]
                double rpm = 60.0 * sampleRateHz
                    / (edgeIndices[pulsesPerRevolution * (k + 1)]
                        - edgeIndices[pulsesPerRevolution * k]);
                profile.RpmPerRevolution[k] = rpm;
                if (rpm < min) min = rpm;
                if (rpm > max) max = rpm;
            }
            profile.MinRpm = min;
            profile.MaxRpm = max;
            profile.MeanRpm = complete * 60.0 * sampleRateHz
                / (edgeIndices[pulsesPerRevolution * complete] - edgeIndices[0]);
            return profile;
        }

        /// <summary>The full tach analysis in one call.</summary>
        public static RpmProfile Analyze(double[] tachSamples, double sampleRateHz,
            double lowLevel, double highLevel, int pulsesPerRevolution)
        {
            return FromEdges(DetectRisingEdges(tachSamples, lowLevel, highLevel),
                sampleRateHz, pulsesPerRevolution);
        }
    }

    /// <summary>One order's measured row.</summary>
    public sealed class OrderRow
    {
        public int Order;
        public double FrequencyHz;
        public double PeakAmplitude;
        public double RmsAmplitude;
        /// <summary>Phase of the equivalent A·cos(2πft − φ), degrees.</summary>
        public double PhaseDeg;
    }

    /// <summary>Steady-state order analysis (constant RPM).</summary>
    public static class OrderAnalysis
    {
        /// <summary>Amplitude + phase at integer orders of the rotation
        /// frequency (direct projection — exact at any frequency, no bin
        /// rounding).</summary>
        public static OrderRow[] AmplitudesAtOrders(double[] samples,
            double sampleRateHz, double rotationHz, int[] orders)
        {
            if (orders == null || orders.Length == 0)
            {
                throw new ArgumentException("Specify at least one order.");
            }
            foreach (int order in orders)
            {
                if (order < 1)
                {
                    throw new ArgumentOutOfRangeException("orders",
                        "Orders are integers >= 1 (got " + order + ").");
                }
            }
            if (!(rotationHz > 0) || double.IsInfinity(rotationHz))
            {
                throw new ArgumentOutOfRangeException("rotationHz",
                    "The rotation frequency must be > 0.");
            }
            var rows = new OrderRow[orders.Length];
            for (int i = 0; i < orders.Length; i++)
            {
                double frequency = orders[i] * rotationHz;
                double peak, phase;
                Project(samples, sampleRateHz, frequency, out peak, out phase);
                rows[i] = new OrderRow
                {
                    Order = orders[i],
                    FrequencyHz = frequency,
                    PeakAmplitude = peak,
                    RmsAmplitude = peak / Math.Sqrt(2.0),
                    PhaseDeg = phase
                };
            }
            return rows;
        }

        /// <summary>The amplitude at one arbitrary frequency (the
        /// non-synchronous probe — bearing/gearbox components).</summary>
        public static double PeakAmplitudeAt(double[] samples,
            double sampleRateHz, double frequencyHz)
        {
            double peak, phase;
            Project(samples, sampleRateHz, frequencyHz, out peak, out phase);
            return peak;
        }

        private static void Project(double[] samples, double sampleRateHz,
            double frequencyHz, out double peak, out double phaseDeg)
        {
            if (samples == null || samples.Length < 2)
            {
                throw new ArgumentException("The signal capture is empty.");
            }
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (!(frequencyHz > 0))
            {
                throw new ArgumentOutOfRangeException("frequencyHz",
                    "The frequency must be > 0.");
            }
            if (frequencyHz >= sampleRateHz / 2.0)
            {
                throw new ArgumentOutOfRangeException("frequencyHz",
                    "The frequency " + frequencyHz.ToString("0.##",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " Hz is at/above Nyquist (" +
                    (sampleRateHz / 2.0).ToString("0.##",
                        System.Globalization.CultureInfo.InvariantCulture) + " Hz).");
            }
            double w = 2.0 * Math.PI * frequencyHz / sampleRateHz;
            double re = 0.0, im = 0.0;
            for (int i = 0; i < samples.Length; i++)
            {
                double value = samples[i];
                if (double.IsNaN(value))
                {
                    throw new ArgumentException("The signal holds a NaN sample at "
                        + "index " + i + ".");
                }
                re += value * Math.Cos(w * i);
                im -= value * Math.Sin(w * i);
            }
            peak = 2.0 / samples.Length * Math.Sqrt(re * re + im * im);
            phaseDeg = Math.Atan2(-im, re) * 180.0 / Math.PI;
        }
    }
}
