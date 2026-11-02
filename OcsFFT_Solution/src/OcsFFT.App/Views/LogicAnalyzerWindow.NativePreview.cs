// Optional, read-only native copy of the filtered finite LA chart view.
// It never changes the SciChart, the source capture, filters or decoders.
using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow
    {
        private void OnNativeLogicPreview(object sender, RoutedEventArgs e)
        {
            if (_liveRunning)
            {
                MessageBox.Show(this, "Stop Live first; the live chart may not show the last frozen capture.",
                    "Native Logic snapshot", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (_capture == null || LaneChart == null)
            {
                MessageBox.Show(this, "Capture or open a finite logic record first.",
                    "Native Logic snapshot", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                double min, max;
                if (!LaneChart.TryGetViewWindow(out min, out max))
                    throw new ArgumentException("The existing logic chart has no valid visible range.");
                // Use exactly the same board/active/user visibility as the
                // existing chart, intersected with the capture's own width.
                bool[] visible = LaneVisibility();
                uint mask = 0;
                for (int lane = 0; lane < _capture.LaneCount && lane < visible.Length; lane++)
                    if (visible[lane]) mask |= 1u << lane;
                NativeDigitalSnapshot snapshot = NativeLogicSlice.FromVisibleWords(_capture.Words,
                    _capture.SampleRateHz, _capture.LaneCount, mask, _capture.SegmentLength,
                    _capture.SegmentOffset, _capture.SegmentStarts, min, max);
                string description = "filtered record indices "
                    + snapshot.FirstSampleIndex.ToString(CultureInfo.InvariantCulture) + "–"
                    + (snapshot.FirstSampleIndex + snapshot.SampleCount - 1).ToString(CultureInfo.InvariantCulture)
                    + " of " + _capture.SampleCount.ToString(CultureInfo.InvariantCulture)
                    + " · record-index grid; inter-burst time and continuity unknown; no auto-refresh";
                var preview = new NativeDigitalPreviewWindow(snapshot, "LOGIC ANALYZER FILTERED CAPTURE", description);
                preview.Owner = this;
                preview.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, "Native Logic snapshot unavailable: " + ex.Message
                    + " The existing chart and capture are unchanged.",
                    "Native Logic snapshot", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }
}
