// Experimental, read-only view of a copied, aligned digital MSO slice.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Views
{
    public sealed class NativeDigitalPreviewWindow : Window
    {
        private readonly NativeDigitalSnapshot _snapshot;
        private readonly NativeChartSurface _chart;
        private readonly Button[] _lanes;
        private readonly Button _grid, _border, _palette, _timeCursors, _edgeSnap;
        private readonly TextBlock _status;

        public NativeDigitalPreviewWindow(NativeDigitalSnapshot snapshot, string description)
            : this(snapshot, "MSO ALIGNED DIGITAL VIEW", description) { }

        public NativeDigitalPreviewWindow(NativeDigitalSnapshot snapshot, string sourceName, string description)
        {
            if (string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > 64)
                throw new ArgumentException("A short source name is required.", "sourceName");
            foreach (char c in sourceName)
                if (char.IsControl(c)) throw new ArgumentException("Source name must not contain control characters.", "sourceName");
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            if (string.IsNullOrWhiteSpace(description) || description.Length > 200)
                throw new ArgumentException("A short source description is required.", "description");
            foreach (char c in description)
                if (char.IsControl(c)) throw new ArgumentException("Source description must not contain control characters.", "description");
            _snapshot = snapshot;
            Title = "ENF Native Digital Preview — Experimental · " + BuildInfo.Id;
            Width = 920; Height = 620; MinWidth = 600; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid(0x12, 0x17, 0x20); Foreground = Solid(0xE1, 0xE8, 0xF1);
            if (Application.Current != null && Application.Current.MainWindow != null) Icon = Application.Current.MainWindow.Icon;
            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;
            var source = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xF0, 0xB8, 0x65), Margin = new Thickness(0, 0, 0, 6),
                Text = "SOURCE: " + sourceName + " · EXPLICIT SNAPSHOT · " + description
                    + " · no acquisition, measurement, decoder, device commands or live updates." };
            Grid.SetRow(source, 0); root.Children.Add(source);
            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var fit = Button("Fit lanes"); var zoomIn = Button("Zoom +"); var zoomOut = Button("Zoom −");
            var left = Button("Pan ←"); var right = Button("Pan →");
            _grid = Button("Grid: ON"); _border = Button("Border: ON"); _palette = Button("Palette: COOL");
            _timeCursors = Button("A/B time: OFF"); _edgeSnap = Button("Edge snap: OFF");
            _timeCursors.ToolTip = "Drag the dashed A/B position lines with the left mouse button.";
            _edgeSnap.ToolTip = "Snap only to visible lane transitions; annotated breaks are not edges.";
            var less = Button("Gutter −"); var more = Button("Gutter +");
            _chart = new NativeChartSurface { MinHeight = 180 };
            _chart.SetDocument(snapshot.Document);
            fit.Click += delegate { _chart.Fit(); };
            zoomIn.Click += delegate { _chart.ZoomIn(); }; zoomOut.Click += delegate { _chart.ZoomOut(); };
            left.Click += delegate { _chart.PanLeft(); }; right.Click += delegate { _chart.PanRight(); };
            _grid.Click += delegate { _chart.ToggleGrid(); }; _border.Click += delegate { _chart.ToggleBorder(); };
            _palette.Click += delegate { _chart.CyclePalette(); };
            _timeCursors.Click += delegate { _chart.ToggleTimeCursors(); };
            _edgeSnap.Click += delegate { _chart.ToggleEdgeSnap(); };
            less.Click += delegate { _chart.AdjustAxisGutter(-1); }; more.Click += delegate { _chart.AdjustAxisGutter(1); };
            foreach (Button b in new[] { fit, zoomIn, zoomOut, left, right, less, more, _grid, _border, _palette, _timeCursors, _edgeSnap }) controls.Children.Add(b);
            Grid.SetRow(controls, 1); root.Children.Add(controls);
            var lanes = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            lanes.Children.Add(new TextBlock { Text = "Visible authorized lanes: ", VerticalAlignment = VerticalAlignment.Center });
            _lanes = new Button[snapshot.LaneCount];
            for (int i = 0; i < _lanes.Length; i++)
            {
                int index = i; var toggle = Button(snapshot.Document.SeriesAt(i).Name + ": ON");
                toggle.ToolTip = "Display only; copied words and the source capture remain unchanged.";
                toggle.Click += delegate { _chart.SetVisibleMask(_chart.VisibleMask ^ (1 << index)); };
                _lanes[i] = toggle; lanes.Children.Add(toggle);
            }
            Grid.SetRow(lanes, 2); root.Children.Add(lanes);
            Grid.SetRow(_chart, 3); root.Children.Add(_chart);
            _status = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(_status, 4); root.Children.Add(_status);
            _chart.ViewportChanged += delegate { UpdateDisplay(); };
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            _grid.Content = "Grid: " + (_chart.ShowGrid ? "ON" : "OFF");
            _border.Content = "Border: " + (_chart.ShowBorder ? "ON" : "OFF");
            _palette.Content = "Palette: " + _chart.PaletteName;
            _timeCursors.Content = "A/B time: " + (_chart.TimeCursorsVisible ? "ON" : "OFF");
            _timeCursors.IsEnabled = _chart.CanShowTimeCursors;
            _edgeSnap.Content = "Edge snap: " + (_chart.EdgeSnapEnabled ? "ON" : "OFF");
            _edgeSnap.IsEnabled = _chart.CanSnapEdges;
            for (int i = 0; i < _lanes.Length; i++)
            {
                _lanes[i].Content = _snapshot.Document.SeriesAt(i).Name + ((_chart.VisibleMask & (1 << i)) != 0 ? ": ON" : ": OFF");
                _lanes[i].Foreground = _chart.SeriesBrush(i);
            }
            _status.Text = _snapshot.SampleCount.ToString(CultureInfo.InvariantCulture) + " source samples · "
                + _snapshot.Document.SeriesAt(0).Trace.Count.ToString(CultureInfo.InvariantCulture) + " retained points/lane · "
                + _snapshot.RecordBreaks.ToString(CultureInfo.InvariantCulture) + " annotated internal break(s) (gap duration and unmarked gaps unknown) · "
                + _snapshot.SampleRateHz.ToString("R", CultureInfo.InvariantCulture) + " samples/s · source time index/fs · "
                + (_chart.IsFullView ? "FULL VIEW" : "CUSTOM VIEW")
                + " · Gutter +" + _chart.AxisGutterExtra.ToString("0", CultureInfo.InvariantCulture) + " DIP.";
            if (_chart.TimeCursorsVisible)
            {
                _status.Text += "\nA " + _chart.CursorA.ToString("R", CultureInfo.InvariantCulture)
                    + " s · B " + _chart.CursorB.ToString("R", CultureInfo.InvariantCulture)
                    + " s · |Δt| " + Math.Abs(_chart.CursorB - _chart.CursorA).ToString("R", CultureInfo.InvariantCulture)
                    + " s · record-grid positions only; elapsed time across breaks is unknown, not a signal measurement.";
                if (_chart.EdgeSnapEnabled)
                    _status.Text += " · snap: " + (_chart.CursorSnapInfo.Length == 0
                        ? "drag from the desired visible lane" : _chart.CursorSnapInfo);
            }
        }

        private static Button Button(string text)
        { return new Button { Content = text, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 6, 3) }; }
        private static Brush Solid(byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
    }
}
