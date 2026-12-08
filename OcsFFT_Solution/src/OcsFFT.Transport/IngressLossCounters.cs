// =====================================================================
// ENF OcsFFT — Transport / IngressLossCounters.cs
// ---------------------------------------------------------------------------
// Report remediation (A-3): the THREE loss-counter classes, one per origin,
// printed as one line and carried verbatim into RUN_END. No class may be
// folded into another — board-reported loss says nothing about host ingress,
// host drops say nothing about the wire, replay failures say nothing about
// either. A nullable field prints "unknown"; it is never printed as 0.
//
//   BoardReported  — counters the BOARD itself reported (STOP finals /
//                    END_OF_SESSION / STATS): samples lost before the wire.
//   HostIngress    — counters THIS HOST produced in its receive path:
//                    socket reads, foreign senders, oversize datagrams,
//                    dispatch-queue drops (count/byte/time budget), receive
//                    errors, invoke-callback faults.
//   WireRecovery   — counters about the ordered ENFS wire itself: dseq gaps,
//                    replay requests/failures/holes-filled, ambiguous order,
//                    ambiguous saturation, unaccounted samples (or unknown).
// =====================================================================
using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Transport
{
    /// <summary>Immutable 3-class loss accounting for one run (or one census
    /// interval). Nullable members mean "the host could not read it".</summary>
    public readonly struct IngressLossReport
    {
        // ---- BoardReported ----
        public readonly ulong? BoardDroppedSamples;
        public readonly ulong? BoardDmaOverruns;
        public readonly ulong? BoardOverflowEvents;

        // ---- HostIngress ----
        public readonly long? HostQueueDroppedDatagrams;
        public readonly long? HostQueueDroppedBytes;
        public readonly long? HostByteBudgetDrops;
        public readonly long? HostTimeBudgetDrops;
        public readonly long? HostOversizeDatagrams;
        public readonly long? HostForeignDatagrams;
        public readonly int? HostReceiveErrors;
        public readonly long? HostCallbackFaults;

        // ---- WireRecovery ----
        public readonly long? WireDseqGaps;
        public readonly bool WireDseqGapsSaturated;
        public readonly long? WireReplayRequests;
        public readonly long? WireReplayHolesFilled;
        public readonly long? WireReplayFailures;
        public readonly long? WireAmbiguousDatagrams;
        public readonly bool WireAmbiguousSaturated;
        public readonly long? WireUnaccountedSamples;
        public readonly bool WireUnaccountedKnown;

        public IngressLossReport(
            ulong? boardDroppedSamples, ulong? boardDmaOverruns, ulong? boardOverflowEvents,
            long? hostQueueDroppedDatagrams, long? hostQueueDroppedBytes,
            long? hostByteBudgetDrops, long? hostTimeBudgetDrops,
            long? hostOversizeDatagrams, long? hostForeignDatagrams,
            int? hostReceiveErrors, long? hostCallbackFaults,
            long? wireDseqGaps, bool wireDseqGapsSaturated,
            long? wireReplayRequests, long? wireReplayHolesFilled, long? wireReplayFailures,
            long? wireAmbiguousDatagrams, bool wireAmbiguousSaturated,
            long? wireUnaccountedSamples, bool wireUnaccountedKnown)
        {
            BoardDroppedSamples = boardDroppedSamples;
            BoardDmaOverruns = boardDmaOverruns;
            BoardOverflowEvents = boardOverflowEvents;
            HostQueueDroppedDatagrams = hostQueueDroppedDatagrams;
            HostQueueDroppedBytes = hostQueueDroppedBytes;
            HostByteBudgetDrops = hostByteBudgetDrops;
            HostTimeBudgetDrops = hostTimeBudgetDrops;
            HostOversizeDatagrams = hostOversizeDatagrams;
            HostForeignDatagrams = hostForeignDatagrams;
            HostReceiveErrors = hostReceiveErrors;
            HostCallbackFaults = hostCallbackFaults;
            WireDseqGaps = wireDseqGaps;
            WireDseqGapsSaturated = wireDseqGapsSaturated;
            WireReplayRequests = wireReplayRequests;
            WireReplayHolesFilled = wireReplayHolesFilled;
            WireReplayFailures = wireReplayFailures;
            WireAmbiguousDatagrams = wireAmbiguousDatagrams;
            WireAmbiguousSaturated = wireAmbiguousSaturated;
            WireUnaccountedSamples = wireUnaccountedSamples;
            WireUnaccountedKnown = wireUnaccountedKnown;
        }

        private static string U(ulong? v)
        {
            return v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "unknown";
        }

        private static string L(long? v)
        {
            return v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "unknown";
        }

        private static string I(int? v)
        {
            return v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "unknown";
        }

        private static string Sat(bool saturated, long? v)
        {
            return (saturated ? ">=" : "") + L(v);
        }

        /// <summary>One invariant-culture line. Safe for logs and RUN_END.</summary>
        public string FormatCompact()
        {
            var sb = new StringBuilder(192);
            sb.Append("ingress");
            sb.Append(" board=drop:").Append(U(BoardDroppedSamples))
              .Append("/dmaOvf:").Append(U(BoardDmaOverruns))
              .Append("/ovf:").Append(U(BoardOverflowEvents));
            sb.Append(" host=qdrop:").Append(L(HostQueueDroppedDatagrams))
              .Append("dg/").Append(L(HostQueueDroppedBytes)).Append("B")
              .Append("/budgetB:").Append(L(HostByteBudgetDrops))
              .Append("/budgetT:").Append(L(HostTimeBudgetDrops))
              .Append("/oversize:").Append(L(HostOversizeDatagrams))
              .Append("/foreign:").Append(L(HostForeignDatagrams))
              .Append("/rxerr:").Append(I(HostReceiveErrors))
              .Append("/cbFaults:").Append(L(HostCallbackFaults));
            sb.Append(" wire=gaps:").Append(Sat(WireDseqGapsSaturated, WireDseqGaps))
              .Append("/replayReq:").Append(L(WireReplayRequests))
              .Append("/holesFilled:").Append(L(WireReplayHolesFilled))
              .Append("/replayFail:").Append(L(WireReplayFailures))
              .Append("/ambig:").Append(Sat(WireAmbiguousSaturated, WireAmbiguousDatagrams))
              .Append("/unaccounted:").Append(WireUnaccountedKnown ? L(WireUnaccountedSamples) : "unknown");
            return sb.ToString();
        }
    }
}
