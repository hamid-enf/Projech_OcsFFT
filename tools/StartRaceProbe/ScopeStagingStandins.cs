// Minimal non-WPF state for the actual extracted Scope staging block.
// No production archive, UI dispatcher, lossless capture or retirement is exercised.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Storage;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

internal sealed class ScopeRawArchive
{
    public string DirectoryPath { get { return "fake"; } }
    public void AbortStart() { }
}
internal sealed class FakeText { public string Text; }
internal sealed class FakeCheck { public bool? IsChecked; }
internal sealed partial class ScopeStagingBlock
{
    // Mirrors the XAML default. Individual recording cases opt in explicitly.
    public FakeCheck DeepRecordEnable = new FakeCheck { IsChecked = false };
    public bool _runDeepRecordRequested;
    public int FixtureTapCapacity = DeviceStreamSource.DefaultCapacity;
    public DeepRecordStream _runDeepRecorder, LastPrepared;
    public Action OnAttachLossless;
    public bool _runRecordStartIncomplete;
    public string TestLocalApplicationData = Path.Combine(Path.GetTempPath(), "scope-staging-" + Guid.NewGuid().ToString("N"));
    public Task _deviceTeardown;
    public Task RegisteredTeardown;
    private void RegisterDeviceTeardown(Task task) { RegisteredTeardown = task; }
    private static string FormatRate(double rate) { return rate.ToString(); }
    private static string FormatBytes(long bytes) { return bytes.ToString(); }
    public void SetTriggered(bool enabled) { forTriggered = enabled; }
    public void SetDecimation(int factor) { _decimFactor = factor; }
    public void AbortRecordForTest(DeepRecordStream rec, DeviceStreamSource[] taps)
    { QueueFailedStartRecorderRetirement(rec, taps); }
    private StreamPump _runPump;
    public bool RetirePumpResult = true, PumpThrows, StopCalled, StopSawIncomplete, PumpAttached;
    private bool TryRetirePump(StreamPump pump, int timeout) { return RetirePumpResult; }
    private void AttachPump() { PumpAttached = true; if (PumpThrows) throw new InvalidOperationException("injected pump failure"); }
    private string StopRunDevice() { StopCalled = true; StopSawIncomplete = _runRecordStartIncomplete; return ""; }
    public bool TryPumpForTest() { return TryAttachRollingPump(); }
    public string HintForTest() { return ConfigHint.Text; }
    public void CloseVerdictForTest(DeepRecordStream rec, bool failed)
    {
        CloseRunRecorder(rec, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false, false,
            true, true, true, failed);
    }
    public void CleanupFixture()
    {
        if (_deviceTeardown != null && !_deviceTeardown.Wait(5000))
            throw new InvalidOperationException("fixture retirement did not finish");
        foreach (var tap in _runDeviceTaps) { tap.SetRecordSink(null); tap.Dispose(); }
        if (_runDeepRecorder != null) { _runDeepRecorder.Close(); _runDeepRecorder = null; }
        DisposePlanar();
        if (Directory.Exists(TestLocalApplicationData)) Directory.Delete(TestLocalApplicationData, true);
    }
    private bool _expertIndependentAdcTimers, forTriggered;
    private int _decimFactor = 1, reqBits = 16;
    private WireFamily _runXferFamily = WireFamily.Raw;
    private AcquireMode _acquireMode = AcquireMode.Sample;
    private ScopeChannel[] _chanCfg = new ScopeChannel[4];
    private bool _runPlanarLive, _planarDirectRequested, _planarDirectActive, _planarDirectXyActive;
    private bool _planarDirectReportedActive, _planarDirectReportedFallback, _planarShadowWarningShown;
    private int _planarDirectLastVisibleMask;
    private long[] _planarDirectSettings;
    private int[] _planarDirectLines;
    private double[] _planarDirectVdiv, _planarDirectPosition;
    private PlanarDisplayFrameBuilder _planarDirectBuilder;
    private PlanarLiveSession _runPlanarShadow;
    private ScopeRawArchive _runRawArchive;
    private FakeText RawArchiveStatus = new FakeText(), ConfigHint = new FakeText();
    private double VdivOf(int channel) { return 1; }
    private double PositionOf(int channel) { return 0; }
    private string CombineStopAccountingHint(string hint, string extra) { return hint + extra; }
    private ScopeRawArchive ArmRawArchive(EnfDevice board, List<DeviceChannel> channels,
        int bits, double rate, byte mode) { return null; }
    private void AttachLosslessToSources() { if (OnAttachLossless != null) OnAttachLossless(); }
    public int RetiredPlanarSessions;
    public void DisposePlanar() { if (_runPlanarShadow != null) { _runPlanarShadow.Dispose(); _runPlanarShadow = null; } }
    private void QueueFailedStartPlanarRetirement(PlanarLiveSession session)
    {
        RetiredPlanarSessions++;
        session.Dispose();
    }
}
