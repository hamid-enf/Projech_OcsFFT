// Explicit, read-only LA density overview for windows with too many exact
// edge anchors for a bounded NativeTrace. It never substitutes a waveform.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class NativeLogicDensityWindow : Window
    {
        private readonly uint[] _words;
        private readonly double _rate;
        private readonly int _lanes, _segmentLength, _segmentOffset;
        private readonly int[] _seams;
        private readonly uint _mask;
        private readonly NativeLogicDensity _density;

        public NativeLogicDensityWindow(uint[] words, double rate, int lanes, uint mask,
            int segmentLength, int segmentOffset, int[] seams, NativeLogicDensity density)
        {
            if (density == null) throw new ArgumentNullException("density");
            _words = words; _rate = rate; _lanes = lanes; _mask = mask;
            _segmentLength = segmentLength; _segmentOffset = segmentOffset;
            _seams = seams == null ? null : (int[])seams.Clone();
            _density = density;
            Title = "ENF LA — native density overview (NOT a waveform)";
            Width = 1000; Height = 540; MinWidth = 520; MinHeight = 300;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.White; Foreground = Brushes.Black;
            var root = new DockPanel { Margin = new Thickness(14) };
            Content = root;
            var banner = new TextBlock {
                Text = "DENSITY OVERVIEW · dark = constant 0, blue = constant 1, "
                     + "green/yellow/orange = counted transitions in a source-sample column, "
                     + "NOT a measured level or exact edge time at that pixel. "
                     + "Amber outline = one or more capture seams somewhere inside the column. "
                     + "Click a column, or focus the overview and use Left/Right then Enter, "
                     + "to open an exact 2048-sample detail. Raw capture and original chart are unchanged.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(banner, Dock.Top); root.Children.Add(banner);
            long edges = 0, breaks = 0;
            for (int b = 0; b < density.BinCount; b++)
            {
                var bin = density.BinAt(b);
                breaks += bin.SeamCount;
                for (int lane = 0; lane < lanes; lane++)
                    if ((mask & (1u << lane)) != 0) edges += bin.EdgesForLane(lane);
            }
            var caption = new TextBlock {
                Text = density.First.ToString("N0", CultureInfo.InvariantCulture) + ".."
                     + (density.After - 1).ToString("N0", CultureInfo.InvariantCulture)
                     + " source indices · " + density.BinCount.ToString(CultureInfo.InvariantCulture)
                     + " bins · " + edges.ToString("N0", CultureInfo.InvariantCulture)
                     + " counted lane transitions · " + breaks.ToString("N0", CultureInfo.InvariantCulture)
                     + " annotated seams · gap durations and unmarked gaps unknown.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(caption, Dock.Bottom); root.Children.Add(caption);
            var surface = new NativeLogicDensitySurface(density, lanes, mask);
            surface.ColumnSelected += OpenExactDetail;
            root.Children.Add(surface);
        }

        private void OpenExactDetail(int binIndex)
        {
            var bin = _density.BinAt(binIndex);
            int center = bin.First + (bin.After - bin.First) / 2;
            int lo = Math.Max(0, center - 1024);
            int after = Math.Min(_words.Length, lo + 2048);
            if (after - lo < 2) return;
            try
            {
                var exact = NativeLogicSlice.FromVisibleWords(_words, _rate,
                    _lanes, _mask, _segmentLength, _segmentOffset, _seams,
                    lo / _rate, (after - 1) / _rate);
                var detail = new NativeDigitalPreviewWindow(exact, "LA DENSITY DRILL-DOWN",
                    "exact source indices " + lo.ToString(CultureInfo.InvariantCulture)
                    + ".." + (after - 1).ToString(CultureInfo.InvariantCulture)
                    + "; 2048 or fewer source samples; seam timing between bursts unknown");
                detail.Owner = this;
                detail.Show();
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, "Exact detail is unavailable: " + ex.Message,
                    "LA density drill-down", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }

    internal sealed class NativeLogicDensitySurface : FrameworkElement
    {
        private readonly NativeLogicDensity _density;
        private readonly int[] _laneIds;
        private int _selected;
        private static readonly Pen Selection = PenOf(5, 5, 5);
        private static readonly Brush Zero = BrushOf(28, 40, 58);
        private static readonly Brush One = BrushOf(39, 128, 165);
        private static readonly Brush SeamUnknown = BrushOf(108, 87, 63);
        private static readonly Brush[] Mixed = {
            BrushOf(49, 98, 110), BrushOf(42, 133, 121), BrushOf(70, 163, 94),
            BrushOf(169, 179, 51), BrushOf(232, 159, 52), BrushOf(234, 97, 50) };
        private static readonly Pen Seam = PenOf(255, 182, 46);
        private static readonly Pen Row = PenOf(96, 106, 120);
        private static readonly Typeface Font = new Typeface("Segoe UI");
        public event Action<int> ColumnSelected;

        public NativeLogicDensitySurface(NativeLogicDensity density, int lanes, uint mask)
        {
            _density = density;
            var ids = new System.Collections.Generic.List<int>();
            for (int lane = 0; lane < lanes; lane++)
                if ((mask & (1u << lane)) != 0) ids.Add(lane);
            _laneIds = ids.ToArray();
            Focusable = true;
            AutomationProperties.SetName(this, "LA density overview; arrow keys select a column, Enter opens exact samples");
            UpdateSelectionTip();
        }

        private static Brush BrushOf(byte r, byte g, byte b)
        { var v = new SolidColorBrush(Color.FromRgb(r, g, b)); v.Freeze(); return v; }
        private static Pen PenOf(byte r, byte g, byte b)
        { var v = new Pen(BrushOf(r, g, b), 1); v.Freeze(); return v; }
        private Rect Plot()
        { return new Rect(46, 8, Math.Max(0, ActualWidth - 55), Math.Max(0, ActualHeight - 20)); }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var plot = Plot();
            if (plot.Width < 2 || plot.Height < 2 || _laneIds.Length == 0) return;
            // Aggregate before painting: at narrow sizes several source
            // bins can land on one pixel. Later constant rectangles must
            // never cover an earlier edge or seam in that same pixel.
            NativeLogicDensity visual = NativeLogicDensityProjection.CollapseForDisplay(
                _density, Math.Max(1, (int)plot.Width));
            double rowHeight = plot.Height / _laneIds.Length;
            double binWidth = plot.Width / visual.BinCount;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (int row = 0; row < _laneIds.Length; row++)
            {
                int lane = _laneIds[row];
                double top = plot.Top + row * rowHeight;
                dc.DrawText(new FormattedText("D" + lane.ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 12, Brushes.Black, dpi),
                    new Point(7, top + Math.Max(0, (rowHeight - 16) / 2)));
                for (int b = 0; b < visual.BinCount; b++)
                {
                    NativeLogicDensityBin bin = visual.BinAt(b);
                    int edges = bin.EdgesForLane(lane);
                    Brush fill;
                    if (edges == 0 && bin.SeamCount == 0)
                        fill = (bin.FirstLevel & (1u << lane)) != 0 ? One : Zero;
                    else if (edges == 0) fill = SeamUnknown; // never invent a low level across a seam
                    else
                    {
                        int strength = 0, n = edges;
                        while (n > 1 && strength < Mixed.Length - 1) { n >>= 1; strength++; }
                        fill = Mixed[strength];
                    }
                    double left = plot.Left + b * binWidth;
                    double right = plot.Left + (b + 1) * binWidth;
                    var cell = new Rect(left, top + 2, Math.Max(0, right - left), Math.Max(0, rowHeight - 4));
                    dc.DrawRectangle(fill, bin.SeamCount > 0 ? Seam : null, cell);
                }
                dc.DrawLine(Row, new Point(plot.Left, top + rowHeight),
                    new Point(plot.Right, top + rowHeight));
            }
            int visualSelected = Math.Min(visual.BinCount - 1,
                (int)(((long)(_selected + 1) * visual.BinCount - 1) / _density.BinCount));
            double x = plot.Left + visualSelected * binWidth;
            dc.DrawRectangle(null, Selection, new Rect(x, plot.Top,
                Math.Max(1.0, binWidth), plot.Height));
        }

        private void UpdateSelectionTip()
        {
            NativeLogicDensityBin bin = _density.BinAt(_selected);
            int edges = 0;
            foreach (int lane in _laneIds) edges += bin.EdgesForLane(lane);
            ToolTip = "Column " + (_selected + 1).ToString(CultureInfo.InvariantCulture)
                + ": source indices " + bin.First.ToString(CultureInfo.InvariantCulture)
                + ".." + (bin.After - 1).ToString(CultureInfo.InvariantCulture)
                + "; " + edges.ToString(CultureInfo.InvariantCulture)
                + " counted lane transitions; " + bin.SeamCount.ToString(CultureInfo.InvariantCulture)
                + " seam(s). Mixed bins do NOT give exact edge times. Enter opens detail.";
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.Left) _selected = Math.Max(0, _selected - 1);
            else if (e.Key == Key.Right) _selected = Math.Min(_density.BinCount - 1, _selected + 1);
            else if (e.Key == Key.Home) _selected = 0;
            else if (e.Key == Key.End) _selected = _density.BinCount - 1;
            else if (e.Key == Key.Enter)
            {
                Action<int> open = ColumnSelected;
                if (open != null) open(_selected);
                e.Handled = true;
                return;
            }
            else return;
            UpdateSelectionTip();
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Rect plot = Plot();
            Point point = e.GetPosition(this);
            if (!plot.Contains(point) || plot.Width <= 0) return;
            int col = Math.Min(_density.BinCount - 1,
                Math.Max(0, (int)((point.X - plot.Left) / plot.Width * _density.BinCount)));
            Focus(); _selected = col; UpdateSelectionTip(); InvalidateVisual();
            Action<int> selected = ColumnSelected;
            if (selected != null) selected(col);
            e.Handled = true;
        }
    }
}
