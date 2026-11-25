using System;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Signals;

// Executes the production hub/ring with synthetic feeds. It does not compile
// WPF or prove the origin, continuity or physical synchronization of a source.
internal static class HubChecks
{
    private static int passed, failed;
    private static void Check(bool ok, string name)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("  [FAIL] synthetic hub: " + name); }
    }
    private static double[] Row(double first, int count)
    {
        var row = new double[count];
        for (int i = 0; i < row.Length; i++) row[i] = first + i;
        return row;
    }
    private static int Snapshot(int channel, ScopeTapRunHeader header, int depth,
        out double[] data, out long end, out bool mismatch)
    {
        data = new double[depth];
        return ScopeTapHub.Channels[channel].SnapshotLatestForMso(data, header, out end, out mismatch);
    }
    public static int Run(out int failures)
    {
        passed = 0; failed = 0;
        double[] data; long end; bool mismatch; int got;
        ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.AssumedRaw(1000, 1000));
        ScopeTapHub.FeedChunk(0, Row(100, 16), null);
        ScopeTapHub.FeedChunk(1, Row(200, 16), null);
        ScopeTapRunHeader header = ScopeTapHub.Current;
        got = Snapshot(0, header, 16, out data, out end, out mismatch);
        Check(!mismatch && got == 16 && end == 16 && data[0] == 100, "first real ring tail");
        long end2; bool mismatch2; double[] data2;
        int got2 = Snapshot(1, header, 16, out data2, out end2, out mismatch2);
        Check(!mismatch2 && got2 == 16 && end2 == end && data2[0] == 200, "two equal feed positions");
        ScopeTapHub.FeedChunk(0, Row(300, 16), null);
        got = Snapshot(0, header, 16, out data, out end, out mismatch);
        got2 = Snapshot(1, header, 16, out data2, out end2, out mismatch2);
        Check(!mismatch && !mismatch2 && got == got2 && end != end2, "unequal positions are observable");
        ScopeTapHub.SetStreamRate(2000);
        got = Snapshot(0, ScopeTapHub.Current, 32, out data, out end, out mismatch);
        Check(mismatch && got == 0, "new rate cannot relabel the old feed");
        ScopeTapHub.FeedChunk(0, Row(400, 6), null);
        got = Snapshot(0, ScopeTapHub.Current, 32, out data, out end, out mismatch);
        Check(!mismatch && got == 6 && data[0] == 400 && data[5] == 405, "new rate epoch starts at the feed");
        ScopeTapHub.RunStopped();
        got = Snapshot(0, ScopeTapHub.Current, 32, out data, out end, out mismatch);
        Check(!mismatch && got == 6 && data[0] == 400, "Stop retains the compatible epoch");

        ScopeTapHub.RunStarted(2, 1000, "rolling", 16, AcquisitionProvenance.AssumedRaw(1000, 1000));
        ScopeTapHub.FeedChunk(0, Row(500, 16), null);
        ScopeTapHub.SetStreamRate(1000);
        got = Snapshot(0, ScopeTapHub.Current, 16, out data, out end, out mismatch);
        Check(!mismatch && got == 16 && data[0] == 500, "same metadata preserves epoch");
        ScopeTapHub.SetStreamRate(2000); ScopeTapHub.SetStreamRate(1000);
        got = Snapshot(0, ScopeTapHub.Current, 16, out data, out end, out mismatch);
        Check(mismatch && got == 0, "metadata A-B-A does not revive old data");
        ScopeTapHub.FeedChunk(0, Row(600, 4), null);
        got = Snapshot(0, ScopeTapHub.Current, 16, out data, out end, out mismatch);
        Check(!mismatch && got == 4 && data[0] == 600, "restored metadata needs a fresh feed");
        ScopeTapHub.Channels[0].CopyIn(Row(700, 4));
        got = Snapshot(0, ScopeTapHub.Current, 16, out data, out end, out mismatch);
        Check(mismatch && got == 0, "direct unstamped data has no hub identity");
        ScopeTapHub.FeedChunk(0, Row(800, 4), null);
        got = Snapshot(0, ScopeTapHub.Current, 16, out data, out end, out mismatch);
        Check(!mismatch && got == 4 && data[0] == 800, "stamped feed starts after unstamped data");

        ScopeTapProducer triggerOwner;
        ScopeTapHub.RunStarted(2, 1000, "triggered", 16, AcquisitionProvenance.Default, out triggerOwner);
        ScopeTapHub.TryFeedTriggeredWindow(true, triggerOwner, new object(), 0, Row(900, 16), null);
        ScopeTapHub.TryFeedTriggeredWindow(true, triggerOwner, new object(), 0, Row(1000, 16), null);
        got = Snapshot(0, ScopeTapHub.Current, 32, out data, out end, out mismatch);
        Check(!mismatch && got == 16 && data[0] == 1000 && data[15] == 1015,
            "triggered snapshots never sew two windows together");
        header = ScopeTapHub.Current;
        ScopeTapHub.Channels[0].Clear(header.RunId + 1);
        got = Snapshot(0, header, 16, out data, out end, out mismatch);
        Check(mismatch && got == 0, "partly cleared ring rejects the previous header");
        ScopeTapHub.TryFeedTriggeredWindow(true, triggerOwner, new object(), 0, Row(1100, 16), null);
        Check(ScopeTapHub.Channels[0].Written == 0, "old-header feed cannot enter the cleared ring");
        failures = failed;
        return passed;
    }
}
