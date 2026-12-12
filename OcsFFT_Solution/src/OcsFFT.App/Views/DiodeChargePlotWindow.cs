using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiodeChargePlotWindow : Window
    {
        private readonly DiodeChargeAcReport _report;
        private readonly Canvas _canvas = new Canvas { Background = Brushes.White };
        private readonly ComboBox _metric = new ComboBox { MinWidth = 260, Margin = new Thickness(6) };
        private readonly TextBlock _status = new TextBlock { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
        private readonly Slider _sample = new Slider { Minimum = 0, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(10) };
        internal DiodeChargePlotWindow(DiodeChargeAcReport report)
        {
            _report = report ?? throw new ArgumentNullException(nameof(report));
            report.Validate();
            Title = "Explicit junction charge — paired sampled AC (not recovery/noise/thermal dynamics)";
            Width = 1040;
            Height = 720;
            MinWidth = 640;
            MinHeight = 480;
            var root = new DockPanel();
            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(new TextBlock
            {
                Text = "Blue: charge enabled. Orange: conduction-only where applicable. Log frequency; linear ordinate. Undefined floor-qualified samples are gaps, not zero. Extrema are sampled only.",
                Margin = new Thickness(8),
                TextWrapping = TextWrapping.Wrap
            });
            foreach (string label in new[] { "Output magnitude (peak V)", "Complex output change (V)", "Relative complex change (%)", "Principal phase change (deg)",
                "Maximum junction perturbation (peak V)", "Total perturbation average dissipation (W)", "Maximum original MNA relative residual" })
                _metric.Items.Add(label);
            _metric.SelectedIndex = 0;
            top.Children.Add(_metric);
            root.Children.Add(top);
            var bottom = new StackPanel();
            DockPanel.SetDock(bottom, Dock.Bottom);
            _sample.Maximum = report.Points.Count - 1;
            bottom.Children.Add(_sample);
            bottom.Children.Add(_status);
            root.Children.Add(bottom);
            root.Children.Add(_canvas);
            Content = root;
            _metric.SelectionChanged += (s, e) => Draw();
            _canvas.SizeChanged += (s, e) => Draw();
            _sample.ValueChanged += (s, e) => Draw();
            Loaded += (s, e) => Draw();
        }
        private double? Value(DiodeChargeAcPoint point, bool baseline)
        {
            if (baseline)
                return _metric.SelectedIndex == 0 ? (double?)point.ConductionOnlyOutput.Magnitude : null;
            switch (_metric.SelectedIndex)
            {
                case 0: return point.ChargeEnabledOutput.Magnitude;
                case 1: return point.ComplexChangeVolts;
                case 2: return point.RelativeComplexChangePercent;
                case 3: return point.PrincipalPhaseChangeDegrees;
                case 4:
                    double peak = 0;
                    foreach (var diode in point.Diodes)
                        peak = Math.Max(peak, diode.JunctionVoltagePeak.Magnitude);
                    return peak;
                case 5:
                    double power = 0;
                    foreach (var diode in point.Diodes)
                        power += diode.AverageSmallSignalWatts;
                    return power;
                case 6: return point.MaximumRelativeMnaResidual;
                default: return null;
            }
        }
        private static string N(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture);
        }
        private void Label(string text, double x, double y, Brush color)
        {
            var label = new TextBlock { Text = text, Foreground = color, FontSize = 11 };
            Canvas.SetLeft(label, x);
            Canvas.SetTop(label, y);
            _canvas.Children.Add(label);
        }
        private void Line(double x1, double y1, double x2, double y2, Brush color, double width = 1)
        {
            _canvas.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = color, StrokeThickness = width });
        }
        private void Draw()
        {
            _canvas.Children.Clear();
            double width = _canvas.ActualWidth;
            double height = _canvas.ActualHeight;
            if (width < 180 || height < 120)
                return;
            double left = 100, right = width - 30, top = 25, bottom = height - 55;
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            foreach (var point in _report.Points)
                foreach (bool baseline in new[] { false, true })
                {
                    double? value = Value(point, baseline);
                    if (value.HasValue)
                    {
                        min = Math.Min(min, value.Value);
                        max = Math.Max(max, value.Value);
                    }
                }
            if (!double.IsFinite(min) || !double.IsFinite(max))
            {
                Label("No floor-qualified observations for this metric.", 20, 20, Brushes.DarkRed);
                return;
            }
            if (min == max)
            {
                double pad = Math.Max(Math.Abs(min) * .05, min == 0 ? 1 : Math.Abs(min) * .01);
                min -= pad;
                max += pad;
            }
            double first = Math.Log10(_report.Points[0].FrequencyHz);
            double last = Math.Log10(_report.Points[_report.Points.Count - 1].FrequencyHz);
            Func<double, double> x = frequency => first == last ? (left + right) / 2 : left + (Math.Log10(frequency) - first) / (last - first) * (right - left);
            Func<double, double> y = value => bottom - (value - min) / (max - min) * (bottom - top);
            for (int tick = 0; tick <= 4; tick++)
            {
                double ordinate = min + (max - min) * tick / 4;
                double py = y(ordinate);
                Line(left, py, right, py, Brushes.LightGray);
                Label(N(ordinate), 4, py - 7, Brushes.Black);
                double logarithm = first + (last - first) * tick / 4;
                double px = first == last ? (left + right) / 2 : left + (right - left) * tick / 4;
                Line(px, top, px, bottom, Brushes.LightGray);
                Label(N(Math.Pow(10, logarithm)), px - 15, bottom + 8, Brushes.Black);
            }
            Label("Frequency (Hz), log scale", (left + right) / 2 - 80, bottom + 28, Brushes.Black);
            foreach (bool baseline in new[] { true, false })
            {
                Point? previous = null;
                Brush color = baseline ? Brushes.DarkOrange : Brushes.RoyalBlue;
                foreach (var point in _report.Points)
                {
                    double? value = Value(point, baseline);
                    if (!value.HasValue)
                    {
                        previous = null;
                        continue;
                    }
                    var current = new Point(x(point.FrequencyHz), y(value.Value));
                    if (previous.HasValue)
                        Line(previous.Value.X, previous.Value.Y, current.X, current.Y, color, 1.5);
                    var marker = new Ellipse { Width = 4, Height = 4, Fill = color };
                    Canvas.SetLeft(marker, current.X - 2);
                    Canvas.SetTop(marker, current.Y - 2);
                    _canvas.Children.Add(marker);
                    previous = current;
                }
            }
            int selected = Math.Min(_report.Points.Count - 1, Math.Max(0, (int)_sample.Value));
            var chosen = _report.Points[selected];
            Line(x(chosen.FrequencyHz), top, x(chosen.FrequencyHz), bottom, Brushes.DarkViolet);
            double? selectedValue = Value(chosen, false);
            _status.Text = "Sample " + (selected + 1) + "/" + _report.Points.Count + ": " + N(chosen.FrequencyHz) + " Hz; selected metric " +
                (selectedValue.HasValue ? N(selectedValue.Value) : "undefined below explicit floor") +
                "; excursion checks " + (chosen.AllExcursionChecksMet ? "met (not an accuracy guarantee)" : "NOT met; amplitude extrapolation flagged") +
                "; baseline " + N(chosen.ConductionOnlyOutput.Magnitude) + " peak V; charge " + N(chosen.ChargeEnabledOutput.Magnitude) + " peak V.";
        }
    }
}
