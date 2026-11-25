using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

enum Visibility { Visible, Collapsed }
class FakeLine { public double Y1; }
class FakeHud { public Visibility Visibility; }
class FakeText { public string Text = ""; }
class FakeCombo { public object SelectedItem; }
static class EngineeringFormat { public static string Format(double x, string u) { return x.ToString(CultureInfo.InvariantCulture)+u; } }
static class MsoUnifiedChart { public const int AnalogCount=4, FirstMathSlot=20, MathCount=6; }
static class NativeMsoUnifiedChart { public const int AnalogCount=4, FirstMathSlot=20, MathCount=6; }

class ChartHarness
{
    private const int FirstDigitalSlot=4, FirstMathSlot=20;
    private string _cursorRefLabel="CH1";
    private bool _cursorReferenceIsVoltage=true;
    private double _cursorRefVoltsPerDiv=1.0, _cursorRefYPosDiv;
    private bool _xCursorsEnabled=false, _yCursorsEnabled=true;
    private FakeLine _yLine1=new FakeLine(), _yLine2=new FakeLine();
    private FakeHud CursorHudBorder = new FakeHud();
    private FakeText CursorHudText = new FakeText();
    internal void Lines(double a,double b) { _yLine1.Y1=a; _yLine2.Y1=b; UpdateCursorHud(); }
    internal string Hud { get { return CursorHudText.Text; } }
    public double GetSlotVoltsPerDiv(int slot) { return slot>=20 ? 2.0 : 1.0; }
    public double GetSlotYPosDiv(int slot) { return slot>=20 ? 1.0 : 0.0; }
    public bool TryGetTimeCursors(out double a,out double b) { a=b=0; return false; }
    private static string FormatHz(double f) { return f.ToString(CultureInfo.InvariantCulture); }
    private static string FormatSec(double t) { return t.ToString(CultureInfo.InvariantCulture); }
    // CHART_SET_LEGACY
    // CHART_SET_NEW
    // CHART_REFERENCE_PROPERTY
    // CHART_GET_VOLTS
    // CHART_GET_VALUES
    // CHART_UPDATE_HUD
    // CHART_MID_VOLTS
    // CHART_MID_TAG
    internal static string Mid(int slot,string label,double value) { return FormatMidlineTag(slot,label,value); }
}

class AppHarness
{
    internal ChartHarness MsoChart = new ChartHarness();
    internal FakeCombo CursorRefCombo = new FakeCombo();
    internal FakeText CursorDockReadout = new FakeText();
    // APP_SYNC_CURSOR
    // APP_UPDATE_CURSOR
    // APP_MATH_FORMAT
    // APP_MATH_PARSE
    // APP_VOLT_PARSE
    // APP_VOLT_FORMAT
    // APP_OP_LABELS
    internal void SetReference(string name) { CursorRefCombo.SelectedItem=name; SyncCursorReferenceScale(); }
    internal string Dock { get { return CursorDockReadout.Text; } }
    internal static string Format(double n) { return FormatMathScale(n); }
    internal static bool Parse(string s,out double value) { return TryParseMathScale(s,out value); }
    internal static string[] Labels { get { return MathOpLabels; } }
}

enum MessageBoxButton { YesNo }
enum MessageBoxImage { Warning }
enum MessageBoxResult { Yes, No }
static class MessageBox
{
    internal static int Calls;
    internal static string Last;
    internal static MessageBoxResult Choice;
    internal static MessageBoxResult Show(object owner,string text,string title,MessageBoxButton b,MessageBoxImage image)
    { Calls++; Last=text; return Choice; }
}
class FakeCapture { public double SampleRateHz; }
enum MsoPeelerMode { Dummy }
static class MsoSignalPeeler { public static string ModeDisplayName(MsoPeelerMode m) { return m.ToString(); } }
class ArbWaveEditorWindow
{
    internal static int Created, Shown, Loaded;
    internal static double LastRate;
    internal static double[] LastSamples;
    public object Owner;
    public ArbWaveEditorWindow(object x) { Created++; }
    public void Show() { Shown++; }
    public void LoadExternalWaveform(double[] x,double fs,string name) { Loaded++; LastSamples=x; LastRate=fs; }
}
class SendHarness
{
    internal class MathCardState
    {
        public int MathIndex = 0;
        public double[] EvaluatedSamples;
        public bool IsPeelerStage = false;
        public MsoPeelerMode PeelerMode = MsoPeelerMode.Dummy;
        public MsoMathOp Op;
    }
    internal FakeCapture _capture;
    internal FakeText StatusText = new FakeText();
    // APP_SEND
    internal void Send(MathCardState state) { SendMathCardToArbEditor(state); }
}

internal static class UiProgram
{
    private static int passed, failed;
    private static void Check(bool ok,string text) { if(ok) passed++; else { failed++; Console.WriteLine("FAIL " + text); } }
    private static bool Close(double a,double b) { return Math.Abs(a-b)<1e-12; }
    private static void ClearSend() { ArbWaveEditorWindow.Created=ArbWaveEditorWindow.Shown=ArbWaveEditorWindow.Loaded=MessageBox.Calls=0; MessageBox.Last=""; MessageBox.Choice=MessageBoxResult.Yes; }
    private static void Main()
    {
        var a=new AppHarness(); a.MsoChart.Lines(1.25,2.5); a.SetReference("M1");
        double x,y;
        Check(a.MsoChart.TryGetCursorValues(out x,out y) && Close(x,.5) && Close(y,3), "math cursor retains numerical coordinate conversion");
        Check(!a.MsoChart.TryGetVoltageCursors(out x,out y), "math reference cannot be queried as measured volts");
        Check(a.MsoChart.Hud.Contains("a.u.") && a.MsoChart.Hud.Contains("ΔY=") && !a.MsoChart.Hud.Contains(" V"), "chart math cursor labels generic units");
        Check(a.Dock.Contains("a.u.") && a.Dock.Contains("ΔY=") && !a.Dock.Contains(" V"), "dock math cursor labels generic units");
        a.SetReference("CH1");
        Check(a.MsoChart.TryGetVoltageCursors(out x,out y) && Close(x,1.25) && Close(y,2.5), "analog reference retains legacy voltage cursor");
        Check(a.MsoChart.Hud.Contains(" V") && a.MsoChart.Hud.Contains("ΔV=") && a.Dock.Contains(" V"), "analog cursor still displays volts");
        a.MsoChart.SetCursorReferenceScale("CH1",.25,.5);
        Check(a.MsoChart.TryGetVoltageCursors(out x,out y) && Close(x,.1875) && Close(y,.5), "legacy three-argument cursor overload stays voltage-compatible");
        a.MsoChart.SetCursorReferenceScale("M1",1,0,false); a.MsoChart.Lines(.000001,.000002);
        Check(a.MsoChart.Hud.Contains("Y1=1E-06") && a.MsoChart.Hud.Contains("Y2=2E-06"), "small nonzero cursor values do not print as zero");
        Check(ChartHarness.Mid(0,"CH1",.01).Contains("mV"), "analog midline retains engineering volts");
        Check(ChartHarness.Mid(4,"D0",1.65)=="D0 mid", "digital midline does not claim measured voltage");
        Check(ChartHarness.Mid(20,"M1",.000002).Contains("a.u.") && !ChartHarness.Mid(20,"M1",.000002).Contains("µV"), "math midline is not mislabeled volts");
        double parsed;
        Check(AppHarness.Format(.0002).Contains("a.u.") && AppHarness.Parse(AppHarness.Format(.0002),out parsed) && Close(parsed,.0002), "math scale uses generic round-trippable units");
        Check(AppHarness.Parse("1 mV",out parsed) && Close(parsed,.001), "legacy voltage scale suffix remains a numeric multiplier");
        Check(!AppHarness.Parse("NaN a.u.",out parsed), "non-finite math scale is refused");
        var labels=AppHarness.Labels;
        Check(labels.Length>=13 && labels[9].Contains("display") && labels[10].Contains("display"), "legacy menu identifies display-scaled operators");
        Check(labels.Length>=13 && labels[11].Contains("/s") && labels[12].Contains("*s"), "new menu offers source-relative per-second and integral operators");

        var w=new SendHarness(); var card=new SendHarness.MathCardState { EvaluatedSamples=new[]{1.0,2.0}, Op=(MsoMathOp)11 };
        ClearSend(); w.Send(card);
        Check(ArbWaveEditorWindow.Created==0 && MessageBox.Calls==0 && w.StatusText.Text.Contains("sample rate"), "no capture never fabricates an Arb sample rate");
        bool allInvalidBlocked=true;
        foreach(double fs in new[]{double.NaN,double.PositiveInfinity,0.0,-1.0})
        {
            w._capture=new FakeCapture { SampleRateHz=fs }; ClearSend(); w.Send(card);
            allInvalidBlocked &= ArbWaveEditorWindow.Created==0 && MessageBox.Calls==0;
        }
        Check(allInvalidBlocked, "invalid sample rates refuse Arb transfer");
        w._capture=new FakeCapture { SampleRateHz=1234 }; ClearSend(); MessageBox.Choice=MessageBoxResult.No; w.Send(card);
        Check(MessageBox.Calls==1 && MessageBox.Last.Contains("interpret") && ArbWaveEditorWindow.Created==0, "cancelled unit reinterpretation never opens Arb");
        ClearSend(); w.Send(card);
        Check(MessageBox.Calls==1 && ArbWaveEditorWindow.Loaded==1 && Close(ArbWaveEditorWindow.LastRate,1234)
              && object.ReferenceEquals(ArbWaveEditorWindow.LastSamples,card.EvaluatedSamples), "explicit consent transfers exact samples at the captured rate");
        card.IsPeelerStage=true; ClearSend(); MessageBox.Choice=MessageBoxResult.No; w.Send(card);
        Check(MessageBox.Calls==1 && ArbWaveEditorWindow.Created==0, "Peeler stages require the same unit reinterpretation consent");
        ClearSend(); w.Send(null);
        Check(MessageBox.Calls==0 && ArbWaveEditorWindow.Created==0, "missing stage refuses without a dialog");
        Console.WriteLine("MSO MATH UI: {0} passed / {1} failed; extracted methods and fake controls only",passed,failed);
        Environment.Exit(failed==0?0:1);
    }
}
