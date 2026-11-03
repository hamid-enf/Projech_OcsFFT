// Minimal fake UI to execute selected actual SignalLabWindow methods, not WPF.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.App.Views
{
    public sealed class RoutedEventArgs : EventArgs { }
    public sealed class SelectionChangedEventArgs : EventArgs { }
    public sealed class FakeCombo
    {
        int value; public Action Changed;
        public int SelectedIndex { get { return value; } set { if(this.value==value)return;this.value=value;if(Changed!=null)Changed(); } }
    }
    public sealed class FakeCheck { public bool? IsChecked; }
    public sealed class FakeText { public string Text; }
    public sealed class FakeProfile { public int ScopeMaxPointsPerRender = 1000; }
    public sealed class FakeChart
    {
        public readonly double[][] Lines = new double[3][];
        public void SetLineData(int i,double[] a,double rate,int cap) { Lines[i]=a; }
        public void ClearLine(int i) { Lines[i]=null; }
        public void BeginStream(int cap) { for(int i=0;i<3;i++) Lines[i]=null; }
        public void AppendStream(int i,double[] a,double rate) { Lines[i]=a; }
        public void ZoomExtents() { }
    }
    public sealed class FakeXy
    {
        public double[] A,B; public void BeginTrail(int n) { A=B=null; }
        public void AppendTrail(double[] a,double[] b) { A=a;B=b; }
        public void SetTrace(double[] a,double[] b,int cap) { A=a;B=b; }
        public void ClearTrace() { A=B=null; }
    }
    internal sealed class FakeSource : ISampleSource
    {
        readonly double start; public double SampleRateHz {get{return 64;}}
        public long SamplesEmitted {get;private set;}
        public FakeSource(double start) { this.start=start; }
        public double[] Generate(int n) { var r=new double[n];for(int i=0;i<n;i++)r[i]=start+SamplesEmitted+i;SamplesEmitted+=n;return r; }
        public void Reset() { SamplesEmitted=0; }
    }
    // Only legacy extracted methods refer here. It returns intentionally
    // freshly synthesized B; the tests must detect the old fabrication.
    internal static class SignalFactory
    {
        public static ISampleSource Create(SignalRecipe r) { return new FakeSource(99); }
        public static DualChannelSource CreatePair(SignalRecipe r) { return Pair(); }
        public static DualChannelSource Pair() { return new DualChannelSource(new FakeSource(1),new FakeSource(10),0); }
    }
    public partial class SignalLabWindow
    {
        readonly FakeProfile _profile=new FakeProfile();
        readonly List<double> _retainedPlayA=new List<double>();
        readonly List<double> _retainedPlayB=new List<double>();
        double _retainedPlayRateHz=64; int _retainedPlayCap=4096; long _playedTotalSamples;
        bool _playing, _xyMode; bool _playPairSum = false; string _previewShows;
        DualChannelSource _playPair;
        public readonly FakeChart PreviewChart=new FakeChart();
        public readonly FakeXy XyChart=new FakeXy();
        public readonly FakeCombo ChartViewCombo=new FakeCombo(), VdivCombo=new FakeCombo();
        public readonly FakeCheck ChanBSumCheck=new FakeCheck();
        public readonly FakeText PreviewStatus=new FakeText();
        public string Status; public int PreviewCalls; public bool LegendA,LegendB,LegendMath;
        public SignalLabWindow() { ChartViewCombo.Changed=()=>OnChartViewModeChanged(this,new SelectionChangedEventArgs()); }
        void UpdateStatus(string s) { Status=s; }
        void ShowChannelLegend(bool a,bool b,bool m) { LegendA=a;LegendB=b;LegendMath=m; }
        void SetDisplayMode(bool xy) { _xyMode=xy; }
        void EnableChannelBSilently() { }
        void OnPreview(object sender,RoutedEventArgs e) { PreviewCalls++; _previewShows="recipe"; }
        void AdvanceLivePlayViewport(int n,double rate) { _playedTotalSamples+=n; }
        SignalLabMathOp SelectedMathOp() { return SignalLabMathOp.Sum; }
        static string MathOpShortName(SignalLabMathOp op) { return "A+B"; }
        int SelectedChartViewIndex() { return ChartViewCombo.SelectedIndex; }
        SignalRecipe BuildRecipe(out string error) { error=null; return new SignalRecipe { ChannelB=new SignalRecipe() }; }
        public void Setup(bool playing, bool pair, bool played, bool hasB)
        {
            _playing=playing; _playPair=pair ? SignalFactory.Pair() : null;
            _previewShows=played ? "played" : "recipe";
            _retainedPlayA.AddRange(new double[]{1,2,3});
            if(hasB) _retainedPlayB.AddRange(new double[]{10,20,30});
        }
        public void SelectView(int view) { ChartViewCombo.SelectedIndex=view; }
        public void RenderRetained() { RenderRetainedPlayedFrame(); }
        public void ToggleXy() { OnXyToggle(this,new RoutedEventArgs()); }
        public bool HasPair {get{return _playPair!=null;}}
        public bool IsXy {get{return _xyMode;}}
        public int CountA {get{return _retainedPlayA.Count;}}
        public int CountB {get{return _retainedPlayB.Count;}}
    }
}
