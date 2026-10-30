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
using System.Threading;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>One harmonic order's power row (RMS values, watts).</summary>
    public sealed class PowerHarmonicRow
    {
        public int Order;
        /// <summary>False when this order has no usable positive-frequency
        /// FFT bin strictly below Nyquist, the bin duplicates a lower order,
        /// or there is no fundamental. Numeric fields remain zero for
        /// compatibility; they are not measurements.</summary>
        public bool IsMeasured = true;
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
            return Analyze(volts, amps, sampleRateHz, maxOrder, CancellationToken.None);
        }

        /// <summary>Cooperatively cancellable variant. Inputs must remain
        /// unchanged throughout the call. SpectrumAnalyzer itself is not
        /// cancellable, so a running spectrum can delay observation. No
        /// partial PowerMetrics is returned when cancellation is observed.</summary>
        public static PowerMetrics Analyze(double[] volts, double[] amps,
            double sampleRateHz, int maxOrder, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
            bool hasNonZeroVoltage = false, hasNonZeroCurrent = false;
            for (int i = 0; i < volts.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                // R77 (S17c2-05, his V2 audit): the guard tells the truth it
                // always claimed — "finite everywhere" rejected NaN only and
                // Infinity walked past it into silently poisoned metrics.
                if (double.IsNaN(volts[i]) || double.IsInfinity(volts[i])
                    || double.IsNaN(amps[i]) || double.IsInfinity(amps[i]))
                {
                    throw new ArgumentException("The captures hold a non-finite sample at " +
                        "index " + i + " — power metrics must be finite everywhere.");
                }
                hasNonZeroVoltage |= volts[i] != 0.0;
                hasNonZeroCurrent |= amps[i] != 0.0;
            }

            // ---- time domain: the energetics -----------------------------
            double vsq = 0.0, isq = 0.0, p = 0.0;
            for (int i = 0; i < volts.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                vsq += volts[i] * volts[i];
                isq += amps[i] * amps[i];
                p += volts[i] * amps[i];
            }
            // Finite samples alone do not guarantee finite sums or products.
            // Refuse unrepresentable intermediate results instead of returning
            // plausible-looking NaN/Infinity power metrics.
            if (!IsFinite(vsq) || !IsFinite(isq) || !IsFinite(p))
                throw new ArgumentException("Power accumulation exceeds the finite numeric range.");
            int n = volts.Length;
            double meanVoltsSquared = vsq / n, meanAmpsSquared = isq / n;
            // The direct sum-of-squares algorithm can underflow a nonzero
            // waveform to a false zero or a low-precision subnormal mean.
            // Refuse that range rather than claiming a measurement; this is
            // not a scaled RMS algorithm covering all finite doubles.
            const double SmallestNormal = 2.2250738585072014e-308;
            if ((hasNonZeroVoltage && meanVoltsSquared < SmallestNormal)
                || (hasNonZeroCurrent && meanAmpsSquared < SmallestNormal))
                throw new ArgumentException("Power RMS is below the supported numeric range.");
            double vrms = Math.Sqrt(meanVoltsSquared);
            double irms = Math.Sqrt(meanAmpsSquared);
            p /= n;
            double s = vrms * irms;
            if (!IsFinite(vrms) || !IsFinite(irms) || !IsFinite(p) || !IsFinite(s))
                throw new ArgumentException("Power RMS or apparent power exceeds the finite numeric range.");

            // ---- spectra: the harmonic story rides the R270 estimator ----
            // R77 (S17c2-01, his V2 audit): the old reads sat at the RAW
            // integer multiple of the RAW peak bin — under an off-bin
            // fundamental every harmonic carried the h-fold position error
            // AND the Rect scalloping (his report: "several-fold low"; the
            // mirror's 13.45-bin fixture: THD_V 8.4% on a 30% truth). The
            // full entry with the window-matched fit (Rect IS the degenerate
            // cosine window — the fit is exact) supplies the interpolated
            // basis; the rows below read at THAT position with the window's
            // own lobe gain undoing the scalloping — the same law the THD
            // engine has ridden since R274/R7-1. Rect stays (exact on
            // cycles, the sharpest lobe); the energetics never touch the
            // spectrum (time domain, the file's own doctrine).
            cancellationToken.ThrowIfCancellationRequested();
            SpectrumResult vs = SpectrumAnalyzer.Analyze(volts, sampleRateHz,
                WindowKind.Rect, maxOrder, null,
                InterpolationMethod.WindowMatched, true, false, false);
            cancellationToken.ThrowIfCancellationRequested();
            SpectrumResult @is = SpectrumAnalyzer.Analyze(amps, sampleRateHz,
                WindowKind.Rect, maxOrder, null,
                InterpolationMethod.WindowMatched, true, false, false);
            cancellationToken.ThrowIfCancellationRequested();
            ValidateSpectrumForPower(vs, cancellationToken);
            ValidateSpectrumForPower(@is, cancellationToken);

            var metrics = new PowerMetrics
            {
                SampleCount = n,
                SampleRateHz = sampleRateHz,
                FundamentalHz = PowerHarmonicBasis(vs,
                    @is),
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
            int previousMeasuredBin = 0;
            // R77: the lobe kernel rides WHENEVER the fit succeeded and the
            // tone is genuinely off-bin (the relative floor in the helpers
            // below); a failed fit or an on-bin tone leaves the raw law
            // standing — the exact-cycle goldens are bit-identical.
            double[] lobeKernel = PowerHarmonicKernel(vs);
            for (int order = 1; order <= maxOrder; order++)
            {
                if ((order & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                double voltPeak = 0.0, ampPeak = 0.0, rowPhaseRad = 0.0;
                bool measured = false;
                if (metrics.FundamentalHz > 0)
                {
                    // R77: the INTERPOLATED position — the h-fold error of
                    // the raw integer multiple dies here; the rounded bin
                    // keeps the phase-difference law (both channels at one
                    // bin of one frequency carry the same sub-bin bias —
                    // the DIFFERENCE cancels it; only the amplitudes move).
                    double pos = order * metrics.FundamentalHz / vs.BinWidthHz;
                    // Re/Im are full two-sided transforms. Bins above N/2
                    // are negative frequencies, not higher harmonics. The
                    // Nyquist bin itself has a different scaling and no
                    // ordinary phase; refuse it here instead of doubling it.
                    int kh = IsFinite(pos) && pos >= 0 && pos < n / 2.0
                        ? (int)Math.Round(pos) : -1;
                    // Adjacent orders can round to the same bin when a
                    // capture has too little frequency resolution. Reusing
                    // the bin would invent an independent harmonic.
                    if (kh >= 1 && kh > previousMeasuredBin && kh < n / 2
                        && kh < vs.Re.Length && kh < @is.Re.Length)
                    {
                        previousMeasuredBin = kh;
                        measured = true;
                        double lobeGain = lobeKernel != null
                            ? PeakInterpolation.WindowLobeGain(lobeKernel, pos - kh)
                            : 1.0;
                        voltPeak = 2.0 * Math.Sqrt(vs.Re[kh] * vs.Re[kh]
                            + vs.Im[kh] * vs.Im[kh]) / n / lobeGain;
                        ampPeak = 2.0 * Math.Sqrt(@is.Re[kh] * @is.Re[kh]
                            + @is.Im[kh] * @is.Im[kh]) / n / lobeGain;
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
                    IsMeasured = measured,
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
            ValidateFiniteMetrics(metrics, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return metrics;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static void ValidateSpectrumForPower(SpectrumResult spectrum, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsFinite(spectrum.BinWidthHz) || !(spectrum.BinWidthHz > 0)
                || !IsFinite(spectrum.FundamentalHz) || !IsFinite(spectrum.FundamentalAmplitude)
                || !IsFinite(spectrum.InterpolatedFundamentalHz) || !IsFinite(spectrum.LobeFitAmplitude))
                throw new ArgumentException("Power spectrum is outside the finite numeric range.");
            for (int k = 0; k < spectrum.Re.Length; k++)
            {
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (!IsFinite(spectrum.Re[k]) || !IsFinite(spectrum.Im[k]))
                    throw new ArgumentException("Power spectrum is outside the finite numeric range.");
            }
            for (int k = 0; k < spectrum.Amplitudes.Length; k++)
            {
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (!IsFinite(spectrum.Amplitudes[k]))
                    throw new ArgumentException("Power spectrum amplitude is outside the finite numeric range.");
            }
        }

        private static void ValidateFiniteMetrics(PowerMetrics m, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsFinite(m.FundamentalHz) || !IsFinite(m.Vrms) || !IsFinite(m.Irms)
                || !IsFinite(m.ApparentVa) || !IsFinite(m.ActiveW) || !IsFinite(m.NonActiveVar)
                || !IsFinite(m.PowerFactor) || !IsFinite(m.DisplacementFactor) || !IsFinite(m.PhaseDeg)
                || !IsFinite(m.VoltageThdPercent) || !IsFinite(m.CurrentThdPercent))
                throw new ArgumentException("Power metrics are outside the finite numeric range.");
            int checkedRows = 0;
            foreach (PowerHarmonicRow row in m.Harmonics)
            {
                if ((checkedRows++ & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (!IsFinite(row.FrequencyHz) || !IsFinite(row.VoltsRms) || !IsFinite(row.AmpsRms)
                    || !IsFinite(row.Watts) || !IsFinite(row.PhaseDeg))
                    throw new ArgumentException("A harmonic power row is outside the finite numeric range.");
            }
        }

        /// <summary>R77 (S17c2-01): the harmonic basis — the VOLTAGE's
        /// fitted fundamental (catch #32: the current's own peak-picked
        /// fundamental is never the reference), with the metrology on-bin
        /// guard: a tone whose peak neighbours sit below 1e-9 of the peak
        /// is ON-BIN (a genuine off-bin tone leaks >= 0.21 of itself into
        /// the immediate neighbours) — the raw bin IS the truth, delta 0,
        /// deterministically (never roundoff luck). The current's fitted
        /// f0 is only the no-fundamental fallback.</summary>
        private static double PowerHarmonicBasis(SpectrumResult vs, SpectrumResult @is)
        {
            if (vs.FundamentalAmplitude <= 0)
            {
                return @is.InterpolatedFundamentalHz;
            }
            int peakBin = (int)Math.Round(vs.FundamentalHz / vs.BinWidthHz);
            bool neighboursReachable = peakBin >= 1 && peakBin + 1 < vs.Amplitudes.Length;
            bool onBin = !neighboursReachable
                || (vs.Amplitudes[peakBin - 1] < 1e-9 * vs.FundamentalAmplitude
                    && vs.Amplitudes[peakBin + 1] < 1e-9 * vs.FundamentalAmplitude);
            return onBin ? vs.FundamentalHz : vs.InterpolatedFundamentalHz;
        }

        /// <summary>R77: the Rect lobe kernel, handed to the row reads only
        /// when the voltage's fit succeeded AND the tone is genuinely
        /// off-bin (the same relative floor) — otherwise null: the raw law
        /// stands, the honest exit (never a corrected-by-garbage
        /// number).</summary>
        private static double[] PowerHarmonicKernel(SpectrumResult vs)
        {
            if (vs.FundamentalAmplitude <= 0 || vs.LobeFitAmplitude <= 0)
            {
                return null;
            }
            int peakBin = (int)Math.Round(vs.FundamentalHz / vs.BinWidthHz);
            bool neighboursReachable = peakBin >= 1 && peakBin + 1 < vs.Amplitudes.Length;
            if (!neighboursReachable
                || (vs.Amplitudes[peakBin - 1] < 1e-9 * vs.FundamentalAmplitude
                    && vs.Amplitudes[peakBin + 1] < 1e-9 * vs.FundamentalAmplitude))
            {
                return null;   // on-bin: the identity law
            }
            return PeakInterpolation.CenteredLobeKernel(
                WindowFunctions.Coefficients(WindowKind.Rect));
        }
    }
}
