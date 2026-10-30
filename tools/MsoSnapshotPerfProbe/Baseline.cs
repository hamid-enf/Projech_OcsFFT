// Frozen from MixedSignalWindow.xaml.cs at ac1acdf219da9fe1dd1da4e611004c78f649eb3e.
// Same real hub; synthetic feeds only. Do not edit this historical method.
using System;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Signals;
internal static partial class SnapshotBenchMethods
{
internal static bool Baseline(int maxSamples, out double[][] analog, out double sampleRateHz,
            out string refusal)
        {
            analog = null;
            sampleRateHz = 0.0;
            refusal = null;
            if (maxSamples <= 0)
            {
                refusal = "Scope Tap snapshot depth must be positive.";
                return false;
            }
            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null) return false;
            if (!MsoDepthPlanner.IsPositiveFinite(header.SampleRateHz))
            {
                // The initial hub header (id 0, rate 0) simply means no run.
                // A malformed advertised run must not become a digital-only view.
                if (header.RunId != 0 || header.SampleRateHz != 0.0)
                    refusal = "Scope Tap sample rate must be positive and finite.";
                return false;
            }

            // Keep each physical channel at its original slot. MixedCapture
            // currently cannot represent gaps between analog channel numbers.
            int chLimit = ScopeTapHub.Channels.Length;
            var slots = new double[chLimit][];
            // Do not silently ignore a future hub with more physical slots.
            if (chLimit > MixedCapture.MaxAnalogChannels)
                return MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal);
            // SnapshotLatest cannot return more than one ring's capacity.
            // Do not allocate millions of doubles per channel to ask for it.
            int snapshotCapacity = Math.Min(maxSamples, ScopeTapChannel.RingCapacity);
            long firstEnd = -1;
            bool differentEnds = false;
            long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
            var snapshotVersions = new long[chLimit];
            bool triggered = string.Equals(header.Mode, "triggered", StringComparison.Ordinal);
            object firstWindowId = null;
            for (int c = 0; c < chLimit; c++)
            {
                var buf = new double[snapshotCapacity];
                long endWritten;
                bool identityMismatch;
                object windowId;
                int got = ScopeTapHub.Channels[c].SnapshotLatestForMso(buf, header,
                    out endWritten, out identityMismatch, out windowId, out snapshotVersions[c]);
                if (identityMismatch)
                {
                    refusal = "Scope Tap run or observed feed provenance changed or was unverified; wait for a consistent new capture.";
                    return false;
                }
                if (got > 0)
                {
                    if (triggered)
                    {
                        if (windowId == null || (firstWindowId != null
                            && !object.ReferenceEquals(firstWindowId, windowId)))
                        {
                            refusal = "Scope Tap channels belong to different triggered windows; wait and retry.";
                            return false;
                        }
                        firstWindowId = windowId;
                    }
                    if (firstEnd < 0) firstEnd = endWritten;
                    else if (endWritten != firstEnd) differentEnds = true;
                    if (got < buf.Length)
                    {
                        var trimmed = new double[got];
                        Array.Copy(buf, 0, trimmed, 0, got);
                        slots[c] = trimmed;
                    }
                    else
                    {
                        slots[c] = buf;
                    }
                }
            }
            // Every header update creates a new immutable object. A change
            // while copying channels is refused, even if each copy was safe.
            if (!object.ReferenceEquals(header, ScopeTapHub.Current))
            {
                refusal = "Scope Tap header changed during snapshot; wait and retry.";
                return false;
            }
            if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
            {
                refusal = "Scope Tap subscription changed during snapshot; wait and retry.";
                return false;
            }
            // Each channel is locked separately. Revalidate every slot,
            // including empty ones, after all copies: this establishes a
            // common instant at which the copied ring states coexisted.
            // It is a conservative software observation, not a shared clock.
            for (int c = 0; c < chLimit; c++)
            {
                if (!ScopeTapHub.Channels[c].IsMsoSnapshotCurrent(snapshotVersions[c]))
                {
                    refusal = "Scope Tap channel state changed during snapshot; wait and retry.";
                    return false;
                }
            }
            // Either global identity may change while the channel stamps are
            // being checked. Recheck both after the last channel gate.
            if (!object.ReferenceEquals(header, ScopeTapHub.Current))
            {
                refusal = "Scope Tap header changed during snapshot; wait and retry.";
                return false;
            }
            if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
            {
                refusal = "Scope Tap subscription changed during snapshot; wait and retry.";
                return false;
            }
            if (!MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal)) return false;
            if (differentEnds)
            {
                analog = null;
                refusal = "Scope Tap channel feed positions differ; relative channel alignment is unknown.";
                return false;
            }
            sampleRateHz = header.SampleRateHz;
            return true;
        }
}
