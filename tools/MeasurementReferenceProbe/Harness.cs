// Real ScopeTapHub + extracted Measurement ResolveReferenceWave; synthetic
// feeds/controls only. Equality of hub stamps is not a physical timebase.
using System;
using System.Globalization;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Units;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.Transport { public sealed class EnfDevice { } }
internal sealed class FakeCombo { public int SelectedIndex; }
internal sealed class FakeText { public string Text = ""; }
internal sealed class ReferenceHarness : IDisposable
{
    public const int MeasurementSourceNone = 0, MeasurementSourceTap = 1, MeasurementSourceFile = 2, MeasurementSourceDemo = 3;
    public int _measurementSource;
    public ScopeTapRunHeader _measurementTapHeader;
    public long _measurementTapEnd, _measurementTapVersion, _measurementTapSubscription, _measurementTapPopulationEpoch;
    public object _measurementTapWindow;
    public int _measurementTapChannel = -1;
    public UnifiedCapture _measurementFile, _loadedUnified;
    public int _measurementFileChannel = -1;
    public ScopeTapHub.Tap _tap = ScopeTapHub.Subscribe();
    public double[] _samples, _rawSamples, LastReference;
    public double _sampleRateHz = 1000;
    public string _sourceLabel = "";
    public bool _hasStatsTapSnapshot;
    public long _lastStatsTapRunId, _lastStatsTapEnd;
    public int _lastStatsTapChannel = -1;
    public FakeText StatusText = new FakeText();
    public FakeCombo RefChannelCombo = new FakeCombo(), EnfcapChannelCombo = new FakeCombo();
    private DspConditionMode SelectedDspMode() { return DspConditionMode.Raw; }
    private bool TryResolveRequestedSamples(double fs, bool interactive, out int want) { want = 64; return true; }
    private void RenderFullCapture(bool fitWaveform, bool countAsCapture = false)
    { _samples = _rawSamples; LastReference = ResolveReferenceWave(); }
    private void MaybeAutoLog() { }
    // INSERT_PRODUCT_METHOD
    public double[] Resolve() { return ResolveReferenceWave(); }
    public bool CapturePrimary(int ch) { return TryCaptureFromScopeTap(ch, true, true); }
    public void SetDemo() { _samples = new double[32]; _sampleRateHz = 1000; _measurementSource = MeasurementSourceDemo; }
    public void SetFile(UnifiedCapture file)
    {
        _loadedUnified = file; _measurementFile = file; _measurementFileChannel = 0; _measurementSource = MeasurementSourceFile;
        _samples = (double[])file.Analog[0].Samples.Clone(); _sampleRateHz = file.Analog[0].SampleRateHz;
    }
    public void Dispose() { _tap.Dispose(); }
}
internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok) { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private static ScopeTapProducer Start(string mode)
    { ScopeTapProducer p; ScopeTapHub.RunStarted(2, 1000, mode, 16, AcquisitionProvenance.Default, out p); return p; }
    private static double[] Values(int start, int n)
    { var a = new double[n]; for (int i = 0; i < n; i++) a[i] = start + i; return a; }
    private static void Pair(ScopeTapProducer p, double[] a, double[] b)
    { ScopeTapHub.TryFeedChunk(p, 0, a, null); ScopeTapHub.TryFeedChunk(p, 1, b, null); }
    private static UnifiedCapture FileCapture(int aLength, int bLength, double aRate, double bRate)
    {
        var u = new UnifiedCapture(); u.Analog.Add(new AnalogChannel { Samples = Values(0,aLength), SampleRateHz = aRate });
        u.Analog.Add(new AnalogChannel { Samples = Values(100,bLength), SampleRateHz = bRate }); return u;
    }
    public static int Main()
    {
        using (var h = new ReferenceHarness())
        {
            h.RefChannelCombo.SelectedIndex = 2;
            var p = Start("rolling"); Pair(p,Values(0,32),Values(100,32));
            bool seedTap = h.CapturePrimary(0); h.SetDemo();
            Check("demo primary cannot pair with unrelated live reference", seedTap && h.Resolve() == null);
            Check("same logical rolling window is available during the actual primary render", h.CapturePrimary(0)
                && h.LastReference != null && h.LastReference[0] == 100 && h.Resolve() != null && h.Resolve()[0] == 100);
            ScopeTapHub.TryFeedChunk(p,1,Values(132,8),null);
            Check("different rolling end positions refuse dual reference", h.Resolve() == null);
            p = Start("rolling"); Pair(p,Values(0,32),Values(100,32)); h.CapturePrimary(0);
            ScopeTapHub.TryFeedChunk(p,0,Values(32,8),null);
            Check("primary channel changed after its copy refuses dual reference", h.Resolve() == null);
            p = Start("triggered"); object a = new object(), b = new object();
            ScopeTapHub.TryFeedTriggeredWindow(true,p,a,0,Values(0,32),null);
            ScopeTapHub.TryFeedTriggeredWindow(true,p,b,1,Values(100,32),null); h.CapturePrimary(0);
            Check("different triggered window keys refuse dual reference", h.Resolve() == null);
            p = Start("triggered"); a = new object();
            ScopeTapHub.TryFeedTriggeredWindow(true,p,a,0,Values(0,32),null);
            ScopeTapHub.TryFeedTriggeredWindow(true,p,a,1,Values(100,32),null); h.CapturePrimary(0);
            Check("same triggered logical window can be compared", h.Resolve() != null && h.Resolve()[0] == 100);
            p = Start("rolling"); Pair(p,Values(0,32),Values(100,32)); h.CapturePrimary(0);
            ScopeTapHub.TrySetStreamRate(p,2000);
            Check("changed run header refuses old primary/reference pair", h.Resolve() == null);
            var f = FileCapture(32,32,1000,1000); h.SetFile(f); h.RefChannelCombo.SelectedIndex = 5;
            Check("same file channels with matching rates and lengths are available", h.Resolve() != null && h.Resolve()[0] == 100);
            h.SetDemo(); h._loadedUnified = f;
            Check("demo primary cannot pair with a previously loaded file", h.Resolve() == null);
            h.SetFile(FileCapture(32,32,1000,2000)); Check("file reference with different rate is refused", h.Resolve() == null);
            h.SetFile(FileCapture(32,24,1000,1000)); Check("file reference with different length is refused", h.Resolve() == null);
            h.SetDemo(); h.RefChannelCombo.SelectedIndex = 6;
            Check("explicit synthetic reference remains available", h.Resolve() != null && h.Resolve().Length == 32);
            h._samples = new double[128];
            for (int i = 0; i < h._samples.Length; i++) h._samples[i] = Math.Sin(2 * Math.PI * i / 32.0);
            double[] delayed = h.Resolve();
            Check("synthetic minus-45-degree reference delays rather than advances a coherent sine",
                delayed != null && Math.Abs(delayed[0] + 0.5) < 1e-10 && Math.Abs(delayed[4]) < 1e-10);
        }
        Console.WriteLine("MEASUREMENT REFERENCE: " + pass + " passed / " + fail + " failed (synthetic; no device/WPF)");
        return fail == 0 ? 0 : 1;
    }
}
