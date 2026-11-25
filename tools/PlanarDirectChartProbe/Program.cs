using System;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Signals;

// These fields are stand-ins for WPF chart state; the two tested methods are
// extracted verbatim from NativeScopeChart.cs by run.py. Not a WPF renderer.
internal sealed class ChartHarness
{
    public const int LineCount = 7;
    private enum LineKind { None, RollingEnvelope }
    private sealed class LineRenderState
    {
        public LineKind Kind;
        public double[] BucketX, BucketMin, BucketMax;
        public bool[] BucketHas, BucketGap;
        public int BucketCount;
        public double BucketLeftX, BucketRightX;
        public bool BucketDirectPlanar;
        public double[] StaticY;
        public object StaticOverview;
    }
    private readonly LineRenderState[] _renderLines = new LineRenderState[LineCount];
    private readonly double[] _lastDrawnLatestX = new double[LineCount], _lastDrawnSpanSec = new double[LineCount], _lastDrawnCoverage = new double[LineCount];
    private readonly int[] _lineSincFactor = new int[LineCount];
    private readonly SharedTimeAxisSnapshot[] _passAxisSnapshots = new SharedTimeAxisSnapshot[LineCount];
    private readonly long[] _passGridTotal = new long[LineCount], _passGridFirst = new long[LineCount];
    private readonly int[] _passEpochCount = new int[LineCount];
    private readonly double[] _passLineSkewSeconds = new double[LineCount], _passSharedRight = new double[LineCount];
    private bool _passActive; private int _passSharedMask; private int _appendCount;
    private double _passMinAnchor = double.PositiveInfinity, _passMaxAnchor = double.NegativeInfinity;
    private int _invalidateCount;
    public ChartHarness() { for (int i = 0; i < LineCount; i++) _renderLines[i] = new LineRenderState(); }
    private void InvalidateTraces() { _invalidateCount++; }
    public void SetPass(SharedTimeAxisSnapshot axis, long end, double last, int mask)
    {
        _passActive = true; _passSharedMask = mask;
        for (int i = 0; i < LineCount; i++) { _passAxisSnapshots[i] = axis; _passGridTotal[i] = end; _passSharedRight[i] = last; _passEpochCount[i] = 1; }
    }
    public void SetEnd(int line, long end) { _passGridTotal[line] = end; }
    public void SetEpochs(int line, int count) { _passEpochCount[line] = count; }
    public void SetFirst(int line, long first) { _passGridFirst[line] = first; }
    public void SetAxis(int line, SharedTimeAxisSnapshot axis) { _passAxisSnapshots[line] = axis; }
    public bool Has(int line, int i) { return _renderLines[line].BucketHas[i]; }
    public bool Gap(int line, int i) { return _renderLines[line].BucketGap[i]; }
    public double Value(int line, int i) { return _renderLines[line].BucketMin[i]; }
    public double Maximum(int line, int i) { return _renderLines[line].BucketMax[i]; }
    public bool Direct(int line) { return _renderLines[line].BucketDirectPlanar; }
    public int Count(int line) { return _renderLines[line].BucketCount; }
    public int Invalidations { get { return _invalidateCount; } }

    // INSERT_PRODUCTION_METHODS
}

internal static class Program
{
    private static int Main()
    {
        var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
        Append(store, 0, 10); Append(store, 12, 20);
        var builder = new PlanarDisplayFrameBuilder(store, 8, 4);
        var snap = store.CaptureSnapshot();
        var chart = new ChartHarness();
        double[] scales = { 0.5, 2.0 }, positions = { 1.0, -2.0 };
        chart.SetPass(snap.TimeAxis, 32, snap.TimeAxis.SecondsAt(31), 3);
        long end; double last, previous;
        bool ok = chart.TryGetDirectPlanarPass(3, out end, out last, out previous) && end == 32
            && last == snap.TimeAxis.SecondsAt(31) && previous == snap.TimeAxis.SecondsAt(30);
        chart.SetEnd(1, 31);
        ok = ok && chart.TryGetDirectPlanarPass(3, out end, out last, out previous) && end == 32;
        chart.SetEnd(1, 32);
        chart.SetEpochs(1, 2); ok = ok && !chart.TryGetDirectPlanarPass(3, out end, out last, out previous);
        chart.SetEpochs(1, 1);
        var otherAxis = new SharedTimeAxis(); otherAxis.Seed(0, .001);
        chart.SetAxis(1, otherAxis.GetSnapshot());
        ok = ok && !chart.TryGetDirectPlanarPass(3, out end, out last, out previous);
        chart.SetAxis(1, snap.TimeAxis);
        ok = ok && builder.TryBuild(.008, .014) && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points;
        ok = ok && !chart.TryApplyDirectPlanarFrame(builder, new int[] { 0, 0 }, scales, positions, 3, .008, .014)
            && chart.Invalidations == 0;
        ok = ok && chart.TryApplyDirectPlanarFrame(builder, new int[] { 1, 0 }, scales, positions, 3, .008, .014)
            && chart.Count(0) == 6 && chart.Count(1) == 6 && chart.Direct(0) && chart.Direct(1)
            && chart.Value(1, 0) == 14 && chart.Value(0, 0) == 505
            && !chart.Has(0, 2) && !chart.Has(1, 3) && chart.Gap(0, 2);
        // The chart owns a copy, not the builder's scratch arrays.
        ok = ok && builder.TryBuild(0, .032) && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope
            && chart.Value(1, 0) == 14 && chart.Count(1) == 6;
        chart.SetEnd(1, 30); chart.SetFirst(1, 4);
        ok = ok && chart.TryApplyDirectPlanarFrame(builder, new int[] { 1, 0 }, scales, positions, 3, 0, .032)
            && chart.Count(0) == 4 && chart.Has(0, 0) && !chart.Has(0, 1) && chart.Gap(0, 1)
            && !chart.Has(1, 0) && !chart.Has(1, 3) && chart.Has(1, 2)
            && chart.Value(0, 0) == 501 && chart.Maximum(0, 0) == 504.5
            && chart.Direct(0) && chart.Invalidations == 2;
        ok = ok && builder.TryBuild(.026, .032) && chart.TryApplyDirectPlanarFrame(builder, new int[] { 1, 0 }, scales, positions, 3, .026, .032)
            && chart.Has(1, 3) && !chart.Has(1, 4) && chart.Has(0, 5);
        double before = chart.Value(0, 0); int invalidations = chart.Invalidations;
        scales[0] = 0;
        ok = ok && !chart.TryApplyDirectPlanarFrame(builder, new int[] { 1, 0 }, scales, positions, 3, .026, .032)
            && chart.Value(0, 0) == before && chart.Invalidations == invalidations;
        scales[0] = double.Epsilon;
        ok = ok && !chart.TryApplyDirectPlanarFrame(builder, new int[] { 1, 0 }, scales, positions, 3, .026, .032)
            && chart.Value(0, 0) == before && chart.Invalidations == invalidations;
        Console.WriteLine((ok ? "PASS" : "FAIL") + ": extracted chart handoff, channel mapping, gap handling, copy ownership, frozen grid; fake WPF state only");
        bool gate = GateTests.Run();
        bool xy = XyTests.Run();
        bool baseline = GateTests.RunConcurrent(0);
        bool concurrent = GateTests.RunConcurrent(1);
        bool concurrentXy = GateTests.RunConcurrent(2);
        return ok && gate && xy && baseline && concurrent && concurrentXy ? 0 : 1;
    }
    private static void Append(PlanarAcquisitionStore store, int start, int count)
    {
        var a = new short[count]; var b = new short[count];
        for (int i = 0; i < count; i++) { a[i] = (short)(start + i); b[i] = (short)(1000 + start + i); }
        store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = count, SampleRateHz = 1000,
            Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { a, b } });
    }
}
