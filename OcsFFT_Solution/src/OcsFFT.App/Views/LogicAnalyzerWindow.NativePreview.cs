// Optional, read-only native copy of the filtered finite LA chart view.
// It never changes the primary LA native chart, the source capture, filters or decoders.
using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow
    {
        private bool _nativeLogicPreviewBusy;

        private async void OnNativeLogicPreview(object sender, RoutedEventArgs e)
        {
            if (_nativeLogicPreviewBusy) return;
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
            _nativeLogicPreviewBusy = true;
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
                // Capture the finite record once. The density pass can take
                // millions of samples, so do it off the UI thread. The
                // filtered capture owns its word array; a later replacement
                // does not mutate this snapshot's buffer.
                var source = _capture;
                NativeDigitalSnapshot snapshot = null;
                try
                {
                    snapshot = NativeLogicSlice.FromVisibleWordsEdgePreserving(source.Words,
                        source.SampleRateHz, source.LaneCount, mask, source.SegmentLength,
                        source.SegmentOffset, source.SegmentStarts, min, max, 0.0);
                }
                catch (ArgumentException ex)
                {
                    if (!ex.Message.StartsWith("Visible edges and capture seams exceed 8192",
                        StringComparison.Ordinal)) throw;
                    var density = await System.Threading.Tasks.Task.Run(() =>
                        NativeLogicDensityProjection.BuildVisible(source.Words, source.SampleRateHz,
                            source.LaneCount, mask, source.SegmentLength, source.SegmentOffset,
                            source.SegmentStarts, min, max, NativeLogicDensityProjection.MaxBins));
                    if (!IsLoaded) return;
                    var overview = new NativeLogicDensityWindow(source.Words, source.SampleRateHz,
                        source.LaneCount, mask, source.SegmentLength, source.SegmentOffset,
                        source.SegmentStarts, density);
                    overview.Owner = this;
                    overview.Show();
                    return;
                }
                // F-11: keep the description under the window's 200-char
                // contract for EVERY capture depth - the old, more verbose
                // wording crossed the cap on deep records and the window
                // refused to open for perfectly valid captures.
                string description = "idx "
                    + snapshot.FirstSampleIndex.ToString(CultureInfo.InvariantCulture) + "\u2013"
                    + (snapshot.FirstSampleIndex + snapshot.SampleCount - 1).ToString(CultureInfo.InvariantCulture)
                    + " of " + _capture.SampleCount.ToString(CultureInfo.InvariantCulture)
                    + " · " + snapshot.Document.SeriesAt(0).Trace.Count.ToString(CultureInfo.InvariantCulture)
                    + " points · time unknown";
                var preview = new NativeDigitalPreviewWindow(snapshot, "LOGIC ANALYZER FILTERED CAPTURE", description);
                preview.Owner = this;
                preview.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Native Logic snapshot unavailable: " + ex.Message
                    + " The existing chart and capture are unchanged.",
                    "Native Logic snapshot", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally { _nativeLogicPreviewBusy = false; }
        }
    }
}
