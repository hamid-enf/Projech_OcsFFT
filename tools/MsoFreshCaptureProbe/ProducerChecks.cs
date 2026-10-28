using System;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Signals;

// Production hub, synthetic producers. No WPF, real board, source-clock,
// losslessness, or physical synchronization is exercised here.
internal static class ProducerChecks
{
    private static int passed, failed;
    private static void Check(bool condition, string name)
    {
        if (condition) passed++;
        else { failed++; Console.WriteLine("  [FAIL] producer: " + name); }
    }
    private static ScopeTapProducer Start(string mode)
    {
        ScopeTapProducer producer;
        ScopeTapHub.RunStarted(2, 1000, mode, 16,
            new AcquisitionProvenance(0, 1000, 1000, WireFamily.Raw, 1, AcquireMode.Sample, 16, 1, 0),
            out producer);
        return producer;
    }
    private static int Snapshot(int channel, int depth, out double[] data,
        out long end, out bool mismatch, out object window)
    {
        data = new double[depth];
        return ScopeTapHub.Channels[channel].SnapshotLatestForMso(
            data, ScopeTapHub.Current, out end, out mismatch, out window);
    }
    private static AcquisitionProvenance Provenance(double rate, AcquireMode mode)
    {
        return new AcquisitionProvenance(0, 1000, rate, WireFamily.Raw, 1, mode, 16, 1, 0);
    }

    public static int Run(out int failures)
    {
        passed = 0; failed = 0;
        double[] data; long end; bool mismatch; object key; int got;

        // M14: the exact hub operation used by a live/history window. The
        // separate extracted-window and wiring probes exercise the call site.
        ScopeTapProducer trigger = Start("triggered");
        object firstWindow = new object();
        using (ScopeTapHub.Subscribe())
        {
            Check(ScopeTapHub.TryFeedTriggeredWindow(true, trigger, firstWindow, 0, new double[] { 1, 2 }, null),
                "a real live window is accepted");
            Check(!ScopeTapHub.TryFeedTriggeredWindow(false, trigger, new object(), 0, new double[] { 9, 10 }, null),
                "history never publishes even when a run and subscriber exist");
            ScopeTapRunHeader runningHeader = ScopeTapHub.Current;
            Check(ScopeTapHub.TryRunStopped(trigger), "owner stops its run");
            Check(!ScopeTapHub.Channels[0].CopyInStamped(new double[] { 8 }, runningHeader,
                ChannelFrontEndState.Raw(), new object()), "an in-flight pre-Stop header is rejected under the ring lock");
            Check(!ScopeTapHub.Channels[0].NoteGapStamped(5, runningHeader),
                "an in-flight pre-Stop gap is rejected under the ring lock");
            Check(!ScopeTapHub.TryFeedTriggeredWindow(false, trigger, new object(), 0, new double[] { 9, 10 }, null),
                "history after Stop is refused");
            Check(!ScopeTapHub.TryFeedTriggeredWindow(true, trigger, new object(), 0, new double[] { 9, 10 }, null),
                "a late live callback after Stop is refused");
            got = Snapshot(0, 4, out data, out end, out mismatch, out key);
            Check(!mismatch && got == 2 && end == 2 && data[0] == 1 && object.ReferenceEquals(key, firstWindow),
                "the stopped ring and window identity remain unchanged");
        }

        // M15: token survives header mutations but never a new start.
        ScopeTapProducer old = Start("rolling");
        ScopeTapRunHeader oldHeader = ScopeTapHub.Current;
        Check(ScopeTapHub.TryFeedChunk(old, 0, new double[] { 11, 12 }, null), "old run accepts its own feed");
        ScopeTapProducer current = Start("rolling");
        ScopeTapRunHeader freshHeader = ScopeTapHub.Current;
        Check(!object.ReferenceEquals(old, current) && freshHeader.RunId != oldHeader.RunId,
            "each guarded start returns a distinct lease and run id");
        Check(!ScopeTapHub.TryFeedChunk(old, 0, new double[] { 99, 98 }, null), "retired feed is rejected");
        Check(!ScopeTapHub.TryFeedChunk(null, 0, new double[] { 99 }, null), "missing lease is rejected");
        ScopeTapHub.FeedChunk(0, new double[] { 99 }, null);
        Check(ScopeTapHub.Channels[0].Written == 0, "legacy feed cannot bypass a protected run");
        Check(!ScopeTapHub.Channels[0].CopyInStamped(new double[] { 99 }, oldHeader,
            ChannelFrontEndState.Raw(), null), "old pre-read header cannot cross the new ring clear");
        Check(!ScopeTapHub.Channels[0].NoteGapStamped(5, oldHeader),
            "old pre-read gap cannot cross the new ring clear");
        Check(ScopeTapHub.Channels[0].FrontEnd == null && ScopeTapHub.Channels[0].Written == 0,
            "rejected old header cannot write the new label or data");
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 21, 22 }, null), "successor feeds normally");
        got = Snapshot(0, 4, out data, out end, out mismatch, out key);
        Check(!mismatch && got == 2 && end == 2 && data[0] == 21, "successor's ring has no retired data");
        Check(!ScopeTapHub.TryRunStopped(old) && ScopeTapHub.Current.Running, "retired stop cannot stop successor");
        ScopeTapHub.RunStopped();
        Check(ScopeTapHub.Current.Running, "legacy stop cannot stop protected successor");
        Check(!ScopeTapHub.TryFeedChunk(current, -1, new double[] { 1 }, null)
            && !ScopeTapHub.TryFeedChunk(current, 0, null, null), "invalid feeds leave ring unchanged");

        // Explicit delayed worker: the old identity is frozen before the new
        // start, then released only after that start has completed.
        ScopeTapProducer delayed = current;
        bool delayedAccepted = true;
        Exception delayedError = null;
        using (var release = new ManualResetEvent(false))
        {
            var worker = new Thread(delegate()
            {
                try { release.WaitOne(); delayedAccepted = ScopeTapHub.TryFeedChunk(delayed, 0, new double[] { 88 }, null); }
                catch (Exception ex) { delayedError = ex; }
            });
            worker.Start();
            current = Start("rolling");
            release.Set();
            Check(worker.Join(5000) && delayedError == null && !delayedAccepted,
                "a delayed worker released after restart cannot publish");
            Check(ScopeTapHub.Channels[0].Written == 0, "delayed worker left the fresh ring empty");
        }

        // M16: rate, provenance, gap and stop have the same owner discipline.
        ScopeTapRunHeader before = ScopeTapHub.Current;
        Check(ScopeTapHub.TrySetStreamRate(current, 1000) && object.ReferenceEquals(before, ScopeTapHub.Current),
            "same acquired rate avoids a header allocation");
        Check(!ScopeTapHub.TrySetStreamRate(delayed, 1234) && object.ReferenceEquals(before, ScopeTapHub.Current),
            "retired rate announcement is ignored");
        ScopeTapHub.SetStreamRate(1234);
        Check(object.ReferenceEquals(before, ScopeTapHub.Current), "legacy rate cannot change a guarded run");
        Check(ScopeTapHub.TrySetStreamRate(current, 500)
            && ScopeTapHub.Current.SampleRateHz == 500 && ScopeTapHub.Current.Provenance.EffectiveSampleRateHz == 500,
            "owner swaps the clock and provenance rate together");
        before = ScopeTapHub.Current;
        Check(!ScopeTapHub.TrySetProvenance(delayed, Provenance(2222, AcquireMode.PeakDetect))
            && object.ReferenceEquals(before, ScopeTapHub.Current), "retired provenance cannot relabel successor");
        ScopeTapHub.SetProvenance(Provenance(3333, AcquireMode.Envelope));
        Check(object.ReferenceEquals(before, ScopeTapHub.Current), "legacy provenance cannot change a protected run");
        Check(!ScopeTapHub.TrySetProvenance(current, Provenance(double.NaN, AcquireMode.Sample))
            && object.ReferenceEquals(before, ScopeTapHub.Current), "malformed guarded provenance is refused");
        Check(ScopeTapHub.TrySetProvenance(current, Provenance(500, AcquireMode.HighRes))
            && ScopeTapHub.Current.SampleRateHz == 500 && ScopeTapHub.Current.Provenance.AcquireMode == AcquireMode.HighRes,
            "AUTO HighRes can announce its real mode and rate together");
        Check(ScopeTapHub.TrySetProvenance(current, Provenance(1000, AcquireMode.Sample))
            && ScopeTapHub.Current.SampleRateHz == 1000 && ScopeTapHub.Current.Provenance.AcquireMode == AcquireMode.Sample,
            "subsequent triggered-style Sample representation restores the raw-grid rate");
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 1, 2 }, null), "owner feed before gap");
        long gapsBefore = ScopeTapHub.Channels[0].GapSeq;
        Check(!ScopeTapHub.TryNoteGap(delayed, 0, 7) && ScopeTapHub.Channels[0].GapSeq == gapsBefore,
            "retired gap cannot contaminate the new ledger");
        ScopeTapHub.NoteGap(0, 7);
        Check(ScopeTapHub.Channels[0].GapSeq == gapsBefore, "legacy gap cannot contaminate a guarded ledger");
        Check(ScopeTapHub.TryNoteGap(current, 0, 3) && ScopeTapHub.Channels[0].LastWireGapSamples == 3,
            "real owner can mark an observed gap");
        Check(!ScopeTapHub.TryNoteGap(current, 0, 0) && !ScopeTapHub.TryNoteGap(current, 99, 2),
            "invalid gaps are rejected");
        Check(!ScopeTapHub.TrySetResolution(delayed, 14), "retired scope cannot change successor resolution");
        ScopeTapHub.SetResolution(14);
        Check(ScopeTapHub.Current.ResolutionBits == 16, "legacy resolution cannot change guarded successor");
        Check(ScopeTapHub.TrySetResolution(current, 12) && ScopeTapHub.Current.ResolutionBits == 12
            && ScopeTapHub.TryFeedChunk(current, 0, new double[] { 4 }, null),
            "a legitimate resolution header swap preserves the lease");
        Check(ScopeTapHub.TrySetProvenance(current, Provenance(1000, AcquireMode.Average))
            && ScopeTapHub.Current.Provenance.AdcResolutionBits == 12,
            "guarded provenance cannot contradict the current header bits");
        Check(ScopeTapHub.TryRunStopped(current) && !ScopeTapHub.TrySetStreamRate(current, 2000)
            && !ScopeTapHub.TryNoteGap(current, 0, 2), "stopped producer cannot announce or mark gaps");

        // M17: publish the observed front-end label under the same gate as
        // the samples and bound the MSO epoch at observed configuration flips.
        current = Start("rolling");
        var config = new ScopeChannel();
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 1, 2 }, config), "first front-end feed");
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 3, 4 }, config), "same front-end feed");
        got = Snapshot(0, 8, out data, out end, out mismatch, out key);
        Check(!mismatch && got == 4 && data[0] == 1 && data[3] == 4, "same observed front end stays contiguous");
        config.Configure(10, ChannelCoupling.DC, false, false);
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 50, 60 }, config), "changed front-end feed");
        got = Snapshot(0, 8, out data, out end, out mismatch, out key);
        Check(!mismatch && got == 2 && data[0] == 50 && ScopeTapHub.Channels[0].FrontEnd.Probe == 10,
            "observed front-end change cuts the older MSO tail");
        config.Configure(1, ChannelCoupling.DC, false, false);
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 7, 8 }, config), "restored front-end feed");
        got = Snapshot(0, 8, out data, out end, out mismatch, out key);
        Check(!mismatch && got == 2 && data[0] == 7 && ScopeTapHub.Channels[0].FrontEnd.Probe == 1,
            "observed A-B-A does not resurrect the original epoch");
        config.SetCalibrationProvenance(true, "synthetic calibration");
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 9 }, config), "new calibration label feed");
        got = Snapshot(0, 8, out data, out end, out mismatch, out key);
        Check(!mismatch && got == 1 && data[0] == 9 && ScopeTapHub.Channels[0].FrontEnd.Calibrated,
            "observed calibration provenance change cuts the MSO tail");
        oldHeader = ScopeTapHub.Current;
        ChannelFrontEndState observedOld = config.SnapshotFrontEnd();
        current = Start("rolling");
        Check(!ScopeTapHub.Channels[0].CopyInStamped(new double[] { 55 }, oldHeader, observedOld, null)
            && ScopeTapHub.Channels[0].FrontEnd == null, "retired data and label cannot reappear after clear");
        Check(ScopeTapHub.TryFeedChunk(current, 0, new double[] { 10 }, null)
            && !ScopeTapHub.Channels[0].FrontEnd.Applied, "explicit raw feed labels the new ring");
        ScopeTapHub.Channels[0].CopyIn(new double[] { 11 });
        got = Snapshot(0, 8, out data, out end, out mismatch, out key);
        Check(mismatch && got == 0 && ScopeTapHub.Channels[0].FrontEnd == null,
            "direct unstamped feed clears the label and is not trusted by MSO");

        // M18: event IDs describe a logical window, not a physical clock.
        trigger = Start("triggered");
        object a = new object(), b = new object(), c = new object();
        Check(!ScopeTapHub.TryFeedChunk(trigger, 0, new double[] { 1 }, null),
            "triggered producer must name a window");
        Check(!ScopeTapHub.TryFeedTriggeredWindow(true, trigger, null, 0, new double[] { 1 }, null),
            "missing logical window is rejected");
        Check(ScopeTapHub.TryFeedTriggeredWindow(true, trigger, a, 0, new double[] { 10, 11 }, null)
            && ScopeTapHub.TryFeedTriggeredWindow(true, trigger, b, 1, new double[] { 20, 21 }, null),
            "different logical events can be represented separately");
        object key0, key1; long end0, end1; bool bad0, bad1; double[] d0, d1;
        int n0 = Snapshot(0, 8, out d0, out end0, out bad0, out key0);
        int n1 = Snapshot(1, 8, out d1, out end1, out bad1, out key1);
        Check(!bad0 && !bad1 && n0 == n1 && end0 == end1 && !object.ReferenceEquals(key0, key1),
            "equal counts do not erase distinct triggered event identities");
        Check(ScopeTapHub.TryFeedTriggeredWindow(true, trigger, c, 0, new double[] { 30, 31 }, null)
            && ScopeTapHub.TryFeedTriggeredWindow(true, trigger, c, 1, new double[] { 40, 41 }, null),
            "both channels can publish a shared logical event");
        n0 = Snapshot(0, 8, out d0, out end0, out bad0, out key0);
        n1 = Snapshot(1, 8, out d1, out end1, out bad1, out key1);
        Check(!bad0 && !bad1 && n0 == 2 && n1 == 2 && end0 == end1
            && d0[0] == 30 && d1[0] == 40 && object.ReferenceEquals(key0, key1),
            "latest shared event is retained without sewing earlier windows");
        ScopeTapHub.TryRunStopped(trigger);
        n0 = Snapshot(0, 8, out d0, out end0, out bad0, out key0);
        Check(!bad0 && n0 == 2 && object.ReferenceEquals(key0, c), "Stop preserves the logical event key");
        ScopeTapHub.RunStarted(2, 1000, "triggered", 16, Provenance(1000, AcquireMode.Sample));
        ScopeTapHub.FeedChunk(0, new double[] { 99 }, null);
        n0 = Snapshot(0, 8, out d0, out end0, out bad0, out key0);
        Check(bad0 && n0 == 0 && ScopeTapHub.Channels[0].Written == 1,
            "legacy triggered feed remains available to old readers but is unverified for MSO");

        // Race two concurrent starts; only whichever header actually won may
        // publish afterward. Each iteration allocates distinct worker leases.
        bool startsOk = true;
        for (int i = 0; i < 32; i++)
        {
            ScopeTapProducer p1 = null, p2 = null; Exception e1 = null, e2 = null;
            using (var gate = new ManualResetEvent(false))
            {
                var t1 = new Thread(delegate() { try { gate.WaitOne(); p1 = Start("rolling"); } catch (Exception ex) { e1 = ex; } });
                var t2 = new Thread(delegate() { try { gate.WaitOne(); p2 = Start("rolling"); } catch (Exception ex) { e2 = ex; } });
                t1.Start(); t2.Start(); gate.Set();
                if (!t1.Join(5000) || !t2.Join(5000) || e1 != null || e2 != null) { startsOk = false; break; }
                bool accepted1 = ScopeTapHub.TryFeedChunk(p1, 0, new double[] { 1 }, null);
                bool accepted2 = ScopeTapHub.TryFeedChunk(p2, 0, new double[] { 2 }, null);
                if (accepted1 == accepted2 || ScopeTapHub.Channels[0].Written != 1) { startsOk = false; break; }
            }
        }
        Check(startsOk, "32 overlapping starts serialize and exactly one lease can publish");

        failures = failed;
        return passed;
    }
}
