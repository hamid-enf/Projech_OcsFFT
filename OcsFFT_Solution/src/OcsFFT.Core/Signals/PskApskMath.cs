using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The B9 continuation (R205): the PSK and APSK modulation
    /// families beside the R200 square-QAM engine — the same quality
    /// contract (unit average power, EVM rms referenced to 1.0, MER
    /// against the RECEIVED power, Gray-label reference-aided BER,
    /// nearest-point decisions with ties to the lowest index — the
    /// strict-&lt; scan; an exact float tie is not constructible on the
    /// trig-generated circle, the rule is pinned where coordinates are
    /// exact, in the QAM engine's own mirror).
    ///
    /// M-PSK (orders 2, 4, 8, 16, 32): the points on the unit circle
    /// at theta_m = 2*pi*m/M; labels = the binary-reflected Gray of m —
    /// a FULL cyclic Gray (adjacent and wraparound differ exactly one
    /// bit, because gray(2^k − 1) = 2^(k−1)).
    ///
    /// APSK (16 and 32 only — an honest refusal otherwise), the
    /// DVB-S2-style geometry with per-ring Gray labels, normalized to
    /// unit average power (the common scaling keeps the ring RATIO
    /// exactly gamma):
    ///   16-APSK: 4 @ r = 1 (45° + 90k) + 12 @ gamma (0° + 30k)
    ///   32-APSK: 4 @ 1 (45° + 90k) + 12 @ gamma1 (15° + 30k)
    ///            + 16 @ gamma2 (11.25° + 22.5k)
    /// Labels: the 4-rings carry {0,1,3,2} (cyclic Gray), the 16-ring
    /// 16 + gray (cyclic Gray), the 12-rings the twelve remaining
    /// 4-bit values in Gray-run order — adjacent-in-ring differ one
    /// bit with EXACTLY ONE seam (a 12-cycle is impossible in the
    /// 4-bit hypercube; the DVB bit table is a stated later epoch).
    /// HONEST SCOPE: baseband I/Q per symbol — no equalizer, no
    /// carrier/clock recovery, no coding.</summary>
    public static class PskApskMath
    {
        private static readonly int[] Ring4 = new int[4] { 0, 1, 3, 2 };
        private static readonly int[] Ring12 = new int[12]
        {
            6, 7, 5, 4, 12, 13, 15, 14, 10, 11, 9, 8
        };
        private static readonly int[] Ring16 = BuildRing16();

        private static int[] BuildRing16()
        {
            var labels = new int[16];
            for (int p = 0; p < 16; p++)
            {
                labels[p] = 16 + Gray(p);
            }
            return labels;
        }

        private static int Gray(int p)
        {
            return p ^ (p >> 1);
        }

        private static int PopCount(int v)
        {
            int c = 0;
            while (v != 0)
            {
                v &= v - 1;
                c++;
            }
            return c;
        }

        private static int BitCount(int order)
        {
            int k = 0;
            while ((1 << k) < order)
            {
                k++;
            }
            return k;
        }

        /// <summary>The ideal M-PSK constellation: the unit circle at
        /// theta_m = 2*pi*m/M, Gray labels.</summary>
        public static void IdealPsk(int order, out double[] ptsI,
            out double[] ptsQ, out int[] labels)
        {
            if (order != 2 && order != 4 && order != 8 && order != 16
                && order != 32)
            {
                throw new ArgumentException(
                    "The PSK order must be a power of two between 2 and 32.");
            }
            ptsI = new double[order];
            ptsQ = new double[order];
            labels = new int[order];
            for (int m = 0; m < order; m++)
            {
                double theta = 2.0 * Math.PI * m / order;
                ptsI[m] = Math.Cos(theta);
                ptsQ[m] = Math.Sin(theta);
                labels[m] = Gray(m);
            }
        }

        /// <summary>The ideal APSK constellation (16: 4+12; 32:
        /// 4+12+16), normalized to unit average power.</summary>
        public static void IdealApsk(int order, double[] gammas,
            out double[] ptsI, out double[] ptsQ, out int[] labels)
        {
            if (order != 16 && order != 32)
            {
                throw new ArgumentException(
                    "The APSK order must be 16 or 32.");
            }
            int need = order == 16 ? 1 : 2;
            if (gammas == null || gammas.Length != need)
            {
                throw new ArgumentException(
                    "The 16-APSK needs one ring ratio; the 32-APSK needs "
                    + "two.");
            }
            for (int g = 0; g < gammas.Length; g++)
            {
                if (!(gammas[g] > 1.0))
                {
                    throw new ArgumentException(
                        "The APSK ring radii ratios must be greater than 1.");
                }
            }
            // (count, radius, startAngle, angleStep, ringLabels)
            int ringCount = order == 16 ? 2 : 3;
            var counts = new int[ringCount];
            var radii = new double[ringCount];
            var starts = new double[ringCount];
            var steps = new double[ringCount];
            var ringLabels = new int[ringCount][];
            counts[0] = 4;
            radii[0] = 1.0;
            starts[0] = Math.PI / 4.0;
            steps[0] = Math.PI / 2.0;
            ringLabels[0] = Ring4;
            counts[1] = 12;
            radii[1] = gammas[0];
            starts[1] = order == 16 ? 0.0 : Math.PI / 12.0;
            steps[1] = Math.PI / 6.0;
            ringLabels[1] = Ring12;
            if (order == 32)
            {
                counts[2] = 16;
                radii[2] = gammas[1];
                starts[2] = Math.PI / 16.0;
                steps[2] = Math.PI / 8.0;
                ringLabels[2] = Ring16;
            }
            double total = 0.0;
            for (int r = 0; r < ringCount; r++)
            {
                total += counts[r] * radii[r] * radii[r];
            }
            double scale = 1.0 / Math.Sqrt(total / order);

            ptsI = new double[order];
            ptsQ = new double[order];
            labels = new int[order];
            int idx = 0;
            for (int r = 0; r < ringCount; r++)
            {
                for (int p = 0; p < counts[r]; p++)
                {
                    double ang = starts[r] + steps[r] * p;
                    ptsI[idx] = scale * radii[r] * Math.Cos(ang);
                    ptsQ[idx] = scale * radii[r] * Math.Sin(ang);
                    labels[idx] = ringLabels[r][p];
                    idx++;
                }
            }
        }

        /// <summary>Analyze a baseband I/Q symbol stream against the
        /// ideal M-PSK constellation: per-symbol nearest-point
        /// decisions (ties to the lowest index), EVM (rms, %, dB), MER
        /// (dB) and — when the reference labels of a KNOWN pattern are
        /// supplied — the bit errors and BER. Without a reference BER
        /// is NaN.</summary>
        public static ModulationResult AnalyzePsk(double[] i, double[] q,
            int order, int[] referenceLabels)
        {
            double[] ptsI;
            double[] ptsQ;
            int[] labels;
            IdealPsk(order, out ptsI, out ptsQ, out labels);
            return AnalyzePoints(i, q, ptsI, ptsQ, labels, order,
                referenceLabels);
        }

        /// <summary>Analyze a baseband I/Q symbol stream against the
        /// ideal APSK constellation (16: gammas = [g]; 32: gammas =
        /// [g1, g2]) — the same contract as AnalyzePsk.</summary>
        public static ModulationResult AnalyzeApsk(double[] i, double[] q,
            int order, double[] gammas, int[] referenceLabels)
        {
            double[] ptsI;
            double[] ptsQ;
            int[] labels;
            IdealApsk(order, gammas, out ptsI, out ptsQ, out labels);
            return AnalyzePoints(i, q, ptsI, ptsQ, labels, order,
                referenceLabels);
        }

        private static ModulationResult AnalyzePoints(double[] i,
            double[] q, double[] ptsI, double[] ptsQ, int[] labels,
            int order, int[] referenceLabels)
        {
            if (i == null || q == null || i.Length != q.Length)
            {
                throw new ArgumentException(
                    "The I and Q arrays must have equal length.");
            }
            int n = i.Length;
            if (n == 0)
            {
                throw new ArgumentException("The symbol stream is empty.");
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
                    if (referenceLabels[s] < 0
                        || referenceLabels[s] >= order)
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
            int k = BitCount(order);

            var result = new ModulationResult
            {
                DecidedIndices = new int[n]
            };
            double sumR2 = 0.0;
            double sumE2 = 0.0;
            double sumRef2 = 0.0;
            for (int s = 0; s < n; s++)
            {
                int best = 0;
                double bestD = double.PositiveInfinity;
                for (int m = 0; m < order; m++)
                {
                    double dx = i[s] - ptsI[m];
                    double dq = q[s] - ptsQ[m];
                    double d = dx * dx + dq * dq;
                    if (d < bestD)
                    {
                        bestD = d;
                        best = m;
                    }
                }
                result.DecidedIndices[s] = best;
                int refM = best;
                if (referenceLabels != null)
                {
                    int wantLbl = referenceLabels[s];
                    for (int m = 0; m < order; m++)
                    {
                        if (labels[m] == wantLbl) { refM = m; break; }
                    }
                }
                double ex = i[s] - ptsI[refM];
                double eq = q[s] - ptsQ[refM];
                sumE2 += ex * ex + eq * eq;
                sumR2 += i[s] * i[s] + q[s] * q[s];
                // R666 (SL-15): the reference power of the true (when supplied) or decided point
                // -- the only denominator both EVM and MER may use.
                sumRef2 += ptsI[refM] * ptsI[refM] + ptsQ[refM] * ptsQ[refM];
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
    }
}
