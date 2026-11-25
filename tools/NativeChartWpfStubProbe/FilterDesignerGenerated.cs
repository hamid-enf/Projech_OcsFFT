// Test-only substitute for generated XAML fields and the existing chart API.
// The production XAML and SciChart rendering are not compiled or simulated.
using System;
using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.Charting.Views
{
    public enum AxisTickStyle { Si, Plain }
    public sealed class SimpleLineChart
    {
        public bool AutoStickyZoom { get; set; }
        public double[] X { get; private set; }
        public double[] Y { get; private set; }
        public int SetCount { get; private set; }
        public int FitCount { get; private set; }
        public double[][] Lines { get; } = new double[3][];
        public double LineRate { get; private set; }
        public int ThrowOnLine { get; set; } = -1;
        public void ClearMarkers() { }
        public void SetLineData(int line, double[] samples, double rate, int maxPoints)
        {
            if (line == ThrowOnLine) throw new InvalidOperationException("fake chart failure");
            Lines[line] = (double[])samples.Clone(); LineRate = rate; SetCount++;
        }
        public void ClearLine(int line) { Lines[line] = null; }
        public void SetAxisStyle(string x, string y, AxisTickStyle xs, AxisTickStyle ys) { }
        public void SetParametricData(int line, double[] xs, double[] ys)
        {
            X = (double[])xs.Clone(); Y = (double[])ys.Clone(); SetCount++;
        }
        public void ZoomExtents() { FitCount++; }
    }
    public sealed class ZoomToolbar { public SimpleLineChart Target { get; set; } }
}

namespace Enf.OcsFFT.App.Views
{
    public partial class FilterDesignerWindow
    {
        internal TextBox FsBox, CutoffBox, TapsBox, QBox;
        internal ComboBox ModeCombo, WindowCombo;
        internal TextBlock SummaryText, HintText, AnchorText, FormulaText;
        internal Enf.OcsFFT.Charting.Views.SimpleLineChart ResponseChart;
        internal Enf.OcsFFT.Charting.Views.ZoomToolbar ResponseZoomBar;

        private void InitializeComponent()
        {
            FsBox = new TextBox { Text = "48000" }; CutoffBox = new TextBox { Text = "6000" };
            TapsBox = new TextBox { Text = "101" }; QBox = new TextBox { Text = "0.7071" };
            ModeCombo = new ComboBox { SelectedIndex = 0 }; WindowCombo = new ComboBox { SelectedIndex = 2 };
            SummaryText = new TextBlock(); HintText = new TextBlock(); AnchorText = new TextBlock(); FormulaText = new TextBlock();
            ResponseChart = new Enf.OcsFFT.Charting.Views.SimpleLineChart();
            ResponseZoomBar = new Enf.OcsFFT.Charting.Views.ZoomToolbar();
        }
        internal void FakeCompute() { OnCompute(this, new RoutedEventArgs()); }
        internal void FakePreview() { OnNativePreview(this, new RoutedEventArgs()); }
        internal void FakeSaveCsv() { OnSaveCsv(this, new RoutedEventArgs()); }
    }
}
