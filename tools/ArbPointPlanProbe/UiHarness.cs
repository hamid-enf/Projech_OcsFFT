// Actual Arb Editor handlers compiled with tiny fake controls and real Core.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Units;
namespace Enf.OcsFFT.App.Services
{
 public static class BoardSession { public static CalTable Current=CalTable.CreateNominal(); public static CalTable ActiveCalibration {get{return Current.Clone();}} }
}
namespace Enf.OcsFFT.App.Views
{
 public sealed class RoutedEventArgs : EventArgs { }
 public sealed class TextBox { public string Text=""; }
 public sealed class TextBlock { public string Text=""; }
 public sealed class ComboBox { public int SelectedIndex; }
 public sealed class CheckBox { public bool? IsChecked; }
 public static class Log { public static void Info(string message){} }
 public sealed class ArbWaveEditorWindow
 {
  private sealed class ChannelState { public double[] Table; public string PinNote,PinVoltsNote; }
  private readonly ChannelState Active=new ChannelState(); private bool _editingB;
  private readonly TextBox HwTargetBox=new TextBox{Text="1000"},HwTimclkBox=new TextBox{Text="240000000"},HwVrefBox=new TextBox{Text="3.3"},PointsBox=new TextBox();
  private readonly TextBlock HintText=new TextBlock();private readonly ComboBox DacBitsBox=new ComboBox(),InterpolationCombo=new ComboBox();
  private readonly CheckBox DcShiftBox=new CheckBox();
  private bool NoTable(){return Active.Table==null||Active.Table.Length==0;}
  private double[] Effective(ChannelState ch){return ch.Table;}
  private bool TryGetSettings(out double fs,out int length){fs=48000;length=9;return true;}
  private void BuiltTable(double[] t,double fs,string src){Active.Table=t;}
  private string OutputLawNote(ChannelState ch){return "test";} private void RenderAll(){}
  public void Plan(double[] t,bool channelB,bool shift,int bits){Active.Table=t;_editingB=channelB;DcShiftBox.IsChecked=shift;DacBitsBox.SelectedIndex=bits;HintText.Text="";OnHardwarePlan(null,new RoutedEventArgs());}
  public void Build(string points,int mode){PointsBox.Text=points;InterpolationCombo.SelectedIndex=mode;HintText.Text="";OnBuildFromPoints(null,new RoutedEventArgs());}
  public double[] Table {get{return Active.Table;}} public string Hint {get{return HintText.Text;}}
  public string AuthoredRange(double[] values){return BuildAuthoredRangeNote(values);}
  // INSERT_REAL_HANDLERS
 }
}
internal static class UiProbe
{
 static int pass,fail;
 static void Check(string n,bool ok,string d=""){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n+" "+d);if(ok)pass++;else fail++;}
 static double[] Wave(){var t=new double[128];for(int i=0;i<t.Length;i++)t[i]=1.2+0.45*Math.Sin(2*Math.PI*i/32.0);return t;}
 static string Expected(double[] t,int ch,bool shift,int bits,out double offset)
 {
  LoopSeam.FirstReturnReport fr;var loop=LoopSeam.CutToFirstReturn(t,16,DacClock.NdtrMax,out fr);if(loop==null)throw new Exception("fixture has no cut");
  var cal=Enf.OcsFFT.App.Services.BoardSession.Current.FindDac(ch);double lo=double.PositiveInfinity,hi=double.NegativeInfinity;
  var comp=new double[loop.Length];for(int i=0;i<loop.Length;i++){comp[i]=(loop[i]-cal.OffsetVolts)/cal.GainTrim;lo=Math.Min(lo,comp[i]);hi=Math.Max(hi,comp[i]);}
  offset=shift?3.3/2-(lo+hi)/2:0;int levels=1<<bits,min=4095,max=0;
  foreach(double v in comp){double c=Math.Round((v+offset)/3.3*levels);if(c<0)c=0;if(c>levels-1)c=levels-1;int wire=(int)c<<(12-bits);min=Math.Min(min,wire);max=Math.Max(max,wire);}
  return "codes "+min.ToString(CultureInfo.InvariantCulture)+".."+max.ToString(CultureInfo.InvariantCulture);
 }
 public static int Main()
 {
  var cal=CalTable.CreateNominal();cal.UpsertDac(new DacChannelCal{ChannelIndex=0,GainTrim=0.8,OffsetVolts=0.15});cal.UpsertDac(new DacChannelCal{ChannelIndex=1,GainTrim=1.3,OffsetVolts=-0.10});Enf.OcsFFT.App.Services.BoardSession.Current=cal;
  var w=new Enf.OcsFFT.App.Views.ArbWaveEditorWindow();double[] original=Wave();double off;
  w.Plan(original,false,false,0);string expect=Expected(original,0,false,12,out off);
  Check("A preview uses A calibration before encoding",w.Hint.Contains(expect),"expected "+expect);
  Check("shift OFF is not claimed to be centered",w.Hint.Contains("DC shift OFF")&&!w.Hint.Contains("already centres"));
  Check("plan is clearly not a measured pin waveform",w.Hint.Contains("plan preview")&&w.Hint.Contains("not a pin measurement")&&w.Hint.Contains("ideal code-equivalent")&&w.Hint.Contains("before physical gain/offset"));
  Check("plan compares unchanged authored range with code-equivalent range",w.Hint.Contains("authored range 0.750..1.650 V")&&w.Hint.Contains("ideal code-equivalent"));
  var nonfinite=w.AuthoredRange(new[]{double.NaN,0.5,2.0,double.PositiveInfinity});
  Check("authored range explicitly counts nonfinite samples",nonfinite.Contains("0.500..2.000 V")&&nonfinite.Contains("non-finite samples: 2")&&w.AuthoredRange(new[]{double.NaN}).Contains("no finite samples"));
  w.Plan(original,true,true,1);expect=Expected(original,1,true,10,out off);
  Check("B preview uses B calibration and 10-bit code oracle",w.Hint.Contains(expect),"expected "+expect);
  Check("shift ON reports actual post-calibration offset",w.Hint.Contains("DC shift "+off.ToString("+0.###;-0.###",CultureInfo.InvariantCulture)+" V"));
  bool same=object.ReferenceEquals(original,w.Table);for(int i=0;i<original.Length;i++)same &= Math.Abs(original[i]-(1.2+0.45*Math.Sin(2*Math.PI*i/32.0)))<1e-14;
  Check("planning leaves authored array untouched",same);
  Enf.OcsFFT.App.Services.BoardSession.Current=CalTable.CreateNominal();var centered=new double[128];for(int i=0;i<centered.Length;i++)centered[i]=1.65+0.5*Math.Sin(2*Math.PI*i/32.0);
  w.Plan(centered,false,true,0);
  Check("enabled zero shift is distinguished from OFF",w.Hint.Contains("DC shift 0 V enabled"));
  w.Build("0, 0\n3, 6\n7, 8",3);
  Check("editor routes optional monotone cubic to actual builder",w.Table!=null&&w.Table.Length==9&&Math.Abs(w.Table[1]-2728.0/1071)<1e-10);
  Check("unequal endpoints explicitly warn of loop wrap jump",w.Hint.IndexOf("loop",StringComparison.OrdinalIgnoreCase)>=0&&w.Hint.Contains("jump"));
  w.Build("0, 0\n4, 4\n8, 0",2);
  Check("cosine smoothing is described and equal endpoints do not guarantee seamless slopes",w.Hint.Contains("cosine")&&w.Hint.Contains("slope"));
  w.Build("0, 0\n4, x\n8, 0",0);
  Check("invalid points still report the error",w.Hint.StartsWith("Points:",StringComparison.Ordinal));
  Console.WriteLine("ARB POINT/PLAN UI: "+pass+" passed / "+fail+" failed (fake controls, not WPF/device)");return fail==0?0:1;
 }
}
