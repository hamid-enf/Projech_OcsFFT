// Test-only stand-in for the generated XAML fields and the uncompiled rest of
// SignalLab. The actual recipe-preview body is linked from product source.
// No real Core generation, SciChart, XAML, WPF runtime or hardware is executed.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class SignalLabFakeProfile { public int ScopeMaxPointsPerRender = 2048; }
    internal sealed class SignalLabFakeXy
    {
        public int Calls;
        public void SetTrace(double[] a, double[] b, int maxPoints) { Calls++; }
    }

    public partial class SignalLabWindow : Window
    {
        private readonly SignalLabFakeProfile _profile = new SignalLabFakeProfile();
        private readonly List<double> _retainedPlayA = new List<double>();
        private readonly List<double> _retainedPlayB = new List<double>();
        private double _retainedPlayRateHz;
        private bool _playing, _xyMode;
        private string _previewShows;
        private readonly CheckBox ChanBEnable = new CheckBox();
        private readonly CheckBox SeamlessLoopCheck = new CheckBox();
        private readonly ComboBox VdivCombo = new ComboBox();
        private readonly TextBlock PreviewStatus = new TextBlock();
        private readonly SignalLabFakeXy XyChart = new SignalLabFakeXy();
        internal readonly Enf.OcsFFT.Charting.Views.SimpleLineChart PreviewChart = new Enf.OcsFFT.Charting.Views.SimpleLineChart();
        internal SignalRecipe FakeRecipe { get; set; }
        internal SignalRecipe FakeRebuiltRecipe { get; set; }
        internal string FakeBuildError { get; set; }
        internal string FakeStatus { get; set; }
        internal int FakeView { get; set; }
        internal SignalLabMathOp FakeMath { get; set; }
        internal bool FakePlaying { get { return _playing; } set { _playing = value; } }
        internal bool FakeXy { get { return _xyMode; } set { _xyMode = value; } }
        internal string FakeSource { get { return _previewShows; } set { _previewShows = value; } }
        internal bool FakeSeamless { set { SeamlessLoopCheck.IsChecked = value; } }
        internal double FakeRetainedRate { get { return _retainedPlayRateHz; } }
        internal int FakeRetainedA { get { return _retainedPlayA.Count; } }
        internal int FakeXyCalls { get { return XyChart.Calls; } }
        internal void FakePreview() { OnPreview(this, new RoutedEventArgs()); }
        internal void FakeNative() { OnNativeTimePreview(this, new RoutedEventArgs()); }
        // The two product XAML wrappers are statically checked against these calls.
        private void OnPreview(object sender, RoutedEventArgs e) { RenderRecipePreview(sender, e); }
        private void OnNativeTimePreview(object sender, RoutedEventArgs e) { ShowNativeRecipePreview(); }
        private SignalRecipe BuildRecipe(out string error)
        {
            error = FakeBuildError;
            return ChanBEnable.IsChecked == true && FakeRebuiltRecipe != null ? FakeRebuiltRecipe : FakeRecipe;
        }
        private void StopPlay() { _playing = false; }
        private int SelectedChartViewIndex() { return FakeView; }
        private void EnableChannelBSilently() { ChanBEnable.IsChecked = true; }
        private bool EnsureXyUsable(SignalRecipe recipe)
        {
            if (_xyMode && recipe.ChannelB == null) { _xyMode = false; return false; }
            return true;
        }
        private int ResolvePreviewSampleCount(SignalRecipe recipe) { return recipe.Data.Length; }
        private SignalLabMathOp SelectedMathOp() { return FakeMath; }
        private static double EstimatePreviewLoopHz(SignalRecipe recipe) { return 1; }
        private void UpdateContinuityBadge(double[] data, double fs, double loop, bool step) { }
        private void ShowChannelLegend(bool a, bool b, bool math) { }
        private void UpdateStatus(string value) { FakeStatus = value; }
        private static string ViewModeLabel(int mode)
        {
            switch (mode)
            {
                case 1: return "Signal 2";
                case 2: return "Math / Result";
                case 3: return "Both CH1+CH2";
                case 4: return "All 3 CH1+CH2+Math";
                default: return "Signal 1";
            }
        }
        private static string MathOpShortName(SignalLabMathOp op)
        {
            switch (op)
            {
                case SignalLabMathOp.Subtract: return "A−B";
                case SignalLabMathOp.Multiply: return "A×B";
                default: return "A+B";
            }
        }
    }
}
