// =====================================================================
// ENF OcsFFT — Core / Signals / ModulationMath.cs
// ---------------------------------------------------------------------
// R200 (the scan's B9): DIGITAL MODULATION ANALYSIS — the EVM / MER /
// BER family and the CCDF power curve over a baseband I/Q symbol
// stream. The scan's finding: MATLAB's comm toolbox (EVM/MER/BER/CCDF/
// constellation), Signal Hound Spike (analog+digital demod, EVM),
// Aaronia's auto-classification. This engine is the software-computable
// core of that domain; the reference-aided parts are scoped honestly.
//
// THE CONSTRUCTIONS (the twin is mirror_r200.py — 17/17 pins green
// before this file existed):
//   * the ideal constellation is the SQUARE M-QAM grid (M = 4, 16, 64),
//     per-axis levels ±1, ±3, .. ±(L-1) with L = sqrt(M), normalized
//     to UNIT AVERAGE POWER (divide by sqrt(2*(L^2-1)/3)) — so the
//     QPSK points are (±sqrt(0.5), ±sqrt(0.5)) and 16-QAM's are the
//     ±1/±3 grid over sqrt(10);
//   * Gray labels: per-axis g(i) = i ^ (i>>1), label = gx*L + gy;
//   * the decision is the NEAREST ideal point (per-axis nearest level
//     — for a square grid identical to Euclidean nearest);
//   * EVM rides the unit-power reference: rms(error) / 1.0, in percent
//     (100x) and dB (20*log10) — the reference is the constellation's
//     own average power, the standard convention;
//   * MER = 10*log10(mean|ref|^2 / mean|e|^2) -- the MEASURED reference
//     power of the decided points, NOT the received power (R666/SL-15:
//     received = reference + error, so a received-power ratio is
//     optimistic by 10log10(1+EVM^2)). EVM and MER are two readings of
//     one ratio, so MER(dB) == -20log10(EVM) exactly;
//   * BER is REFERENCE-AIDED ONLY: the caller supplies the known
//     pattern's labels and the engine counts Gray-label Hamming
//     distance over N*k bits. Without a reference BER is NaN — never
//     a blind guess (an honest absence);
//   * the CCDF is the instantaneous-power tail: p = I^2+Q^2, x in dB
//     above the mean, CCDF(x) = P(10*log10(p/pbar) > x).
//
// HONEST LIMITS:
//   * no equalization, no carrier/clock recovery, no coding — feed a
//     BASEBAND symbol stream (one I/Q pair per symbol);
//   * M = 4/16/64 only (the square grids; PSK/APSK are later epochs);
//   * an exactly-zero error stream reads EVM -inf dB / MER +inf dB
//     (honest infinities, never clamps).
//
// Refusals (ArgumentException, the messages exact — mirror-pinned):
//   "The modulation order must be 4, 16 or 64."
//   "The I and Q arrays must have equal length."
//   "The symbol stream is empty."
//   "The symbol values must be finite."
//   "The reference labels must have the same length as the symbol stream."
//   "The reference label 5 is out of range for the order 4."
//   "The symbol stream has no power - the CCDF needs a non-zero mean."
// =====================================================================

using System;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The modulation-quality readout over one symbol stream.
    /// </summary>
    public sealed class ModulationResult
    {
        /// <summary>The decided (nearest-ideal) grid index per symbol.
        /// </summary>
        public int[] DecidedIndices;
        /// <summary>The rms error-vector magnitude relative to the
        /// unit-power reference (EVM as a fraction).</summary>
        public double EvmRms;
        /// <summary>EVM in percent (100x).</summary>
        public double EvmPercent;
        /// <summary>EVM in dB (20*log10); -inf when the error is
        /// exactly zero.</summary>
        public double EvmDb;
        /// <summary>MER in dB; +inf when the error is exactly zero.
        /// </summary>
        public double MerDb;
        /// <summary>R666 (SL-15): the mean power of the ideal points the
        /// decisions actually landed on -- the denominator of BOTH EvmRms
        /// and MerDb. 1.0 for PSK by construction; anything else for a
        /// multi-ring or multi-level constellation whose symbols are not
        /// uniformly distributed.</summary>
        public double ReferencePowerMean;
        /// <summary>The mean power of the RECEIVED symbols. The old MER
        /// used this as its denominator, which made MER optimistic by
        /// 10log10(1 + EVM^2) and inconsistent with the EVM beside it.</summary>
        public double ReceivedPowerMean;
        /// <summary>Gray-label bit errors vs the reference (0 without a
        /// reference).</summary>
        public int BitErrors;
        /// <summary>Total bits (N*k; 0 without symbols).</summary>
        public long BitsTotal;
        /// <summary>The bit-error rate; NaN without a reference (never
        /// a blind guess).</summary>
        public double Ber;
    }

    /// <summary>The square-QAM modulation-quality engine: ideal
    /// constellations, nearest-point decisions, EVM/MER, reference-aided
    /// BER, and the CCDF power tail.</summary>
    public static class ModulationMath
    {
        /// <summary>The I coordinates of the ideal constellation (grid
        /// order: gx*L + gy), unit average power.</summary>
        public static double[] IdealI(int order)
        {
            double[] ptsI;
            double[] ptsQ;
            int[] labels;
            double[] levels;
            IdealPoints(order, out ptsI, out ptsQ, out labels, out levels);
            return ptsI;
        }

        /// <summary>The Q coordinates, aligned with IdealI.</summary>
        public static double[] IdealQ(int order)
        {
            double[] ptsI;
            double[] ptsQ;
            int[] labels;
            double[] levels;
            IdealPoints(order, out ptsI, out ptsQ, out labels, out levels);
            return ptsQ;
        }

        /// <summary>The Gray label per grid index (label = gray(gx)*L +
        /// gray(gy)).</summary>
        public static int[] IdealLabels(int order)
        {
            double[] ptsI;
            double[] ptsQ;
            int[] labels;
            double[] levels;
            IdealPoints(order, out ptsI, out ptsQ, out labels, out levels);
            return labels;
        }

        /// <summary>Analyze a baseband I/Q symbol stream: per-symbol
        /// nearest-ideal decisions, EVM (rms, %, dB), MER (dB), and —
        /// when the reference labels of a KNOWN pattern are supplied —
        /// the bit errors and BER. Without a reference BER is NaN.
        /// </summary>
        public static ModulationResult Analyze(double[] i, double[] q,
            int order, int[] referenceLabels)
        {
            if (order != 4 && order != 16 && order != 64)
            {
                throw new ArgumentException(
                    "The modulation order must be 4, 16 or 64.");
            }
            if (i == null || q == null || i.Length != q.Length)
            {
                throw new ArgumentException(
                    "The I and Q arrays must have equal length.");
            }
            int n = i.Length;
            if (n == 0)
            {
                throw new ArgumentException(
                    "The symbol stream is empty.");
            }
            for (int s = 0; s < n; s++)
            {
                if (double.IsNaN(i[s]) || double.IsInfinity(i[s])
                    || double.IsNaN(q[s]) || double.IsInfinity(q[s]))
                {
                    throw new ArgumentException(
                        "The symbol values must be finite.");
                }
            }
            if (referenceLabels != null)
            {
                if (referenceLabels.Length != n)
                {
                    throw new ArgumentException(
                        "The reference labels must have the same length "
                        + "as the symbol stream.");
                }
                for (int s = 0; s < n; s++)
                {
                    if (referenceLabels[s] < 0 || referenceLabels[s] >= order)
                    {
                        throw new ArgumentException("The reference label "
                            + referenceLabels[s].ToString(
                                CultureInfo.InvariantCulture)
                            + " is out of range for the order "
                            + order.ToString(CultureInfo.InvariantCulture)
                            + ".");
                    }
                }
            }

            double[] ptsI;
            double[] ptsQ;
            int[] labels;
            double[] levels;
            IdealPoints(order, out ptsI, out ptsQ, out labels, out levels);
            int levelCount = levels.Length;
            int k = BitCount(order);
            // Gray labels are bit words, not indices into the constellation
            // geometry. In 16/64-QAM those differ; using the label as an
            // index corrupts reference-aided EVM even for ideal symbols.
            var pointForLabel = new int[order];
            for (int p = 0; p < order; p++) pointForLabel[labels[p]] = p;

            var result = new ModulationResult
            {
                DecidedIndices = new int[n]
            };
            double sumR2 = 0.0;
            double sumE2 = 0.0;
            double sumRef2 = 0.0;
            for (int s = 0; s < n; s++)
            {
                // per-axis nearest level (ties to the lower level — the
                // mirror's strict-< scan, bit-identical)
                int gx = NearestLevel(levels, i[s]);
                int gy = NearestLevel(levels, q[s]);
                int idx = gx * levelCount + gy;
                result.DecidedIndices[s] = idx;
                int refIdx = referenceLabels != null ? pointForLabel[referenceLabels[s]] : idx;
                double ex = i[s] - ptsI[refIdx];
                double eq = q[s] - ptsQ[refIdx];
                sumE2 += ex * ex + eq * eq;
                sumR2 += i[s] * i[s] + q[s] * q[s];
                // R666 (SL-15): the measured reference power (reference-aided when labels are supplied).
                sumRef2 += ptsI[refIdx] * ptsI[refIdx] + ptsQ[refIdx] * ptsQ[refIdx];
            }

            // R666 (SL-15): EVM AND MER NOW NAME THE SAME REFERENCE, AND
            // IT IS THE MEASURED ONE.
            //
            // The old pair used two different denominators and printed
            // them side by side as if they agreed:
            //
            //   evm = sqrt(sumE2 / n)        <- the reference is ASSUMED 1.0
            //   MER = 10log10((sumR2/n) / (sumE2/n))  <- the RECEIVED power
            //
            // Neither is the standard ratio. EVM_rms is defined as the rms
            // error vector over the rms REFERENCE vector, and MER as the
            // reference power over the error power -- the same two
            // quantities, so MER(dB) must be exactly -20log10(EVM). They
            // were not, and the gap was not a rounding difference:
            //
            //   * sumR2 is the RECEIVED power = reference + error (plus a
            //     cross term that averages away), so the old MER carried a
            //     built-in optimism of 10log10(1 + EVM^2) -- +0.04 dB at
            //     10 % EVM, +0.97 dB at 50 %.
            //   * "the reference is 1.0" is true only when every decided
            //     point has unit magnitude. That is PSK. It is NOT APSK
            //     (rings at 1 and gamma, rescaled to unit AVERAGE power)
            //     and NOT QAM (corners and inner points differ by design).
            //     For those the constant 1.0 is the constellation's
            //     average over ALL points, which equals the measured
            //     reference power only if the symbols were uniformly
            //     distributed over the whole constellation. A stream that
            //     sits mostly on the inner ring of a 16-APSK has a true
            //     reference power well below 1, and its EVM was reported
            //     proportionally TOO SMALL.
            //
            // Both now divide by sumRef2, the power of the ideal points
            // actually decided. For PSK this is identically n and every
            // shipped PSK number is bit-identical; only the constellations
            // that never had a unit reference move, which is the bug.
            double evm = sumRef2 > 0.0 ? Math.Sqrt(sumE2 / sumRef2) : double.NaN;
            result.EvmRms = evm;
            result.EvmPercent = 100.0 * evm;
            result.EvmDb = evm > 0.0 ? 20.0 * Math.Log10(evm)
                : double.NegativeInfinity;
            result.MerDb = sumE2 > 0.0 && sumRef2 > 0.0
                ? 10.0 * Math.Log10(sumRef2 / sumE2)
                : double.PositiveInfinity;
            result.ReferencePowerMean = sumRef2 / n;
            result.ReceivedPowerMean = sumR2 / n;
            result.BitsTotal = (long)n * k;
            if (referenceLabels != null)
            {
                int errors = 0;
                for (int s = 0; s < n; s++)
                {
                    errors += PopCount(labels[result.DecidedIndices[s]]
                        ^ referenceLabels[s]);
                }
                result.BitErrors = errors;
                result.Ber = errors / (double)result.BitsTotal;
            }
            else
            {
                result.Ber = double.NaN;
            }
            return result;
        }

        /// <summary>The CCDF of the instantaneous power: for every
        /// threshold (dB above the mean power) the fraction of samples
        /// strictly above it.</summary>
        public static double[] Ccdf(double[] i, double[] q,
            double[] thresholdsDb)
        {
            if (i == null || q == null || i.Length != q.Length)
            {
                throw new ArgumentException(
                    "The I and Q arrays must have equal length.");
            }
            // R666 (SL-15): every other argument of this class is checked
            // and this one was not — a null threshold list reached the loop
            // below and died as a NullReferenceException with no message,
            // from inside a measurement. Refuse it by name instead.
            if (thresholdsDb == null)
            {
                throw new ArgumentNullException("thresholdsDb",
                    "A CCDF needs the dB thresholds it is to be evaluated at.");
            }
            int n = i.Length;
            if (n == 0)
            {
                throw new ArgumentException(
                    "The symbol stream is empty.");
            }
            double mean = 0.0;
            for (int s = 0; s < n; s++)
            {
                mean += i[s] * i[s] + q[s] * q[s];
            }
            mean /= n;
            if (!(mean > 0.0))
            {
                throw new ArgumentException(
                    "The symbol stream has no power - the CCDF needs a "
                    + "non-zero mean.");
            }
            var db = new double[n];
            for (int s = 0; s < n; s++)
            {
                db[s] = 10.0 * Math.Log10(
                    (i[s] * i[s] + q[s] * q[s]) / mean);
            }
            var result = new double[thresholdsDb.Length];
            for (int t = 0; t < thresholdsDb.Length; t++)
            {
                int above = 0;
                for (int s = 0; s < n; s++)
                {
                    if (db[s] > thresholdsDb[t]) above++;
                }
                result[t] = above / (double)n;
            }
            return result;
        }

        // ------------------------------------------------------------------
        // the construction
        // ------------------------------------------------------------------
        private static void IdealPoints(int order, out double[] ptsI,
            out int[] labels, out double[] levels)
        {
            double[] ptsQ;
            IdealPoints(order, out ptsI, out ptsQ, out labels, out levels);
        }

        private static void IdealPoints(int order, out double[] ptsI,
            out double[] ptsQ, out int[] labels, out double[] levels)
        {
            int levelCount = LevelCount(order);
            levels = new double[levelCount];
            for (int j = 0; j < levelCount; j++)
            {
                levels[j] = (2 * j - levelCount + 1)
                    / Math.Sqrt(2.0 * (levelCount * levelCount - 1) / 3.0);
            }
            ptsI = new double[order];
            ptsQ = new double[order];
            labels = new int[order];
            int p = 0;
            for (int gx = 0; gx < levelCount; gx++)
            {
                int grayX = gx ^ (gx >> 1);
                for (int gy = 0; gy < levelCount; gy++)
                {
                    int grayY = gy ^ (gy >> 1);
                    ptsI[p] = levels[gx];
                    ptsQ[p] = levels[gy];
                    labels[p] = grayX * levelCount + grayY;
                    p++;
                }
            }
        }

        private static int NearestLevel(double[] levels, double v)
        {
            int best = 0;
            double bestDist = Math.Abs(v - levels[0]);
            for (int j = 1; j < levels.Length; j++)
            {
                double d = Math.Abs(v - levels[j]);
                if (d < bestDist)
                {
                    best = j;
                    bestDist = d;
                }
            }
            return best;
        }

        private static int LevelCount(int order)
        {
            return order == 4 ? 2 : (order == 16 ? 4 : 8);
        }

        private static int BitCount(int order)
        {
            return order == 4 ? 2 : (order == 16 ? 4 : 6);
        }

        private static int PopCount(int v)
        {
            int count = 0;
            while (v != 0)
            {
                count += v & 1;
                v >>= 1;
            }
            return count;
        }

        /// <summary>LX-13.4: Estimate carrier frequency offset (Hz) from complex I/Q symbols.
        /// Use phasePower=1 for unmodulated/CW/BPSK-diff, 2 for BPSK, or 4 for QPSK.</summary>
        public static double CarrierFreqOffsetHz(Complex[] iq, double symbolRateHz, int phasePower = 1)
        {
            if (iq == null || iq.Length < 2)
                throw new ArgumentException("Need at least 2 I/Q symbols for CFO estimation.", "iq");
            if (!(symbolRateHz > 0.0) || double.IsNaN(symbolRateHz) || double.IsInfinity(symbolRateHz))
                throw new ArgumentOutOfRangeException("symbolRateHz");
            if (phasePower < 1) throw new ArgumentOutOfRangeException("phasePower");

            Complex acc = Complex.Zero;
            for (int k = 1; k < iq.Length; k++)
            {
                Complex diff = iq[k] * Complex.Conjugate(iq[k - 1]);
                if (phasePower > 1)
                {
                    Complex p = Complex.One;
                    for (int m = 0; m < phasePower; m++) p *= diff;
                    diff = p;
                }
                acc += diff;
            }
            if (acc.Magnitude < 1e-18) return 0.0;
            double angle = Math.Atan2(acc.Imaginary, acc.Real);
            return angle * symbolRateHz / (2.0 * Math.PI * phasePower);
        }

        /// <summary>LX-13.4: Peak EVM fraction relative to RMS decided reference magnitude.</summary>
        public static double EvmPeak(double[] i, double[] q, int order)
        {
            ModulationResult res = Analyze(i, q, order, null);
            double[] gridI = IdealI(order);
            double[] gridQ = IdealQ(order);
            double maxErr = 0.0;
            for (int k = 0; k < i.Length; k++)
            {
                int idx = res.DecidedIndices[k];
                double di = i[k] - gridI[idx];
                double dq = q[k] - gridQ[idx];
                double mag = Math.Sqrt(di * di + dq * dq);
                if (mag > maxErr) maxErr = mag;
            }
            double denom = res.ReferencePowerMean > 0.0 ? Math.Sqrt(res.ReferencePowerMean) : 1.0;
            return maxErr / denom;
        }
    }
}
