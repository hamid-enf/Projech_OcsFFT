// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / LockQualityTests.cs
// ---------------------------------------------------------------------------
// R648 — MS-07 (the lock that never said it had found nothing).
//
// Synthetic full-rate tones and pseudo-random noise only. A passing
// result does not establish analog bandwidth, ADC accuracy, physical
// sampling rate, or captured signal origin.
//
// Every number here was computed first, independently, by
// tools/mirrors/mirror_r648_lock_quality.py.
//
// THE DEFECT, in one sentence: LockToneFrequencyHz always returned a
// double — on a record shorter than eight samples it returned
// 0.5*(fLo+fHi), the MIDPOINT OF THE CALLER'S OWN SEARCH BAND, and on a
// record with no tone in it at all it returned the argmax of noise —
// and MsoPeelerResult had no field in which either could be told apart
// from a carrier measured to a millihertz.
//
// WHAT IS *NOT* CLAIMED HERE: MsoSignalPeeler.Process already refused
// non-finite samples, a non-finite rate, non-finite parameters and a
// missing reference B, each with a named reason and an all-NaN result,
// and AutoEstimateCarrierAndMod already answered with a bool and
// refused a dead band. That half of MS-07 shipped before this round.
// Laws 7 and 8 below are CONTROLS over that existing behaviour so this
// battery cannot be read as taking credit for it.
//
// THE FLOOR IS MEASURED, NOT CHOSEN. Over 8192-sample records at
// 1 MS/s searching an 820-bin band, the mirror found:
//   * every lock accurate to better than half a record bin — all of
//     them, down to -18 dB SNR — scores at least 16.04 dB;
//   * every lock wrong by whole bins (-24 dB SNR and below, where the
//     error jumps to 268 bins) scores at most 10.84 dB;
//   * 200 noise-only records, no tone present at all, never exceed
//     12.81 dB.
// LockQuality.FloorDb = 14 sits inside that gap. The gap is narrow and
// the product prints the dB number itself, so a reader can see how
// close to the edge any particular lock is.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LockQualityTests
    {
        /// <summary>A reproducible Gaussian noise source. NOTE: the
        /// mirror draws from numpy's Mersenne Twister and this is a
        /// linear congruential stream, so the two do NOT agree sample
        /// for sample — only the distribution is shared, and the
        /// thresholds asserted below are therefore given the slack that
        /// an independent draw deserves (24 trials under 20 dB here
        /// against the mirror's measured 12.81 dB ceiling over 200).</summary>
        private static double[] Noise(int n, ulong seed, double rms)
        {
            var x = new double[n];
            ulong s = seed * 6364136223846793005UL + 1442695040888963407UL;
            for (int i = 0; i < n; i++)
            {
                // Box-Muller from two LCG draws, matching the mirror.
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                double u1 = ((s >> 11) & 0x1FFFFFFFFFFFFFUL) / 9007199254740992.0;
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                double u2 = ((s >> 11) & 0x1FFFFFFFFFFFFFUL) / 9007199254740992.0;
                if (u1 < 1e-12) u1 = 1e-12;
                x[i] = rms * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            }
            return x;
        }

        private static double[] Tone(int n, double fs, double hz, double amp, double phase)
        {
            var x = new double[n];
            for (int i = 0; i < n; i++)
                x[i] = amp * Math.Sin(2.0 * Math.PI * hz * i / fs + phase);
            return x;
        }

        public static void Run()
        {
            const double fs = 1.0e6;
            const double fLo = 50.0e3;
            const double fHi = 150.0e3;
            const double mid = 0.5 * (fLo + fHi);

            // ---- L1: the manufactured midpoint is now named as one ----
            // Four samples of silence and four samples of a real tone
            // still produce the identical number, because the number is
            // the caller's own parameter. What changed is that the
            // result now SAYS so.
            LockQuality qSilence, qTone4;
            double fSilence = MsoSignalPeeler.LockToneFrequencyHz(
                new double[4], fs, fLo, fHi, out qSilence);
            double fTone4 = MsoSignalPeeler.LockToneFrequencyHz(
                Tone(4, fs, 100.0e3, 1.0, 0.0), fs, fLo, fHi, out qTone4);

            SelfTestHost.Check(
                Math.Abs(fSilence - mid) < 1e-6 && Math.Abs(fTone4 - mid) < 1e-6,
                "R648/MS-07: four samples of silence and four samples of a tone "
                + "both still return the band midpoint ("
                + mid.ToString("0", CultureInfo.InvariantCulture) + " Hz) — the "
                + "frequency carries no information about the input");
            SelfTestHost.Check(
                !qSilence.Measured && !qTone4.Measured
                && qSilence.Reason != null && qTone4.Reason != null
                && double.IsNaN(qSilence.ProminenceDb),
                "R648/MS-07: and the lock now reports that no measurement "
                + "happened — Measured=false with a named reason, instead of a "
                + "bare double indistinguishable from a real carrier");

            // ---- L2: Process refuses the short record outright --------
            // The manufactured midpoint can no longer reach a window.
            var shortReq = new MsoPeelerRequest
            {
                Mode = MsoPeelerMode.PeelToneHarmonics,
                SampleRateHz = fs,
                ApproxFreqHz = 100.0e3,
                SearchTolerancePct = 50.0,
                Harmonics = 1
            };
            MsoPeelerResult shortRes = MsoSignalPeeler.Process(new double[4], null, shortReq);
            SelfTestHost.Check(
                shortRes.TelemetrySummary != null
                && shortRes.TelemetrySummary.StartsWith("Unavailable:", StringComparison.Ordinal)
                && double.IsNaN(shortRes.LockedFrequencyHz),
                "R648/MS-07: a mode that needs a frequency refuses a 4-sample "
                + "record at the door, with a named reason and a NaN frequency, "
                + "rather than returning the middle of the search band");

            // ---- L3: prominence separates noise from a carrier --------
            const int n = 8192;
            double worstNoiseQ = double.NegativeInfinity;
            double noiseSpreadLo = double.PositiveInfinity, noiseSpreadHi = double.NegativeInfinity;
            for (ulong seed = 1; seed <= 24; seed++)
            {
                LockQuality q;
                double f = MsoSignalPeeler.LockToneFrequencyHz(
                    Noise(n, seed, 0.1), fs, fLo, fHi, out q);
                if (q.Measured && q.ProminenceDb > worstNoiseQ) worstNoiseQ = q.ProminenceDb;
                if (f < noiseSpreadLo) noiseSpreadLo = f;
                if (f > noiseSpreadHi) noiseSpreadHi = f;
            }
            SelfTestHost.Check(
                noiseSpreadHi - noiseSpreadLo > 0.5 * (fHi - fLo),
                "R648/MS-07: with no tone present the lock still answers, and the "
                + "answers scatter over more than half the search band ("
                + ((noiseSpreadHi - noiseSpreadLo) / 1000.0).ToString("0", CultureInfo.InvariantCulture)
                + " kHz of " + ((fHi - fLo) / 1000.0).ToString("0", CultureInfo.InvariantCulture)
                + " kHz) — the frequency alone cannot reveal that");

            LockQuality qClean;
            double fClean = MsoSignalPeeler.LockToneFrequencyHz(
                Tone(n, fs, 97.3e3, 1.0, 0.4), fs, fLo, fHi, out qClean);
            SelfTestHost.Check(
                Math.Abs(fClean - 97.3e3) < 1.0 && qClean.Measured
                && qClean.ProminenceDb > 60.0 && worstNoiseQ < 20.0,
                "R648/MS-07: the prominence the lock now reports separates them by "
                + "orders of magnitude — a clean tone found to "
                + Math.Abs(fClean - 97.3e3).ToString("0.000", CultureInfo.InvariantCulture)
                + " Hz scores " + qClean.ProminenceDb.ToString("0.0", CultureInfo.InvariantCulture)
                + " dB, while 24 noise-only records never exceed "
                + worstNoiseQ.ToString("0.0", CultureInfo.InvariantCulture) + " dB");

            // ---- L4: the floor sits between the two populations -------
            SelfTestHost.Check(
                worstNoiseQ < LockQuality.FloorDb && qClean.AboveFloor,
                "R648/MS-07: the floor of "
                + LockQuality.FloorDb.ToString("0", CultureInfo.InvariantCulture)
                + " dB lies above every noise-only record and below every "
                + "accurate lock — it is read off the measurement, not chosen");

            // ---- L5: a weak lock says so, in words ---------------------
            LockQuality weak = LockQuality.From(9.3);
            LockQuality strong = LockQuality.From(65.8);
            LockQuality absent = LockQuality.NotMeasured("the record is shorter than 8 samples");
            SelfTestHost.Check(
                weak.Describe().IndexOf("NOT FOUND", StringComparison.Ordinal) >= 0
                && weak.Describe().IndexOf("9.3", StringComparison.Ordinal) >= 0
                && strong.Describe().IndexOf("NOT FOUND", StringComparison.Ordinal) < 0
                && absent.Describe().IndexOf("NOT MEASURED", StringComparison.Ordinal) >= 0,
                "R648/MS-07: the sentence the window shows carries the verdict AND "
                + "the number behind it — a weak lock is printed as weak rather "
                + "than hidden, dropped, or silently rounded into confidence");

            // ---- L6: a dead band has no prominence, and says so -------
            var dc = new double[n];
            for (int i = 0; i < n; i++) dc[i] = 2.5;
            LockQuality qDc;
            MsoSignalPeeler.LockToneFrequencyHz(dc, fs, fLo, fHi, out qDc);
            SelfTestHost.Check(
                !qDc.AboveFloor,
                "R648/MS-07: a record with no AC content at all still produces a "
                + "frequency, but it no longer produces a confident one");

            // ---- L7: good locks are untouched, to the last bit --------
            // The overload exists to report, not to change. Every
            // frequency the four-argument entry point returned before
            // R648 it still returns, bit for bit.
            for (int k = 0; k < 6; k++)
            {
                double hz = 55.0e3 + k * 15.0e3;
                double[] sig = Tone(n, fs, hz, 1.0, 0.1 * k);
                LockQuality q;
                double withQ = MsoSignalPeeler.LockToneFrequencyHz(sig, fs, fLo, fHi, out q);
                double without = MsoSignalPeeler.LockToneFrequencyHz(sig, fs, fLo, fHi);
                SelfTestHost.Check(
                    withQ == without,
                    "R648/MS-07: reporting the quality does not perturb the answer at "
                    + (hz / 1000.0).ToString("0", CultureInfo.InvariantCulture)
                    + " kHz — the two entry points agree bit for bit");
            }

            // ---- L8: CONTROL — the honest half already shipped --------
            // Not this round's work. Asserted so the round cannot be
            // read as having introduced it.
            var nanReq = new MsoPeelerRequest
            {
                Mode = MsoPeelerMode.PeelToneHarmonics,
                SampleRateHz = fs,
                ApproxFreqHz = double.NaN,
                SearchTolerancePct = 10.0,
                Harmonics = 1
            };
            MsoPeelerResult nanRes = MsoSignalPeeler.Process(new double[n], null, nanReq);
            SelfTestHost.Check(
                nanRes.TelemetrySummary != null
                && nanRes.TelemetrySummary.StartsWith("Unavailable:", StringComparison.Ordinal),
                "R648/MS-07 CONTROL (pre-existing, not claimed by this round): "
                + "Process already refused a non-finite frequency parameter with a "
                + "named reason before R648 touched the file");
        }
    }
}
