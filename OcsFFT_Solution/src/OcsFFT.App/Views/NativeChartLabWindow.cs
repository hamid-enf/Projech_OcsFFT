// ENF OcsFFT — isolated experimental chart laboratory; synthetic data only.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Views
{
    public sealed class NativeChartLabWindow : Window
    {
        private readonly NativeChartSurface _chart;
        private readonly TextBlock _state;
        private readonly TextBlock _pointerState;
        private string _sampleName;
        private int _sampleCount;

        public NativeChartLabWindow()
        {
            Title = "ENF Chart Lab — Experimental · " + BuildInfo.Id;
            Width = 980;
            Height = 680;
            MinWidth = 640;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid(0x12, 0x17, 0x20);
            Foreground = Solid(0xE1, 0xE8, 0xF1);
            if (Application.Current != null && Application.Current.MainWindow != null)
                Icon = Application.Current.MainWindow.Icon;

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            header.Children.Add(new TextBlock { Text = "ENF CHART LAB", FontSize = 20, FontWeight = FontWeights.SemiBold });
            header.Children.Add(new TextBlock { Text = "EXPERIMENTAL · SYNTHETIC DATA ONLY · NO BOARD INPUT",
                Foreground = Solid(0xF0, 0xB8, 0x65), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            header.Children.Add(new TextBlock { Text = "Mouse: left click zooms in, right click zooms out; left drag pans, wheel zooms.",
                Foreground = Solid(0xA5, 0xB3, 0xC3), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var datasets = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var analog = Button("Analog clean");
            var analogGap = Button("Analog gap + peak");
            var digital = Button("Digital clean");
            var digitalGap = Button("Digital + gaps");
            analog.Click += delegate { LoadAnalog(false); };
            analogGap.Click += delegate { LoadAnalog(true); };
            digital.Click += delegate { LoadDigital(false); };
            digitalGap.Click += delegate { LoadDigital(true); };
            datasets.Children.Add(analog);
            datasets.Children.Add(analogGap);
            datasets.Children.Add(digital);
            datasets.Children.Add(digitalGap);
            Grid.SetRow(datasets, 1);
            root.Children.Add(datasets);

            var navigation = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var zoomIn = Button("Zoom in +");
            var zoomOut = Button("Zoom out -");
            var panLeft = Button("Move left");
            var panRight = Button("Move right");
            var fit = Button("Fit view");
            zoomIn.Click += delegate { _chart.ZoomIn(); };
            zoomOut.Click += delegate { _chart.ZoomOut(); };
            panLeft.Click += delegate { _chart.PanLeft(); };
            panRight.Click += delegate { _chart.PanRight(); };
            fit.Click += delegate { _chart.Fit(); };
            zoomIn.ToolTip = "Halve the visible time range around its centre.";
            zoomOut.ToolTip = "Expand the visible time range; it cannot exceed the full record.";
            fit.ToolTip = "Restore the full record. If already full, the range will not change.";
            navigation.Children.Add(zoomIn);
            navigation.Children.Add(zoomOut);
            navigation.Children.Add(panLeft);
            navigation.Children.Add(panRight);
            navigation.Children.Add(fit);
            Grid.SetRow(navigation, 2);
            root.Children.Add(navigation);

            _chart = new NativeChartSurface();
            Grid.SetRow(_chart, 3);
            root.Children.Add(_chart);

            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            _state = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xB6, 0xC4, 0xD4) };
            _pointerState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xA5, 0xB3, 0xC3),
                Margin = new Thickness(0, 3, 0, 0) };
            footer.Children.Add(_state);
            footer.Children.Add(_pointerState);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            _chart.ViewportChanged += OnViewportChanged;
            _chart.PointerChanged += OnPointerChanged;
            LoadAnalog(false);
        }

        private void LoadAnalog(bool testArtifacts)
        {
            NativeTrace trace = testArtifacts ? ChartLabSamples.AnalogWithArtifacts() : ChartLabSamples.AnalogClean();
            _sampleName = testArtifacts
                ? "Analog TEST: intentional peak at 0.268 s, gap at 0.45–0.49 s and a seam near 0.73 s"
                : "Analog CLEAN: no inserted peak or gaps";
            _sampleCount = trace.Count;
            _chart.SetTrace(trace, testArtifacts ? -1.4 : -0.8, testArtifacts ? 1.4 : 0.8);
        }

        private void LoadDigital(bool testArtifacts)
        {
            NativeTrace trace = testArtifacts ? ChartLabSamples.DigitalWithGaps() : ChartLabSamples.DigitalClean();
            _sampleName = testArtifacts
                ? "Digital TEST: intentional gaps near 0.42 s and 0.78 s"
                : "Digital CLEAN: no inserted gaps";
            _sampleCount = trace.Count;
            _chart.SetTrace(trace, -0.2, 1.2);
        }

        private void OnViewportChanged(object sender, EventArgs e)
        {
            NativeViewport view = _chart.Viewport;
            _state.Text = _sampleName + " · " + _sampleCount.ToString(CultureInfo.InvariantCulture) + " samples"
                + "\n" + (_chart.IsFullView ? "FULL VIEW" : "ZOOMED VIEW")
                + " · X " + view.XMin.ToString("0.######", CultureInfo.InvariantCulture)
                + "–" + view.XMax.ToString("0.######", CultureInfo.InvariantCulture) + " s"
                + " · " + _chart.DisplaySegmentCount.ToString(CultureInfo.InvariantCulture) + " visible segments"
                + " · " + _chart.NavigationMessage;
            UpdatePointerText();
        }

        private void OnPointerChanged(object sender, EventArgs e) { UpdatePointerText(); }

        private void UpdatePointerText()
        {
            double x, y;
            _pointerState.Text = _chart.TryGetPointer(out x, out y)
                ? "Pointer: X " + x.ToString("0.######", CultureInfo.InvariantCulture) + " s, Y "
                    + y.ToString("0.###", CultureInfo.InvariantCulture) + " (position only; not a measurement)"
                : "Pointer: move over plot (position only; not a measurement).";
        }

        private static Button Button(string text)
        {
            return new Button { Content = text, Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 4), MinWidth = 90 };
        }

        private static Brush Solid(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
