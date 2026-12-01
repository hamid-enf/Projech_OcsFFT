using System;
using System.Reflection;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

// A controlled, hidden-window integration test. This deliberately calls the
// actual rolling drain and consumers, but it is not a board, a displayed WPF
// window, a dispatcher lifecycle test, or a throughput benchmark.
internal static class ScopeRollingWindowIntegration
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private static FieldInfo Field(string name)
    {
        return typeof(OscilloscopeWindow).GetField(name, PrivateInstance)
            ?? throw new MissingFieldException(typeof(OscilloscopeWindow).FullName, name);
    }

    private static void Set(OscilloscopeWindow window, string name, object value)
    {
        Field(name).SetValue(window, value);
    }

    private static T Get<T>(OscilloscopeWindow window, string name)
    {
        return (T)Field(name).GetValue(window);
    }

    private sealed class Device : IPlanarAcquisitionDevice
    {
        public bool SupportsPlanarFrames { get { return true; } }
        public DeviceCapabilities Capabilities { get { return null; } }
        public DeviceState State { get { return DeviceState.Streaming; } }
        public event EventHandler<PlanarFrameEventArgs> PlanarDataAvailable;
        public event EventHandler<DeviceDataEventArgs> DataAvailable { add { } remove { } }
        public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
        public event EventHandler Completed { add { } remove { } }
        public void Open() { }
        public void Close() { }
        public void Configure(AcquisitionRequest request) { }
        public void Start() { }
        public void Stop() { }
        public void Dispose() { }
        public void Emit(PlanarFrameGroup frame)
        {
            var handler = PlanarDataAvailable;
            if (handler != null) handler(this, new PlanarFrameEventArgs(frame));
        }
    }

    public static void Run()
    {
        OscilloscopeWindow window = null;
        ScopeTapHub.Tap subscriber = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        PlanarLiveSession session = null;
        bool ok = false;
        string detail = "";
        try
        {
            window = new OscilloscopeWindow(null);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources");
            sources[0] = a; sources[2] = b;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0] = new ScopeChannel(); configs[2] = new ScopeChannel();
            Set(window, "_runDevice", device);
            Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            Set(window, "_runPlanarLive", true);
            Set(window, "_runFastMetrics", false);
            Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_running", true);
            Set(window, "_triggerMode", false);
            Set(window, "_hideChartRender", true);
            Set(window, "_drainGeneration", 1);
            Set(window, "_activeSampleRate", 500.0);
            Set(window, "_decimFactor", 2);
            Set(window, "_acquireMode", AcquireMode.Sample);
            Set(window, "_drainIn", null);
            Set(window, "_tickElapsedMs", 100000.0);
            Set(window, "_drainTickBudget", 1000);
            int n = sources.Length;
            var tapEnd = new long[n]; var rawEnd = new long[n]; var rates = new double[n];
            for (int i = 0; i < n; i++) { tapEnd[i] = -1; rawEnd[i] = -1; rates[i] = -1; }
            Set(window, "_tapWireEnd", tapEnd);
            Set(window, "_tapRawWireEnd", rawEnd);
            Set(window, "_tapWireRate", rates);
            Set(window, "_tapWireRatio", new long[n]);
            Set(window, "_pendingDrainSeam", new bool[n]);

            subscriber = ScopeTapHub.Subscribe();
            ScopeTapHub.RunStarted(n, 500, "rolling", 16, AcquisitionProvenance.Default, out producer);
            long gap0 = ScopeTapHub.Channels[0].GapSeq, gap2 = ScopeTapHub.Channels[2].GapSeq;
            var first = new short[128]; var firstB = new short[128];
            var second = new short[128]; var secondB = new short[128];
            for (int i = 0; i < 128; i++)
            {
                first[i] = (short)i; firstB[i] = (short)(1000 + i);
                second[i] = (short)(131 + i); secondB[i] = (short)(1131 + i);
            }
            var frame = new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = 128, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                Int16Planes = new[] { first, firstB }
            };
            device.Emit(frame);
            frame.FirstSampleIndex = 131; frame.Int16Planes = new[] { second, secondB };
            device.Emit(frame);

            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            bool delivered = (bool)drain.Invoke(window, new object[] { 1, context, session, 500.0, 2,
                System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, 259L });
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            var meters = Get<RunningMeasurements[]>(window, "_measurements");
            var pulled = Get<long[]>(window, "_chanPulledTotal");
            var deep0 = deep[0].ToArray(); var deep2 = deep[2].ToArray();
            var tail0 = new double[128]; var tail2 = new double[128];
            int taken0 = ScopeTapHub.Channels[0].SnapshotLatest(tail0);
            int taken2 = ScopeTapHub.Channels[2].SnapshotLatest(tail2);
            var snap = typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance);
            object[] deepArgs = { 0, null, null };
            bool snapshot = (bool)snap.Invoke(window, deepArgs);
            var seams = (int[])deepArgs[2];
            ok = delivered && a.EmitWireIndex == 259 && b.EmitWireIndex == 259
                && pulled[0] == 256 && pulled[2] == 256 && deep0.Length == 128 && deep2.Length == 128
                && taken0 == 64 && taken2 == 64 && ScopeTapHub.Channels[0].GapSeq == gap0 + 1
                && ScopeTapHub.Channels[2].GapSeq == gap2 + 1 && meters[0].Count == 64 && meters[2].Count == 64
                && snapshot && seams.Length == 1 && seams[0] == 64
                && Get<long>(window, "_pathRollingPlanarBlocks") == 4
                && Get<long>(window, "_pathLegacyChunkCalls") == 8;
            for (int i = 0; i < 128 && i < deep0.Length && i < deep2.Length; i++)
            {
                double expected = i < 64 ? 2 * i + 0.5 : 131 + 2 * (i - 64) + 0.5;
                ok &= Math.Abs(deep0[i] - expected) < 1e-12 && Math.Abs(deep2[i] - (expected + 1000)) < 1e-12;
                if (i < 64 && taken0 == 64 && taken2 == 64)
                    ok &= Math.Abs(tail0[i] - (131 + 2 * i + 0.5)) < 1e-12
                        && Math.Abs(tail2[i] - (1131 + 2 * i + 0.5)) < 1e-12;
            }
            detail = "delivered=" + delivered + " cursors=" + a.EmitWireIndex + "/" + b.EmitWireIndex
                + " pulled=" + pulled[0] + "/" + pulled[2] + " deep=" + deep0.Length + "/" + deep2.Length
                + " tap=" + taken0 + "/" + taken2 + " meter=" + meters[0].Count + "/" + meters[2].Count
                + " seams=" + (seams == null ? -1 : seams.Length)
                + " blocks=" + Get<long>(window, "_pathRollingPlanarBlocks")
                + " legacy=" + Get<long>(window, "_pathLegacyChunkCalls");
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (subscriber != null) subscriber.Dispose();
            if (window != null)
            {
                // Do not ask a real board teardown to retire our synthetic fixture.
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var sources = Get<ISampleSource[]>(window, "_sources");
                Array.Clear(sources, 0, sources.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "hidden scope synchronized rolling drain feeds real deep, measurement and tap consumers across gap", detail);
    }
}
