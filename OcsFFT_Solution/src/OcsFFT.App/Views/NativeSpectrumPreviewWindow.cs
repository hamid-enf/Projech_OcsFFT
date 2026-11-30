// Optional, independent WPF display of copied analysis bins rendered via NativeChartSurface.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Views
{
    public sealed class NativeSpectrumPreviewWindow : Window
    {
        private readonly NativeSpectrumSnapshot _snapshot;
        private readonly NativeChartSurface _chart;
        private readonly TextBlock _status;
        private readonly Button _axis, _grid, _border, _palette, _mode;

        public NativeSpectrumPreviewWindow(NativeSpectrumSnapshot snapshot, string description)
        {
            if (snapshot == null) throw new ArgumentNullException("snapshot");
            if (string.IsNullOrWhiteSpace(description) || description.Length > 220)
                throw new ArgumentException("A short source description is required.", "description");
            foreach (char c in description) if (char.IsControl(c))
                throw new ArgumentException("The source description must not contain control characters.", "description");
            _snapshot = snapshot;
            Title = "ENF Native Spectrum Preview — Experimental · " + BuildInfo.Id;
            Width = 920; Height = 620; MinWidth = 600; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid(0x12, 0x17, 0x20); Foreground = Solid(0xE1, 0xE8, 0xF1);
            if (Application.Current != null && Application.Current.MainWindow != null) Icon = Application.Current.MainWindow.Icon;
            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Content = root;
            var label = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xF0, 0xB8, 0x65), Margin = new Thickness(0, 0, 0, 6),
                Text = "SOURCE: FFT ANALYSIS · EXPLICIT BIN SNAPSHOT · " + description
                    + " · no live updates, acquisition, new FFT or calibration." };
            Grid.SetRow(label, 0); root.Children.Add(label);
            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var fit = MakeButton("Fit bins"); var zoomIn = MakeButton("Zoom +"); var zoomOut = MakeButton("Zoom −");
            var left = MakeButton("Pan ←"); var right = MakeButton("Pan →");
            _axis = MakeButton("Y axis: RIGHT"); _grid = MakeButton("Grid: ON"); _border = MakeButton("Border: ON");
            _palette = MakeButton("Palette: COOL"); _mode = MakeButton("Signal: LINE");
            var less = MakeButton("Gutter −"); var more = MakeButton("Gutter +");
            var max = MakeButton("Select max in view"); var prev = MakeButton("Bin ←"); var next = MakeButton("Bin →");
            _chart = new NativeChartSurface { MinHeight = 180 };
            double min, maxDb;
            if (!snapshot.Response.TryGetPaddedFiniteDbRange(out min, out maxDb)) { min = -1; maxDb = 1; }
            _chart.SetSpectrum(snapshot.Trace, min, maxDb);
            fit.Click += delegate { _chart.Fit(); }; zoomIn.Click += delegate { _chart.ZoomIn(); };
            zoomOut.Click += delegate { _chart.ZoomOut(); }; left.Click += delegate { _chart.PanLeft(); };
            right.Click += delegate { _chart.PanRight(); }; _axis.Click += delegate { _chart.ToggleValueAxisSide(); };
            _grid.Click += delegate { _chart.ToggleGrid(); }; _border.Click += delegate { _chart.ToggleBorder(); };
            _palette.Click += delegate { _chart.CyclePalette(); }; _mode.Click += delegate { _chart.CycleAnalogRenderMode(); };
            less.Click += delegate { _chart.AdjustAxisGutter(-1); }; more.Click += delegate { _chart.AdjustAxisGutter(1); };
            max.Click += delegate { _chart.SelectSpectrumMaximum(); UpdateDisplay(); };
            prev.Click += delegate { _chart.MoveSpectrumBin(-1); UpdateDisplay(); };
            next.Click += delegate { _chart.MoveSpectrumBin(1); UpdateDisplay(); };
            foreach (Button b in new[] { fit, zoomIn, zoomOut, left, right, _axis, less, more, _grid, _border, _palette, _mode, max, prev, next })
                controls.Children.Add(b);
            Grid.SetRow(controls, 1); root.Children.Add(controls); Grid.SetRow(_chart, 2); root.Children.Add(_chart);
            _status = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(_status, 3); root.Children.Add(_status);
            _chart.ViewportChanged += delegate { UpdateDisplay(); }; UpdateDisplay();
        }
        private void UpdateDisplay()
        {
            _axis.Content = "Y axis: " + (_chart.ValueAxisOnRight ? "RIGHT" : "LEFT");
            _grid.Content = "Grid: " + (_chart.ShowGrid ? "ON" : "OFF"); _border.Content = "Border: " + (_chart.ShowBorder ? "ON" : "OFF");
            _palette.Content = "Palette: " + _chart.PaletteName;
            _mode.Content = "Signal: " + (_chart.AnalogRenderMode == NativeAnalogRenderMode.Line ? "LINE"
                : (_chart.AnalogRenderMode == NativeAnalogRenderMode.Points ? "POINTS" : "LINE + POINTS"));
            int index; double frequency, db;
            string selected = _chart.TryGetSpectrumBin(out index, out frequency, out db)
                ? " · selected original bin " + (_snapshot.FirstBin + index).ToString(CultureInfo.InvariantCulture)
                    + " = " + frequency.ToString("G6", CultureInfo.InvariantCulture) + " Hz / " + db.ToString("G6", CultureInfo.InvariantCulture) + " dB"
                : " · no bin selected";
            _status.Text = "Original bins " + _snapshot.FirstBin.ToString(CultureInfo.InvariantCulture) + "–"
                + (_snapshot.FirstBin + _snapshot.Count - 1).ToString(CultureInfo.InvariantCulture) + " of "
                + _snapshot.TotalBins.ToString(CultureInfo.InvariantCulture) + selected
                + " · no interpolation; non-finite values are gaps; " + (_chart.IsFullView ? "FULL VIEW" : "CUSTOM VIEW")
                + " · gutter +" + _chart.AxisGutterExtra.ToString("0", CultureInfo.InvariantCulture) + " DIP.";
        }
        private static Button MakeButton(string text)
        { return new Button { Content = text, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 6, 3) }; }
        private static Brush Solid(byte r, byte g, byte b)
        { var b1 = new SolidColorBrush(Color.FromRgb(r, g, b)); b1.Freeze(); return b1; }
    }
}
