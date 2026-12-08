// =====================================================================
// ENF OcsFFT — Core / Acquisition / PlaneBundleSnapshot.cs
// ---------------------------------------------------------------------------
// Report remediation (Phase 5, §5.3): ONE immutable bundle describing the
// per-plane measurement windows measured together, with provenance, so a
// consumer never has to re-derive coverage/discontinuity/rail state from
// three independent reads and risk tearing between them.
//
// Provenance law: the bundle names exactly what was read (store gap
// counters at creation time, per-channel window G ranges and coverage) and
// NEVER claims continuity it does not have. `Complete` is true only when
// every channel measured, none failed closed, and no window crossed a gap.
// =====================================================================
using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>One plane's window inside the bundle.</summary>
    public readonly struct PlaneBundleChannel
    {
        public readonly int ScopeChannel;
        public readonly long WindowStartG;
        public readonly long WindowEndG;
        public readonly long RawWindowSamples;
        public readonly long ValidSamples;
        public readonly bool HasDiscontinuity;
        public readonly bool ConditionedWindowUnavailable;
        public readonly PlanarMeasurementUnavailableReason UnavailableReason;
        public readonly bool IsClipped;
        public readonly long RailCodeHitCount;

        public PlaneBundleChannel(int scopeChannel, in PlanarMeasurementSnapshot snap)
        {
            ScopeChannel = scopeChannel;
            WindowStartG = snap.WindowStartG;
            WindowEndG = snap.WindowEndG;
            RawWindowSamples = snap.RawWindowSamples;
            ValidSamples = snap.ValidSamples;
            HasDiscontinuity = snap.HasDiscontinuity;
            ConditionedWindowUnavailable = snap.ConditionedWindowUnavailable;
            UnavailableReason = snap.UnavailableReason;
            IsClipped = snap.IsClipped;
            RailCodeHitCount = snap.RailCodeHitCount;
        }

        /// <summary>valid / raw for the window, or 0 when the window is empty.</summary>
        public double CoverageFraction
        {
            get { return RawWindowSamples > 0 ? (double)ValidSamples / RawWindowSamples : 0.0; }
        }
    }

    /// <summary>Immutable multi-plane measurement bundle with provenance.
    /// Built off-UI by the FastMetrics feed; published atomically.</summary>
    public sealed class PlaneBundleSnapshot
    {
        private readonly PlaneBundleChannel[] _channels;
        public readonly long CreatedUtcTicks;
        /// <summary>Gap-ledger counters captured at creation time.</summary>
        public readonly long GapEventsAtCreation;
        public readonly long GapMissingSamplesAtCreation;
        public readonly int ChannelCount;

        internal PlaneBundleSnapshot(PlaneBundleChannel[] channels, long createdUtcTicks,
            long gapEventsAtCreation, long gapMissingSamplesAtCreation)
        {
            _channels = channels ?? new PlaneBundleChannel[0];
            CreatedUtcTicks = createdUtcTicks;
            GapEventsAtCreation = gapEventsAtCreation;
            GapMissingSamplesAtCreation = gapMissingSamplesAtCreation;
            ChannelCount = _channels.Length;
        }

        public PlaneBundleChannel this[int index] { get { return _channels[index]; } }

        /// <summary>Every channel measured, none failed closed, none crossed a gap.</summary>
        public bool Complete
        {
            get
            {
                if (_channels.Length == 0) return false;
                for (int i = 0; i < _channels.Length; i++)
                {
                    PlaneBundleChannel c = _channels[i];
                    if (c.ConditionedWindowUnavailable || c.HasDiscontinuity) return false;
                }
                return true;
            }
        }

        /// <summary>Mean per-channel coverage across the bundle (0..1).</summary>
        public double MeanCoverage
        {
            get
            {
                if (_channels.Length == 0) return 0.0;
                double sum = 0.0;
                for (int i = 0; i < _channels.Length; i++) sum += _channels[i].CoverageFraction;
                return sum / _channels.Length;
            }
        }

        /// <summary>One invariant-culture provenance line for tooltips/log lines.</summary>
        public string ProvenanceLine
        {
            get
            {
                var sb = new StringBuilder(96);
                sb.Append("planes=").Append(ChannelCount.ToString(CultureInfo.InvariantCulture));
                sb.Append(" gaps=").Append(GapEventsAtCreation.ToString(CultureInfo.InvariantCulture));
                sb.Append(" missing=").Append(GapMissingSamplesAtCreation.ToString(CultureInfo.InvariantCulture));
                sb.Append(" coverage=").Append(MeanCoverage.ToString("0.###", CultureInfo.InvariantCulture));
                sb.Append(Complete ? " complete=1" : " complete=0");
                for (int i = 0; i < _channels.Length; i++)
                {
                    PlaneBundleChannel c = _channels[i];
                    sb.Append(" ch").Append((c.ScopeChannel + 1).ToString(CultureInfo.InvariantCulture))
                      .Append(":valid=").Append(c.ValidSamples.ToString(CultureInfo.InvariantCulture))
                      .Append("/").Append(c.RawWindowSamples.ToString(CultureInfo.InvariantCulture));
                    if (c.HasDiscontinuity) sb.Append(":discontinuous");
                    if (c.ConditionedWindowUnavailable)
                        sb.Append(":unavailable=").Append(c.UnavailableReason.ToString());
                    if (c.IsClipped) sb.Append(":rail");
                }
                return sb.ToString();
            }
        }
    }
}
