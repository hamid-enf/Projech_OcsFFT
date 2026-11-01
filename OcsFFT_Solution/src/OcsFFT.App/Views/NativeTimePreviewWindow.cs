// Parallel, read-only time snapshot; no live/device path.
using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>A separate display of copied source samples. It has no export,
    /// playback, capture, device or measurement authority.</summary>
    public sealed class NativeTimePreviewWindow : Window
    {
        private readonly NativeTimeSnapshot _snapshot;
        private readonly NativeChartSurface _chart;
        private readonly Button[] _seriesButtons;
        private readonly Button _axis, _grid, _border, _palette, _mode;
        private readonly TextBlock _status;

        public NativeTimePreviewWindow(NativeTimeSnapshot snapshot, string description)
            : this(snapshot, "SIGNAL LAB SYNTHETIC RECIPE", description)
        {
        }

        public NativeTimePreviewWindow(NativeTimeSnapshot snapshot, string sourceKind, string description)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            ValidateSourceText(sourceKind, 64, "sourceKind");
            ValidateSourceText(description, 200, "description");
            _snapshot = snapshot;
            Title = "ENF Native Time Preview — Experimental · " + BuildInfo.Id;
            Width = 920; Height = 620; MinWidth = 600; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid(0x12, 0x17, 0x20); Foreground = Solid(0xE1, 0xE8, 0xF1);
            if (Application.Current != null && Application.Current.MainWindow != null)
                Icon = Application.Current.MainWindow.Icon;

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;
            var source = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xF0, 0xB8, 0x65), Margin = new Thickness(0, 0, 0, 6),
                Text = "SOURCE: " + sourceKind + " · EXPLICIT SNAPSHOT · " + description
                    + " · no acquisition or measurement; no live updates, playback or device commands." };
            Grid.SetRow(source, 0); root.Children.Add(source);
            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var fit = Button("Fit signal"); var zoomIn = Button("Zoom +"); var zoomOut = Button("Zoom −");
            var left = Button("Pan ←"); var right = Button("Pan →");
            _axis = Button("Y axis: RIGHT"); _grid = Button("Grid: ON"); _border = Button("Border: ON");
            _palette = Button("Palette: COOL"); _mode = Button("Signal: LINE");
            var less = Button("Gutter −"); var more = Button("Gutter +");
            _chart = new NativeChartSurface { MinHeight = 180 };
            _chart.SetTimeValueAxisTitle("Value (source units)");
            _chart.SetDocument(snapshot.Document);
            fit.Click += delegate { _chart.Fit(); };
            zoomIn.Click += delegate { _chart.ZoomIn(); }; zoomOut.Click += delegate { _chart.ZoomOut(); };
            left.Click += delegate { _chart.PanLeft(); }; right.Click += delegate { _chart.PanRight(); };
            _axis.Click += delegate { _chart.ToggleValueAxisSide(); };
            _grid.Click += delegate { _chart.ToggleGrid(); }; _border.Click += delegate { _chart.ToggleBorder(); };
            _palette.Click += delegate { _chart.CyclePalette(); }; _mode.Click += delegate { _chart.CycleAnalogRenderMode(); };
            less.Click += delegate { _chart.AdjustAxisGutter(-1); }; more.Click += delegate { _chart.AdjustAxisGutter(1); };
            foreach (Button button in new[] { fit, zoomIn, zoomOut, left, right, _axis, less, more, _grid, _border, _palette, _mode })
                controls.Children.Add(button);
            Grid.SetRow(controls, 1); root.Children.Add(controls);
            var series = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            series.Children.Add(new TextBlock { Text = "Visible original series: ", VerticalAlignment = VerticalAlignment.Center });
            _seriesButtons = new Button[snapshot.SeriesCount];
            for (int i = 0; i < _seriesButtons.Length; i++)
            {
                int index = i;
                var toggle = Button(snapshot.Document.SeriesAt(index).Name + ": ON");
                toggle.ToolTip = "Display visibility only; source samples and view are unchanged.";
                toggle.Click += delegate { _chart.SetVisibleMask(_chart.VisibleMask ^ (1 << index)); };
                _seriesButtons[index] = toggle; series.Children.Add(toggle);
            }
            Grid.SetRow(series, 2); root.Children.Add(series);
            Grid.SetRow(_chart, 3); root.Children.Add(_chart);
            _status = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(_status, 4); root.Children.Add(_status);
            _chart.ViewportChanged += delegate { UpdateDisplay(); };
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            _axis.Content = "Y axis: " + (_chart.ValueAxisOnRight ? "RIGHT" : "LEFT");
            _grid.Content = "Grid: " + (_chart.ShowGrid ? "ON" : "OFF");
            _border.Content = "Border: " + (_chart.ShowBorder ? "ON" : "OFF");
            _palette.Content = "Palette: " + _chart.PaletteName;
            _mode.Content = "Signal: " + (_chart.AnalogRenderMode == NativeAnalogRenderMode.Line ? "LINE"
                : (_chart.AnalogRenderMode == NativeAnalogRenderMode.Points ? "POINTS" : "LINE + POINTS"));
            var counts = new StringBuilder();
            for (int i = 0; i < _seriesButtons.Length; i++)
            {
                string name = _snapshot.Document.SeriesAt(i).Name;
                _seriesButtons[i].Content = name + ((_chart.VisibleMask & (1 << i)) != 0 ? ": ON" : ": OFF");
                _seriesButtons[i].Foreground = _chart.SeriesBrush(i);
                if (i > 0) counts.Append("; ");
                counts.Append(name).Append(" nonfinite ").Append(_snapshot.NonFiniteCountAt(i).ToString(CultureInfo.InvariantCulture))
                    .Append(", breaks ").Append(_snapshot.BreakCountAt(i).ToString(CultureInfo.InvariantCulture));
            }
            _status.Text = _snapshot.SampleCount.ToString(CultureInfo.InvariantCulture) + " original samples per series · "
                + _snapshot.SampleRateHz.ToString("R", CultureInfo.InvariantCulture) + " samples/s · source time "
                + (_snapshot.FirstSampleIndex == 0 ? "i/fs" : "(" + _snapshot.FirstSampleIndex.ToString(CultureInfo.InvariantCulture) + "+i)/fs") + " · "
                + counts + " · " + (_chart.IsFullView ? "FULL VIEW" : "CUSTOM VIEW")
                + " · Gutter +" + _chart.AxisGutterExtra.ToString("0", CultureInfo.InvariantCulture) + " DIP. "
                + (_snapshot.HasFiniteValues ? "Nonfinite values and explicit breaks remain gaps."
                    : "No finite values: empty display view only; no values were replaced.");
        }

        private static void ValidateSourceText(string value, int maxLength, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
                throw new ArgumentException("A short source description is required.", paramName);
            foreach (char c in value)
                if (char.IsControl(c)) throw new ArgumentException("Source description must not contain control characters.", paramName);
        }

        private static Button Button(string text)
        { return new Button { Content = text, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 6, 3) }; }
        private static Brush Solid(byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
    }
}
