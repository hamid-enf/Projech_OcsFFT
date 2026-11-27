// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / CostasQualityTests.cs
// ---------------------------------------------------------------------------
// R649 — MS-07, the part R648 left open: the squaring-loop lock.
//
// Synthetic complex tones and pseudo-random noise only. A passing
// result does not establish analog bandwidth, ADC accuracy, physical
// sampling rate, or captured signal origin.
//
// Every number here was computed first, independently, by
// tools/mirrors/mirror_r649_costas_quality.py.
//
// THE DEFECT, in one sentence: LockComplexToneHz returned a frequency
// offset and nothing else, so a record with no BPSK carrier in it at
// all still produced "BPSK Costas Lock Fc=..." — across 200 noise-only
// trials those invented carriers spread over 15961 Hz of a 16000 Hz
// search band, and nothing in MsoPeelerResult told them apart from a
// real lock.
//
// WHAT THIS ROUND DOES NOT CLAIM, stated here so the battery cannot be
// misread:
//
//   * IT IS A PRESENCE TEST, NOT AN ACCURACY TEST. Per individual
//     trial the prominence does NOT separate an accurate lock from a
//     broken one: a broken trial reached 17.46 dB while 34 accurate
//     trials scored at or below that. What it does separate, with
//     6.34 dB of clearance, is "a carrier is here" from "nothing is
//     here". The same correction was applied retroactively to R648's
//     claim, which had been measured row-wise.
//   * NO GEOMETRY CURE. The refine span really is 5.5 lobes wide —
//     the same mismatch R647 fixed in the sibling lock — but over 96
//     trials across four in-band tones and four SNRs the shipped
//     refine was never worse than a lobe-bounded one (largest gap
//     0.002 Hz). The suspicion was measured and NOT confirmed, so
//     nothing was changed.
//   * THE DEGENERATE BRANCH IS LATENT, NOT LIVE. n < 4 cannot be
//     reached past R648's door, which refuses n < 8 for every mode
//     that uses the frequency parameter. It is named anyway, because
//     an unreachable lie is still a lie if the door ever moves.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class CostasQualityTests
    {
        /// <summary>A reproducible Gaussian stream. NOTE: the mirror
        /// draws from numpy's Mersenne Twister and this is a linear
        /// congruential stream, so the two do NOT share samples — only
        /// the distribution. The mirror computes this battery's own
        /// constants separately rather than assuming them.</summary>
        private static void Noise(int n, ulong seed, double rms,
            out double[] re, out double[] im)
        {
            re = new double[n];
            im = new double[n];
            ulong s = seed * 6364136223846793005UL + 1442695040888963407UL;
            for (int i = 0; i < n; i++)
            {
                for (int part = 0; part < 2; part++)
                {
                    s = s * 6364136223846793005UL + 1442695040888963407UL;
                    double u1 = ((s >> 11) & 0x1FFFFFFFFFFFFFUL) / 9007199254740992.0;
                    s = s * 6364136223846793005UL + 1442695040888963407UL;
                    double u2 = ((s >> 11) & 0x1FFFFFFFFFFFFFUL) / 9007199254740992.0;
                    if (u1 < 1e-12) u1 = 1e-12;
                    double g = rms * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                    if (part == 0) re[i] = g; else im[i] = g;
                }
            }
        }

        /// <summary>What the squaring loop hands the lock: a complex
        /// tone at twice the frequency offset.</summary>
        private static void SquaredBpsk(int n, double fs, double dfHz, double phi0,
            out double[] re, out double[] im)
        {
            re = new double[n];
            im = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = 2.0 * Math.PI * (2.0 * dfHz) * i / fs + 2.0 * phi0;
                re[i] = Math.Cos(ang);
                im[i] = Math.Sin(ang);
            }
        }

        public static void Run()
        {
            const double fs = 1.0e6;
            const int n = 4096;
            const double fApprox = 100.0e3;
            // The product's own band: maxDf2 = 2 * fApprox * tol.
            const double maxDf2 = 2.0 * fApprox * 8.0 * 0.01;

            // ---- L1: a carrier that is really there ------------------
            double[] tr, ti;
            SquaredBpsk(n, fs, 2500.0, 0.2, out tr, out ti);
            double lockedHz, phaseRad;
            LockQuality qTone;
            MsoSignalPeeler.LockComplexToneHz(tr, ti, fs, -maxDf2, +maxDf2,
                out lockedHz, out phaseRad, out qTone);
            SelfTestHost.Check(
                Math.Abs(0.5 * lockedHz - 2500.0) < 1.0 && qTone.Measured
                && qTone.ProminenceDb > 40.0 && qTone.AboveFloor,
                "R649/MS-07: a real squaring-loop carrier is located to "
                + Math.Abs(0.5 * lockedHz - 2500.0).ToString("0.000", CultureInfo.InvariantCulture)
                + " Hz and scores "
                + qTone.ProminenceDb.ToString("0.0", CultureInfo.InvariantCulture)
                + " dB, above the " + LockQuality.ScanFloorDb.ToString("0", CultureInfo.InvariantCulture)
                + " dB floor measured for this statistic");

            // ---- L2: noise still answers, but no longer confidently --
            double worstNoiseQ = double.NegativeInfinity;
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            int aboveFloor = 0;
            for (ulong seed = 1; seed <= 24; seed++)
            {
                double[] nr, ni;
                Noise(n, seed, 1.0, out nr, out ni);
                double df2, ph;
                LockQuality q;
                MsoSignalPeeler.LockComplexToneHz(nr, ni, fs, -maxDf2, +maxDf2,
                    out df2, out ph, out q);
                if (q.Measured && q.ProminenceDb > worstNoiseQ) worstNoiseQ = q.ProminenceDb;
                if (q.AboveFloor) aboveFloor++;
                lo = Math.Min(lo, 0.5 * df2);
                hi = Math.Max(hi, 0.5 * df2);
            }
            SelfTestHost.Check(
                hi - lo > 0.2 * maxDf2,
                "R649/MS-07: with no BPSK present the lock still answers, and the "
                + "invented carriers spread over "
                + ((hi - lo) / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)
                + " kHz — the frequency alone can never reveal that");
            SelfTestHost.Check(
                aboveFloor == 0 && worstNoiseQ < LockQuality.ScanFloorDb,
                "R649/MS-07: and not one of those 24 noise records now clears the "
                + "floor — the worst scores "
                + worstNoiseQ.ToString("0.0", CultureInfo.InvariantCulture)
                + " dB against a floor of "
                + LockQuality.ScanFloorDb.ToString("0", CultureInfo.InvariantCulture)
                + " dB, so the card says NOT FOUND instead of printing a carrier");

            // ---- L3: the two statistics keep their own floors --------
            SelfTestHost.Check(
                LockQuality.ScanFloorDb != LockQuality.FloorDb
                && Math.Abs(qTone.AppliedFloorDb - LockQuality.ScanFloorDb) < 1e-12,
                "R649/MS-07: this lock is judged against the floor measured for ITS "
                + "statistic (" + LockQuality.ScanFloorDb.ToString("0", CultureInfo.InvariantCulture)
                + " dB over 97 scan points), not the one R648 measured over an "
                + "820-bin Welch band (" + LockQuality.FloorDb.ToString("0", CultureInfo.InvariantCulture)
                + " dB)");

            // ---- L4: the degenerate branch names itself --------------
            double dHz, dPh;
            LockQuality qShort;
            MsoSignalPeeler.LockComplexToneHz(new double[2], new double[2], fs,
                -maxDf2, +maxDf2, out dHz, out dPh, out qShort);
            SelfTestHost.Check(
                dHz == 0.0 && !qShort.Measured && qShort.Reason != null
                && qShort.Describe().IndexOf("NOT MEASURED", StringComparison.Ordinal) >= 0,
                "R649/MS-07: the degenerate branch still returns 0.0 — which the "
                + "caller would print as fApprox, the user's own guess — but it now "
                + "says plainly that nothing was measured");

            // ---- L5: reporting does not perturb the answer -----------
            double plainHz, plainPh;
            MsoSignalPeeler.LockComplexToneHz(tr, ti, fs, -maxDf2, +maxDf2,
                out plainHz, out plainPh);
            SelfTestHost.Check(
                plainHz == lockedHz && plainPh == phaseRad,
                "R649/MS-07: the entry point that asks for no evidence returns the "
                + "same offset and phase, bit for bit");

            // ---- L6: CONTROL — R648's work, not this round's ---------
            SelfTestHost.Check(
                Math.Abs(LockQuality.FloorDb - 14.0) < 1e-12
                && LockQuality.From(20.0).AboveFloor,
                "R649/MS-07 CONTROL (pre-existing, not claimed here): the Welch-band "
                + "tone lock already carried a measured floor before R649 began");
        }
    }
}
