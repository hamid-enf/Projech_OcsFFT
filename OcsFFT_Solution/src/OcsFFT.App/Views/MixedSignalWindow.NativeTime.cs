// Optional read-only native copy of the MSO aligned analog view rendered through NativeChartSurface.
// It reads copied snapshots without acquiring hardware or altering board timing.
using System;
using System.Globalization;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public partial class MixedSignalWindow
    {
        private void OnNativeMsoAnalogPreview(object sender, RoutedEventArgs e)
        {
            if (_capture == null || MsoChart == null)
            {
                MessageBox.Show(this, "Capture or open an MSO view first. The native copy is not an acquisition.",
                    "Native MSO slice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                if (_capture.AnalogMonitorIsDerived)
                    throw new InvalidOperationException("No analog source: the container monitor is derived from digital bits.");
                double min, max;
                if (!MsoChart.TryGetVisibleXRange(out min, out max))
                    throw new ArgumentException("The existing MSO chart has no valid visible time range.");
                // The capture and chart are owned by this UI thread. The
                // constructor copies every selected aligned-view sample.
                NativeTimeSnapshot snapshot = NativeMsoSlice.FromVisibleAnalog(_capture.Analog,
                    _capture.SampleRateHz, _captureSegmentLen, min, max);
                string description = "aligned analog view indices "
                    + snapshot.FirstSampleIndex.ToString(CultureInfo.InvariantCulture) + "–"
                    + (snapshot.FirstSampleIndex + snapshot.SampleCount - 1).ToString(CultureInfo.InvariantCulture)
                    + " of " + _capture.SampleCount.ToString(CultureInfo.InvariantCulture)
                    + " · " + ShortSourceNote(_sourceNote)
                    + " · may be interpolated; timing/continuity unverified; no digital/math; no auto-refresh";
                var preview = new NativeTimePreviewWindow(snapshot, "MSO ALIGNED ANALOG VIEW", description);
                preview.Owner = this;
                preview.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, "Native MSO slice unavailable: " + ex.Message
                    + " The existing MSO chart and capture are unchanged.",
                    "Native MSO slice", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnNativeMsoDigitalPreview(object sender, RoutedEventArgs e)
        {
            if (_capture == null || MsoChart == null)
            {
                MessageBox.Show(this, "Capture or open an MSO view first. The native copy is not an acquisition.",
                    "Native MSO digital slice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                if (_capture.DigitalComparatorIsDerived)
                    throw new InvalidOperationException("No digital source: the container comparator is derived from analog samples.");
                double min, max;
                if (!MsoChart.TryGetVisibleXRange(out min, out max))
                    throw new ArgumentException("The existing MSO chart has no valid visible time range.");
                // Board/profile and capture widths are intersected; this must
                // never revive disconnected Port D on the current H-only board.
                int laneCount = Math.Min(_capture.LaneCount, ActiveDigitalLaneLimit());
                NativeDigitalSnapshot snapshot = NativeMsoSlice.FromVisibleDigital(_capture.Words,
                    _capture.SampleRateHz, laneCount, _captureSegmentLen, min, max);
                string description = "aligned digital view indices "
                    + snapshot.FirstSampleIndex.ToString(CultureInfo.InvariantCulture) + "–"
                    + (snapshot.FirstSampleIndex + snapshot.SampleCount - 1).ToString(CultureInfo.InvariantCulture)
                    + " of " + _capture.SampleCount.ToString(CultureInfo.InvariantCulture)
                    + " · " + ShortSourceNote(_sourceNote)
                    + " · may be ZOH-aligned; timing/continuity unverified; no analog/math; no auto-refresh";
                var preview = new NativeDigitalPreviewWindow(snapshot, description);
                preview.Owner = this;
                preview.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, "Native MSO digital slice unavailable: " + ex.Message
                    + " The existing MSO chart and capture are unchanged.",
                    "Native MSO digital slice", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private static string ShortSourceNote(string note)
        {
            if (string.IsNullOrWhiteSpace(note)) return "source not specified";
            var text = new StringBuilder();
            foreach (char c in note.Trim())
            {
                if (text.Length >= 48) { text.Append("…"); break; }
                text.Append(char.IsControl(c) ? ' ' : c);
            }
            return text.ToString();
        }
    }
}
