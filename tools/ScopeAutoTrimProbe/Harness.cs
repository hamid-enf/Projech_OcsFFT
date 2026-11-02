// Extracted real Scope auto-trim handler, with fake UI, device and BoardSession.
// The fake device does not establish physical sample provenance or DAC output.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Calibration;
namespace Enf.OcsFFT.App.Services
{
    internal static class BoardSession
    {
        private static CalTable _table=CalTable.CreateNominal();
        private static object _token=new object();
        public static IAcquisitionDevice Device;
        public static int Applies; public static bool ThrowAfterApply;
        public static Action AfterSnapshot;
        public static CalTable ActiveCalibration
        {
            get
            {
                CalTable snapshot = _table.Clone();
                Action callback = AfterSnapshot; AfterSnapshot = null;
                if (callback != null) callback();
                return snapshot;
            }
        }
        public static CalTable SnapshotCalibration(out object token)
        { token=_token; return ActiveCalibration; }
        public static void ApplyCalibration(CalTable table)
        { table.Validate(); _table=table.Clone(); _token=new object(); Applies++; if(ThrowAfterApply) throw new InvalidOperationException("fake device apply failed"); }
        public static bool TryApplyCalibrationIfCurrent(CalTable table, object token, IAcquisitionDevice expectedDevice)
        {
            if (!object.ReferenceEquals(token,_token) || expectedDevice==null
                || !object.ReferenceEquals(expectedDevice,Device) || Device.State!=DeviceState.Streaming) return false;
            ApplyCalibration(table); return true;
        }
        public static void Reset() { _table=CalTable.CreateNominal(); _token=new object(); Device=null; Applies=0; ThrowAfterApply=false; AfterSnapshot=null; }
    }
}
internal sealed class FakeDevice : IAcquisitionDevice
{
    public DeviceState CurrentState = DeviceState.Streaming;
    public DeviceCapabilities Capabilities { get { return null; } }
    public DeviceState State { get { return CurrentState; } }
    public void Open() { } public void Close() { } public void Configure(AcquisitionRequest request) { }
    public void Start() { } public void Stop() { } public void Dispose() { }
    public event EventHandler<DeviceDataEventArgs> DataAvailable;
    public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
    public event EventHandler Completed { add { } remove { } }
    public void PushRate(long first, double rate)
    {
        var frame = new DeviceFrame { FirstSampleIndex = first, SampleRateHz = rate };
        frame.Channels.Add(new DeviceChannelData { ChannelId = "CH1", Analog = new[] { 1.65 } });
        if (DataAvailable != null) DataAvailable(this, new DeviceDataEventArgs(frame));
    }
}
internal enum MessageBoxButton { YesNo }
internal enum MessageBoxImage { Warning }
internal enum MessageBoxResult { No, Yes }
internal static class MessageBox
{
    public static MessageBoxResult Answer = MessageBoxResult.Yes, DefaultAnswer;
    public static int Calls;
    public static string Message;
    public static Action DuringShow;
    public static MessageBoxResult Show(object owner,string message,string title,MessageBoxButton button,MessageBoxImage image,MessageBoxResult defaultResult)
    { Calls++; Message=message; DefaultAnswer=defaultResult; if (DuringShow!=null) DuringShow(); return Answer; }
    public static void Reset() { Answer=MessageBoxResult.Yes; DefaultAnswer=MessageBoxResult.Yes; Calls=0; Message=null; DuringShow=null; }
}
internal sealed class Button { public bool IsEnabled = true; }
internal sealed class TextBox { public string Text = "unchanged"; }
internal sealed class RoutedEventArgs : EventArgs { }
internal sealed class CalibrationHarness
{
    internal readonly Button CalAutoTrimDacButton = new Button();
    internal readonly TextBox CalDac1GainBox = new TextBox(), CalDac1OffsetBox = new TextBox();
    internal bool _running = true, _pa4CalRefRunning = true, _triggerMode;
    internal AcquireMode _acquireMode = AcquireMode.Sample;
    internal double _activeSampleRate = 32000;
    internal readonly double[][] _deepWindow = new double[1][];
    internal readonly ScopeChannel[] _chanCfg = { new ScopeChannel() };
    internal readonly ISampleSource[] _sources = new ISampleSource[1];
    internal IAcquisitionDevice _runDevice;
    internal double[] Window; internal Action OnRead; internal string Status=""; internal int Tone, Repushes;
    internal CalibrationHarness()
    {
        _runDevice=new FakeDevice();
        Enf.OcsFFT.App.Services.BoardSession.Device=_runDevice;
        _sources[0]=new DeviceStreamSource(_runDevice,"CH1",_activeSampleRate,64);
        Window=new double[128];
        for(int i=0;i<Window.Length;i++) Window[i]=1.65+.8*Math.Sin(2*Math.PI*i/32);
    }
    private void SetCalStudioStatus(string message,int tone) { Status=message; Tone=tone; }
    private void BumpMeterWindow() { }
    private double[] MeterWindowCached(int ch,out double t0,out double span)
    { t0=0; span=Window==null ? 0 : Window.Length/_activeSampleRate; if(OnRead!=null) OnRead(); return Window; }
    internal bool ThrowOnRepush;
    private void ReapplyDacHardwareAsync(string message) { if(ThrowOnRepush) throw new InvalidOperationException("fake repush"); Repushes++; Status=message; }
    // INSERT_METHOD
    internal void Auto() { OnAutoTrimPa4FromCh1(null,new RoutedEventArgs()); }
}
internal static class Program
{
    private static int pass,fail;
    private static void Check(string name,bool ok,string detail="")
    { Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name+" "+detail); if(ok) pass++; else fail++; }
    private static CalibrationHarness Fresh()
    { Enf.OcsFFT.App.Services.BoardSession.Reset(); MessageBox.Reset(); return new CalibrationHarness(); }
    private static bool Unchanged(CalibrationHarness h)
    { return Enf.OcsFFT.App.Services.BoardSession.Applies==0 && h.Repushes==0 && h.CalDac1GainBox.Text=="unchanged"
          && h.CalDac1OffsetBox.Text=="unchanged" && h.CalAutoTrimDacButton.IsEnabled; }
    private static void MainTests()
    {
        var h=Fresh(); h._running=false; h.Auto(); Check("stopped run does not apply retained samples",Unchanged(h));
        h=Fresh(); h._pa4CalRefRunning=false; h.Auto(); Check("reference not commanded does not apply",Unchanged(h));
        h=Fresh(); h._runDevice=null; h.Auto(); Check("no live board does not apply",Unchanged(h));
        h=Fresh(); ((FakeDevice)h._runDevice).CurrentState=DeviceState.Faulted; h.Auto();
        Check("faulted acquisition device is refused",Unchanged(h) && MessageBox.Calls==0
            && h.Status.Contains("not streaming"));
        foreach(var state in new[]{DeviceState.Disconnected,DeviceState.Idle,DeviceState.Armed})
        {
            h=Fresh(); ((FakeDevice)h._runDevice).CurrentState=state; h.Auto();
            Check("non-streaming acquisition device "+state+" is refused",Unchanged(h));
        }
        h=Fresh(); h._sources[0]=null; h.Auto(); Check("missing physical CH1 does not apply",Unchanged(h));
        h=Fresh(); h._sources[0]=new DeviceStreamSource(h._runDevice,"CH2",32000,64); h.Auto();
        Check("wrong physical lane does not apply",Unchanged(h));
        h=Fresh(); h._sources[0]=new DeviceStreamSource(new FakeDevice(),"CH1",32000,64); h.Auto();
        Check("CH1 source belonging to a different device is refused",Unchanged(h));
        h=Fresh(); h._sources[0]=new PumpedSampleSource(new DeviceStreamSource(new FakeDevice(),"CH1",32000,64),64); h.Auto();
        Check("pumped CH1 source belonging to a different device is refused",Unchanged(h));
        h=Fresh(); ((FakeDevice)h._runDevice).PushRate(0,double.PositiveInfinity); h.Auto();
        Check("invalid CH1 rate metadata makes auto-trim unavailable",Unchanged(h) && h.Status.Contains("rate metadata"));
        h=Fresh(); var pumpRate=new PumpedSampleSource((DeviceStreamSource)h._sources[0],64); h._sources[0]=pumpRate;
        ((FakeDevice)h._runDevice).PushRate(0,32000); ((FakeDevice)h._runDevice).PushRate(1,16000); h.Auto();
        Check("pumped CH1 rate transition makes auto-trim unavailable",Unchanged(h) && h.Status.Contains("rate metadata"));
        h=Fresh(); ((FakeDevice)h._runDevice).PushRate(0,32000); ((FakeDevice)h._runDevice).PushRate(0,16000); h.Auto();
        Check("a skipped differently rated duplicate does not manufacture a rate transition",Enf.OcsFFT.App.Services.BoardSession.Applies==1);
        h=Fresh(); h.OnRead=()=>((FakeDevice)h._runDevice).PushRate(0,double.PositiveInfinity); h.Auto();
        Check("rate metadata becoming invalid during the window read is refused",Unchanged(h));
        h=Fresh(); ((FakeDevice)h._runDevice).PushRate(long.MaxValue,32000); h.Auto();
        Check("invalid CH1 index makes auto-trim unavailable",Unchanged(h) && h.Status.Contains("index"));
        h=Fresh(); var pumpIndex=new PumpedSampleSource((DeviceStreamSource)h._sources[0],64); h._sources[0]=pumpIndex;
        ((FakeDevice)h._runDevice).PushRate(-1,32000); h.Auto();
        Check("pumped CH1 invalid index makes auto-trim unavailable",Unchanged(h) && h.Status.Contains("index"));
        h=Fresh(); h.OnRead=()=>((FakeDevice)h._runDevice).PushRate(long.MaxValue,32000); h.Auto();
        Check("index becoming invalid during the window read is refused",Unchanged(h));
        h=Fresh(); h._triggerMode=true; h.Auto(); Check("triggered window is not assumed live rolling",Unchanged(h));
        h=Fresh(); h._deepWindow[0]=h.Window; h.Auto(); Check("retained deep window is refused",Unchanged(h));
        h=Fresh(); h._acquireMode=AcquireMode.HighRes; h.Auto(); Check("processed acquisition mode is refused",Unchanged(h));
        h=Fresh(); h._chanCfg[0].Configure(10,ChannelCoupling.DC,false,false,1,0); h.Auto();
        Check("non-passthrough front end is refused",Unchanged(h));
        h=Fresh(); h.Window[2]=double.NaN; bool nanThrew=false;
        try { h.Auto(); } catch(Exception e) { nanThrew=true; Console.WriteLine("  NaN exception: "+e.GetType().Name); }
        Check("NaN window is refused without exception or textbox mutation",!nanThrew && Unchanged(h));
        h=Fresh(); h.Window[2]=double.PositiveInfinity; bool infThrew=false;
        try { h.Auto(); } catch(Exception) { infThrew=true; }
        Check("infinite window is refused without exception or textbox mutation",!infThrew && Unchanged(h));
        h=Fresh(); h.Window=new double[16]; h.Auto(); Check("short window is refused",Unchanged(h));
        h=Fresh(); h.Window=new double[128]; h.Auto(); Check("too-small amplitude is refused",Unchanged(h));
        h=Fresh(); h._activeSampleRate=10000; h.Auto(); Check("insufficient samples per reference cycle is refused",Unchanged(h));
        h=Fresh(); h.Window=new double[64]; for(int i=0;i<64;i++) h.Window[i]=1.65+.8*Math.Sin(2*Math.PI*i/32);
        h.Auto(); Check("fewer than four cycles is refused",Unchanged(h));
        h=Fresh(); MessageBox.Answer=MessageBoxResult.No; h.Auto();
        Check("default refusal preserves calibration and controls",MessageBox.Calls==1 && Unchanged(h));
        h=Fresh(); h.OnRead=()=>h._chanCfg[0].Configure(1,ChannelCoupling.DC,false,true,1,0); h.Auto();
        Check("front-end change during window read is refused",Unchanged(h));
        h=Fresh(); MessageBox.DuringShow=()=>h._running=false; h.Auto();
        Check("run stopped during confirmation is refused",Unchanged(h));
        h=Fresh(); MessageBox.DuringShow=()=>h._pa4CalRefRunning=false; h.Auto();
        Check("reference stopped during confirmation is refused",Unchanged(h));
        h=Fresh(); MessageBox.DuringShow=()=>h._sources[0]=null; h.Auto();
        Check("source changed during confirmation is refused",Unchanged(h));
        h=Fresh(); h.Auto(); var c=Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration; var d=c.FindDac(0);
        Check("explicit approval applies one tentative finite DAC correction",MessageBox.Calls==1
            && Enf.OcsFFT.App.Services.BoardSession.Applies==1 && h.Repushes==1 && d!=null
            && Math.Abs(d.GainTrim-.8)<1e-12 && Math.Abs(d.OffsetVolts-.33)<1e-12);
        Check("confirmation names unverified history and no independent reference",MessageBox.Message!=null
            && MessageBox.Message.Contains("history") && MessageBox.Message.Contains("independent"));
        Check("confirmation defaults to No",MessageBox.DefaultAnswer==MessageBoxResult.No);
        Check("auto estimate does not claim two-point bench provenance",c.SourceKind==CalibrationSourceKind.NominalUncalibrated
            && c.CalibratedUtc=="");
        Check("success explicitly reports tentative and unverified",h.Status.Contains("Tentative") && h.Status.Contains("unverified"));
        foreach(var coupling in new[]{ChannelCoupling.AC,ChannelCoupling.GND})
        {
            h=Fresh(); h._chanCfg[0].Configure(1,coupling,false,false,1,0); h.Auto();
            Check("front-end "+coupling+" is refused",Unchanged(h));
        }
        h=Fresh(); h._chanCfg[0].Configure(1,ChannelCoupling.DC,true,false,1,0); h.Auto();
        Check("BW-limited front end is refused",Unchanged(h));
        h=Fresh(); h._chanCfg[0].Configure(1,ChannelCoupling.DC,false,true,1,0); h.Auto();
        Check("inverted front end is refused",Unchanged(h));
        h=Fresh(); h._chanCfg[0].Configure(1,ChannelCoupling.DC,false,false,2,0); h.Auto();
        Check("scaled front end is refused",Unchanged(h));
        h=Fresh(); h._chanCfg[0].Configure(1,ChannelCoupling.DC,false,false,1,.2); h.Auto();
        Check("offset front end is refused",Unchanged(h));
        h=Fresh(); var tap=(DeviceStreamSource)h._sources[0]; h._sources[0]=new PumpedSampleSource(tap,64); h.Auto();
        Check("healthy real-device stage is accepted in the fake harness",Enf.OcsFFT.App.Services.BoardSession.Applies==1);
        h=Fresh(); tap=(DeviceStreamSource)h._sources[0]; var stage=new PumpedSampleSource(tap,64); h._sources[0]=stage;
        typeof(PumpedSampleSource).GetMethod("MarkPumpFaulted",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(stage,null);
        h.Auto(); Check("faulted board stage is refused",Unchanged(h));
        h=Fresh(); h.OnRead=()=>{ h._chanCfg[0].Configure(1,ChannelCoupling.DC,false,true,1,0);
            h._chanCfg[0].Configure(1,ChannelCoupling.DC,false,false,1,0); }; h.Auto();
        Check("front-end changed and changed back during read is refused",Unchanged(h));
        h=Fresh(); h.OnRead=()=>h._sources[0]=new DeviceStreamSource(h._runDevice,"CH1",32000,64); h.Auto();
        Check("replacement CH1 source during window read is refused",Unchanged(h));
        h=Fresh(); h.OnRead=()=>h._runDevice=new FakeDevice(); h.Auto();
        Check("replacement acquisition device during window read is refused",Unchanged(h));
        h=Fresh(); h.OnRead=()=>((FakeDevice)h._runDevice).CurrentState=DeviceState.Faulted; h.Auto();
        Check("device fault during window read is refused",Unchanged(h));
        h=Fresh(); h.OnRead=()=>h._chanCfg[0]=new ScopeChannel(); h.Auto();
        Check("replacement CH1 front end during window read is refused",Unchanged(h));
        h=Fresh(); h.OnRead=()=>h._running=false; h.Auto(); Check("run stops during window read",Unchanged(h));
        h=Fresh(); MessageBox.DuringShow=()=>h._chanCfg[0].Configure(1,ChannelCoupling.AC,false,false,1,0); h.Auto();
        Check("front-end changes during confirmation",Unchanged(h));
        h=Fresh(); MessageBox.DuringShow=()=>h._triggerMode=true; h.Auto(); Check("mode changes during confirmation",Unchanged(h));
        h=Fresh(); h.ThrowOnRepush=true; h.Auto();
        Check("failure after apply does not falsely report refusal",Enf.OcsFFT.App.Services.BoardSession.Applies==1
            && h.Status.Contains("was applied") && h.CalAutoTrimDacButton.IsEnabled);
        h=Fresh(); Enf.OcsFFT.App.Services.BoardSession.ThrowAfterApply=true; h.Auto();
        Check("partial apply failure reports that calibration may have changed",Enf.OcsFFT.App.Services.BoardSession.Applies==1
            && h.Status.Contains("may have changed") && h.CalAutoTrimDacButton.IsEnabled);
        h=Fresh();
        Enf.OcsFFT.App.Services.BoardSession.AfterSnapshot=()=> {
            var other=CalTable.CreateNominal(); other.UpsertDac(new DacChannelCal { ChannelIndex=1, PinName="PA5", GainTrim=1.1 });
            Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(other);
        };
        h.Auto(); var afterRace=Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
        Check("concurrent PA5 calibration is preserved and stale PA4 trim is refused",
            Enf.OcsFFT.App.Services.BoardSession.Applies==1 && Math.Abs(afterRace.FindDac(1).GainTrim-1.1)<1e-12
            && h.Repushes==0 && h.CalDac1GainBox.Text=="unchanged" && h.Status.Contains("changed"));
        h=Fresh(); h.OnRead=()=>Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(CalTable.CreateNominal()); h.Auto();
        Check("table publication during window read invalidates its snapshot",Enf.OcsFFT.App.Services.BoardSession.Applies==1
            && h.Repushes==0 && h.Status.Contains("changed"));
        h=Fresh(); h.OnRead=()=>{ Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(CalTable.CreateNominal());
            Enf.OcsFFT.App.Services.BoardSession.ApplyCalibration(CalTable.CreateNominal()); }; h.Auto();
        Check("same-valued calibration ABA also invalidates its snapshot",Enf.OcsFFT.App.Services.BoardSession.Applies==2
            && h.Repushes==0 && h.Status.Contains("changed"));
        h=Fresh(); h.OnRead=()=>Enf.OcsFFT.App.Services.BoardSession.Device=new FakeDevice(); h.Auto();
        Check("replacement shared session device refuses stale run",Enf.OcsFFT.App.Services.BoardSession.Applies==0
            && h.Repushes==0 && h.Status.Contains("changed"));
        Console.WriteLine("SCOPE AUTO-TRIM: "+pass+" passed / "+fail+" failed; fake UI/device, no physical provenance");
    }
    private static void IdentityOnly()
    {
        // In this isolated test the separate preconditions are deliberately
        // stubbed true, so they cannot mask the event handler's own post-read
        // device-identity check. This is not the normal behavioral suite.
        var h=Fresh(); h.OnRead=()=>h._runDevice=new FakeDevice(); h.Auto();
        Check("replacement acquisition device during window read is refused",Unchanged(h));
        Console.WriteLine("SCOPE ISOLATED DEVICE IDENTITY: "+pass+" passed / "+fail+" failed; fake UI/device");
    }
    public static int Main(string[] args)
    {
        try { if(args.Length==1 && args[0]=="--isolate-device-identity") IdentityOnly(); else MainTests(); }
        catch(Exception e) { fail++; Console.WriteLine("[ERROR] "+e); }
        return fail==0 ? 0 : 1;
    }
}
