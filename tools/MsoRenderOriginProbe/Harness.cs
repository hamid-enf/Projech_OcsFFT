// Extract actual methods from the MSO view. All chart/UI/preview objects are fake.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Units;
internal enum MessageBoxButton { OK }
internal enum MessageBoxImage { Information }
internal static class MessageBox
{
    public static string LastText;
    public static void Show(object owner,string text,string title,MessageBoxButton button,MessageBoxImage image) { LastText=text; }
}
internal sealed class RoutedEventArgs : EventArgs { }
internal sealed class FakeText { public string Text = ""; }
internal sealed class FakeCombo { public int SelectedIndex=0; }
internal static class MsoUnifiedChart { public const int AnalogCount=4; }
internal sealed class FakeChart
{
    public double[][] Analog; public uint[] Digital; public int Draws;
    public void SetAnalogData(double[][] channels,double rate,double skew) { Analog=channels; }
    public void SetDigitalData(uint[] words,double rate,int seg,int off) { Digital=words; }
    public void RenderCapture(bool fit) { Draws++; }
    public bool TryGetVisibleXRange(out double min,out double max) { min=0; max=.001; return true; }
}
internal sealed class NativeTimeSnapshot { public int FirstSampleIndex=0,SampleCount=4; }
internal sealed class NativeDigitalSnapshot { public int FirstSampleIndex=0,SampleCount=4; }
internal static class NativeMsoSlice
{
    public static int AnalogCalls, DigitalCalls;
    public static NativeTimeSnapshot FromVisibleAnalog(double[][] data,double rate,int seg,double min,double max)
    { AnalogCalls++; return new NativeTimeSnapshot(); }
    public static NativeDigitalSnapshot FromVisibleDigital(uint[] data,double rate,int lanes,int seg,double min,double max)
    { DigitalCalls++; return new NativeDigitalSnapshot(); }
}
internal sealed class NativeTimePreviewWindow
{
    public object Owner;
    public NativeTimePreviewWindow(NativeTimeSnapshot snapshot,string title,string description) { }
    public void Show() { }
}
internal sealed class NativeDigitalPreviewWindow
{
    public object Owner;
    public NativeDigitalPreviewWindow(NativeDigitalSnapshot snapshot,string description) { }
    public void Show() { }
}
internal sealed class Harness
{
    internal MixedCapture _capture; internal FakeChart MsoChart=new FakeChart();
    internal readonly FakeText StatusText=new FakeText(), CorrelationText=new FakeText();
    internal readonly FakeCombo CorrAnalogCombo=new FakeCombo(), CorrLaneCombo=new FakeCombo(), CorrEdgeCombo=new FakeCombo();
    internal int _captureSegmentLen=0; internal string _sourceNote="";
    private DeviceCapabilities CurrentBoardCapabilities() { return null; }
    private void ReevaluateAllMathCards() { }
    private void UpdateCursorDockReadout() { }
    private void UpdateDepthSummary() { }
    // INSERT_METHODS
    internal void Draw() { Render(false); }
    internal void Correlate() { UpdateCorrelationBar(); }
    internal int LaneLimit() { return ActiveDigitalLaneLimit(); }
    internal void PreviewAnalog() { OnNativeMsoAnalogPreview(null,new RoutedEventArgs()); }
    internal void PreviewDigital() { OnNativeMsoDigitalPreview(null,new RoutedEventArgs()); }
}
internal static class Program
{
    private static int pass,fail;
    private static void Check(string name,bool ok) { Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name); if(ok)pass++;else fail++; }
    private static void MainTests()
    {
        string note; var a=new double[64]; var d=new uint[64];
        for(int i=0;i<a.Length;i++){a[i]=Math.Sin(i*Math.PI/4); d[i]=(uint)(i%2);}
        var h=new Harness();
        h._capture=MixedCapture.AlignStreams(new[]{a},64000,d,64000,1,64,out note); h._sourceNote=note;
        h.Draw(); h.Correlate();
        Check("paired analog and digital are both sent to chart",h.MsoChart.Analog[0]!=null && h.MsoChart.Digital!=null);
        Check("paired view retains both domain statistics",h.CorrelationText.Text.Contains("CH1:") && h.CorrelationText.Text.Contains("duty"));
        h._capture=MixedCapture.AlignStreams(null,0,d,64000,1,64,out note);h._sourceNote=note;h.Draw();h.Correlate();
        Check("digital-only view clears old analog data",h.MsoChart.Analog[0]==null && h.MsoChart.Digital!=null);
        Check("digital-only status says zero analog channels",h.StatusText.Text.Contains("0 analog + 1 stored digital"));
        Check("digital-only correlation labels CH1 not active and retains digital duty",h.CorrelationText.Text.Contains("not active") && h.CorrelationText.Text.Contains("duty"));
        NativeMsoSlice.AnalogCalls=0; MessageBox.LastText=null;h.PreviewAnalog();
        Check("native analog preview refuses generated monitor",NativeMsoSlice.AnalogCalls==0 && MessageBox.LastText.Contains("derived"));
        NativeMsoSlice.DigitalCalls=0;h.PreviewDigital();
        Check("native digital preview accepts supplied digital domain",NativeMsoSlice.DigitalCalls==1);
        h._capture=MixedCapture.AlignStreams(new[]{a},64000,null,0,0,64,out note);h._sourceNote=note;h.Draw();h.Correlate();
        Check("analog-only view clears old digital data",h.MsoChart.Analog[0]!=null && h.MsoChart.Digital==null);
        Check("analog-only status says zero digital lanes",h.StatusText.Text.Contains("1 analog + 0 stored digital"));
        Check("automatic comparator has zero available LA lanes",h.LaneLimit()==0);
        Check("analog-only correlation keeps analog but no digital duty",h.CorrelationText.Text.Contains("CH1:") && !h.CorrelationText.Text.Contains("duty"));
        NativeMsoSlice.DigitalCalls=0;MessageBox.LastText=null;h.PreviewDigital();
        Check("native digital preview refuses generated comparator",NativeMsoSlice.DigitalCalls==0 && MessageBox.LastText.Contains("derived"));
        NativeMsoSlice.AnalogCalls=0;h.PreviewAnalog();
        Check("native analog preview accepts supplied analog domain",NativeMsoSlice.AnalogCalls==1);
        h._capture=MixedDemo.Generate(64000,64);h._sourceNote="synthetic demo";h.Draw();
        Check("explicit synthetic demo remains visible and named",h.MsoChart.Analog[0]!=null && h.MsoChart.Digital!=null && h.StatusText.Text.Contains("synthetic demo"));
        h._capture=MixedCapture.AlignStreams(new[]{a},64000,d,64000,16,64,out note);
        Check("unknown board profile does not expose disconnected Port D",h.LaneLimit()<=7);
        Console.WriteLine("MSO RENDER ORIGIN: "+pass+" passed / "+fail+" failed; fake UI/preview only");
    }
    public static int Main() {try { MainTests(); } catch(Exception e) {fail++;Console.WriteLine("[ERROR] "+e);} return fail==0?0:1;}
}
