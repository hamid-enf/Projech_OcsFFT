// =====================================================================
// ENF OcsFFT — Core / Signals / BpskLink.cs
// ---------------------------------------------------------------------------
// R654 (MS-05): the three things a BPSK readout needs before its BER
// means anything — a RECOVERED SYMBOL CLOCK, a RESOLVED 180° PHASE
// AMBIGUITY, and a BER counted against a REFERENCE VECTOR.
//
// ModulationMath already counts EVM/MER/BER, and its own honest-limits
// block says what it cannot do: "no equalization, no carrier/clock
// recovery, no coding — feed a BASEBAND symbol stream (one I/Q pair per
// symbol)". That limit is the whole of MS-05: a symbol stream that has
// already been sliced at the right instants, with the right polarity, is
// a stream whose hard problems were solved by whoever made the fixture.
// On a real capture nobody hands you that.
//
// The two failures this engine exists to prevent:
//
//   * SLICING AT THE WRONG INSTANT. A sampling phase error of a quarter
//     symbol does not add a little noise — it collapses the eye. The
//     Gardner detector recovers the instant from the data itself (no
//     training sequence, no pilot) and reports the offset it settled on,
//     so a reader can see WHERE it sliced instead of trusting that it
//     did.
//
//   * THE 180° AMBIGUITY. A BPSK demodulator cannot tell d from NOT d:
//     a carrier phase of 0 and of π produce the same magnitude, and the
//     Costas loop that tracks the carrier locks to either with equal
//     probability. A BER measured without resolving it is either ~0 or
//     ~1 depending on the coin flip at lock — a number that LOOKS like a
//     measurement and reports the coin. Two honest cures, both here:
//     DIFFERENTIAL decoding (immune by construction, at a declared cost
//     in BER) and REFERENCE-AIDED resolution (free, but it needs the
//     vector you are comparing against anyway).
//
// DECLARED LIMITS (the house rule: a limit named is not a defect):
//   * real baseband in — the carrier is somebody else's job (the Costas
//     path), this engine starts after the mixer;
//   * rectangular-pulse matched filter (integrate-and-dump), because
//     that is the shape the MSO's own square sources produce;
//   * the timing loop is first-order: it tracks a static offset and a
//     small frequency error, not a drifting clock;
//   * BER is REFERENCE-AIDED ONLY, exactly as ModulationMath decided —
//     without a reference it is NaN, never a guess.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>What the link recovered, and how sure it is of it.</summary>
    public sealed class BpskLinkResult
    {
        /// <summary>The matched-filter output at the recovered instants —
        /// the soft decisions, before slicing.</summary>
        public double[] SoftSymbols;

        /// <summary>The recovered bits after the ambiguity was resolved.
        /// </summary>
        public int[] Bits;

        /// <summary>The fractional sample index the loop settled on
        /// inside a symbol — the answer to "where did you slice?".</summary>
        public double TimingOffsetSamples;

        /// <summary>The loop's mean |error| over the last tenth of the
        /// record, normalized — a LOOP DIAGNOSTIC, published because it
        /// is cheap, and explicitly NOT the lock detector. Measured, it
        /// tracks the noise far more than it tracks the timing: a
        /// perfectly locked loop at 0 dB Eb/N0 reads 0.56, which is
        /// WORSE than a loop running at the wrong symbol rate in a
        /// clean record (0.52). A statistic that cannot separate the
        /// two cases must not be asked to.</summary>
        public double TimingResidual = double.NaN;

        /// <summary>True when the eye is open enough that the BER
        /// printed beside it means something. False does not mean the
        /// bits are wrong — it means the engine refuses to claim they
        /// are right, which it also does when the clock is fine and the
        /// noise is simply too high. That is the correct behaviour for
        /// a confidence flag: it answers "should you trust the number",
        /// not "is the loop in lock".</summary>
        public bool TimingLocked;

        /// <summary>The eye's opening: mean |soft| over rms of the
        /// distance to the decision. A direct read of margin.</summary>
        public double EyeQ = double.NaN;

        /// <summary>True when the recovered stream had to be inverted to
        /// match the reference — the 180° ambiguity, caught and named.
        /// </summary>
        public bool PhaseInverted;

        /// <summary>"differential", "reference" or "unresolved".</summary>
        public string AmbiguityMethod = "unresolved";

        /// <summary>Where the reference vector aligned, in symbols.</summary>
        public int ReferenceOffsetSymbols;

        public int BitErrors;
        public long BitsCompared;

        /// <summary>NaN without a reference vector — never a blind
        /// guess (ModulationMath's own law).</summary>
        public double Ber = double.NaN;

        public string Reason = "";
    }

    /// <summary>Symbol-clock recovery, phase-ambiguity resolution and
    /// reference-aided BER for real baseband BPSK.</summary>
    public static class BpskLink
    {
        /// <summary>Gardner loop gain. Small enough that noise does not
        /// steer the clock, large enough to pull in half a symbol over a
        /// few dozen symbols.</summary>
        public const double LoopGain = 0.02;

        /// <summary>Eye opening at or above this counts as trustworthy.
        /// Calibrated against measured negative controls rather than
        /// taste: in a clean record (15 dB) the correct symbol rate
        /// opens the eye to 7.1, a rate wrong by 1 % closes it to 2.3,
        /// a rate wrong by 5 % to 2.2, and noise with no signal in it
        /// at all reads 1.3. Three sits in the gap.</summary>
        public const double EyeLockThreshold = 3.0;

        /// <summary>How far the reference vector may be slid to find its
        /// alignment, in symbols.</summary>
        public const int MaxAlignmentSymbols = 64;

        // THE ENCODER IS DELIBERATELY ABSENT. The first draft of this
        // file carried DifferentialEncode (s[k] = s[k-1] XOR d[k]) beside
        // the decoder, and the repository's own dead-code census refused
        // it: this is an INSTRUMENT, it receives. Building the encoded
        // test vector is the test's job, and the mirror does exactly that
        // in Python. A helper that exists only so a test can call it is a
        // product surface nobody maintains and everybody trusts.

        /// <summary>Recover a BPSK stream: clock, polarity, bits, BER.
        /// </summary>
        /// <param name="x">Real baseband samples.</param>
        /// <param name="samplesPerSymbol">The nominal symbol period in
        /// samples (>= 2 — below two the clock cannot be recovered from
        /// the data and the engine refuses).</param>
        /// <param name="referenceBits">The known pattern, or null.</param>
        /// <param name="differential">True = decode transitions, immune
        /// to the 180° flip by construction.</param>
        public static BpskLinkResult Recover(double[] x, double samplesPerSymbol,
            int[] referenceBits, bool differential)
        {
            BpskLinkResult r = new BpskLinkResult();
            if (x == null) throw new ArgumentNullException("x");
            if (double.IsNaN(samplesPerSymbol) || double.IsInfinity(samplesPerSymbol)
                || samplesPerSymbol < 2.0)
            {
                throw new ArgumentException("The symbol period must be at least 2 samples.");
            }
            int sps = (int)Math.Round(samplesPerSymbol);
            if (x.Length < 4 * sps)
            {
                r.Reason = "BPSK: the record is shorter than four symbols — nothing recovered.";
                r.SoftSymbols = new double[0];
                r.Bits = new int[0];
                return r;
            }

            // ----------------------------------------------------------
            // 1. Matched filter: integrate-and-dump over one symbol. For
            //    the square pulses the MSO sources produce this IS the
            //    matched filter, and it is what makes the Gardner error
            //    a timing error rather than a noise sample.
            // ----------------------------------------------------------
            double[] y = new double[x.Length];
            double acc = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double v = x[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
                acc += v;
                if (i >= sps) acc -= Finite(x[i - sps]);
                y[i] = acc / sps;
            }

            // ----------------------------------------------------------
            // 2. Gardner timing recovery. Two samples per symbol are all
            //    it needs: the error is the MID-point sample times the
            //    difference of the two neighbouring on-time samples, which
            //    is zero when the on-time samples sit on the eye's centre
            //    — and crucially, it does not need to know the data.
            // ----------------------------------------------------------
            double power = 0;
            for (int i = 0; i < y.Length; i++) power += y[i] * y[i];
            power = power / y.Length;
            if (power <= 0)
            {
                r.Reason = "BPSK: the record has no power — nothing recovered.";
                r.SoftSymbols = new double[0];
                r.Bits = new int[0];
                return r;
            }

            double pos = samplesPerSymbol;      // the first on-time instant
            double prevOn = 0;
            bool hasPrev = false;
            int capacity = (int)(x.Length / samplesPerSymbol) + 2;
            double[] soft = new double[capacity];
            int count = 0;
            double residualAcc = 0;
            int residualCount = 0;
            int residualFrom = (int)(capacity * 0.9);
            while (pos < x.Length - 1 && count < capacity)
            {
                double on = Interpolate(y, pos);
                double mid = Interpolate(y, pos - samplesPerSymbol / 2.0);
                double err = 0;
                if (hasPrev)
                {
                    err = mid * (on - prevOn) / power;
                    // A runaway correction is a loop that lost the signal,
                    // not a loop that found a big error.
                    if (err > 1.0) err = 1.0;
                    if (err < -1.0) err = -1.0;
                    if (count >= residualFrom)
                    {
                        residualAcc += Math.Abs(err);
                        residualCount++;
                    }
                }
                soft[count++] = on;
                prevOn = on;
                hasPrev = true;
                pos += samplesPerSymbol - LoopGain * err * samplesPerSymbol;
            }
            double[] trimmed = new double[count];
            Array.Copy(soft, trimmed, count);
            r.SoftSymbols = trimmed;
            r.TimingOffsetSamples = count > 0 ? Mod(pos - count * samplesPerSymbol, samplesPerSymbol) : 0;
            r.TimingResidual = residualCount > 0 ? residualAcc / residualCount : double.NaN;

            // The eye: how far the soft decisions sit from the slicer,
            // against how much they scatter. This is the number that
            // explains a BER instead of merely reporting one.
            double meanAbs = 0;
            for (int k = 0; k < count; k++) meanAbs += Math.Abs(trimmed[k]);
            meanAbs = count > 0 ? meanAbs / count : 0;
            double scatter = 0;
            for (int k = 0; k < count; k++)
            {
                double d = Math.Abs(trimmed[k]) - meanAbs;
                scatter += d * d;
            }
            scatter = count > 1 ? Math.Sqrt(scatter / (count - 1)) : 0;
            r.EyeQ = scatter > 0 ? meanAbs / scatter : double.PositiveInfinity;

            // The confidence flag rides the EYE, not the loop residual.
            // The residual was the obvious candidate and it does not
            // work — see the note on TimingResidual above, which is a
            // measurement, not an opinion. The eye does work, because a
            // clock sliced at the wrong instant collapses the opening
            // whatever the loop thinks it is doing.
            r.TimingLocked = !double.IsNaN(r.EyeQ) && r.EyeQ >= EyeLockThreshold;

            // ----------------------------------------------------------
            // 3. Slice, then resolve the ambiguity.
            // ----------------------------------------------------------
            int[] hard = new int[count];
            for (int k = 0; k < count; k++) hard[k] = trimmed[k] >= 0 ? 1 : 0;

            int[] bits;
            if (differential)
            {
                // Transitions, not levels: inverting every symbol leaves
                // every transition unchanged, so the flip cannot be seen
                // and does not have to be resolved.
                bits = new int[count];
                for (int k = 1; k < count; k++) bits[k] = hard[k] != hard[k - 1] ? 1 : 0;
                if (count > 0) bits[0] = hard[0];
                r.AmbiguityMethod = "differential";
            }
            else
            {
                bits = hard;
                r.AmbiguityMethod = referenceBits != null && referenceBits.Length > 0
                    ? "reference" : "unresolved";
            }
            r.Bits = bits;

            if (referenceBits == null || referenceBits.Length == 0)
            {
                r.Reason = "BPSK: " + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " symbols recovered, clock "
                    + (r.TimingLocked ? "locked" : "NOT locked")
                    + "; no reference vector, so BER is not a number (it is not zero either).";
                return r;
            }

            // Align the reference and — when the decoding is not already
            // immune — try the inverted stream too. Fewer errors wins;
            // the inversion is REPORTED, not hidden, because a link that
            // silently inverts is a link that will invert again.
            int bestErr = int.MaxValue;
            int bestOffset = 0;
            bool bestInverted = false;
            int maxLag = Math.Min(MaxAlignmentSymbols, Math.Max(0, bits.Length - 1));
            int span = Math.Min(bits.Length, referenceBits.Length);
            if (span <= 0)
            {
                r.Reason = "BPSK: nothing to compare.";
                return r;
            }
            for (int off = 0; off <= maxLag; off++)
            {
                int n = Math.Min(bits.Length - off, referenceBits.Length);
                if (n <= 0) break;
                int errStraight = 0, errFlipped = 0;
                for (int k = 0; k < n; k++)
                {
                    int got = bits[off + k] != 0 ? 1 : 0;
                    int want = referenceBits[k] != 0 ? 1 : 0;
                    if (got != want) errStraight++; else errFlipped++;
                }
                if (errStraight < bestErr)
                {
                    bestErr = errStraight; bestOffset = off; bestInverted = false;
                }
                if (!differential && errFlipped < bestErr)
                {
                    bestErr = errFlipped; bestOffset = off; bestInverted = true;
                }
            }
            int compared = Math.Min(bits.Length - bestOffset, referenceBits.Length);
            r.ReferenceOffsetSymbols = bestOffset;
            r.PhaseInverted = bestInverted;
            r.BitErrors = bestErr;
            r.BitsCompared = compared;
            r.Ber = compared > 0 ? (double)bestErr / compared : double.NaN;
            if (bestInverted)
            {
                int[] fixedBits = new int[bits.Length];
                for (int k = 0; k < bits.Length; k++) fixedBits[k] = bits[k] != 0 ? 0 : 1;
                r.Bits = fixedBits;
            }
            r.Reason = "BPSK: " + compared.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " bits compared, " + bestErr.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " errors, BER "
                + r.Ber.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)
                + "; clock " + (r.TimingLocked ? "locked" : "NOT locked")
                + "; ambiguity " + r.AmbiguityMethod
                + (bestInverted ? " (the stream was inverted — the 180° flip, caught)" : "")
                + ".";
            return r;
        }

        private static double Finite(double v)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? 0 : v;
        }

        private static double Interpolate(double[] y, double at)
        {
            if (at <= 0) return y[0];
            if (at >= y.Length - 1) return y[y.Length - 1];
            int i = (int)at;
            double f = at - i;
            return y[i] * (1 - f) + y[i + 1] * f;
        }

        private static double Mod(double a, double m)
        {
            if (m <= 0) return 0;
            double v = a - m * Math.Floor(a / m);
            return v;
        }
    }
}
