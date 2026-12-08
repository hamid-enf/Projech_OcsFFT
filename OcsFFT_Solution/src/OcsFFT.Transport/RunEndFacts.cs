// =====================================================================
// ENF OcsFFT — Transport / RunEndFacts.cs
// ---------------------------------------------------------------------------
// Report remediation (A-5): the complete RUN_END field set. The old line
// printed produced/sent/dropped/dmaOverruns/adcOvr/adcDmaErr/pollGapMaxUs/
// stageHighWater/eosReceived/capacityFlag/reason/userInitiated-partial; the
// full report line additionally carries the wire and host loss accounting
// (three counter classes), the replay/hole accounting, the planar session
// accounting and the FastMetrics window statistics — every field the host
// could not read prints "unknown", never 0.
// =====================================================================
using System;
using System.Globalization;

namespace Enf.OcsFFT.Transport
{
    /// <summary>Everything the RUN_END line may carry. Null = "the host
    /// could not read this" → printed as "unknown". Triple(adc*) prints
    /// "v0,v1,v2" or "unknown".</summary>
    public sealed class RunEndFacts
    {
        // ---- headline (as before) ----
        public Enf.OcsFFT.Transport.AcquisitionStopReason Reason;
        public long DurationMs = -1L;
        public bool UserInitiated;

        public ulong? Produced, Sent, Dropped, DmaOverruns;
        public uint[] AdcOvr, AdcDmaErr;
        public uint? PollGapMaxUs, StageHighWater;
        public bool EosReceived;
        public bool CapacityFlag;

        // ---- wire / replay / host classes (§4.4 / A-3) ----
        public long? WireGaps;
        public bool WireDseqSaturated;
        public long? WireGarbage;
        public long? WireOverflowEvents;
        public long? WireAmbiguousDatagrams;
        public bool WireAmbiguousSaturated;
        public long? WireUnaccountedSamples;
        public bool WireUnaccountedKnown;
        public long? ReplayRequests, ReplayHolesFilled, ReplayFailures;
        public long? ReplayPendingHighWater, ReplaySpanHighWater;
        public long? DispatchDroppedDatagrams, DispatchDroppedBytes;
        public long? DispatchByteBudgetDrops, DispatchTimeBudgetDrops;
        public long? QueueHighWaterDatagrams, QueueHighWaterBytes;
        public long? HostOversizeDatagrams, HostForeignDatagrams;

        // ---- planar session accounting ----
        public long? PlanarFrames, PlanarSamples, PlanarRejected, PlanarClockRejected, PlanarFaults;
        public long? PlanarMissingSamples;
        public bool? PlanarIndexEstimated;
        public long? EpochBoundaryCount, EpochBoundaryDropped;

        // ---- FastMetrics window statistics (§5.1) ----
        public double? FastMetricsEwmaComputeMs, FastMetricsP99ComputeMs;
        public long? FastMetricsCompletedCycles;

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

        private static string D(double? v)
        {
            return v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value)
                ? v.Value.ToString("0.###", CultureInfo.InvariantCulture) : "unknown";
        }

        private static string Triple(uint[] v)
        {
            if (v == null || v.Length < 3) return "unknown";
            return v[0].ToString(CultureInfo.InvariantCulture)
                + "," + v[1].ToString(CultureInfo.InvariantCulture)
                + "," + v[2].ToString(CultureInfo.InvariantCulture);
        }

        private static string Sat(bool saturated, long? v)
        {
            return (saturated ? ">=" : "") + L(v);
        }

        /// <summary>The complete RUN_END v= sequence. Extension fields are
        /// appended after the established ones so existing log parsers keep
        /// the prefix they already understand.</summary>
        public string Format(string buildId)
        {
            string line = "RUN_END v=1 build=" + buildId
                + " reason=" + Reason.ToString()
                + " durationMs=" + DurationMs
                + " produced=" + U(Produced) + " sent=" + U(Sent) + " dropped=" + U(Dropped)
                + " dmaOverruns=" + U(DmaOverruns)
                + " adcOvr=" + Triple(AdcOvr) + " adcDmaErr=" + Triple(AdcDmaErr)
                + " pollGapMaxUs=" + (PollGapMaxUs.HasValue ? PollGapMaxUs.Value.ToString(CultureInfo.InvariantCulture) : "unknown")
                + " stageHighWater=" + (StageHighWater.HasValue ? StageHighWater.Value.ToString(CultureInfo.InvariantCulture) : "unknown")
                + " eosReceived=" + (EosReceived ? 1 : 0) + " capacityFlag=" + (CapacityFlag ? 1 : 0)
                + " userInitiated=" + (UserInitiated ? 1 : 0);
            line += " wireGaps=" + Sat(WireDseqSaturated, WireGaps)
                + " garbage=" + L(WireGarbage)
                + " overflow=" + L(WireOverflowEvents)
                + " ambiguousDseq=" + Sat(WireAmbiguousSaturated, WireAmbiguousDatagrams)
                + " unaccounted=" + (WireUnaccountedKnown ? L(WireUnaccountedSamples) : "unknown");
            line += " replayRequests=" + L(ReplayRequests)
                + " holesFilled=" + L(ReplayHolesFilled)
                + " replayFailures=" + L(ReplayFailures)
                + " replayPendingHigh=" + L(ReplayPendingHighWater)
                + " replaySpanHigh=" + L(ReplaySpanHighWater);
            line += " dispatchDrop=" + L(DispatchDroppedDatagrams) + "dg/" + L(DispatchDroppedBytes) + "B"
                + " byteBudgetDrops=" + L(DispatchByteBudgetDrops)
                + " timeBudgetDrops=" + L(DispatchTimeBudgetDrops)
                + " qhigh=" + L(QueueHighWaterDatagrams) + "dg/" + L(QueueHighWaterBytes) + "B"
                + " oversize=" + L(HostOversizeDatagrams)
                + " foreign=" + L(HostForeignDatagrams);
            line += " planarFrames=" + L(PlanarFrames)
                + " planarSamples=" + L(PlanarSamples)
                + " planarRejected=" + L(PlanarRejected)
                + " planarClockRejected=" + L(PlanarClockRejected)
                + " planarFaults=" + L(PlanarFaults)
                + " planarMissing=" + L(PlanarMissingSamples)
                + " planarIndexEstimated=" + (PlanarIndexEstimated.HasValue ? (PlanarIndexEstimated.Value ? "1" : "0") : "unknown");
            line += " epochs=" + L(EpochBoundaryCount)
                + " epochsDropped=" + L(EpochBoundaryDropped);
            line += " fmEwmaMs=" + D(FastMetricsEwmaComputeMs)
                + " fmP99Ms=" + D(FastMetricsP99ComputeMs)
                + " fmCycles=" + L(FastMetricsCompletedCycles);
            return line;
        }
    }
}
