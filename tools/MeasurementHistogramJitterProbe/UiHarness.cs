// Extracted real histogram/jitter format methods with fake canvas/text widgets.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
internal sealed class FakeCanvas {public readonly List<int> Children=new List<int>();}
internal sealed class FakeText {public string Text="";}
internal sealed class MeasurementHarness {
 private const int VerticalBins=4,HorizontalBins=4;
 private double[] _samples;
 private IeeePulseReport _ieee;
 private WaveHistogram _cachedVertHist,_cachedHorizHist;
 private bool _hasVertHist,_hasHorizHist;
 private readonly FakeCanvas VerticalCanvas=new FakeCanvas(),HorizontalCanvas=new FakeCanvas();
 private readonly FakeText VerticalStatsText=new FakeText(),HorizontalStatsText=new FakeText();
 private void DrawBars(FakeCanvas c,WaveHistogram h,bool vertical){c.Children.Add((int)h.TotalCount);}
 // INSERT_REAL_METHODS
 public void Update(double[] values,double[] periods,int a,int b){
  _samples=values;_ieee=new IeeePulseReport{Cycles=new List<IeeeCycleRecord>()};
  if(periods!=null)foreach(double x in periods)_ieee.Cycles.Add(new IeeeCycleRecord{PeriodSeconds=x});
  UpdateHistograms(a,b);
 }
 public string Vertical{get{return VerticalStatsText.Text;}}
 public string Horizontal{get{return HorizontalStatsText.Text;}}
 public bool HasVertical{get{return _hasVertHist;}}
 public bool HasHorizontal{get{return _hasHorizHist;}}
 public int VerticalDraws{get{return VerticalCanvas.Children.Count;}}
 public static string Jitter(IeeePulseReport r){return FormatJitterSummary(r);}
}
internal static class UiProgram {
 static int pass,fail;
 static void Check(string name,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;}
 public static int Main(){
  var w=new MeasurementHarness();var x=new[]{0.0,0.0,1.0,1.0,1.0,2.0};var p=new[]{1.0,1.0,2.0,2.0,2.0,3.0};w.Update(x,p,0,5);
  Check("vertical text uses sample population statistics and labels bin summaries",w.HasVertical&&w.Vertical.Contains("mean (samples) 0.8333")&&w.Vertical.Contains("σpop (samples) 0.6872")&&w.Vertical.Contains("mode (bins)")&&w.Vertical.Contains("median (bins)"));
  Check("horizontal text uses individual period population statistics",w.HasHorizontal&&w.Horizontal.Contains("mean (periods) 1.833 s")&&w.Horizontal.Contains("σpop (periods) 687.184 ms")&&w.Horizontal.Contains("mode (bins)"));
  w.Update(new[]{9.0,0.0,1.0,2.0,9.0},p,1,3);
  Check("histogram statistics respect the requested gate",w.Vertical.Contains("mean (samples) 1 V")&&w.Vertical.Contains("σpop (samples) 0.8165"));
  w.Update(x,null,0,5);Check("no periods clears only horizontal histogram",w.HasVertical&&!w.HasHorizontal&&w.Horizontal.Contains("no complete cycle"));
  w.Update(new[]{0.0,double.NaN,1.0},p,0,2);Check("invalid vertical data clears its canvas with refusal",!w.HasVertical&&w.VerticalDraws==0&&w.Vertical.Contains("histogram skipped"));
  var r=new IeeePulseReport{TieRmsSeconds=1,TiePpSeconds=2,TieResidualStdErrorSeconds=3,PeriodJitterRmsSeconds=4,C2CJitterRmsSeconds=5};string j=MeasurementHarness.Jitter(r);
  Check("jitter summary distinguishes RMS, OLS degrees and period population",j.Contains("TIE RMS (K edges) 1 s")&&j.Contains("OLS s (K-2 dof) 3 s")&&j.Contains("Period σpop (N cycles) 4 s")&&j.Contains("C2C RMS (N-1 differences) 5 s"));
  Console.WriteLine("MEASUREMENT HISTOGRAM UI: "+pass+" passed / "+fail+" failed (fake controls, not WPF/board)");return fail==0?0:1;
 }
}
