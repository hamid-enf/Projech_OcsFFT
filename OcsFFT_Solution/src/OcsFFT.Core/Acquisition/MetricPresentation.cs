// =====================================================================
// ENF OcsFFT — Core / Acquisition / MetricPresentation.cs
// ---------------------------------------------------------------------------
// Report remediation (Phase 7, §7): the typed status hierarchy for every
// per-channel metric cell. The old panel logic encoded these states inline
// (a null snapshot path, a PartialWindowCoverage tooltip string, a
// StaleDataGap tooltip string, an unavailable branch) with no name for the
// state itself. This file gives the state a name.
//
//   ChannelValueStatus — what the cell is showing:
//     Valid                complete-window measurement, shown undimmed
//     PartialWindowCoverage gap-aware measurement (gap samples excluded),
//                          shown dimmed with coverage provenance — never a
//                          complete-window read
//     StaleDataGap         refused window; the last complete window (<2 s
//                          old) is held and shown dimmed — not a live read
//     Unavailable          the feed owns the row but cannot measure (reason
//                          names it); cells print the em dash or reason text
//     Waiting              the feed does not own the row yet / no snapshot
//     Faulted              the feeder faulted; fail closed, never a number
//
//   MetricPresentation — the cell's whole story in one immutable value:
//   status + reason code + coverage + rail flag + the exact tooltip/status
//   strings the panel prints. Tooltips are built HERE so the panel cannot
//   drift from the status law.
//
// Invariants (unchanged from the A-4 law):
//   * No fake/interpolated precision on discontinuous windows.
//   * True unavailability still fails closed.
//   * Rail hits are digital endpoint codes, never "clipping proven".
// =====================================================================
using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Acquisition
{
    public enum ChannelValueStatus : byte
    {
        Valid = 0,
        PartialWindowCoverage = 1,
        StaleDataGap = 2,
        Unavailable = 3,
        Waiting = 4,
        Faulted = 5
    }

    public readonly struct MetricPresentation
    {
        public readonly ChannelValueStatus Status;
        /// <summary>Reason code (the PlanarMeasurementUnavailableReason name) or null for Valid/Waiting.</summary>
        public readonly string ReasonCode;
        public readonly long ValidSamples;
        public readonly long RawWindowSamples;
        /// <summary>Digital endpoint-code saturation observed in the window (not an analog-clip verdict).</summary>
        public readonly bool IsClipped;

        private MetricPresentation(ChannelValueStatus status, string reasonCode,
            long validSamples, long rawWindowSamples, bool isClipped)
        {
            Status = status;
            ReasonCode = reasonCode;
            ValidSamples = validSamples;
            RawWindowSamples = rawWindowSamples;
            IsClipped = isClipped;
        }

        public bool IsLivePartial { get { return Status == ChannelValueStatus.PartialWindowCoverage; } }
        public bool IsHeldStale { get { return Status == ChannelValueStatus.StaleDataGap; } }
        public bool IsFailClosed { get { return Status == ChannelValueStatus.Unavailable
            || Status == ChannelValueStatus.Faulted; } }
        public bool Dimmed { get { return IsLivePartial || IsHeldStale; } }

        public double CoverageFraction
        {
            get { return RawWindowSamples > 0 ? (double)ValidSamples / RawWindowSamples : 0.0; }
        }

        public static MetricPresentation Waiting()
        {
            return new MetricPresentation(ChannelValueStatus.Waiting, null, 0L, 0L, false);
        }

        public static MetricPresentation Faulted(string reasonCode)
        {
            return new MetricPresentation(ChannelValueStatus.Faulted, reasonCode ?? "unknown", 0L, 0L, false);
        }

        /// <summary>The feed owns the row and cannot measure; the em-dash branch.</summary>
        public static MetricPresentation Unavailable(in PlanarMeasurementSnapshot snap)
        {
            return new MetricPresentation(ChannelValueStatus.Unavailable,
                snap.UnavailableReason.ToString(), snap.ValidSamples, snap.RawWindowSamples, snap.IsClipped);
        }

        /// <summary>Gap-aware live read: values time/measured on valid samples only, dimmed.</summary>
        public static MetricPresentation Partial(in PlanarMeasurementSnapshot snap)
        {
            return new MetricPresentation(ChannelValueStatus.PartialWindowCoverage,
                DiscontinuousReasonCode(snap), snap.ValidSamples, snap.RawWindowSamples, snap.IsClipped);
        }

        /// <summary>Refused window; the held complete window (&lt;2 s old) is shown.</summary>
        public static MetricPresentation Stale(in PlanarMeasurementSnapshot snap, string refusalReason)
        {
            return new MetricPresentation(ChannelValueStatus.StaleDataGap,
                string.IsNullOrEmpty(refusalReason) ? "unknown" : refusalReason,
                snap.ValidSamples, snap.RawWindowSamples, snap.IsClipped);
        }

        public static MetricPresentation Valid(in PlanarMeasurementSnapshot snap)
        {
            return new MetricPresentation(ChannelValueStatus.Valid, null,
                snap.ValidSamples, snap.RawWindowSamples, snap.IsClipped);
        }

        private static string DiscontinuousReasonCode(in PlanarMeasurementSnapshot snap)
        {
            // Partial means HasDiscontinuity with the window NOT refused; the
            // reason code still names the discontinuity for the tooltip.
            return snap.UnavailableReason != PlanarMeasurementUnavailableReason.None
                ? snap.UnavailableReason.ToString()
                : "DiscontinuousWindow";
        }

        /// <summary>status=PartialWindowCoverage valid=../.. (..%) tooltip — the exact panel string.</summary>
        public string PartialTooltip
        {
            get
            {
                long raw = RawWindowSamples;
                double pct = raw > 0 ? 100.0 * ValidSamples / raw : 0.0;
                return "status=PartialWindowCoverage valid="
                    + ValidSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + "/" + raw.ToString("N0", CultureInfo.InvariantCulture)
                    + " (" + pct.ToString("0.###", CultureInfo.InvariantCulture) + "%): gap samples excluded; frequency/duty time only the contiguous tail after the last gap. Live, not complete-window. See FastMetrics diagnostics in the log.";
            }
        }

        /// <summary>status=StaleDataGap reason=.. tooltip — the exact panel string.</summary>
        public string StaleTooltip
        {
            get
            {
                return "status=StaleDataGap reason="
                    + (ReasonCode ?? "unknown")
                    + ": last complete window was under 2 s ago; this window was unavailable. Frozen measurement, not a live read — see FastMetrics diagnostics in the log.";
            }
        }

        /// <summary>Measurement-unavailable reason line — the exact panel string.</summary>
        public string UnavailableTooltip
        {
            get
            {
                return "Measurement unavailable: "
                    + (ReasonCode ?? "unknown")
                    + "; raw window " + RawWindowSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples. See FastMetrics diagnostics in the log.";
            }
        }

        /// <summary>Short status marker used in cell text where a reason is printed (cell 0).</summary>
        public string UnavailableStatusText
        {
            get
            {
                return ReasonCode == DiscontinuousReasonName
                    ? "Data gap" : "Unavailable";
            }
        }

        private const string DiscontinuousReasonName = "DiscontinuousWindow";
    }
}
