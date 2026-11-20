// Product EnfDevice over a synthetic command/data fixture, not a board or WPF.
using System;
using System.Threading;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal sealed class MaxPerfBoard : ITransport, IEnfDatagramSource
{
    internal readonly HandshakeBoard Inner = new HandshakeBoard();
    internal byte MaxPerfStatus = EnfProtocol.StOk;
    internal bool SuppressMaxPerf = false;
    internal int MaxPerfCommands, SetLogicCommands, StartCommands, DacCommands;
    internal ManualResetEvent Entered, Continue, SetLogicEntered, SetLogicContinue, ConfigEntered, ConfigContinue;
    public event Action<byte[], int> DatagramReceived { add { Inner.DatagramReceived += value; } remove { Inner.DatagramReceived -= value; } }
    public void Write(byte[] b, int o, int n)
    {
        var frame = new byte[n]; Buffer.BlockCopy(b, o, frame, 0, n);
        byte cmd, seq; byte[] payload;
        if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload)) throw new Exception("fixture command decode");
        if (cmd == EnfProtocol.CmdStart) StartCommands++;
        if (cmd == EnfProtocol.CmdSetDac || cmd == EnfProtocol.CmdSetDacData) DacCommands++;
        if (cmd == EnfProtocol.CmdSetLogic)
        {
            SetLogicCommands++;
            if (SetLogicEntered != null) { SetLogicEntered.Set(); if (!SetLogicContinue.WaitOne(3000)) throw new TimeoutException("fixture SET_LOGIC blocked"); }
        }
        if (cmd == EnfProtocol.CmdSetAcqConfig && ConfigEntered != null)
        { ConfigEntered.Set(); if (!ConfigContinue.WaitOne(3000)) throw new TimeoutException("fixture Configure blocked"); }
        if (cmd == EnfProtocol.CmdLogicMaxPerf)
        {
            MaxPerfCommands++;
            if (Entered != null) { Entered.Set(); if (!Continue.WaitOne(3000)) throw new TimeoutException("fixture blocked"); }
            if (SuppressMaxPerf) return;
            if (MaxPerfStatus != EnfProtocol.StOk)
            {
                byte[] head = EnfProtocol.StreamHeader(0, 0, 0);
                byte[] body = EnfProtocol.CtlResponseChunk((byte)(cmd | 0x80), seq, MaxPerfStatus, new byte[0]);
                byte[] response = new byte[head.Length + body.Length];
                Buffer.BlockCopy(head,0,response,0,head.Length); Buffer.BlockCopy(body,0,response,head.Length,body.Length);
                Inner.EmitRaw(response); return;
            }
        }
        Inner.Write(b,o,n);
    }
    public string Description { get { return "synthetic maxperf command plane"; } }
    public bool IsOpen { get { return Inner.IsOpen; } }
    public int BytesAvailable { get { return Inner.BytesAvailable; } }
    public bool Dtr { get { return Inner.Dtr; } set { Inner.Dtr = value; } }
    public bool Rts { get { return Inner.Rts; } set { Inner.Rts = value; } }
    public void Open() { Inner.Open(); } public void Close() { Inner.Close(); }
    public int Read(byte[] b,int o,int n) { return Inner.Read(b,o,n); }
    public void PurgeBuffers() { Inner.PurgeBuffers(); } public void Start() { Inner.Start(); }
    public void Stop() { Inner.Stop(); } public int ReceiveErrors { get { return 0; } }
    public long ForeignDatagrams { get { return 0; } } public void Dispose() { Inner.Dispose(); }
}
internal static class MaxPerfTest
{
    static int passed, failed;
    static void Check(string name, Func<bool> fn)
    {
        try { if (fn()) { passed++; Console.WriteLine("[PASS] " + name); return; } }
        catch (Exception e) { Console.WriteLine("  " + e); }
        failed++; Console.WriteLine("[FAIL] " + name);
    }
    static bool Unknown(EnfDevice d)
    {
        var p = typeof(EnfDevice).GetProperty("IsLogicMaxPerfStateUnknown");
        return p != null && (bool)p.GetValue(d, null);
    }
    static AcquisitionRequest Request()
    { var r=new AcquisitionRequest { SampleRateHz=100000, ResolutionBits=10 }; r.Channels.Add(new ChannelRequest { ChannelId="CH1" }); return r; }
    static EnfDevice Device(MaxPerfBoard b)
    { return new EnfDevice(b,b,new EnfDeviceOptions { CommandTimeoutMs=20, StopRetries=1 }); }
    static bool Fails(Action f) { try { f(); return false; } catch (InvalidOperationException) { return true; } catch (TimeoutException) { return true; } }
    static bool StopFailure(bool faulted)
    {
        var b = new MaxPerfBoard(); using (var d = Device(b)) {
            d.Open(); d.Configure(Request()); d.Start();
            if (faulted) typeof(EnfDevice).GetMethod("FireError",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(d,new object[]{"injected",null});
            b.Inner.StopStatus = EnfProtocol.StBusy;
            int before=b.MaxPerfCommands; bool failed=Fails(() => d.SetLogicMaxPerf(true));
            bool unknown=Unknown(d) && !d.IsLogicMaxPerfActive && b.MaxPerfCommands==before;
            b.Inner.StopStatus=EnfProtocol.StOk;
            bool disableAck=d.SetLogicMaxPerf(false);
            bool stillUnknown=Unknown(d) && !d.IsLogicMaxPerfActive;
            int commands=b.MaxPerfCommands; bool noEnable=Fails(() => d.SetLogicMaxPerf(true)) && b.MaxPerfCommands==commands;
            bool noAdc=true;
            if (!faulted) { d.Configure(Request()); int starts=b.StartCommands; noAdc=Fails(() => d.Start()) && b.StartCommands==starts; }
            return failed && unknown && disableAck && stillUnknown && noEnable && noAdc;
        }
    }
    static bool EarlierStopFailure()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); d.Configure(Request()); d.Start(); b.Inner.StopStatus=EnfProtocol.StBusy;
            bool stopFailed=Fails(() => d.Stop()); int commands=b.MaxPerfCommands;
            bool noEnable=Fails(() => d.SetLogicMaxPerf(true)) && b.MaxPerfCommands==commands && Unknown(d);
            b.Inner.StopStatus=EnfProtocol.StOk; bool offAck=d.SetLogicMaxPerf(false);
            return stopFailed && noEnable && offAck && Unknown(d) && !d.IsLogicMaxPerfActive;
        }
    }
    static bool UnsupportedAfterStop()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); d.Configure(Request()); d.Start(); b.Inner.StopStatus=EnfProtocol.StBusy;
            bool stopFailed=Fails(() => d.Stop()); b.MaxPerfStatus=EnfProtocol.StBadCmd;
            bool unsupported=!d.SetLogicMaxPerf(false); bool stillUnknown=Unknown(d);
            b.MaxPerfStatus=EnfProtocol.StOk; bool offAck=d.SetLogicMaxPerf(false);
            return stopFailed && unsupported && stillUnknown && offAck && Unknown(d);
        }
    }
    static bool DacNotRestoredAfterStopFailure()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); var wave=new ushort[16]; for(int i=0;i<wave.Length;i++) wave[i]=2048;
            d.SetDacWaveform(0,wave,0,239,1000.0); d.Configure(Request()); d.Start();
            b.Inner.StopStatus=EnfProtocol.StBusy; bool stopFailed=Fails(() => d.Stop());
            int before=b.DacCommands; bool offAck=d.SetLogicMaxPerf(false);
            return stopFailed && offAck && Unknown(d) && b.DacCommands==before;
        }
    }
    static bool ToggleAndStartGuard()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); var wave=new ushort[16]; for(int i=0;i<wave.Length;i++) wave[i]=2048;
            d.SetDacWaveform(0,wave,0,239,1000.0);
            bool on=d.SetLogicMaxPerf(true); bool active=d.IsLogicMaxPerfActive && !Unknown(d);
            var onEcho=d.SetLogic(20000000,64,0,0,0);
            var echo24=d.SetLogic(24000000,64,0,0,0);
            var echo30=d.SetLogic(30000000,64,0,0,0);
            bool retired=Fails(() => d.SetLogic(34285714,64,0,0,0));
            var echo40=d.SetLogic(40000000,64,0,0,0);
            var echo48=d.SetLogic(48000000,64,0,0,0);
            var echo60=d.SetLogic(60000000,64,0,0,0);
            bool encodedOn=retired && onEcho.MaxPerf && onEcho.RateHz==20000000
                && echo24.MaxPerf && echo24.RateHz==24000000
                && echo30.MaxPerf && echo30.RateHz==30000000
                && echo40.MaxPerf && echo40.RateHz==40000000
                && echo48.MaxPerf && echo48.RateHz==48000000
                && echo60.MaxPerf && echo60.RateHz==60000000;
            d.Configure(Request()); int before=b.StartCommands; bool refused=Fails(() => d.Start());
            bool noStart=b.StartCommands==before;
            if (d.State==DeviceState.Streaming) { d.Stop(); d.Configure(Request()); }
            int beforeDac=b.DacCommands; bool off=d.SetLogicMaxPerf(false); bool clear=!d.IsLogicMaxPerfActive && !Unknown(d);
            bool restored=b.DacCommands>beforeDac;
            d.Start(); bool restarted=d.State==DeviceState.Streaming; d.Stop();
            return on && active && encodedOn && refused && noStart && off && clear && restored && restarted;
        }
    }
    static bool DisableFailureAndRecovery()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); if (!d.SetLogicMaxPerf(true)) return false;
            b.MaxPerfStatus=EnfProtocol.StBusy; bool failed=Fails(() => d.SetLogicMaxPerf(false));
            bool unknown=Unknown(d) && !d.IsLogicMaxPerfActive; int before=b.SetLogicCommands;
            bool noConfig=Fails(() => d.SetLogic(1000000,64,0,0,0)) && b.SetLogicCommands==before;
            d.Configure(Request()); int starts=b.StartCommands; bool noAdc=Fails(() => d.Start()) && b.StartCommands==starts;
            if (d.State==DeviceState.Streaming) { d.Stop(); d.Configure(Request()); }
            b.MaxPerfStatus=EnfProtocol.StOk; bool off=d.SetLogicMaxPerf(false) && !Unknown(d);
            var echo=d.SetLogic(1000000,64,0,0,0); d.Start(); d.Stop();
            return failed && unknown && noConfig && noAdc && off && echo.RateHz==1000000;
        }
    }
    static bool Timeout(bool enable)
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); if (!enable && !d.SetLogicMaxPerf(true)) return false;
            b.SuppressMaxPerf=true; bool timeout=Fails(() => d.SetLogicMaxPerf(enable));
            bool unknown=Unknown(d) && !d.IsLogicMaxPerfActive;
            int n=b.SetLogicCommands; bool blocked=Fails(() => d.SetLogic(1000000,64,0,0,0)) && n==b.SetLogicCommands;
            d.Configure(Request()); int starts=b.StartCommands; bool adcBlocked=Fails(() => d.Start()) && b.StartCommands==starts;
            if (d.State==DeviceState.Streaming) d.Stop();
            b.SuppressMaxPerf=false; bool reset=d.SetLogicMaxPerf(false) && !Unknown(d) && !d.IsLogicMaxPerfActive;
            return timeout && unknown && blocked && adcBlocked && reset;
        }
    }
    static bool Unsupported()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); b.MaxPerfStatus=EnfProtocol.StBadCmd; bool supported=d.SetLogicMaxPerf(true);
            bool knownOff=!Unknown(d) && !d.IsLogicMaxPerfActive;
            var echo=d.SetLogic(1000000,64,0,0,0); d.Configure(Request()); d.Start(); d.Stop();
            return !supported && knownOff && echo.RateHz==1000000;
        }
    }
    static bool UnsupportedAfterOn()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); if(!d.SetLogicMaxPerf(true))return false;
            b.MaxPerfStatus=EnfProtocol.StBadCmd; bool supported=d.SetLogicMaxPerf(false);
            bool unsafeUnknown=Unknown(d) && !d.IsLogicMaxPerfActive;
            b.MaxPerfStatus=EnfProtocol.StOk; bool reset=d.SetLogicMaxPerf(false);
            return !supported && unsafeUnknown && reset && !Unknown(d);
        }
    }
    static bool Lease()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); d.Configure(Request()); b.Entered=new ManualResetEvent(false); b.Continue=new ManualResetEvent(false);
            bool toggleOk=false, startRefused=false, configRefused=false;
            var toggle=new Thread(() => { try { toggleOk=d.SetLogicMaxPerf(true); } catch {} }); toggle.Start();
            if(!b.Entered.WaitOne(2000)) { b.Continue.Set(); toggle.Join(); return false; }
            var worker=new Thread(() => { startRefused=Fails(() => d.Start()); }); worker.Start();
            bool quick=worker.Join(400); // must refuse before command socket is released
            var second=new Thread(() => { configRefused=Fails(() => d.SetLogicMaxPerf(false)); }); second.Start();
            bool secondQuick=second.Join(400);
            b.Continue.Set(); toggle.Join(3000); worker.Join(3000); second.Join(3000); b.Entered=null; b.Continue=null;
            if (d.State==DeviceState.Streaming) d.Stop();
            if (d.IsLogicMaxPerfActive) d.SetLogicMaxPerf(false);
            return quick && secondQuick && startRefused && configRefused && toggleOk;
        }
    }
    static bool CloseDuringToggle()
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); b.Entered=new ManualResetEvent(false); b.Continue=new ManualResetEvent(false);
            bool toggleFailed=false, closeReturned=false;
            var toggle=new Thread(() => { toggleFailed=Fails(() => d.SetLogicMaxPerf(true)); }); toggle.Start();
            if(!b.Entered.WaitOne(2000)) { b.Continue.Set(); toggle.Join(); return false; }
            var close=new Thread(() => { d.Close(); closeReturned=true; }); close.Start();
            var field=typeof(EnfDevice).GetField("_closing",BindingFlags.NonPublic|BindingFlags.Instance);
            bool closing=SpinWait.SpinUntil(() => (bool)field.GetValue(d), 1500);
            b.Continue.Set(); toggle.Join(3000); close.Join(3000); b.Entered=null; b.Continue=null;
            bool unknown=Unknown(d) && !d.IsLogicMaxPerfActive;
            d.Open(); bool staysUnknown=Unknown(d); bool off=d.SetLogicMaxPerf(false) && !Unknown(d);
            return closing && toggleFailed && closeReturned && unknown && staysUnknown && off;
        }
    }
    static bool ConfigurationLease(bool logic)
    {
        var b=new MaxPerfBoard(); using(var d=Device(b)) {
            d.Open(); var entered=new ManualResetEvent(false); var proceed=new ManualResetEvent(false);
            if(logic) { b.SetLogicEntered=entered; b.SetLogicContinue=proceed; }
            else { b.ConfigEntered=entered; b.ConfigContinue=proceed; }
            bool completed=false, refused=false;
            var worker=new Thread(() => { try { if(logic) d.SetLogic(1000000,64,0,0,0); else d.Configure(Request()); completed=true; } catch {} });
            worker.Start(); if(!entered.WaitOne(2000)) { proceed.Set(); worker.Join(); return false; }
            var toggle=new Thread(() => { refused=Fails(() => d.SetLogicMaxPerf(true)); }); toggle.Start();
            bool quick=toggle.Join(400); proceed.Set(); worker.Join(3000); toggle.Join(3000);
            b.SetLogicEntered=null; b.SetLogicContinue=null; b.ConfigEntered=null; b.ConfigContinue=null;
            if(d.IsLogicMaxPerfActive) d.SetLogicMaxPerf(false);
            return quick && refused && completed;
        }
    }
    public static int Main()
    {
        Check("failed ADC STOP refuses MAXPERF before any command", () => StopFailure(false));
        Check("faulted live SID still requires a confirmed STOP", () => StopFailure(true));
        Check("earlier refused STOP blocks later MAXPERF until recovery", EarlierStopFailure);
        Check("unsupported OFF cannot erase an earlier failed ADC STOP", UnsupportedAfterStop);
        Check("failed ADC STOP suppresses host DAC auto-restore on OFF", DacNotRestoredAfterStopFailure);
        Check("ACKed enable blocks ADC START until ACKed disable", ToggleAndStartGuard);
        Check("refused disable marks unknown and blocks ADC and SET_LOGIC until recovery", DisableFailureAndRecovery);
        Check("lost enable response stays unknown until explicit disable ACK", () => Timeout(true));
        Check("lost disable response stays unknown until explicit disable ACK", () => Timeout(false));
        Check("unsupported clean board permits ordinary capture", Unsupported);
        Check("unsupported disable after acknowledged ON stays unknown", UnsupportedAfterOn);
        Check("in-flight MAXPERF excludes START and another toggle", Lease);
        Check("concurrent Close cannot publish an old MAXPERF ACK as current", CloseDuringToggle);
        Check("in-flight SET_LOGIC excludes MAXPERF transition", () => ConfigurationLease(true));
        Check("in-flight acquisition Configure excludes MAXPERF transition", () => ConfigurationLease(false));
        Console.WriteLine("MAXPERF HOST: " + passed + " passed / " + failed + " failed (synthetic transport, no board)");
        return failed==0 ? 0 : 1;
    }
}
