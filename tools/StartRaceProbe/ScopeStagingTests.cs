// Runs the actual Scope START staging block extracted verbatim at compile time.
// Other window/UI behavior is not under test and WPF is not executed here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Storage;
using Enf.OcsFFT.Transport;

internal static class ScopeStagingTests
{
    private static ScopeStagingBlock RecordingFixture()
    {
        return new ScopeStagingBlock { DeepRecordEnable = new FakeCheck { IsChecked = true } };
    }
    private static int Subscribers(EnfDevice d)
    {
        var f = typeof(EnfDevice).GetField("_dataHandlerSnapshot", BindingFlags.Instance | BindingFlags.NonPublic);
        var g = typeof(EnfDevice).GetField("_dataHandlers", BindingFlags.Instance | BindingFlags.NonPublic);
        if (f == null || g == null) throw new InvalidOperationException("DataAvailable cached subscription fields changed");
        var snapshot = f.GetValue(d) as EventHandler<DeviceDataEventArgs>[];
        var value = g.GetValue(d) as Delegate;
        int subscribed = value == null ? 0 : value.GetInvocationList().Length;
        if (snapshot == null || snapshot.Length != subscribed)
            throw new InvalidOperationException("DataAvailable cached subscribers are inconsistent");
        return subscribed;
    }
    private static bool RecordHasPrefix(ScopeStagingBlock ui, DeviceStreamSource tap, int expected)
    {
        var rec = ui._runDeepRecorder;
        if (rec == null || tap == null) return false;
        tap.SetRecordSink(null);
        bool ok = rec.Close() && rec.ApproximateIndices && rec.WrittenSamples == expected
            && rec.DroppedSamples == 0 && rec.WriteFaults == 0 && tap.RecordPreAttachOverflowDropped == 0
            && tap.RecordOfferedSamples == expected && rec.Path.Contains("record-unverified-");
        byte[] raw = File.ReadAllBytes(rec.Path);
        ok = ok && Encoding.ASCII.GetString(raw, 0, DeepRecordStream.HeaderBytes).Contains("\nrate 1000000\n");
        long next = 0;
        long read = DeepRecordStream.ReadApproximateChunks(rec.Path, delegate(int ch, long first, double[] data, int count)
        {
            if (ch != 0 || first != next) ok = false;
            for (int i = 0; i < count; i++)
                if (Math.Abs(data[i] - ((1000.0 + first + i + 32768.0) / 65535.0 * 3.3)) > 1e-12) ok = false;
            next += count;
        });
        return ok && read == expected && next == expected;
    }
    public static void Run()
    {
        string live = Environment.GetEnvironmentVariable("OCSFFT_PLANAR_LIVE");
        string shadow = Environment.GetEnvironmentVariable("OCSFFT_PLANAR_SHADOW");
        string direct = Environment.GetEnvironmentVariable("OCSFFT_PLANAR_DIRECT");
        string deep = Environment.GetEnvironmentVariable("OCSFFT_DEEP_RECORD");
        try
        {
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", null);
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_SHADOW", null);
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_DIRECT", null);
            Environment.SetEnvironmentVariable("OCSFFT_DEEP_RECORD", null);
            RunCases();
        }
        finally
        {
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", live);
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_SHADOW", shadow);
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_DIRECT", direct);
            Environment.SetEnvironmentVariable("OCSFFT_DEEP_RECORD", deep);
        }
    }
    private static void RunCases()
    {
        var channel = new DeviceChannel { Id = "CH1" };
        var board = new RaceBoard(5, false);
        using (var d = StartRaceProbe.Open(board))
        {
            var ui = RecordingFixture();
            ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
            var tap = ui._sources[0] as DeviceStreamSource;
            double[] samples = tap == null ? null : tap.Generate(128);
            bool exact = samples != null && samples.Length == 80;
            for (int i = 0; exact && i < samples.Length; i++)
                exact = Math.Abs(samples[i] - ((1000.0 + i + 32768.0) / 65535.0 * 3.3)) < 1e-12;
            StartRaceProbe.Check("Scope actual staging block subscribes before START and transfers ownership",
                ui._runDevice == d && ui._runDeviceTaps.Count == 1 && ui._runDeviceTapsFrozen.Length == 1
                && object.ReferenceEquals(ui._runDeviceTapsFrozen[0], tap) && Subscribers(d) == 1
                && exact, "samples=" + (samples == null ? -1 : samples.Length));
            d.Stop();
            StartRaceProbe.Check("Scope legacy early recorder writes the complete START prefix", ui._runDeepRecordRequested && RecordHasPrefix(ui, tap, 80));
            ui.CleanupFixture();
        }
        // Opt out only of the separate deep recorder; real acquisition and
        // early START prefix still reach both legacy and planar display taps.
        foreach (bool planar in new bool[] { false, true })
        {
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", planar ? "1" : null);
            // Legacy environment switches must never override user consent.
            Environment.SetEnvironmentVariable("OCSFFT_DEEP_RECORD", "1");
            var noDiskBoard = new RaceBoard(5, false);
            using (var d = StartRaceProbe.Open(noDiskBoard))
            {
                var ui = new ScopeStagingBlock();
                ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
                var tap = ui._sources[0] as DeviceStreamSource;
                double[] samples = tap == null ? null : tap.Generate(128);
                bool exact = samples != null && samples.Length == 80;
                for (int i = 0; exact && i < samples.Length; i++)
                    exact = Math.Abs(samples[i] - ((1000.0 + i + 32768.0) / 65535.0 * 3.3)) < 1e-12;
                d.Stop();
                StartRaceProbe.Check("default off retains START samples without any deep file planar=" + planar,
                    exact && ui._runDeepRecorder == null && ui.LastPrepared == null
                    && !ui._runDeepRecordRequested && !Directory.Exists(ui.TestLocalApplicationData));
                ui.CleanupFixture();
            }
        }
        Environment.SetEnvironmentVariable("OCSFFT_DEEP_RECORD", null);
        // Test-only ring capacity of four forces eviction while START replays
        // five 16-sample datagrams. Recording must retain all 80 values.
        foreach (bool planar in new bool[] { false, true })
        {
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", planar ? "1" : null);
            var smallBoard = new RaceBoard(5, false);
            using (var d = StartRaceProbe.Open(smallBoard))
            {
                var ui = new ScopeStagingBlock { FixtureTapCapacity = 4, DeepRecordEnable = new FakeCheck { IsChecked = true } };
                ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
                var tap = (DeviceStreamSource)ui._sources[0];
                d.Stop();
                bool kept = RecordHasPrefix(ui, tap, 80);
                StartRaceProbe.Check("Scope early recorder survives START display-ring eviction planar=" + planar,
                    kept && tap.OverflowDroppedSamples == 76 && tap.RecordPreAttachOverflowDropped == 0);
                ui.CleanupFixture();
            }
        }
        foreach (bool planar in new bool[] { false, true })
        {
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", planar ? "1" : null);
            var multiBoard = new RaceBoard(5, false) { ThirdChannel = true };
            using (var d = StartRaceProbe.Open(multiBoard))
            {
                var req = new AcquisitionRequest { SampleRateHz = 1000000 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                d.Configure(req);
                var ui = new ScopeStagingBlock { FixtureTapCapacity = 4, DeepRecordEnable = new FakeCheck { IsChecked = true } };
                ui.Execute(d, new List<DeviceChannel> { channel, new DeviceChannel { Id = "CH3" } },
                    new List<int> { 0, 2 }, 1000000);
                var firstTap = (DeviceStreamSource)ui._sources[0];
                var thirdTap = (DeviceStreamSource)ui._sources[2];
                d.Stop(); firstTap.SetRecordSink(null); thirdTap.SetRecordSink(null);
                var recorder = ui._runDeepRecorder;
                bool ok = recorder != null && recorder.Channels == 2 && recorder.Close()
                    && recorder.WrittenSamples == 160 && recorder.DroppedSamples == 0
                    && firstTap.OverflowDroppedSamples == 76 && thirdTap.OverflowDroppedSamples == 76
                    && firstTap.RecordPreAttachOverflowDropped == 0 && thirdTap.RecordPreAttachOverflowDropped == 0;
                long[] next = { 0, 0 };
                long read = DeepRecordStream.ReadApproximateChunks(recorder.Path, delegate(int ch, long index, double[] values, int count)
                {
                    if (ch < 0 || ch > 1) { ok = false; return; }
                    if (index != next[ch]) ok = false;
                    for (int i = 0; i < count; i++)
                    {
                        double raw = (ch == 0 ? 1000.0 : 2000.0) + index + i;
                        if (Math.Abs(values[i] - (raw + 32768.0) / 65535.0 * 3.3) > 1e-12) ok = false;
                    }
                    next[ch] += count;
                });
                StartRaceProbe.Check("Scope dense CH1 CH3 recorder ordinals preserve both prefixes planar=" + planar,
                    ok && read == 160 && next[0] == 80 && next[1] == 80);
                ui.CleanupFixture();
            }
        }
        Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", null);
        // Hold the real writer-close hook after a publication failure. The
        // UI-side staging returns, but the extracted retirement gate must
        // not complete or permit a successor until close actually exits.
        var afterStartBoard = new RaceBoard(5, false);
        using (var d = StartRaceProbe.Open(afterStartBoard))
        using (var entered = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        {
            var ui = RecordingFixture();
            ui.OnAttachLossless = delegate
            {
                var field = typeof(DeepRecordStream).GetField("TestBeforeCloseTail", BindingFlags.Instance | BindingFlags.NonPublic);
                field.SetValue(ui.LastPrepared, (Action)delegate { entered.Set(); release.WaitOne(); });
                throw new InvalidOperationException("injected post-START publication failure");
            };
            bool threw = false;
            try { ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000); }
            catch (InvalidOperationException) { threw = true; }
            bool parked = entered.WaitOne(5000) && ui._deviceTeardown != null && !ui._deviceTeardown.IsCompleted;
            StartRaceProbe.Check("failed publication holds restart gate until actual writer close",
                threw && parked && ui._runDeepRecorder == null && ui._runDevice == null
                && ui.LastPrepared != null && ui.LastPrepared.WrittenSamples == 80 && Subscribers(d) == 0);
            release.Set();
            StartRaceProbe.Check("failed publication releases restart gate after writer close", ui._deviceTeardown.Wait(5000));
            ui.CleanupFixture();
        }
        // Hold the tap gate like a callback in flight: the writer must not
        // close until detach acquires it. Subsequent frames must not append.
        var heldBoard = new RaceBoard(5, false);
        using (var d = StartRaceProbe.Open(heldBoard))
        using (var entered = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        {
            var ui = RecordingFixture();
            ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
            var tap = (DeviceStreamSource)ui._sources[0];
            object tapGate = typeof(DeviceStreamSource).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tap);
            var holder = new Thread(delegate() { lock (tapGate) { entered.Set(); release.WaitOne(); } });
            holder.Start();
            bool locked = entered.WaitOne(5000);
            var prior = new TaskCompletionSource<bool>();
            ui._deviceTeardown = prior.Task;
            ui.AbortRecordForTest(ui._runDeepRecorder, new DeviceStreamSource[] { tap });
            bool priorHeld = !ui._deviceTeardown.Wait(100);
            prior.SetResult(true);
            bool held = locked && !ui._deviceTeardown.Wait(100);
            release.Set(); holder.Join();
            bool retired = ui._deviceTeardown.Wait(5000);
            long offered = tap.RecordOfferedSamples;
            heldBoard.Emit(5);
            StartRaceProbe.Check("failed-start retirement waits for tap lock and detaches before close",
                priorHeld && held && retired && offered == 80 && tap.RecordOfferedSamples == offered
                && ui._runDeepRecorder.WrittenSamples == 80 && ui._runDeepRecorder.WriteFaults == 0);
            d.Stop();
            ui.CleanupFixture();
        }
        var blockedPump = new ScopeStagingBlock { RetirePumpResult = false };
        StartRaceProbe.Check("busy previous pump retires the started record as incomplete",
            !blockedPump.TryPumpForTest() && blockedPump.StopCalled && blockedPump.StopSawIncomplete
            && !blockedPump.PumpAttached && blockedPump.HintForTest().Contains("previous stream pump"));
        var failedPump = new ScopeStagingBlock { PumpThrows = true };
        StartRaceProbe.Check("pump attach failure retires the started record as incomplete",
            !failedPump.TryPumpForTest() && failedPump.StopCalled && failedPump.StopSawIncomplete
            && failedPump.PumpAttached && failedPump.HintForTest().Contains("partial record is incomplete"));
        var workingPump = RecordingFixture();
        StartRaceProbe.Check("working pump continues without retiring the record",
            workingPump.TryPumpForTest() && workingPump.PumpAttached && !workingPump.StopCalled);
        string verdictDir = Path.Combine(Path.GetTempPath(), "scope-record-verdict-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(verdictDir);
        try
        {
            Log.Init(verdictDir);
            var ui = RecordingFixture();
            string failedPath = Path.Combine(verdictDir, "failed.enfdeep");
            string normalPath = Path.Combine(verdictDir, "normal.enfdeep");
            ui.CloseVerdictForTest(new DeepRecordStream(failedPath, 1, 1000, 1024, true, true), true);
            ui.CloseVerdictForTest(new DeepRecordStream(normalPath, 1, 1000, 1024, true, true), false);
            Log.Init(null);
            string[] lines = File.ReadAllLines(Directory.GetFiles(verdictDir, "ocsfft-*.log")[0]);
            bool failedVerdict = false, normalVerdict = false;
            foreach (string line in lines)
            {
                if (line.Contains(failedPath)) failedVerdict = line.Contains("INCOMPLETE (run start failed after recording began)");
                if (line.Contains(normalPath)) normalVerdict = line.Contains("UNVERIFIED (ENFDEEP2 indices");
            }
            StartRaceProbe.Check("failed pump cannot produce a complete or unverified-success record verdict", failedVerdict && normalVerdict);
        }
        finally { Log.Init(null); Directory.Delete(verdictDir, true); }
        var triggeredBoard = new RaceBoard(1, false);
        using (var d = StartRaceProbe.Open(triggeredBoard))
        {
            var ui = RecordingFixture(); ui.SetTriggered(true);
            ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
            StartRaceProbe.Check("triggered staging does not create a rolling deep record",
                ui._runDeepRecorder == null && ui.LastPrepared == null && !Directory.Exists(ui.TestLocalApplicationData));
            d.Stop(); ui.CleanupFixture();
        }
        var slowBoard = new RaceBoard(1, false);
        using (var d = StartRaceProbe.Open(slowBoard))
        {
            var ui = RecordingFixture(); ui.SetDecimation(4);
            ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 3700);
            d.Stop();
            var tap = (DeviceStreamSource)ui._sources[0]; tap.SetRecordSink(null);
            var rec = ui._runDeepRecorder; bool closed = rec != null && rec.Close();
            string header = rec == null ? "" : Encoding.ASCII.GetString(File.ReadAllBytes(rec.Path), 0, DeepRecordStream.HeaderBytes);
            StartRaceProbe.Check("Scope recorder header uses board grid before host decimation",
                closed && header.Contains("\nrate 3700\n"));
            ui.CleanupFixture();
        }
        var unavailableBoard = new RaceBoard(1, false);
        using (var d = StartRaceProbe.Open(unavailableBoard))
        {
            var ui = RecordingFixture();
            string blockingFile = Path.Combine(Path.GetTempPath(), "scope-record-refusal-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(blockingFile, "not a directory");
            try
            {
                ui.TestLocalApplicationData = blockingFile;
                ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
                StartRaceProbe.Check("record creation failure continues run without claiming a writer",
                    ui._runDeepRecorder == null && ui.LastPrepared == null && d.State == DeviceState.Streaming);
                d.Stop(); ui.CleanupFixture();
            }
            finally { if (File.Exists(blockingFile)) File.Delete(blockingFile); }
        }
        var oldBoard = new RaceBoard(1, false);
        using (var d = StartRaceProbe.Open(oldBoard))
        {
            var ui = new ScopeStagingBlock { packedRawRequested = true, DeepRecordEnable = new FakeCheck { IsChecked = true } };
            ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
            StartRaceProbe.Check("Scope requested packing with an old board explicitly reports legacy",
                ui.SeenRequested && !ui.SeenPacked && ui._runDevice == d && d.State == DeviceState.Streaming);
            StartRaceProbe.Check("Scope running hint displays confirmed legacy rather than requested packing",
                ui.WireHint().Contains("ADC wire: legacy."));
            // Only presentation state is injected here: negotiation and its ACK
            // are separately exercised with the actual firmware C fixture.
            var active = typeof(EnfDevice).GetField("_packedRawActive", BindingFlags.Instance | BindingFlags.NonPublic);
            active.SetValue(d, true);
            StartRaceProbe.Check("Scope running hint displays only confirmed packed state",
                ui.WireHint().Contains("ADC wire: packed RAW v1 confirmed (16-bit escape possible)."));
            var waiting = new EnfPackedWireObservation { Streaming = true, Negotiated = true, ConfiguredBits = 10 };
            StartRaceProbe.Check("Scope width label distinguishes ACK from observed data",
                ui.WireStatus(waiting).Contains("waiting for data"));
            var observed = new EnfPackedWireObservation { Streaming = true, Negotiated = true,
                ConfiguredBits = 10, NarrowSamples = 320, Escape16Samples = 24 };
            StartRaceProbe.Check("Scope width label names accepted narrow and 16-bit escape grids",
                ui.WireStatus(observed).Contains("10b 320") && ui.WireStatus(observed).Contains("escape 16b 24"));
            StartRaceProbe.Check("Scope label does not claim a packed wire for legacy or idle",
                ui.WireStatus(new EnfPackedWireObservation { Streaming = true }) == "wire: LEGACY"
                && ui.WireStatus(new EnfPackedWireObservation()) == "wire: idle");
            active.SetValue(d, false);
            d.Stop();
            StartRaceProbe.Check("Scope wire hint does not claim an active format after stop", ui.WireHint() == "");
            ui.CleanupFixture();
        }
        var failureBoard = new RaceBoard(2, false);
        using (var d = StartRaceProbe.Open(failureBoard))
        {
            var ui = RecordingFixture(); bool threw = false; int initialStops = failureBoard.Stops;
            try { ui.Execute(d, new List<DeviceChannel> { channel, channel }, new List<int> { 0, 99 }, 1000000); }
            catch (IndexOutOfRangeException) { threw = true; }
            StartRaceProbe.Check("Scope actual staging rolls back a partial source mapping and best-effort stops",
                threw && failureBoard.Stops == initialStops + 1 && d.State == DeviceState.Idle && Subscribers(d) == 0
                && ui._sources[0] == null && ui._runDeviceTaps.Count == 0 && ui._runDeviceTapsFrozen.Length == 0
                && ui._runDevice == null, "threw=" + threw + " stops=" + failureBoard.Stops + " state=" + d.State + " subscribers=" + Subscribers(d) + " mapped=" + (ui._sources[0] != null) + " taps=" + ui._runDeviceTaps.Count + " frozen=" + ui._runDeviceTapsFrozen.Length + " run=" + (ui._runDevice != null));
            ui.CleanupFixture();
        }
        var rejectedBoard = new RaceBoard(2, false) { Status = 19 };
        using (var d = StartRaceProbe.Open(rejectedBoard))
        {
            var ui = RecordingFixture(); bool threw = false; int initialStops = rejectedBoard.Stops;
            try { ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000); }
            catch (Exception) { threw = true; }
            StartRaceProbe.Check("Scope actual staging unsubscribes after rejected START",
                threw && rejectedBoard.Stops == initialStops + 1 && d.State != DeviceState.Streaming && Subscribers(d) == 0
                && ui._runDeviceTaps.Count == 0 && ui._runDeviceTapsFrozen.Length == 0 && ui._sources[0] == null, "threw=" + threw + " stops=" + rejectedBoard.Stops + " state=" + d.State + " subscribers=" + Subscribers(d) + " taps=" + ui._runDeviceTaps.Count + " frozen=" + ui._runDeviceTapsFrozen.Length);
            StartRaceProbe.Check("rejected START transfers its partial recorder to retirement",
                ui._runDeepRecorder == null && ui.LastPrepared != null && ui.RegisteredTeardown != null
                && ui.RegisteredTeardown.Wait(5000) && ui.LastPrepared.WrittenSamples == 0);
            ui.CleanupFixture();
        }
        var timeoutBoard = new RaceBoard(2, false) { NoResponse = true };
        using (var d = StartRaceProbe.Open(timeoutBoard))
        {
            var ui = RecordingFixture(); bool threw = false;
            try { ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000); }
            catch (Exception) { threw = true; }
            StartRaceProbe.Check("START timeout retires the unverified partial recorder before restart",
                threw && d.State != DeviceState.Streaming && Subscribers(d) == 0
                && ui._runDeepRecorder == null && ui.LastPrepared != null
                && ui.RegisteredTeardown != null && ui.RegisteredTeardown.Wait(5000)
                && ui.LastPrepared.WrittenSamples == 0);
            ui.CleanupFixture();
        }
        // The selected planar path executes the same product staging block,
        // but retirement is a synchronous test stand-in, not the WPF gate.
        string previousPlanar = Environment.GetEnvironmentVariable("OCSFFT_PLANAR_LIVE");
        string previousShadow = Environment.GetEnvironmentVariable("OCSFFT_PLANAR_SHADOW");
        try
        {
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", "1");
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_SHADOW", null);
            var planarBoard = new RaceBoard(5, false);
            using (var d = StartRaceProbe.Open(planarBoard))
            {
                var ui = RecordingFixture();
                ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000);
                var tap = ui._sources[0] as DeviceStreamSource;
                double[] data = tap == null ? null : tap.Generate(128);
                bool exact = data != null && data.Length == 80;
                for (int i = 0; exact && i < data.Length; i++)
                    exact = Math.Abs(data[i] - ((1000.0 + i + 32768.0) / 65535.0 * 3.3)) < 1e-12;
                StartRaceProbe.Check("Scope planar staging replays START data and transfers the tap",
                    exact && ui._runDevice == d && ui._runDeviceTapsFrozen.Length == 1
                    && object.ReferenceEquals(tap, ui._runDeviceTapsFrozen[0]));
                d.Stop();
                StartRaceProbe.Check("Scope planar early recorder writes the complete START prefix", RecordHasPrefix(ui, tap, 80));
                ui.CleanupFixture();
            }
            var badPlanarBoard = new RaceBoard(2, false) { Status = 19 };
            using (var d = StartRaceProbe.Open(badPlanarBoard))
            {
                var ui = RecordingFixture(); bool threw = false;
                try { ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000); }
                catch (Exception) { threw = true; }
                StartRaceProbe.Check("Scope planar staging transfers failed-START subscriber to retirement",
                    threw && ui.RetiredPlanarSessions == 1 && Subscribers(d) == 0
                    && ui._runDeviceTaps.Count == 0 && ui._sources[0] == null);
                StartRaceProbe.Check("planar rejected START retires its partial recorder",
                    ui._runDeepRecorder == null && ui.RegisteredTeardown != null && ui.RegisteredTeardown.Wait(5000)
                    && ui.LastPrepared != null && ui.LastPrepared.WrittenSamples == 0);
                ui.CleanupFixture();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_LIVE", previousPlanar);
            Environment.SetEnvironmentVariable("OCSFFT_PLANAR_SHADOW", previousShadow);
        }
        var constructionBoard = new RaceBoard(0, false);
        using (var d = StartRaceProbe.Open(constructionBoard))
        {
            var ui = RecordingFixture(); bool threw = false; int initialStops = constructionBoard.Stops;
            try { ui.Execute(d, new List<DeviceChannel> { channel, new DeviceChannel() }, new List<int> { 0, 1 }, 1000000); }
            catch (ArgumentException) { threw = true; }
            StartRaceProbe.Check("Scope actual staging unsubscribes if a later tap cannot be constructed",
                threw && constructionBoard.Starts == 0 && constructionBoard.Stops == initialStops && Subscribers(d) == 0
                && ui._runDeviceTaps.Count == 0 && ui._runDeviceTapsFrozen.Length == 0 && ui._sources[0] == null, "threw=" + threw + " starts=" + constructionBoard.Starts + " stops=" + constructionBoard.Stops + " subscribers=" + Subscribers(d) + " taps=" + ui._runDeviceTaps.Count + " frozen=" + ui._runDeviceTapsFrozen.Length);
            ui.CleanupFixture();
        }
    }
}
