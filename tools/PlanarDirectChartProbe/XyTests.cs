using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

// Mirrors are stand-ins; the window method is extracted verbatim from the
// native chart, while the Scope direct XY method is extracted into GateTests.
internal sealed class XyChartHarness
{
    public const int LineCount = 7;
    private struct MirrorEpoch { public long Start; }
    private readonly object[] _mirrorGates = new object[LineCount];
    private readonly double[][] _mirrorY = new double[LineCount][];
    private readonly long[] _mirrorStart = new long[LineCount], _gridTotal = new long[LineCount], _gridFifoCap = new long[LineCount];
    private readonly double[] _gridDx = new double[LineCount], _lineSkewSeconds = new double[LineCount];
    private readonly bool[] _gridUniform = new bool[LineCount], _gridLinear = new bool[LineCount];
    private readonly List<MirrorEpoch>[] _mirrorEpochs = new List<MirrorEpoch>[LineCount];
    private readonly SharedTimeAxis[] _lineTimeAxes = new SharedTimeAxis[LineCount];
    public XyChartHarness()
    {
        for (int i = 0; i < LineCount; i++)
        { _mirrorGates[i] = new object(); _mirrorEpochs[i] = new List<MirrorEpoch>(); }
    }
    public void SetPair(SharedTimeAxis axis, long xStart, long xEnd, long yStart, long yEnd, double dx)
    {
        for (int i = 0; i < 2; i++)
        {
            _lineTimeAxes[i] = axis; _gridDx[i] = dx; _gridUniform[i] = true;
            _gridLinear[i] = false; _lineSkewSeconds[i] = 0; _mirrorY[i] = new double[64]; _gridFifoCap[i] = 0;
            _mirrorEpochs[i].Clear(); _mirrorEpochs[i].Add(new MirrorEpoch { Start = i == 0 ? xStart : yStart });
        }
        _mirrorStart[0] = xStart; _mirrorStart[1] = yStart;
        _gridTotal[0] = xEnd; _gridTotal[1] = yEnd;
    }
    public void AddEpoch(int line, long start) { _mirrorEpochs[line].Add(new MirrorEpoch { Start = start }); }
    public void SetAxis(int line, SharedTimeAxis axis) { _lineTimeAxes[line] = axis; }
    public void SetSkew(int line, double skew) { _lineSkewSeconds[line] = skew; }
    private bool TryGetMirrorFractionalIndexLocked(int line, double t, SharedTimeAxisSnapshot axis, double skew, out double pos)
    { return axis.TryGetFractionalIndex(t - skew, out pos); }
    private static bool IsFiniteIndex(double value) { return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value < long.MaxValue; }
    private bool TryGetSampleLocked(int line, long index, out double value)
    { value = 0; return _mirrorY[line] != null && index >= _mirrorStart[line] && index < _gridTotal[line]; }
    // INSERT_XY_CHART_METHOD
}

internal static class XyTests
{
    public static bool Run()
    {
        var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null,
            new string[] { "CH1", "CH2" });
        short[] a = new short[32], b = new short[32];
        for (int i = 0; i < 32; i++) { a[i] = (short)i; b[i] = (short)(1000 + i); }
        session.Store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 32, SampleRateHz = 1000,
            Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { a, b } });
        var gate = new ScopeGateHarness { _runPlanarShadow = session, _runDevice = device,
            _planarDirectLines = new int[] { 0, 1 }, _planarDirectSettings = new long[2] };
        var tap0 = new DeviceStreamSource(device, "CH1", 1000, 64, session);
        var tap1 = new DeviceStreamSource(device, "CH2", 1000, 64, session);
        gate._sources = new ISampleSource[] { tap0, tap1 };
        bool ok = gate._chanCfg[0].TryCapturePassthroughSettings(out gate._planarDirectSettings[0])
            && gate._chanCfg[1].TryCapturePassthroughSettings(out gate._planarDirectSettings[1]);
        gate.ScopeChart.Xy.SetPair(session.Store.TimeAxis, 0, 32, 0, 28, .001);
        double[] xs, ys;
        ok = ok && !gate.IntegrityAnomaly();
        gate._planarDirectActive = true; gate._planarDirectLastVisibleMask = 3; gate._running = true;
        double cursor;
        ok = ok && gate.DirectCursor(0, .0125, out cursor) && cursor == 23
            && gate.DirectCursor(1, .0125, out cursor) && cursor == 507.25
            && gate.DirectCursor(0, .031, out cursor) && cursor == 60
            && !gate.DirectCursor(1, .028, out cursor) && !gate.DirectCursor(0, .050, out cursor);
        if (!ok) Console.WriteLine("cursor basic check failed");
        var random = new Random(2915); int cursorDirect = 0, cursorFallback = 0;
        for (int n = 0; n < 1000 && ok; n++)
        {
            int channel = n & 1, g = random.Next(0, channel == 0 ? 30 : 26);
            double fraction = random.Next(0, 4) / 4.0, t = (g + fraction) / 1000.0;
            double physical = g + fraction + (channel == 0 ? 0 : 1000);
            double expected = (physical - gate._planarDirectPosition[channel]) / gate._planarDirectVdiv[channel];
            bool have = gate.DirectCursor(channel, t, out cursor);
            if (have) { cursorDirect++; ok = Math.Abs(cursor - expected) < 1e-9; }
            else { cursorFallback++; ok = gate.LiveCursor(channel, t, out cursor) && cursor == 456; }
            if (!ok) Console.WriteLine("cursor random failed n={0} ch={1} g={2} fraction={3} time={4:R} have={5} got={6:R} expected={7:R}", n, channel, g, fraction, t, have, cursor, expected);
        }
        ok = ok && cursorDirect > 900;
        gate._planarDirectLastVisibleMask = 2;
        ok = ok && !gate.DirectCursor(0, .0125, out cursor);
        gate._planarDirectLastVisibleMask = 3;
        Console.WriteLine("cursor interpolation samples: {0} direct, {1} conservative mirror fallback", cursorDirect, cursorFallback);
        ok = ok && gate.DirectXy(0, 1, 16, 4, out xs, out ys) && xs.Length == 4
            && xs[0] == 22 && xs[3] == 46 && ys[0] == 507 && ys[3] == 513;
        gate.ScopeChart.Xy.AddEpoch(0, 10);
        ok = ok && !gate.DirectCursor(0, .0125, out cursor)
            && gate.LiveCursor(0, .0125, out cursor) && cursor == 456;
        ok = ok && !gate.DirectXy(0, 1, 16, 4, out xs, out ys) && xs == null && ys == null;
        gate.ScopeChart.Xy.SetPair(session.Store.TimeAxis, 0, 32, 0, 28, .001);
        gate.ScopeChart.Xy.SetSkew(1, .001);
        ok = ok && !gate.DirectXy(0, 1, 16, 4, out xs, out ys);
        gate.ScopeChart.Xy.SetSkew(1, 0);
        var foreignAxis = new SharedTimeAxis(); foreignAxis.Seed(0, .001);
        gate.ScopeChart.Xy.SetAxis(1, foreignAxis);
        ok = ok && !gate.DirectXy(0, 1, 16, 4, out xs, out ys);
        gate.ScopeChart.Xy.SetAxis(1, session.Store.TimeAxis);
        gate._vdiv[0] = 1;
        ok = ok && !gate.DirectXy(0, 1, 16, 4, out xs, out ys);
        gate._vdiv[0] = .5;
        gate._planarDirectLines[0] = 1;
        ok = ok && !gate.DirectXy(0, 1, 16, 4, out xs, out ys);
        gate._planarDirectLines[0] = 0;
        gate._chanCfg[0].Configure(10, ChannelCoupling.DC, false, false);
        gate._chanCfg[0].Configure(1, ChannelCoupling.DC, false, false);
        ok = ok && !gate.DirectXy(0, 1, 16, 4, out xs, out ys);
        ok = ok && gate._chanCfg[0].TryCapturePassthroughSettings(out gate._planarDirectSettings[0]);
        gate._activeSampleRate = 2000;
        ok = ok && !gate.DirectXy(0, 1, 16, 4, out xs, out ys);
        gate._activeSampleRate = 1000;
        ok = ok && gate.DirectXy(1, 0, 16, 4, out xs, out ys)
            && xs[0] == 507 && ys[0] == 22;
        session.Store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 32, SampleCount = 1, SampleRateHz = 1000,
            SampleIndexEstimated = true, Format = SampleCodeFormat.Int16,
            Int16Planes = new short[][] { new short[] { 32 }, new short[] { 1032 } } });
        ok = ok && gate.IntegrityAnomaly() && !gate.DirectCursor(0, .0125, out cursor)
            && gate.LiveCursor(0, .0125, out cursor) && cursor == 456 && !gate.DirectXy(0, 1, 16, 4, out xs, out ys);
        tap0.Dispose(); tap1.Dispose(); session.Dispose(); device.Dispose();
        Console.WriteLine((ok ? "PASS" : "FAIL") + ": extracted direct XY/cursor on bounded lagging mirror head, interpolation, vertical mapping, gap/axis/settings/estimated guards; fake UI");
        return ok;
    }
}
