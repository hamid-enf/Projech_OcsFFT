using System;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Signals;

// Real ScopeTapHub with synthetic inputs. The stamps are local software
// versions, not physical time, cross-channel synchronization or loss proof.
internal static class SnapshotRevisionChecks
{
    private static int passed, failed;
    private static void Check(bool ok, string name)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("  [FAIL] snapshot version: " + name); }
    }
    private static int Copy(ScopeTapRunHeader header, out long end, out bool mismatch, out long version, out double[] row)
    {
        row = new double[8];
        object ignored;
        return ScopeTapHub.Channels[0].SnapshotLatestForMso(row, header,
            out end, out mismatch, out ignored, out version);
    }

    public static int Run(out int failures)
    {
        passed = failed = 0;
        ScopeTapProducer owner;
        ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
        IDisposable tap = ScopeTapHub.Subscribe();
        try
        {
            ScopeTapRunHeader header = ScopeTapHub.Current;
            ScopeTapChannel channel = ScopeTapHub.Channels[0];
            long end, version, otherVersion; bool mismatch; double[] row;
            int count = Copy(header, out end, out mismatch, out version, out row);
            Check(count == 0 && !mismatch && end == 0 && channel.IsMsoSnapshotCurrent(version),
                "an empty slot receives a valid current stamp");
            Copy(header, out end, out mismatch, out otherVersion, out row);
            Check(version == otherVersion && channel.IsMsoSnapshotCurrent(version),
                "a read does not mutate the stamp");

            // This same-run clear is a synthetic ABA control; production
            // RunStarted normally clears with a new run id.
            channel.Clear(header.RunId);
            Check(!channel.IsMsoSnapshotCurrent(version) && channel.Written == 0,
                "a clear invalidates even an empty slot without resetting the version");
            Copy(header, out end, out mismatch, out version, out row);
            Check(!ScopeTapHub.TryNoteGap(owner, 0, 0) && channel.IsMsoSnapshotCurrent(version),
                "a rejected zero-size gap is a no-op");
            long beforeGap = channel.GapSeq;
            Check(ScopeTapHub.TryNoteGap(owner, 0, 4) && channel.GapSeq == beforeGap + 1
                && !channel.IsMsoSnapshotCurrent(version),
                "an observed gap changes the stamp without a sample feed");
            Copy(header, out end, out mismatch, out version, out row);
            Check(!mismatch && ScopeTapHub.TryFeedChunk(owner, 0, new double[] { 1, 2 }, null)
                && !channel.IsMsoSnapshotCurrent(version), "a valid feed invalidates the previous stamp");
            count = Copy(header, out end, out mismatch, out version, out row);
            Check(!mismatch && count == 2 && end == 2 && row[0] == 1 && row[1] == 2
                && channel.IsMsoSnapshotCurrent(version), "the new post-gap data and stamp agree");

            Check(!ScopeTapHub.TryFeedChunk(owner, 0, new double[0], null)
                && !ScopeTapHub.TryFeedChunk(owner, 0, null, null)
                && channel.IsMsoSnapshotCurrent(version), "rejected empty feeds preserve the stamp");
            channel.CopyIn(new double[] { 3 });
            Check(!channel.IsMsoSnapshotCurrent(version), "a direct unstamped write also invalidates the version");
            count = Copy(header, out end, out mismatch, out otherVersion, out row);
            Check(mismatch && count == 0, "MSO still rejects a direct unstamped tail");
            Check(ScopeTapHub.TryFeedChunk(owner, 0, new double[] { 4 }, null),
                "a new valid feed can recover from the unstamped tail");
            count = Copy(header, out end, out mismatch, out version, out row);
            Check(!mismatch && count == 1 && row[0] == 4 && channel.IsMsoSnapshotCurrent(version),
                "recovery starts after, rather than sewing, unstamped data");

            ScopeTapProducer retired = owner;
            ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.Default, out owner);
            header = ScopeTapHub.Current;
            Check(!channel.IsMsoSnapshotCurrent(version), "a new run invalidates an old version");
            Check(ScopeTapHub.TryFeedChunk(owner, 0, new double[] { 5 }, null), "successor feed succeeds");
            Copy(header, out end, out mismatch, out version, out row);
            Check(!mismatch && !ScopeTapHub.TryMarkFrontEndUnverified(retired, 0, ScopeTapHub.MsoSubscriptionEpoch)
                && channel.IsMsoSnapshotCurrent(version), "a retired producer's rejected marker is a no-op");
            beforeGap = channel.GapSeq; long beforeWritten = channel.Written;
            Check(ScopeTapHub.TryMarkFrontEndUnverified(owner, 0, ScopeTapHub.MsoSubscriptionEpoch)
                && !channel.IsMsoSnapshotCurrent(version) && channel.GapSeq == beforeGap
                && channel.Written == beforeWritten, "accepted metadata invalidation changes only software state");
            count = Copy(header, out end, out mismatch, out version, out row);
            Check(mismatch && count == 0, "an unverified front-end tail is not returned");
            Check(ScopeTapHub.TryFeedChunk(owner, 0, new double[] { 6 }, null), "verified data can recover again");
            count = Copy(header, out end, out mismatch, out version, out row);
            Check(!mismatch && count == 1 && row[0] == 6, "only the recovered tail is returned");

            // A channel stamp intentionally does not stand in for the two
            // global identities; the MSO caller checks those separately.
            long subscription = ScopeTapHub.MsoSubscriptionEpoch;
            tap.Dispose(); tap = ScopeTapHub.Subscribe();
            Check(ScopeTapHub.MsoSubscriptionEpoch != subscription && channel.IsMsoSnapshotCurrent(version),
                "subscriber transitions require an independent global epoch check");
            Check(ScopeTapHub.TryRunStopped(owner) && !object.ReferenceEquals(header, ScopeTapHub.Current)
                && channel.IsMsoSnapshotCurrent(version), "header transitions require an independent reference check");
            var legacy = new double[8];
            Check(channel.SnapshotLatest(legacy) == 2 && legacy[0] == 5 && legacy[1] == 6,
                "metadata guards do not remove legacy ring samples");
        }
        finally
        {
            tap.Dispose();
            ScopeTapHub.TryRunStopped(owner);
        }
        failures = failed;
        return passed;
    }
}
