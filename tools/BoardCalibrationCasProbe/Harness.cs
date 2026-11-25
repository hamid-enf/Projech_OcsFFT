// Actual extracted BoardSession calibration methods; fake device and event.
// No Windows/WPF, physical board, capture epoch, or transport is exercised.
using System;
using System.Threading;
using System.IO;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;
using EnfCalFile = FakeCertificateReader;

// The actual sync method is exercised; the file parser and device are fake.
internal static class FakeCertificateReader
{
    public static CalTable Next;
    public static CalTable Load(string path) { return Next.Clone(); }
}
internal static class Log { public static void Warn(string text) { } }
internal sealed class EnfBoardSettings
{
    public string CalibrationFilePath;
    public bool UseSiliconVrefInt;
    public bool IndependentAdcTimers = false;
}
namespace Enf.OcsFFT.Transport
{
    internal sealed class EnfDevice
    {
        public DeviceCapabilities Capabilities = new DeviceCapabilities();
        public bool IndependentAdcTimers;
        public bool ThrowAfterApply;
        public void ApplyCalibration(CalTable table)
        { if (ThrowAfterApply) throw new InvalidOperationException("synthetic sync device failure"); }
    }
}

internal sealed class FakeDevice : IAcquisitionDevice
{
    public DeviceState CurrentState = DeviceState.Streaming;
    public bool ThrowAfterApply;
    public int Calls;
    public CalTable Applied;
    public DeviceCapabilities Capabilities { get { return null; } }
    public DeviceState State { get { return CurrentState; } }
    public void ApplyCalibration(CalTable table)
    {
        Calls++;
        Applied = table.Clone();
        if (ThrowAfterApply) throw new InvalidOperationException("synthetic device failure");
    }
    public void Open() { } public void Close() { } public void Configure(AcquisitionRequest request) { }
    public void Start() { } public void Stop() { } public void Dispose() { }
    public event EventHandler<DeviceDataEventArgs> DataAvailable { add { } remove { } }
    public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
    public event EventHandler Completed { add { } remove { } }
}

internal static class Session
{
    private static readonly object Gate = new object();
    private static volatile CalTable _activeCal = CalTable.CreateNominal();
    private static object _calibrationToken = new object();
    private static FakeDevice _device;
    internal static int Notifications;
    private static void RaiseCalibrationChanged() { Interlocked.Increment(ref Notifications); }
    // INSERT_METHODS
    public static void Reset(FakeDevice d)
    {
        lock (Gate) { _activeCal = CalTable.CreateNominal(); _calibrationToken = new object(); _device = d; Notifications = 0; }
    }
    public static void SetDevice(FakeDevice d) { lock (Gate) { _device = d; } }
    public static CalTable Current() { object token; return SnapshotCalibration(out token); }
    public static bool SyncForTest(Enf.OcsFFT.Transport.EnfDevice d, EnfBoardSettings link)
    { bool changed; lock (Gate) { SyncCalibrationOnOpenLocked(d, link, out changed); } return changed; }
}

internal static class Program
{
    private static int passed, failed;
    private static void Check(bool ok, string name)
    { Console.WriteLine("[{0}] {1}", ok ? "PASS" : "FAIL", name); if (ok) passed++; else failed++; }
    private static CalTable WithDac(int ch, double gain)
    {
        var c = CalTable.CreateNominal();
        c.UpsertDac(new DacChannelCal { ChannelIndex = ch, PinName = ch == 0 ? "PA4" : "PA5", GainTrim = gain });
        return c;
    }
    private static void Cases()
    {
        var device = new FakeDevice(); Session.Reset(device);
        object firstToken; var first = Session.SnapshotCalibration(out firstToken);
        first.UpsertDac(new DacChannelCal { ChannelIndex = 0, PinName = "PA4", GainTrim = .9 });
        Check(Math.Abs(Session.Current().FindDac(0).GainTrim - 1) < 1e-12, "snapshot is caller-owned, not a live table");
        Check(Session.TryApplyCalibrationIfCurrent(first, firstToken, device), "current snapshot and streaming owner commit");
        Check(Math.Abs(Session.Current().FindDac(0).GainTrim - .9) < 1e-12 && device.Calls == 1
            && Session.Notifications == 1, "successful commit updates device, table and observers once");
        first.FindDac(0).GainTrim = 1.5;
        Check(Math.Abs(Session.Current().FindDac(0).GainTrim - .9) < 1e-12, "committed table is cloned from candidate");
        Check(!Session.TryApplyCalibrationIfCurrent(first, firstToken, device), "one token cannot publish twice");

        device = new FakeDevice(); Session.Reset(device);
        object old; var stale = Session.SnapshotCalibration(out old);
        Session.ApplyCalibration(WithDac(1, 1.1));
        Check(!Session.TryApplyCalibrationIfCurrent(stale, old, device)
            && Math.Abs(Session.Current().FindDac(1).GainTrim - 1.1) < 1e-12,
            "intervening PA5 update is retained and stale PA4 cannot overwrite it");
        object aba; Session.SnapshotCalibration(out aba);
        Session.ApplyCalibration(WithDac(1, 1.2)); Session.ApplyCalibration(WithDac(1, 1.1));
        Check(!Session.TryApplyCalibrationIfCurrent(stale, aba, device), "equal-valued ABA changes still invalidate token");
        object replaced; Session.SnapshotCalibration(out replaced);
        var replacement = new FakeDevice(); Session.SetDevice(replacement);
        Check(!Session.TryApplyCalibrationIfCurrent(stale, replaced, device) && replacement.Calls == 0,
            "shared device replacement cannot receive the old run's candidate");
        object notStreaming; Session.SnapshotCalibration(out notStreaming); replacement.CurrentState = DeviceState.Idle;
        Check(!Session.TryApplyCalibrationIfCurrent(stale, notStreaming, replacement) && replacement.Calls == 0,
            "non-streaming device is refused without publication");
        replacement.CurrentState = DeviceState.Streaming;
        Check(!Session.TryApplyCalibrationIfCurrent(stale, null, replacement)
            && !Session.TryApplyCalibrationIfCurrent(stale, notStreaming, null), "null identity or token cannot commit");

        device = new FakeDevice(); Session.Reset(device);
        object failedToken; var attempted = Session.SnapshotCalibration(out failedToken);
        attempted.UpsertDac(new DacChannelCal { ChannelIndex = 0, PinName = "PA4", GainTrim = 1.2 });
        device.ThrowAfterApply = true; bool threw = false;
        try { Session.TryApplyCalibrationIfCurrent(attempted, failedToken, device); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && Math.Abs(Session.Current().FindDac(0).GainTrim - 1.2) < 1e-12
            && Session.Notifications == 1, "partial device exception propagates and published table notifies observers");
        device.ThrowAfterApply = false;
        Check(!Session.TryApplyCalibrationIfCurrent(attempted, failedToken, device), "partial apply changes identity even after exception");

        device = new FakeDevice(); Session.Reset(device);
        object normalFailToken; var normalStale = Session.SnapshotCalibration(out normalFailToken);
        device.ThrowAfterApply = true; bool normalThrew = false;
        try { Session.ApplyCalibration(WithDac(1, 1.18)); } catch (InvalidOperationException) { normalThrew = true; }
        Check(normalThrew && Session.Notifications == 1 && Math.Abs(Session.Current().FindDac(1).GainTrim-1.18) < 1e-12
            && !Session.TryApplyCalibrationIfCurrent(normalStale, normalFailToken, device),
            "ordinary partial publication also propagates and notifies observers");

        device = new FakeDevice(); Session.Reset(device);
        object common; Session.SnapshotCalibration(out common);
        bool a = false, b = false; Exception error = null;
        var start = new ManualResetEvent(false);
        var t1 = new Thread(delegate() { try { start.WaitOne(); a = Session.TryApplyCalibrationIfCurrent(WithDac(0, .8), common, device); } catch (Exception e) { error = e; } });
        var t2 = new Thread(delegate() { try { start.WaitOne(); b = Session.TryApplyCalibrationIfCurrent(WithDac(0, 1.2), common, device); } catch (Exception e) { error = e; } });
        t1.Start(); t2.Start(); start.Set();
        bool joined = t1.Join(5000) && t2.Join(5000);
        Check(joined && error == null && a != b && device.Calls == 1 && Session.Notifications == 1,
            "two concurrent writers with one token have exactly one winner");
        start.Dispose();

        device = new FakeDevice(); Session.Reset(device);
        object certToken; var certStale = Session.SnapshotCalibration(out certToken);
        FakeCertificateReader.Next = WithDac(1, 1.15);
        FakeCertificateReader.Next.SourceKind = CalibrationSourceKind.LoadedCertificate;
        string certPath = Path.Combine(Environment.CurrentDirectory, "synthetic-certificate-present");
        File.WriteAllText(certPath, "fixture marker, not a certificate");
        var syncDevice = new Enf.OcsFFT.Transport.EnfDevice();
        bool changed = Session.SyncForTest(syncDevice, new EnfBoardSettings { CalibrationFilePath = certPath });
        Check(changed && !Session.TryApplyCalibrationIfCurrent(certStale, certToken, device)
              && Math.Abs(Session.Current().FindDac(1).GainTrim-1.15) < 1e-12,
              "actual certificate-sync branch invalidates older CAS token");
        device = new FakeDevice(); Session.Reset(device);
        object vrefToken; var vrefStale = Session.SnapshotCalibration(out vrefToken);
        syncDevice = new Enf.OcsFFT.Transport.EnfDevice(); syncDevice.Capabilities.MeasuredVrefVolts = 3.2;
        changed = Session.SyncForTest(syncDevice, new EnfBoardSettings { UseSiliconVrefInt = true });
        Check(changed && !Session.TryApplyCalibrationIfCurrent(vrefStale, vrefToken, device)
              && Session.Current().SourceKind == CalibrationSourceKind.SiliconVrefInt,
              "actual silicon-vref sync branch invalidates older CAS token");
        device = new FakeDevice(); Session.Reset(device);
        object unchangedToken; var unchanged = Session.SnapshotCalibration(out unchangedToken);
        changed = Session.SyncForTest(new Enf.OcsFFT.Transport.EnfDevice(), new EnfBoardSettings());
        Check(!changed && Session.TryApplyCalibrationIfCurrent(unchanged, unchangedToken, device),
              "sync without publication does not invent a token change");
        device = new FakeDevice(); Session.Reset(device);
        object throwToken; var throwStale = Session.SnapshotCalibration(out throwToken);
        syncDevice = new Enf.OcsFFT.Transport.EnfDevice(); syncDevice.Capabilities.MeasuredVrefVolts = 3.2;
        syncDevice.ThrowAfterApply = true; bool syncThrew = false;
        try { Session.SyncForTest(syncDevice, new EnfBoardSettings { UseSiliconVrefInt = true }); }
        catch (InvalidOperationException) { syncThrew = true; }
        Check(syncThrew && !Session.TryApplyCalibrationIfCurrent(throwStale, throwToken, device),
              "sync publication invalidates token even if later fake device apply throws");
        Console.WriteLine("BOARD CALIBRATION CAS: {0} passed / {1} failed; extracted methods, fake device and certificate parser", passed, failed);
    }
    public static int Main()
    {
        try { Cases(); } catch (Exception e) { failed++; Console.WriteLine("[ERROR] " + e); }
        return failed == 0 ? 0 : 1;
    }
}
