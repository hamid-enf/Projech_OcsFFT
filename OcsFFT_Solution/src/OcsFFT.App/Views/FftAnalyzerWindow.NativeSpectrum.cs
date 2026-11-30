// Optional secondary view of the last computed FFT result rendered through NativeChartSurface.
using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public partial class FftAnalyzerWindow
    {
        private void OnNativeSpectrumPreview(object sender, RoutedEventArgs e)
        {
            if (_lastMeasure == null || SpectrumChart == null)
            {
                MessageBox.Show(this, "Analyze a signal first; the native preview does not compute an FFT.",
                    "Native spectrum", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                double minHz, maxHz;
                if (!SpectrumChart.TryGetVisibleXRange(out minHz, out maxHz))
                    throw new ArgumentException("The existing spectrum has no valid visible frequency range.");
                // The analyzer result and its arrays are owned by the UI; the
                // native snapshot copies them before any later analysis update.
                NativeSpectrumSnapshot snapshot = NativeSpectrumSlice.FromVisible(_lastMeasure.Frequencies,
                    _lastMeasure.Db, minHz, maxHz);
                string source = _lastSourceKind == "live" ? "live source" : (_lastSourceKind == "demo" ? "demo source" : "file or other source");
                string description = source + " · N=" + _lastMeasure.Length.ToString(CultureInfo.InvariantCulture)
                    + " · fs=" + _lastMeasure.SampleRateHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz"
                    + " · " + _lastMeasure.Window.ToString()
                    + " · nonfinite inputs=" + _lastMeasure.NonFiniteSamples.ToString(CultureInfo.InvariantCulture)
                    + (_lastMeasure.NonFiniteSamples > 0 ? " (INVALID; floors do not mean silence)" : "")
                    + " · last computed bins; editor/mask may apply; excludes hold and axis corrections";
                var preview = new NativeSpectrumPreviewWindow(snapshot, description) { Owner = this };
                preview.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, "Native spectrum unavailable: " + ex.Message
                    + " The existing spectrum and analysis are unchanged.",
                    "Native spectrum", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }
}
