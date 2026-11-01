// Test-only stand-in for the unrelated MSO UI/XAML and aligned capture.
// The native-preview event handler itself is linked from the product partial.
using System.Windows;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class FakeMsoCapture
    {
        public double[][] Analog;
        public double SampleRateHz;
        public int SampleCount { get { return Analog[0].Length; } }
    }
    internal sealed class FakeMsoChart
    {
        public double Min, Max;
        public bool Valid = true;
        public bool TryGetVisibleXRange(out double min, out double max)
        { min = Min; max = Max; return Valid; }
    }
    public partial class MixedSignalWindow : Window
    {
        private FakeMsoCapture _capture;
        private readonly FakeMsoChart MsoChart = new FakeMsoChart();
        private int _captureSegmentLen;
        private string _sourceNote = "";
        internal void FakeSetMso(double[][] analog, double rate, int segment, double min, double max, string source)
        {
            _capture = analog == null ? null : new FakeMsoCapture { Analog = analog, SampleRateHz = rate };
            _captureSegmentLen = segment; MsoChart.Min = min; MsoChart.Max = max; _sourceNote = source;
        }
        internal void FakeNativeMso() { OnNativeMsoAnalogPreview(this, new RoutedEventArgs()); }
    }
}
