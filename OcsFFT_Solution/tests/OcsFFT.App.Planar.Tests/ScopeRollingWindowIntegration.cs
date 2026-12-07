using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Enf.OcsFFT.Core.Capture;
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

    private sealed class PlainSource : ISampleSource
    {
        private long _emitted;
        public double SampleRateHz { get { return 1000; } }
        public long SamplesEmitted { get { return _emitted; } }
        public double[] Generate(int count)
        {
            var values = new double[64];
            for (int i = 0; i < values.Length; i++) values[i] = i;
            _emitted += values.Length;
            return values;
        }
        public void Reset() { _emitted = 0; }
    }

    private sealed class FiniteSegmentSource : ISampleSource
    {
        private long _emitted;
        public double SampleRateHz { get { return 1000; } }
        public long SamplesEmitted { get { return _emitted; } }
        public double[] Generate(int count)
        {
            if (_emitted != 0) return new double[0];
            var values = new double[64];
            for (int i = 0; i < values.Length; i++) values[i] = i;
            _emitted = values.Length;
            return values;
        }
        public void Reset() { _emitted = 0; }
    }

    public static void Run()
    {
        foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
            AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            RunMode(mode);
        RunLongStopSnapshot();
        RunLegacyFallback();
        foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
            AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            RunStatefulDrainParity(mode);
        RunControlChangeParity();
        RunRollingDisplayTransitions();
        RunRollingMathGap();
        RunRollingMathShortWarmChunks();
        RunStaggeredMathWarmHistory();
        RunTickMathDisplay(AcquireMode.Sample, 3, false);
        RunTickMathDisplay(AcquireMode.HighRes, 3, false);
        RunTickMathDisplay(AcquireMode.HighRes, 1, false);
        RunTickMathDisplay(AcquireMode.Sample, 3, true);
        RunTickLateMathAfterModeChange(false);
        RunTickLateMathAfterModeChange(true);
        RunTickMathVariables("n + 0*lp(CH1, 1)", false, false);
        RunTickMathVariables("t + 0*lp(CH1, 1)", true, false);
        RunTickMathVariables("n + 0*lp(CH1, 1)", false, true);
        RunTickMathVariables("t + 0*lp(CH1, 1)", true, true);
        RunMirrorGeometryHistory();
        RunDerivedClockOwnership();
        foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
            AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
        {
            RunTickShortTail(mode, false);
            RunTickShortTail(mode, true);
        }
        RunBorrowedRollingLog(1);
        RunBorrowedRollingLog(3);
        RunDirectLoggerConditioningRetry();
        RunDirectLoggerRateEpochs();
        RunDirectLoggerPairTail(AcquireMode.PeakDetect);
        RunDirectLoggerPairTail(AcquireMode.Envelope);
        RunDirectLoggerPairGap(1);
        RunDirectLoggerPairGap(3);
        RunDirectLoggerNonfinitePositions();
        RunDirectXyNonfinitePositions();
        RunSegmentedBorrowed(false, false);
        RunSegmentedBorrowed(false, true);
        RunSegmentedBorrowed(true, false);
        RunSegmentedFallback();
        foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
            AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
        {
            RunAutoGapSweep(mode);
            RunAutoInterveningProbe(mode);
        }
        RunAutoGeometryChange("ratio");
        RunAutoGeometryChange("transient-mode");
        RunAutoGeometryChange("unrelated-depth");
        RunAutoShortGap(AcquireMode.Sample);
        RunAutoShortGap(AcquireMode.Average);
        foreach (AcquireMode mode in new[] { AcquireMode.PeakDetect, AcquireMode.HighRes })
        {
            RunAutoOddPairs(mode, false);
            RunAutoOddPairs(mode, true);
        }
        RunAutoNonPlanarFallback();
        RunAutoShortReadAllocation();
        foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
            AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            RunAutoRunReset(mode);
        foreach (string scenario in new[] { "missing", "mixed", "foreign", "skew" })
            RunAutoInvalidMapping(scenario);
        RunBorrowedAllocationComparison();
        foreach (string scenario in new[] { "gap", "rate-edit", "continuous" })
            RunRollingOrdinalExhaustion(scenario);
        RunRollingFaultRetirement();
        RunRollingTickMappingPolicy();
        RunStalledMeasurementPolicy();
    }

    private static void RunStalledMeasurementPolicy()
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null);
            PrepareParityWindow(window, AcquireMode.Sample);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            Get<RunningMeasurements[]>(window, "_measurements")[0].Add(new double[] { -1, 1, -1, 1 });
            Set(window, "_runPlanarShadow", session); Set(window, "_runPlanarLive", true);
            Set(window, "_runDevice", device); Set(window, "_running", true);
            Set(window, "_planarProgressOwner", session); Set(window, "_planarIngressStalled", true);
            var scpi = window.CreateScpiInstrument();
            bool refused = true;
            foreach (bool triggered in new[] { false, true })
            {
                Set(window, "_triggerMode", triggered);
                var m = scpi.Measure(1);
                refused &= m.Count == 0 && double.IsNaN(m.Mean) && double.IsNaN(m.FrequencyHz);
            }
            Set(window, "_running", false); Set(window, "_stoppedAfterPlanarIngressStall", true);
            var stopped = scpi.Measure(1);
            bool stoppedRefused = stopped.Count == 0 && double.IsNaN(stopped.Vpp);
            typeof(OscilloscopeWindow).GetMethod("ResetFastMetricSnapshots", PrivateInstance).Invoke(window, null);
            var restored = scpi.Measure(1);
            ok = refused && stoppedRefused && restored.Count == 4 && !double.IsNaN(restored.Vpp);
            detail = "live=" + refused + " stopped=" + stoppedRefused + " resetCount=" + restored.Count;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_planarProgressOwner", null); window.Close();
            }
            if (session != null) session.Dispose(); device.Dispose();
        }
        SelfTestHost.Check(ok, "SCPI refuses stale planar metrology live and after Stop until reset", detail);
    }

    // Drive the production segmented loop with three full 4096-sample
    // borrowed blocks. The gap variant leaves an actual trigger incomplete;
    // the final gap also guarantees a bounded exit if no trigger fires.
    private static void RunSegmentedBorrowed(bool gap, bool paired)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_triggerMode", true); Set(window, "_activeSampleRate", 1000.0);
            Set(window, "_decimFactor", 1); Set(window, "_triggerGeneration", 1);
            Set(window, "_trigChannel", 0); Set(window, "_trigType", paired ? 11 : 0);
            Set(window, "_trigLevel", 0.0); Set(window, "_trigEdge", TriggerEdge.Rising);
            Set(window, "_trigCoupling", TriggerCoupling.DC); Set(window, "_sdivIndex", gap ? 12 : 0);
            Set(window, "_segmentCount", gap ? 2 : 3);
            if (paired)
            {
                Set(window, "_shDataChannel", 2); Set(window, "_shDataLevel", 0.0);
                Set(window, "_shSetup", 0.002); Set(window, "_shHold", 0.0);
                Set(window, "_trigHyst", 0.0); Set(window, "_holdoffSeconds", 0.0);
            }
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            int n = gap ? 4096 : 12288;
            var x = new short[n]; var y = new short[n];
            for (int i = 0; i < n; i++) { x[i] = -10; y[i] = paired ? (short)-10 : (short)(i % 1000); }
            if (gap) { x[4094] = 10; x[4095] = 10; }
            else
            {
                x[100] = 10; x[4200] = 10; x[8300] = 10;
                if (paired) { y[100] = 10; y[4200] = 10; y[8300] = 10; }
            }
            Action<long, short[], short[]> emit = delegate(long start, short[] left, short[] right)
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = left.Length,
                    SampleRateHz = 1000, Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { left, right } });
            };
            emit(0, x, y); emit(n + 5, new short[] { 10, 10, 10, 10 }, new short[] { 999, 999, 999, 999 });
            bool fault = (bool)typeof(OscilloscopeWindow).GetMethod("RunSegmentedCapture", PrivateInstance)
                .Invoke(window, new object[] { 1, null, null });
            var entries = Get<HistoryStore>(window, "_history").Entries();
            bool values = entries.Count == (gap ? 1 : 3);
            if (values && !gap)
            {
                int[] events = { 8300, 4200, 100 };
                for (int k = 0; k < events.Length; k++)
                {
                    var e = entries[k];
                    values &= e.SampleRateHz == 1000 && e.Channels.Length == 2
                        && e.Channels[0].Length == 2 && e.Channels[1].Length == 2
                        && e.Channels[0][0] == -10 && e.Channels[0][1] == 10
                        && e.Channels[1][0] == (paired ? -10 : (events[k] - 1) % 1000)
                        && e.Channels[1][1] == (paired ? 10 : events[k] % 1000);
                }
            }
            else if (values)
            {
                var e = entries[0];
                values &= e.Detail.Contains("partial") && e.SampleRateHz == 1000 && e.Channels.Length == 2
                    && e.Channels[0].Length == 7 && e.Channels[1].Length == 7;
                for (int i = 0; values && i < 7; i++)
                    values &= e.Channels[0][i] == (i < 5 ? -10 : 10) && e.Channels[1][i] == (4089 + i) % 1000;
            }
            long end = gap ? n + 9 : n;
            ok = values && fault == gap && a.EmitWireIndex == end && b.EmitWireIndex == end
                && Get<long>(window, "_pathSegmentPlanarBlocks") == (gap ? 2 : 3);
            detail = "values=" + values + " fault=" + fault + " entries=" + entries.Count
                + " cursor=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "segmented real planar " + (paired ? "setup/hold " : "edge ")
            + (gap ? "keeps pre-gap partial" : "retains history through borrowed reuse"), detail);
    }

    private static void RunSegmentedFallback()
    {
        OscilloscopeWindow window = null; bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_triggerMode", true); Set(window, "_activeSampleRate", 1000.0);
            Set(window, "_decimFactor", 1); Set(window, "_triggerGeneration", 1); Set(window, "_sdivIndex", 0);
            Set(window, "_trigChannel", 0); Set(window, "_trigType", 0); Set(window, "_segmentCount", 1);
            Set(window, "_trigLevel", 31.5); Set(window, "_trigEdge", TriggerEdge.Rising);
            Set(window, "_trigCoupling", TriggerCoupling.DC);
            Get<ScopeChannel[]>(window, "_chanCfg")[0].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            var source = new FiniteSegmentSource(); Get<ISampleSource[]>(window, "_sources")[0] = source;
            bool fault = (bool)typeof(OscilloscopeWindow).GetMethod("RunSegmentedCapture", PrivateInstance)
                .Invoke(window, new object[] { 1, null, null });
            var entries = Get<HistoryStore>(window, "_history").Entries();
            ok = !fault && source.SamplesEmitted == 64 && entries.Count == 1
                && entries[0].Channels.Length == 1 && entries[0].Channels[0].Length == 2
                && entries[0].Channels[0][0] == 31 && entries[0].Channels[0][1] == 32
                && Get<long>(window, "_pathSegmentPlanarBlocks") == 0;
            detail = "fault=" + fault + " entries=" + entries.Count + " emitted=" + source.SamplesEmitted;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
        }
        SelfTestHost.Check(ok, "segmented real nonplanar fallback still captures on its own source", detail);
    }

    private static void PrepareParityWindow(OscilloscopeWindow window, AcquireMode mode)
    {
        var configs = Get<ScopeChannel[]>(window, "_chanCfg");
        foreach (int ch in new[] { 0, 2 })
        {
            configs[ch] = new ScopeChannel();
            configs[ch].Configure(1, ChannelCoupling.AC, true, ch == 2, 2, 3);
            configs[ch].SetSampleRate(1000.0 / 3);
        }
        Set(window, "_running", true); Set(window, "_triggerMode", false);
        Set(window, "_hideChartRender", true); Set(window, "_runFastMetrics", false);
        Set(window, "_drainGeneration", 1); Set(window, "_activeSampleRate", 1000.0 / 3);
        Set(window, "_decimFactor", 3); Set(window, "_acquireMode", mode); Set(window, "_drainIn", null);
        Set(window, "_tickElapsedMs", 100000.0); Set(window, "_drainTickBudget", 1000);
        int n = Get<ISampleSource[]>(window, "_sources").Length;
        var ends = new long[n]; var rawEnds = new long[n]; var rates = new double[n];
        for (int i = 0; i < n; i++) { ends[i] = -1; rawEnds[i] = -1; rates[i] = -1; }
        Set(window, "_tapWireEnd", ends); Set(window, "_tapRawWireEnd", rawEnds);
        Set(window, "_tapWireRate", rates); Set(window, "_tapWireRatio", new long[n]);
        Set(window, "_pendingDrainSeam", new bool[n]);
        SetParityInputs(window, mode, 16);
    }

    // A fresh immutable-for-the-tick input object, like production's
    // published snapshot. The caller changes it only between drains.
    private static void SetParityInputs(OscilloscopeWindow window, AcquireMode mode, int depth, bool drawXy = false)
    {
        int n = Get<ISampleSource[]>(window, "_sources").Length;
        Type inputType = typeof(OscilloscopeWindow).GetNestedType("DrainInputs", BindingFlags.NonPublic);
        object input = Activator.CreateInstance(inputType, true);
        inputType.GetField("ActiveSampleRate").SetValue(input, 1000.0 / 3);
        inputType.GetField("DecimFactor").SetValue(input, 3);
        inputType.GetField("AcquireMode").SetValue(input, mode);
        inputType.GetField("AvgCount").SetValue(input, depth);
        inputType.GetField("FastMetrics").SetValue(input, false);
        var visible = new bool[n]; var vdiv = new double[n];
        for (int i = 0; i < n; i++) vdiv[i] = 1;
        if (drawXy) { visible[0] = true; visible[2] = true; }
        inputType.GetField("Visible").SetValue(input, visible);
        inputType.GetField("Vdiv").SetValue(input, vdiv);
        inputType.GetField("Position").SetValue(input, new double[n]);
        inputType.GetField("XOffsetSeconds").SetValue(input, new double[n]);
        inputType.GetField("DisplayMode").SetValue(input, drawXy ? 1 : 0);
        inputType.GetField("XyX").SetValue(input, 0);
        inputType.GetField("XyY").SetValue(input, 2);
        Set(window, "_drainIn", input);
    }

    private static short ParityValue(int ch, int index)
    {
        return (short)(ch == 0 ? (index * 31) % 97 - 48 : (index * 17) % 73 - 36);
    }

    private static void RunStatefulDrainParity(AcquireMode mode)
    {
        OscilloscopeWindow planarWindow = null, legacyWindow = null;
        ScopeTapHub.Tap subscriber = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        PlanarLiveSession session = null;
        bool ok = false;
        string detail = "";
        try
        {
            planarWindow = new OscilloscopeWindow(null); legacyWindow = new OscilloscopeWindow(null);
            PrepareParityWindow(planarWindow, mode); PrepareParityWindow(legacyWindow, mode);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(planarWindow, "_sources");
            sources[0] = a; sources[2] = b;
            Set(planarWindow, "_runDevice", device); Set(planarWindow, "_runPlanarShadow", session);
            Set(planarWindow, "_runPlanarLive", true); Set(planarWindow, "_runXferFamily", WireFamily.Average);
            Set(planarWindow, "_runPlanarSourcesFrozen", new[] { a, b });
            foreach (var span in new[] { new[] { 0, 131 }, new[] { 136, 192 } })
            {
                var x = new short[span[1]]; var y = new short[span[1]];
                for (int i = 0; i < x.Length; i++)
                { x[i] = ParityValue(0, span[0] + i); y[i] = ParityValue(2, span[0] + i); }
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = span[0], SampleCount = span[1], SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y }
                });
            }
            int channelCount = sources.Length;
            double acquiredRate = mode == AcquireMode.HighRes ? 1000.0 / 6 : 1000.0 / 3;
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            subscriber = ScopeTapHub.Subscribe();
            ScopeTapHub.RunStarted(channelCount, acquiredRate, "rolling", 16, AcquisitionProvenance.Default, out producer);
            long planarGap0 = ScopeTapHub.Channels[0].GapSeq, planarGap2 = ScopeTapHub.Channels[2].GapSeq;
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            bool delivered = (bool)drain.Invoke(planarWindow, new object[] { 1, context, session, 1000.0 / 3, 3,
                System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, 328L });
            var planarDeep = Get<ScopeAcquisition.DeepRing[]>(planarWindow, "_deepBuffer");
            var actual0 = planarDeep[0].ToArray(); var actual2 = planarDeep[2].ToArray();
            var planarTail0 = new double[128]; var planarTail2 = new double[128];
            int planarCount0 = ScopeTapHub.Channels[0].SnapshotLatest(planarTail0);
            int planarCount2 = ScopeTapHub.Channels[2].SnapshotLatest(planarTail2);
            long gaps0 = ScopeTapHub.Channels[0].GapSeq - planarGap0, gaps2 = ScopeTapHub.Channels[2].GapSeq - planarGap2;
            ScopeTapHub.TryRunStopped(producer); producer = null;

            ScopeTapHub.RunStarted(channelCount, acquiredRate, "rolling", 16, AcquisitionProvenance.Default, out producer);
            long legacyGap0 = ScopeTapHub.Channels[0].GapSeq, legacyGap2 = ScopeTapHub.Channels[2].GapSeq;
            object legacyContext = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo legacy = typeof(OscilloscopeWindow).GetMethod("ProcessAcquiredChunk", PrivateInstance, null,
                new[] { typeof(int), typeof(double[]), typeof(bool), typeof(long), contextType }, null);
            int[] starts = { 0, 64, 128, 136, 200, 264 };
            int[] lengths = { 64, 64, 3, 64, 64, 64 };
            for (int k = 0; k < starts.Length; k++)
                foreach (int ch in new[] { 0, 2 })
                {
                    var data = new double[lengths[k]];
                    for (int i = 0; i < data.Length; i++) data[i] = ParityValue(ch, starts[k] + i);
                    legacy.Invoke(legacyWindow, new object[] { ch, data, k == 2, (long)starts[k], legacyContext });
                }
            var legacyDeep = Get<ScopeAcquisition.DeepRing[]>(legacyWindow, "_deepBuffer");
            var expected0 = legacyDeep[0].ToArray(); var expected2 = legacyDeep[2].ToArray();
            var legacyTail0 = new double[128]; var legacyTail2 = new double[128];
            int legacyCount0 = ScopeTapHub.Channels[0].SnapshotLatest(legacyTail0);
            int legacyCount2 = ScopeTapHub.Channels[2].SnapshotLatest(legacyTail2);
            var planarMeters = Get<RunningMeasurements[]>(planarWindow, "_measurements");
            var legacyMeters = Get<RunningMeasurements[]>(legacyWindow, "_measurements");
            bool sameMetrics = true;
            foreach (int ch in new[] { 0, 2 })
            {
                var p = planarMeters[ch]; var l = legacyMeters[ch];
                sameMetrics &= p.Count > 0 && p.Count == l.Count
                    && Math.Abs(p.Min - l.Min) < 1e-9 && Math.Abs(p.Max - l.Max) < 1e-9
                    && Math.Abs(p.Mean - l.Mean) < 1e-9 && Math.Abs(p.Rms - l.Rms) < 1e-9;
            }
            MethodInfo snap = typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance);
            object[] planarSnap = { 0, null, null }, legacySnap = { 0, null, null };
            bool gotBoth = (bool)snap.Invoke(planarWindow, planarSnap) && (bool)snap.Invoke(legacyWindow, legacySnap);
            var planarSeams = (int[])planarSnap[2]; var legacySeams = (int[])legacySnap[2];
            bool sameSeams = gotBoth && planarSeams.Length == legacySeams.Length;
            for (int i = 0; sameSeams && i < planarSeams.Length; i++) sameSeams &= planarSeams[i] == legacySeams[i];
            ok = delivered && a.EmitWireIndex == 328 && b.EmitWireIndex == 328
                && Same(actual0, expected0) && Same(actual2, expected2)
                && planarCount0 == legacyCount0 && planarCount2 == legacyCount2 && sameSeams
                && gaps0 == ScopeTapHub.Channels[0].GapSeq - legacyGap0
                && gaps2 == ScopeTapHub.Channels[2].GapSeq - legacyGap2
                && sameMetrics
                && Get<long>(planarWindow, "_pathLegacyChunkCalls") == 0
                && Get<long>(legacyWindow, "_pathLegacyChunkCalls") == 12;
            for (int i = 0; ok && i < planarCount0; i++) ok &= planarTail0[i] == legacyTail0[i];
            for (int i = 0; ok && i < planarCount2; i++) ok &= planarTail2[i] == legacyTail2[i];
            detail = "delivered=" + delivered + " cursors=" + a.EmitWireIndex + "/" + b.EmitWireIndex
                + " deep=" + actual0.Length + "/" + expected0.Length + " tap=" + planarCount0 + "/" + legacyCount0
                + " gaps=" + gaps0 + "/" + (ScopeTapHub.Channels[0].GapSeq - legacyGap0)
                + " seams=" + sameSeams + " metrics=" + sameMetrics;
        }
        catch (Exception ex) { detail = ex.ToString(); ok = false; }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (subscriber != null) subscriber.Dispose();
            if (planarWindow != null)
            {
                Set(planarWindow, "_running", false); Set(planarWindow, "_runPlanarLive", false);
                Set(planarWindow, "_runDevice", null); Set(planarWindow, "_runPlanarShadow", null);
                Set(planarWindow, "_runPlanarSourcesFrozen", null);
                var attachedSources = Get<ISampleSource[]>(planarWindow, "_sources");
                Array.Clear(attachedSources, 0, attachedSources.Length);
                planarWindow.Close();
            }
            if (legacyWindow != null) { Set(legacyWindow, "_running", false); legacyWindow.Close(); }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "planar and legacy " + mode + " agree for AC/BW, D=3 and odd gap boundary", detail);
    }

    private sealed class EditReplay
    {
        public double[][][] Deep, Tap;
        public int[][][] Seams;
        public long[][] GapSeq, ChartHeld;
        public long[] ChartDrops;
        public bool[] XyMatchesTail;
        public bool Delivered = true;
        public long LegacyCalls, Cursor0, Cursor2;
    }

    // Exercise real consumers across successive drains while the frozen
    // geometry changes. This is controlled injection, not the WPF control
    // handler, normal run/stop lifecycle, or a hardware throughput test.
    private static EditReplay ReplayControlChanges(bool planar, bool drawXy = false, bool gapOnRateChange = false)
    {
        var modes = new[] { AcquireMode.Sample, AcquireMode.Sample, AcquireMode.Sample,
            AcquireMode.HighRes, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope,
            AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.PeakDetect };
        var depths = new[] { 16, 8, 16, 16, 16, 16, 16, 16, 16, 8 };
        // The real pump admits whole 64-sample slices at this clock; 64 is
        // deliberately not divisible by D=3, so each tick still tests carry.
        var lengths = new[] { 64, 64, 64, 64, 64, 64, 64, 64, 64, 64 };
        var result = new EditReplay { Deep = new double[modes.Length][][],
            Tap = new double[modes.Length][][], Seams = new int[modes.Length][][],
            GapSeq = new long[modes.Length][], ChartHeld = new long[modes.Length][],
            ChartDrops = new long[modes.Length], XyMatchesTail = new bool[modes.Length] };
        OscilloscopeWindow window = null;
        PlanarLiveSession session = null;
        ScopeTapHub.Tap subscriber = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        try
        {
            window = new OscilloscopeWindow(null);
            PrepareParityWindow(window, AcquireMode.Sample);
            var sources = Get<ISampleSource[]>(window, "_sources");
            Type gridType = typeof(OscilloscopeWindow).GetNestedType("DrainGridIdentity", BindingFlags.NonPublic);
            Set(window, "_drainGridIdentity", Array.CreateInstance(gridType, sources.Length));
            var chart = Get<Enf.OcsFFT.App.Controls.NativeScopeChart>(window, "ScopeChart");
            if (drawXy)
            {
                Set(window, "_hideChartRender", false);
                chart.BeginFixedFifoStream(4096);
                chart.SetLineClockDomain(0, device); chart.SetLineClockDomain(2, device);
            }
            PlanarChannelStreamSource a = null, b = null;
            if (planar)
            {
                session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                    new[] { "CH1", "CH3" });
                a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
                sources[0] = a; sources[2] = b;
                Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
                Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
                Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            }
            subscriber = ScopeTapHub.Subscribe();
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            long[] initialGaps = { ScopeTapHub.Channels[0].GapSeq, ScopeTapHub.Channels[2].GapSeq };
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            MethodInfo legacy = typeof(OscilloscopeWindow).GetMethod("ProcessAcquiredChunk", PrivateInstance, null,
                new[] { typeof(int), typeof(double[]), typeof(bool), typeof(long), contextType }, null);
            MethodInfo snap = typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance);
            int cursor = 0;
            for (int k = 0; k < modes.Length; k++)
            {
                if (gapOnRateChange && k == 3) cursor += 5;
                SetParityInputs(window, modes[k], depths[k], drawXy);
                var x = new short[lengths[k]]; var y = new short[lengths[k]];
                for (int i = 0; i < lengths[k]; i++)
                { x[i] = ParityValue(0, cursor + i); y[i] = ParityValue(2, cursor + i); }
                if (planar)
                {
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = cursor, SampleCount = x.Length,
                        SampleRateHz = 1000, Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { x, y } });
                    result.Delivered &= (bool)drain.Invoke(window, new object[] { 1, context, session, 1000.0 / 3, 3,
                        System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, (long)x.Length });
                }
                else
                {
                    for (int p = 0; p < 2; p++)
                    {
                        short[] data = p == 0 ? x : y;
                        var values = new double[data.Length];
                        for (int i = 0; i < data.Length; i++) values[i] = data[i];
                        legacy.Invoke(window, new object[] { p == 0 ? 0 : 2, values, false, (long)cursor, context });
                    }
                }
                cursor += x.Length;
                result.Deep[k] = new double[2][]; result.Tap[k] = new double[2][];
                result.Seams[k] = new int[2][]; result.GapSeq[k] = new long[2];
                result.ChartHeld[k] = new long[2];
                for (int p = 0; p < 2; p++)
                {
                    int ch = p == 0 ? 0 : 2;
                    result.Deep[k][p] = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[ch].ToArray();
                    object[] args = { ch, null, null };
                    result.Seams[k][p] = (bool)snap.Invoke(window, args) ? (int[])args[2] : new int[0];
                    var tap = new double[128];
                    int count = ScopeTapHub.Channels[ch].SnapshotLatest(tap);
                    result.Tap[k][p] = new double[count]; Array.Copy(tap, result.Tap[k][p], count);
                    result.GapSeq[k][p] = ScopeTapHub.Channels[ch].GapSeq - initialGaps[p];
                    if (drawXy) result.ChartHeld[k][p] = chart.StreamMirrorHeld(ch);
                }
                if (drawXy)
                {
                    result.ChartDrops[k] = chart.StreamBackwardChunkDrops();
                    double[] xs, ys;
                    bool paired = chart.TrySnapshotXyPair(0, 2, 512, 512, out xs, out ys);
                    result.XyMatchesTail[k] = paired && xs.Length > 1 && ys.Length == xs.Length
                        && Math.Abs(xs[xs.Length - 1] - result.Deep[k][0][result.Deep[k][0].Length - 1]) < 1e-9
                        && Math.Abs(ys[ys.Length - 1] - result.Deep[k][1][result.Deep[k][1].Length - 1]) < 1e-9;
                }
            }
            result.LegacyCalls = Get<long>(window, "_pathLegacyChunkCalls");
            if (planar) { result.Cursor0 = a.EmitWireIndex; result.Cursor2 = b.EmitWireIndex; }
            return result;
        }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (subscriber != null) subscriber.Dispose();
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
    }

    private static void RunControlChangeParity()
    {
        bool ok = false; string detail = "";
        try
        {
            EditReplay p = ReplayControlChanges(true), l = ReplayControlChanges(false);
            ok = p.Delivered && p.LegacyCalls == 0 && l.LegacyCalls == 20 && p.Cursor0 == 640 && p.Cursor2 == 640;
            // The first 64 inputs leave a partial D=3 group. An irrelevant
            // depth edit must retain it and introduce no seam.
            for (int ch = 0; ch < 2; ch++)
                ok &= p.Deep[0][ch].Length == 21 && p.Deep[1][ch].Length == 42 && p.Seams[1][ch].Length == 0;
            for (int k = 0; k < p.Deep.Length; k++)
                for (int ch = 0; ch < 2; ch++)
                {
                    bool stage = Same(p.Deep[k][ch], l.Deep[k][ch]) && Same(p.Tap[k][ch], l.Tap[k][ch])
                        && p.GapSeq[k][ch] == l.GapSeq[k][ch]
                        && p.Seams[k][ch].Length == l.Seams[k][ch].Length;
                    for (int s = 0; stage && s < p.Seams[k][ch].Length; s++)
                        stage &= p.Seams[k][ch][s] == l.Seams[k][ch][s];
                    if (!stage) detail += " stage=" + k + " ch=" + ch
                        + " deep=" + p.Deep[k][ch].Length + "/" + l.Deep[k][ch].Length
                        + " seams=" + p.Seams[k][ch].Length + "/" + l.Seams[k][ch].Length;
                    ok &= stage;
                }
            detail += " cursors=" + p.Cursor0 + "/" + p.Cursor2 + " calls=" + p.LegacyCalls + "/" + l.LegacyCalls;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        SelfTestHost.Check(ok, "planar and legacy rolling agree across frozen mode/depth edits and partial groups", detail);
    }

    private static void RunRollingDisplayTransitions()
    {
        bool ok = false; string detail = "";
        try
        {
            EditReplay replay = ReplayControlChanges(true, true);
            ok = replay.Delivered && replay.LegacyCalls == 0;
            for (int k = 0; k < replay.Deep.Length; k++)
            {
                bool stage = replay.ChartDrops[k] == 0 && replay.XyMatchesTail[k]
                    && replay.ChartHeld[k][0] == replay.Deep[k][0].Length
                    && replay.ChartHeld[k][1] == replay.Deep[k][1].Length;
                if (!stage) detail += " stage=" + k + " drops=" + replay.ChartDrops[k]
                    + " held=" + replay.ChartHeld[k][0] + "/" + replay.Deep[k][0].Length
                    + " xy=" + replay.XyMatchesTail[k];
                ok &= stage;
            }
            // Five missing input samples coincide with the switch to D=3
            // HighRes (six inputs/output): exactly one output-grid gap,
            // never a dropped waveform or a rate-induced synthetic hole.
            EditReplay gap = ReplayControlChanges(true, true, true);
            ok &= gap.Delivered && gap.Cursor0 == 645 && gap.Cursor2 == 645;
            for (int k = 0; k < gap.Deep.Length; k++)
            {
                int missing = k >= 3 ? 1 : 0;
                bool stage = gap.ChartDrops[k] == 0 && gap.XyMatchesTail[k]
                    && gap.ChartHeld[k][0] == gap.Deep[k][0].Length + missing
                    && gap.ChartHeld[k][1] == gap.Deep[k][1].Length + missing
                    && gap.GapSeq[k][0] == missing && gap.GapSeq[k][1] == missing;
                if (!stage) detail += " gap-stage=" + k + " drops=" + gap.ChartDrops[k]
                    + " held=" + gap.ChartHeld[k][0] + "/" + gap.Deep[k][0].Length
                    + " noted=" + gap.GapSeq[k][0] + " xy=" + gap.XyMatchesTail[k];
                ok &= stage;
            }
        }
        catch (Exception ex) { detail = ex.ToString(); }
        SelfTestHost.Check(ok, "rolling XY mirrors retain contiguous samples across rate-changing mode edits", detail);
    }

    // Real planar drain -> shared MathTickAdd -> EvaluateMathAligned. The
    // test drives the same methods at tick boundaries, not the Dispatcher or
    // actual formula editor. Both referenced channels share the observed gap.
    private static double RunMathStep(bool gap, out long anchor, out long cursor, out int warmWant,
        string formula = "lp(CH1, 10) + lp(CH3, 10)", string nextFormula = null, bool recreate = false)
    {
        OscilloscopeWindow window = null;
        PlanarLiveSession session = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            configs[2].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            Set(window, "_mathFormula", formula);
            typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            MethodInfo evaluate = typeof(OscilloscopeWindow).GetMethod("EvaluateMathAligned", PrivateInstance);
            double first = double.NaN; anchor = -1;
            for (int k = 0; k < 2; k++)
            {
                if (k == 1 && nextFormula != null) Set(window, "_mathFormula", nextFormula);
                if (k == 1 && recreate)
                {
                    typeof(OscilloscopeWindow).GetMethod("MathTickStop", PrivateInstance).Invoke(window, null);
                    typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
                }
                int start = k == 0 ? 0 : (gap ? 69 : 64);
                var x = new short[64]; var y = new short[64];
                for (int i = 0; i < 64; i++) { x[i] = (short)(k == 0 ? 0 : 100); y[i] = (short)(k == 0 ? 0 : 40); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                bool delivered = (bool)drain.Invoke(window, new object[] { 1, context, session, 1000.0 / 3, 3,
                    System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, 64L });
                if (!delivered) throw new InvalidOperationException("Planar math test did not drain.");
                object[] args = { 1000.0 / 3, 0L };
                var values = (double[])evaluate.Invoke(window, args);
                if (values.Length == 0) throw new InvalidOperationException("Planar math test emitted no samples.");
                if (k == 1) { first = values[0]; anchor = (long)args[1]; }
            }
            cursor = a.EmitWireIndex;
            warmWant = Get<int>(window, "_mathWarmWant");
            if (cursor != b.EmitWireIndex || Get<long>(window, "_pathLegacyChunkCalls") != 0)
                throw new InvalidOperationException("Planar math source cursors or legacy counter disagree.");
            return first;
        }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
    }

    private static void RunRollingMathGap()
    {
        bool ok = false; string detail = "";
        try
        {
            long contiguousStart, contiguousEnd, gapStart, gapEnd;
            int contiguousWarm, gapWarm;
            double continuous = RunMathStep(false, out contiguousStart, out contiguousEnd, out contiguousWarm);
            double afterGap = RunMathStep(true, out gapStart, out gapEnd, out gapWarm);
            double alpha = 1.0 - Math.Exp(-2 * Math.PI * 10 / (1000.0 / 3));
            // The continuous case carries one zero into the first D=3
            // group, so its first decimated step is 2/3 of the new level.
            double continuousExpected = 140 * alpha * (2.0 / 3.0);
            ok = Math.Abs(continuous - continuousExpected) < 1e-9 && Math.Abs(afterGap - 140) < 1e-9
                && contiguousStart == 21 && gapStart == 23 && contiguousEnd == 128 && gapEnd == 133;
            detail = "continuous=" + continuous + " expected=" + continuousExpected + " post-gap=" + afterGap
                + " anchors=" + contiguousStart + "/" + gapStart + " cursors=" + contiguousEnd + "/" + gapEnd;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        SelfTestHost.Check(ok, "rolling planar math filters keep continuous history but do not bridge a gap", detail);
        bool cacheOk = false; string cacheDetail = "";
        try
        {
            long start, end; int want;
            string formula = "movavg(CH1, 4) + movavg(CH3, 4)";
            double edited = RunMathStep(false, out start, out end, out want, formula, formula + " + 0");
            // movavg is centered: the cold first point averages the first
            // partial D=3 group (2/3 level) with the next full group.
            bool editOk = Math.Abs(edited - 140 * (5.0 / 6.0)) < 1e-9 && want == 3;
            double recreated = RunMathStep(false, out start, out end, out want, recreate: true);
            bool recreateOk = Math.Abs(recreated - 140 * (2.0 / 3.0)) < 1e-9 && want > 0;
            cacheOk = editOk && recreateOk;
            cacheDetail = "edited=" + edited + " recreated=" + recreated + " warm=" + want;
        }
        catch (Exception ex) { cacheDetail = ex.ToString(); }
        SelfTestHost.Check(cacheOk, "rolling math invalidates equal-length formula history and reinitializes warmup after restart", cacheDetail);
    }

    // Multiple small synchronized drains keep the warmup shorter than its
    // target. An independent scalar one-pole oracle sees each actual acquired
    // sample once, including the state reset after a raw gap.
    private static void RunRollingMathShortWarmChunks()
    {
        OscilloscopeWindow window = null;
        PlanarLiveSession session = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            configs[2].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            Set(window, "_mathFormula", "lp(CH1, 1) + lp(CH3, 1)");
            typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            MethodInfo evaluate = typeof(OscilloscopeWindow).GetMethod("EvaluateMathAligned", PrivateInstance);
            double alpha = 1 - Math.Exp(-2 * Math.PI / (1000.0 / 3));
            double state0 = 0, state2 = 0; bool seeded = false;
            int contiguousCount = 0; long previousEnd = 0;
            ok = true;
            for (int k = 0; k < 6; k++)
            {
                int start = k * 64 + (k == 5 ? 5 : 0);
                var x = new short[64]; var y = new short[64];
                for (int i = 0; i < 64; i++)
                {
                    x[i] = (short)(k == 1 || k == 4 ? 100 : (k == 5 ? 40 : 0));
                    y[i] = (short)(k == 2 || k == 3 ? 60 : (k == 5 ? -20 : 0));
                }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                bool delivered = (bool)drain.Invoke(window, new object[] { 1, context, session, 1000.0 / 3, 3,
                    System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, 64L });
                if (!delivered) throw new InvalidOperationException("Short-chunk math drain failed.");
                object[] args = { 1000.0 / 3, 0L };
                var actual = (double[])evaluate.Invoke(window, args);
                var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
                double[] d0 = deep[0].ToArray(), d2 = deep[2].ToArray();
                long anchor = (long)args[1];
                if (k == 5) { seeded = false; contiguousCount = 0; }
                bool stage = actual.Length > 0 && d0.Length == d2.Length && d0.Length >= actual.Length
                    && anchor == previousEnd + (k == 5 ? 2 : 0);
                int first = d0.Length - actual.Length;
                double maxError = 0;
                for (int i = 0; i < actual.Length; i++)
                {
                    double v0 = d0[first + i], v2 = d2[first + i];
                    if (!seeded) { state0 = v0; state2 = v2; seeded = true; }
                    else { state0 += alpha * (v0 - state0); state2 += alpha * (v2 - state2); }
                    maxError = Math.Max(maxError, Math.Abs(actual[i] - state0 - state2));
                }
                contiguousCount += actual.Length;
                int want = Get<int>(window, "_mathWarmWant");
                var lengths = Get<int[]>(window, "_mathWarmLen");
                stage &= maxError < 1e-9 && lengths[0] == Math.Min(contiguousCount, want)
                    && lengths[2] == Math.Min(contiguousCount, want);
                if (!stage) detail += " stage=" + k + " error=" + maxError + " warm=" + lengths[0]
                    + "/" + lengths[2] + " expected=" + Math.Min(contiguousCount, want)
                    + " anchor=" + anchor + " prev=" + previousEnd;
                ok &= stage;
                previousEnd = anchor + actual.Length;
            }
            ok &= a.EmitWireIndex == 389 && b.EmitWireIndex == 389
                && Get<long>(window, "_pathLegacyChunkCalls") == 0;
        }
        catch (Exception ex) { ok = false; detail += ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "short planar math chunks do not duplicate warm history and reset on gap", detail);
    }

    // Exercise queue staggering and the exact contents of bounded warm tails,
    // before/after saturation and after a seam. This is a direct method probe,
    // not a claim that independent device clocks can be aligned by index.
    private static void RunStaggeredMathWarmHistory()
    {
        OscilloscopeWindow window = null; bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_mathFormula", "lp(CH1, 100) + lp(CH3, 100)");
            typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
            MethodInfo add = typeof(OscilloscopeWindow).GetMethod("MathTickAdd", PrivateInstance);
            MethodInfo eval = typeof(OscilloscopeWindow).GetMethod("EvaluateMathAligned", PrivateInstance);
            var expected0 = new List<double>(); var expected2 = new List<double>();
            ok = true;
            for (int i = 0; i < 20; i++)
            {
                bool seam = i == 15; long index = i + (i >= 15 ? 3 : 0);
                if (seam) { expected0.Clear(); expected2.Clear(); }
                double v0 = 2 * i, v2 = -i;
                add.Invoke(window, new object[] { 0, new[] { v0 }, index, seam });
                object[] before = { 1000.0, 0L };
                double[] waiting = (double[])eval.Invoke(window, before);
                add.Invoke(window, new object[] { 2, new[] { v2 }, index, seam });
                object[] after = { 1000.0, 0L };
                double[] paired = (double[])eval.Invoke(window, after);
                expected0.Add(v0); expected2.Add(v2);
                int want = Get<int>(window, "_mathWarmWant");
                var lengths = Get<int[]>(window, "_mathWarmLen");
                var buffers = Get<double[][]>(window, "_mathWarmBuf");
                int expect = Math.Min(want, expected0.Count);
                bool stage = want > 0 && waiting.Length == 0 && paired.Length == 1
                    && (long)after[1] == index && lengths[0] == expect && lengths[2] == expect;
                for (int j = 0; stage && j < expect; j++)
                    stage &= buffers[0][j] == expected0[expected0.Count - expect + j]
                        && buffers[2][j] == expected2[expected2.Count - expect + j];
                if (!stage) detail += " i=" + i + " want=" + want + " warm=" + lengths[0]
                    + "/" + lengths[2] + " expected=" + expect + " pair=" + paired.Length;
                ok &= stage;
            }
        }
        catch (Exception ex) { ok = false; detail += ex.ToString(); }
        finally
        {
            if (window != null) { Set(window, "_running", false); window.Close(); }
        }
        SelfTestHost.Check(ok, "staggered math warm history contains each paired sample once across saturation and seam", detail);
    }

    // Complete RunDrainTick including provenance, synchronized blocks,
    // math evaluation and native mirror. Two synthetic ticks with a gap;
    // this is not the visible UI dispatcher or a physical clock test.
    private static void RunTickMathDisplay(AcquireMode mode, int decimation, bool differentDeskews)
    {
        OscilloscopeWindow window = null;
        PlanarLiveSession session = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            Set(window, "_hideChartRender", false);
            object inputs = Get<object>(window, "_drainIn");
            Type inputType = inputs.GetType();
            double inputRate = 1000.0 / decimation;
            inputType.GetField("ActiveSampleRate").SetValue(inputs, inputRate);
            inputType.GetField("DecimFactor").SetValue(inputs, decimation);
            inputType.GetField("PointsPerTick").SetValue(inputs, 1000);
            inputType.GetField("MathVdiv").SetValue(inputs, 1.0);
            Set(window, "_activeSampleRate", inputRate); Set(window, "_decimFactor", decimation);
            var visible = (bool[])inputType.GetField("Visible").GetValue(inputs);
            visible[0] = visible[2] = true;
            double skew = differentDeskews ? 0.0002 : 0.0;
            var offsets = (double[])inputType.GetField("XOffsetSeconds").GetValue(inputs);
            offsets[0] = skew; offsets[2] = -skew;
            Set(window, "_drainInputs", inputs);
            var chart = Get<Enf.OcsFFT.App.Controls.NativeScopeChart>(window, "ScopeChart");
            chart.BeginFixedFifoStream(4096);
            chart.SetLineClockDomain(0, device); chart.SetLineClockDomain(2, device);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            Set(window, "_mathFormula", "CH1 + CH3");
            typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
            ScopeTapHub.RunStarted(sources.Length, inputRate, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo tick = typeof(OscilloscopeWindow).GetMethod("RunDrainTick", PrivateInstance);
            int span = decimation * (mode == AcquireMode.HighRes ? 2 : 1);
            double expectedCentre = (span - 1) / 2000.0;
            ok = true;
            for (int k = 0; k < 2; k++)
            {
                int start = k == 0 ? 0 : 69;
                var x = new short[64]; var y = new short[64];
                for (int i = 0; i < 64; i++) { x[i] = ParityValue(0, start + i); y[i] = ParityValue(2, start + i); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                tick.Invoke(window, new object[] { 1, context });
                var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
                double[] d0 = deep[0].ToArray(), d2 = deep[2].ToArray();
                double[] xs, ms;
                bool paired = chart.TrySnapshotXyPair(0, 5, 64, 64, out xs, out ms);
                bool values = paired && xs.Length > 1 && xs.Length == ms.Length && d0.Length == d2.Length
                    && xs.Length <= d0.Length;
                for (int i = 0; values && i < xs.Length; i++)
                {
                    int idx = d0.Length - xs.Length + i;
                    values &= Math.Abs(xs[i] - d0[idx]) < 1e-9
                        && Math.Abs(ms[i] - (d0[idx] + d2[idx])) < 1e-9;
                }
                long mathEnd = Get<long>(window, "_mathLastEndIndex");
                double channelTime = double.NaN, otherTime = double.NaN, mathTime = double.NaN;
                double channelLast = double.NaN, otherLast = double.NaN, mathLast = double.NaN;
                bool time = mathEnd > 0 && chart.TryGetStreamSampleTimeSeconds(0, 0, out channelTime)
                    && chart.TryGetStreamSampleTimeSeconds(2, 0, out otherTime)
                    && chart.TryGetStreamSampleTimeSeconds(5, 0, out mathTime)
                    && chart.TryGetStreamSampleTimeSeconds(0, mathEnd - 1, out channelLast)
                    && chart.TryGetStreamSampleTimeSeconds(2, mathEnd - 1, out otherLast)
                    && chart.TryGetStreamSampleTimeSeconds(5, mathEnd - 1, out mathLast)
                    && Math.Abs(channelTime - (expectedCentre + skew)) < 1e-12
                    && Math.Abs(otherTime - (expectedCentre - skew)) < 1e-12
                    && Math.Abs(mathTime - expectedCentre) < 1e-12
                    && Math.Abs(channelLast - mathLast - skew) < 1e-12
                    && Math.Abs(otherLast - mathLast + skew) < 1e-12;
                var provenance = ScopeTapHub.Current.Provenance;
                bool prov = provenance.AcquireMode == mode && provenance.LowRateDecimFactor == decimation
                    && Math.Abs(provenance.EffectiveSampleRateHz - (1000.0 / span)) < 1e-9;
                bool stage = values && time && prov && chart.StreamBackwardChunkDrops() == 0
                    && a.EmitWireIndex == start + 64 && b.EmitWireIndex == start + 64;
                if (!stage) detail += " tick=" + k + " values=" + values + " pair=" + paired
                    + " times=" + channelTime + "/" + otherTime + "/" + mathTime + " expected=" + expectedCentre
                    + " last=" + channelLast + "/" + otherLast + "/" + mathLast
                    + " prov=" + prov + " cursor=" + a.EmitWireIndex;
                ok &= stage;
            }
            ok &= Get<long>(window, "_pathLegacyChunkCalls") == 0;
        }
        catch (Exception ex) { detail = ex.ToString(); ok = false; }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "full rolling tick displays aligned math and group-centre time in " + mode + " D=" + decimation
            + (differentDeskews ? " with distinct deskews" : ""), detail);
    }

    // A formula is enabled only after the two synchronized channels have
    // crossed an output-rate change. Index equality alone is not proof that
    // the math line's private piecewise time axis has the same history.
    private static void RunTickLateMathAfterModeChange(bool initiallyHidden)
    {
        OscilloscopeWindow window = null;
        PlanarLiveSession session = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        bool historical = false, lateMath = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_hideChartRender", false);
            var chart = Get<Enf.OcsFFT.App.Controls.NativeScopeChart>(window, "ScopeChart");
            chart.BeginFixedFifoStream(4096);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            typeof(OscilloscopeWindow).GetMethod("ConfigureRollingClockDomains", PrivateInstance).Invoke(window, null);
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo tick = typeof(OscilloscopeWindow).GetMethod("RunDrainTick", PrivateInstance);
            for (int k = 0; k < 3; k++)
            {
                AcquireMode mode = k == 0 ? AcquireMode.Sample : AcquireMode.HighRes;
                SetParityInputs(window, mode, 16);
                object inputs = Get<object>(window, "_drainIn");
                Type inputType = inputs.GetType();
                inputType.GetField("PointsPerTick").SetValue(inputs, 1000);
                inputType.GetField("MathVdiv").SetValue(inputs, 1.0);
                var visible = (bool[])inputType.GetField("Visible").GetValue(inputs);
                visible[0] = visible[2] = !initiallyHidden || k == 2;
                Set(window, "_drainInputs", inputs);
                if (k == 2)
                {
                    Set(window, "_mathFormula", "CH1 + CH3");
                    typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
                }
                int start = k * 64;
                var x = new short[64]; var y = new short[64];
                for (int i = 0; i < 64; i++) { x[i] = ParityValue(0, start + i); y[i] = ParityValue(2, start + i); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                tick.Invoke(window, new object[] { 1, context });
            }
            double oldTime = double.NaN, chTime = double.NaN, mathTime = double.NaN;
            long end = Get<long>(window, "_mathLastEndIndex");
            historical = initiallyHidden || (chart.TryGetStreamSampleTimeSeconds(0, 0, out oldTime)
                && Math.Abs(oldTime - 0.001) < 1e-12);
            lateMath = end > 0 && chart.TryGetStreamSampleTimeSeconds(0, end - 1, out chTime)
                && chart.TryGetStreamSampleTimeSeconds(5, end - 1, out mathTime)
                && Math.Abs(chTime - mathTime) < 1e-12;
            detail = "old=" + oldTime + " expected=0.001 late channel/math=" + chTime + "/" + mathTime
                + " end=" + end + " cursors=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
            lateMath &= a.EmitWireIndex == 192 && b.EmitWireIndex == 192
                && chart.StreamBackwardChunkDrops() == 0 && Get<long>(window, "_pathLegacyChunkCalls") == 0;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        if (!initiallyHidden)
            SelfTestHost.Check(historical, "rolling tick retains historical group centre across mode change", detail);
        SelfTestHost.Check(lateMath, "rolling tick late math shares pre-existing rate history"
            + (initiallyHidden ? " with hidden operands" : ""), detail);
    }

    // Full non-RAW planar tick: n is the acquired-grid ordinal, t is the
    // math line's acquisition time including group centre, not UI position.
    // A filter forces a warm prefix; the third block changes mode at a gap.
    private static void RunTickMathVariables(string formula, bool timeVariable, bool hiddenOperand)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        ScopeTapProducer producer = null; var device = new Device();
        bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_hideChartRender", false);
            var chart = Get<Enf.OcsFFT.App.Controls.NativeScopeChart>(window, "ScopeChart");
            chart.BeginFixedFifoStream(4096);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            typeof(OscilloscopeWindow).GetMethod("ConfigureRollingClockDomains", PrivateInstance).Invoke(window, null);
            Set(window, "_mathFormula", formula);
            typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo tick = typeof(OscilloscopeWindow).GetMethod("RunDrainTick", PrivateInstance);
            ok = true;
            for (int k = 0; k < 4; k++)
            {
                var mode = k < 2 ? AcquireMode.Sample : AcquireMode.HighRes;
                SetParityInputs(window, mode, 16);
                object inputs = Get<object>(window, "_drainIn"); Type inputType = inputs.GetType();
                inputType.GetField("PointsPerTick").SetValue(inputs, 1000);
                inputType.GetField("MathVdiv").SetValue(inputs, 1.0);
                ((bool[])inputType.GetField("Visible").GetValue(inputs))[0] = !hiddenOperand;
                Set(window, "_drainInputs", inputs);
                int start = k * 64 + (k >= 2 ? 5 : 0);
                var x = new short[64]; var y = new short[64];
                for (int i = 0; i < 64; i++) { x[i] = ParityValue(0, start + i); y[i] = ParityValue(2, start + i); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                tick.Invoke(window, new object[] { 1, context });
                long end = Get<long>(window, "_mathLastEndIndex"), index = end - 1;
                double seconds = double.NaN, value = double.NaN;
                bool stage = index >= 0 && chart.TryGetStreamSampleTimeSeconds(5, index, out seconds)
                    && chart.TryGetDrawnValueAt(5, seconds, out value)
                    && Math.Abs(value - (timeVariable ? seconds : index)) < 1e-9;
                if (!stage) detail += " tick=" + k + " index=" + index + " value=" + value + " time=" + seconds;
                ok &= stage;
            }
            ok &= a.EmitWireIndex == 261 && b.EmitWireIndex == 261
                && chart.StreamBackwardChunkDrops() == 0 && Get<long>(window, "_pathLegacyChunkCalls") == 0;
        }
        catch (Exception ex) { ok = false; detail += ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "rolling math " + (timeVariable ? "t" : "n") + " tracks acquisition across warm prefix, gap and mode edit"
            + (hiddenOperand ? " (hidden operand)" : ""), detail);
    }

    private static void RunMirrorGeometryHistory()
    {
        bool ok = false; string detail = "";
        try
        {
            var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
            chart.BeginFixedFifoStream(4096);
            var first = new double[10]; var second = new double[10];
            for (int i = 0; i < 10; i++) { first[i] = i; second[i] = i + 10; }
            chart.FeedStreamMirrorWithGroupCentre(0, first, 1000, 0.001, 0, 0.001);
            chart.FeedStreamMirrorWithGroupCentre(0, second, 500, 0.0025, 10, 0.0025);
            double oldTime = double.NaN, newTime = double.NaN, oldValue = double.NaN, newValue = double.NaN;
            double ignored, lo = double.NaN, hi = double.NaN;
            bool times = chart.TryGetStreamSampleTimeSeconds(0, 0, out oldTime)
                && chart.TryGetStreamSampleTimeSeconds(0, 10, out newTime)
                && Math.Abs(oldTime - 0.001) < 1e-12 && Math.Abs(newTime - 0.0125) < 1e-12;
            bool cursor = chart.TryGetDrawnValueAt(0, 0.005, out oldValue) && Math.Abs(oldValue - 4) < 1e-9
                && chart.TryGetDrawnValueAt(0, 0.0155, out newValue) && Math.Abs(newValue - 11.5) < 1e-9
                && !chart.TryGetDrawnValueAt(0, 0.011, out ignored);
            chart.RenderStreamWindow(0, 0.1, 0, 4096, 1);
            bool rendered = chart.TryGetRenderedEnvelopeExtrema(0, out lo, out hi)
                && lo == 0 && hi == 19;
            chart.SetLineSkew(0, 0.0002);
            bool knob = chart.TryGetStreamSampleTimeSeconds(0, 0, out oldTime)
                && chart.TryGetStreamSampleTimeSeconds(0, 10, out newTime)
                && Math.Abs(oldTime - 0.0012) < 1e-12 && Math.Abs(newTime - 0.0127) < 1e-12
                && chart.TryGetDrawnValueAt(0, 0.0052, out oldValue) && Math.Abs(oldValue - 4) < 1e-9
                && !chart.TryGetDrawnValueAt(0, 0.0112, out ignored);
            ok = times && cursor && rendered && knob;
            detail = "times=" + times + " cursor=" + cursor + " rendered=" + rendered + " knob=" + knob
                + " shifted=" + oldTime + "/" + newTime + " values=" + oldValue + "/" + newValue
                + " extrema=" + lo + "/" + hi;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        SelfTestHost.Check(ok, "mirror retains geometry epochs through render, cursor and user deskew", detail);
    }

    private static void RunDerivedClockOwnership()
    {
        bool ok = false; string detail = "";
        try
        {
            var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
            chart.BeginFixedFifoStream(4096);
            object device = new object();
            chart.SetLineClockDomain(0, device);
            chart.SetLineClockDomain(5, device, true);
            // The owner records epochs even if no channel was painted.
            chart.NoteStreamClock(0, 0, 1000);
            chart.NoteStreamClock(0, 10, 500);
            double firstTime, afterBreak;
            bool spanOk = chart.TryGetDerivedClockSpan(5, 0, 10, 1000, out firstTime)
                && Math.Abs(firstTime) < 1e-12
                && chart.TryGetDerivedClockSpan(5, 10, 2, 500, out afterBreak)
                && Math.Abs(afterBreak - 0.010) < 1e-12
                && !chart.TryGetDerivedClockSpan(5, 8, 4, 1000, out firstTime)
                && !chart.TryGetDerivedClockSpan(5, 10, 1, 1000, out firstTime)
                && !chart.TryGetDerivedClockSpan(0, 0, 1, 1000, out firstTime);
            chart.FeedStreamMirror(0, new double[10], 1000, 0, 0);
            chart.FeedStreamMirror(0, new double[10], 500, 0, 10);
            chart.FeedStreamMirror(5, new double[2], 1000, 0, 5);
            bool crossingRejected = false, wrongRateRejected = false;
            try { chart.FeedStreamMirror(5, new double[4], 1000, 0, 8); }
            catch (InvalidOperationException) { crossingRejected = true; }
            try { chart.FeedStreamMirror(5, new double[2], 1000, 0, 10); }
            catch (InvalidOperationException) { wrongRateRejected = true; }
            chart.FeedStreamMirror(5, new double[2], 500, 0, 10);
            double channel = double.NaN, math = double.NaN;
            ok = spanOk && crossingRejected && wrongRateRejected
                && chart.TryGetStreamSampleTimeSeconds(0, 10, out channel)
                && chart.TryGetStreamSampleTimeSeconds(5, 10, out math)
                && Math.Abs(channel - 0.010) < 1e-12 && Math.Abs(math - channel) < 1e-12
                && chart.StreamBackwardChunkDrops() == 0;
            detail = "span=" + spanOk + " crossing=" + crossingRejected + " wrongRate=" + wrongRateRejected
                + " channel/math=" + channel + "/" + math;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        SelfTestHost.Check(ok, "derived clock rejects late wrong-rate or cross-epoch feeds without changing acquisition history", detail);
    }

    // Actual tick and consumer path with inputs below the old 64-sample
    // minimum, including an empty decimator result at a real seam. Sample
    // values are independently derived from the raw three-sample groups.
    private static void RunTickShortTail(AcquireMode mode, bool gap)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        ScopeTapProducer producer = null; ScopeTapHub.Tap subscriber = null;
        ScopeSessionWriter logger = null;
        string logPath = Path.Combine(Path.GetTempPath(), "enf-planar-short-" + Guid.NewGuid().ToString("N") + ".enflog");
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 })
                configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            Set(window, "_hideChartRender", false);
            object inputs = Get<object>(window, "_drainIn"); Type inputType = inputs.GetType();
            inputType.GetField("PointsPerTick").SetValue(inputs, 1000);
            inputType.GetField("MathVdiv").SetValue(inputs, 1.0);
            var visible = (bool[])inputType.GetField("Visible").GetValue(inputs);
            visible[0] = visible[2] = true;
            Set(window, "_drainInputs", inputs);
            var chart = Get<Enf.OcsFFT.App.Controls.NativeScopeChart>(window, "ScopeChart");
            chart.BeginFixedFifoStream(4096);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            if (gap && mode == AcquireMode.Sample)
            {
                logger = new ScopeSessionWriter(logPath); Set(window, "_scopeLog", logger);
                Get<bool[]>(window, "_logWave")[0] = true; Get<bool[]>(window, "_logInput")[0] = true;
            }
            typeof(OscilloscopeWindow).GetMethod("ConfigureRollingClockDomains", PrivateInstance).Invoke(window, null);
            Set(window, "_mathFormula", "CH1 + CH3");
            typeof(OscilloscopeWindow).GetMethod("MathTickEnsure", PrivateInstance).Invoke(window, null);
            subscriber = ScopeTapHub.Subscribe();
            ScopeTapHub.RunStarted(sources.Length, mode == AcquireMode.HighRes ? 1000.0 / 6 : 1000.0 / 3,
                "rolling", 16, AcquisitionProvenance.Default, out producer);
            long initialGap = ScopeTapHub.Channels[0].GapSeq;
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo tick = typeof(OscilloscopeWindow).GetMethod("RunDrainTick", PrivateInstance);
            int[] lengths = { 2, 4, 2, 4 };
            int cursor = 0; bool eachTick = true;
            for (int k = 0; k < lengths.Length; k++)
            {
                if (gap && k == 2) cursor += 3;
                int count = lengths[k]; var x = new short[count]; var y = new short[count];
                for (int i = 0; i < count; i++) { x[i] = (short)(cursor + i); y[i] = (short)(100 + cursor + i); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = cursor, SampleCount = count, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                tick.Invoke(window, new object[] { 1, context });
                cursor += count;
                eachTick &= a.EmitWireIndex == cursor && b.EmitWireIndex == cursor;
            }
            // Independent scalar oracle over the four raw-group means.
            double[] groups = { 1.0, 4.0, gap ? 10.0 : 7.0, gap ? 13.0 : 10.0 };
            double[] expected;
            if (mode == AcquireMode.HighRes)
                expected = new[] { 2.5, gap ? 11.5 : 8.5 };
            else if (mode == AcquireMode.Average)
            {
                expected = new double[4]; double ema = 0;
                for (int i = 0; i < groups.Length; i++)
                {
                    if (i == 0 || (gap && i == 2)) ema = groups[i];
                    else ema += 2.0 / 17.0 * (groups[i] - ema);
                    expected[i] = ema;
                }
            }
            else if (mode == AcquireMode.Envelope)
                expected = new[] { 1.0, 4.0, gap ? 10.0 : 1.0, gap ? 13.0 : 10.0 };
            else expected = groups;  // PeakDetect pairs are already increasing.
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            double[] d0 = deep[0].ToArray(), d2 = deep[2].ToArray();
            bool samples = d0.Length == expected.Length && d2.Length == expected.Length;
            for (int i = 0; samples && i < expected.Length; i++)
                samples &= Math.Abs(d0[i] - expected[i]) < 1e-9 && Math.Abs(d2[i] - (100 + expected[i])) < 1e-9;
            object[] snapArgs = { 0, null, null };
            bool snap = (bool)typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance).Invoke(window, snapArgs);
            var seams = (int[])snapArgs[2];
            bool seam = snap && seams.Length == (gap ? 1 : 0)
                && (!gap || seams[0] == expected.Length / 2)
                && ScopeTapHub.Channels[0].GapSeq == initialGap + (gap ? 1 : 0);
            long end = Get<long>(window, "_mathLastEndIndex");
            double seconds = double.NaN, value = double.NaN;
            bool math = end > 0 && chart.TryGetStreamSampleTimeSeconds(5, end - 1, out seconds)
                && chart.TryGetDrawnValueAt(5, seconds, out value)
                && Math.Abs(value - (100 + 2 * expected[expected.Length - 1])) < 1e-9;
            bool logOk = true;
            if (logger != null)
            {
                Set(window, "_scopeLog", null); logger.Complete();
                int wave = 0, gaps = 0;
                foreach (ScopeLogRecord record in ScopeSessionFormat.Read(logPath))
                {
                    if (record.Kind == ScopeLogKind.Gap) { gaps++; logOk &= record.Channel == 0 && record.Missing == 1; }
                    if (record.Kind == ScopeLogKind.Waveform)
                    {
                        int k = wave++;
                        logOk &= k < 2 && record.Values.Length == 2 && record.FirstIndex == (k == 0 ? 0 : 3);
                        if (k < 2 && record.Values.Length == 2)
                            logOk &= record.Values[0] == (k == 0 ? 1 : 10) && record.Values[1] == (k == 0 ? 4 : 13);
                    }
                }
                logOk &= wave == 2 && gaps == 1 && logger.Error == null;
            }
            ok = eachTick && samples && seam && math && logOk && Get<long>(window, "_pathRollingPlanarBlocks") == 4
                && Get<long>(window, "_pathLegacyChunkCalls") == 0 && chart.StreamBackwardChunkDrops() == 0;
            detail = "ticks=" + eachTick + " samples=" + samples + " seam=" + seam + " math=" + math
                + " log=" + logOk + " value=" + value + " end=" + end + " blocks=" + Get<long>(window, "_pathRollingPlanarBlocks");
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (subscriber != null) subscriber.Dispose();
            if (window != null)
            {
                Set(window, "_scopeLog", null); Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (logger != null) logger.Dispose();
            if (session != null) session.Dispose();
            device.Dispose();
            try { if (File.Exists(logPath)) File.Delete(logPath); } catch (IOException) { }
        }
        SelfTestHost.Check(ok, "short rolling tick " + mode + (gap ? " with gap" : " continuous")
            + " reaches deep, tap and math without legacy processing", detail);
    }

    private static void RunDirectLoggerConditioningRetry()
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null; ScopeSessionWriter writer = null;
        var device = new Device(); bool ok = false; string detail = "";
        string path = Path.Combine(Path.GetTempPath(), "enf-planar-retry-" + Guid.NewGuid().ToString("N") + ".enflog");
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0].Configure(1, ChannelCoupling.DC, false, false);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            writer = new ScopeSessionWriter(path); Set(window, "_scopeLog", writer);
            Get<bool[]>(window, "_logWave")[0] = true;
            device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                Int16Planes = new[] { new short[] { 1, 2, 3, 4 } } });
            var tracker = ((PlanarConditioningTracker[])typeof(PlanarLiveSession).GetField("_conditioning", PrivateInstance)
                .GetValue(session))[0];
            var hook = typeof(PlanarConditioningTracker).GetField("TestBeforeConditioningValidation", PrivateInstance);
            bool injected = false;
            hook.SetValue(tracker, (Action)delegate { hook.SetValue(tracker, null); injected = true;
                configs[0].Configure(10, ChannelCoupling.DC, false, false); });
            var service = typeof(OscilloscopeWindow).GetMethod("ServiceDirectPlanarScopeLogger", PrivateInstance);
            object[] args = { session, configs, AcquireMode.Sample, 1, 1 };
            service.Invoke(window, args);
            long afterRefusal = Get<long[]>(window, "_planarLogCursorG")[0];
            service.Invoke(window, args);
            long afterRetry = Get<long[]>(window, "_planarLogCursorG")[0];
            Set(window, "_scopeLog", null); writer.Complete();
            int waves = 0; bool records = writer.Error == null && writer.RefusedValues == 0;
            foreach (ScopeLogRecord record in ScopeSessionFormat.Read(path))
            {
                if (record.Kind != ScopeLogKind.Waveform) { records = false; continue; }
                waves++;
                records &= record.Channel == 0 && record.FirstIndex == 0 && record.Values.Length == 4;
                if (record.Values.Length == 4)
                    for (int i = 0; i < 4; i++) records &= record.Values[i] == (i + 1) * 10;
            }
            ok = injected && afterRefusal == -1 && afterRetry == 4 && waves == 1 && records;
            detail = "injected=" + injected + " cursor=" + afterRefusal + "/" + afterRetry + " waves=" + waves;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null) { Set(window, "_scopeLog", null); Set(window, "_running", false); window.Close(); }
            if (writer != null) writer.Dispose();
            if (session != null) session.Dispose();
            device.Dispose();
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
        SelfTestHost.Check(ok, "direct planar logger retries unstable conditioning without consuming samples", detail);
    }

    private static void RunDirectLoggerRateEpochs()
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null; ScopeSessionWriter writer = null;
        var device = new Device(); bool ok = false; string detail = "";
        string path = Path.Combine(Path.GetTempPath(), "enf-planar-rate-" + Guid.NewGuid().ToString("N") + ".enflog");
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0].Configure(1, ChannelCoupling.DC, false, false);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            writer = new ScopeSessionWriter(path); Set(window, "_scopeLog", writer);
            Get<bool[]>(window, "_logWave")[0] = true;
            Action<long, double, short[]> emit = delegate(long start, double hz, short[] data)
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = data.Length, SampleRateHz = hz,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } });
            };
            emit(0, 1000, new short[] { 1, 2, 3, 4, 5 });
            emit(5, 2000, new short[] { 6, 7, 8, 9, 10, 11 });
            var service = typeof(OscilloscopeWindow).GetMethod("ServiceDirectPlanarScopeLogger", PrivateInstance);
            service.Invoke(window, new object[] { session, configs, AcquireMode.Sample, 2, 1 });
            long cursor = Get<long[]>(window, "_planarLogCursorG")[0];
            Set(window, "_scopeLog", null); writer.Complete();
            int waves = 0, tails = 0; bool records = writer.Error == null && writer.RefusedValues == 0;
            foreach (ScopeLogRecord r in ScopeSessionFormat.Read(path))
            {
                if (r.Kind == ScopeLogKind.Measurement && r.Name == "planar_rate_epoch_discarded_raw_tail")
                {
                    tails++; records &= r.Channel == 0 && r.RateHz == 1000 && r.Values.Length == 1 && r.Values[0] == 1;
                }
                else if (r.Kind == ScopeLogKind.Waveform)
                {
                    waves++; records &= r.Channel == 0 && r.RateHz == (waves == 1 ? 500 : 1000)
                        && r.FirstIndex == (waves == 1 ? 0 : -1)
                        && r.Values.Length == (waves == 1 ? 2 : 3);
                    double[] expected = waves == 1 ? new[] { 1.5, 3.5 } : new[] { 6.5, 8.5, 10.5 };
                    for (int i = 0; i < r.Values.Length && i < expected.Length; i++) records &= r.Values[i] == expected[i];
                }
                else records = false;
            }
            ok = records && waves == 2 && tails == 1 && cursor == 11;
            detail = "records=" + records + " waves=" + waves + " tails=" + tails + " cursor=" + cursor;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null) { Set(window, "_scopeLog", null); Set(window, "_running", false); window.Close(); }
            if (writer != null) writer.Dispose();
            if (session != null) session.Dispose();
            device.Dispose();
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
        SelfTestHost.Check(ok, "direct logger separates rate epochs and records discarded partial raw group", detail);
    }

    private static void RunDirectLoggerPairTail(AcquireMode mode)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null; ScopeSessionWriter writer = null;
        var device = new Device(); bool ok = false; string detail = "";
        string path = Path.Combine(Path.GetTempPath(), "enf-planar-pair-" + Guid.NewGuid().ToString("N") + ".enflog");
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0].Configure(1, ChannelCoupling.DC, false, false);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            writer = new ScopeSessionWriter(path); Set(window, "_scopeLog", writer);
            Get<bool[]>(window, "_logWave")[0] = true;
            Action<long, short[]> emit = delegate(long start, short[] data)
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = data.Length, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } });
            };
            var service = typeof(OscilloscopeWindow).GetMethod("ServiceDirectPlanarScopeLogger", PrivateInstance);
            object[] args = { session, configs, mode, 1, 4 };
            emit(0, new short[] { 1, 2, 3 });
            service.Invoke(window, args);
            long firstCursor = Get<long[]>(window, "_planarLogCursorG")[0];
            emit(3, new short[] { 4 });
            service.Invoke(window, args);
            long finalCursor = Get<long[]>(window, "_planarLogCursorG")[0];
            Set(window, "_scopeLog", null); writer.Complete();
            int waves = 0; bool records = writer.Error == null && writer.RefusedValues == 0;
            foreach (ScopeLogRecord r in ScopeSessionFormat.Read(path))
            {
                if (r.Kind != ScopeLogKind.Waveform) { records = false; continue; }
                waves++;
                records &= r.RateHz == 1000 && r.FirstIndex == (waves - 1) * 2 && r.Values.Length == 2;
                if (r.Values.Length == 2)
                    records &= r.Values[0] == (waves == 1 ? 1 : 3) && r.Values[1] == (waves == 1 ? 2 : 4);
            }
            ok = records && waves == 2 && firstCursor == 2 && finalCursor == 4;
            detail = "records=" + records + " waves=" + waves + " cursor=" + firstCursor + "/" + finalCursor;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null) { Set(window, "_scopeLog", null); Set(window, "_running", false); window.Close(); }
            if (writer != null) writer.Dispose();
            if (session != null) session.Dispose();
            device.Dispose();
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
        SelfTestHost.Check(ok, "direct logger " + mode + " retains odd pair tail until the next frame", detail);
    }

    private static void RunDirectLoggerPairGap(int d)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null; ScopeSessionWriter writer = null;
        var device = new Device(); bool ok = false; string detail = "";
        string path = Path.Combine(Path.GetTempPath(), "enf-planar-gap-pair-" + Guid.NewGuid().ToString("N") + ".enflog");
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.PeakDetect);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg"); configs[0].Configure(1, ChannelCoupling.DC, false, false);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            writer = new ScopeSessionWriter(path); Set(window, "_scopeLog", writer); Get<bool[]>(window, "_logWave")[0] = true;
            Action<long, short[]> emit = delegate(long start, short[] data)
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = data.Length, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } });
            };
            emit(0, Enumerable.Range(1, 3 * d).Select(x => (short)x).ToArray());
            emit(3 * d + 1, Enumerable.Range(3 * d + 2, 2 * d).Select(x => (short)x).ToArray());
            var service = typeof(OscilloscopeWindow).GetMethod("ServiceDirectPlanarScopeLogger", PrivateInstance);
            service.Invoke(window, new object[] { session, configs, AcquireMode.PeakDetect, d, 4 });
            long cursor = Get<long[]>(window, "_planarLogCursorG")[0];
            Set(window, "_scopeLog", null); writer.Complete();
            var records = ScopeSessionFormat.Read(path).ToArray();
            ok = writer.Error == null && writer.RefusedValues == 0 && cursor == 5 * d + 1
                && records.Length == 4 && records[0].Kind == ScopeLogKind.Waveform && records[0].Values.Length == 2
                && records[1].Kind == ScopeLogKind.Measurement && records[1].Name == "planar_gap_discarded_raw_tail"
                && records[1].Values.Length == 1 && records[1].Values[0] == d
                && records[2].Kind == ScopeLogKind.Gap && records[2].Missing == 1
                && records[3].Kind == ScopeLogKind.Waveform && records[3].Values.Length == 2
                && records[3].FirstIndex == (d == 1 ? 4 : -1);
            detail = "records=" + records.Length + " cursor=" + cursor;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null) { Set(window, "_scopeLog", null); Set(window, "_running", false); window.Close(); }
            if (writer != null) writer.Dispose();
            if (session != null) session.Dispose();
            device.Dispose();
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
        SelfTestHost.Check(ok, "direct logger records discarded pair tail at gap D=" + d, detail);
    }

    private static void RunDirectLoggerNonfinitePositions()
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null; ScopeSessionWriter writer = null;
        var device = new Device(); bool ok = false; string detail = "";
        string path = Path.Combine(Path.GetTempPath(), "enf-planar-nan-" + Guid.NewGuid().ToString("N") + ".enflog");
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0].Configure(1, ChannelCoupling.DC, false, false);
            session = new PlanarLiveSession(device, SampleCodeFormat.Float64, new[] { 0 }, 65536, null, new[] { "CH1" });
            writer = new ScopeSessionWriter(path); Set(window, "_scopeLog", writer);
            Get<bool[]>(window, "_logWave")[0] = true;
            var samples = new[] { 1.0, double.NaN, 3.0, 4.0, double.PositiveInfinity, 6.0 };
            device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = samples.Length, SampleRateHz = 1000,
                Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1" },
                LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Float64Planes = new[] { samples } });
            var service = typeof(OscilloscopeWindow).GetMethod("ServiceDirectPlanarScopeLogger", PrivateInstance);
            service.Invoke(window, new object[] { session, configs, AcquireMode.Sample, 1, 1 });
            long cursor = Get<long[]>(window, "_planarLogCursorG")[0];
            Set(window, "_scopeLog", null); writer.Complete();
            int waves = 0; bool records = writer.Error == null && writer.RefusedValues == 0;
            foreach (ScopeLogRecord r in ScopeSessionFormat.Read(path))
            {
                if (r.Kind != ScopeLogKind.Waveform) { records = false; continue; }
                waves++; records &= r.FirstIndex == 0 && r.Values.Length == 6;
                if (r.Values.Length == 6)
                    records &= r.Values[0] == 1 && double.IsNaN(r.Values[1]) && r.Values[2] == 3
                        && r.Values[3] == 4 && double.IsNaN(r.Values[4]) && r.Values[5] == 6;
            }
            ok = records && waves == 1 && cursor == 6;
            detail = "records=" + records + " waves=" + waves + " cursor=" + cursor;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null) { Set(window, "_scopeLog", null); Set(window, "_running", false); window.Close(); }
            if (writer != null) writer.Dispose();
            if (session != null) session.Dispose();
            device.Dispose();
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
        SelfTestHost.Check(ok, "direct logger preserves nonfinite positions and valid suffix", detail);
    }

    private static void RunDirectXyNonfinitePositions()
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_decimFactor", 2);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0].Configure(1, ChannelCoupling.DC, false, false);
            configs[2].Configure(1, ChannelCoupling.DC, false, false);
            session = new PlanarLiveSession(device, SampleCodeFormat.Float64, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var x = new[] { 1.0, 3.0, double.NaN, 4.0, 5.0, 7.0, 9.0, 11.0 };
            var y = new[] { 10.0, 14.0, 20.0, 24.0, 30.0, 34.0, 40.0, 44.0 };
            var map = ChannelLinearMap.Identity(16);
            device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1", "CH3" },
                LinearMaps = new[] { map, map }, Float64Planes = new[] { x, y } });
            var method = typeof(OscilloscopeWindow).GetMethod("TryFillProcessedDirectPlanarXy", PrivateInstance);
            object[] args = { session, 0, 0, map, 1.0, 0.0, 2, 1, map, 1.0, 0.0,
                4L, 4, false, 1000.0, null, null, 0 };
            bool success = (bool)method.Invoke(window, args);
            var xs = (double[])args[15]; var ys = (double[])args[16]; int n = (int)args[17];
            ok = success && n == 4 && xs[0] == 2 && ys[0] == 12
                && double.IsNaN(xs[1]) && double.IsNaN(ys[1])
                && xs[2] == 6 && ys[2] == 32 && xs[3] == 10 && ys[3] == 42;
            detail = "success=" + success + " count=" + n;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null) { Set(window, "_running", false); window.Close(); }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "direct processed XY retains paired NaN seam and valid suffix", detail);
    }

    // The logger owns only CH1/CH2 selections, while a synchronized
    // session can include CH3. Verify asynchronous copying for both borrowed
    // reader planes (D=1) and borrowed decimator output (D=3/Sample).
    private static void RunBorrowedRollingLog(int decimation)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        ScopeSessionWriter writer = null; ScopeTapProducer producer = null;
        var device = new Device(); bool ok = false; string detail = "";
        string path = Path.Combine(Path.GetTempPath(), "enf-planar-rolling-" + Guid.NewGuid().ToString("N") + ".enflog");
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            double outputRate = 1000.0 / decimation;
            int blockSize = decimation == 1 ? 64 : 63;
            int outputSize = blockSize / decimation;
            Set(window, "_activeSampleRate", outputRate); Set(window, "_decimFactor", decimation);
            object inputs = Get<object>(window, "_drainIn"); Type inputType = inputs.GetType();
            inputType.GetField("ActiveSampleRate").SetValue(inputs, outputRate);
            inputType.GetField("DecimFactor").SetValue(inputs, decimation);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            writer = new ScopeSessionWriter(path); Set(window, "_scopeLog", writer);
            Get<bool[]>(window, "_logWave")[0] = true; Get<bool[]>(window, "_logInput")[0] = true;
            ScopeTapHub.RunStarted(sources.Length, outputRate, "rolling", 16, AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            int[] starts = { 0, blockSize, 2 * blockSize + 3 }; bool drained = true;
            foreach (int start in starts)
            {
                var x = new short[blockSize]; var y = new short[blockSize];
                for (int i = 0; i < blockSize; i++) { x[i] = (short)(start + i); y[i] = (short)(1000 + start + i); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = blockSize, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                drained &= (bool)drain.Invoke(window, new object[] { 1, context, session, outputRate, decimation,
                    System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, (long)blockSize });
            }
            Set(window, "_scopeLog", null); writer.Complete();
            int inputRecords = 0, waveRecords = 0, gapRecords = 0; bool records = writer.Error == null && writer.RefusedValues == 0;
            foreach (ScopeLogRecord record in ScopeSessionFormat.Read(path))
            {
                if (record.Kind == ScopeLogKind.Gap) { gapRecords++; records &= record.Channel == 0 && record.Missing == 3 / decimation; continue; }
                int k = record.Kind == ScopeLogKind.ScopeInput ? inputRecords++ : record.Kind == ScopeLogKind.Waveform ? waveRecords++ : -1;
                records &= k >= 0 && k < starts.Length && record.Channel == 0 && record.Values.Length == outputSize;
                if (k >= 0 && k < starts.Length && record.Values.Length == outputSize)
                {
                    if (record.Kind == ScopeLogKind.Waveform) records &= record.FirstIndex == starts[k] / decimation;
                    for (int i = 0; i < outputSize; i++)
                        records &= record.Values[i] == starts[k] + decimation * i + (decimation - 1) / 2.0;
                }
            }
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            var d0 = deep[0].ToArray(); var d2 = deep[2].ToArray();
            bool copied = d0.Length == 3 * outputSize && d2.Length == 3 * outputSize;
            for (int k = 0; copied && k < starts.Length; k++)
                for (int i = 0; i < outputSize; i++)
                {
                    double expected = starts[k] + decimation * i + (decimation - 1) / 2.0;
                    copied &= d0[k * outputSize + i] == expected && d2[k * outputSize + i] == 1000 + expected;
                }
            long end = starts[starts.Length - 1] + blockSize;
            ok = drained && records && copied && inputRecords == 3 && waveRecords == 3 && gapRecords == 1
                && a.EmitWireIndex == end && b.EmitWireIndex == end
                && Get<long>(window, "_pathRollingPlanarBlocks") == 3 && Get<long>(window, "_pathLegacyChunkCalls") == 0;
            detail = "drained=" + drained + " records=" + records + " copied=" + copied
                + " input/wave/gap=" + inputRecords + "/" + waveRecords + "/" + gapRecords;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_scopeLog", null); Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (writer != null) writer.Dispose();
            if (session != null) session.Dispose();
            device.Dispose();
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
        SelfTestHost.Check(ok, "rolling logger copies borrowed D=" + decimation
            + " planes and ignores CH3 outside its selection range", detail);
    }

    // Execute AUTO itself, not just its synchronized reader. Continuous
    // sweeps retain mode history, while a real source gap must retire it.
    private static void RunAutoGapSweep(AcquireMode mode)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        ScopeTapHub.Tap subscriber = null; ScopeTapProducer producer = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            var autoEnds = Get<long[]>(window, "_autoWireEnd");
            for (int i = 0; i < autoEnds.Length; i++) autoEnds[i] = -1;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            subscriber = ScopeTapHub.Subscribe();
            double rate = mode == AcquireMode.HighRes ? 1000.0 / 6 : 1000.0 / 3;
            ScopeTapHub.RunStarted(sources.Length, rate, "triggered", 16, AcquisitionProvenance.Default, out producer);
            Set(window, "_tapProducer", producer);
            MethodInfo sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            int[] starts = { 0, 12, 27 }; short[] levels = { 1, 11, 100 };
            int size = mode == AcquireMode.HighRes ? 2 : 4;
            bool values = true, snapshots = true; double[] firstSnapshot = null;
            for (int k = 0; k < starts.Length; k++)
            {
                var x = new short[12]; var y = new short[12];
                for (int i = 0; i < x.Length; i++) { x[i] = levels[k]; y[i] = (short)(100 + levels[k]); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = starts[k], SampleCount = x.Length,
                    SampleRateHz = 1000, Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                sweep.Invoke(window, new object[] { null });
                var current = Get<double[][]>(window, "_deepWindow");
                values &= current[0] != null && current[2] != null && current[0].Length == size && current[2].Length == size;
                if (current[0] != null && current[2] != null && current[0].Length == size && current[2].Length == size)
                {
                    for (int i = 0; i < size; i++)
                    {
                        double expected = levels[k];
                        if (k == 1 && mode == AcquireMode.Average)
                            expected = 11.0 - 10.0 * Math.Pow(15.0 / 17.0, i + 1);
                        else if (k == 1 && mode == AcquireMode.Envelope && i % 2 == 0) expected = 1;
                        values &= Math.Abs(current[0][i] - expected) < 1e-9
                            && Math.Abs(current[2][i] - (100 + expected)) < 1e-9;
                    }
                }
                if (k == 0) firstSnapshot = current[0];
                else snapshots &= firstSnapshot != null && !object.ReferenceEquals(firstSnapshot, current[0]);
            }
            if (firstSnapshot != null) foreach (double v in firstSnapshot) snapshots &= v == 1;
            object[] args = { 0, null, null };
            bool snap = (bool)typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance).Invoke(window, args);
            var seams = (int[])args[2];
            var d0 = (double[])args[1];
            bool deep = snap && d0.Length == 3 * size && seams.Length == 1 && seams[0] == 2 * size;
            var tap0 = new double[size]; var tap2 = new double[size];
            long end0, end2, ver0, ver2; object id0, id2;
            var header = ScopeTapHub.Current;
            bool taps = ScopeTapHub.Channels[0].SnapshotLatestForMeasurement(tap0, header, out end0, out id0, out ver0) == size
                && ScopeTapHub.Channels[2].SnapshotLatestForMeasurement(tap2, header, out end2, out id2, out ver2) == size
                && id0 != null && id2 != null && !object.ReferenceEquals(id0, id2);
            for (int i = 0; i < size; i++) taps &= tap0[i] == 100 && tap2[i] == 200;
            ok = values && snapshots && deep && taps && a.EmitWireIndex == 39 && b.EmitWireIndex == 39
                && Get<long>(window, "_pathAutoPlanar") == 3 && Get<long>(window, "_pathAutoFallback") == 0
                && Get<long>(window, "_pathLegacyChunkCalls") == 0;
            detail = "values=" + values + " snapshot=" + snapshots + " deep=" + deep + " taps=" + taps
                + " cursor=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (subscriber != null) subscriber.Dispose();
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null); Set(window, "_tapProducer", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "AUTO planar " + mode + " keeps continuous history and resets it across a real gap", detail);
    }

    // The trigger task's fit probe consumes raw samples on every plane.
    // After the handoff, AUTO must treat that unseen interval as a seam,
    // not apply mode history as though it had consumed those samples.
    private static void RunAutoInterveningProbe(AcquireMode mode)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            var ends = Get<long[]>(window, "_autoWireEnd");
            for (int i = 0; i < ends.Length; i++) ends[i] = -1;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            var sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            Action<int, int, short> emit = delegate(int start, int count, short level)
            {
                var x = new short[count]; var y = new short[count];
                for (int i = 0; i < count; i++) { x[i] = level; y[i] = (short)(100 + level); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = count, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
            };
            emit(0, 6, 1); sweep.Invoke(window, new object[] { null });
            emit(6, 3, 20); emit(9, 6, 100);
            var probe = typeof(OscilloscopeWindow).GetMethod("TryReadPlanarFitProbe", BindingFlags.Static | BindingFlags.NonPublic);
            object[] args = { sources, session, 2, 3, 1000.0, null };
            bool used = (bool)probe.Invoke(null, args);
            var samples = (double[])args[5];
            bool probeOk = used && samples != null && samples.Length == 3 && samples[0] == 120 && samples[2] == 120
                && a.EmitWireIndex == 9 && b.EmitWireIndex == 9;
            sweep.Invoke(window, new object[] { null });
            object[] snap = { 0, null, null };
            bool captured = (bool)typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance).Invoke(window, snap);
            var data = (double[])snap[1]; var seams = (int[])snap[2];
            int per = mode == AcquireMode.HighRes ? 1 : 2;
            bool values = captured && data.Length == 2 * per && seams.Length == 1 && seams[0] == per;
            for (int i = 0; values && i < data.Length; i++) values &= data[i] == (i < per ? 1 : 100);
            var other = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[2].ToArray();
            values &= other.Length == 2 * per;
            for (int i = 0; values && i < other.Length; i++) values &= other[i] == (i < per ? 101 : 200);
            ok = probeOk && values && a.EmitWireIndex == 15 && b.EmitWireIndex == 15
                && Get<long>(window, "_pathAutoPlanar") == 2 && Get<long>(window, "_pathAutoFallback") == 0;
            detail = "probe=" + probeOk + " values=" + values + " cursor=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "AUTO planar " + mode + " resets history after intervening synchronized fit probe", detail);
    }

    // Two raw samples form a partial D=3 group. A D edit or a real UI
    // mode edit-and-return before the next sweep must discard that carry.
    private static void RunAutoGeometryChange(string scenario)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            var ends = Get<long[]>(window, "_autoWireEnd");
            for (int i = 0; i < ends.Length; i++) ends[i] = -1;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            var sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            Action<int, short[]> emit = delegate(int start, short[] x)
            {
                var y = new short[x.Length]; for (int i = 0; i < x.Length; i++) y[i] = (short)(100 + x[i]);
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = x.Length, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                sweep.Invoke(window, new object[] { null });
            };
            emit(0, new short[] { 1, 2 });
            bool empty = Get<double[][]>(window, "_deepWindow")[0] == null;
            if (scenario == "transient-mode")
            {
                var combo = Get<System.Windows.Controls.ComboBox>(window, "DetectCombo");
                combo.SelectedIndex = 3; // Average
                combo.SelectedIndex = 0; // Sample again, before another sweep
            }
            else if (scenario == "unrelated-depth")
                Get<System.Windows.Controls.TextBox>(window, "AvgCountBox").Text = "32";
            else { Set(window, "_decimFactor", 2); Set(window, "_activeSampleRate", 500.0); }
            bool sameRatio = scenario != "ratio";
            short[] next = sameRatio ? new short[] { 10, 20, 30 } : new short[] { 10, 20 };
            short[] last = sameRatio ? new short[] { 30, 40, 50 } : new short[] { 30, 40 };
            double firstExpected = scenario == "unrelated-depth" ? 13.0 / 3 : sameRatio ? 20 : 15;
            double lastExpected = scenario == "unrelated-depth" ? 80.0 / 3 : sameRatio ? 40 : 35;
            emit(2, next);
            var secondWindow = Get<double[][]>(window, "_deepWindow")[0];
            bool second = secondWindow != null && secondWindow.Length == 1 && Math.Abs(secondWindow[0] - firstExpected) < 1e-9;
            emit(2 + next.Length, last);
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            var d0 = deep[0].ToArray(); var d2 = deep[2].ToArray();
            bool contents = d0.Length == 2 && d2.Length == 2 && Math.Abs(d0[0] - firstExpected) < 1e-9
                && Math.Abs(d0[1] - lastExpected) < 1e-9 && Math.Abs(d2[0] - (100 + firstExpected)) < 1e-9
                && Math.Abs(d2[1] - (100 + lastExpected)) < 1e-9;
            long end = 2 + next.Length + last.Length;
            ok = empty && second && contents && Math.Abs(secondWindow[0] - firstExpected) < 1e-9
                && a.EmitWireIndex == end && b.EmitWireIndex == end
                && Get<long>(window, "_pathAutoPlanar") == 3 && Get<long>(window, "_pathAutoFallback") == 0;
            detail = "empty=" + empty + " second=" + second + " contents=" + contents
                + " cursor=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "AUTO planar " + scenario
            + " edit handles partial decimator carry across sweeps", detail);
    }

    // A gap can be observed on a sweep too short to emit a D=3 group.
    // The seam and reset must survive until a later sweep emits data.
    private static void RunAutoShortGap(AcquireMode mode)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            var ends = Get<long[]>(window, "_autoWireEnd");
            for (int i = 0; i < ends.Length; i++) ends[i] = -1;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            var sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            Action<int, short[]> emit = delegate(int start, short[] x)
            {
                var y = new short[x.Length]; for (int i = 0; i < x.Length; i++) y[i] = (short)(100 + x[i]);
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = x.Length, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                sweep.Invoke(window, new object[] { null });
            };
            emit(0, new short[] { 1, 2, 3 });
            var saved = Get<double[][]>(window, "_deepWindow")[0];
            emit(6, new short[] { 100, 100 });
            bool pending = Get<bool[]>(window, "_autoDeepSeamPending")[0]
                && Get<bool[]>(window, "_autoDeepSeamPending")[2]
                && Get<double[][]>(window, "_deepWindow")[0] == null;
            emit(8, new short[] { 100 });
            object[] snap = { 0, null, null };
            bool captured = (bool)typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance).Invoke(window, snap);
            var data = (double[])snap[1]; var seams = (int[])snap[2];
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            var second = deep[2].ToArray();
            bool values = captured && data.Length == 2 && data[0] == 2 && data[1] == 100
                && second.Length == 2 && second[0] == 102 && second[1] == 200
                && seams.Length == 1 && seams[0] == 1;
            bool retained = saved != null && saved.Length == 1 && saved[0] == 2;
            ok = pending && values && retained && !Get<bool[]>(window, "_autoDeepSeamPending")[0]
                && a.EmitWireIndex == 9 && b.EmitWireIndex == 9
                && Get<long>(window, "_pathAutoPlanar") == 3 && Get<long>(window, "_pathAutoFallback") == 0;
            detail = "pending=" + pending + " values=" + values + " retained=" + retained
                + " cursor=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "AUTO planar " + mode + " preserves a gap through an empty post-gap sweep", detail);
    }

    private static void RunAutoOddPairs(AcquireMode mode, bool gap)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            Set(window, "_activeSampleRate", 1000.0); Set(window, "_decimFactor", 1);
            var ends = Get<long[]>(window, "_autoWireEnd");
            for (int i = 0; i < ends.Length; i++) ends[i] = -1;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            var sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            Action<int, short[]> emit = delegate(int start, short[] x)
            {
                var y = new short[x.Length]; for (int i = 0; i < x.Length; i++) y[i] = (short)(100 + x[i]);
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = x.Length, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
                sweep.Invoke(window, new object[] { null });
            };
            emit(0, new short[] { 1, 3, 5 });
            int nextStart = gap ? 6 : 3;
            emit(nextStart, new short[] { 9 });
            bool pending = !gap || (Get<bool[]>(window, "_autoDeepSeamPending")[0]
                && Get<double[][]>(window, "_deepWindow")[0] == null);
            if (gap) emit(nextStart + 1, new short[] { 11 });
            object[] snap = { 0, null, null };
            bool captured = (bool)typeof(OscilloscopeWindow).GetMethod("TrySnapshotDeep", PrivateInstance).Invoke(window, snap);
            var data = (double[])snap[1]; var seams = (int[])snap[2];
            double[] expected = mode == AcquireMode.HighRes
                ? new[] { 2.0, gap ? 10.0 : 7.0 }
                : new[] { 1.0, 3.0, gap ? 9.0 : 5.0, gap ? 11.0 : 9.0 };
            var other = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[2].ToArray();
            bool values = captured && data.Length == expected.Length && other.Length == expected.Length;
            for (int i = 0; values && i < expected.Length; i++)
                values &= data[i] == expected[i] && other[i] == 100 + expected[i];
            bool seam = seams.Length == (gap ? 1 : 0) && (!gap || seams[0] == expected.Length / 2);
            long end = nextStart + (gap ? 2 : 1);
            ok = pending && values && seam && a.EmitWireIndex == end && b.EmitWireIndex == end
                && Get<long>(window, "_pathAutoPlanar") == (gap ? 3 : 2)
                && Get<long>(window, "_pathAutoFallback") == 0;
            detail = "pending=" + pending + " values=" + values + " seam=" + seam
                + " cursor=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "AUTO planar " + mode + " odd pairs " + (gap ? "reset at gap" : "carry continuously"), detail);
    }

    private static void RunAutoNonPlanarFallback()
    {
        OscilloscopeWindow window = null; bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            var ends = Get<long[]>(window, "_autoWireEnd");
            for (int i = 0; i < ends.Length; i++) ends[i] = -1;
            Get<ScopeChannel[]>(window, "_chanCfg")[0].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            var source = new PlainSource(); Get<ISampleSource[]>(window, "_sources")[0] = source;
            var sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            sweep.Invoke(window, new object[] { null });
            var saved = Get<double[][]>(window, "_deepWindow")[0];
            sweep.Invoke(window, new object[] { null });
            var current = Get<double[][]>(window, "_deepWindow")[0];
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[0].ToArray();
            bool values = saved != null && saved.Length == 21 && saved[0] == 1 && saved[20] == 61
                && current != null && current.Length == 21 && Math.Abs(current[0] - 64.0 / 3) < 1e-10
                && current[1] == 3 && current[20] == 60 && deep.Length == 42;
            ok = values && source.SamplesEmitted == 128 && Get<long>(window, "_pathAutoFallback") == 2
                && Get<long>(window, "_pathAutoPlanar") == 0;
            detail = "values=" + values + " emitted=" + source.SamplesEmitted;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
        }
        SelfTestHost.Check(ok, "AUTO nonplanar fallback retains decimator carry and owned sweep windows", detail);
    }

    // AUTO creates a fresh owned reader per handoff. Short/dry sweeps must
    // not allocate full 65536-sample planes for a three-sample live tail.
    private static void RunAutoShortReadAllocation()
    {
        const int sweeps = 20, request = 65536;
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            Set(window, "_activeSampleRate", 1000.0); Set(window, "_decimFactor", 1);
            Set(window, "_preSamples", request / 2); Set(window, "_postSamples", request / 2);
            var ends = Get<long[]>(window, "_autoWireEnd");
            for (int i = 0; i < ends.Length; i++) ends[i] = -1;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            foreach (int ch in new[] { 0, 2 }) configs[ch].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            var sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            sweep.Invoke(window, new object[] { null }); // warm the dry path
            long dryStart = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < sweeps; k++) sweep.Invoke(window, new object[] { null });
            long dryBytes = GC.GetAllocatedBytesForCurrentThread() - dryStart;
            long shortBytes = 0; bool values = true; double[] first = null;
            for (int k = 0; k < sweeps; k++)
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 3L * k, SampleCount = 3, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { (short)k, (short)(k + 1), (short)(k + 2) },
                        new short[] { (short)(100 + k), (short)(101 + k), (short)(102 + k) } } });
                long begin = GC.GetAllocatedBytesForCurrentThread();
                sweep.Invoke(window, new object[] { null });
                shortBytes += GC.GetAllocatedBytesForCurrentThread() - begin;
                var windows = Get<double[][]>(window, "_deepWindow");
                values &= windows[0] != null && windows[0].Length == 3 && windows[0][0] == k
                    && windows[2] != null && windows[2].Length == 3 && windows[2][2] == 102 + k;
                if (k == 0) first = windows[0];
            }
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            long eagerPayload = (long)sweeps * 2 * request * sizeof(double);
            ok = values && first != null && first[0] == 0 && first[2] == 2
                && deep[0].Count == 3 * sweeps && deep[2].Count == 3 * sweeps
                && a.EmitWireIndex == 3L * sweeps && b.EmitWireIndex == 3L * sweeps
                && Get<long>(window, "_pathAutoPlanar") == 2 * sweeps + 1
                && Get<long>(window, "_pathAutoFallback") == 0
                && dryBytes < eagerPayload / 10 && shortBytes < eagerPayload / 10;
            detail = "dry=" + dryBytes + " short=" + shortBytes + " former-eager-payload=" + eagerPayload
                + " values=" + values + " cursor=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        Console.WriteLine("  AUTO short-read allocation (current thread): " + detail);
        SelfTestHost.Check(ok, "real AUTO dry/short sweeps avoid eager full-plane arrays and retain prior windows", detail);
    }

    // Exercise the reset actually called by StartTriggered. One reused
    // window simulates two runs, including same local wire indices.
    private static void RunAutoRunReset(AcquireMode mode)
    {
        OscilloscopeWindow window = null; bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, mode);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            Set(window, "_activeSampleRate", 1000.0); Set(window, "_decimFactor", 1);
            Get<ScopeChannel[]>(window, "_chanCfg")[0].Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            var source = new PlainSource(); var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = source;
            Set(window, "_preSamples", 128); Set(window, "_postSamples", 128);
            var sweep = typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance);
            sweep.Invoke(window, new object[] { null }); // 64 input samples populate mode state.
            // Seed the odd pair and D=3 carry as a short, final sweep would.
            Get<ScopeAcquisition.StreamPairs[]>(window, "_streamPairs")[0].Process(new[] { 777.0 }, mode);
            var decimators = (Array)typeof(OscilloscopeWindow).GetField("_decimators", PrivateInstance).GetValue(window);
            object decimator = decimators.GetValue(0);
            var process = decimator.GetType().GetMethod("Process");
            process.Invoke(decimator, new object[] { new[] { 777.0 }, 3 });
            typeof(OscilloscopeWindow).GetMethod("ResetTriggeredStreamState", PrivateInstance).Invoke(window, null);
            var partial = (double[])process.Invoke(decimator, new object[] { new[] { 3.0, 6.0 }, 3 });
            var complete = (double[])process.Invoke(decimator, new object[] { new[] { 9.0 }, 3 });
            bool decimatorReset = partial.Length == 0 && complete.Length == 1 && complete[0] == 6;
            typeof(OscilloscopeWindow).GetMethod("ResetDisplayBuffers", PrivateInstance).Invoke(window, null);
            sweep.Invoke(window, new object[] { null });
            var current = Get<double[][]>(window, "_deepWindow")[0];
            int length = mode == AcquireMode.HighRes ? 32 : 64;
            double first = mode == AcquireMode.HighRes ? 0.5 : 0.0;
            ok = decimatorReset && current != null && current.Length == length && Math.Abs(current[0] - first) < 1e-10
                && source.SamplesEmitted == 128 && Get<long>(window, "_pathAutoFallback") == 2;
            detail = "decimatorReset=" + decimatorReset + " length=" + (current == null ? -1 : current.Length)
                + " first=" + (current == null || current.Length == 0 ? double.NaN : current[0]);
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
        }
        SelfTestHost.Check(ok, "AUTO new triggered run retires " + mode + " state on the same window", detail);
    }

    // A planar mismatch is a failure, not permission to independently
    // consume whichever channels still happen to be present.
    private static void RunAutoInvalidMapping(string scenario)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null, foreign = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            Set(window, "_triggerMode", true); Set(window, "_autoMode", true);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            foreign = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 6, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                Int16Planes = new[] { new short[] { 1, 2, 3, 4, 5, 6 }, new short[] { 11, 12, 13, 14, 15, 16 } } });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(scenario == "foreign" ? foreign : session, device, 1, "CH3", 1000);
            var plain = new PlainSource(); var sources = Get<ISampleSource[]>(window, "_sources");
            sources[0] = a; sources[2] = scenario == "missing" ? null : (ISampleSource)b;
            if (scenario == "mixed") sources[1] = plain;
            if (scenario == "skew") b.SyncCursorTo(1);
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session); Set(window, "_runPlanarLive", true);
            long beforeA = a.EmitWireIndex, beforeB = b.EmitWireIndex;
            bool refused = false;
            try { typeof(OscilloscopeWindow).GetMethod("AutoSweep", PrivateInstance).Invoke(window, new object[] { null }); }
            catch (TargetInvocationException ex) { refused = ex.InnerException is InvalidOperationException; }
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            ok = refused && a.EmitWireIndex == beforeA && b.EmitWireIndex == beforeB && plain.SamplesEmitted == 0
                && deep[0].Count == 0 && deep[2].Count == 0
                && Get<long>(window, "_pathAutoPlanar") == 0 && Get<long>(window, "_pathAutoFallback") == 0;
            detail = "refused=" + refused + " cursors=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            if (foreign != null) foreign.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "AUTO planar " + scenario + " mapping fails without independent fallback or publication", detail);
    }

    // Allocation-only comparison of the two REAL synchronized-reader APIs.
    // Not a throughput, latency, GC-pause, or device benchmark. Both readers
    // see the same samples, rate, block size, number of copies and metadata.
    private static void RunBorrowedAllocationComparison()
    {
        const int points = 4096, blocks = 20;
        var device = new Device(); PlanarLiveSession ownedSession = null, borrowedSession = null;
        bool ok = false; string detail = "";
        try
        {
            ownedSession = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 131072, null,
                new[] { "CH1", "CH3" });
            borrowedSession = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 131072, null,
                new[] { "CH1", "CH3" });
            var oa = new PlanarChannelStreamSource(ownedSession, device, 0, "CH1", 1000);
            var ob = new PlanarChannelStreamSource(ownedSession, device, 1, "CH3", 1000);
            var ba = new PlanarChannelStreamSource(borrowedSession, device, 0, "CH1", 1000);
            var bb = new PlanarChannelStreamSource(borrowedSession, device, 1, "CH3", 1000);
            var owned = new PlanarSynchronizedReader(ownedSession, new[] { oa, ob }, 1000);
            var borrowed = new PlanarSynchronizedReader(borrowedSession, new[] { ba, bb }, 1000);
            for (int k = 0; k < blocks; k++)
            {
                var x = new short[points]; var y = new short[points];
                for (int i = 0; i < points; i++) { x[i] = (short)(k + i % 19); y[i] = (short)(100 + k + i % 17); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = (long)k * points, SampleCount = points,
                    SampleRateHz = 1000, Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
            }
            double ownedSum = 0, borrowedSum = 0; int borrowIndex = 0; bool values = true;
            Action<PlanarSynchronizedBlock, int> verify = delegate(PlanarSynchronizedBlock block, int index)
            {
                if (block.StartG != (long)index * points || block.Count != points || block.SampleRateHz != 1000
                    || block.GapAfter || block.Overflowed || block.SkippedSamples != 0 || block.SkippedGapEvents != 0)
                { values = false; return; }
                for (int i = 0; i < points; i++)
                    values &= block.Planes[0][i] == index + i % 19 && block.Planes[1][i] == 100 + index + i % 17;
            };
            Action<PlanarSynchronizedBlock> consume = delegate(PlanarSynchronizedBlock block)
            {
                verify(block, borrowIndex);
                if (block.Count == points) borrowedSum += block.Planes[0][0] + block.Planes[1][points - 1];
                borrowIndex++;
            };
            // Warm code paths and establish the borrowed buffer before the
            // measured section; no forced GC or wall-clock threshold.
            var warm = owned.Read(points); verify(warm, 0);
            if (warm.Count == points) ownedSum += warm.Planes[0][0] + warm.Planes[1][points - 1];
            borrowed.ConsumeNext(points, consume);
            long beginOwned = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 1; k < blocks; k++)
            {
                var block = owned.Read(points);
                verify(block, k);
                if (block.Count == points) ownedSum += block.Planes[0][0] + block.Planes[1][points - 1];
            }
            long ownedBytes = GC.GetAllocatedBytesForCurrentThread() - beginOwned;
            long beginBorrowed = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 1; k < blocks; k++) borrowed.ConsumeNext(points, consume);
            long borrowedBytes = GC.GetAllocatedBytesForCurrentThread() - beginBorrowed;
            long payload = (long)(blocks - 1) * 2 * points * sizeof(double);
            ok = values && borrowedSum == ownedSum && borrowIndex == blocks
                && oa.EmitWireIndex == (long)blocks * points && ob.EmitWireIndex == (long)blocks * points
                && ba.EmitWireIndex == (long)blocks * points && bb.EmitWireIndex == (long)blocks * points
                && ownedBytes - borrowedBytes >= payload * 9 / 10;
            detail = "owned=" + ownedBytes + " borrowed=" + borrowedBytes + " payload=" + payload
                + " sum=" + ownedSum + "/" + borrowedSum + " values=" + values;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (ownedSession != null) ownedSession.Dispose();
            if (borrowedSession != null) borrowedSession.Dispose();
            device.Dispose();
        }
        Console.WriteLine("  allocation comparison (current thread): " + detail);
        SelfTestHost.Check(ok, "borrowed rolling reader avoids full-plane allocation over 19 equal two-channel blocks", detail);
    }

    // Inject an exhausted output frontier into the real planar drain; the
    // block is already read/processed, so the worker must retire without
    // publishing the overflowing gap or feeding either consumer.
    private static void RunRollingOrdinalExhaustion(string scenario)
    {
        OscilloscopeWindow window = null; PlanarLiveSession session = null;
        ScopeTapProducer producer = null; ScopeTapHub.Tap subscriber = null;
        var device = new Device(); bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            var end = Get<long[]>(window, "_tapWireEnd"); var rawEnd = Get<long[]>(window, "_tapRawWireEnd");
            var ratio = Get<long[]>(window, "_tapWireRatio"); var rate = Get<double[]>(window, "_tapWireRate");
            bool continuous = scenario == "continuous", rateEdit = scenario == "rate-edit";
            long originalEnd = continuous ? long.MaxValue : long.MaxValue - 1;
            long originalRaw = continuous ? 6 : 0;
            foreach (int ch in new[] { 0, 2 })
            {
                end[ch] = originalEnd; rawEnd[ch] = originalRaw;
                ratio[ch] = rateEdit ? 6 : 3; rate[ch] = rateEdit ? 1000.0 / 6 : 1000.0 / 3;
            }
            subscriber = ScopeTapHub.Subscribe();
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            long gap0 = ScopeTapHub.Channels[0].GapSeq, gap2 = ScopeTapHub.Channels[2].GapSeq;
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            Action<int> emit = delegate(int start)
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 3, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3 }, new short[] { 4, 5, 6 } } });
            };
            emit(6);
            bool refused = !(bool)drain.Invoke(window, new object[] { 1, context, session, 1000.0 / 3, 3,
                System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, 3L });
            bool fault = (bool)contextType.GetField("RollingFaulted").GetValue(context);
            emit(9);
            bool retired = !(bool)drain.Invoke(window, new object[] { 1, context, session, 1000.0 / 3, 3,
                System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, 3L });
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer");
            var tap0 = new double[4]; var tap2 = new double[4];
            bool unchanged = deep[0].Count == 0 && deep[2].Count == 0
                && ScopeTapHub.Channels[0].SnapshotLatest(tap0) == 0 && ScopeTapHub.Channels[2].SnapshotLatest(tap2) == 0
                && ScopeTapHub.Channels[0].GapSeq == gap0 && ScopeTapHub.Channels[2].GapSeq == gap2
                && end[0] == originalEnd && rawEnd[0] == originalRaw;
            ok = refused && fault && retired && unchanged && a.EmitWireIndex == 9 && b.EmitWireIndex == 9
                && Get<long>(window, "_pathLegacyChunkCalls") == 0;
            detail = "refused=" + refused + " fault=" + fault + " retired=" + retired + " unchanged=" + unchanged
                + " cursors=" + a.EmitWireIndex + "/" + b.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (subscriber != null) subscriber.Dispose();
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "exhausted rolling ordinal " + scenario
            + " retires planar worker before publishing gap or values", detail);
    }

    private static void RunRollingFaultRetirement()
    {
        OscilloscopeWindow window = null;
        PlanarLiveSession session = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        bool ok = false; string detail = "";
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources"); sources[0] = a; sources[2] = b;
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Average);
            Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo drain = typeof(OscilloscopeWindow).GetMethod("DrainPlanarRollingBlocks", PrivateInstance);
            MethodInfo tick = typeof(OscilloscopeWindow).GetMethod("RunDrainTick", PrivateInstance);
            Action<int> emit = start => {
                var x = new short[64]; var y = new short[64];
                for (int i = 0; i < 64; i++) { x[i] = ParityValue(0, start + i); y[i] = ParityValue(2, start + i); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { x, y } });
            };
            Func<int, object, bool> run = (gen, ctx) => (bool)drain.Invoke(window, new object[] {
                gen, ctx, session, 1000.0 / 3, 3, System.Diagnostics.Stopwatch.GetTimestamp(), 16.0, 64L });
            emit(0); bool first = run(1, context);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            ScopeChannel original = configs[0]; configs[0] = new ScopeChannel();
            emit(64); bool refused = !run(1, context);
            configs[0] = original;
            long before0 = a.EmitWireIndex, before2 = b.EmitWireIndex;
            int held = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[0].Count;
            bool stillRefused = !run(1, context);
            tick.Invoke(window, new object[] { 1, context });
            bool frozen = before0 == 64 && before2 == 64 && a.EmitWireIndex == 64 && b.EmitWireIndex == 64
                && Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[0].Count == held;
            // A new worker owns a new context and generation; the old stop
            // callback must not make the latch global to the next worker.
            Set(window, "_drainGeneration", 2);
            object successor = Activator.CreateInstance(contextType, new object[] { producer });
            bool fresh = run(2, successor) && a.EmitWireIndex == 128 && b.EmitWireIndex == 128;
            ok = first && refused && stillRefused && frozen && fresh
                && Get<long>(window, "_pathLegacyChunkCalls") == 0;
            detail = "first=" + first + " refused=" + refused + " stillRefused=" + stillRefused
                + " frozen=" + frozen + " fresh=" + fresh + " cursor=" + a.EmitWireIndex;
        }
        catch (Exception ex) { detail = ex.ToString(); }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "faulted planar rolling worker stays retired after mapping is restored", detail);
    }

    // Run the complete tick entry, not just its block helper. Invalid planar
    // identities must never be silently interpreted as a non-planar fallback.
    private static bool MappingTick(string scenario, out string detail)
    {
        OscilloscopeWindow window = null;
        PlanarLiveSession session = null;
        ScopeTapProducer producer = null;
        var device = new Device();
        try
        {
            window = new OscilloscopeWindow(null); PrepareParityWindow(window, AcquireMode.Sample);
            object inputs = Get<object>(window, "_drainIn");
            inputs.GetType().GetField("PointsPerTick").SetValue(inputs, 1000);
            Set(window, "_drainInputs", inputs);
            var sources = Get<ISampleSource[]>(window, "_sources");
            PlanarChannelStreamSource a = null, b = null;
            bool plain = scenario == "plain";
            if (plain)
            {
                sources[0] = new PlainSource();
            }
            else
            {
                session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                    new[] { "CH1", "CH3" });
                a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                b = new PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
                sources[0] = a; sources[2] = b;
                Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
                Set(window, "_runPlanarLive", true); Set(window, "_runPlanarSourcesFrozen", new[] { a, b });
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 128, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[128], new short[128] } });
            }
            Set(window, "_runXferFamily", scenario == "partial-nonraw" || scenario == "valid-nonraw"
                ? WireFamily.Average : WireFamily.Raw);
            if (scenario == "partial-raw" || scenario == "partial-nonraw") sources[2] = null;
            if (scenario == "mixed-raw") sources[2] = new PlainSource();
            if (scenario == "missing-session") Set(window, "_runPlanarShadow", null);
            if (scenario == "missing-device") Set(window, "_runDevice", null);
            if (scenario == "orphan") Set(window, "_runPlanarLive", false);
            ScopeTapHub.RunStarted(sources.Length, 1000.0 / 3, "rolling", 16,
                AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo tick = typeof(OscilloscopeWindow).GetMethod("RunDrainTick", PrivateInstance);
            tick.Invoke(window, new object[] { 1, context });
            bool latched = (bool)contextType.GetField("RollingFaulted").GetValue(context);
            long calls = Get<long>(window, "_pathLegacyChunkCalls");
            int deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[0].Count;
            long cursor = a == null ? -1 : a.EmitWireIndex;
            long directSkips = Get<long>(window, "_pathDirectSourceSkips");
            bool ok;
            if (plain) ok = !latched && calls == 1 && deep > 0;
            else if (scenario == "valid-raw") ok = !latched && calls == 0 && directSkips == 2 && cursor == 0;
            else if (scenario == "valid-nonraw") ok = !latched && calls == 0 && cursor >= 64 && cursor <= 128
                && b.EmitWireIndex == cursor && deep > 0 && Get<long>(window, "_pathRollingPlanarBlocks") > 0;
            else
            {
                ok = latched && calls == 0 && deep == 0 && cursor == 0;
                // Restoring identity does not revive the failed worker before
                // the queued UI stop. A new worker owns a different context.
                sources[2] = b; Set(window, "_runDevice", device);
                Set(window, "_runPlanarShadow", session); Set(window, "_runPlanarLive", true);
                tick.Invoke(window, new object[] { 1, context });
                ok &= a.EmitWireIndex == 0 && Get<long>(window, "_pathLegacyChunkCalls") == 0;
            }
            detail = scenario + " latch=" + latched + " calls=" + calls + " cursor=" + cursor
                + " deep=" + deep + " skips=" + directSkips;
            return ok;
        }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                Set(window, "_runPlanarSourcesFrozen", null);
                var attached = Get<ISampleSource[]>(window, "_sources"); Array.Clear(attached, 0, attached.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
    }

    private static void RunRollingTickMappingPolicy()
    {
        foreach (string scenario in new[] { "valid-raw", "valid-nonraw", "plain", "partial-raw", "partial-nonraw",
            "mixed-raw", "missing-session", "missing-device", "orphan" })
        {
            bool ok = false; string detail = "";
            try { ok = MappingTick(scenario, out detail); }
            catch (Exception ex) { detail = scenario + " " + ex; }
            SelfTestHost.Check(ok, "rolling tick source mapping policy " + scenario, detail);
        }
    }

    // Exercise the actual nonplanar fallback entry point after extracting the
    // shared consumers. It must still process its samples, not merely bump a
    // legacy counter. The expected EMA is an independent scalar oracle.
    private static void RunLegacyFallback()
    {
        OscilloscopeWindow window = null;
        ScopeTapHub.Tap subscriber = null;
        ScopeTapProducer producer = null;
        bool ok = false;
        string detail = "";
        try
        {
            window = new OscilloscopeWindow(null);
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0] = new ScopeChannel();
            configs[0].Configure(1, ChannelCoupling.DC, false, false, 2, 3);
            configs[0].SetSampleRate(500);
            Set(window, "_activeSampleRate", 500.0); Set(window, "_decimFactor", 2);
            Set(window, "_acquireMode", AcquireMode.Average); Set(window, "_hideChartRender", true);
            Set(window, "_runFastMetrics", false); Set(window, "_drainIn", null);
            int n = Get<ISampleSource[]>(window, "_sources").Length;
            var ends = new long[n]; var rawEnds = new long[n]; var rates = new double[n];
            for (int i = 0; i < n; i++) { ends[i] = -1; rawEnds[i] = -1; rates[i] = -1; }
            Set(window, "_tapWireEnd", ends); Set(window, "_tapRawWireEnd", rawEnds);
            Set(window, "_tapWireRate", rates); Set(window, "_tapWireRatio", new long[n]);
            Set(window, "_pendingDrainSeam", new bool[n]);
            subscriber = ScopeTapHub.Subscribe();
            ScopeTapHub.RunStarted(n, 500, "rolling", 16, AcquisitionProvenance.Default, out producer);
            Type contextType = typeof(OscilloscopeWindow).GetNestedType("DrainTapContext", BindingFlags.NonPublic);
            object context = Activator.CreateInstance(contextType, new object[] { producer });
            MethodInfo legacy = typeof(OscilloscopeWindow).GetMethod("ProcessAcquiredChunk", PrivateInstance,
                null, new[] { typeof(int), typeof(double[]), contextType }, null);
            for (int chunk = 0; chunk < 4; chunk++)
            {
                var data = new double[64];
                for (int i = 0; i < data.Length; i++) data[i] = chunk * 64 + i;
                legacy.Invoke(window, new object[] { 0, data, context });
            }
            var deep = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[0].ToArray();
            var tail = new double[128];
            int taken = ScopeTapHub.Channels[0].SnapshotLatest(tail);
            double expected = 0;
            ok = deep.Length == 128 && taken == 128 && Get<long>(window, "_pathLegacyChunkCalls") == 4;
            for (int i = 0; ok && i < deep.Length; i++)
            {
                double input = (2 * i + 0.5) * 2 + 3;
                expected = i == 0 ? input : expected + (input - expected) * (2.0 / 17.0);
                ok &= Math.Abs(deep[i] - expected) < 1e-9 && Math.Abs(tail[i] - expected) < 1e-9;
            }
            detail = "deep=" + deep.Length + " tap=" + taken + " legacy=" + Get<long>(window, "_pathLegacyChunkCalls");
        }
        catch (Exception ex) { detail = ex.ToString(); ok = false; }
        finally
        {
            if (producer != null) ScopeTapHub.TryRunStopped(producer);
            if (subscriber != null) subscriber.Dispose();
            if (window != null) window.Close();
        }
        SelfTestHost.Check(ok, "nonplanar legacy fallback retains processed deep and tap output", detail);
    }

    private static void RunLongStopSnapshot()
    {
        OscilloscopeWindow window = null;
        var device = new Device();
        PlanarLiveSession session = null;
        bool ok = false;
        string detail = "";
        try
        {
            window = new OscilloscopeWindow(null);
            session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            var source = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var sources = Get<ISampleSource[]>(window, "_sources");
            sources[0] = source;
            var configs = Get<ScopeChannel[]>(window, "_chanCfg");
            configs[0] = new ScopeChannel();
            configs[0].Configure(1, ChannelCoupling.DC, false, false, 2, 3);
            Set(window, "_runDevice", device); Set(window, "_runPlanarShadow", session);
            Set(window, "_runPlanarLive", true); Set(window, "_runXferFamily", WireFamily.Raw);
            Set(window, "_decimFactor", 3); Set(window, "_acquireMode", AcquireMode.Average);
            Set(window, "_avgCount", 16); Set(window, "_drainGeneration", 1);
            const int size = 80003;
            var input = new short[size];
            for (int i = 0; i < size; i++) input[i] = (short)(i % 201 - 100);
            device.Emit(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = size, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { input }
            });
            var snapshot = typeof(OscilloscopeWindow).GetMethod("SnapshotPlanarTailToDeepBufferOnStop", PrivateInstance);
            snapshot.Invoke(window, new object[] { session, device });
            var result = Get<ScopeAcquisition.DeepRing[]>(window, "_deepBuffer")[0].ToArray();
            ok = result.Length == size / 3;
            double ema = 0;
            for (int i = 0; ok && i < result.Length; i++)
            {
                double value = ((double)input[3 * i] + input[3 * i + 1] + input[3 * i + 2]) / 3 * 2 + 3;
                ema = i == 0 ? value : ema + (value - ema) * (2.0 / 17.0);
                ok &= Math.Abs(result[i] - ema) < 1e-9;
            }
            detail = "actual=" + result.Length + " expected=" + (size / 3)
                + " ingested=" + session.IngestedFrames + " rejected=" + session.RejectedFrames;
        }
        catch (Exception ex) { detail = ex.ToString(); ok = false; }
        finally
        {
            if (window != null)
            {
                Set(window, "_running", false); Set(window, "_runPlanarLive", false);
                Set(window, "_runDevice", null); Set(window, "_runPlanarShadow", null);
                var sources = Get<ISampleSource[]>(window, "_sources");
                Array.Clear(sources, 0, sources.Length);
                window.Close();
            }
            if (session != null) session.Dispose();
            device.Dispose();
        }
        SelfTestHost.Check(ok, "stop snapshot keeps decimator and average state across 65536-sample copy boundary", detail);
    }

    // Independent scalar oracle for a monotone pair of input segments, after
    // D=2 and the affine ScopeChannel. Stateful modes reset at the gap.
    private static double[] Expected(AcquireMode mode, double offset)
    {
        var result = new System.Collections.Generic.List<double>();
        foreach (int first in new[] { 0, 131 })
        {
            var input = new double[64];
            for (int i = 0; i < input.Length; i++) input[i] = (first + 2 * i + 0.5 + offset) * 2 + 3;
            if (mode == AcquireMode.HighRes)
                for (int i = 0; i < input.Length; i += 2) result.Add((input[i] + input[i + 1]) / 2);
            else if (mode == AcquireMode.Average)
            {
                double value = input[0];
                result.Add(value);
                for (int i = 1; i < input.Length; i++)
                {
                    value += (input[i] - value) * (2.0 / 17.0);
                    result.Add(value);
                }
            }
            else if (mode == AcquireMode.Envelope)
                for (int i = 0; i < input.Length; i += 2)
                {
                    result.Add(input[Math.Max(0, i + 2 - 16)]);
                    result.Add(input[i + 1]);
                }
            else result.AddRange(input); // monotone: peak pairs remain in order
        }
        return result.ToArray();
    }

    private static bool Same(double[] a, double[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    private static void RunMode(AcquireMode mode)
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
            configs[0].Configure(1, ChannelCoupling.DC, false, false, 2, 3);
            configs[2].Configure(1, ChannelCoupling.DC, false, false, 2, 3);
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
            Set(window, "_acquireMode", mode);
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
            double acquiredRate = mode == AcquireMode.HighRes ? 250 : 500;
            ScopeTapHub.RunStarted(n, acquiredRate, "rolling", 16, AcquisitionProvenance.Default, out producer);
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
            var profiler = new DrainStageProfiler(n);
            contextType.GetField("Profile").SetValue(context, profiler);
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
            double[] expected0 = Expected(mode, 0), expected2 = Expected(mode, 1000);
            int half = expected0.Length / 2;
            ok = delivered && a.EmitWireIndex == 259 && b.EmitWireIndex == 259
                && pulled[0] == 256 && pulled[2] == 256
                && deep0.Length == expected0.Length && deep2.Length == expected2.Length
                && taken0 == half && taken2 == half && ScopeTapHub.Channels[0].GapSeq == gap0 + 1
                && ScopeTapHub.Channels[2].GapSeq == gap2 + 1 && meters[0].Count == half && meters[2].Count == half
                && ScopeTapHub.Current.SampleRateHz == acquiredRate
                && ScopeTapHub.Channels[0].FrontEnd != null && ScopeTapHub.Channels[0].FrontEnd.Applied
                && ScopeTapHub.Channels[0].FrontEnd.ProcessingSampleRateHz == 500
                && snapshot && seams.Length == 1 && seams[0] == half
                && Get<long>(window, "_pathRollingPlanarBlocks") == 4
                && Get<long>(window, "_pathLegacyChunkCalls") == 0
                && profiler.Report().Contains("synchronized blocks not stage-profiled=4 input_samples_per_plane=256");
            for (int i = 0; i < expected0.Length && i < deep0.Length && i < deep2.Length; i++)
            {
                ok &= Math.Abs(deep0[i] - expected0[i]) < 1e-9 && Math.Abs(deep2[i] - expected2[i]) < 1e-9;
                if (i < half && taken0 == half && taken2 == half)
                    ok &= Math.Abs(tail0[i] - expected0[half + i]) < 1e-9
                        && Math.Abs(tail2[i] - expected2[half + i]) < 1e-9;
            }
            detail = "delivered=" + delivered + " cursors=" + a.EmitWireIndex + "/" + b.EmitWireIndex
                + " pulled=" + pulled[0] + "/" + pulled[2] + " deep=" + deep0.Length + "/" + deep2.Length
                + " tap=" + taken0 + "/" + taken2 + " meter=" + meters[0].Count + "/" + meters[2].Count
                + " seams=" + (seams == null ? -1 : seams.Length)
                + " blocks=" + Get<long>(window, "_pathRollingPlanarBlocks")
                + " legacy=" + Get<long>(window, "_pathLegacyChunkCalls");

            // Exercise stop-time reconstruction itself for every mode. The
            // two gapped segments must match the independently computed
            // rolling oracle, including streaming Average/Envelope state.
            Set(window, "_runXferFamily", WireFamily.Raw);
            MethodInfo reconstruct = typeof(OscilloscopeWindow).GetMethod("SnapshotPlanarTailToDeepBufferOnStop", PrivateInstance);
            reconstruct.Invoke(window, new object[] { session, device });
            var restored0 = deep[0].ToArray(); var restored2 = deep[2].ToArray();
            bool restored = restored0.Length == expected0.Length && restored2.Length == expected2.Length;
            for (int i = 0; restored && i < expected0.Length; i++)
                restored &= Math.Abs(restored0[i] - expected0[i]) < 1e-9
                    && Math.Abs(restored2[i] - expected2[i]) < 1e-9;
            object[] restoredArgs = { 0, null, null };
            bool restoredSnapshot = (bool)snap.Invoke(window, restoredArgs);
            var restoredSeams = (int[])restoredArgs[2];
            restored &= restoredSnapshot && restoredSeams.Length == 1 && restoredSeams[0] == half;
            SelfTestHost.Check(restored, "stop reconstructs " + mode + " with rolling ordering and gap state",
                "deep=" + restored0.Length + "/" + restored2.Length + " expected=" + expected0.Length
                    + " seams=" + (restoredSeams == null ? -1 : restoredSeams.Length));
            Set(window, "_runXferFamily", WireFamily.Average);

            if (mode == AcquireMode.Sample)
            {
                MethodInfo refCount = typeof(OscilloscopeWindow).GetMethod("TryGetPlanarAvailableSampleCount", PrivateInstance);
                MethodInfo refCopy = typeof(OscilloscopeWindow).GetMethod("TryCopyContinuousPlanarTail", PrivateInstance);
                var referenceTail = new double[10];
                Set(window, "_runXferFamily", WireFamily.Raw);
                bool decimRefused = (int)refCount.Invoke(window, new object[] { 0 }) == 0
                    && !(bool)refCopy.Invoke(window, new object[] { 0, referenceTail });
                Set(window, "_decimFactor", 1);
                bool wrongRateRefused = !(bool)refCopy.Invoke(window, new object[] { 0, referenceTail });
                Set(window, "_activeSampleRate", 1000.0);
                bool affineAllowed = (int)refCount.Invoke(window, new object[] { 0 }) == 259
                    && (bool)refCopy.Invoke(window, new object[] { 0, referenceTail });
                for (int i = 0; i < referenceTail.Length; i++)
                    affineAllowed &= Math.Abs(referenceTail[i] - ((249 + i) * 2 + 3)) < 1e-9;
                MethodInfo refCopyCore = typeof(OscilloscopeWindow).GetMethod("TryCopyContinuousPlanarTailCore", PrivateInstance);
                var originalConfig = configs[0];
                Action swapConfig = delegate
                {
                    var replacement = new ScopeChannel();
                    replacement.Configure(1, ChannelCoupling.DC, false, false, 2, 3);
                    configs[0] = replacement;
                };
                bool changedConfigRefused = !(bool)refCopyCore.Invoke(window, new object[] { 0, referenceTail, swapConfig });
                configs[0] = originalConfig;
                Action removeSource = delegate { sources[0] = null; };
                bool changedSourceRefused = !(bool)refCopyCore.Invoke(window, new object[] { 0, referenceTail, removeSource });
                sources[0] = a;
                configs[0].Configure(1, ChannelCoupling.AC, false, false, 2, 3);
                bool acRefused = (int)refCount.Invoke(window, new object[] { 0 }) == 0
                    && !(bool)refCopy.Invoke(window, new object[] { 0, referenceTail });
                configs[0].Configure(1, ChannelCoupling.DC, true, false, 2, 3);
                bool bwRefused = !(bool)refCopy.Invoke(window, new object[] { 0, referenceTail });
                configs[0].Configure(1, ChannelCoupling.DC, false, false, 2, 3);
                sources[0] = null;
                bool mappingRefused = !(bool)refCopy.Invoke(window, new object[] { 0, referenceTail });
                sources[0] = a;
                Set(window, "_activeSampleRate", 500.0);
                Set(window, "_decimFactor", 2);
                Set(window, "_runXferFamily", WireFamily.Average);
                SelfTestHost.Check(decimRefused && wrongRateRefused && affineAllowed && acRefused && bwRefused && mappingRefused
                        && changedConfigRefused && changedSourceRefused,
                    "Ref A direct planar tail refuses incompatible grids and stateful front ends",
                    "decim=" + decimRefused + " rate=" + wrongRateRefused + " affine=" + affineAllowed
                        + " AC=" + acRefused + " BW=" + bwRefused + " mapping=" + mappingRefused
                        + " configRace=" + changedConfigRefused + " sourceRace=" + changedSourceRefused);

                MethodInfo snapshotStop = typeof(OscilloscopeWindow).GetMethod("SnapshotPlanarTailToDeepBufferOnStop", PrivateInstance);
                deep[2].Clear();
                snapshotStop.Invoke(window, new object[] { session, device });
                bool nonRawPreserved = Same(deep0, deep[0].ToArray()) && deep[2].Count == 0;
                Set(window, "_runXferFamily", WireFamily.Raw);
                sources[2] = null;
                snapshotStop.Invoke(window, new object[] { session, device });
                bool mixedPreserved = Same(deep0, deep[0].ToArray()) && deep[2].Count == 0;
                sources[2] = b;
                snapshotStop.Invoke(window, new object[] { session, device });
                bool directReconstructed = deep[0].Count > 0 && deep[2].Count > 0;
                var rawBeforeFault = deep[0].ToArray();
                deep[2].Clear();
                MethodInfo snapshotCore = typeof(OscilloscopeWindow).GetMethod("SnapshotPlanarTailToDeepBufferOnStopCore", PrivateInstance);
                Action<int> editDuringCopy = delegate(int index)
                {
                    if (index == 0) configs[0].Configure(1, ChannelCoupling.DC, false, false, 4, 3);
                };
                snapshotCore.Invoke(window, new object[] { session, device, editDuringCopy });
                bool editPreserved = Same(rawBeforeFault, deep[0].ToArray()) && deep[2].Count == 0;
                configs[0].Configure(1, ChannelCoupling.DC, false, false, 2, 3);
                Action<int> rejectDuringCopy = delegate(int index)
                {
                    if (index == 0)
                    {
                        frame.ChannelIds = new[] { "CH1", "wrong" };
                        device.Emit(frame);
                    }
                };
                snapshotCore.Invoke(window, new object[] { session, device, rejectDuringCopy });
                bool faultPreserved = session.RejectedFrames > 0
                    && Same(rawBeforeFault, deep[0].ToArray()) && deep[2].Count == 0;
                snapshotStop.Invoke(window, new object[] { session, device });
                bool preexistingFaultPreserved = Same(rawBeforeFault, deep[0].ToArray()) && deep[2].Count == 0;
                SelfTestHost.Check(nonRawPreserved && mixedPreserved && directReconstructed && editPreserved
                        && faultPreserved && preexistingFaultPreserved,
                    "stop snapshot preserves processed histories for non-RAW, mixed and rejected ingress",
                    "nonRaw=" + nonRawPreserved + " mixed=" + mixedPreserved + " raw=" + directReconstructed
                        + " config=" + editPreserved + " fault=" + faultPreserved + " preexisting=" + preexistingFaultPreserved);
            }
        }
        catch (Exception ex) { detail = ex.ToString(); ok = false; }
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
        SelfTestHost.Check(ok, "hidden scope rolling " + mode
            + " feeds conditioned deep, measurement and tap consumers across gap", detail);
    }
}
