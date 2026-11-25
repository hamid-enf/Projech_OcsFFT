// Actual Logic Analyzer export handler bodies compiled with fake controls/dialogs.
using System;
using System.IO;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Devices;
namespace System.Windows {
 public class RoutedEventArgs:EventArgs{}
 public enum MessageBoxButton {OK}
 public enum MessageBoxImage {Warning}
 public static class MessageBox {public static string Last;public static void Show(object w,string message,string title,MessageBoxButton b,MessageBoxImage i){Last=message;}}
}
namespace System.Windows.Input {
 [Flags] public enum ModifierKeys {None=0,Shift=1}
 public static class Keyboard {public static ModifierKeys Modifiers;}
}
namespace Microsoft.Win32 {
 public class SaveFileDialog {
  public static string NextPath;public static bool Accepted=true;public static int Opens;
  public string Title,Filter,FileName;
  public bool? ShowDialog(object owner){Opens++;if(Accepted)FileName=NextPath;return Accepted;}
 }
}
namespace Enf.OcsFFT.App.Views {
 using System.Windows;
 using System.Windows.Input;
 class FakeText {public string Text="";}
 internal class LogicAnalyzerWindow {
  private LogicCapture _capture; private readonly FakeText HintText=new FakeText();
  private bool[] LaneVisibility(){return new[]{true,false};}
  private DeviceCapabilities CurrentBoardCapabilities(){return null;}
  public string Hint{get{return HintText.Text;}}
  public void ExportCsv(LogicCapture c,string path,bool grid){_capture=c;Microsoft.Win32.SaveFileDialog.NextPath=path;Keyboard.Modifiers=grid?ModifierKeys.Shift:ModifierKeys.None;OnExportRecordCsv(null,new RoutedEventArgs());}
  public void ExportVcd(LogicCapture c,string path){_capture=c;Microsoft.Win32.SaveFileDialog.NextPath=path;OnExportVcd(null,new RoutedEventArgs());}
  // INSERT_REAL_HANDLERS
 }
}
internal static class UiProgram {
 static int pass,fail;
 static void Check(string name,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;}
 public static int Main(string[] args){
  string dir=args[0];Directory.CreateDirectory(dir);string csv=Path.Combine(dir,"ui.csv"),vcd=Path.Combine(dir,"ui.vcd");
  var w=new Enf.OcsFFT.App.Views.LogicAnalyzerWindow();int before=Microsoft.Win32.SaveFileDialog.Opens;w.ExportCsv(null,csv,false);
  Check("no capture reports refusal before opening a dialog",w.Hint.Contains("capture first")&&before==Microsoft.Win32.SaveFileDialog.Opens);
  var c=new LogicCapture(new uint[]{0,0,1,3,2,2,0},1000000,2){SegmentStarts=new[]{3,5}};
  w.ExportCsv(c,csv,false);string ct=File.ReadAllText(csv);
  Check("CSV handler saves selected displayed lanes and gap indices",ct.Contains("ENF discontinuity before retained sample=3")&&!ct.Contains(",D1")&&w.Hint.Contains("known segment start")&&w.Hint.Contains("Known boundaries")&&w.Hint.Contains("not saved with real duration"));
  w.ExportCsv(c,csv,true);ct=File.ReadAllText(csv);
  Check("Shift handler chooses uniform grid and names downsampling",ct.Contains("uniform grid")&&w.Hint.Contains("downsampled uniform grid"));
  w.ExportVcd(c,vcd);string vt=File.ReadAllText(vcd);
  Check("VCD handler saves unknown intervals and warns compressed time",vt.Contains("x!")&&vt.Contains("ENF segment_start=3")&&w.Hint.Contains("X marks unknown intervals")&&w.Hint.Contains("not saved with real duration"));
  File.WriteAllText(vcd,"KEEP");System.Windows.MessageBox.Last=null;w.ExportVcd(new LogicCapture(new uint[]{0,1},2e12,2),vcd);
  Check("VCD handler exposes a timing refusal without truncating the file",File.ReadAllText(vcd)=="KEEP"&&System.Windows.MessageBox.Last!=null);
  Microsoft.Win32.SaveFileDialog.Accepted=false;File.WriteAllText(csv,"KEEP");w.ExportCsv(c,csv,false);Microsoft.Win32.SaveFileDialog.Accepted=true;
  Check("cancelled dialog does not write",File.ReadAllText(csv)=="KEEP");
  Console.WriteLine("LOGIC EXPORT UI: "+pass+" passed / "+fail+" failed (fake controls, not WPF/board)");return fail==0?0:1;
 }
}
