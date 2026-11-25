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
    public long RunId, Written, Epoch; public int LastChunkLength; public Action AfterSnapshot;
    public void Clear(long id) { Samples.Clear(); RunId = id; Written = 0; LastChunkLength = 0; Epoch++; }
    public void Feed(double[] samples) { Samples.AddRange(samples); Written += samples.Length; LastChunkLength = samples.Length; }
    public void Boundary() { Epoch++; Samples.Clear(); }
    public int SnapshotLatest(double[] dest) { return Copy(dest, false); }
    public int SnapshotLatestForMeasurement(double[] dest, ScopeTapRunHeader header, out long endWritten,
        out object windowId, out long snapshotVersion, out long measurementEpoch)
    {
        endWritten = Written; windowId = null; snapshotVersion = Written; measurementEpoch = Epoch;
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
// Deterministic metrics isolate population bookkeeping; the actual App
// refresh method is extracted and executes against these synthetic metrics.
internal static class IeeePulseMetrics
{
    public static bool Partial;
    public static int AnalyzeCalls;
    public static double[] ConditionWave(double[] samples, double rate, DspConditionMode mode)
    { return Enf.OcsFFT.Core.Signals.IeeePulseMetrics.ConditionWave(samples, rate, mode); }
    private static IeeePulseReport Report()
    { AnalyzeCalls++; return new IeeePulseReport { MeanFrequencyHz = 100, MeanPeriodSeconds = .01, MeanDuty = .5, Vpp = 1, Rms = 1, NonFiniteSamples = Partial ? 1 : 0 }; }
    public static IeeePulseReport Analyze(double[] a, double f, ThresholdSet t, IeeeReferenceMode m) { return Report(); }
    public static IeeePulseReport Analyze(double[] a, double f, int x, int y, ThresholdSet t, IeeeReferenceMode m) { return Report(); }
    public static IeeeSpectralReport AnalyzeSpectralQuality(double[] a, double f) { return null; }
    public static IeeeSpectralReport AnalyzeSpectralQuality(double[] a, double f, int x, int y) { return null; }
    public static IeeeSineFitReport AnalyzeSineFit(double[] a, double f, int x, int y, double hint) { return null; }
    public static IeeeDualChannelReport AnalyzeDualChannel(double[] a, double[] b, double f, int x, int y, double hint) { return null; }
}
// Count calls without invoking the unrelated real engine. The actual Scope
// still uses the real DeepMeasure and is guarded separately.
internal static class DeepMeasure
{
    public static int Calls;
    public static DeepMeasureResult Analyze(double[] a,double f) { Calls++; return new DeepMeasureResult(); }
    public static DeepMeasureResult AnalyzeWithThresholds(double[] a,double f,ThresholdSet t) { Calls++; return new DeepMeasureResult(); }
}
internal sealed class MeasurementHarness
{
    private const int ChartMaxPoints = 8192;
    private readonly WelfordMetricAccumulator[] _statAccums = new WelfordMetricAccumulator[13];
    private StatisticsContext _statisticsContext;
    private double[] _rawSamples, _samples, _refSamples;
    private double _sampleRateHz = 1000;
    private string _sourceLabel = "";
    public bool _isDefault10_50_90 = true;
    public bool _syncingXAxes;
    private ThresholdSet _thresholds = ThresholdSet.Relative10_50_90();
    public DeepMeasureResult _deep = null;
    private IeeePulseReport _ieee;
    private IeeeSpectralReport _spectral = null;
    private IeeeSineFitReport _sineFit;
    private IeeeDualChannelReport _dualChannel;
    private readonly FakeChart WaveChart = new FakeChart();
    public readonly TextControl StatusText = new TextControl();
    public bool IsLoaded = true;
    // New identity fields mirror the App fields; old code simply leaves them unused.
    public bool _hasStatsTapSnapshot = false;
    public long _lastStatsTapRunId = 0, _lastStatsTapEnd = 0;
    public int _lastStatsTapChannel = -1;
    public const int MeasurementSourceTap = 1, MeasurementSourceFile = 2, MeasurementSourceDemo = 3;
    public int _measurementSource, _measurementTapChannel, _measurementFileChannel = -1;
    public object _measurementFile = null;
    public ScopeTapRunHeader _measurementTapHeader;
    public long _measurementTapEnd, _measurementTapVersion, _measurementTapSubscription, _measurementTapPopulationEpoch;
    public object _measurementTapWindow;
    public DspConditionMode DspMode = DspConditionMode.Raw;
    public IeeeReferenceMode ReferenceMode = IeeeReferenceMode.PeakMinMax;
    public bool PartialMeasurement = false;
    public int GateStart = 0, GateEnd = -1;
    public MeasurementHarness() { for (int i = 0; i < _statAccums.Length; i++) _statAccums[i] = new WelfordMetricAccumulator(); }
    private DspConditionMode SelectedDspMode() { return DspMode; }
    private double[] ResolveReferenceWave() { return null; }
    private bool TryResolveRequestedSamples(double fs, bool interactive, out int want) { want = 64; return true; }
    private void MaybeAutoLog() { }
    private void UpdateCaptureStatsCard() { }
    private void ResolveGateSampleSpan(out int start, out int end)
    { IeeePulseMetrics.Partial = PartialMeasurement; start = GateStart; end = GateEnd < 0 ? _samples.Length - 1 : GateEnd; }
    private IeeeReferenceMode SelectedReferenceMode() { return ReferenceMode; }
    private void UpdateWaveformGuides() { }
    private void UpdateLeftMeasurements(IeeePulseReport a, IeeeSpectralReport b) { }
    private void UpdateRainflow(int start, int end) { }
    private void UpdateHistograms(int start, int end) { }
    private void RefreshLogReadout() { }
    private void UpdateTrend() { if (_sineFit != null || _dualChannel != null) { } }
    // INSERT_METHODS
    public int Count { get { return _statAccums[0].Count; } }
    public int SampleCount { get { return _rawSamples == null ? 0 : _rawSamples.Length; } }
    public double First { get { return _rawSamples[0]; } }
    public void NewDemo()
    {
        _measurementSource = MeasurementSourceDemo;
        _rawSamples = new double[32]; for (int i=0; i<32; i++) _rawSamples[i] = i % 2;
        // CAPTURE_CALL
    }
    public void NewFile(object file, int channel, int count, double rate)
    {
        _measurementSource = MeasurementSourceFile; _measurementFile = file; _measurementFileChannel = channel;
        _sampleRateHz = rate; _rawSamples = ChunkData(count); RenderFullCapture(false, true);
    }
    private static double[] ChunkData(int count)
    { var data = new double[count]; for (int i = 0; i < count; i++) data[i] = i % 2; return data; }
    public void Dsp() { OnDspModeChanged(null, new SelectionChangedEventArgs()); }
    public void Ref() { OnRefChannelChanged(null, new SelectionChangedEventArgs()); }
    public void ChangeThresholds() { _thresholds = ThresholdSet.Relative(20, 50, 80); RefreshMeasurementsOnly(); }
    public void ChangeGate() { GateEnd = 15; RefreshMeasurementsOnly(); }
    public void ChangeReferenceMode() { ReferenceMode = IeeeReferenceMode.Ieee181TopBase; RefreshMeasurementsOnly(); }
    public void Reset() { OnResetCaptureStats(null, new RoutedEventArgs()); }
    public bool Snapshot() { return TryCaptureFromScopeTap(0, true, true); }
    public bool SnapshotChannel(int channel) { return TryCaptureFromScopeTap(channel, true, true); }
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
        DeepMeasure.Calls=0; IeeePulseMetrics.AnalyzeCalls=0;
        var noWaste=new MeasurementHarness(); noWaste.NewDemo(); noWaste.Dsp();
        Check("render and DSP refresh use IEEE without unused DeepMeasure",DeepMeasure.Calls==0&&IeeePulseMetrics.AnalyzeCalls>=2&&noWaste.Count==1);
        var partial = new MeasurementHarness(); partial.NewDemo(); partial.PartialMeasurement = true; partial.NewDemo();
        Check("partial gate does not enter complete-window statistics", partial.Count == 1);
        partial.PartialMeasurement = false; partial.NewDemo();
        Check("a later complete gate remains eligible", partial.Count == 2);
        var demo = new MeasurementHarness(); demo.NewDemo(); int once = demo.Count;
        demo.Dsp(); demo.Dsp(); demo.Ref();
        Check("one demo analysis is not recounted by three DSP/reference redraws", once == 1 && demo.Count == 1, "N=" + demo.Count);
        demo.Reset(); Check("Reset clears statistics instead of pushing the old capture", demo.Count == 0, "N=" + demo.Count);
        var one = new MeasurementHarness(); one.NewDemo();
        one.DspMode = DspConditionMode.AcCoupled; one.Dsp();
        one.DspMode = DspConditionMode.ZeroPhaseLpfWide; one.Dsp();
        one.DspMode = DspConditionMode.ZeroPhaseLpfTight; one.Dsp();
        Check("one capture and three different DSP changes leave N=1", one.Count == 1);
        var settings = new MeasurementHarness(); settings.NewDemo(); settings.NewDemo();
        Check("two new captures build a population of two", settings.Count == 2);
        settings.DspMode = DspConditionMode.AcCoupled; settings.Dsp();
        Check("changed conditioning reanalyzes the displayed capture as N=1", settings.Count == 1);
        settings.DspMode = DspConditionMode.ZeroPhaseLpfWide; settings.Dsp();
        settings.DspMode = DspConditionMode.ZeroPhaseLpfTight; settings.Dsp();
        Check("three different DSP selections each start at N=1 rather than N=3", settings.Count == 1);
        settings.NewDemo(); settings.ChangeGate();
        Check("changed gate reanalyzes the displayed capture as N=1", settings.Count == 1);
        settings.NewDemo(); settings.ChangeThresholds();
        Check("changed thresholds reanalyze the displayed capture as N=1", settings.Count == 1);
        settings.NewDemo(); settings.ChangeReferenceMode();
        Check("changed reference reanalyzes the displayed capture as N=1", settings.Count == 1);
        settings.Dsp(); settings.Ref();
        Check("unchanged settings and reference redraw preserve the population", settings.Count == 1);
        settings.Reset(); settings.DspMode = DspConditionMode.Raw; settings.Dsp();
        Check("settings after explicit Reset do not repopulate the old capture", settings.Count == 0);
        settings.NewDemo(); Check("new capture after Reset starts at N=1", settings.Count == 1);
        var invalidRefresh = new MeasurementHarness(); invalidRefresh.NewDemo();
        invalidRefresh.PartialMeasurement = true; invalidRefresh.ChangeGate();
        Check("incomplete reanalysis resets but cannot seed a complete-window population", invalidRefresh.Count == 0);
        invalidRefresh.PartialMeasurement = false; invalidRefresh.NewDemo();
        Check("complete capture after incomplete reanalysis starts at N=1", invalidRefresh.Count == 1);
        var files = new MeasurementHarness(); files.GateEnd = 15; object f1 = new object(), f2 = new object();
        files.NewFile(f1, 0, 32, 1000); files.NewFile(f1, 0, 32, 1000);
        Check("same file identity and analysis contract may share a population", files.Count == 2);
        files.NewFile(f2, 0, 32, 1000);
        Check("a different file identity starts a new population", files.Count == 1);
        files.NewFile(f2, 1, 32, 1000);
        Check("a different primary file channel starts a new population", files.Count == 1);
        files.NewFile(f2, 1, 48, 1000);
        Check("a different sample count starts a new population", files.Count == 1);
        files.NewFile(f2, 1, 48, 2000);
        Check("a different sample rate starts a new population", files.Count == 1);
        files.NewDemo();
        Check("switching between file and demo starts a new population", files.Count == 1);
        var live = new MeasurementHarness(); Start(4, "rolling"); var tap = ScopeTapHub.Channels[0]; tap.Feed(Chunk(2, 64));
        bool c1 = live.Snapshot(); int before = live.Count; bool c2 = live.Snapshot();
        Check("unchanged tap snapshot is not counted twice", c1 && c2 && before == 1 && live.Count == 1, "N=" + live.Count);
        tap.Feed(Chunk(3, 32)); bool c3 = live.Snapshot();
        Check("new tap data adds one analysis window", c3 && live.Count == 2, "N=" + live.Count);
        live.Reset(); live.Snapshot();
        Check("reset then same tap snapshot remains empty", live.Count == 0, "N=" + live.Count);
        tap.Feed(Chunk(4, 16)); live.Snapshot(); Check("new data after reset starts at N=1", live.Count == 1, "N=" + live.Count);
        tap.Boundary(); tap.Feed(Chunk(5, 64)); live.Snapshot();
        Check("primary observed gap/frontend epoch starts a new population", live.Count == 1, "N=" + live.Count);
        tap.Feed(Chunk(6, 16)); live.Snapshot(); ScopeTapHub.Channels[1].Boundary(); live.Snapshot();
        Check("an unrelated channel boundary does not reset the primary population", live.Count == 2, "N=" + live.Count);
        ScopeTapHub.MsoSubscriptionEpoch++; tap.Feed(Chunk(6, 16)); live.Snapshot();
        Check("a new subscriber epoch starts a new population", live.Count == 1, "N=" + live.Count);
        ScopeTapHub.Channels[1].Clear(4); ScopeTapHub.Channels[1].Feed(Chunk(8, 64)); live.SnapshotChannel(1);
        Check("a different live primary channel starts a new population", live.Count == 1, "N=" + live.Count);
        Start(8, "rolling"); tap.Feed(Chunk(7, 64)); live.Snapshot();
        Check("a new run does not combine with the previous population", live.Count == 1, "N=" + live.Count);
        var triggered = new MeasurementHarness(); Start(5, "triggered"); tap.Feed(Chunk(10, 32)); tap.Feed(Chunk(20, 32));
        bool tc = triggered.Snapshot();
        Check("triggered snapshot never sews two separate trigger windows", tc && triggered.SampleCount == 32 && triggered.First == 20,
            "samples=" + triggered.SampleCount + " first=" + triggered.First);
        var stale = new MeasurementHarness(); Start(6, "rolling"); tap.Feed(Chunk(30, 32));
        tap.AfterSnapshot = delegate { ScopeTapHub.Current = new ScopeTapRunHeader { RunId = 7, SampleRateHz = 2000, Mode = "rolling" }; };
        bool captured = stale.Snapshot();
        Check("header change during copy is not published as a new measurement", !captured && stale.Count == 0 && stale.SampleCount == 0,
            "captured=" + captured + " N=" + stale.Count);
        var staleSubscription = new MeasurementHarness(); Start(9, "rolling"); tap.Feed(Chunk(40, 32));
        tap.AfterSnapshot = delegate { ScopeTapHub.MsoSubscriptionEpoch++; };
        Check("subscription change during copy is not published", !staleSubscription.Snapshot()
            && staleSubscription.Count == 0 && staleSubscription.SampleCount == 0);
        Console.WriteLine("MEASUREMENT STATS: " + pass + " passed / " + fail + " failed (fake hub/UI; no WPF or board)");
        return fail == 0 ? 0 : 1;
    }
}
