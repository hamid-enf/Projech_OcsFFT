// =====================================================================
// ENF OcsFFT — Core / Power / PowerAnalysis.cs
// ---------------------------------------------------------------------------
// R129 (E4.1, the Power pack): single-phase AC power metrology over a
// paired voltage + current capture — the P/Q/S/PF set, the DISPLACEMENT
// factor (DPF — the fundamental phase story) kept honestly apart from
// the TRUE power factor (which distortion also drags down), per-order
// harmonic power rows, and THD on both channels. The harmonic facts are
// inherited from SpectrumAnalyzer (rect window, power-of-two block);
// the energetics are integrated in the TIME domain (the metrology
// reference is the signal itself — same doctrine as the spectrum).
//
// Sign convention: Q > 0 for a LAGGING (inductive) current. For
// non-sinusoidal loads S^2 - P^2 also holds the DISTORTION power —
// reported as non-active VAR with the sign taken from the fundamental
// displacement (the honest reading of IEEE-1459's simplified split).
//
// Goldens were mirrored in Python BEFORE this file (three fixtures:
// in-phase, 60-degree lag, 30 % third-harmonic distortion).
//
// R130b (catch #32): the harmonic/THD extraction is VOLTAGE-REFERENCED —
// the line defines the fundamental. The current's own dominant component
// may be a HARMONIC (I3 > I1 happens on real rectifier/LED loads); the
// spectrum engine's peak-pick is a display heuristic, never a metrology
// reference. Every order is read at k = h x f0(binWidth) on BOTH
// channels directly from the transform bins.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>One harmonic order's power row (RMS values, watts).</summary>
    public sealed class PowerHarmonicRow
    {
        public int Order;
        public double FrequencyHz;
        public double VoltsRms;
        public double AmpsRms;
        public double Watts;
        /// <summary>Current phase relative to voltage at this order (deg).</summary>
        public double PhaseDeg;
    }

    /// <summary>The single-phase power measurement set.</summary>
    public sealed class PowerMetrics
    {
        public int SampleCount;
        public double SampleRateHz;
        /// <summary>0 when neither channel shows a fundamental.</summary>
        public double FundamentalHz;
        public double Vrms;
        public double Irms;
        public double ApparentVa;
        public double ActiveW;
        /// <summary>sqrt(S^2 - P^2), signed by the fundamental displacement.</summary>
        public double NonActiveVar;
        /// <summary>True power factor P/S (distortion included).</summary>
        public double PowerFactor;
        /// <summary>Displacement factor cos(phi1) — the fundamental only.</summary>
        public double DisplacementFactor;
        /// <summary>Current phase relative to voltage at the fundamental (deg).</summary>
        public double PhaseDeg;
        public double VoltageThdPercent;
        public double CurrentThdPercent;
        public List<PowerHarmonicRow> Harmonics = new List<PowerHarmonicRow>();
    }

    /// <summary>Single-phase power analysis (P/Q/S/PF + harmonics).</summary>
    public static class PowerAnalysis
    {
        /// <summary>Analyze a paired capture. The block length must be a
        /// power of two (the spectrum engine's rule); an integer number of
        /// fundamental cycles keeps every number exact.</summary>
        public static PowerMetrics Analyze(double[] volts, double[] amps,
            double sampleRateHz, int maxOrder)
        {
            if (volts == null || volts.Length == 0)
            {
                throw new ArgumentException("The voltage capture is empty.");
            }
            if (amps == null || amps.Length == 0)
            {
                throw new ArgumentException("The current capture is empty.");
            }
            if (volts.Length != amps.Length)
            {
                throw new ArgumentException("The voltage and current captures must " +
                    "have the same length (got " + volts.Length + " and " +
                    amps.Length + ").");
            }
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (maxOrder < 1) maxOrder = 1;
            for (int i = 0; i < volts.Length; i++)
            {
                if (double.IsNaN(volts[i]) || double.IsNaN(amps[i]))
                {
                    throw new ArgumentException("The captures hold a NaN sample at " +
                        "index " + i + " — power metrics must be finite everywhere.");
                }
            }

            // ---- time domain: the energetics -----------------------------
            double vsq = 0.0, isq = 0.0, p = 0.0;
            for (int i = 0; i < volts.Length; i++)
            {
                vsq += volts[i] * volts[i];
                isq += amps[i] * amps[i];
                p += volts[i] * amps[i];
            }
            int n = volts.Length;
            double vrms = Math.Sqrt(vsq / n);
            double irms = Math.Sqrt(isq / n);
            p /= n;
            double s = vrms * irms;

            // ---- spectra: the harmonic story (rect — exact on cycles) -----
            SpectrumResult vs = SpectrumAnalyzer.Analyze(volts, sampleRateHz,
                WindowKind.Rect, maxOrder);
            SpectrumResult @is = SpectrumAnalyzer.Analyze(amps, sampleRateHz,
                WindowKind.Rect, maxOrder);

            var metrics = new PowerMetrics
            {
                SampleCount = n,
                SampleRateHz = sampleRateHz,
                FundamentalHz = vs.FundamentalAmplitude > 0
                    ? vs.FundamentalHz : @is.FundamentalHz,
                Vrms = vrms,
                Irms = irms,
                ApparentVa = s,
                ActiveW = p,
                PowerFactor = s > 0 ? p / s : 0.0
                // THDs are set below — VOLTAGE-REFERENCED (catch #32)
            };

            // ---- per-order rows: voltage-referenced bin reads ---------------
            // The line (voltage) defines the fundamental; every order is read
            // at k = h x f0 / binWidth on BOTH channels straight from the
            // transform bins. The current's own peak-picked fundamental is
            // NEVER used for amplitudes (its dominant component may be a
            // harmonic — catch #32).
            double v1Rms = 0.0, i1Rms = 0.0, vHarmSq = 0.0, iHarmSq = 0.0;
            double phiRad = 0.0;
            for (int order = 1; order <= maxOrder; order++)
            {
                double voltPeak = 0.0, ampPeak = 0.0, rowPhaseRad = 0.0;
                if (metrics.FundamentalHz > 0)
                {
                    int kh = (int)Math.Round(order * metrics.FundamentalHz
                        / vs.BinWidthHz);
                    if (kh >= 1 && kh < vs.Re.Length && kh < @is.Re.Length)
                    {
                        voltPeak = 2.0 * Math.Sqrt(vs.Re[kh] * vs.Re[kh]
                            + vs.Im[kh] * vs.Im[kh]) / n;
                        ampPeak = 2.0 * Math.Sqrt(@is.Re[kh] * @is.Re[kh]
                            + @is.Im[kh] * @is.Im[kh]) / n;
                        if (voltPeak > 0 && ampPeak > 0)
                        {
                            double phV = Math.Atan2(vs.Im[kh], vs.Re[kh]);
                            double phI = Math.Atan2(@is.Im[kh], @is.Re[kh]);
                            rowPhaseRad = phI - phV;
                            if (rowPhaseRad > Math.PI) rowPhaseRad -= 2.0 * Math.PI;
                            if (rowPhaseRad < -Math.PI) rowPhaseRad += 2.0 * Math.PI;
                            if (order == 1) phiRad = rowPhaseRad;
                        }
                    }
                }
                double voltRms = voltPeak / Math.Sqrt(2.0);
                double ampRms = ampPeak / Math.Sqrt(2.0);
                if (order == 1)
                {
                    v1Rms = voltRms;
                    i1Rms = ampRms;
                }
                else
                {
                    vHarmSq += voltRms * voltRms;
                    iHarmSq += ampRms * ampRms;
                }
                metrics.Harmonics.Add(new PowerHarmonicRow
                {
                    Order = order,
                    FrequencyHz = order * metrics.FundamentalHz,
                    VoltsRms = voltRms,
                    AmpsRms = ampRms,
                    Watts = voltPeak * ampPeak / 2.0 * Math.Cos(rowPhaseRad),
                    PhaseDeg = rowPhaseRad * 180.0 / Math.PI
                });
            }

            // ---- THD (voltage-referenced) + displacement ---------------------
            metrics.VoltageThdPercent = v1Rms > 0
                ? 100.0 * Math.Sqrt(vHarmSq) / v1Rms : 0.0;
            metrics.CurrentThdPercent = i1Rms > 0
                ? 100.0 * Math.Sqrt(iHarmSq) / i1Rms : 0.0;
            metrics.PhaseDeg = phiRad * 180.0 / Math.PI;
            metrics.DisplacementFactor = Math.Cos(phiRad);

            // non-active power, signed by the fundamental displacement
            // (lagging -> positive; a pure-distortion load reads positive
            // by convention — its non-active power IS the distortion D).
            double qMagnitude = Math.Sqrt(Math.Max(0.0, s * s - p * p));
            metrics.NonActiveVar = Math.Sin(-phiRad) < -1e-12 ? -qMagnitude : qMagnitude;
            return metrics;
        }
    }
}
