// This executable links the real App/Services/BoardSession.cs to fake
// dependencies. It never opens a real COM port, sends commands, or runs WPF.
using System;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

namespace System.IO.Ports
{
    public static class SerialPort
    {
        public static string[] Ports = new string[0];
        public static readonly ManualResetEvent Enumerating = new ManualResetEvent(false);
        public static readonly ManualResetEvent ContinueEnumeration = new ManualResetEvent(true);
        public static string[] GetPortNames()
        {
            Enumerating.Set();
            if (!ContinueEnumeration.WaitOne(3000)) throw new TimeoutException("probe enumeration");
            return Ports;
        }
    }
}
namespace Enf.OcsFFT.Core
{
    public enum EnfDataTransport { Udp = 0, Tcp = 1 }
    public sealed class EnfBoardSettings
    {
        public string Port = "COM5", DestIp = "127.0.0.1", SourceIp = "", CalibrationFilePath = "";
        public int BaudRate = 115200, UdpListenPort = 50000, DestPort = 50000;
        public double VrefVolts = 3.3;
        public EnfDataTransport DataTransport = EnfDataTransport.Udp;
        public bool UseSiliconVrefInt, IndependentAdcTimers;
        public EnfBoardSettings Clone() { return (EnfBoardSettings)MemberwiseClone(); }
    }
    public static class Log { public static void Warn(string message) { } }
}
namespace Enf.OcsFFT.Core.Devices
{
    public enum DeviceState { Disconnected, Idle, Armed, Streaming, Faulted }
    public sealed class DeviceErrorEventArgs : EventArgs { }
    public sealed class DeviceCapabilities
    {
        public bool HasMeasuredVref;
        public double MeasuredVrefVolts;
        public string Model = "fake", Firmware = "fake";
    }
}
namespace Enf.OcsFFT.Core.Calibration
{
    public enum CalibrationSourceKind { Nominal, LoadedCertificate }
    public sealed class CalTable
    {
        public bool IsCalibrated;
        public CalibrationSourceKind SourceKind;
        public CalTable Clone() { return new CalTable(); }
        public void EnsureDefaultChannels() { }
        public void Validate() { }
        public static CalTable CreateNominal(double vref = 3.3) { return new CalTable(); }
        public static CalTable CreateFromSiliconVref(double v, string model, string fw) { return new CalTable(); }
    }
    public static class EnfCalFile { public static CalTable Load(string path) { return new CalTable(); } }
}
namespace Enf.OcsFFT.Transport
{
    public sealed class EnfDevice : IDisposable
    {
        public static int OpenCount, DisposeCount;
        public static readonly ManualResetEvent Opening = new ManualResetEvent(false);
        public static readonly ManualResetEvent ContinueOpen = new ManualResetEvent(true);
        public event EventHandler<DeviceErrorEventArgs> Error;
        public DeviceState State { get; set; }
        public DeviceCapabilities Capabilities = new DeviceCapabilities();
        public bool IndependentAdcTimers;
        public string Port;
        public static EnfDevice CreateSerialSwitchable(string port, int baud, int udp, double vref,
            string dest, int destPort, string source, EnfDataTransport dataTransport)
            { return new EnfDevice { Port = port }; }
        public void Open()
        {
            Interlocked.Increment(ref OpenCount);
            Opening.Set();
            if (!ContinueOpen.WaitOne(3000)) throw new TimeoutException("probe open");
            State = DeviceState.Idle;
        }
        public void Dispose() { Interlocked.Increment(ref DisposeCount); State = DeviceState.Disconnected; }
        public void ApplyCalibration(Enf.OcsFFT.Core.Calibration.CalTable table) { }
        public int ReapplyActiveDacCalibration() { return 0; }
        public double RefreshSiliconVref() { return 3.3; }
        public void Fault()
        {
            State = DeviceState.Faulted;
            EventHandler<DeviceErrorEventArgs> handler = Error;
            if (handler != null) handler(this, new DeviceErrorEventArgs());
        }
    }
}
namespace Enf.OcsFFT.App.Services
{
    public static class ScopeTapHub { public static void SetLiveBoard(EnfDevice device) { } }
}

internal static class Program
{
    private static int _passed, _failed;
    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("PASS " + name); }
        else { _failed++; Console.WriteLine("FAIL " + name); }
    }
    private static bool AutoPending()
    {
        FieldInfo field = typeof(BoardSession).GetField("_autoOpenPending", BindingFlags.NonPublic | BindingFlags.Static);
        return (bool)field.GetValue(null);
    }
    private static bool WaitUntilIdle() { return SpinWait.SpinUntil(delegate { return !AutoPending(); }, 4000); }
    private static void Main()
    {
        string reason;
        var settings = new EnfBoardSettings();
        Check(BoardSession.Device == null && !BoardSession.IsOpen, "cold session is unavailable");
        Check(!BoardSession.TryConfigurePort(settings, "COM0", out reason)
            && !BoardSession.TryConfigurePort(settings, "serial-device", out reason), "invalid ports rejected");
        Check(BoardSession.TryConfigurePort(settings, "com007", out reason) && settings.Port == "COM7",
            "port selection normalized without opening");
        BoardSession.RequestAutomaticConnection(settings);
        Check(WaitUntilIdle() && EnfDevice.OpenCount == 0, "absent configured port is not opened");
        Check(BoardSession.TryConfigurePort(settings, "COM8", out reason)
            && BoardSession.TryConfigurePort(settings, "COM7", out reason), "new port resets retry delay");
        System.IO.Ports.SerialPort.Ports = new[] { "COM7" };
        System.IO.Ports.SerialPort.Enumerating.Reset();
        System.IO.Ports.SerialPort.ContinueEnumeration.Reset();
        BoardSession.RequestAutomaticConnection(settings);
        bool queuedOldPort = System.IO.Ports.SerialPort.Enumerating.WaitOne(3000);
        bool changed = BoardSession.TryConfigurePort(settings, "COM8", out reason);
        System.IO.Ports.SerialPort.ContinueEnumeration.Set();
        Check(queuedOldPort && changed && WaitUntilIdle() && EnfDevice.OpenCount == 0,
            "queued automatic attempt cannot open an obsolete port");
        Check(BoardSession.TryConfigurePort(settings, "COM7", out reason), "select the present port again");
        for (int i = 0; i < 12; i++) BoardSession.RequestAutomaticConnection(settings);
        Check(WaitUntilIdle() && EnfDevice.OpenCount == 1 && BoardSession.IsOpen
            && BoardSession.UsableDevice.Port == "COM7", "late configured port opens once for all windows");
        Check(!BoardSession.TryConfigurePort(settings, "COM8", out reason) && settings.Port == "COM7",
            "active shared session is not replaced by a port edit");
        EnfDevice shared = BoardSession.Device;
        var changedNetwork = settings.Clone(); changedNetwork.DestPort++;
        Check(BoardSession.EnsureOpenForConfiguredPort(changedNetwork, settings) == shared
            && EnfDevice.OpenCount == 1 && EnfDevice.DisposeCount == 0,
            "queued open cannot replace an active session after a network-setting change");
        var stale = settings.Clone(); stale.Port = "COM8";
        bool staleRefused = false;
        try { BoardSession.EnsureOpenForConfiguredPort(stale, settings); }
        catch (InvalidOperationException) { staleRefused = true; }
        Check(staleRefused && EnfDevice.OpenCount == 1, "obsolete queued port cannot open");
        EnfDevice old = BoardSession.Device;
        old.Fault();
        Check(BoardSession.Device == old && BoardSession.UsableDevice == null && !BoardSession.IsOpen,
            "faulted non-null handle is not treated as connected");
        BoardSession.RequestAutomaticConnection(settings);
        Check(EnfDevice.OpenCount == 1 && BoardSession.Device == old, "fault does not auto-reconnect");
        EnfDevice recovered = BoardSession.EnsureOpenForConfiguredPort(settings.Clone(), settings);
        Check(recovered != old && BoardSession.IsOpen && EnfDevice.OpenCount == 2 && EnfDevice.DisposeCount == 1,
            "explicit retry retires faulted handle and reopens");

        recovered.State = DeviceState.Disconnected;
        Check(BoardSession.TryConfigurePort(settings, "COM9", out reason), "disconnected port can be changed");
        System.IO.Ports.SerialPort.Ports = new[] { "COM9" };
        EnfDevice.Opening.Reset(); EnfDevice.ContinueOpen.Reset();
        BoardSession.RequestAutomaticConnection(settings);
        bool began = EnfDevice.Opening.WaitOne(3000);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        bool edited = BoardSession.TryConfigurePort(settings, "COM10", out reason);
        watch.Stop();
        Check(began && !edited && watch.ElapsedMilliseconds < 500 && settings.Port == "COM9",
            "port edit fails promptly while an open owns the session");
        EnfDevice.ContinueOpen.Set();
        Check(WaitUntilIdle() && BoardSession.UsableDevice != null
            && BoardSession.UsableDevice.Port == "COM9", "opening finishes on the selected port");

        BoardSession.UsableDevice.State = DeviceState.Disconnected;
        Check(BoardSession.TryConfigurePort(settings, "COM10", out reason), "change before pending auto retry");
        System.IO.Ports.SerialPort.Ports = new[] { "COM10" };
        System.IO.Ports.SerialPort.Enumerating.Reset();
        System.IO.Ports.SerialPort.ContinueEnumeration.Reset();
        int beforeShutdown = EnfDevice.OpenCount;
        BoardSession.RequestAutomaticConnection(settings);
        bool enumerating = System.IO.Ports.SerialPort.Enumerating.WaitOne(3000);
        BoardSession.Shutdown();
        System.IO.Ports.SerialPort.ContinueEnumeration.Set();
        Check(enumerating && WaitUntilIdle() && BoardSession.Device == null
            && EnfDevice.OpenCount == beforeShutdown, "shutdown fences a queued automatic open");
        bool closedRefused = false;
        try { BoardSession.EnsureOpen(settings); } catch (InvalidOperationException) { closedRefused = true; }
        Check(closedRefused && EnfDevice.OpenCount == beforeShutdown, "shutdown also fences explicit opens");
        Console.WriteLine("RESULT " + _passed + " passed / " + _failed + " failed");
        if (_failed != 0) Environment.ExitCode = 1;
    }
}
