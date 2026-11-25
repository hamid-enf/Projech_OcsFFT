// =====================================================================
// ENF OcsFFT — Core / Power / PolyPhaseAnalysis.cs
// ---------------------------------------------------------------------------
// R133 (E4.1, the Power pack): THREE-PHASE analysis — per-phase metrics
// (reused from PowerAnalysis), the totals, symmetrical components
// (positive/negative/zero sequence at the fundamental, RMS), the IEC
// unbalance factor (100 x I2/I1) and the Clarke-Park (dq) view.
//
// Conventions (fixed, documented, mirrored):
//   · The reference is the PHASE-A VOLTAGE (catch #32: the line defines
//     the fundamental — never the current's own peak).
//   · Clarke is amplitude-invariant: a = (2ia-ib-ic)/3,
//     b = (ib-ic)/sqrt(3); zero-sequence never enters a/b.
//   · Park d-axis is aligned with the phase-A voltage vector; id/iq are
//     the block means of the instantaneous dq currents, expressed as
//     RMS-equivalent (mean / sqrt(2)): a balanced unity load reads
//     id = the phase Irms, iq = 0.
//   · iq < 0 means LAGGING (inductive) — same sign story as phi/Q.
//   · Unbalance is 100 x I2/I1; with no measurable positive sequence
//     (pure negative-sequence set) it is NaN — NO verdict, never 0.
//   · Sequence order: Ib lags Ia by ~120 deg = "ABC" (positive); leads
//     = "ACB" (negative); indeterminate = "unknown".
//
// Goldens mirrored in Python BEFORE this code (fixtures A/B/C/D at
// 1024 samples, 1024 Hz, 50 Hz fundamental).
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>The three-phase measurement set.</summary>
    public sealed class PolyPhaseMetrics
    {
        public int SampleCount;
        public double SampleRateHz;
        /// <summary>Phase-A spectral peak candidate in Hz; 0 when none is found.
        /// A nonzero value alone does not prove a usable reference; check
        /// HasPhaseAReference before using sequence or dq values.</summary>
        public double FundamentalHz;
        /// <summary>Whether a usable phase-A voltage reference exists for
        /// sequence and dq. The numerical sequence/dq defaults are not
        /// measurements when this is false. Physical alignment is not proved.</summary>
        public bool HasPhaseAReference;
        /// <summary>Dominant current "ABC" (positive), "ACB" (negative), or "unknown"
        /// for no reference, no sequence, or an ambiguous tie.</summary>
        public string SequenceOrder = "unknown";
        public double TotalActiveW;
        public double TotalApparentVa;
        /// <summary>Sum of the per-phase signed non-active powers.</summary>
        public double TotalNonActiveVar;
        public double TotalPowerFactor;
        /// <summary>Positive-sequence current, amps RMS.</summary>
        public double I1Rms;
        /// <summary>Negative-sequence current, amps RMS.</summary>
        public double I2Rms;
        /// <summary>Zero-sequence current, amps RMS.</summary>
        public double I0Rms;
        /// <summary>100 x I2/I1; NaN when no measurable positive sequence.</summary>
        public double UnbalancePercent;
        /// <summary>d-axis current, RMS-equivalent (see header).</summary>
        public double IdRms;
        /// <summary>q-axis current, RMS-equivalent; negative = lagging.</summary>
        public double IqRms;
        /// <summary>One PowerMetrics per phase (a, b, c) — harmonics included.</summary>
        public List<PowerMetrics> PerPhase = new List<PowerMetrics>();
    }

    /// <summary>Three-phase analysis: totals + sequence + Clarke-Park.</summary>
    public static class PolyPhaseAnalysis
    {
        private const double PhasorFloor = 1e-12;

        /// <summary>Analyze a three-phase set (six channels, equal length,
        /// power-of-two block).</summary>
        public static PolyPhaseMetrics Analyze(double[] va, double[] vb, double[] vc,
            double[] ia, double[] ib, double[] ic, double sampleRateHz, int maxOrder)
        {
            string bad = null;
            if (IsEmpty(va) || IsEmpty(vb) || IsEmpty(vc)) bad = "a voltage";
            else if (IsEmpty(ia) || IsEmpty(ib) || IsEmpty(ic)) bad = "a current";
            if (bad != null)
            {
                throw new ArgumentException("The three-phase set is missing " + bad
                    + " channel.");
            }
            int n = va.Length;
            if (vb.Length != n || vc.Length != n || ia.Length != n || ib.Length != n
                || ic.Length != n)
            {
                throw new ArgumentException("The six channels must have the same "
                    + "length (got V " + va.Length + "/" + vb.Length + "/" + vc.Length
                    + ", I " + ia.Length + "/" + ib.Length + "/" + ic.Length + ").");
            }
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (!FftEngine.IsPowerOfTwo(n))
            {
                throw new ArgumentException("The block length must be a power of two, got "
                    + n + " (the spectrum engine's rule).");
            }
            for (int i = 0; i < n; i++)
            {
                // R77 (S17c2-05's family): "finite everywhere" rejects
                // Infinity too — it used to walk past a NaN-only check.
                if (double.IsNaN(va[i]) || double.IsInfinity(va[i])
                    || double.IsNaN(vb[i]) || double.IsInfinity(vb[i])
                    || double.IsNaN(vc[i]) || double.IsInfinity(vc[i])
                    || double.IsNaN(ia[i]) || double.IsInfinity(ia[i])
                    || double.IsNaN(ib[i]) || double.IsInfinity(ib[i])
                    || double.IsNaN(ic[i]) || double.IsInfinity(ic[i]))
                {
                    throw new ArgumentException("The captures hold a non-finite sample at index "
                        + i + " — poly-phase metrics must be finite everywhere.");
                }
            }

            var metrics = new PolyPhaseMetrics
            {
                SampleCount = n,
                SampleRateHz = sampleRateHz
            };

            // ---- per phase (the single-phase engine, reused) ---------------
            metrics.PerPhase.Add(PowerAnalysis.Analyze(va, ia, sampleRateHz, maxOrder));
            metrics.PerPhase.Add(PowerAnalysis.Analyze(vb, ib, sampleRateHz, maxOrder));
            metrics.PerPhase.Add(PowerAnalysis.Analyze(vc, ic, sampleRateHz, maxOrder));
            foreach (PowerMetrics phase in metrics.PerPhase)
            {
                metrics.TotalActiveW += phase.ActiveW;
                metrics.TotalApparentVa += phase.ApparentVa;
                metrics.TotalNonActiveVar += phase.NonActiveVar;
            }
            metrics.TotalPowerFactor = metrics.TotalApparentVa > 0
                ? metrics.TotalActiveW / metrics.TotalApparentVa : 0.0;
            ValidateTotals(metrics);

            // ---- the reference: the phase-A voltage spectrum ---------------
            SpectrumResult vSpec = SpectrumAnalyzer.Analyze(va, sampleRateHz,
                WindowKind.Rect, 1);
            double f0 = vSpec.FundamentalHz;
            metrics.FundamentalHz = f0;
            if (f0 <= 0 || !PowerCompliance.HasFundamentalVoltage(metrics.PerPhase[0]))
            {
                // Numeric zeros are legacy placeholders, not measurements.
                // Callers must check HasPhaseAReference before displaying them.
                metrics.UnbalancePercent = double.NaN;
                return metrics;
            }
            double position = f0 / vSpec.BinWidthHz;
            if (!IsFinite(position) || position < 1 || position >= n / 2.0)
            {
                metrics.UnbalancePercent = double.NaN;
                return metrics;
            }
            int k1 = (int)Math.Round(position);
            if (k1 < 1 || k1 >= n / 2 || k1 >= vSpec.Re.Length)
            {
                metrics.UnbalancePercent = double.NaN;
                return metrics;
            }
            metrics.HasPhaseAReference = true;

            // ---- current phasors at the fundamental -------------------------
            SpectrumResult iaSpec = SpectrumAnalyzer.Analyze(ia, sampleRateHz,
                WindowKind.Rect, 1);
            SpectrumResult ibSpec = SpectrumAnalyzer.Analyze(ib, sampleRateHz,
                WindowKind.Rect, 1);
            SpectrumResult icSpec = SpectrumAnalyzer.Analyze(ic, sampleRateHz,
                WindowKind.Rect, 1);
            var pa = PhasorAt(iaSpec, k1, n);
            var pb = PhasorAt(ibSpec, k1, n);
            var pc = PhasorAt(icSpec, k1, n);

            // symmetrical components: a = 1 @ +120 deg
            double angle120 = 2.0 * Math.PI / 3.0;
            double aRe = Math.Cos(angle120), aIm = Math.Sin(angle120);
            double sRe = pa.Re + (aRe * pb.Re - aIm * pb.Im)
                + (aRe * aRe - aIm * aIm) * pc.Re - (2 * aRe * aIm) * pc.Im;
            double sIm = pa.Im + (aRe * pb.Im + aIm * pb.Re)
                + (aRe * aRe - aIm * aIm) * pc.Im + (2 * aRe * aIm) * pc.Re;
            metrics.I1Rms = Math.Sqrt(sRe * sRe + sIm * sIm) / 3.0 / Math.Sqrt(2.0);

            double s2Re = pa.Re + (aRe * aRe - aIm * aIm) * pb.Re - (2 * aRe * aIm) * pb.Im
                + (aRe * pc.Re - aIm * pc.Im);
            double s2Im = pa.Im + (aRe * aRe - aIm * aIm) * pb.Im + (2 * aRe * aIm) * pb.Re
                + (aRe * pc.Im + aIm * pc.Re);
            metrics.I2Rms = Math.Sqrt(s2Re * s2Re + s2Im * s2Im) / 3.0 / Math.Sqrt(2.0);

            double s0Re = pa.Re + pb.Re + pc.Re;
            double s0Im = pa.Im + pb.Im + pc.Im;
            metrics.I0Rms = Math.Sqrt(s0Re * s0Re + s0Im * s0Im) / 3.0 / Math.Sqrt(2.0);

            metrics.UnbalancePercent = metrics.I1Rms > PhasorFloor
                ? 100.0 * metrics.I2Rms / metrics.I1Rms
                : double.NaN;   // no positive sequence — no verdict (honest)

            // ---- sequence order ----------------------------------------------
            // Identical zero-sequence currents do not establish either phase
            // order. Require a nontrivial dominant positive/negative sequence;
            // a near tie is deliberately unknown, not a guessed order.
            double strongest = Math.Max(metrics.I1Rms, metrics.I2Rms);
            double difference = Math.Abs(metrics.I1Rms - metrics.I2Rms);
            if (strongest > PhasorFloor && difference > Math.Max(PhasorFloor, strongest * 1e-6))
                metrics.SequenceOrder = metrics.I1Rms > metrics.I2Rms ? "ABC" : "ACB";

            // ---- Clarke-Park (amplitude-invariant Clarke, d along Va) ---------
            double phiV = Math.Atan2(vSpec.Im[k1], vSpec.Re[k1]);
            // Divide first: 2*pi*f0 can overflow for a finite sample rate.
            double omegaPerSample = 2.0 * Math.PI * (f0 / sampleRateHz);
            double idSum = 0.0, iqSum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double alpha = (2.0 * ia[i] - ib[i] - ic[i]) / 3.0;
                double beta = (ib[i] - ic[i]) / Math.Sqrt(3.0);
                double psi = omegaPerSample * i + phiV;
                double c = Math.Cos(psi), s = Math.Sin(psi);
                idSum += alpha * c + beta * s;
                iqSum += -alpha * s + beta * c;
            }
            metrics.IdRms = idSum / n / Math.Sqrt(2.0);
            metrics.IqRms = iqSum / n / Math.Sqrt(2.0);
            if (!IsFinite(metrics.I1Rms) || !IsFinite(metrics.I2Rms) || !IsFinite(metrics.I0Rms)
                || !IsFinite(metrics.IdRms) || !IsFinite(metrics.IqRms)
                || (!double.IsNaN(metrics.UnbalancePercent) && !IsFinite(metrics.UnbalancePercent)))
                throw new ArgumentException("Three-phase derived values are outside the finite numeric range.");
            return metrics;
        }

        private static void ValidateTotals(PolyPhaseMetrics metrics)
        {
            if (!IsFinite(metrics.TotalActiveW) || !IsFinite(metrics.TotalApparentVa)
                || !IsFinite(metrics.TotalNonActiveVar) || !IsFinite(metrics.TotalPowerFactor))
                throw new ArgumentException("Three-phase totals are outside the finite numeric range.");
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsEmpty(double[] x)
        {
            return x == null || x.Length == 0;
        }

        /// <summary>The peak phasor (Re, Im) at one bin of a spectrum
        /// (2/N x the raw bin — the amplitude-and-phase form).</summary>
        private static Phasor PhasorAt(SpectrumResult spectrum, int k, int n)
        {
            return new Phasor
            {
                Re = 2.0 * spectrum.Re[k] / n,
                Im = 2.0 * spectrum.Im[k] / n
            };
        }

        private struct Phasor
        {
            public double Re;
            public double Im;
        }
    }
}
