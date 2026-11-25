// Actual Scope DeepRow and ShowDeepResult extracted with fake controls.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
internal sealed class FakeText { public string Text=""; }
internal sealed class FakeList { public object ItemsSource; }
internal sealed class ScopeHarness
{
    private readonly FakeText DeepMeasureSummary=new FakeText();
    private readonly FakeList DeepMeasureList=new FakeList();
    private static string FormatFrequency(double x){return x.ToString("0.000",CultureInfo.InvariantCulture)+"Hz";}
    private static string FormatCursorSeconds(double x){return x.ToString("0.000",CultureInfo.InvariantCulture)+"s";}
    // INSERT_REAL_METHODS
    public void Show(DeepMeasureResult r){ShowDeepResult(r,0,"synthetic",100);}
    public string Text {get{return DeepMeasureSummary.Text;}}
    public int Count {get{var rows=DeepMeasureList.ItemsSource as List<DeepRow>;return rows==null?0:rows.Count;}}
    public string Frequency(int i){return ((List<DeepRow>)DeepMeasureList.ItemsSource)[i].Freq;}
    public string Period(int i){return ((List<DeepRow>)DeepMeasureList.ItemsSource)[i].Period;}
    public string Duty(int i){return ((List<DeepRow>)DeepMeasureList.ItemsSource)[i].Duty;}
}
internal static class UiProgram
{
    static int pass,fail;
    static void Check(string n,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
    static int Main()
    {
        var x=new double[]{1,1,0,0,1,1,0,0,1,1,0,0,1};var w=new ScopeHarness();
        w.Show(DeepMeasure.Analyze(x,8));
        Check("born-high row marks frequency, period and legacy duty as fallback",w.Count==3&&w.Frequency(0).StartsWith("*")&&w.Period(0).StartsWith("*")&&w.Duty(0).StartsWith("*"));
        Check("observed midpoint row shows interpolated frequency, period and duty",w.Count==3&&w.Frequency(1)=="~2.000Hz"&&w.Period(1)=="~0.500s"&&w.Duty(1)=="~50.000%");
        Check("summary keeps legacy and refined means separate and counts observed cycles",w.Text.Contains("f(stamp) 2.000Hz")&&w.Text.Contains("duty(legacy)")&&w.Text.Contains("~f 2.000Hz (2/3)")&&w.Text.Contains("~duty 50.000% (2/3)"));
        w.Show(DeepMeasure.Analyze(x,8,new[]{4}));
        Check("seam summary and seam-anchor fallback are visible",w.Text.Contains("1 seam(s)")&&w.Count==2&&w.Frequency(0).StartsWith("*")&&w.Frequency(1).StartsWith("~"));
        var many=new DeepMeasureResult{CycleCount=1005,Cycles=new List<DeepCycle>()};
        for(int i=0;i<1005;i++)many.Cycles.Add(new DeepCycle{FrequencyHz=2,PeriodSeconds=.5,Duty=.5,RefinedFrequencyHz=i%2==0?3:(double?)null,RefinedPeriodSeconds=i%2==0?.333333:(double?)null,RefinedDuty=i%2==0?.4:(double?)null});
        w.Show(many);Check("summary counts all 1005 cycles but table remains capped",w.Count==1000&&w.Text.Contains("503/1005")&&w.Text.Contains("showing first 1,000 of 1,005"));
        var none=new DeepMeasureResult{CycleCount=1,Cycles=new List<DeepCycle>{new DeepCycle{FrequencyHz=2,PeriodSeconds=.5}}};
        w.Show(none);Check("no observed edges produce dash and zero refined count",w.Text.Contains("~f — (0/1)")&&w.Text.Contains("~duty — (0/1)")&&w.Duty(0)=="—");
        w.Show(new DeepMeasureResult{Cycles=new List<DeepCycle>()});Check("no complete cycles clears previous rows",w.Count==0&&w.Text.Contains("no complete cycles"));
        Console.WriteLine("DEEP MEASURE UI: "+pass+" passed / "+fail+" failed (fake controls, not WPF/board)");return fail==0?0:1;
    }
}
