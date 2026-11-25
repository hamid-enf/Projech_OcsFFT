// Test-only stand-in for generated FFT XAML and unrelated analyzer code.
using System.Windows;
using Enf.OcsFFT.Core.Fft;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class FakeSpectrumChart
    {
        public double Min, Max; public bool Valid = true;
        public bool TryGetVisibleXRange(out double min, out double max) { min = Min; max = Max; return Valid; }
    }
    public partial class FftAnalyzerWindow : Window
    {
        private SpectrumResult _lastMeasure;
        private readonly FakeSpectrumChart SpectrumChart = new FakeSpectrumChart();
        private string _lastSourceKind;
        internal void FakeSetSpectrum(SpectrumResult result, string source, double min, double max)
        { _lastMeasure = result; _lastSourceKind = source; SpectrumChart.Min = min; SpectrumChart.Max = max; }
        internal void FakeNativeSpectrum() { OnNativeSpectrumPreview(this, new RoutedEventArgs()); }
    }
}
