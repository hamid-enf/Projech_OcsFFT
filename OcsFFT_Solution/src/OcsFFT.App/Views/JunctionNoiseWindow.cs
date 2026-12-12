using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class JunctionNoiseWindow : Window
    {
        private readonly JunctionNoiseReport _report;
        private readonly Canvas _plot = new Canvas { Background = Brushes.White };
        private readonly ComboBox _metric = new ComboBox { Margin = new Thickness(6), MinWidth = 260 };
        private readonly ComboBox _source = new ComboBox { Margin = new Thickness(6), MinWidth = 260 };
        private readonly TextBlock _readback = new TextBlock { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
        private readonly Slider _sample = new Slider { Minimum = 0, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(8) };
        internal JunctionNoiseWindow(JunctionNoiseReport report)
        {
            _report = report ?? throw new ArgumentNullException(nameof(report));
            report.Validate();
            Title = "Junction charge noise — historical finite-band snapshot";
            Width = 1100;
            Height = 760;
            MinWidth = 680;
            MinHeight = 500;
            var root = new DockPanel();
            var controls = new StackPanel();
            DockPanel.SetDock(controls, Dock.Top);
            controls.Children.Add(new TextBlock
            {
                Text = "Blue charge enabled; orange memoryless. Log frequency, linear ordinate; undefined coherence/phase are gaps. One-sided PSD, no RMS phasor 1/2. Explicit white source assumption does not certify broadband physics.",
                Margin = new Thickness(8),
                TextWrapping = TextWrapping.Wrap
            });
            var selectors = new WrapPanel();
            foreach (string name in new[] { "A amplitude density (V/√Hz)", "B amplitude density (V/√Hz)", "A-B amplitude density (V/√Hz)",
                "Cross PSD real (V²/Hz)", "Cross PSD imaginary (V²/Hz)", "Coherence", "Cross phase (principal deg)", "Cumulative A variance (V²)",
                "Cumulative B variance (V²)", "Cumulative A-B variance (V²)" })
                _metric.Items.Add(name);
            _metric.SelectedIndex = 0;
            _source.Items.Add("All independent sources");
            for (int i = 0; i < report.Sources.Count; i++)
                _source.Items.Add(i + ": " + report.Sources[i].Owner + " / " + report.Sources[i].Kind);
            _source.SelectedIndex = 0;
            selectors.Children.Add(_metric);
            selectors.Children.Add(_source);
            controls.Children.Add(selectors);
            root.Children.Add(controls);
            var footer = new StackPanel();
            DockPanel.SetDock(footer, Dock.Bottom);
            _sample.Maximum = report.Points.Count - 1;
            footer.Children.Add(_sample);
            footer.Children.Add(_readback);
            root.Children.Add(footer);
            root.Children.Add(_plot);
            Content = root;
            _metric.SelectionChanged += (s, e) => Draw();
            _source.SelectionChanged += (s, e) => Draw();
            _sample.ValueChanged += (s, e) => Draw();
            _plot.SizeChanged += (s, e) => Draw();
            Loaded += (s, e) => Draw();
        }
        private double? Value(JunctionNoisePower power)
        {
            switch (_metric.SelectedIndex)
            {
                case 0: return Math.Sqrt(power.A);
                case 1: return Math.Sqrt(power.B);
                case 2: return Math.Sqrt(power.Difference);
                case 3: return power.Cross.Real;
                case 4: return power.Cross.Imaginary;
                case 5: return power.Coherence;
                case 6: return power.CrossPhaseDegrees;
                case 7: return power.A;
                case 8: return power.B;
                case 9: return power.Difference;
                default: return null;
            }
        }
        private double?[] Values(bool charged)
        {
            var values = new double?[_trace.Points.Count];
            for (int i = 0; i < values.Length; i++)
            {
                var point = _trace.Points[i];
                var power = _metric.SelectedIndex < 7 ? (charged ? point.Charged : point.Memoryless) :
                    (charged ? point.CumulativeCharged : point.CumulativeMemoryless);
                values[i] = Value(power);
            }
            return values;
        }
        private JunctionNoiseTrace _trace;
        private int _traceSource = -2;
        private static string N(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture);
        }
        private void Text(string text, double x, double y)
        {
            var block = new TextBlock { Text = text, FontSize = 11, Foreground = Brushes.Black };
            Canvas.SetLeft(block, x);
            Canvas.SetTop(block, y);
            _plot.Children.Add(block);
        }
        private void Line(double x1, double y1, double x2, double y2, Brush color, double thickness = 1)
        {
            _plot.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = color, StrokeThickness = thickness });
        }
        private void Draw()
        {
            _plot.Children.Clear();
            if (_plot.ActualWidth < 240 || _plot.ActualHeight < 150 || _source.SelectedIndex < 0)
                return;
            if (_trace == null || _traceSource != _source.SelectedIndex)
            {
                int index = _source.SelectedIndex - 1;
                _trace = JunctionNoiseTrace.Create(_report, index < 0 ? null : new[] { index }, _source.SelectedItem.ToString());
                _traceSource = _source.SelectedIndex;
            }
            var charged = Values(true);
            var memoryless = Values(false);
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            foreach (var series in new[] { charged, memoryless })
                foreach (double? value in series)
                    if (value.HasValue)
                    {
                        min = Math.Min(min, value.Value);
                        max = Math.Max(max, value.Value);
                    }
            if (!double.IsFinite(min) || !double.IsFinite(max))
            {
                Text("No defined auto/cross power for this metric and source.", 20, 20);
                return;
            }
            if (min == max)
            {
                double pad = min == 0 ? 1 : Math.Abs(min) * .05;
                min -= pad;
                max += pad;
            }
            double left = 110, right = _plot.ActualWidth - 25, top = 20, bottom = _plot.ActualHeight - 55;
            double lo = Math.Log10(_report.Request.Band.StartHz), hi = Math.Log10(_report.Request.Band.StopHz);
            Func<int, double> x = i => left + (Math.Log10(_report.Points[i].FrequencyHz) - lo) / (hi - lo) * (right - left);
            Func<double, double> y = value => bottom - (value - min) / (max - min) * (bottom - top);
            for (int tick = 0; tick <= 4; tick++)
            {
                double fraction = tick / 4.0;
                double py = bottom - fraction * (bottom - top);
                double px = left + fraction * (right - left);
                Line(left, py, right, py, Brushes.LightGray);
                Line(px, top, px, bottom, Brushes.LightGray);
                Text(N(min + fraction * (max - min)), 4, py - 7);
                Text(N(Math.Pow(10, lo + fraction * (hi - lo))), px - 15, bottom + 7);
            }
            Text("Frequency (Hz), log scale", (left + right) / 2 - 80, bottom + 28);
            for (int model = 0; model < 2; model++)
            {
                var series = model == 0 ? charged : memoryless;
                Brush color = model == 0 ? Brushes.RoyalBlue : Brushes.DarkOrange;
                Point? previous = null;
                for (int i = 0; i < series.Length; i++)
                {
                    if (!series[i].HasValue)
                    {
                        previous = null;
                        continue;
                    }
                    var current = new Point(x(i), y(series[i].Value));
                    if (previous.HasValue)
                        Line(previous.Value.X, previous.Value.Y, current.X, current.Y, color, 1.5);
                    previous = current;
                }
            }
            int selected = Math.Max(0, Math.Min(charged.Length - 1, (int)_sample.Value));
            Line(x(selected), top, x(selected), bottom, Brushes.DarkViolet);
            _readback.Text = "Sample " + (selected + 1) + "/" + charged.Length + ": " + N(_report.Points[selected].FrequencyHz) +
                " Hz; charge " + (charged[selected].HasValue ? N(charged[selected].Value) : "undefined") + "; memoryless " +
                (memoryless[selected].HasValue ? N(memoryless[selected].Value) : "undefined") +
                ". Principal cross phase can wrap; no delay/group-delay interpretation. Source contributions are uncorrelated with each other, not between the two output channels.";
        }
    }
}
