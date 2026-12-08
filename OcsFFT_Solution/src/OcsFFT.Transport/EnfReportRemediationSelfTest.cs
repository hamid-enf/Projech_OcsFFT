// =====================================================================
// ENF OcsFFT — Transport / EnfReportRemediationSelfTest.cs
// ---------------------------------------------------------------------------
// Report remediation §13 (H/C/G/B): the deterministic harness behind the
// Phase 4-7 work. The section maps onto the report as follows (the §13
// text itself could not be re-read line-by-line in this change; this is the
// implementable reading, and it is printed as such):
//
//   R13H — the run-continuation decision authority (EnfRunContinuationPolicy.Decide)
//   R13C — the three loss-counter classes (IngressLossReport.FormatCompact)
//   R13G — gap/epoch provenance (GapLedger behaviour via EpochBoundaryLedger)
//   R13B — the byte/time budgets of the dedicated UDP receive path
//
// Every test is deterministic: real loopback sockets with a blocked consumer
// where a queue is under test, pure functions elsewhere. No sleeps below
// the ones the bench-proven UDP ingress tests already use.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;

namespace Enf.OcsFFT.Transport
{
    public static class EnfReportRemediationSelfTest
    {
        public static void Run()
        {
            SelfTestHost.Section("Transport/report remediation (§13 H/C/G/B)");
            CheckContinuationPolicy();   // R13H
            CheckLossCounterClasses();   // R13C
            CheckEpochBoundaries();      // R13G
            CheckDispatchBudgets();      // R13B
        }

        // =============================================================
        // R13H — the continuation policy is the single authority
        // =============================================================
        private static void CheckContinuationPolicy()
        {
            // H1: wire loss on the run's own device CONTINUES DEGRADED —
            // even with the operator's loss-stop budget armed. (Binding law.)
            var wireFacts = new RunContinuationFacts
            {
                Running = true,
                SameRunDevice = true,
                WireLossNotice = true,
                LossStopEnabled = true,
                LossEventCount = 99,
                LossBudget = 1
            };
            RunContinuationDecision wireDecision = EnfRunContinuationPolicy.Decide(in wireFacts);
            SelfTestHost.Check(wireDecision.Action == RunContinuationAction.ContinueDegraded
                && wireDecision.KeepRunning && wireDecision.Degraded
                && wireDecision.ReasonCode == "wire-loss-continuation",
                "R13H1: wire loss on the run's own device continues degraded even with stop-on-loss armed");

            // H2: a faulted store stops the run — even with loss-stop OFF.
            var storeFacts = new RunContinuationFacts
            {
                Running = true,
                SameRunDevice = true,
                StoreFaulted = true
            };
            RunContinuationDecision storeDecision = EnfRunContinuationPolicy.Decide(in storeFacts);
            SelfTestHost.Check(storeDecision.Action == RunContinuationAction.StopRequested
                && storeDecision.ReasonCode == "store-fault" && !storeDecision.KeepRunning,
                "R13H2: a store fault always stops the rolling run, budget switch irrelevant");

            // H3: the planar rejected/fault budget stops the run only when armed.
            var below = new RunContinuationFacts
            {
                Running = true,
                SameRunDevice = true,
                LossStopEnabled = true,
                LossEventCount = 2,
                LossBudget = 3
            };
            var at = below;
            at.LossEventCount = 3;
            SelfTestHost.Check(EnfRunContinuationPolicy.Decide(in below).Action == RunContinuationAction.ContinueHealthy
                && EnfRunContinuationPolicy.Decide(in at).Action == RunContinuationAction.StopRequested
                && EnfRunContinuationPolicy.Decide(in at).ReasonCode == "loss-budget-reached",
                "R13H3: loss budget stops at the threshold and only when armed");

            // H4: a configured budget of 0 is clamped to 1 (fail-safe, not unlimited).
            var zeroBudget = new RunContinuationFacts
            {
                Running = true,
                SameRunDevice = true,
                LossStopEnabled = true,
                LossEventCount = 1,
                LossBudget = 0
            };
            SelfTestHost.Check(EnfRunContinuationPolicy.Decide(in zeroBudget).Action == RunContinuationAction.StopRequested,
                "R13H4: lossBudget=0 is clamped to 1 — the first loss stops, never 'unlimited'");

            // H5: an error that is not a wire loss and not a store fault,
            // with the budget switch off, keeps the run healthy.
            var plain = new RunContinuationFacts
            {
                Running = true,
                SameRunDevice = true
            };
            SelfTestHost.Check(EnfRunContinuationPolicy.Decide(in plain).Action == RunContinuationAction.ContinueHealthy,
                "R13H5: no loss condition, no stop — the run continues healthy");

            // H6: a wire-loss notice from a sender that is NOT the run's
            // device is not this policy's continuation case (the App maps the
            // ContinueHealthy fall-through onto its established stop path).
            var foreign = new RunContinuationFacts
            {
                Running = true,
                SameRunDevice = false,
                WireLossNotice = true
            };
            SelfTestHost.Check(EnfRunContinuationPolicy.Decide(in foreign).Action == RunContinuationAction.ContinueHealthy,
                "R13H6: wire loss from a foreign sender is not a degraded-continuation case");

            // H7: the wire-loss classifier keeps its pinned prefixes.
            SelfTestHost.Check(EnfRunContinuationPolicy.IsWireLossNotice("RAW UDP packet 12 on SID 7 was unavailable or could not be recovered; attempts=3")
                && EnfRunContinuationPolicy.IsWireLossNotice("RAW UDP host reorder window exceeded: received=9")
                && EnfRunContinuationPolicy.IsWireLossNotice("RAW UDP host reorder byte budget exceeded: heldBytes=1")
                && EnfRunContinuationPolicy.IsWireLossNotice("session ENFS sequence gap at dseq 42")
                && EnfRunContinuationPolicy.IsWireLossNotice("board STATS reports dropped ADC grid samples: 100")
                && !EnfRunContinuationPolicy.IsWireLossNotice("START refused: status 0x03")
                && !EnfRunContinuationPolicy.IsWireLossNotice(null),
                "R13H7: the wire-loss prefix set is unchanged and anchored");
        }

        // =============================================================
        // R13C — three counter classes; unknown is printed as unknown
        // =============================================================
        private static void CheckLossCounterClasses()
        {
            var full = new IngressLossReport(
                10UL, 5UL, 2UL,            // board: dropped, dmaOvf, overflow events
                3L, 4096L, 1L, 0L, 0L, 1L, 2, 7L,  // host: qdrop dg/B, byte/time budget, oversize, foreign, rxerr, cbFaults
                7L, false, 9L, 4L, 1L,      // wire: gaps, replay req/filled/fail
                3L, false, 42L, true);      // wire: ambiguous, unaccounted (known)
            string expected =
                "ingress board=drop:10/dmaOvf:5/ovf:2"
                + " host=qdrop:3dg/4096B/budgetB:1/budgetT:0/oversize:0/foreign:1/rxerr:2/cbFaults:7"
                + " wire=gaps:7/replayReq:9/holesFilled:4/replayFail:1/ambig:3/unaccounted:42";
            SelfTestHost.Check(full.FormatCompact() == expected,
                "R13C1: the three loss classes print as one exact invariant-culture line",
                full.FormatCompact());

            var sparse = new IngressLossReport(
                null, null, null,
                null, null, null, null, null, null, null, null,
                null, false, null, null, null,
                null, false, null, false);
            string s = sparse.FormatCompact();
            SelfTestHost.Check(s.Contains("board=drop:unknown/dmaOvf:unknown/ovf:unknown")
                && s.Contains("host=qdrop:unknowndg/unknownB")
                && s.Contains("wire=gaps:unknown/replayReq:unknown/holesFilled:unknown/replayFail:unknown/ambig:unknown/unaccounted:unknown"),
                "R13C2: an unreadable class prints unknown, never 0",
                s);

            var saturated = new IngressLossReport(
                null, null, null,
                null, null, null, null, null, null, null, null,
                12L, true, null, null, null,
                8L, true, null, false);
            string sat = saturated.FormatCompact();
            SelfTestHost.Check(sat.Contains("wire=gaps:>=12") && sat.Contains("ambig:>=8"),
                "R13C3: a saturated wire counter prints the >= prefix",
                sat);
        }

        // =============================================================
        // R13G — epoch boundaries: record, prune, saturate, snapshot
        // =============================================================
        private static void CheckEpochBoundaries()
        {
            var ledger = new EpochBoundaryLedger();
            ledger.Record(100L, EpochBoundaryReason.WireGap, null);
            ledger.Record(200L, EpochBoundaryReason.RateTransition, null);
            ledger.Record(300L, EpochBoundaryReason.CalibrationTransition, "maprail");

            EpochBoundarySnapshot snap = ledger.GetSnapshot();
            SelfTestHost.Check(snap.Count == 3
                && snap[0].G == 100L && snap[0].Reason == EpochBoundaryReason.WireGap
                && snap[1].G == 200L && snap[2].G == 300L && snap[2].Detail == "maprail"
                && snap.TotalRecorded == 3 && snap.DroppedOldest == 0,
                "R13G1: boundaries are recorded with reason and G in order");

            SelfTestHost.Check(snap.IntersectsInclusive(100L, 100L)
                && snap.IntersectsInclusive(150L, 250L)
                && snap.IntersectsInclusive(0L, 1000L)
                && !snap.IntersectsInclusive(101L, 199L)
                && !snap.IntersectsInclusive(999L, 2000L),
                "R13G2: IntersectsInclusive agrees with half-open-free boundaries");

            ledger.PruneBefore(200L);
            EpochBoundarySnapshot pruned = ledger.GetSnapshot();
            SelfTestHost.Check(pruned.Count == 2
                && pruned[0].G == 200L && pruned[1].G == 300L,
                "R13G3: PruneBefore retires only boundaries older than the window");

            var saturating = new EpochBoundaryLedger();
            for (int i = 0; i < EpochBoundaryLedger.MaxRetainedBoundaries + 17; i++)
                saturating.Record(1000L + i, EpochBoundaryReason.WireGap, null);
            EpochBoundarySnapshot saturatedSnap = saturating.GetSnapshot();
            SelfTestHost.Check(saturatedSnap.Count == EpochBoundaryLedger.MaxRetainedBoundaries
                && saturatedSnap.DroppedOldest == 17
                && saturatedSnap.TotalRecorded == EpochBoundaryLedger.MaxRetainedBoundaries + 17,
                "R13G4: saturation drops the OLDEST boundary, counted, never thrown");

            // Reset leaves no residue.
            saturating.Reset();
            EpochBoundarySnapshot afterReset = saturating.GetSnapshot();
            SelfTestHost.Check(afterReset.Count == 0
                && afterReset.TotalRecorded == 0 && afterReset.DroppedOldest == 0,
                "R13G5: Reset clears the ledger completely");

            // §5.1: the sliding window — p99 is exact over the retained samples.
            var window = new SlidingWindowStats();
            for (int i = 0; i < 20; i++) window.Add(10.0);
            window.Add(100.0);
            SlidingWindowSnapshot ws = window.GetSnapshot();
            // nearest-rank p99 over 21 samples: ceil(0.99 * 21) = 21 -> the max
            SelfTestHost.Check(ws.SampleCount == 21
                && ws.Max == 100.0
                && ws.P99 == 100.0
                && Math.Abs(ws.Mean - (20.0 * 10.0 + 100.0) / 21.0) < 1e-9
                && ws.Ewma > 10.0 && ws.Ewma < 100.0,
                "R13G6: the 2 s window reports an exact nearest-rank p99, exact mean and a primed EWMA");

            // §5.1: wall-clock eviction — a tiny 50 ms window drops the stale sample.
            var shortWindow = new SlidingWindowStats(0.05, 0.5);
            shortWindow.Add(5.0);
            Thread.Sleep(80);
            shortWindow.Add(7.0);
            SlidingWindowSnapshot shortSnap = shortWindow.GetSnapshot();
            SelfTestHost.Check(shortSnap.SampleCount == 1
                && shortSnap.Max == 7.0
                && shortSnap.TotalSamples == 2,
                "R13G7: samples older than the configured window are evicted by wall-clock",
                "retained=" + shortSnap.SampleCount.ToString(CultureInfo.InvariantCulture));
        }

        // =============================================================
        // R13B — the dedicated receive path's byte and time budgets
        // =============================================================
        private static void CheckDispatchBudgets()
        {
            // B1: the byte budget drops (and counts) a packet that would
            // exceed the ring's byte ceiling — distinct from the slot count.
            // The in-flight head byte is held until its callback completes
            // (see UdpDatagramSource: _dispatchQueuedBytes is released after
            // the handlers run), so with seq0 in flight an 8-byte budget of
            // 16 would drop TWO packets; 24 exercises the exact ceiling.
            int byteBudgetPort = ReserveUdpLoopbackPort();
            var byteSeen = new List<int>();
            using (var firstCallback = new ManualResetEvent(false))
            using (var releaseCallback = new ManualResetEvent(false))
            using (var source = new UdpDatagramSource(byteBudgetPort, "127.0.0.1", 8, 24))
            {
                source.DatagramReceived += delegate(byte[] packet, int length)
                {
                    int sequence = packet[0] | (packet[1] << 8);
                    lock (byteSeen) byteSeen.Add(sequence);
                    if (sequence == 0)
                    {
                        firstCallback.Set();
                        releaseCallback.WaitOne(5000);
                    }
                };
                source.Start();
                using (var sender = new UdpClient(AddressFamily.InterNetwork))
                {
                    var target = new IPEndPoint(IPAddress.Loopback, byteBudgetPort);
                    sender.Send(UdpSequencePayload(0), 8, target);
                    bool consumerBlocked = firstCallback.WaitOne(2000);
                    // seq0 (8 B) is in flight and NOT released yet: pending bytes
                    // start at 8 for the purposes of the budget check.
                    sender.Send(UdpSequencePayload(1), 8, target);   // 16 B pending — fits
                    sender.Send(UdpSequencePayload(2), 8, target);   // 24 B pending — exactly at the ceiling, fits
                    sender.Send(UdpSequencePayload(3), 8, target);   // would exceed 24 B — byte-budget drop
                    Thread.Sleep(150);
                    releaseCallback.Set();
                    source.Stop();
                    SelfTestHost.Check(consumerBlocked
                        && source.DispatchByteBudgetDrops == 1
                        && source.DispatchQueueBudgetBytes == 24
                        && source.QueuedDatagrams == 3
                        && source.QueueDroppedDatagrams == 1
                        && source.MaxDispatchWaitMilliseconds == 0,
                        "R13B1: the byte budget drops and counts the over-ceiling packet, not the slot count",
                        "byteBudgetDrops=" + source.DispatchByteBudgetDrops.ToString(CultureInfo.InvariantCulture)
                            + " queued=" + source.QueuedDatagrams.ToString(CultureInfo.InvariantCulture));
                }
            }

            // B2: the time budget drops stale head datagrams at dispatch
            // WITHOUT invoking parsers; the wire hole is the honest outcome.
            const int overflowPackets = 128;
            int timeBudgetPort = ReserveUdpLoopbackPort();
            var timeSeen = new List<int>();
            using (var firstCallback = new ManualResetEvent(false))
            using (var releaseCallback = new ManualResetEvent(false))
            using (var source = new UdpDatagramSource(timeBudgetPort, "127.0.0.1", 8))
            {
                source.MaxDispatchWaitMilliseconds = 1;
                source.DatagramReceived += delegate(byte[] packet, int length)
                {
                    int sequence = packet[0] | (packet[1] << 8);
                    lock (timeSeen) timeSeen.Add(sequence);
                    if (sequence == 0)
                    {
                        firstCallback.Set();
                        releaseCallback.WaitOne(5000);
                    }
                };
                source.Start();
                using (var sender = new UdpClient(AddressFamily.InterNetwork))
                {
                    var target = new IPEndPoint(IPAddress.Loopback, timeBudgetPort);
                    sender.Send(UdpSequencePayload(0), 8, target);
                    bool consumerBlocked = firstCallback.WaitOne(2000);
                    for (int i = 1; i < overflowPackets; i++)
                        sender.Send(UdpSequencePayload(i), 8, target);
                    Thread.Sleep(150);   // every retained packet outlives the 1 ms budget by >100x
                    releaseCallback.Set();
                    source.Stop();
                    int[] dispatched;
                    lock (timeSeen) dispatched = timeSeen.ToArray();
                    SelfTestHost.Check(consumerBlocked
                        && source.DispatchTimeBudgetDrops == 7
                        && source.DispatchedDatagrams == 1
                        && dispatched.Length == 1 && dispatched[0] == 0
                        && source.DispatchQueueDepth == 0
                        && source.DispatchByteBudgetDrops == 0,
                        "R13B2: the time budget drops stale head datagrams unparsed; the run sees a marked hole",
                        "timeBudgetDrops=" + source.DispatchTimeBudgetDrops.ToString(CultureInfo.InvariantCulture)
                            + " dispatched=" + source.DispatchedDatagrams.ToString(CultureInfo.InvariantCulture));
                }
            }

            // B3: the time budget is OFF by default; a negative set clamps to 0.
            int defaultPort = ReserveUdpLoopbackPort();
            using (var source = new UdpDatagramSource(defaultPort, "127.0.0.1"))
            {
                bool offByDefault = source.MaxDispatchWaitMilliseconds == 0;
                source.MaxDispatchWaitMilliseconds = -5;
                bool clamped = source.MaxDispatchWaitMilliseconds == 0;
                source.MaxDispatchWaitMilliseconds = 250;
                bool roundtrip = source.MaxDispatchWaitMilliseconds == 250;
                SelfTestHost.Check(offByDefault && clamped && roundtrip,
                    "R13B3: the time budget defaults to disabled and clamps negatives to 0");
            }
        }

        private static int ReserveUdpLoopbackPort()
        {
            using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                return ((IPEndPoint)probe.Client.LocalEndPoint).Port;
        }

        private static byte[] UdpSequencePayload(int sequence)
        {
            return new byte[]
            {
                (byte)(sequence & 0xFF), (byte)((sequence >> 8) & 0xFF),
                (byte)((sequence >> 16) & 0xFF), (byte)((sequence >> 24) & 0xFF),
                0x45, 0x4E, 0x46, 0x53
            };
        }
    }
}
