// Runs the actual Scope START staging block extracted verbatim at compile time.
// Other window/UI behavior is not under test and WPF is not executed here.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal static class ScopeStagingTests
{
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
    public static void Run()
    {
        var channel = new DeviceChannel { Id = "CH1" };
        var board = new RaceBoard(5, false);
        using (var d = StartRaceProbe.Open(board))
        {
            var ui = new ScopeStagingBlock();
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
            if (tap != null) tap.Dispose();
        }
        var oldBoard = new RaceBoard(1, false);
        using (var d = StartRaceProbe.Open(oldBoard))
        {
            var ui = new ScopeStagingBlock { packedRawRequested = true };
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
            foreach (var tap in ui._runDeviceTaps) tap.Dispose();
        }
        var failureBoard = new RaceBoard(2, false);
        using (var d = StartRaceProbe.Open(failureBoard))
        {
            var ui = new ScopeStagingBlock(); bool threw = false; int initialStops = failureBoard.Stops;
            try { ui.Execute(d, new List<DeviceChannel> { channel, channel }, new List<int> { 0, 99 }, 1000000); }
            catch (IndexOutOfRangeException) { threw = true; }
            StartRaceProbe.Check("Scope actual staging rolls back a partial source mapping and best-effort stops",
                threw && failureBoard.Stops == initialStops + 1 && d.State == DeviceState.Idle && Subscribers(d) == 0
                && ui._sources[0] == null && ui._runDeviceTaps.Count == 0 && ui._runDeviceTapsFrozen.Length == 0
                && ui._runDevice == null, "threw=" + threw + " stops=" + failureBoard.Stops + " state=" + d.State + " subscribers=" + Subscribers(d) + " mapped=" + (ui._sources[0] != null) + " taps=" + ui._runDeviceTaps.Count + " frozen=" + ui._runDeviceTapsFrozen.Length + " run=" + (ui._runDevice != null));
        }
        var rejectedBoard = new RaceBoard(2, false) { Status = 19 };
        using (var d = StartRaceProbe.Open(rejectedBoard))
        {
            var ui = new ScopeStagingBlock(); bool threw = false; int initialStops = rejectedBoard.Stops;
            try { ui.Execute(d, new List<DeviceChannel> { channel }, new List<int> { 0 }, 1000000); }
            catch (Exception) { threw = true; }
            StartRaceProbe.Check("Scope actual staging unsubscribes after rejected START",
                threw && rejectedBoard.Stops == initialStops + 1 && d.State != DeviceState.Streaming && Subscribers(d) == 0
                && ui._runDeviceTaps.Count == 0 && ui._runDeviceTapsFrozen.Length == 0 && ui._sources[0] == null, "threw=" + threw + " stops=" + rejectedBoard.Stops + " state=" + d.State + " subscribers=" + Subscribers(d) + " taps=" + ui._runDeviceTaps.Count + " frozen=" + ui._runDeviceTapsFrozen.Length);
        }
        var constructionBoard = new RaceBoard(0, false);
        using (var d = StartRaceProbe.Open(constructionBoard))
        {
            var ui = new ScopeStagingBlock(); bool threw = false; int initialStops = constructionBoard.Stops;
            try { ui.Execute(d, new List<DeviceChannel> { channel, new DeviceChannel() }, new List<int> { 0, 1 }, 1000000); }
            catch (ArgumentException) { threw = true; }
            StartRaceProbe.Check("Scope actual staging unsubscribes if a later tap cannot be constructed",
                threw && constructionBoard.Starts == 0 && constructionBoard.Stops == initialStops && Subscribers(d) == 0
                && ui._runDeviceTaps.Count == 0 && ui._runDeviceTapsFrozen.Length == 0 && ui._sources[0] == null, "threw=" + threw + " starts=" + constructionBoard.Starts + " stops=" + constructionBoard.Stops + " subscribers=" + Subscribers(d) + " taps=" + ui._runDeviceTaps.Count + " frozen=" + ui._runDeviceTapsFrozen.Length);
        }
    }
}
