// Exact App methods and actual Welford accumulator are extracted by the runner.
// The hub, chart, UI and metrics update are deliberately synthetic stand-ins.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
internal sealed class SelectionChangedEventArgs : EventArgs { }
internal sealed class RoutedEventArgs : EventArgs { }
internal sealed class TextControl { public string Text = ""; }
internal sealed class FakeChart
{
    public void SetLineData(int lane, double[] data, double fs, int cap) { }
    public void SetLineVisible(int lane, bool visible) { }
    public void ClearLine(int lane) { }
    public void ZoomExtents() { }
}
internal sealed class ScopeTapRunHeader
{
    public long RunId; public double SampleRateHz; public string Mode;
}
internal sealed class FakeTap
{
    public readonly List<double> Samples = new List<double>();
    public long RunId, Written; public int LastChunkLength; public Action AfterSnapshot;
    public void Clear(long id) { Samples.Clear(); RunId = id; Written = 0; LastChunkLength = 0; }
    public void Feed(double[] samples) { Samples.AddRange(samples); Written += samples.Length; LastChunkLength = samples.Length; }
    public int SnapshotLatest(double[] dest) { return Copy(dest, false); }
    public int SnapshotLatestForMeasurement(double[] dest, ScopeTapRunHeader header, out long endWritten,
        out object windowId, out long snapshotVersion)
    {
        endWritten = Written; windowId = null; snapshotVersion = Written;
        if (header == null || RunId != header.RunId) return 0;
        return Copy(dest, string.Equals(header.Mode, "triggered", StringComparison.Ordinal));
    }
    private int Copy(double[] dest, bool triggered)
    {
        int n = Math.Min(dest.Length, triggered ? LastChunkLength : Samples.Count);
        Samples.CopyTo(Samples.Count - n, dest, 0, n);
        var action = AfterSnapshot; AfterSnapshot = null; if (action != null) action();
        return n;
    }
}
internal static class ScopeTapHub
{
    public static ScopeTapRunHeader Current;
    public static long MsoSubscriptionEpoch = 0;
    public static FakeTap[] Channels = { new FakeTap(), new FakeTap(), new FakeTap(), new FakeTap() };
}
internal static class EngineeringFormat
{
    public static string Format(double x, string unit) { return x.ToString(CultureInfo.InvariantCulture) + " " + unit; }
}
internal sealed class MeasurementHarness
{
    private const int ChartMaxPoints = 8192;
    private readonly WelfordMetricAccumulator[] _statAccums = new WelfordMetricAccumulator[13];
    private double[] _rawSamples, _samples, _refSamples;
    private double _sampleRateHz = 1000;
    private string _sourceLabel = "";
    private bool _isDefault10_50_90 = true;
    public bool _syncingXAxes;
    private ThresholdSet _thresholds = ThresholdSet.Relative10_50_90();
    private DeepMeasureResult _deep;
    private IeeePulseReport _ieee;
    private IeeeSpectralReport _spectral = null;
    private readonly FakeChart WaveChart = new FakeChart();
    public readonly TextControl StatusText = new TextControl();
    public bool IsLoaded = true;
    // New identity fields mirror the App fields; old code simply leaves them unused.
    public bool _hasStatsTapSnapshot = false;
    public long _lastStatsTapRunId = 0, _lastStatsTapEnd = 0;
    public int _lastStatsTapChannel = -1;
    public const int MeasurementSourceTap = 1;
    public int _measurementSource, _measurementTapChannel;
    public ScopeTapRunHeader _measurementTapHeader;
    public long _measurementTapEnd, _measurementTapVersion, _measurementTapSubscription;
    public object _measurementTapWindow;
    public MeasurementHarness() { for (int i = 0; i < _statAccums.Length; i++) _statAccums[i] = new WelfordMetricAccumulator(); }
    private DspConditionMode SelectedDspMode() { return DspConditionMode.Raw; }
    private double[] ResolveReferenceWave() { return null; }
    private bool TryResolveRequestedSamples(double fs, bool interactive, out int want) { want = 64; return true; }
    private void MaybeAutoLog() { }
    private void UpdateCaptureStatsCard() { }
    private void RefreshMeasurementsOnly()
    {
        // Stable fake measurement isolates duplicate accounting from DSP quality.
        _ieee = new IeeePulseReport { MeanFrequencyHz = 100, MeanPeriodSeconds = .01, MeanDuty = .5, Vpp = 1, Rms = 1 };
    }
    // INSERT_METHODS
    public int Count { get { return _statAccums[0].Count; } }
    public int SampleCount { get { return _rawSamples == null ? 0 : _rawSamples.Length; } }
    public double First { get { return _rawSamples[0]; } }
    public void NewDemo()
    {
        _rawSamples = new double[32]; for (int i=0; i<32; i++) _rawSamples[i] = i % 2;
        // CAPTURE_CALL
    }
    public void Dsp() { OnDspModeChanged(null, new SelectionChangedEventArgs()); }
    public void Ref() { OnRefChannelChanged(null, new SelectionChangedEventArgs()); }
    public void Reset() { OnResetCaptureStats(null, new RoutedEventArgs()); }
    public bool Snapshot() { return TryCaptureFromScopeTap(0, true, true); }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static double[] Chunk(double first, int n)
    { var a = new double[n]; for (int i = 0; i < n; i++) a[i] = first + i % 2; return a; }
    private static void Start(long run, string mode)
    {
        ScopeTapHub.Channels[0].Clear(run);
        ScopeTapHub.Current = new ScopeTapRunHeader { RunId = run, SampleRateHz = 1000, Mode = mode };
    }
    public static int Main()
    {
        var demo = new MeasurementHarness(); demo.NewDemo(); int once = demo.Count;
        demo.Dsp(); demo.Dsp(); demo.Ref();
        Check("one demo analysis is not recounted by three DSP/reference redraws", once == 1 && demo.Count == 1, "N=" + demo.Count);
        demo.Reset(); Check("Reset clears statistics instead of pushing the old capture", demo.Count == 0, "N=" + demo.Count);
        var live = new MeasurementHarness(); Start(4, "rolling"); var tap = ScopeTapHub.Channels[0]; tap.Feed(Chunk(2, 32));
        bool c1 = live.Snapshot(); int before = live.Count; bool c2 = live.Snapshot();
        Check("unchanged tap snapshot is not counted twice", c1 && c2 && before == 1 && live.Count == 1, "N=" + live.Count);
        tap.Feed(Chunk(3, 32)); bool c3 = live.Snapshot();
        Check("new tap data adds one analysis window", c3 && live.Count == 2, "N=" + live.Count);
        live.Reset(); live.Snapshot();
        Check("reset then same tap snapshot remains empty", live.Count == 0, "N=" + live.Count);
        tap.Feed(Chunk(4, 16)); live.Snapshot(); Check("new data after reset starts at N=1", live.Count == 1, "N=" + live.Count);
        var triggered = new MeasurementHarness(); Start(5, "triggered"); tap.Feed(Chunk(10, 32)); tap.Feed(Chunk(20, 32));
        bool tc = triggered.Snapshot();
        Check("triggered snapshot never sews two separate trigger windows", tc && triggered.SampleCount == 32 && triggered.First == 20,
            "samples=" + triggered.SampleCount + " first=" + triggered.First);
        var stale = new MeasurementHarness(); Start(6, "rolling"); tap.Feed(Chunk(30, 32));
        tap.AfterSnapshot = delegate { ScopeTapHub.Current = new ScopeTapRunHeader { RunId = 7, SampleRateHz = 2000, Mode = "rolling" }; };
        bool captured = stale.Snapshot();
        Check("header change during copy is not published as a new measurement", !captured && stale.Count == 0 && stale.SampleCount == 0,
            "captured=" + captured + " N=" + stale.Count);
        Console.WriteLine("MEASUREMENT STATS: " + pass + " passed / " + fail + " failed (fake hub/UI; no WPF or board)");
        return fail == 0 ? 0 : 1;
    }
}
