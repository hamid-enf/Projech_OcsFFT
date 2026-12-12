using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class ThermalModulationWindow : Window
    {
        private readonly ThermalModulationReport _report;
        private readonly ComboBox _frequency;
        private readonly TextBox _summary;
        private readonly DataGrid _nodes;
        private readonly DataGrid _impedance;
        private readonly DataGrid _derivatives;
        private readonly DataGrid _extrema;
        private readonly DataGrid _trials;
        private readonly ThermalPhasePlot _phasePlot;
        private sealed class ImpedanceCell
        {
            public string Observed { get; set; }
            public string Driven { get; set; }
            public double RealKelvinPerWatt { get; set; }
            public double ImaginaryKelvinPerWatt { get; set; }
            public double MagnitudeKelvinPerWatt { get; set; }
            public double PhaseDegrees { get; set; }
        }
        private sealed class DerivativeCell
        {
            public string ObservedOwner { get; set; }
            public string TemperatureOwner { get; set; }
            public double VoltagePerKelvin { get; set; }
            public double CurrentPerKelvin { get; set; }
            public double PowerWattsPerKelvin { get; set; }
            public double MeasuredVoltagePerKelvin { get; set; }
        }
        private sealed class NodeCell
        {
            public string Owner { get; set; }
            public bool Fixed { get; set; }
            public double TemperatureRealKelvin { get; set; }
            public double TemperatureImaginaryKelvin { get; set; }
            public double TemperaturePeakKelvin { get; set; }
            public double? PhaseDegrees { get; set; }
            public Complex ElectricalPowerWatts { get; set; }
            public Complex ExternalHeatWatts { get; set; }
            public Complex StoredHeatRateWatts { get; set; }
            public Complex ThetaPathWatts { get; set; }
            public Complex SurfacePathWatts { get; set; }
            public Complex ConductedOutWatts { get; set; }
            public Complex SinkWatts { get; set; }
            public Complex BalanceResidualWatts { get; set; }
            public Complex TerminalVoltage { get; set; }
            public Complex TerminalCurrent { get; set; }
            public double PredictedMinimumKelvin { get; set; }
            public double PredictedMaximumKelvin { get; set; }
            public bool WithinDeclaredBounds { get; set; }
            public bool WithinPeakBudget { get; set; }
        }
        internal ThermalModulationWindow(Window owner, ThermalModulationReport report)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            report.Validate();
            _report = report;
            Owner = owner;
            Title = "Thermal harmonic response snapshot — electrical DC readback, not full electrical AC";
            Width = 1200;
            Height = 800;
            MinWidth = 800;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var root = new DockPanel { Margin = new Thickness(8) };
            var toolbar = new WrapPanel();
            DockPanel.SetDock(toolbar, Dock.Top);
            root.Children.Add(toolbar);
            _frequency = new ComboBox { MinWidth = 220, Margin = new Thickness(4) };
            foreach (var point in report.Points)
                _frequency.Items.Add(N(point.FrequencyHz) + " Hz" + (point.ExcursionChecksMet ? "" : " · EXCURSION FLAG"));
            _frequency.SelectedIndex = 0;
            toolbar.Children.Add(_frequency);
            var export = new Button { Content = "Export complete thermal modulation CSV", Margin = new Thickness(4) };
            export.Click += Export;
            toolbar.Children.Add(export);
            var notice = new TextBlock
            {
                Text = "Read-only historical snapshot. Heat phasors are PEAK increments about DC heating; negative half-cycle requires adequate heater offset. Electrical network assumed to settle instantaneously relative to thermal modulation.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4)
            };
            DockPanel.SetDock(notice, Dock.Top);
            root.Children.Add(notice);
            var tabs = new TabControl();
            _summary = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            tabs.Items.Add(new TabItem { Header = "Readback / assumptions", Content = _summary });
            _phasePlot = new ThermalPhasePlot(report);
            tabs.Items.Add(new TabItem { Header = "Reconstructed phase plot", Content = _phasePlot });
            var conditions = AddTable(tabs, "Condition / static / inertial limits");
            conditions.ItemsSource = report.FrequencyConditions();
            var ports = report.HeatPorts();
            var thermalPorts = AddTable(tabs, "Unwrapped thermal port phase");
            thermalPorts.ItemsSource = ports.ThermalPorts;
            var electricalPorts = AddTable(tabs, "Measured voltage / heat ports");
            electricalPorts.ItemsSource = ports.ElectricalPorts;
            _nodes = AddTable(tabs, "Complex heat balance");
            _impedance = AddTable(tabs, "All unit-heat impedances");
            _derivatives = AddTable(tabs, "Electrical DC sensitivities");
            _extrema = AddTable(tabs, "Sampled impedance maxima");
            _trials = AddTable(tabs, "Common DC derivative trials");
            _extrema.ItemsSource = report.ImpedanceExtrema;
            _trials.ItemsSource = report.Derivatives.Trials;
            var derivatives = new List<DerivativeCell>();
            for (int row = 0; row < report.Linearization.Equilibrium.Nodes.Count; row++)
                for (int col = 0; col < report.Linearization.States.Count; col++)
                    derivatives.Add(new DerivativeCell
                    {
                        ObservedOwner = report.Linearization.Equilibrium.Nodes[row].Component.Value,
                        TemperatureOwner = report.Linearization.States[col].Component.Value,
                        VoltagePerKelvin = report.Derivatives.VoltagePerKelvin[row, col],
                        CurrentPerKelvin = report.Derivatives.CurrentPerKelvin[row, col],
                        PowerWattsPerKelvin = report.Derivatives.PowerWattsPerKelvin[row, col],
                        MeasuredVoltagePerKelvin = report.Derivatives.OutputVoltagePerKelvin[col]
                    });
            _derivatives.ItemsSource = derivatives;
            root.Children.Add(tabs);
            Content = root;
            _frequency.SelectionChanged += (s, e) => Select();
            Select();
        }
        private static string N(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture);
        }
        private static DataGrid AddTable(TabControl tabs, string header)
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                EnableRowVirtualization = true,
                EnableColumnVirtualization = true
            };
            tabs.Items.Add(new TabItem { Header = header, Content = grid });
            return grid;
        }
        private void Select()
        {
            int index = _frequency.SelectedIndex;
            if (index < 0)
                return;
            var point = _report.Points[index];
            _phasePlot.SelectFrequency(index);
            var nodes = new List<NodeCell>();
            foreach (var node in point.Nodes)
                nodes.Add(new NodeCell
                {
                    Owner = node.Owner.Value,
                    Fixed = node.FixedTemperature,
                    TemperatureRealKelvin = node.TemperaturePeakKelvin.Real,
                    TemperatureImaginaryKelvin = node.TemperaturePeakKelvin.Imaginary,
                    TemperaturePeakKelvin = node.TemperaturePeakKelvin.Magnitude,
                    PhaseDegrees = node.TemperaturePhaseDegrees,
                    ElectricalPowerWatts = node.ElectricalPowerPeakWatts,
                    ExternalHeatWatts = node.ExternalHeatPeakWatts,
                    StoredHeatRateWatts = node.StoredHeatRatePeakWatts,
                    ThetaPathWatts = node.AmbientHeatPeakWatts,
                    SurfacePathWatts = node.SurfaceHeatPeakWatts,
                    ConductedOutWatts = node.ConductedOutPeakWatts,
                    SinkWatts = node.IsothermalSinkHeatPeakWatts,
                    BalanceResidualWatts = node.BalanceResidualPeakWatts,
                    TerminalVoltage = node.TerminalVoltagePeak,
                    TerminalCurrent = node.TerminalCurrentPeak,
                    PredictedMinimumKelvin = node.PredictedMinimumKelvin,
                    PredictedMaximumKelvin = node.PredictedMaximumKelvin,
                    WithinDeclaredBounds = node.WithinDeclaredTemperatureBounds,
                    WithinPeakBudget = node.WithinRequestedPeakBudget
                });
            _nodes.ItemsSource = nodes;
            var impedance = new List<ImpedanceCell>();
            for (int row = 0; row < _report.Linearization.States.Count; row++)
                for (int col = 0; col < _report.Linearization.States.Count; col++)
                {
                    var value = point.ImpedanceKelvinPerWatt[row, col];
                    impedance.Add(new ImpedanceCell
                    {
                        Observed = _report.Linearization.States[row].Component.Value,
                        Driven = _report.Linearization.States[col].Component.Value,
                        RealKelvinPerWatt = value.Real,
                        ImaginaryKelvinPerWatt = value.Imaginary,
                        MagnitudeKelvinPerWatt = value.Magnitude,
                        PhaseDegrees = Math.Atan2(value.Imaginary, value.Real) * 180 / Math.PI
                    });
                }
            _impedance.ItemsSource = impedance;
            var text = new StringBuilder();
            text.Append("Frequency ").Append(N(point.FrequencyHz)).Append(" Hz; delta output ").Append(point.OutputVoltagePeak)
                .Append(" peak V, about DC ").Append(N(_report.Derivatives.BaselineOutputVoltage)).AppendLine(" V");
            text.Append("Measured/reference: ").Append(_report.Measured).Append(" / ").AppendLine(_report.Reference.Value);
            text.Append("Computed sufficient local decay: ").AppendLine(_report.SufficientComputedDecayMet ? "met for computed matrix only" : "NOT met; formal response only, not attracting periodic state");
            text.Append("Excursion checks: ").AppendLine(point.ExcursionChecksMet ? "met; not a nonlinear error guarantee" : "NOT met; do not accept extrapolated amplitudes as physical predictions");
            text.Append("Linear/heat residual ").Append(N(point.MaximumRelativeLinearResidual)).Append(" / ")
                .Append(N(point.MaximumRelativeHeatBalanceResidual)).AppendLine();
            text.Append("User basis: ").AppendLine(_report.Request.Basis);
            text.AppendLine("All unit-heat columns are normalized K/W. Unit watt is not a finite-signal experiment or a scene heater.");
            text.AppendLine("Electrical sensitivities are DC derivatives at common mixed bias. Electrical C/L dynamics and diode charge are absent, so this is not full electrical AC.");
            text.AppendLine("Heat phasor ledgers sum as signed complex quantities, not magnitudes. j*omega*C*deltaT is heat storage rate, not average heat dissipation.");
            text.AppendLine("Bounds are the existing thermal node model bounds plus user peak budget; flags do not quantify nonlinear truncation error.");
            text.AppendLine("At zero Hz this is algebraic static susceptibility. Complex zero-Hz normalization is not a physical two-phase DC heater.");
            text.AppendLine("\nACCEPTED COMMON EQUILIBRIUM / EXPLICIT MODEL ASSUMPTIONS");
            text.Append(_report.Linearization.Equilibrium.ToText());
            _summary.Text = text.ToString();
        }
        private void Export(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export all harmonic points, heat balances and original derivative/bias history",
                Filter = "CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "thermal-harmonic-response.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName, _report.ToCsv(), new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, ex.Message, "Thermal modulation export refused", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
