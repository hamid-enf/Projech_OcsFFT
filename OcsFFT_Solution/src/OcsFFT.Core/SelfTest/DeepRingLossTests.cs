// =====================================================================
// R589 — DeepRing loss accounting battery.
//
// His question, asked at R587 and again at R588: "does the ADC path keep
// every sample?" For the scope the answer is NO, and one of the two loss
// sites was SILENT:
//
//   * ScopeTapChannel caps at 1<<19 samples/channel and DOES count what it
//     loses (overflowDropped, GapSeq, WireGapMark) — honest.
//   * ScopeAcquisition.DeepRing just wrapped. No DroppedSamples, no
//     TotalAppended, no flag — and it backs _deepBuffer, _persistRings,
//     _xyRings, _trendRing and ScopeTapHub's own ring.
//
// LiveRecord has counted its evictions since R170. This battery pins the
// same honesty for DeepRing. The ring's BEHAVIOUR is unchanged.
//
// EVERY EXPECTED VALUE HERE WAS MEASURED, NOT GUESSED:
// tools/mirrors/mirror_r589_deepring_loss.py executes these scenarios and
// the numbers below are its printed output. CI run #1 proved why that
// matters — the single failure it found was an R584 witness written by eye
// (Counter(0) was asserted to return an empty array; the product refuses).
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DeepRingLossTests
    {
        public static void Run()
        {
            SelfTestHost.Section("DeepRing loss accounting (R589)");

            NothingLostInsideCapacity();
            ExactFillIsNotLoss();
            TheWrapIsCounted();
            OversizedChunk();
            SingleAdd();
            RemoveHeadIsNotLoss();
            ClearResetsTheBooks();
            TheBooksBalance();
        }

        // --- 1. mirror: Count 3, TotalAppended 3, Dropped 0 -------------
        private static void NothingLostInsideCapacity()
        {
            var r = new ScopeAcquisition.DeepRing(8);
            r.AddRange(new double[] { 1.0, 2.0, 3.0 });

            SelfTestHost.Check(r.Count == 3 && r.TotalAppended == 3 && r.DroppedSamples == 0,
                "R589: a partial fill drops nothing",
                "count " + r.Count + ", appended " + r.TotalAppended
                    + ", dropped " + r.DroppedSamples);

            SelfTestHost.Check(!r.Overflowed,
                "R589: Overflowed stays false while the ring has room",
                "Overflowed = false");
        }

        // --- 2. mirror: Count 4, Dropped 0 ------------------------------
        private static void ExactFillIsNotLoss()
        {
            var r = new ScopeAcquisition.DeepRing(4);
            r.AddRange(new double[] { 1.0, 2.0, 3.0, 4.0 });

            SelfTestHost.Check(r.Count == 4 && r.DroppedSamples == 0,
                "R589: filling exactly to the brim is not a loss",
                "count 4, dropped " + r.DroppedSamples);

            double[] all = r.ToArray();
            SelfTestHost.Check(all.Length == 4 && all[0] == 1.0 && all[3] == 4.0,
                "R589: every sample is retained at exact capacity",
                "1..4");
        }

        // --- 3. mirror: appended 6, dropped 2, contents [3,4,5,6] -------
        private static void TheWrapIsCounted()
        {
            var r = new ScopeAcquisition.DeepRing(4);
            r.AddRange(new double[] { 1.0, 2.0, 3.0, 4.0 });
            r.AddRange(new double[] { 5.0, 6.0 });

            SelfTestHost.Check(r.DroppedSamples == 2,
                "R589: the two evicted samples are counted, not silently gone",
                "DroppedSamples = " + r.DroppedSamples);

            SelfTestHost.Check(r.TotalAppended == 6,
                "R589: TotalAppended is the honest lifetime input",
                "TotalAppended = " + r.TotalAppended);

            SelfTestHost.Check(r.Count == 4,
                "R589: the ring stays at capacity",
                "Count = " + r.Count);

            double[] all = r.ToArray();
            SelfTestHost.Check(all.Length == 4 && all[0] == 3.0 && all[1] == 4.0
                    && all[2] == 5.0 && all[3] == 6.0,
                "R589: the NEWEST survive -- the wrap behaviour is unchanged",
                "3 4 5 6");

            SelfTestHost.Check(r.Overflowed,
                "R589: Overflowed is raised once anything is evicted",
                "Overflowed = true");

            SelfTestHost.Check(r.TotalAppended - r.DroppedSamples == r.Count,
                "R589: appended minus dropped equals held (no RemoveHead in play)",
                r.TotalAppended + " - " + r.DroppedSamples + " = " + r.Count);
        }

        // --- 4. mirror: appended 8, dropped 4, contents [30,40,50,60] ---
        private static void OversizedChunk()
        {
            var r = new ScopeAcquisition.DeepRing(4);
            r.AddRange(new double[] { 1.0, 2.0 });
            r.AddRange(new double[] { 10.0, 20.0, 30.0, 40.0, 50.0, 60.0 });

            SelfTestHost.Check(r.DroppedSamples == 4,
                "R589: both the held samples AND the chunk's own head are counted",
                "2 held + 2 of the chunk = " + r.DroppedSamples);

            SelfTestHost.Check(r.TotalAppended == 8,
                "R589: TotalAppended counts what was OFFERED, not what fit",
                "TotalAppended = " + r.TotalAppended);

            double[] all = r.ToArray();
            SelfTestHost.Check(all.Length == 4 && all[0] == 30.0 && all[3] == 60.0,
                "R589: only the chunk's tail survives an oversized append",
                "30 40 50 60");
        }

        // --- 5. mirror: dropped 0 then 1, contents [2,3,4] --------------
        private static void SingleAdd()
        {
            var r = new ScopeAcquisition.DeepRing(3);
            r.Add(1.0);
            r.Add(2.0);
            r.Add(3.0);

            SelfTestHost.Check(r.DroppedSamples == 0,
                "R589: filling the trend ring by Add drops nothing",
                "DroppedSamples = " + r.DroppedSamples);

            r.Add(4.0);

            SelfTestHost.Check(r.DroppedSamples == 1 && r.TotalAppended == 4,
                "R589: one Add onto a full ring evicts exactly one, counted",
                "dropped " + r.DroppedSamples + " of " + r.TotalAppended);

            double[] all = r.ToArray();
            SelfTestHost.Check(all.Length == 3 && all[0] == 2.0 && all[2] == 4.0,
                "R589: the newest three survive",
                "2 3 4");
        }

        // --- 6. mirror: dropped 0 both before and after refill ----------
        private static void RemoveHeadIsNotLoss()
        {
            var r = new ScopeAcquisition.DeepRing(8);
            r.AddRange(new double[] { 1.0, 2.0, 3.0, 4.0, 5.0 });
            r.RemoveHead(3);

            SelfTestHost.Check(r.DroppedSamples == 0,
                "R589: a consumer that intentionally drains is NOT losing data",
                "DroppedSamples = " + r.DroppedSamples);

            double[] left = r.ToArray();
            SelfTestHost.Check(r.Count == 2 && left[0] == 4.0 && left[1] == 5.0,
                "R589: the drain removes the oldest",
                "4 5");

            r.AddRange(new double[] { 6.0, 7.0, 8.0 });
            SelfTestHost.Check(r.DroppedSamples == 0,
                "R589: the freed slots are reused with no phantom loss",
                "DroppedSamples = " + r.DroppedSamples);
        }

        // --- 7. mirror: all three counters zero after Clear -------------
        private static void ClearResetsTheBooks()
        {
            var r = new ScopeAcquisition.DeepRing(2);
            r.AddRange(new double[] { 1.0, 2.0, 3.0 });

            SelfTestHost.Check(r.DroppedSamples == 1,
                "R589: the pre-Clear eviction was counted",
                "DroppedSamples = " + r.DroppedSamples);

            r.Clear();

            SelfTestHost.Check(r.Count == 0 && r.TotalAppended == 0
                    && r.DroppedSamples == 0 && !r.Overflowed,
                "R589: Clear is a fresh start for the counters too",
                "count 0, appended 0, dropped 0, not overflowed");
        }

        // --- 8. the real numbers + the balance law ----------------------
        private static void TheBooksBalance()
        {
            // mirror: 20 x 64 Ki into a 1 Mi ring ->
            //         appended 1310720, dropped 262144, held 1048576
            var r = new ScopeAcquisition.DeepRing(1 << 20);
            var chunk = new double[65536];
            for (int i = 0; i < 20; i++) r.AddRange(chunk);

            SelfTestHost.Check(r.TotalAppended == 1310720,
                "R589: 20 chunks of 64 Ki offered 1,310,720 samples",
                "TotalAppended = " + r.TotalAppended);

            SelfTestHost.Check(r.DroppedSamples == 262144,
                "R589: a 1 Mi deep buffer under sustained streaming DOES lose "
                    + "samples -- and now says so",
                "DroppedSamples = " + r.DroppedSamples);

            SelfTestHost.Check(r.TotalAppended - r.DroppedSamples == r.Count,
                "R589: the books balance -- appended = held + dropped",
                r.TotalAppended + " - " + r.DroppedSamples + " = " + r.Count);

            // The tap ceiling, stated in seconds so the number is arguable.
            // ScopeTapChannel.RingCapacity = 1 << 19 samples per channel.
            const double TapCapacity = 1 << 19;
            double singleAdc = TapCapacity / 3.58e6;
            double triPhased = TapCapacity / 10.43e6;

            SelfTestHost.Check(Math.Abs(singleAdc - 0.1464) < 0.0005,
                "R589: the scope tap holds 0.146 s of history at the "
                    + "single-ADC ceiling of 3.58 MS/s",
                singleAdc.ToString("0.0000") + " s");

            SelfTestHost.Check(Math.Abs(triPhased - 0.0503) < 0.0005,
                "R589: and only 0.050 s at the tri-phased 10.43 MS/s",
                triPhased.ToString("0.0000") + " s");
        }
    }
}
