using System;using System.IO;using Enf.OcsFFT.Core.Capture;
namespace Microsoft.Win32 {class OpenFileDialog{public string Title,Filter;public string FileName{get{return Program.path;}}public bool? ShowDialog(object o){return true;}}}
class RoutedEventArgs:EventArgs{}enum MessageBoxButton{OK}enum MessageBoxImage{Warning}static class MessageBox{public static void Show(object o,string s,string t,MessageBoxButton b,MessageBoxImage i){Console.WriteLine("DIALOG: "+s);}}
class Label{public string Text;}partial class Harness{double[] _fileSamples,_samples;double _fileSampleRateHz,_fs;string _fileSourceLabel,_sourceLabel;Label HintText=new Label();string FormatHz(double f){return f.ToString();}public void Open(){OnOpenCapture(null,new RoutedEventArgs());}public double[] Samples{get{return _fileSamples;}}public string Hint{get{return HintText.Text;}}}
class Program{public static string path;static void Save(string dir,string name,string unit,double scale){var c=new UnifiedCapture{SourceType="synthetic"};c.Analog.Add(new AnalogChannel{Name="CH1",Samples=new double[32],SampleRateHz=100,Unit=unit,ProbeScale=scale});for(int i=0;i<32;i++)c.Analog[0].Samples[i]=(i%2==0)?0:.2;path=Path.Combine(dir,name);CaptureFile.SaveUnified(path,c);}
 static int Main(string[] args){int fail=0;Action<bool,string> check=(ok,s)=>{Console.WriteLine((ok?"PASS ":"FAIL ")+s);if(!ok)fail++;};Save(args[0],"volts.enfcap","V",10);var v=new Harness();v.Open();double level=v.Samples==null?double.NaN:v.Samples[1];Save(args[0],"current.enfcap","A",1);var a=new Harness();a.Open();Console.WriteLine("probe x10 file level={0}, current-unit file accepted={1}",level,a.Samples!=null);
#if BASELINE
 check(Math.Abs(level-.2)<1e-12,"baseline ignores saved probe scale");check(a.Samples!=null,"baseline labels amperes as volts");
#else
 check(Math.Abs(level-2)<1e-12,"probe scale is applied before eye analysis");check(a.Samples==null,"non-voltage file is refused instead of labelled volts");
#endif
 return fail==0?0:1;}}
