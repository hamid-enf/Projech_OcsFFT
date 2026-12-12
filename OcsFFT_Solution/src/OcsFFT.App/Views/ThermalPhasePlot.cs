using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class ThermalPhasePlot : Grid
    {
        private readonly ThermalModulationReport _report;
        private readonly ComboBox _owner;
        private readonly ComboBox _quantity;
        private readonly Canvas _canvas;
        private readonly TextBlock _readback;
        private IReadOnlyList<ThermalPhaseReadback> _samples;
        private readonly List<ThermalPhaseReadback> _selected = new List<ThermalPhaseReadback>();
        private int _frequencyIndex;
        private bool _ready;
        private double _minimum;
        private double _maximum;
        private double _plotWidth;
        private double _plotHeight;
        private const double MarginLeft = 95;
        private const double MarginTop = 25;
        internal ThermalPhasePlot(ThermalModulationReport report)
        {
            _report = report ?? throw new ArgumentNullException(nameof(report));
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var toolbar = new WrapPanel();
            _owner = new ComboBox { MinWidth = 140, Margin = new Thickness(4) };
            foreach (var node in report.Linearization.Equilibrium.Nodes)
                _owner.Items.Add(node.Component.Value);
            _owner.SelectedIndex = 0;
            toolbar.Children.Add(_owner);
            _quantity = new ComboBox { MinWidth = 240, Margin = new Thickness(4) };
            foreach (string name in new[] { "Temperature (K)", "Measured output (V)", "Terminal voltage (V)", "Terminal current (A)",
                "Electrical dissipation (W)", "Incremental external heat (W)", "Stored heat increment (J)", "Stored heat rate (W)" })
                _quantity.Items.Add(name);
            _quantity.SelectedIndex = 0;
            toolbar.Children.Add(_quantity);
            Children.Add(toolbar);
            _canvas = new Canvas { Background = Brushes.WhiteSmoke, ClipToBounds = true, MinHeight = 200 };
            SetRow(_canvas, 1);
            Children.Add(_canvas);
            _readback = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5) };
            SetRow(_readback, 2);
            Children.Add(_readback);
            _owner.SelectionChanged += (s, e) => { if (_ready) Draw(); };
            _quantity.SelectionChanged += (s, e) => { if (_ready) Draw(); };
            _canvas.SizeChanged += (s, e) => { if (_ready) Draw(); };
            _canvas.MouseMove += Hover;
            _canvas.MouseLeave += (s, e) => Explain();
            _ready = true;
            SelectFrequency(0);
        }
        internal void SelectFrequency(int index)
        {
            if (index < 0 || index >= _report.Points.Count)
                throw new ArgumentOutOfRangeException(nameof(index));
            _frequencyIndex = index;
            _samples = _report.Points[index].FrequencyHz == 0 ? null : _report.PhaseReadbacks(index, 64);
            Draw();
        }
        private static string N(double value)
        {
            return value.ToString("G5", CultureInfo.InvariantCulture);
        }
        private double Value(ThermalPhaseReadback row)
        {
            switch (_quantity.SelectedIndex)
            {
                case 0: return row.TemperatureKelvin;
                case 1: return row.MeasuredVoltage;
                case 2: return row.TerminalVoltage;
                case 3: return row.TerminalCurrent;
                case 4: return row.ElectricalPowerWatts;
                case 5: return row.IncrementalExternalHeatWatts;
                case 6: return row.StoredEnergyIncrementJoules;
                case 7: return row.StoredEnergyRateWatts;
                default: throw new InvalidOperationException("Unknown thermal phase plot quantity.");
            }
        }
        private void Label(string text, double left, double top)
        {
            var label = new TextBlock { Text = text, Foreground = Brushes.Black, FontSize = 11 };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            _canvas.Children.Add(label);
        }
        private void Line(double x0, double y0, double x1, double y1, Brush brush)
        {
            _canvas.Children.Add(new Line { X1 = x0, Y1 = y0, X2 = x1, Y2 = y1, Stroke = brush, StrokeThickness = 1 });
        }
        private double X(double phase)
        {
            return MarginLeft + phase / 360 * _plotWidth;
        }
        private double Y(double value)
        {
            return MarginTop + (1 - (value - _minimum) / (_maximum - _minimum)) * _plotHeight;
        }
        private void Explain()
        {
            _readback.Text = _samples == null ? "Zero Hz has no periodic waveform; inspect static complex susceptibility in the other tabs." :
                "Exact sinusoid reconstruction at 64 phase samples; line connectors are visual only. Not an independently integrated nonlinear trajectory. " +
                "Heat increments can be negative; no positive heater DC offset is inferred. Hover for actual samples.";
        }
        private void Draw()
        {
            _canvas.Children.Clear();
            _selected.Clear();
            Explain();
            if (_samples == null)
            {
                Label("Static susceptibility — no periodic phase trace", 12, 12);
                return;
            }
            if (_owner.SelectedIndex < 0 || _quantity.SelectedIndex < 0)
                return;
            var owner = _report.Linearization.Equilibrium.Nodes[_owner.SelectedIndex].Component;
            foreach (var row in _samples)
                if (row.Owner == owner)
                    _selected.Add(row);
            _plotWidth = _canvas.ActualWidth - MarginLeft - 25;
            _plotHeight = _canvas.ActualHeight - MarginTop - 55;
            if (_plotWidth <= 0 || _plotHeight <= 0 || _selected.Count == 0)
                return;
            _minimum = double.PositiveInfinity;
            _maximum = double.NegativeInfinity;
            foreach (var row in _selected)
            {
                double value = Value(row);
                if (!double.IsFinite(value))
                {
                    Label("Plot refused nonfinite retained sample", 12, 12);
                    return;
                }
                _minimum = Math.Min(_minimum, value);
                _maximum = Math.Max(_maximum, value);
            }
            double padding = _maximum == _minimum ? Math.Max(1e-12, Math.Abs(_maximum) * .01) : (_maximum - _minimum) * .05;
            _minimum -= padding;
            _maximum += padding;
            if (!double.IsFinite(_minimum) || !double.IsFinite(_maximum) || !double.IsFinite(_maximum - _minimum) || _maximum <= _minimum)
            {
                Label("Plot scale exceeds finite support; use numeric CSV", 12, 12);
                return;
            }
            for (int i = 0; i <= 4; i++)
            {
                double phase = 90.0 * i;
                double value = _minimum + (_maximum - _minimum) * i / 4;
                Line(X(phase), MarginTop, X(phase), MarginTop + _plotHeight, Brushes.LightGray);
                Line(MarginLeft, Y(value), MarginLeft + _plotWidth, Y(value), Brushes.LightGray);
                Label(N(phase), X(phase) - 8, MarginTop + _plotHeight + 5);
                Label(N(value), 5, Y(value) - 7);
            }
            Label(_quantity.SelectedItem.ToString(), MarginLeft, 3);
            Label("Phase (degrees) — reconstructed linear response", MarginLeft, MarginTop + _plotHeight + 28);
            var trace = new Polyline { Stroke = Brushes.DarkBlue, StrokeThickness = 2 };
            foreach (var row in _selected)
                trace.Points.Add(new Point(X(row.PhaseDegrees), Y(Value(row))));
            trace.Points.Add(new Point(X(360), Y(Value(_selected[0]))));
            _canvas.Children.Add(trace);
        }
        private void Hover(object sender, MouseEventArgs e)
        {
            if (_selected.Count == 0 || _plotWidth <= 0)
                return;
            double phase = Math.Max(0, Math.Min(360, (e.GetPosition(_canvas).X - MarginLeft) / _plotWidth * 360));
            int index = (int)Math.Round(phase / 360 * _selected.Count) % _selected.Count;
            var row = _selected[index];
            _readback.Text = "f=" + N(_report.Points[_frequencyIndex].FrequencyHz) + " Hz; " + row.Owner + "; phase " + N(row.PhaseDegrees) +
                " deg; " + _quantity.SelectedItem + " = " + N(Value(row)) + "; temperature bounds " +
                (row.WithinDeclaredTemperatureBounds ? "met" : "NOT met") + "; electrical dissipation " +
                (row.PredictedElectricalDissipationNonnegative ? "nonnegative" : "NEGATIVE linear extrapolation; not passive physical result");
        }
    }
}
