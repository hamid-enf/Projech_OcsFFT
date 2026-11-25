using System;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Signals;

// Real ScopeChannel and ScopeTapHub with synthetic samples. No WPF, board,
// physical calibration, timing or losslessness is validated here.
internal static class FrontEndChecks
{
    private static int passed, failed;
    private static void Check(bool condition, string name)
    {
        if (condition) passed++;
        else { failed++; Console.WriteLine("  [FAIL] front end: " + name); }
    }

    private static ScopeTapProducer Start(string mode)
    {
        ScopeTapProducer producer;
        ScopeTapHub.RunStarted(2, 1000, mode, 16,
            new AcquisitionProvenance(0, 1000, 1000, WireFamily.Raw, 1,
                AcquireMode.Sample, 16, 1, 0), out producer);
        return producer;
    }

    private static int Snapshot(int channel, out double[] samples, out bool mismatch, out object key)
    {
        samples = new double[16]; long end;
        return ScopeTapHub.Channels[channel].SnapshotLatestForMso(
            samples, ScopeTapHub.Current, out end, out mismatch, out key);
    }

    public static int Run(out int failures)
    {
        passed = 0; failed = 0;
        var front = new ScopeChannel();
        ChannelFrontEndState observed;
        long revision = front.BeginFrontEndObservation();
        double[] first = front.Process(new double[] { 1, 2 });
        Check(front.TryCompleteFrontEndObservation(revision, out observed)
            && observed.Coupling == ChannelCoupling.DC && observed.Probe == 1
            && first[0] == 1 && first[1] == 2, "stable processing and metadata agree");
        revision = front.BeginFrontEndObservation();
        front.Configure(10, ChannelCoupling.GND, false, true, 2, -3);
        Check(!front.TryCompleteFrontEndObservation(revision, out observed) && observed == null,
            "configuration changes invalidate the observation");
        revision = front.BeginFrontEndObservation();
        front.Configure(1, ChannelCoupling.DC, false, false);
        front.Configure(10, ChannelCoupling.GND, false, true, 2, -3);
        Check(!front.TryCompleteFrontEndObservation(revision, out observed) && observed == null,
            "A-B-A configuration cannot masquerade as stable");
        revision = front.BeginFrontEndObservation(); front.SetSampleRate(48000000);
        Check(!front.TryCompleteFrontEndObservation(revision, out observed) && observed == null,
            "a changed rate/coefficients invalidates the observation");
        revision = front.BeginFrontEndObservation(); front.SetSampleRate(48000000);
        Check(front.TryCompleteFrontEndObservation(revision, out observed),
            "a repeated identical rate does not invalidate the observation");
        revision = front.BeginFrontEndObservation(); front.SetCalibrationProvenance(true, "synthetic");
        Check(!front.TryCompleteFrontEndObservation(revision, out observed) && observed == null,
            "changed calibration provenance invalidates the observation");
        revision = front.BeginFrontEndObservation(); front.SetCalibrationProvenance(true, "synthetic");
        Check(front.TryCompleteFrontEndObservation(revision, out observed) && observed.Calibrated
            && observed.CalibrationSummary == "synthetic", "unchanged calibration remains stable");
        revision = front.BeginFrontEndObservation();
        try { front.Configure(7, ChannelCoupling.DC, false, false); }
        catch (ArgumentOutOfRangeException) { }
        Check(front.TryCompleteFrontEndObservation(revision, out observed),
            "a rejected configuration does not retire an observation");
        Check(!front.TryCompleteFrontEndObservation(1, out observed) && observed == null,
            "an odd in-progress writer revision is refused");
        long previous = front.BeginFrontEndObservation();
        front.Configure(1, ChannelCoupling.DC, false, false);
        long current = front.BeginFrontEndObservation();
        Check((previous & 1) == 0 && (current & 1) == 0 && previous != current,
            "successful writes publish distinct stable revisions");

        ScopeTapProducer owner = Start("rolling");
        revision = front.BeginFrontEndObservation();
        double[] processed = front.Process(new double[] { 3, 4 });
        bool stable = front.TryCompleteFrontEndObservation(revision, out observed);
        Check(stable && observed != null, "the rolling data obtains a stable observation");
        front.Configure(10, ChannelCoupling.DC, false, false);
        Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, processed, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "a captured observation can be published after a later edit");
        double[] samples; bool mismatch; object key;
        int got = Snapshot(0, out samples, out mismatch, out key);
        Check(!mismatch && got == 2 && samples[0] == 3
            && ScopeTapHub.Channels[0].FrontEnd.Probe == 1,
            "the tap uses the processing-time label rather than a later setting");
        long beforeGaps = ScopeTapHub.Channels[0].GapSeq;
        revision = front.BeginFrontEndObservation();
        front.Process(new double[] { 5, 6 });
        front.Configure(1, ChannelCoupling.DC, false, false);
        Check(!front.TryCompleteFrontEndObservation(revision, out observed) && observed == null,
            "an edit across processing yields no trusted label");
        Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 5, 6 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "unverified samples remain available to legacy tap readers");
        got = Snapshot(0, out samples, out mismatch, out key);
        Check(mismatch && got == 0 && ScopeTapHub.Channels[0].FrontEnd == null,
            "MSO refuses the unverified front-end state, rather than calling it RAW");
        Check(ScopeTapHub.Channels[0].GapSeq == beforeGaps,
            "metadata uncertainty does not invent a wire-loss event");
        revision = front.BeginFrontEndObservation();
        processed = front.Process(new double[] { 7, 8 });
        stable = front.TryCompleteFrontEndObservation(revision, out observed);
        Check(stable && ScopeTapHub.TryFeedObservedChunk(owner, 0, processed, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "a later stable chunk can recover");
        got = Snapshot(0, out samples, out mismatch, out key);
        Check(!mismatch && got == 2 && samples[0] == 7 && samples[1] == 8,
            "recovery cannot sew earlier unverified samples into MSO");
        long beforeEmptyWritten = ScopeTapHub.Channels[0].Written;
        long beforeEmptyGaps = ScopeTapHub.Channels[0].GapSeq;
        Check(ScopeTapHub.TryMarkFrontEndUnverified(owner, 0, ScopeTapHub.MsoSubscriptionEpoch),
            "an unverified non-empty input may retire the tail even when no output sample was emitted");
        got = Snapshot(0, out samples, out mismatch, out key);
        Check(mismatch && got == 0 && ScopeTapHub.Channels[0].Written == beforeEmptyWritten
            && ScopeTapHub.Channels[0].GapSeq == beforeEmptyGaps,
            "an unverified empty output refuses the old tail without inventing a wire gap");
        revision = front.BeginFrontEndObservation();
        stable = front.TryCompleteFrontEndObservation(revision, out observed);
        Check(stable && ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 19 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "a stable chunk may follow an unverified empty output");
        got = Snapshot(0, out samples, out mismatch, out key);
        Check(!mismatch && got == 1 && samples[0] == 19,
            "recovery after an unverified empty output starts at a new epoch");

        front.SetSampleRate(1000);
        revision = front.BeginFrontEndObservation();
        stable = front.TryCompleteFrontEndObservation(revision, out observed);
        Check(stable && observed.ProcessingSampleRateHz == 1000
            && ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 21 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "the observed label includes the front-end coefficient rate");
        front.SetSampleRate(2000);
        revision = front.BeginFrontEndObservation();
        stable = front.TryCompleteFrontEndObservation(revision, out observed);
        Check(stable && observed.ProcessingSampleRateHz == 2000
            && ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 22 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "a different coefficient rate is retained even when other settings match");
        got = Snapshot(0, out samples, out mismatch, out key);
        Check(!mismatch && got == 1 && samples[0] == 22,
            "a coefficient-rate change starts a new MSO epoch, independent of the output header");
        var old = owner; owner = Start("rolling");
        Check(!ScopeTapHub.TryFeedObservedChunk(old, 0, processed, observed, ScopeTapHub.MsoSubscriptionEpoch)
            && !ScopeTapHub.TryMarkFrontEndUnverified(old, 0, ScopeTapHub.MsoSubscriptionEpoch)
            && ScopeTapHub.Channels[0].Written == 0, "a retired owner cannot publish or invalidate the successor");
        Check(!ScopeTapHub.TryFeedObservedChunk(owner, -1, processed, observed, ScopeTapHub.MsoSubscriptionEpoch)
            && !ScopeTapHub.TryFeedObservedChunk(owner, 0, null, observed, ScopeTapHub.MsoSubscriptionEpoch), "invalid observed feeds are refused");

        owner = Start("triggered");
        object eventKey = new object();
        Check(ScopeTapHub.TryFeedObservedTriggeredWindow(true, owner, eventKey, 0, new double[] { 11 }, observed, ScopeTapHub.MsoSubscriptionEpoch)
            && ScopeTapHub.TryFeedObservedTriggeredWindow(true, owner, eventKey, 1, new double[] { 12 }, null, ScopeTapHub.MsoSubscriptionEpoch),
            "triggered members retain their individual observations");
        int n0 = Snapshot(0, out samples, out mismatch, out key);
        Check(!mismatch && n0 == 1 && object.ReferenceEquals(key, eventKey),
            "a verified triggered member retains its event key");
        int n1 = Snapshot(1, out samples, out mismatch, out key);
        Check(mismatch && n1 == 0, "an unverified triggered member is refused by MSO");
        Check(!ScopeTapHub.TryFeedObservedTriggeredWindow(false, owner, eventKey, 0, processed, observed, ScopeTapHub.MsoSubscriptionEpoch)
            && !ScopeTapHub.TryFeedObservedTriggeredWindow(true, owner, null, 0, processed, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "history and missing event identity cannot publish");
        ScopeTapHub.TryRunStopped(owner);
        Check(!ScopeTapHub.TryFeedObservedTriggeredWindow(true, owner, eventKey, 0, processed, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "a stopped owner cannot publish an observed triggered member");

        owner = Start("rolling");
        IDisposable firstTap = ScopeTapHub.Subscribe();
        Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 31 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "a subscribed rolling epoch receives data");
        IDisposable secondTap = ScopeTapHub.Subscribe();
        firstTap.Dispose(); firstTap.Dispose();
        Check(ScopeTapHub.HasSubscribers, "disposing one tap twice leaves an overlapping subscriber active");
        Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 32 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "an overlapping subscriber keeps receiving");
        got = Snapshot(0, out samples, out mismatch, out key);
        Check(!mismatch && got == 2 && samples[0] == 31 && samples[1] == 32,
            "overlapping tap handles retain one continuous subscription epoch");
        secondTap.Dispose();
        Check(!ScopeTapHub.HasSubscribers, "the last tap can leave exactly once");
        long subscriptionGaps = ScopeTapHub.Channels[0].GapSeq;
        using (ScopeTapHub.Subscribe())
        {
            got = Snapshot(0, out samples, out mismatch, out key);
            Check(mismatch && got == 0, "a new first subscriber refuses a retained old MSO tail");
            Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 33 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
                "a new subscription can receive a fresh feed");
            got = Snapshot(0, out samples, out mismatch, out key);
            Check(!mismatch && got == 1 && samples[0] == 33
                && ScopeTapHub.Channels[0].GapSeq == subscriptionGaps,
                "the fresh feed begins a new subscription epoch, not a wire gap");
            double[] legacy = new double[8];
            Check(ScopeTapHub.Channels[0].SnapshotLatest(legacy) == 3 && legacy[0] == 31 && legacy[2] == 33,
                "subscription invalidation preserves legacy ring samples");
        }

        // Simultaneous first subscribers must all observe the same retired
        // epoch. This exercises the real hub, not the fake WPF fixture.
        const int workers = 6;
        int refused = 0, errors = 0;
        var startSubscribers = new ManualResetEventSlim(false);
        var readySubscribers = new CountdownEvent(workers);
        var finishedSubscribers = new CountdownEvent(workers);
        for (int i = 0; i < workers; i++)
        {
            var thread = new Thread(delegate()
            {
                try
                {
                    readySubscribers.Signal(); startSubscribers.Wait();
                    using (ScopeTapHub.Subscribe())
                    {
                        double[] row; bool bad; object window;
                        int count = Snapshot(0, out row, out bad, out window);
                        if (bad && count == 0) Interlocked.Increment(ref refused);
                    }
                }
                catch { Interlocked.Increment(ref errors); }
                finally { finishedSubscribers.Signal(); }
            });
            thread.IsBackground = true;
            thread.Start();
        }
        bool allReady = readySubscribers.Wait(5000);
        startSubscribers.Set();
        bool allDone = finishedSubscribers.Wait(5000);
        Check(allReady && allDone && errors == 0 && refused == workers && !ScopeTapHub.HasSubscribers,
            "simultaneous first subscribers cannot observe a retained old MSO epoch");

        owner = Start("rolling");
        long departedEpoch;
        using (ScopeTapHub.Subscribe()) departedEpoch = ScopeTapHub.MsoSubscriptionEpoch;
        using (ScopeTapHub.Subscribe())
        {
            Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 55 }, observed, departedEpoch),
                "an old-subscription feed remains available to legacy readers");
            got = Snapshot(0, out samples, out mismatch, out key);
            Check(mismatch && got == 0 && ScopeTapHub.Channels[0].FrontEnd == observed,
                "a processing-time old subscriber epoch cannot be upgraded at feed time");
            Check(ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 56 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
                "a current-subscription feed follows an old one");
            got = Snapshot(0, out samples, out mismatch, out key);
            Check(!mismatch && got == 1 && samples[0] == 56,
                "recovery cannot sew an old-subscription feed into the new epoch");
            Check(!ScopeTapHub.TryMarkFrontEndUnverified(owner, 0, departedEpoch),
                "an old subscriber's empty marker cannot retire a fresh successor feed");
            got = Snapshot(0, out samples, out mismatch, out key);
            Check(!mismatch && got == 1 && samples[0] == 56,
                "a refused stale marker leaves the fresh successor intact");
            ScopeTapRunHeader beforeRateChange = ScopeTapHub.Current;
            Check(ScopeTapHub.TrySetStreamRate(owner, 2000)
                && ScopeTapHub.TryFeedObservedChunk(owner, 0, new double[] { 57 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
                "a new header epoch can publish a successor feed");
            Check(!ScopeTapHub.Channels[0].MarkFrontEndUnverifiedStamped(beforeRateChange, ScopeTapHub.MsoSubscriptionEpoch),
                "an old-header marker cannot retire the newer header epoch");
            got = Snapshot(0, out samples, out mismatch, out key);
            Check(!mismatch && got == 1 && samples[0] == 57,
                "a refused old-header marker leaves the newer feed intact");
        }

        ScopeTapProducer obsolete = owner;
        owner = Start("triggered"); eventKey = new object();
        Check(ScopeTapHub.TryFeedObservedTriggeredWindow(true, owner, eventKey, 0, new double[] { 44 }, observed, ScopeTapHub.MsoSubscriptionEpoch),
            "a triggered window can precede an empty AUTO output");
        Check(!ScopeTapHub.TryMarkFrontEndUnverified(obsolete, 0, ScopeTapHub.MsoSubscriptionEpoch),
            "a retired producer cannot invalidate a triggered successor");
        Check(ScopeTapHub.TryMarkFrontEndUnverified(owner, 0, ScopeTapHub.MsoSubscriptionEpoch),
            "a live triggered producer can retire an unverified empty output");
        got = Snapshot(0, out samples, out mismatch, out key);
        Check(mismatch && got == 0, "a triggered empty-output marker refuses the old window");

        failures = failed;
        return passed;
    }
}
