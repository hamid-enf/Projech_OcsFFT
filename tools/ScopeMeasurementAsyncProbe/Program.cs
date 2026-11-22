using System;using System.Collections.Concurrent;using System.Collections.Generic;using System.Threading;
class TimeAlignment{} class ThresholdSet{} enum IeeeReferenceMode{Default}
class IeeePulseReport{public double MeanFrequencyHz;public int NonFiniteSamples;}
class IeeeSpectralReport{public bool IsValid;public double FundamentalHz;} class IeeeSineFitReport{} class IeeeDualChannelReport{}
class FakeDispatcher{public BlockingCollection<Action> q=new BlockingCollection<Action>();public void BeginInvoke(Action a){q.Add(a);}public void One(){Action a;if(!q.TryTake(out a,5000))throw new Exception("worker did not deliver");a();}}
static class IeeePulseMetrics{
 public static ManualResetEventSlim entered=new ManualResetEventSlim(),release=new ManualResetEventSlim();public static bool block,throwError;
 public static IeeePulseReport Analyze(double[] x,double r,ThresholdSet t,IeeeReferenceMode m){entered.Set();if(block&&!release.Wait(5000))throw new Exception("test timed out");if(throwError)throw new Exception("test failure");return new IeeePulseReport{MeanFrequencyHz=x[0]};}
 public static IeeePulseReport Analyze(double[] x,double r,int a,int b,ThresholdSet t,IeeeReferenceMode m){return Analyze(x,r,t,m);}
 public static IeeeSpectralReport AnalyzeSpectralQuality(double[] x,double r){return new IeeeSpectralReport();}
 public static IeeeSpectralReport AnalyzeSpectralQuality(double[] x,double r,int a,int b){return new IeeeSpectralReport();}
 public static IeeeSineFitReport AnalyzeSineFit(double[] x,double r,int a,int b,double h){return new IeeeSineFitReport();}
 public static IeeeDualChannelReport AnalyzeDualChannel(double[] a,double[] b,double r,int i,int j,double h,TimeAlignment z){return new IeeeDualChannelReport();}
 public static void Reset(){entered.Reset();release.Reset();block=false;throwError=false;}
}
class RoutedEventArgs:EventArgs{} enum MessageBoxButton{OK} enum MessageBoxImage{Information} static class MessageBox{public static void Show(object owner,string text,string title,MessageBoxButton button,MessageBoxImage image){}}
class CheckBox{public bool? IsChecked=true;}class Label{public string Text="";}
partial class Harness{
 bool _liveMeasuring=true,_measureBusy;int _measureGeneration;long _measureDropped;string _measureDropNote="";
 int _autoLogGeneration=-1;double[] _autoLogSamples; double[] _pendingStatsRawSamples;long _statisticsResetEpoch;
 double[] _samples={2,2,2,2},_rawSamples={2,2,2,2},_refSamples;TimeAlignment _refAlignment;double _sampleRateHz=10;ThresholdSet _thresholds;
 IeeePulseReport _ieee=new IeeePulseReport{MeanFrequencyHz=1};IeeeSpectralReport _spectral;IeeeSineFitReport _sineFit;IeeeDualChannelReport _dualChannel;
 FakeDispatcher Dispatcher=new FakeDispatcher();CheckBox AutoLogOnCaptureCheck=new CheckBox();Label StatusText=new Label();public List<double> logs=new List<double>();public int captures;
 void ResolveGateSampleSpan(out int a,out int b){a=0;b=_samples.Length-1;}IeeeReferenceMode SelectedReferenceMode(){return IeeeReferenceMode.Default;}bool ObserveStatisticsContext(int a,int b,IeeeReferenceMode c){return false;}
 void ExecuteSingleCapture(bool preserveZoomOnLive,bool interactiveErrors){captures++;}void AppendCurrentMeasurementsToLog(bool showErrorDialog){logs.Add(_ieee.MeanFrequencyHz);}
 void UpdateWaveformGuides(){}void UpdateLeftMeasurements(IeeePulseReport a,IeeeSpectralReport b){}void UpdateRainflow(int a,int b){}void UpdateHistograms(int a,int b){}void AccumulateCaptureStatistics(){}void UpdateCaptureStatsCard(){}void RefreshLogReadout(){}void UpdateTrend(){}
 public void Start(){RefreshMeasurementsOnly(true);MaybeAutoLog();}public void Refresh(){RefreshMeasurementsOnly();}public void NewSamples(double v){_samples=new[]{v,v,v,v};}
 public void Manual(){OnLog(null,new RoutedEventArgs());}public void Tick(){OnLiveMeasureTick(null,EventArgs.Empty);}public void Deliver(){Dispatcher.One();}public bool Busy{get{return _measureBusy;}}public string Status{get{return StatusText.Text;}}
}
class Program{
 static int errors;static void Check(bool b,string n){Console.WriteLine((b?"PASS ":"FAIL ")+n);if(!b)errors++;}
 static void Main(){IeeePulseMetrics.Reset();IeeePulseMetrics.block=true;var h=new Harness();h.Start();if(!IeeePulseMetrics.entered.Wait(5000))throw new Exception("worker did not start");h.Tick();h.Manual();
#if BASELINE
 Check(h.logs.Count==2&&h.logs[0]==1&&h.logs[1]==1,"baseline auto and manual log previous report before current analysis finishes");Check(h.captures==1,"baseline live tick launches another capture while worker busy");
#else
 Check(h.logs.Count==0,"auto-log waits for current report");Check(h.captures==0,"busy live tick is skipped");
#endif
 IeeePulseMetrics.release.Set();h.Deliver();
#if !BASELINE
 Check(h.logs.Count==1&&h.logs[0]==2&&!h.Busy,"current capture report is logged once after delivery");
 // Refreshing settings on the same capture transfers its pending log.
 IeeePulseMetrics.Reset();IeeePulseMetrics.block=true;var h2=new Harness();h2.Start();if(!IeeePulseMetrics.entered.Wait(5000))throw new Exception("first worker did not start");h2.Refresh();IeeePulseMetrics.release.Set();h2.Deliver();h2.Deliver();Check(h2.logs.Count==1&&h2.logs[0]==2,"settings supersession logs only the current generation once");
 IeeePulseMetrics.Reset();IeeePulseMetrics.block=true;var replacement=new Harness();replacement.Start();if(!IeeePulseMetrics.entered.Wait(5000))throw new Exception("replacement worker did not start");replacement.NewSamples(3);replacement.Start();IeeePulseMetrics.release.Set();replacement.Deliver();replacement.Deliver();Check(replacement.logs.Count==1&&replacement.logs[0]==3,"new capture cancels prior pending log and logs only its own report");
 IeeePulseMetrics.Reset();IeeePulseMetrics.throwError=true;var h3=new Harness();h3.Start();h3.Deliver();Check(!h3.Busy&&h3.logs.Count==0&&h3.Status.Contains("test failure"),"worker failure clears busy state and refuses stale logging");
#endif
 Environment.ExitCode=errors==0?0:1;}
}
