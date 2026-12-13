using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _lastDiodeThermalCsv;
        private async void OnDiodeThermal(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await RunDiodeThermal(false, e);
        }
        private async void OnMixedDiodeThermal(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await RunDiodeThermal(true, e);
        }
        private async void OnMixedThermalDynamics(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await RunDiodeThermal(true, e, true);
        }
        private async void OnThermalPulseEvolution(object sender, RoutedEventArgs e)
        { LabLogOperation();
            await RunDiodeThermal(true, e, false, true);
        }
        private async Task RunDiodeThermal(bool mixed, RoutedEventArgs e, bool localDynamics = false, bool evolve = false, bool operatingMap = false, bool noiseMap = false, bool modulation = false)
        {
            if (_passiveEffectBusy)
                return;
            if (_passiveCompilationFailure.Length > 0)
            {
                ResultBox.Text = "Diode thermal analysis refused: " + _passiveCompilationFailure;
                return;
            }
            if (RejectGeneratorAc() || RejectSupplyDynamicAnalysis())
                return;
            if (DiodeThermalAssumptionCheck.IsChecked != true)
            {
                ResultBox.Text = "Acknowledge generic XTI=3 / Eg=1.11eV temperature scaling, independent thermal lumps and user-assumed theta before solving.";
                return;
            }
            InvalidateRuntime(mixed ? "Mixed resistor/diode electrothermal DC selected" : "Diode-only lumped electrothermal DC selected");
            int epoch = _runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation = new CancellationTokenSource();
            var token = _auditCancellation.Token;
            _passiveEffectBusy = true;
            try
            {
                double theta = RuntimeNumber(DiodeThermalThetaBox.Text);
                double minKelvin = RuntimeNumber(DiodeThermalMinBox.Text);
                double maxKelvin = RuntimeNumber(DiodeThermalMaxBox.Text);
                string basis = DiodeThermalBasisBox.Text;
                int iterations;
                if (!int.TryParse(DiodeThermalIterationsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out iterations))
                    throw new ArgumentException("Use 2..64 maximum thermal iterations.");
                var settings = new DiodeThermalSettings(iterations, RuntimeNumber(DiodeThermalRelaxationBox.Text),
                    RuntimeNumber(DiodeThermalStepBox.Text), RuntimeNumber(DiodeThermalToleranceBox.Text));
                var graph = new CircuitGraph();
                foreach (var net in _graph.Nets)
                    graph.AddNet(net.Id, net.IsGround);
                var elements = new List<LabElement>(_unexpandedElements);
                if (_probe != null && _probeMode != ProbeLoadingMode.RealisticButExcluded)
                {
                    if (_groundNet.IsEmpty)
                        throw new ArgumentException("Probe loading needs a declared reference net.");
                    elements.AddRange(_probe.LoadElements(_groundNet));
                }
                var diodes = new List<DiodeElement>(_diodes);
                var specs = new List<DiodeThermalSpecification>();
                foreach (var diode in diodes)
                    specs.Add(new DiodeThermalSpecification(diode.Owner, theta, minKelvin, maxKelvin, basis));
                var values = new ValueMap();
                foreach (var id in _values.Ids)
                {
                    PartValue value;
                    if (_values.TryGet(id, out value))
                        values.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive,value.SourceDefinition,value.Junction));
                }
                var surfaces = mixed ? ThermalSurfaceText.Parse(ThermalSurfaceBox.Text) : null;
                var thermalLinks = mixed ? ThermalLinkText.Parse(MixedThermalLinksBox.Text) : null;
                var capacities = localDynamics || evolve || modulation ? DiodeThermalCapacityText.Parse(DiodeThermalCapacityBox.Text) : null;
                double perturbation = localDynamics || modulation ? RuntimeNumber(ThermalDerivativeStepBox.Text) : .001;
                ThermalEvolutionSettings evolution = null;
                ThermalPowerPulse pulse = null;
                if (evolve)
                {
                    int budget;
                    if (!int.TryParse(ThermalEvolutionBudgetBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out budget))
                        throw new ArgumentException("Use an integer thermal evolution DC-solve budget, 2..4096.");
                    evolution = new ThermalEvolutionSettings(RuntimeNumber(ThermalEvolutionDurationBox.Text),
                        RuntimeNumber(ThermalEvolutionMaxStepBox.Text), RuntimeNumber(ThermalEvolutionMinStepBox.Text), budget);
                    pulse = new ThermalPowerPulse(new ComponentInstanceId(ThermalPulseOwnerBox.Text.Trim()), RuntimeNumber(ThermalPulseWattsBox.Text),
                        RuntimeNumber(ThermalPulseStartBox.Text), RuntimeNumber(ThermalPulseStopBox.Text), ThermalPulseBasisBox.Text);
                }
                var mapRequest = operatingMap ? ElectrothermalMapText.Parse(OperatingMapRequestBox.Text) : null;
                ElectrothermalMapReport mapResult = null;
                var noiseSettings = noiseMap ? MixedNoiseMapText.Parse(MixedNoiseSettingsBox.Text) : null;
                MixedNoiseMapReport noiseResult = null;
                var modulationRequest = modulation ? ThermalModulationText.Parse(ThermalModulationRequestBox.Text) : null;
                ThermalModulationReport modulationResult = null;
                var measured = _measuredNet;
                var reference = _groundNet;
                double ambient = _ambientCelsius;
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = modulation ? "Solving accepted common local thermal model and small-signal heat modulation; electrically quasi-static, not ordinary electrical AC…"
                    : noiseMap ? "Solving complete common thermal/AC map and four source-law/transfer noise combinations; no partial result publication…"
                    : operatingMap ? "Solving complete common thermal map and paired frozen-temperature AC responses…"
                    : evolve ? "Solving initial mixed equilibrium then thermal pulse steps with repeated quasi-static electrical bias; no partial trajectory publication…"
                    : mixed ? "Solving common temperature-dependent resistor/diode bias; electrical coupling and explicit thermal links included…"
                    : "Iterating common diode electrical bias and independent user-specified thermal lumps; no scene mutation or stability certificate…";
                var output = await Task.Run(() =>
                {
                    if (modulation)
                    {
                        modulationResult = ThermalModulation.Run(graph, elements, values, diodes, specs, capacities,
                            ambient, settings, modulationRequest, measured, reference, thermalLinks, surfaces, perturbation, token);
                        return new[] { modulationResult.ToText(token), modulationResult.ToCsv(token) };
                    }
                    if (noiseMap)
                    {
                        noiseResult = MixedNoiseMap.Run(graph, elements, values, diodes, specs, settings,
                            mapRequest, noiseSettings, measured, reference, thermalLinks, surfaces, token);
                        mapResult = noiseResult.OperatingMap;
                        return new[] { noiseResult.ToText(token), noiseResult.ToCsv(token) };
                    }
                    if (operatingMap)
                    {
                        mapResult = ElectrothermalMap.Run(graph, elements, values, diodes, specs, settings,
                            mapRequest, measured, reference, thermalLinks, surfaces, token);
                        return new[] { mapResult.ToText(token), mapResult.ToCsv(token) };
                    }
                    if (evolve)
                    {
                        var trajectory = ThermalPulseEvolution.Run(graph, elements, values, diodes, specs, capacities,
                            thermalLinks, ambient, settings, evolution, pulse, token, surfaces);
                        return new[] { trajectory.ToText(token), trajectory.ToCsv(token) };
                    }
                    if (localDynamics)
                    {
                        var dynamics = MixedThermalLinearization.Run(graph, elements, values, diodes, specs, capacities,
                            ambient, settings, thermalLinks, perturbation, token, surfaces);
                        return new[] { dynamics.ToText(token), dynamics.ToCsv(token) };
                    }
                    if (mixed)
                    {
                        var combined = MixedElectrothermalDc.Solve(graph, elements, values, diodes, specs, ambient, settings, token, thermalLinks, surfaces);
                        token.ThrowIfCancellationRequested();
                        return new[] { combined.ToText(), combined.ToCsv() };
                    }
                    var report = DiodeThermalEquilibrium.Solve(graph, elements, values, diodes, specs, ambient, settings, token);
                    token.ThrowIfCancellationRequested();
                    var result = new[] { report.ToText(), report.ToCsv() };
                    token.ThrowIfCancellationRequested();
                    return result;
                }, token);
                if (epoch != _runtimeEpoch || token.IsCancellationRequested)
                    return;
                _lastThermalModulation = modulationResult;
                _lastMixedNoiseMap = noiseResult;
                _lastOperatingMap = mapResult;
                _lastAuditText = output[0];
                _lastDiodeThermalCsv = output[1];
                ResultBox.Text = _lastAuditText;
            }
            catch (OperationCanceledException)
            {
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Diode electrothermal analysis cancelled; no partial result published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Diode electrothermal analysis refused: " + ex.Message;
            }
            finally
            {
                _passiveEffectBusy = false;
            }
        }
        private void OnExportDiodeThermal(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastDiodeThermalCsv == null)
            {
                ResultBox.Text = "Run a current diode electrothermal analysis before export.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export latest thermal equilibrium, dynamics, trajectory, operating/noise map or harmonic modulation",
                Filter = "CSV (*.csv)|*.csv", DefaultExt = ".csv", AddExtension = true,
                FileName = "electrothermal-dc.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName, _lastDiodeThermalCsv, System.Text.Encoding.UTF8);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Diode electrothermal export failed: " + ex.Message;
            }
        }
    }
}
