// Production handler bodies inserted into this fake UI; no WPF or hardware.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.App.Views
{
    public sealed class RoutedEventArgs : EventArgs { }
    public sealed class TextBox { public string Text; }
    public sealed class TextBlock { public string Text=""; }
    public sealed class ComboBox { public int SelectedIndex; }
    public sealed class ArbWaveEditorWindow
    {
        private sealed class ChannelState { public double[] Table; public string LengthText="",SourceNote="authored"; }
        private readonly ChannelState Active=new ChannelState();
        private readonly TextBox ResampleBox=new TextBox(),SmoothWindowBox=new TextBox(),LengthBox=new TextBox();
        private readonly TextBlock HintText=new TextBlock();
        private readonly ComboBox BoundaryModeCombo=new ComboBox();
        public int UndoCount, RenderCount, UpdateCount; public double Rate=48000;
        private bool NoTable(){return Active.Table==null||Active.Table.Length==0;}
        private bool TryParseInt(string text,out int value){return int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out value);}
        private void PushUndo(string reason){UndoCount++;}
        private void RenderAll(){RenderCount++;}
        private void UpdateOpButtons(){UpdateCount++;}
        public void Set(double[] table,int boundary){Active.Table=table;Active.SourceNote="authored";BoundaryModeCombo.SelectedIndex=boundary;}
        public void Resample(string length){ResampleBox.Text=length;OnOpResample(null,new RoutedEventArgs());}
        public void Smooth(string window){SmoothWindowBox.Text=window;OnSmooth(null,new RoutedEventArgs());}
        public double[] Table {get{return Active.Table;}} public string Note {get{return Active.SourceNote;}}
        public string Hint {get{return HintText.Text;}} public string Length {get{return Active.LengthText;}} public string LengthField {get{return LengthBox.Text;}}
        // INSERT_REAL_HANDLERS
    }
}
internal static class UiProbe
{
    static int pass,fail;
    static void Check(string name,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;}
    static bool Eq(double[] a,double[] b){if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(Math.Abs(a[i]-b[i])>1e-10)return false;return true;}
    public static int Main()
    {
        var u=new Enf.OcsFFT.App.Views.ArbWaveEditorWindow();
        u.Set(new double[]{0,10},0);u.Resample("4");
        Check("UI periodic resample selects wrap interpolation",Eq(u.Table,new double[]{0,5,10,5})&&u.Note.Contains("loop")&&u.Length=="4");
        Check("UI refreshes length and enables undo after resample",u.LengthField=="4" && u.UpdateCount>0 && u.UndoCount==1);
        Check("UI warns loop length changes period at fixed sample rate",u.Hint.Contains("fixed sample rate")&&u.Hint.Contains("no anti-alias")&&u.Rate==48000);
        u.Set(new double[]{0,10},1);u.Resample("4");
        Check("UI one-shot resample preserves endpoints",Eq(u.Table,new double[]{0,10.0/3,20.0/3,10})&&u.Note.Contains("endpoints"));
        u.Set(new double[]{0,10,0,10},0);u.Smooth("3");
        Check("UI periodic smoothing wraps across seam",Eq(u.Table,new double[]{20.0/3,10.0/3,20.0/3,10.0/3})&&u.Note.Contains("loop"));
        Check("UI exposes even-window half-sample convention",u.Hint.Contains("half a sample left"));
        u.Set(new double[]{0,10,0,10},1);u.Smooth("3");
        Check("UI one-shot smoothing keeps partial edges",Eq(u.Table,new double[]{5,10.0/3,20.0/3,5})&&u.Note.Contains("partial edges"));
        int old=u.UndoCount;u.Set(new double[]{2,4},0);u.Resample("0");
        Check("invalid length does not mutate table or undo history",u.UndoCount==old&&Eq(u.Table,new double[]{2,4})&&u.Hint.Contains("Resample:"));
        old=u.UndoCount;u.Smooth("3");
        Check("oversized smooth is refused without undo",u.UndoCount==old&&Eq(u.Table,new double[]{2,4})&&u.Hint.Contains("window must"));
        Console.WriteLine("ARB UI ROUTING: "+pass+" passed / "+fail+" failed (fake controls, not WPF/device)");return fail==0?0:1;
    }
}
