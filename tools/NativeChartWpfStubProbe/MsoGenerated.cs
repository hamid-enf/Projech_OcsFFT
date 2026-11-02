// Test-only stand-in for the unrelated MSO UI/XAML and aligned capture.
// The native-preview event handler itself is linked from the product partial.
using System.Windows;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class FakeMsoCapture
    {
        public double[][] Analog;
        public uint[] Words;
        public int LaneCount;
        public bool AnalogMonitorIsDerived, DigitalComparatorIsDerived;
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
        private int _laneLimit = 7;
        private string _sourceNote = "";
        private int ActiveDigitalLaneLimit() { return _laneLimit; }
        internal void FakeSetMso(double[][] analog, double rate, int segment, double min, double max, string source)
        {
            _capture = analog == null ? null : new FakeMsoCapture { Analog = analog, Words = new uint[analog[0].Length], LaneCount = 7, SampleRateHz = rate };
            _captureSegmentLen = segment; MsoChart.Min = min; MsoChart.Max = max; _sourceNote = source;
        }
        internal void FakeSetDigital(uint[] words, int captureLanes, int allowedLanes)
        { _capture.Words = words; _capture.LaneCount = captureLanes; _laneLimit = allowedLanes; }
        internal void FakeSetDerivedDomains(bool analogMonitor, bool digitalComparator)
        { _capture.AnalogMonitorIsDerived = analogMonitor; _capture.DigitalComparatorIsDerived = digitalComparator; }
        internal void FakeNativeMso() { OnNativeMsoAnalogPreview(this, new RoutedEventArgs()); }
        internal void FakeNativeDigital() { OnNativeMsoDigitalPreview(this, new RoutedEventArgs()); }
    }
}
