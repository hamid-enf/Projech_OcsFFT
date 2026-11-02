// Test-only shell. The LA preview event handler itself is product code.
using System.Windows;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class FakeLogicChart
    {
        public bool Valid = true;
        public double Min, Max;
        public bool TryGetViewWindow(out double a, out double b) { a = Min; b = Max; return Valid; }
    }
    public partial class LogicAnalyzerWindow : Window
    {
        private LogicCapture _capture;
        private bool _liveRunning;
        private readonly FakeLogicChart LaneChart = new FakeLogicChart();
        private bool[] _visible = new bool[16];
        private bool[] LaneVisibility() { return (bool[])_visible.Clone(); }
        internal void FakeSetLogic(LogicCapture capture, bool live, bool[] visible, double min, double max)
        { _capture = capture; _liveRunning = live; _visible = visible; LaneChart.Min = min; LaneChart.Max = max; }
        internal void FakeNativeLogic() { OnNativeLogicPreview(this, new RoutedEventArgs()); }
    }
}
