using System;
using Enf.OcsFFT.App.Views;
internal static class UiProgram
{
    static int pass,fail;
    static void Check(string name,bool ok) {Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;}
    static bool V(double[] x,params double[] y){if(x==null||x.Length!=y.Length)return false;for(int i=0;i<x.Length;i++)if(x[i]!=y[i])return false;return true;}
    static bool Has(string value,string text){return value!=null && value.Contains(text);}
    public static int Main()
    {
        var one=new SignalLabWindow();one.Setup(true,false,true,false);one.SelectView(2);
        Check("live single-to-math does not replace A or fabricate B",one.ChartViewCombo.SelectedIndex==0 && !one.HasPair && one.CountA==3 && one.CountB==0
            && V(one.PreviewChart.Lines[0],1,2,3) && Has(one.Status,"not part of this play"));
        var dual=new SignalLabWindow();dual.Setup(true,true,true,true);dual.SelectView(4);
        Check("real retained dual playback still projects all three",dual.HasPair && V(dual.PreviewChart.Lines[0],1,2,3)
            && V(dual.PreviewChart.Lines[1],10,20,30) && V(dual.PreviewChart.Lines[2],11,22,33));
        var retained=new SignalLabWindow();retained.Setup(false,false,true,false);retained.SelectView(2);
        Check("retained single play reports missing math without fake B",retained.CountB==0 && retained.PreviewChart.Lines[2]==null
            && Has(retained.PreviewStatus.Text,"unavailable"));
        var paired=new SignalLabWindow();paired.Setup(false,true,true,true);paired.SelectView(2);
        Check("retained dual play computes the real paired math",V(paired.PreviewChart.Lines[2],11,22,33));
        var xylive=new SignalLabWindow();xylive.Setup(true,false,true,false);xylive.ToggleXy();
        Check("XY cannot replace the single live source",!xylive.IsXy && !xylive.HasPair && xylive.CountB==0 && Has(xylive.Status,"stop"));
        var xyold=new SignalLabWindow();xyold.Setup(false,false,true,false);xyold.ToggleXy();
        Check("XY does not synthesize a played history",xyold.IsXy && xyold.CountB==0 && xyold.XyChart.A==null
            && xyold.PreviewCalls==0 && Has(xyold.PreviewStatus.Text,"No paired B history"));
        var xynew=new SignalLabWindow();xynew.Setup(false,false,false,false);xynew.ToggleXy();
        Check("recipe XY may request a fresh preview explicitly labelled recipe",xynew.PreviewCalls==1);
        var xyreal=new SignalLabWindow();xyreal.Setup(false,true,true,true);xyreal.ToggleXy();
        Check("XY retains both real arrays without regeneration",V(xyreal.XyChart.A,1,2,3) && V(xyreal.XyChart.B,10,20,30) && xyreal.PreviewCalls==0);
        Console.WriteLine("SIGNAL PAIR FAKE UI: "+pass+" passed / "+fail+" failed (actual extracted handlers; fake types, not WPF)");return fail==0?0:1;
    }
}
