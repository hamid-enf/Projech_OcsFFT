// ENF OcsFFT — isolated experimental chart laboratory; synthetic data only.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public sealed class NativeChartLabWindow : Window
    {
        private readonly NativeChartSurface _chart;
        private readonly TextBlock _state;
        private string _sampleName;
        private int _sampleCount;

        public NativeChartLabWindow()
        {
            Title = "ENF Chart Lab — Experimental";
            Width = 980;
            Height = 640;
            MinWidth = 640;
            MinHeight = 430;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid(0x12, 0x17, 0x20);
            Foreground = Solid(0xE1, 0xE8, 0xF1);
            if (Application.Current != null && Application.Current.MainWindow != null)
                Icon = Application.Current.MainWindow.Icon;

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            header.Children.Add(new TextBlock { Text = "ENF CHART LAB", FontSize = 20, FontWeight = FontWeights.SemiBold });
            header.Children.Add(new TextBlock { Text = "EXPERIMENTAL · SYNTHETIC DATA ONLY · NO BOARD INPUT",
                Foreground = Solid(0xF0, 0xB8, 0x65), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            var analog = Button("Analog + gap");
            var digital = Button("Digital + gap");
            var fit = Button("Fit view");
            analog.Click += delegate { LoadAnalog(); };
            digital.Click += delegate { LoadDigital(); };
            fit.Click += delegate { _chart.Fit(); };
            tools.Children.Add(analog);
            tools.Children.Add(digital);
            tools.Children.Add(fit);
            tools.Children.Add(new TextBlock { Text = "Wheel: zoom   ·   Left drag: pan", VerticalAlignment = VerticalAlignment.Center,
                Foreground = Solid(0xA5, 0xB3, 0xC3), Margin = new Thickness(10, 0, 0, 0) });
            Grid.SetRow(tools, 1);
            root.Children.Add(tools);

            _chart = new NativeChartSurface();
            _chart.ViewportChanged += OnViewportChanged;
            Grid.SetRow(_chart, 2);
            root.Children.Add(_chart);

            _state = new TextBlock { Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xB6, 0xC4, 0xD4) };
            Grid.SetRow(_state, 3);
            root.Children.Add(_state);
            LoadAnalog();
        }

        private void LoadAnalog()
        {
            NativeTrace trace = ChartLabSamples.Analog();
            _sampleName = "Analog: sine, single-sample peak and gaps";
            _sampleCount = trace.Count;
            _chart.SetTrace(trace, -1.4, 1.4);
        }

        private void LoadDigital()
        {
            NativeTrace trace = ChartLabSamples.Digital();
            _sampleName = "Digital: explicit steps and gaps";
            _sampleCount = trace.Count;
            _chart.SetTrace(trace, -0.2, 1.2);
        }

        private void OnViewportChanged(object sender, EventArgs e)
        {
            NativeViewport view = _chart.Viewport;
            _state.Text = _sampleName + " · " + _sampleCount.ToString(CultureInfo.InvariantCulture)
                + " samples · X " + view.XMin.ToString("0.######", CultureInfo.InvariantCulture)
                + "–" + view.XMax.ToString("0.######", CultureInfo.InvariantCulture)
                + " s · " + _chart.DisplaySegmentCount.ToString(CultureInfo.InvariantCulture)
                + " visible segments\nWPF drawing path; actual hardware/software acceleration depends on Windows. Not SciChart parity or a benchmark.";
        }

        private static Button Button(string text)
        {
            return new Button { Content = text, Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0), MinWidth = 90 };
        }

        private static Brush Solid(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
