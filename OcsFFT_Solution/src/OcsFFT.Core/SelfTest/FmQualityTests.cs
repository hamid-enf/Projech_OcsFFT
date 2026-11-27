// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / FmQualityTests.cs
// ---------------------------------------------------------------------------
// R650 — MS-07, the last of the three locks: the FM discriminator.
//
// Synthetic tones and pseudo-random noise only. A passing result does
// not establish analog bandwidth, ADC accuracy, physical sampling
// rate, or captured signal origin.
//
// Every number here was computed first, independently, by
// tools/mirrors/mirror_r650_fm_quality.py, which transliterates the
// product's own FiltFiltButterworth4 rather than approximating it.
//
// THE DEFECT, in one sentence: RunDemodFm printed
// LockedFrequencyHz = fCenter + meanHz, and on a record with no
// carrier in it the mean instantaneous frequency of band-limited
// symmetric noise is ~0 — so the card printed fCenter, WHICH IS THE
// NUMBER THE USER TYPED INTO req.ApproxFreqHz. Over 24 noise-only
// records the printed carrier never strayed further than 2375 Hz from
// the typed 100 kHz. That is the nastiest of the three failures in
// this row: the other two invented a carrier somewhere in the band,
// while this one hands the operator their own guess back and so reads
// as independent confirmation of it.
//
// THE EVIDENCE: an FM carrier is CONSTANT-ENVELOPE by definition — the
// information is in the phase — so 20*log10(mean|z| / std|z|) over the
// iBand/qBand the demodulator has already built separates a carrier
// from noise at no extra filtering cost.
//
// WHY THIS FLOOR IS FIRMER THAN THE OTHER TWO: it has a theoretical
// anchor. The envelope of a Gaussian baseband is Rayleigh, whose
// mean/std ratio is 1.9130 — 5.64 dB — regardless of the bandwidth it
// was filtered to. The product's own filter reproduces 5.62 dB at a
// 40 kHz cutoff and 5.18 dB at 12 kHz, and falls to 2.21 dB at 4 kHz
// where the band holds only ~16 independent samples. The narrow case
// errs DOWNWARD, away from a false carrier.
//
// WHAT THIS ROUND DOES NOT CLAIM:
//
//   * IT IS A PRESENCE TEST, NOT AN ACCURACY TEST — the same limit
//     R649 found in itself and applied retroactively to R648. Per
//     individual trial the envelope ratio does NOT separate an
//     accurate carrier from a drifted one: 33 accurate trials scored
//     at or below the worst drifted one (14.92 dB). What it separates,
//     with 12.93 dB of clearance, is "a carrier is here" from
//     "nothing is here".
//   * NO CURE FOR THE ZERO-PHASE FILTER LABELS. Those also print
//     "Fc=", but that Fc is the cutoff the user asked for, labelled as
//     a setting, not a measurement. There is no lock there to qualify.
//   * NO GEOMETRY CHANGE. The discriminator, its smoothing cutoff and
//     its filter are untouched; R650 adds a measurement and prints it.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class FmQualityTests
    {
        /// <summary>A reproducible Gaussian stream. NOTE: the mirror
        /// draws from numpy's Mersenne Twister and this is a linear
        /// congruential stream, so the two do NOT share samples — only
        /// the distribution. Every constant asserted below was computed
        /// by running THIS stream through the transliterated chain.</summary>
        private static double[] Noise(int n, ulong seed, double rms)
        {
            var y = new double[n];
            ulong s = seed * 6364136223846793005UL + 1442695040888963407UL;
            for (int i = 0; i < n; i++)
            {
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                double u1 = ((s >> 11) & 0x1FFFFFFFFFFFFFUL) / 9007199254740992.0;
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                double u2 = ((s >> 11) & 0x1FFFFFFFFFFFFFUL) / 9007199254740992.0;
                if (u1 < 1e-12) u1 = 1e-12;
                y[i] = rms * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            }
            return y;
        }

        /// <summary>A real FM carrier. The modulation completes an
        /// EXACT number of cycles in the record: at a fractional count
        /// the true mean instantaneous frequency is not fc, and the
        /// test would be measuring its own stimulus.</summary>
        private static double[] FmSignal(int n, double fs, double fc,
            double devHz, double modHz, double amp)
        {
            var y = new double[n];
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                double inst = fc + devHz * Math.Cos(2.0 * Math.PI * modHz * i / fs);
                phase += 2.0 * Math.PI * inst / fs;
                y[i] = amp * Math.Cos(phase);
            }
            return y;
        }

        private static MsoPeelerResult Demod(double[] x, double fs, double approxHz, double bwHz)
        {
            var req = new MsoPeelerRequest
            {
                Mode = MsoPeelerMode.DemodFmDiscriminator,
                SampleRateHz = fs,
                ApproxFreqHz = approxHz,
                BandwidthOrModHz = bwHz,
                SearchTolerancePct = 8.0,
            };
            return MsoSignalPeeler.Process(x, null, req);
        }

        public static void Run()
        {
            const double fs = 1.0e6;
            const int n = 4096;
            const double fc = 100.0e3;
            const double dev = 8000.0;
            const double bw = 12000.0;
            // Exactly six modulation cycles in the record.
            const double mod = 6.0 * fs / n;

            // ---- L1: a carrier that is really there -----------------
            MsoPeelerResult rc = Demod(FmSignal(n, fs, fc, dev, mod, 1.0), fs, fc, bw);
            double errClean = Math.Abs(rc.LockedFrequencyHz - fc);
            SelfTestHost.Check(
                errClean < 0.02 * dev && rc.LockQualityDb > 20.0
                && rc.TelemetrySummary.IndexOf("NOT MEASURED", StringComparison.Ordinal) < 0,
                "R650/MS-07: a real FM carrier is recovered to "
                + errClean.ToString("0.00", CultureInfo.InvariantCulture)
                + " Hz and its constant envelope scores "
                + rc.LockQualityDb.ToString("0.0", CultureInfo.InvariantCulture)
                + " dB, well above the "
                + LockQuality.EnvelopeFloorDb.ToString("0", CultureInfo.InvariantCulture)
                + " dB floor measured for this statistic");

            // ---- L2: noise still prints Fc, but no longer silently ---
            double worstQ = double.NegativeInfinity;
            double worstDist = 0.0;
            int aboveFloor = 0;
            for (ulong seed = 1; seed <= 24; seed++)
            {
                MsoPeelerResult rn = Demod(Noise(n, seed, 1.0), fs, fc, bw);
                if (rn.LockQualityDb > worstQ) worstQ = rn.LockQualityDb;
                double d = Math.Abs(rn.LockedFrequencyHz - fc);
                if (d > worstDist) worstDist = d;
                if (rn.LockQualityDb >= LockQuality.EnvelopeFloorDb) aboveFloor++;
            }
            SelfTestHost.Check(
                worstDist < 0.03 * fc && aboveFloor == 0 && worstQ < LockQuality.EnvelopeFloorDb,
                "R650/MS-07: on 24 records containing NO carrier the discriminator "
                + "still prints one, and prints it within "
                + worstDist.ToString("0", CultureInfo.InvariantCulture)
                + " Hz of the operator's own typed 100 kHz — but none of the 24 now "
                + "clears the floor (worst "
                + worstQ.ToString("0.00", CultureInfo.InvariantCulture)
                + " dB), so the card no longer passes the guess off as a measurement");

            // ---- L3: the verdict reaches the printed sentence --------
            MsoPeelerResult rt = Demod(Noise(n, 5, 1.0), fs, fc, bw);
            SelfTestHost.Check(
                rt.TelemetrySummary.IndexOf("FM Discriminator", StringComparison.Ordinal) >= 0
                && rt.TelemetrySummary.IndexOf("treat as NOT FOUND", StringComparison.Ordinal) >= 0,
                "R650/MS-07: the weak verdict travels in the same sentence as the "
                + "frequency it qualifies, where the operator cannot miss it");

            // ---- L4: the floors are not shared -----------------------
            SelfTestHost.Check(
                Math.Abs(LockQuality.EnvelopeFloorDb - 12.0) < 1e-12
                && LockQuality.EnvelopeFloorDb != LockQuality.ScanFloorDb
                && LockQuality.EnvelopeFloorDb != LockQuality.FloorDb,
                "R650/MS-07: the envelope floor is its own measured number (12 dB), "
                + "not the spectral floor (14 dB) or the scan floor (15 dB) "
                + "borrowed from a neighbouring round");

            // ---- L5: degraded but still locked -----------------------
            double[] sig = FmSignal(n, fs, fc, dev, mod, 1.0);
            double[] mix = new double[n];
            double[] nse = Noise(n, 7, 1.0);
            double scale = Math.Pow(10.0, -10.0 / 20.0);
            for (int i = 0; i < n; i++) mix[i] = sig[i] + scale * nse[i];
            MsoPeelerResult r10 = Demod(mix, fs, fc, bw);
            SelfTestHost.Check(
                Math.Abs(r10.LockedFrequencyHz - fc) < 0.02 * dev
                && r10.LockQualityDb > LockQuality.EnvelopeFloorDb,
                "R650/MS-07: at 10 dB SNR the carrier is still recovered to "
                + Math.Abs(r10.LockedFrequencyHz - fc).ToString("0.00", CultureInfo.InvariantCulture)
                + " Hz and still clears the floor at "
                + r10.LockQualityDb.ToString("0.0", CultureInfo.InvariantCulture)
                + " dB — the floor screens absence, it does not reject honest work");

            // ---- L6: CONTROL — R648/R649's work, not this round's ----
            SelfTestHost.Check(
                Math.Abs(LockQuality.FloorDb - 14.0) < 1e-12
                && Math.Abs(LockQuality.ScanFloorDb - 15.0) < 1e-12,
                "R650/MS-07 CONTROL (pre-existing, not claimed here): the Welch-band "
                + "lock and the squaring-loop lock already carried measured floors "
                + "before R650 began");
        }
    }
}
