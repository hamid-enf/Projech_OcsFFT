using System;
using System.IO;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Storage;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Isolated view-only tail. It never installs a capture into the
    /// scope's analysis, cursor, trigger or X/Y owners.</summary>
    internal sealed class ApproximateRecordPreviewWindow : Window
    {
        private readonly string _path;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly TextBlock _status;
        private readonly TailChart _chart;
        private bool _closed, _finished;

        public ApproximateRecordPreviewWindow(string path)
        {
            _path = path;
            Title = "Approximate recording tail — " + Path.GetFileName(path);
            Width = 1050; Height = 680; MinWidth = 400; MinHeight = 250;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var layout = new DockPanel { Background = Brushes.Black };
            var label = new TextBlock
            {
                Text = "DISPLAY ONLY — positions and gaps are estimated/unknown; capture completeness and physical alignment are unverified. "
                    + "The last 65,536 received samples/channel are shown, not the full recording. Recorded channel numbers are dense ordinals, not physical IDs; small gaps may be sub-pixel. No cursor, trigger, X/Y or analysis.",
                Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10)
            };
            DockPanel.SetDock(label, Dock.Top); layout.Children.Add(label);
            _status = new TextBlock { Text = "Scanning recording…", Foreground = Brushes.White, Margin = new Thickness(10) };
            DockPanel.SetDock(_status, Dock.Top); layout.Children.Add(_status);
            _chart = new TailChart(); layout.Children.Add(_chart); Content = layout;
            Loaded += OnLoaded;
            Closed += delegate
            {
                _closed = true;
                _cancel.Cancel();
                if (_finished) _cancel.Dispose();
            };
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = _path;
                var before = new FileInfo(path);
                long length = before.Length; DateTime modified = before.LastWriteTimeUtc;
                CancellationToken token = _cancel.Token;
                var result = await Task.Run(delegate { return ApproximateRecordTail.Load(path, 65536, token); });
                var after = new FileInfo(path);
                if (after.Length != length || after.LastWriteTimeUtc != modified)
                    throw new IOException("The file changed during the scan; close the recording and open it again.");
                if (_closed) return;
                _chart.Tail = result;
                _status.Text = "Read " + result.TotalSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + " stored channel-samples; " + result.Channels.Length.ToString(CultureInfo.InvariantCulture)
                    + " channels. Header/tail/physical completeness is not certified; index axis is approximate.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!_closed) _status.Text = "Preview failed: " + ex.Message; }
            finally { _finished = true; if (_closed) _cancel.Dispose(); }
        }

        private sealed class TailChart : FrameworkElement
        {
            private ApproximateRecordTail _tail;
            public ApproximateRecordTail Tail { set { _tail = value; InvalidateVisual(); } }
            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, ActualWidth, ActualHeight));
                if (_tail == null || _tail.Channels.Length == 0 || ActualWidth < 20 || ActualHeight < 20) return;
                long first = long.MaxValue, last = -1;
                foreach (var channel in _tail.Channels)
                    foreach (var segment in channel.Segments)
                    {
                        if (segment.Count <= 0) continue;
                        first = Math.Min(first, segment.StartIndex);
                        last = Math.Max(last, segment.StartIndex + segment.Count - 1);
                    }
                if (last < first) return;
                double width = Math.Max(1, ActualWidth - 20), height = ActualHeight / _tail.Channels.Length;
                double span = Math.Max(1.0, (double)(last - first));
                Brush[] colors = { Brushes.Gold, Brushes.Cyan, Brushes.LimeGreen, Brushes.Orchid };
                for (int ch = 0; ch < _tail.Channels.Length; ch++)
                {
                    var channel = _tail.Channels[ch];
                    double low = double.PositiveInfinity, high = double.NegativeInfinity;
                    foreach (var segment in channel.Segments)
                        for (int i = 0; i < segment.Count; i++)
                        {
                            double v = segment.Values[segment.Offset + i];
                            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                            low = Math.Min(low, v); high = Math.Max(high, v);
                        }
                    if (double.IsInfinity(low)) continue;
                    double center = low * 0.5 + high * 0.5;
                    double extent = Math.Max(high - center, center - low);
                    if (!(extent > 0) || double.IsInfinity(extent)) extent = 1;
                    var pen = new Pen(colors[ch % colors.Length], 1);
                    double top = ch * height, ymid = top + height * 0.5, yscale = Math.Max(1, height * 0.42);
                    // A separate vertical envelope per segment/pixel. Never
                    // join lines across gaps or channels on uncertain grids.
                    foreach (var segment in channel.Segments)
                    {
                        int bucket = -1; double min = 0, max = 0;
                        for (int i = 0; i <= segment.Count; i++)
                        {
                            bool finite = i < segment.Count && !double.IsNaN(segment.Values[segment.Offset + i])
                                && !double.IsInfinity(segment.Values[segment.Offset + i]);
                            int x = finite ? (int)(((segment.StartIndex + i - first) / span) * (width - 1)) : -1;
                            if (bucket >= 0 && (!finite || x != bucket))
                                dc.DrawLine(pen, new Point(10 + bucket, ymid - ((min - center) / extent) * yscale),
                                    new Point(10 + bucket, ymid - ((max - center) / extent) * yscale));
                            if (!finite) bucket = -1;
                            else if (x != bucket) { bucket = x; min = max = segment.Values[segment.Offset + i]; }
                            else { double v = segment.Values[segment.Offset + i]; min = Math.Min(min, v); max = Math.Max(max, v); }
                        }
                    }
                    var label = new FormattedText("record channel " + (channel.Ordinal + 1).ToString(CultureInfo.InvariantCulture)
                        + "   min=" + low.ToString("G5", CultureInfo.InvariantCulture)
                        + " max=" + high.ToString("G5", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, colors[ch % colors.Length], 1.0);
                    dc.DrawText(label, new Point(12, top + 2));
                }
            }
        }
    }
}
