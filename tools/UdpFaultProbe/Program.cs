// Real product UDP loop on local loopback, plus synthetic command plane and
// direct fault injection. No external NIC, MCU, Windows or loss-rate claim.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;
internal sealed class DiagnosticBoardSource : IEnfDatagramSource, IEnfDatagramDiagnostics
{
    private readonly HandshakeBoard board;
    private Action<byte[], int> handlers;
    public event Action<byte[], int> DatagramReceived { add { handlers += value; } remove { handlers -= value; } }
    public event Action<Exception, Action<byte[], int>, int, uint, long> HandlerFault;
    public event Action<Exception> ReceiveFailed;
    public long HandlerFaults { get; private set; }
    public int ReceiveErrors { get { return 0; } }
    public long ForeignDatagrams { get { return 0; } }
    public DiagnosticBoardSource(HandshakeBoard b) { board = b; board.DatagramReceived += Forward; }
    private void Forward(byte[] d, int n) { var h = handlers; if (h != null) h(d, n); }
    public void Inject(bool actualParser)
    {
        HandlerFaults++;
        Action<byte[], int> failed = actualParser ? handlers : (Action<byte[], int>)delegate(byte[] d, int n) { };
        var h = HandlerFault; if (h != null) h(new InvalidOperationException("injected parser fault"), failed, 1, 42, HandlerFaults);
    }
    public void InjectReceiveFault()
    { var h = ReceiveFailed; if (h != null) h(new InvalidOperationException("injected receive fault")); }
    public void Start() { board.Start(); }
    public void Stop() { board.Stop(); }
    public void Dispose() { board.DatagramReceived -= Forward; }
}
internal static class UdpFaultProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private static int FreePort()
    { using (var c = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))) return ((IPEndPoint)c.Client.LocalEndPoint).Port; }
    private static bool Wait(Func<bool> test, int timeout = 3000)
    { var sw = Stopwatch.StartNew(); while (!test() && sw.ElapsedMilliseconds < timeout) Thread.Sleep(5); return test(); }
    private static void SourceTests()
    {
        int port = FreePort();
        using (var source = new UdpDatagramSource(port, "127.0.0.1"))
        using (var sender = new UdpClient())
        using (var foreign = new UdpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0)))
        {
            int received = 0, accepted = 0, foreignDelivered = 0, faultReports = 0, sid = -2; uint seq = 0; long serial = 0; byte[] firstBuffer = null; bool distinctSlots = false, intact = true;
            Action<byte[], int> bad = delegate(byte[] b, int n) { if (n >= 12 && b[8] == 42) throw new InvalidOperationException("test callback"); };
            Action<byte[], int> good = delegate(byte[] b, int n)
            {
                if (firstBuffer == null) firstBuffer = b; else distinctSlots |= !object.ReferenceEquals(firstBuffer, b);
                intact &= n >= 12 && (b[8] == 41 || b[8] == 42 || b[8] == 43);
                if (n >= 12 && b[8] == 40) Interlocked.Increment(ref foreignDelivered);
                Interlocked.Increment(ref received);
                if (n >= 12 && b[8] == 41) Interlocked.Increment(ref accepted);
            };
            source.DatagramReceived += bad; source.DatagramReceived += good;
            source.HandlerFault += delegate(Exception e, Action<byte[], int> h, int s, uint d, long n)
            { throw new InvalidOperationException("broken diagnostic observer"); };
            source.HandlerFault += delegate(Exception e, Action<byte[], int> h, int s, uint d, long n)
            { sid = s; seq = d; serial = n; Interlocked.Increment(ref faultReports); };
            source.Start();
            byte[] spoof = EnfProtocol.StreamHeader(1, 0, 40);
            foreign.Send(spoof, spoof.Length, "127.0.0.1", port);
            bool counted = Wait(delegate { return source.ForeignDatagrams == 1; });
            byte[] one = EnfProtocol.StreamHeader(1, 0, 41); sender.Send(one, one.Length, "127.0.0.1", port);
            bool acceptedFirst = Wait(delegate { return Volatile.Read(ref accepted) == 1; });
            Check("foreign loopback sender is counted and never dispatched", counted && acceptedFirst
                && Volatile.Read(ref foreignDelivered) == 0 && Volatile.Read(ref received) == 1);
            Check("loopback source receives first packet", acceptedFirst && Volatile.Read(ref received) == 1);
            byte[] two = EnfProtocol.StreamHeader(1, 0, 42); sender.Send(two, two.Length, "127.0.0.1", port);
            Check("throwing subscriber does not prevent next subscriber from receiving same datagram",
                Wait(delegate { return Volatile.Read(ref received) == 2; }));
            Check("handler fault counted once and names sid/dseq", source.HandlerFaults == 1 && source.DiagnosticHandlerFaults == 1 && faultReports == 1 && sid == 1 && seq == 42 && serial == 1);
            byte[] three = EnfProtocol.StreamHeader(1, 0, 43); sender.Send(three, three.Length, "127.0.0.1", port);
            Check("pump survives callback and dispatches intact queued slots", Wait(delegate { return Volatile.Read(ref received) == 3; }) && distinctSlots && intact);
            source.DatagramReceived -= bad;
            sender.Send(two, two.Length, "127.0.0.1", port);
            Check("removed callback no longer fires; remaining callback still receives", Wait(delegate { return Volatile.Read(ref received) == 4; }) && source.HandlerFaults == 1);
            source.Stop();
            int errorsBefore = source.ReceiveErrors;
            Check("normal Stop does not count a receive failure", errorsBefore == 0);
            source.Start(); sender.Send(three, three.Length, "127.0.0.1", port);
            Check("stop/start rearms loop without changing subscriptions", Wait(delegate { return Volatile.Read(ref received) == 5; }) && source.HandlerFaults == 1);
            source.Stop();
        }
        int stuckPort = FreePort();
        using (var s = new UdpDatagramSource(stuckPort, "127.0.0.1"))
        using (var tx = new UdpClient())
        using (var entered = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        {
            s.DatagramReceived += delegate(byte[] b, int n) { entered.Set(); release.WaitOne(5000); };
            s.Start(); byte[] packet = EnfProtocol.StreamHeader(1, 0, 7); tx.Send(packet, packet.Length, "127.0.0.1", stuckPort);
            bool got = entered.WaitOne(3000); var sw = Stopwatch.StartNew(); s.Stop();
            bool refused = false;
            try { s.Start(); } catch (InvalidOperationException) { refused = true; }
            Check("bounded Stop refuses overlapping restart while old callback still owns buffer", got && refused && sw.ElapsedMilliseconds >= 400);
            release.Set();
            var threadField = typeof(UdpDatagramSource).GetField("_thread", BindingFlags.Instance | BindingFlags.NonPublic);
            bool gone = Wait(delegate { return !((Thread)threadField.GetValue(s)).IsAlive; });
            bool recovered = false; try { s.Start(); recovered = true; } catch (InvalidOperationException) { }
            Check("restart succeeds only after old receive callback exits", gone && recovered);
            s.Stop();
        }
        int selfPort = FreePort();
        using (var s = new UdpDatagramSource(selfPort, "127.0.0.1"))
        using (var tx = new UdpClient())
        using (var done = new ManualResetEvent(false))
        {
            bool refused = false;
            s.DatagramReceived += delegate(byte[] b, int n)
            {
                s.Stop();
                try { s.Start(); } catch (InvalidOperationException) { refused = true; }
                done.Set();
            };
            s.Start(); byte[] packet = EnfProtocol.StreamHeader(1, 0, 8); tx.Send(packet, packet.Length, "127.0.0.1", selfPort);
            Check("Stop from callback does not self-join or start a duplicate pump", done.WaitOne(3000) && refused);
            var threadField = typeof(UdpDatagramSource).GetField("_thread", BindingFlags.Instance | BindingFlags.NonPublic);
            bool gone = Wait(delegate { return !((Thread)threadField.GetValue(s)).IsAlive; });
            bool recovered = false; try { s.Start(); recovered = true; } catch (InvalidOperationException) { }
            Check("self-stopped pump can restart after callback exit", gone && recovered);
            s.Stop();
        }
        using (var s = new UdpDatagramSource(FreePort(), "127.0.0.1"))
        {
            MethodInfo handle = typeof(UdpDatagramSource).GetMethod("HandleReceiveFailure", BindingFlags.NonPublic | BindingFlags.Instance);
            int fatal = 0; s.ReceiveFailed += delegate(Exception e) { throw new InvalidOperationException("broken fatal observer"); };
            s.ReceiveFailed += delegate(Exception e) { fatal++; };
            var sw = Stopwatch.StartNew(); bool stays = handle != null, stopped = false;
            if (handle != null) for (int i = 1; i <= 100; i++)
            {
                bool keep = (bool)handle.Invoke(s, new object[] { new InvalidOperationException("persistent failure") });
                if (i < 100) stays &= keep; else stopped = !keep;
            }
            Check("persistent non-socket receive failures back off and terminate exactly at 100", stays && stopped
                && s.ReceiveErrors == 100 && s.DiagnosticHandlerFaults == 1 && fatal == 1 && sw.ElapsedMilliseconds >= 500);
        }
    }
    private static AcquisitionRequest Request()
    {
        var r = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 10 };
        r.Channels.Add(new ChannelRequest { ChannelId = "CH1" }); return r;
    }
    private static void DeviceTests()
    {
        var board = new HandshakeBoard(); int delivered = 0, errors = 0, traces = 0;
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            dev.WireLine += delegate(string text) { if (text.StartsWith("RX ENFS sid=1")) throw new InvalidOperationException("trace sink"); };
            dev.WireLine += delegate(string text) { if (text.StartsWith("RX ENFS sid=1")) traces++; };
            dev.Error += delegate(object sender, DeviceErrorEventArgs e) { errors++; };
            dev.Open(); dev.Configure(Request()); dev.Start();
            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { throw new InvalidOperationException("consumer"); };
            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { delivered++; };
            board.EmitLegacy();
            Check("trace exception is counted but does not suppress parsing", dev.WireHandlerFaults == 1 && dev.DatagramsReceived > 0 && delivered == 1);
            Check("trace subscriber failure does not suppress later trace subscribers", traces == 1);
            Check("all data subscribers see frame before existing fault policy fires", delivered == 1 && dev.DataHandlerFaults == 1
                && errors == 1 && dev.State == DeviceState.Faulted);
            int stopsBefore = board.Stops; dev.Stop();
            Check("faulted active acquisition still sends STOP and preserves faulted state", board.Stops == stopsBefore + 1
                && dev.State == DeviceState.Faulted && dev.LastFinals.Valid);
            dev.Stop();
            Check("a completed fault-stop is not sent twice", board.Stops == stopsBefore + 1);
        }
        var fake = new HandshakeBoard();
        using (var source = new DiagnosticBoardSource(fake))
        using (var dev = new EnfDevice(fake, source, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            int errorsSeen = 0; dev.Error += delegate(object sender, DeviceErrorEventArgs e) { errorsSeen++; };
            dev.Open(); dev.Configure(Request()); dev.Start();
            source.Inject(false);
            Check("an unrelated UDP observer fault is counted but does not invalidate device axis", dev.DatagramHandlerFaults == 1
                && !dev.WireAxisEstimated && dev.State == DeviceState.Streaming && errorsSeen == 0);
            source.Inject(true);
            Check("parser callback fault marks axis unknown and signals a device error", dev.DatagramHandlerFaults == 2
                && dev.WireAxisEstimated && dev.State == DeviceState.Faulted && errorsSeen == 1);
        }
        var noReply = new HandshakeBoard();
        using (var source = new DiagnosticBoardSource(noReply))
        using (var dev = new EnfDevice(noReply, source, new EnfDeviceOptions { CommandTimeoutMs = 20, StopRetries = 1 }))
        {
            dev.Open(); dev.Configure(Request()); dev.Start(); source.Inject(true);
            noReply.SuppressStopReply = true; int before = noReply.Stops; bool timedOut = false;
            try { dev.Stop(); } catch (TimeoutException) { timedOut = true; }
            dev.Stop(); // an unconfirmed attempt is not automatically sent again
            Check("fault STOP timeout remains faulted with no valid finals", timedOut && noReply.Stops == before + 1
                && dev.State == DeviceState.Faulted && !dev.LastFinals.Valid && dev.WireAxisEstimated);
        }
        var refusedBoard = new HandshakeBoard();
        using (var source = new DiagnosticBoardSource(refusedBoard))
        using (var dev = new EnfDevice(refusedBoard, source, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            dev.Open(); dev.Configure(Request()); dev.Start(); source.Inject(true);
            refusedBoard.StopStatus = EnfProtocol.StBadCmd; int before = refusedBoard.Stops;
            bool refused = false;
            try { dev.Stop(); }
            catch (InvalidOperationException ex) { refused = ex.Message.Contains("STOP refused") && ex.Message.Contains("0x01"); }
            dev.Stop(); // a failed STOP is still not automatically sent twice
            Check("fault STOP refusal preserves faulted state and invalid finals", refused && refusedBoard.Stops == before + 1
                && dev.State == DeviceState.Faulted && !dev.LastFinals.Valid && dev.WireAxisEstimated);
        }
        var raced = new HandshakeBoard();
        using (var source = new DiagnosticBoardSource(raced))
        // The old fake board has no GET_PROFILE reply. Keep STOP's separate
        // diagnostic timeout inside the join budget without changing the
        // lease/refusal assertions under test.
        using (var dev = new EnfDevice(raced, source, new EnfDeviceOptions { CommandTimeoutMs = 2000, StopRetries = 1 }))
        using (var entered = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        {
            dev.Open(); dev.Configure(Request()); dev.Start(); source.Inject(true);
            raced.StopEntered = entered; raced.AllowStopResponse = release; int before = raced.Stops;
            Exception stopError = null;
            var stop = new Thread(delegate() { try { dev.Stop(); } catch (Exception ex) { stopError = ex; } });
            stop.IsBackground = true; stop.Start(); bool inFlight = entered.WaitOne(2000);
            bool startRefused = false, configRefused = false, duplicateRefused = false;
            try { dev.Start(); } catch (InvalidOperationException) { startRefused = true; }
            try { dev.Configure(Request()); } catch (InvalidOperationException) { configRefused = true; }
            try { dev.Stop(); } catch (InvalidOperationException) { duplicateRefused = true; }
            release.Set(); bool joined = stop.Join(3000);
            raced.StopEntered = null; raced.AllowStopResponse = null;
            Check("fault STOP lease rejects concurrent Start, Configure and another Stop", inFlight && joined
                && startRefused && configRefused && duplicateRefused && stopError == null && raced.Stops == before + 1
                && dev.State == DeviceState.Faulted && dev.LastFinals.Valid);
        }
        var fake2 = new HandshakeBoard();
        using (var source = new DiagnosticBoardSource(fake2))
        using (var dev = new EnfDevice(fake2, source, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            int errorsSeen = 0; dev.Error += delegate(object sender, DeviceErrorEventArgs e) { errorsSeen++; };
            dev.Open(); dev.Configure(Request()); dev.Start(); source.InjectReceiveFault();
            Check("receive pump failure reaches device error and invalidates axis", errorsSeen == 1
                && dev.State == DeviceState.Faulted && dev.WireAxisEstimated);
        }
    }
    private static void ErrorObserverTest()
    {
        var board = new HandshakeBoard();
        using (var source = new DiagnosticBoardSource(board))
        using (var dev = new EnfDevice(board, source, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            int observed = 0; bool escaped = false;
            dev.Error += delegate(object sender, DeviceErrorEventArgs e) { throw new InvalidOperationException("broken error observer"); };
            dev.Error += delegate(object sender, DeviceErrorEventArgs e) { observed++; };
            dev.Open(); dev.Configure(Request()); dev.Start();
            try { source.Inject(true); } catch (InvalidOperationException) { escaped = true; }
            Check("bad Error observer cannot suppress later observers or escape the fault path",
                !escaped && observed == 1 && dev.ErrorHandlerFaults == 1 && dev.State == DeviceState.Faulted && dev.WireAxisEstimated);
        }
    }
    public static int Main()
    {
        var type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.EnfFaultCounters", true);
        var increment = type.GetMethod("Increment", BindingFlags.Static | BindingFlags.NonPublic);
        object[] bound = { long.MaxValue - 1 }; long atMax = (long)increment.Invoke(null, bound);
        long stillMax = (long)increment.Invoke(null, bound);
        Check("callback counts saturate instead of wrapping", atMax == long.MaxValue && stillMax == long.MaxValue && (long)bound[0] == long.MaxValue);
        SourceTests(); DeviceTests(); ErrorObserverTest();
        Console.WriteLine("UDP FAULT: " + pass + " passed / " + fail + " failed (loopback and synthetic; no board/Windows)");
        return fail == 0 ? 0 : 1;
    }
}
