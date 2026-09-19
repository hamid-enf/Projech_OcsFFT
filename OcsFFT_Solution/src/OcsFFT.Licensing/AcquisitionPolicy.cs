// =====================================================================
// ENF OcsFFT — Licensing / AcquisitionPolicy.cs
// ---------------------------------------------------------------------------
// Epoch 2.2 (R113): the multi-SKU seam — what the DEVICE offers (Core
// DeviceCapabilities) meets what the EDITION licenses. The decision order
// is the contract (each rule documented where it fires):
//
//   1. null arguments          -> denial (defensive);
//   2. device truth FIRST      -> request.Validate(caps) denials pass
//                                  through with FeatureNeeded = null (a
//                                  device-level refusal is not an upsell —
//                                  the catch-#16 class: the layers stay
//                                  honest about WHO refused);
//   3. replay (IsReplayOnly)   -> ALLOW, always: file analysis is the free
//                                  on-ramp (A5) — no edition gates at the
//                                  acquisition layer;
//   4. triggers                -> requires ScopeAdvancedTriggers (only
//                                  reachable on a trigger-capable device —
//                                  until 2.5 the device itself refuses
//                                  first, rule 2);
//   5. digital groups          -> requires LogicAnalyzer;
//   6. DeviceStreaming edition -> allow; >1 MS/s additionally requires
//                                  HighSpeedCapture;
//   7. free live limits        -> channel count, then rate (documented
//                                  order), each denial carrying the exact
//                                  limit and the feature that lifts it.
//
// The policy is a PURE function of (Edition, capabilities, request) — the
// dev master-switch (LicenseManager.DevUnlockAll) acts one level up, by
// raising the EffectiveEdition, never by bypassing this seam.
// =====================================================================

using System.Globalization;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Licensing
{
    /// <summary>One policy verdict. FeatureNeeded tells the UI what a
    /// denial would unlock (null = a device-level refusal, nothing to
    /// sell). Decisions are self-describing for logs and dialogs.</summary>
    public sealed class PolicyDecision
    {
        public bool Allowed;
        public string Reason = "";
        /// <summary>The feature whose absence caused the denial, if any.</summary>
        public FeatureId? FeatureNeeded;

        public static PolicyDecision Allow(string reason)
        {
            return new PolicyDecision { Allowed = true, Reason = reason };
        }

        public static PolicyDecision Deny(string reason, FeatureId? feature)
        {
            return new PolicyDecision { Allowed = false, Reason = reason, FeatureNeeded = feature };
        }
    }

    public static class AcquisitionPolicy
    {
        /// <summary>The free-tier live-rate ceiling (mirrors FreeLimits —
        /// kept as a private copy so the reasons stay in sync).</summary>
        private const double HighSpeedThresholdHz = 1000000.0;

        public static PolicyDecision Check(Edition edition, DeviceCapabilities caps, AcquisitionRequest request)
        {
            if (caps == null || request == null)
            {
                return PolicyDecision.Deny("Capabilities and request are both required for a policy decision.", null);
            }

            // rule 2: device truth first
            string deviceProblem = request.Validate(caps);
            if (deviceProblem != null)
            {
                return PolicyDecision.Deny(deviceProblem, null);
            }

            // rule 3: replay is free (A5)
            if (caps.IsReplayOnly)
            {
                return PolicyDecision.Allow("replay — the offline analysis suite is free (A5)");
            }

            // rule 4: triggers are an advanced feature
            if (request.Trigger != null && request.Trigger.Mode != null && request.Trigger.Mode != "none")
            {
                if (!EditionFeatures.Contains(edition, FeatureId.ScopeAdvancedTriggers))
                {
                    return PolicyDecision.Deny(
                        "Triggered acquisition requires the advanced-triggers feature.",
                        FeatureId.ScopeAdvancedTriggers);
                }
            }

            // rule 5: digital groups ride the logic-analyzer feature
            foreach (ChannelRequest channelRequest in request.Channels)
            {
                DeviceChannel channel = caps.FindChannel(channelRequest.ChannelId);
                if (channel != null && channel.Digital
                    && !EditionFeatures.Contains(edition, FeatureId.LogicAnalyzer))
                {
                    return PolicyDecision.Deny(
                        "Digital channel groups require the logic-analyzer feature.",
                        FeatureId.LogicAnalyzer);
                }
            }

            // rule 6: licensed streaming
            if (EditionFeatures.Contains(edition, FeatureId.DeviceStreaming))
            {
                if (request.SampleRateHz > HighSpeedThresholdHz
                    && !EditionFeatures.Contains(edition, FeatureId.HighSpeedCapture))
                {
                    return PolicyDecision.Deny(
                        "Rates above 1 MS/s require the high-speed-capture feature.",
                        FeatureId.HighSpeedCapture);
                }
                return PolicyDecision.Allow("licensed device streaming");
            }

            // rule 7: the free live limits (channel count first — the
            // documented order; both denials carry the exact limit)
            if (request.Channels.Count > FreeLimits.LiveChannels)
            {
                return PolicyDecision.Deny("The free edition streams up to "
                    + FreeLimits.LiveChannels.ToString(CultureInfo.InvariantCulture)
                    + " live channels (requested "
                    + request.Channels.Count.ToString(CultureInfo.InvariantCulture)
                    + ") — device streaming unlocks the full device.",
                    FeatureId.DeviceStreaming);
            }
            if (request.SampleRateHz > FreeLimits.LiveSampleRateHz)
            {
                return PolicyDecision.Deny("The free edition streams up to "
                    + FreeLimits.LiveSampleRateHz.ToString("0.#", CultureInfo.InvariantCulture)
                    + " Hz live (requested "
                    + request.SampleRateHz.ToString("0.#", CultureInfo.InvariantCulture)
                    + " Hz) — device streaming unlocks the full device.",
                    FeatureId.DeviceStreaming);
            }
            return PolicyDecision.Allow("free live streaming within the free limits");
        }
    }
}
