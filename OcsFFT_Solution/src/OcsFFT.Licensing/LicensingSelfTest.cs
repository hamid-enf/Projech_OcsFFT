// =====================================================================
// ENF OcsFFT — Licensing / LicensingSelfTest.cs
// ---------------------------------------------------------------------------
// R113 (E2.2): the acquisition-policy decision table, mirror-derived (the
// Python mirror ran BEFORE this suite and caught one expectation of its
// own: a trigger against a NON-trigger device is a DEVICE-level refusal —
// rule 2 fires before the edition gate ever can; the same class as catch
// #16). Registered into Core's self-test via SelfTestHost.RegisterExternal —
// the App composes the two assemblies; Core never references Licensing.
// =====================================================================

using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Licensing
{
    public static class LicensingSelfTest
    {
        public static void Run()
        {
            SelfTestHost.Section("Licensing/acquisition policy (E2.2)");

            DeviceCapabilities sim = SimCaps(false);
            DeviceCapabilities simWithTrigger = SimCaps(true);
            DeviceCapabilities simDigital = DigitalCaps();
            DeviceCapabilities fileCaps = FileCaps();

            // ---- licensed streaming ---------------------------------------
            SelfTestHost.Check(AcquisitionPolicy.Check(Edition.Pro, sim,
                Request(100000.0, "CH1", "CH2")).Allowed,
                "Pro: 2-channel live streaming at 100 kS/s is allowed");
            SelfTestHost.Check(AcquisitionPolicy.Check(Edition.Pro, sim,
                Request(2000000.0, "CH1")).Allowed,
                "Pro: 2 MS/s is allowed (high-speed capture rides the Pro set)");
            SelfTestHost.Check(AcquisitionPolicy.Check(Edition.Enterprise, sim,
                Request(2000000.0, "CH1", "CH2")).Allowed,
                "Enterprise == Pro at the acquisition seam");

            // ---- the free live limits --------------------------------------
            PolicyDecision freeOne = AcquisitionPolicy.Check(Edition.Free, sim, Request(100000.0, "CH1"));
            PolicyDecision freeTwo = AcquisitionPolicy.Check(Edition.Free, sim, Request(100000.0, "CH1", "CH2"));
            SelfTestHost.Check(freeOne.Allowed && freeTwo.Allowed,
                "Free: live streaming within the limits is allowed (1 and 2 channels at 100 kS/s)");
            PolicyDecision freeThree = AcquisitionPolicy.Check(Edition.Free, sim,
                Request(100000.0, "CH1", "CH2", "CH3"));
            SelfTestHost.Check(!freeThree.Allowed && freeThree.FeatureNeeded == FeatureId.DeviceStreaming
                && freeThree.Reason.Contains("2 live channels"),
                "Free: the 3rd live channel is denied — the reason carries the exact limit and the feature",
                freeThree.Reason);
            PolicyDecision freeFast = AcquisitionPolicy.Check(Edition.Free, sim, Request(1000000.0, "CH1"));
            SelfTestHost.Check(!freeFast.Allowed && freeFast.FeatureNeeded == FeatureId.DeviceStreaming
                && freeFast.Reason.Contains("100000"),
                "Free: 1 MS/s live is denied by the free rate limit (the channel rule fires first — documented order)",
                freeFast.Reason);

            // ---- R669 (B-10): the rate LADDER, not one rung ----------------
            SelfTestHost.Check(AcquisitionPolicy.RateLadderIsCoherent(),
                "R669 (B-10): the free ceiling sits at or below the high-speed threshold "
                + "— the relationship the old comment asserted and nothing enforced");
            // exactly at the threshold: DeviceStreaming alone is still enough
            PolicyDecision freeAtThreshold = AcquisitionPolicy.Check(Edition.Free, sim,
                Request(AcquisitionPolicy.HighSpeedThresholdHz, "CH1"));
            SelfTestHost.Check(!freeAtThreshold.Allowed
                && freeAtThreshold.FeatureNeeded == FeatureId.DeviceStreaming,
                "R669 (B-10): at the threshold the free denial still names device streaming only",
                freeAtThreshold.Reason);
            // above it: TWO features are missing and the denial says so
            PolicyDecision freeAboveThreshold = AcquisitionPolicy.Check(Edition.Free, sim,
                Request(2000000.0, "CH1"));
            SelfTestHost.Check(!freeAboveThreshold.Allowed
                && freeAboveThreshold.FeatureNeeded == FeatureId.HighSpeedCapture
                && freeAboveThreshold.Reason.Contains("high-speed-capture"),
                "R669 (B-10): above the threshold the free denial names the SECOND paywall too "
                + "— it used to promise that device streaming 'unlocks the full device' at any rate",
                freeAboveThreshold.Reason);

            // ---- feature gates ----------------------------------------------
            PolicyDecision freeDigital = AcquisitionPolicy.Check(Edition.Free, simDigital,
                Request(100000.0, "SPI"));
            SelfTestHost.Check(!freeDigital.Allowed && freeDigital.FeatureNeeded == FeatureId.LogicAnalyzer,
                "Free: a digital lane group is denied — the logic-analyzer feature");
            PolicyDecision freeTriggerDevice = AcquisitionPolicy.Check(Edition.Free, sim,
                TriggeredRequest(100000.0, "CH1"));
            SelfTestHost.Check(!freeTriggerDevice.Allowed && freeTriggerDevice.FeatureNeeded == null
                && freeTriggerDevice.Reason.Contains("does not support triggering"),
                "layer honesty: a trigger against a NON-trigger device is a DEVICE refusal (FeatureNeeded null — nothing to sell)",
                freeTriggerDevice.Reason);
            PolicyDecision freeTriggerEdition = AcquisitionPolicy.Check(Edition.Free, simWithTrigger,
                TriggeredRequest(100000.0, "CH1"));
            SelfTestHost.Check(!freeTriggerEdition.Allowed
                && freeTriggerEdition.FeatureNeeded == FeatureId.ScopeAdvancedTriggers,
                "Free: a trigger against a trigger-capable device needs the advanced-triggers feature");
            SelfTestHost.Check(AcquisitionPolicy.Check(Edition.Pro, simDigital,
                Request(2000000.0, "CH1", "SPI")).Allowed,
                "Pro: digital at 2 MS/s is allowed (logic analyzer + high speed both in the set)");

            // ---- replay is free (the A5 golden) -----------------------------
            // R113b (catch #17): the first golden "proved" no gating by asking
            // for 10 MS/s across a 10 k/100 k file — and DEVICE truth refused
            // it, correctly. Replay freedom is EDITION freedom, not physics
            // freedom: Free gets every channel the file holds, at the file's
            // REAL rates; a request that lies about rates is still refused.
            PolicyDecision replayAnalog = AcquisitionPolicy.Check(Edition.Free, fileCaps,
                Request(10000.0, "CH_A", "CH_B"));
            PolicyDecision replayDigital = AcquisitionPolicy.Check(Edition.Free, fileCaps,
                Request(100000.0, "SPI"));
            SelfTestHost.Check(replayAnalog.Allowed && replayDigital.Allowed,
                "A5: file replay is never edition-gated (Free gets the whole file — analog pair and digital group, at their real rates)");
            PolicyDecision replayIncoherent = AcquisitionPolicy.Check(Edition.Free, fileCaps,
                Request(10000000.0, "CH_A", "CH_B", "SPI"));
            SelfTestHost.Check(!replayIncoherent.Allowed && replayIncoherent.FeatureNeeded == null,
                "layer honesty on replay: an incoherent rate is a DEVICE refusal (FeatureNeeded null) — replay freedom is edition freedom, not physics freedom",
                replayIncoherent.Reason);

            // ---- device truth passes through --------------------------------
            PolicyDecision unknownChannel = AcquisitionPolicy.Check(Edition.Pro, sim,
                Request(1000.0, "NOPE"));
            SelfTestHost.Check(!unknownChannel.Allowed && unknownChannel.FeatureNeeded == null
                && unknownChannel.Reason.Contains("Unknown channel"),
                "device truth first: an unknown channel passes the device refusal through (no feature attached)");

            // ---- unknown edition falls back to Free --------------------------
            PolicyDecision unknownEdition = AcquisitionPolicy.Check(Edition.Unknown, sim,
                Request(100000.0, "CH1", "CH2", "CH3"));
            SelfTestHost.Check(!unknownEdition.Allowed
                && unknownEdition.FeatureNeeded == FeatureId.DeviceStreaming,
                "an unknown edition is treated as Free (the LicenseManager fallback semantics)");

            // ---- defensive ----------------------------------------------------
            SelfTestHost.Check(!AcquisitionPolicy.Check(Edition.Pro, null, Request(1000.0, "CH1")).Allowed
                && !AcquisitionPolicy.Check(Edition.Pro, sim, null).Allowed,
                "null capabilities or request is an honest denial");
        }

        private static DeviceCapabilities SimCaps(bool supportsTrigger)
        {
            var caps = new DeviceCapabilities
            {
                DeviceId = "sim:policy",
                Model = "policy sim",
                SupportsTrigger = supportsTrigger
            };
            for (int i = 1; i <= 4; i++)
            {
                caps.Channels.Add(new DeviceChannel
                {
                    Id = "CH" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Name = "CH" + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    MinRateHz = 1,
                    MaxRateHz = 10000000
                });
            }
            return caps;
        }

        private static DeviceCapabilities DigitalCaps()
        {
            var caps = new DeviceCapabilities { DeviceId = "sim:digital", Model = "policy digital" };
            // R113b (catch #17): the SPI group MUST declare its rate bounds —
            // DeviceChannel defaults to 1..1 Hz, so the first build's requests
            // were refused by DEVICE truth (rule 2) before the edition gates
            // ever ran. The product was right; the fixture was not.
            caps.Channels.Add(new DeviceChannel { Id = "CH1", Name = "CH1", MinRateHz = 1, MaxRateHz = 10000000 });
            caps.Channels.Add(new DeviceChannel
            {
                Id = "SPI", Name = "SPI", Digital = true, LaneCount = 8,
                MinRateHz = 1, MaxRateHz = 10000000
            });
            return caps;
        }

        private static DeviceCapabilities FileCaps()
        {
            var caps = new DeviceCapabilities { DeviceId = "file:x", Model = "replay", IsReplayOnly = true };
            caps.Channels.Add(new DeviceChannel { Id = "CH_A", Name = "CH_A", MinRateHz = 10000, MaxRateHz = 10000 });
            caps.Channels.Add(new DeviceChannel { Id = "CH_B", Name = "CH_B", MinRateHz = 10000, MaxRateHz = 10000 });
            caps.Channels.Add(new DeviceChannel { Id = "SPI", Name = "SPI", Digital = true, LaneCount = 8, MinRateHz = 100000, MaxRateHz = 100000 });
            return caps;
        }

        private static AcquisitionRequest Request(double rate, params string[] channels)
        {
            var request = new AcquisitionRequest { SampleRateHz = rate };
            foreach (string channel in channels)
            {
                request.Channels.Add(new ChannelRequest { ChannelId = channel });
            }
            return request;
        }

        private static AcquisitionRequest TriggeredRequest(double rate, string channel)
        {
            AcquisitionRequest request = Request(rate, channel);
            request.Trigger = new TriggerRequest { Mode = "edge", ChannelId = channel, Level = 0.5 };
            return request;
        }
    }
}
