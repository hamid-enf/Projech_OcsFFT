using System;
using System.Collections.Generic;
using System.ComponentModel;
namespace System.Windows
{
    public class RoutedEventArgs : EventArgs {}
    public enum VerticalAlignment { Center }
    public static class Clipboard {public static string LastText;public static void SetText(string text){LastText=text;}}
    public struct Thickness { public Thickness(double all){} public Thickness(double l,double t,double r,double b){} }
    public class Window
    {
        public string Title;public double Width,Height,MinWidth,MinHeight;public object Content;public Window Owner;
        public event CancelEventHandler Closing;public void Close(){if(Closing!=null)Closing(this,new CancelEventArgs());}public void Show(){}
    }
}
namespace System.Windows.Media { }
namespace System.Windows.Controls
{
    using System.Windows;
    public class UIElementCollection:List<object>{}
    public enum Dock { Top,Bottom }
    public class DockPanel {public Thickness Margin;public UIElementCollection Children=new UIElementCollection();public static void SetDock(object o,Dock d){}}
    public class WrapPanel {public Thickness Margin;public UIElementCollection Children=new UIElementCollection();}
    public class ComboBox {public List<object> Items=new List<object>();public int SelectedIndex;public double Width;public bool IsEnabled=true;}
    public class TextBox {public string Text;public double Width;public bool IsEnabled=true;}
    public class CheckBox {
        public object Content;public VerticalAlignment VerticalAlignment;public bool IsEnabled=true;
        public event EventHandler<RoutedEventArgs> Checked,Unchecked;
        private bool? _checked;
        public bool? IsChecked {get{return _checked;} set {if(_checked==value)return;_checked=value;if(value==true){if(Checked!=null)Checked(this,new RoutedEventArgs());}else {if(Unchecked!=null)Unchecked(this,new RoutedEventArgs());}}}
    }
    public class Button {public object Content;public Thickness Margin,Padding;public bool IsEnabled;public event EventHandler<RoutedEventArgs> Click;}
    public enum TextWrapping { Wrap }
    public class TextBlock {public string Text;public Thickness Margin;public TextWrapping TextWrapping;public VerticalAlignment VerticalAlignment;}
}
namespace System.Windows.Threading
{
    public class DispatcherTimer {public TimeSpan Interval;public event EventHandler Tick;public void Start(){}public void Stop(){}}
}
namespace Microsoft.Win32
{
    public class SaveFileDialog {public string Title,Filter,DefaultExt,FileName;public bool OverwritePrompt,AddExtension;public bool? ShowDialog(System.Windows.Window owner){return false;}}
    public class OpenFileDialog {public string Title,Filter,FileName;public bool CheckFileExists;public bool? ShowDialog(System.Windows.Window owner){return false;}}
}
namespace Enf.OcsFFT.App.Controls
{
    using Enf.OcsFFT.Core.Acquisition.V2;
    public sealed class NativeScopeChart
    {
        public const int LineCount=7;
        private readonly RawRenderTimingV2 _timing=new RawRenderTimingV2(System.Diagnostics.Stopwatch.Frequency);
        public void ResetRawRenderTiming(){_timing.Reset();}public void CancelRawRenderTiming(){_timing.Cancel();}public RawRenderTimingSnapshotV2 GetRawRenderTiming(){return _timing.Snapshot();}
        public int ApplyCalls,ClearCalls,XyCalls,MathCalls;public bool MathVisible,Ch0Visible,Ch1Visible,Ch2Visible;public double[] LastDivs,LastPositions,LastXyX,LastXyY;public bool TriggerVisible;public double TriggerTime;public string TriggerLabel;public int LastChannels,LastCount;public long LastSpan;public double LastDiv;public ulong LastAnchor;
        public void SetYRange(double a,double b){}public void SetXRange(double a,double b){}public void SetAxisStyle(string x,string y,Enf.OcsFFT.Charting.Views.AxisTickStyle a,Enf.OcsFFT.Charting.Views.AxisTickStyle b){}public void SetLiveXyData(int line,double[] x,double[] y){if(line==3)System.Threading.Interlocked.Increment(ref MathCalls);else {LastXyX=(double[])x.Clone();LastXyY=(double[])y.Clone();System.Threading.Interlocked.Increment(ref XyCalls);}}public int TakeRenderCount(){return 0;}public double TakeDrawMaxMs(){return 0;}
        public void SetTriggerTimeGuide(bool visible,double seconds,string label){TriggerVisible=visible;TriggerTime=seconds;TriggerLabel=label;}
        public void SetLineStroke(int line,byte r,byte g,byte b,double thickness,double[] dash){}
        public void SetLineVisible(int line,bool visible){if(line==3)MathVisible=visible;if(line==0)Ch0Visible=visible;if(line==1)Ch1Visible=visible;if(line==2)Ch2Visible=visible;}public void ClearLine(int line){System.Threading.Interlocked.Increment(ref ClearCalls);}
        public bool TryApplyRawDisplayFrame(IRawDisplayFrameV2 frame,int[] lines,double[] slope,double[] offset,double[] div,double[] pos,ulong anchor,double time,double dt)
        {LastChannels=lines.Length;LastCount=frame.Count;LastDiv=div[0];LastDivs=(double[])div.Clone();LastPositions=(double[])pos.Clone();LastAnchor=anchor;LastSpan=(long)(frame.Buckets[0][frame.Count-1].End-frame.Buckets[0][0].First);System.Threading.Interlocked.Increment(ref ApplyCalls);_timing.Handoff(System.Diagnostics.Stopwatch.GetTimestamp());return true;}
    }
}

namespace Enf.OcsFFT.Charting.Views { public enum AxisTickStyle { Plain, Si } }
namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeFftChart
    {
        public double Height;public int SetCalls;public double[] LastData;
        public void SetLineStroke(int line,byte r,byte g,byte b,double thickness,double[] dash){}
        public void SetAxisStyle(string x,string y,Enf.OcsFFT.Charting.Views.AxisTickStyle a,Enf.OcsFFT.Charting.Views.AxisTickStyle b){}
        public void SetAxisAutoRange(bool x,bool y){}
        public void SetLineData(int line,double[] data,double sampleRate,int maxPoints){LastData=data;System.Threading.Interlocked.Increment(ref SetCalls);}
        public void ClearLine(int line){LastData=null;}
    }
}
