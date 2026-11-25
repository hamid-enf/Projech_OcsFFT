using System;
using System.Diagnostics;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Controls
{
    internal sealed class NativeScopeChart
    {
        public const int LineCount = 7;
        public readonly ChartHarness Inner = new ChartHarness();
        public readonly XyChartHarness Xy = new XyChartHarness();
        public bool TryGetDirectPlanarXyWindow(int x, int y, long window, out long first, out long end, out double last, out double previous)
        { return Xy.TryGetDirectPlanarXyWindow(x, y, window, out first, out end, out last, out previous); }
        public long StreamBackwardChunkDrops() { return 0; }
        public bool TryGetDirectPlanarCursorEndpoints(int line, double time, out long first, out long second, out double t0, out double t1)
        { return Xy.TryGetDirectPlanarCursorEndpoints(line, time, out first, out second, out t0, out t1); }
        public bool TryGetDrawnValueAt(int line, double time, out double value) { value = 456; return true; }
        public bool TryGetDirectPlanarPass(int mask, out long end, out double last, out double previous)
        { return Inner.TryGetDirectPlanarPass(mask, out end, out last, out previous); }
        public bool TryApplyDirectPlanarFrame(PlanarDisplayFrameBuilder frame, int[] lines, double[] vdiv, double[] position, int mask, double left, double right)
        { return Inner.TryApplyDirectPlanarFrame(frame, lines, vdiv, position, mask, left, right); }
    }
}
internal static class Log { public static int Warnings; public static void Warn(string value) { Warnings++; } }
internal sealed class FakeText { public string Text = ""; }
internal sealed class ScopeGateHarness
{
    public PlanarLiveSession _runPlanarShadow;
    public long[] _planarDirectSettings;
    public int[] _planarDirectLines;
    public PlanarDisplayFrameBuilder _planarDirectBuilder;
    public double[] _planarDirectVdiv = { 0.5, 2.0 }, _planarDirectPosition = { 1.0, -2.0 };
    public double[] _vdiv = { 0.5, 2.0 }, _position = { 1.0, -2.0 };
    private double VdivOf(int ch) { return _vdiv[ch]; }
    private double PositionOf(int ch) { return _position[ch]; }
    public bool _running;
    public int DisplayMode = 0;
    public bool _planarDirectRequested = true, _runPlanarLive = true, _triggerMode = false, _planarDirectActive;
    public bool _planarDirectReportedActive, _planarDirectReportedFallback;
    public int _planarDirectLastVisibleMask;
    public IAcquisitionDevice _runDevice;
    public AcquireMode _acquireMode = AcquireMode.Sample;
    public int _decimFactor = 1, _sincFactor = 0, _seriesRewriteCount;
    public WireFamily _runXferFamily = WireFamily.Raw;
    public string _mathFormula;
    public double _activeSampleRate = 1000, _liveViewOffsetSeconds = 0;
    public DeviceStreamSource[] _runDeviceTapsFrozen = new DeviceStreamSource[0];
    public PumpedSampleSource[] _runPumpStagesFrozen = new PumpedSampleSource[0];
    public ScopeChannel[] _chanCfg = { new ScopeChannel(), new ScopeChannel() };
    public ISampleSource[] _sources;
    public bool[] _chanVisible = { true, true };
    public double[] _chanSkew = { 0, 0 }, Pos = { 0, 0 };
    public Enf.OcsFFT.App.Controls.NativeScopeChart ScopeChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
    public FakeText ConfigHint = new FakeText();
    private double XPosSeconds(int channel) { return Pos[channel]; }
    private static string CombineStopAccountingHint(string a, string b) { return a + b; }
    public bool Render(double span) { return TryRenderDirectPlanarWindow(span); }
    public bool DirectCursor(int ch, double time, out double value) { return TryGetDirectPlanarCursorValue(ch, time, out value); }
    public bool LiveCursor(int ch, double time, out double value) { return TryGetLiveCursorValue(ch, time, out value); }
    public bool IntegrityAnomaly() { return HasDeviceIndexIntegrityAnomaly(); }
    public bool DirectXy(int x, int y, long window, int budget, out double[] xs, out double[] ys)
    { return TrySnapshotDirectPlanarXy(x, y, window, budget, out xs, out ys); }
    public void SetState(bool active) { SetPlanarDirectDisplayState(active); }
    public bool NeedsRefresh() { return DirectPlanarStateNeedsRefresh(); }
    // INSERT_GATE_METHODS
}

internal static class GateTests
{
    public static bool Run()
    {
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null,
            new string[] { "CH1", "CH2" });
        var a = new short[32]; var b = new short[32];
        for (int i = 0; i < 32; i++) { a[i] = (short)i; b[i] = (short)(i + 1000); }
        session.Store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 32, SampleRateHz = 1000,
            SampleIndexEstimated = true, Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { a, b } });
        var snap = session.Store.CaptureSnapshot();
        var gate = new ScopeGateHarness(); gate._runPlanarShadow = session; gate._runDevice = device;
        var tap0 = new DeviceStreamSource(device, "CH1", 1000, 64, session);
        var tap1 = new DeviceStreamSource(device, "CH2", 1000, 64, session);
        gate._sources = new ISampleSource[] { tap0, tap1 };
        gate._planarDirectLines = new int[] { 0, 1 };
        gate._planarDirectBuilder = new PlanarDisplayFrameBuilder(session.Store, 8, 4);
        gate._planarDirectSettings = new long[2];
        bool ok = gate._chanCfg[0].TryCapturePassthroughSettings(out gate._planarDirectSettings[0])
            && gate._chanCfg[1].TryCapturePassthroughSettings(out gate._planarDirectSettings[1]);
        gate.ScopeChart.Inner.SetPass(snap.TimeAxis, 32, snap.TimeAxis.SecondsAt(31), 3);
        ok = ok && gate.Render(.008) && gate._planarDirectBuilder.Snapshot.SampleIndexEstimated
            && gate.ScopeChart.Inner.Value(0, 0) == 46 && gate.ScopeChart.Inner.Value(1, 0) == 513;
        ok = ok && gate.Render(.030) && gate._planarDirectBuilder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope;
        gate.SetState(true); ok = ok && gate._planarDirectActive && Log.Warnings == 1;
        gate.Pos[0] = 1; ok = ok && gate.NeedsRefresh() && !gate.Render(.008); gate.Pos[0] = 0;
        ok = ok && !gate.NeedsRefresh();
        gate._chanVisible[1] = false; ok = ok && gate.NeedsRefresh(); gate._chanVisible[1] = true;
        gate._vdiv[0] = 1; ok = ok && gate.NeedsRefresh() && !gate.Render(.008); gate._vdiv[0] = 0.5;
        gate._position[1] = 0; ok = ok && gate.NeedsRefresh() && !gate.Render(.008); gate._position[1] = -2;
        gate._mathFormula = "CH1+CH2"; ok = ok && gate.NeedsRefresh() && !gate.Render(.008); gate._mathFormula = null;
        gate._planarDirectLines[0] = 1; gate._planarDirectLines[1] = 0;
        ok = ok && !gate.Render(.008); gate._planarDirectLines[0] = 0; gate._planarDirectLines[1] = 1;
        var otherStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
        var ownBuilder = gate._planarDirectBuilder;
        gate._planarDirectBuilder = new PlanarDisplayFrameBuilder(otherStore, 8, 4);
        ok = ok && !gate.Render(.008); gate._planarDirectBuilder = ownBuilder;
        var otherDevice = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
        gate._runDevice = otherDevice; ok = ok && gate.NeedsRefresh() && !gate.Render(.008);
        gate._runDevice = device; otherDevice.Dispose();
        gate._acquireMode = AcquireMode.HighRes; ok = ok && !gate.Render(.008); gate._acquireMode = AcquireMode.Sample;
        gate.ScopeChart.Inner.SetEnd(1, 31);
        ok = ok && gate.Render(.008) && !gate.ScopeChart.Inner.Has(1, 7) && gate.ScopeChart.Inner.Has(0, 7);
        gate.ScopeChart.Inner.SetEnd(1, 32);
        ok = ok && !gate.Render(1.0); // window before retained start
        gate._chanCfg[0].Configure(10, ChannelCoupling.DC, false, false);
        gate._chanCfg[0].Configure(1, ChannelCoupling.DC, false, false);
        ok = ok && !gate.Render(.008) && gate._planarDirectSettings == null;
        gate.SetState(false); ok = ok && !gate._planarDirectActive && Log.Warnings == 2;
        gate.SetState(true); gate.SetState(false); ok = ok && Log.Warnings == 2;
        tap0.Dispose(); tap1.Dispose(); session.Dispose(); device.Dispose();
        Console.WriteLine((ok ? "PASS" : "FAIL") + ": extracted Scope gate activation, fallback, uncertain axis, history, channel skew/mode/settings; fake UI only");
        return ok;
    }
    public static bool RunConcurrent(int mode)
    {
        const double rate = 2000000;
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, true);
        device.Open();
        var request = new AcquisitionRequest { SampleRateHz = rate };
        request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
        request.Channels.Add(new ChannelRequest { ChannelId = "CH2" }); device.Configure(request);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 1048576, null,
            new string[] { "CH1", "CH2" }, true);
        var taps = new DeviceStreamSource[] { new DeviceStreamSource(device, "CH1", rate, 262144, session),
            new DeviceStreamSource(device, "CH2", rate, 262144, session) };
        var stages = new PumpedSampleSource[] { new PumpedSampleSource(taps[0], 1048576, rate),
            new PumpedSampleSource(taps[1], 1048576, rate) };
        var pump = new StreamPump("direct chart integration probe");
        pump.Add(stages[0]); pump.Add(stages[1]);
        var gate = new ScopeGateHarness { _runPlanarShadow = session, _runDevice = device,
            _sources = new ISampleSource[] { stages[0], stages[1] }, _activeSampleRate = rate,
            _runDeviceTapsFrozen = taps, _runPumpStagesFrozen = stages,
            _planarDirectLines = new int[] { 0, 1 }, _planarDirectSettings = new long[2],
            _planarDirectBuilder = new PlanarDisplayFrameBuilder(session.Store, 2048, 2048) };
        bool ok = gate._chanCfg[0].TryCapturePassthroughSettings(out gate._planarDirectSettings[0])
            && gate._chanCfg[1].TryCapturePassthroughSettings(out gate._planarDirectSettings[1]);
        long[] next = { 0, 0 }; double[][] buffers = { new double[4096], new double[4096] };
        long values = 0, mismatches = 0, frames = 0, attempts = 0, chartChecks = 0;
        long renderTicks = 0, maxRenderTicks = 0, cursorTicks = 0, maxCursorTicks = 0;
        long cursorAttempts = 0, cursorReads = 0; double peakDebt = 0;
        pump.Start(); device.Start(); var clock = Stopwatch.StartNew(); double nextDraw = 0;
        while (clock.Elapsed.TotalSeconds < 8)
        {
            for (int ch = 0; ch < 2; ch++)
            {
                for (int n = 0; n < 16; n++)
                {
                    long start; int count = stages[ch].GenerateIntoSegments(buffers[ch], 4096, out start);
                    if (count == 0) break;
                    if (start != next[ch]) mismatches++;
                    for (int i = 0; i < count; i++)
                    {
                        double want = SyntheticCounterDevice.ExpectedCounterInt16(start + i, ch) * (1.65 / 32768.0);
                        if (double.IsNaN(buffers[ch][i]) || Math.Abs(buffers[ch][i] - want) > 1e-12) mismatches++;
                    }
                    next[ch] = start + count; values += count;
                }
            }
            double now = clock.Elapsed.TotalSeconds;
            peakDebt = Math.Max(peakDebt, device.PacedBacklogSamples);
            if (mode == 2 && now >= nextDraw && next[0] > 4 && next[1] > 4)
            {
                nextDraw = now + 1.0 / 30.0; attempts++;
                long xstart = Math.Max(0, next[0] - 1048576), ystart = Math.Max(0, next[1] - 1048576);
                long end = Math.Min(next[0], next[1]);
                long first = Math.Max(Math.Max(xstart, ystart), end - 200000);
                gate.ScopeChart.Xy.SetPair(session.Store.TimeAxis, xstart, next[0], ystart, next[1], 1.0 / rate);
                double[] xs, ys; long t0 = Stopwatch.GetTimestamp();
                bool rendered = gate.DirectXy(0, 1, 200000, 4096, out xs, out ys);
                long duration = Stopwatch.GetTimestamp() - t0;
                renderTicks += duration; maxRenderTicks = Math.Max(maxRenderTicks, duration);
                if (rendered)
                {
                    frames++;
                    long length = end - first; long cap = Math.Min(4096, length);
                    long stride = 1 + (length - 1) / cap;
                    for (int i = 0; i < xs.Length; i += 32)
                    {
                        long g = first + i * stride;
                        double x = (SyntheticCounterDevice.ExpectedCounterInt16(g, 0) * (1.65 / 32768.0) - gate._planarDirectPosition[0]) / gate._planarDirectVdiv[0];
                        double y = (SyntheticCounterDevice.ExpectedCounterInt16(g, 1) * (1.65 / 32768.0) - gate._planarDirectPosition[1]) / gate._planarDirectVdiv[1];
                        if (g >= end || Math.Abs(xs[i] - x) > 1e-12 || Math.Abs(ys[i] - y) > 1e-12) mismatches++;
                        chartChecks += 2;
                    }
                }
            }
            else if (mode == 1 && now >= nextDraw && next[0] > 4 && next[1] > 4)
            {
                nextDraw = now + 1.0 / 30.0; attempts++;
                long end = Math.Max(next[0], next[1]);
                var snap = session.Store.CaptureSnapshot();
                gate.ScopeChart.Inner.SetPass(snap.TimeAxis, end, snap.TimeAxis.SecondsAt(end - 1), 3);
                gate.ScopeChart.Inner.SetEnd(0, next[0]); gate.ScopeChart.Inner.SetEnd(1, next[1]);
                double width = (attempts & 1) == 0 ? .0005 : .1;
                long renderStart = Stopwatch.GetTimestamp();
                bool rendered = gate.Render(width);
                long renderElapsed = Stopwatch.GetTimestamp() - renderStart;
                renderTicks += renderElapsed; maxRenderTicks = Math.Max(maxRenderTicks, renderElapsed);
                if (rendered)
                {
                    frames++;
                    long common = Math.Min(next[0], next[1]);
                    if (common > 512)
                    {
                        gate._running = true; gate._planarDirectActive = true;
                        gate.ScopeChart.Xy.SetPair(session.Store.TimeAxis, Math.Max(0, next[0] - 1048576), next[0],
                            Math.Max(0, next[1] - 1048576), next[1], 1.0 / rate);
                        long g = common - 256;
                        double when = snap.TimeAxis.SecondsAt(g) + .25 / rate;
                        for (int ch = 0; ch < 2; ch++)
                        {
                            double val; cursorAttempts++; long cursorStart = Stopwatch.GetTimestamp();
                            bool got = gate.DirectCursor(ch, when, out val);
                            long cursorElapsed = Stopwatch.GetTimestamp() - cursorStart;
                            cursorTicks += cursorElapsed; maxCursorTicks = Math.Max(maxCursorTicks, cursorElapsed);
                            if (got)
                            {
                                double a = SyntheticCounterDevice.ExpectedCounterInt16(g, ch) * (1.65 / 32768.0);
                                double b = SyntheticCounterDevice.ExpectedCounterInt16(g + 1, ch) * (1.65 / 32768.0);
                                double expected = (a + .25 * (b - a) - gate._planarDirectPosition[ch]) / gate._planarDirectVdiv[ch];
                                if (Math.Abs(expected - val) > 1e-6) mismatches++;
                                cursorReads++;
                            }
                        }
                    }
                    var builder = gate._planarDirectBuilder;
                    if (builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points) for (int i = 0; i < builder.Count; i += 64)
                    {
                        long g = builder.FirstIndex + i;
                        for (int ch = 0; ch < 2; ch++)
                        {
                            bool has = gate.ScopeChart.Inner.Has(ch, i);
                            if (has != (g < next[ch])) { mismatches++; continue; }
                            if (has)
                            {
                                double want = (SyntheticCounterDevice.ExpectedCounterInt16(g, ch) * (1.65 / 32768.0) - gate._planarDirectPosition[ch]) / gate._planarDirectVdiv[ch];
                                if (Math.Abs(gate.ScopeChart.Inner.Value(ch, i) - want) > 1e-12) mismatches++;
                                chartChecks++;
                            }
                        }
                    }
                    else if (builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope)
                    {
                        double right = snap.TimeAxis.SecondsAt(end - 1) + .5 / rate;
                        double left = right - width, step = width / builder.Count;
                        for (int i = 0; i < builder.Count; i += 32)
                        {
                            long first, after;
                            double t0 = left + i * step;
                            if (!builder.Snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(t0, out first)
                                || !builder.Snapshot.TimeAxis.TryGetIndexAtOrAfterSeconds(t0 + step, out after)) { mismatches++; continue; }
                            first = Math.Max(first, builder.FirstIndex); after = Math.Min(after, builder.EndIndexExclusive);
                            if (first >= after) continue;
                            for (int ch = 0; ch < 2; ch++)
                            {
                                if (!gate.ScopeChart.Inner.Has(ch, i)) continue;
                                double want = (SyntheticCounterDevice.ExpectedCounterInt16(first, ch) * (1.65 / 32768.0) - gate._planarDirectPosition[ch]) / gate._planarDirectVdiv[ch];
                                if (after > next[ch] || want < gate.ScopeChart.Inner.Value(ch, i) - 1e-12
                                    || want > gate.ScopeChart.Inner.Maximum(ch, i) + 1e-12) mismatches++;
                                chartChecks++;
                            }
                        }
                    }
                    else mismatches++;
                }
            }
            Thread.Sleep(1);
        }
        double elapsed = clock.Elapsed.TotalSeconds;
        double finalDebt = device.PacedBacklogSamples;
        long produced = session.Store.TotalAppendedSamplesPerChannel;
        device.Stop(); bool stopped = pump.StopAndWait(5000);
        ok = ok && stopped && (mode == 0 || (frames > 0 && chartChecks > 0)) && (mode != 1 || cursorReads > 0) && mismatches == 0
            && session.FaultCount == 0 && session.RejectedFrames == 0 && session.CompatibilityRejectedFrames == 0;
        for (int ch = 0; ch < 2; ch++) ok = ok && taps[ch].OverflowDroppedSamples == 0
            && stages[ch].OverflowDroppedSamples == 0 && stages[ch].LiveWindowDropped == 0 && !stages[ch].PumpFaulted;
        Console.WriteLine("{0}: synthetic 2 MS/s/ch, {1}, {2:F3} s: observed {3:F3} MS/s/ch; peak/final source debt {4:F0}/{5:F0}; {6}/{7} frames, {8} drain values, {9} chart values checked, {10} mismatches",
            ok ? "PASS" : "FAIL", mode == 1 ? "compatibility pump + extracted direct chart" : mode == 2 ? "compatibility pump + extracted direct XY" : "compatibility pump only (no mirror rendering)", elapsed,
            produced / elapsed / 1e6, peakDebt, finalDebt, frames, attempts, values, chartChecks, mismatches);
        if (mode != 0) Console.WriteLine("  gate+snapshot+copy avg {0:F3} ms, max {1:F3} ms (scheduling included); fake mirror anchors, no WPF/device/disk",
            1000.0 * renderTicks / Stopwatch.Frequency / Math.Max(attempts, 1), 1000.0 * maxRenderTicks / Stopwatch.Frequency);
        if (mode == 1) Console.WriteLine("  cursor direct {0}/{1}, avg {2:F3} ms, max {3:F3} ms (scheduling included; no WPF)",
            cursorReads, cursorAttempts, 1000.0 * cursorTicks / Stopwatch.Frequency / Math.Max(cursorAttempts, 1),
            1000.0 * maxCursorTicks / Stopwatch.Frequency);
        session.Dispose(); for (int ch = 0; ch < 2; ch++) { stages[ch].Dispose(); taps[ch].Dispose(); }
        pump.Dispose(); device.Dispose(); return ok;
    }

}
