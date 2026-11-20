// Extracted production handlers with fake controls, board and Workbench; no WPF/board.
using System;
using System.Collections.Generic;
using System.Globalization;
namespace Enf.OcsFFT.Transport
{
    public sealed class EnfDevice
    {
        public int Mode; // 0 success, 1 unsupported known off, 2 error unknown, 3 ACK but ADC unknown, 4 busy known off
        public bool IsLogicMaxPerfActive, IsLogicMaxPerfStateUnknown;
        public bool SetLogicMaxPerf(bool enabled)
        {
            if (Mode == 1) return false;
            if (Mode == 2) { IsLogicMaxPerfStateUnknown=true; IsLogicMaxPerfActive=false; throw new InvalidOperationException("synthetic refusal"); }
            if (Mode == 3) { IsLogicMaxPerfStateUnknown=true; IsLogicMaxPerfActive=false; return true; }
            if (Mode == 4) throw new InvalidOperationException("synthetic concurrent Configure");
            IsLogicMaxPerfStateUnknown=false; IsLogicMaxPerfActive=enabled; return true;
        }
    }
}
namespace Enf.OcsFFT.Core { public static class Log { public static void Info(string message) {} } }
namespace Enf.OcsFFT.App.Services { public static class BoardSession { public static Enf.OcsFFT.Transport.EnfDevice UsableDevice; } }
namespace Enf.OcsFFT.App.Views
{
    public sealed class RoutedEventArgs : EventArgs { }
    public sealed class CheckBox { public bool? IsChecked; }
    public sealed class TextControl { public string Text = ""; }
    public static class LogicLaws { public const double MaxPerfRateHz=24000000.0, MaxRateHz=10000000.0; }
    public static class WorkbenchInstruments
    { public const string Oscilloscope="scope", DigitalScope="digital", ArbEditor="arb", SignalLab="lab"; }
    public partial class LogicAnalyzerWindow
    {
        private bool _maxPerfGuard=false, _liveRunning=false, _rateOverCeiling=false, _rateBoxGuard=false;
        private double _captureRate=1000000.0, _dialRequestedRate=1000000.0;
        private object _liveRecord=null;
        private CheckBox MaxPerfCheck = new CheckBox(), QuickMaxPerfCheck = new CheckBox();
        private TextControl HintText = new TextControl(), RateBox = new TextControl();
        private static readonly HashSet<string> held = new HashSet<string>();
        private static void HoldDown(string id, string what) { held.Add(id); }
        private static void ReleaseAllHeld() { held.Clear(); }
        private void SetRateComboIndexSilently(int index) { }
        private int IndexOfRate(double rate) { return 0; }
        private void SyncQuickBarControls() { QuickMaxPerfCheck.IsChecked = MaxPerfCheck.IsChecked; }
        private void SyncRateDialFromHz(double hz) { }
        private void UpdateRateDialVerdict(double hz, bool over) { }
        private void UpdateDepthReadout() { }
        private void OnRateChangedLaneWidths() { }
        private string FormatRate(double hz) { return hz.ToString(CultureInfo.InvariantCulture); }
        public LogicAnalyzerWindow() { held.Clear(); }
        public void Toggle(bool enable)
        {
            MaxPerfCheck.IsChecked=enable; QuickMaxPerfCheck.IsChecked=enable;
            if(enable) OnMaxPerfChecked(null,new RoutedEventArgs()); else OnMaxPerfUnchecked(null,new RoutedEventArgs());
        }
        private bool IsMaxPerfActive() { return MaxPerfCheck.IsChecked==true; }
        // The production closed-handler wiring is checked separately.
        public void CloseWithHelper() { if(MayReleaseMaxPerfOnClose(Enf.OcsFFT.App.Services.BoardSession.UsableDevice)) ReleaseAllHeld(); }
        public void SetLive(bool value) { _liveRunning=value; }
        public bool Checked { get { return MaxPerfCheck.IsChecked==true && QuickMaxPerfCheck.IsChecked==true; } }
        public bool Unchecked { get { return MaxPerfCheck.IsChecked==false && QuickMaxPerfCheck.IsChecked==false; } }
        public string Hint { get { return HintText.Text; } }
        public double Rate { get { return _captureRate; } }
        public int Held { get { return held.Count; } }
        public bool KeepFieldsUsed { get { return !_rateOverCeiling && !_rateBoxGuard && _dialRequestedRate>=0 && _liveRecord==null; } }
    }
    internal static class UiTest
    {
        static int passed, failed;
        static void Check(string name, Func<bool> f) { try { if(f()) { passed++; Console.WriteLine("[PASS] "+name); return; } } catch(Exception e) { Console.WriteLine("  "+e); } failed++; Console.WriteLine("[FAIL] "+name); }
        static LogicAnalyzerWindow Window(int mode)
        { Enf.OcsFFT.App.Services.BoardSession.UsableDevice = mode<0 ? null : new Enf.OcsFFT.Transport.EnfDevice { Mode=mode }; return new LogicAnalyzerWindow(); }
        static bool OfflineOn() { var w=Window(-1); w.Toggle(true); return w.Checked && w.Held==4 && w.Hint.Contains("not yet confirmed") && !w.Hint.Contains("quiesced in hardware"); }
        static bool SuccessOn() { var w=Window(0); w.Toggle(true); return w.Checked && w.Held==4 && w.Rate==24000000.0 && w.Hint.Contains("experimental") && w.Hint.Contains("acknowledged") && w.Hint.Contains("not measured"); }
        static bool Unsupported() { var w=Window(1); w.Toggle(true); return w.Unchecked && w.Held==0 && w.Rate==1000000.0 && w.Hint.Contains("unsupported") && !w.Hint.Contains(" LA ON"); }
        static bool UnknownOn() { var w=Window(2); w.Toggle(true); return w.Checked && w.Held==4 && w.Rate==1000000.0 && w.Hint.Contains("not confirmed") && w.Hint.Contains("Untick"); }
        static bool UnknownOff() { var w=Window(0); w.Toggle(true); Enf.OcsFFT.App.Services.BoardSession.UsableDevice.Mode=2; w.Toggle(false); return w.Checked && w.Held==4 && w.Hint.Contains("not confirmed") && !w.Hint.Contains("are released"); }
        static bool SuccessOff() { var w=Window(0); w.Toggle(true); w.Toggle(false); return w.Unchecked && w.Held==0 && w.Rate==1000000.0 && w.Hint.Contains("acknowledged"); }
        static bool OfflineOff() { var w=Window(-1); w.Toggle(true); w.Toggle(false); return w.Unchecked && w.Held==0 && w.Hint.Contains("hardware state remains unknown"); }
        static bool OffAckButAdcUnknown() { var w=Window(0); w.Toggle(true); Enf.OcsFFT.App.Services.BoardSession.UsableDevice.Mode=3; w.Toggle(false); return w.Checked && w.Held==4 && w.Hint.Contains("not confirmed"); }
        static bool CloseAdcUnknown() { var w=Window(0); w.Toggle(true); Enf.OcsFFT.App.Services.BoardSession.UsableDevice.Mode=3; w.CloseWithHelper(); return w.Held==4; }
        static bool BusyOnKnownOff() { var w=Window(4); w.Toggle(true); return w.Unchecked && w.Held==0 && w.Hint.Contains("not enabled") && !w.Hint.Contains("unsupported"); }
        static bool BusyOffKnownOff() { var w=Window(4); w.Toggle(false); return w.Unchecked && w.Held==0 && w.Hint.Contains("not confirmed") && !w.Hint.Contains("unsupported"); }
        static bool CloseUnheldUnknown() { var w=Window(2); Enf.OcsFFT.App.Services.BoardSession.UsableDevice.IsLogicMaxPerfStateUnknown=true; w.CloseWithHelper(); return w.Held==4; }
        static bool CloseUnknown() { var w=Window(0); w.Toggle(true); Enf.OcsFFT.App.Services.BoardSession.UsableDevice.Mode=2; w.CloseWithHelper(); return w.Held==4; }
        static bool CloseSuccess() { var w=Window(0); w.Toggle(true); w.CloseWithHelper(); return w.Held==0; }
        static bool Live() { var w=Window(0); w.SetLive(true); w.Toggle(true); if(!w.Unchecked || w.Held!=0)return false; w.Toggle(false); return w.Checked && w.Hint.Contains("fixed"); }
        static bool UnsupportedOff() { var w=Window(1); w.Toggle(false); return w.Unchecked && w.Held==0 && w.Hint.Contains("unsupported"); }
        public static int Main()
        {
            Check("offline selection does not claim hardware quiescence",OfflineOn);
            Check("ACK is distinguished from physical measurement",SuccessOn);
            Check("known unsupported enable reverts without hold or false ON",Unsupported);
            Check("busy enable is not misreported as unsupported",BusyOnKnownOff);
            Check("busy OFF is not misreported as unsupported",BusyOffKnownOff);
            Check("unknown enable keeps requested toggle and holds competitors",UnknownOn);
            Check("unknown disable retains holds and invites retry",UnknownOff);
            Check("ACKed disable releases holds and returns default rate",SuccessOff);
            Check("offline disable labels hardware state unknown",OfflineOff);
            Check("OFF ACK does not clear unresolved ADC STOP",OffAckButAdcUnknown);
            Check("close keeps holds when ADC STOP remains unknown",CloseAdcUnknown);
            Check("close establishes holds when board was already unknown",CloseUnheldUnknown);
            Check("close preserves holds after unconfirmed OFF",CloseUnknown);
            Check("close releases holds after acknowledged OFF",CloseSuccess);
            Check("live toggle is still reverted",Live);
            Check("unsupported known-OFF disable remains usable",UnsupportedOff);
            Console.WriteLine("MAXPERF UI: "+passed+" passed / "+failed+" failed (extracted handlers, fake controls)");
            return failed==0 ? 0 : 1;
        }
    }
}
