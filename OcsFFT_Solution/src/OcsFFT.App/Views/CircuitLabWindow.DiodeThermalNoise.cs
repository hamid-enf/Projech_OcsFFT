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
        private string _lastDiodeThermalNoiseCsv;
        private async void OnDiodeThermalNoise(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            if (_passiveCompilationFailure.Length > 0)
            {
                ResultBox.Text = "Thermal noise comparison refused: " + _passiveCompilationFailure;
                return;
            }
            if (RejectGeneratorAc() || RejectSupplyDynamicAnalysis())
                return;
            if (DiodeThermalAssumptionCheck.IsChecked != true || DiffusionNoiseAssumptionCheck.IsChecked != true)
            {
                ResultBox.Text = "Acknowledge BOTH generic diode thermal assumptions and restricted n=1 low-frequency diffusion-noise assumptions.";
                return;
            }
            if (NoiseThermalEquilibriumCheck.IsChecked == true)
            {
                ResultBox.Text = "This comparison supports diode-only thermal equilibrium; disable the separate resistor-heating option. Coupled resistor feedback is not ignored.";
                return;
            }
            if (_measuredNet.IsEmpty || _groundNet.IsEmpty)
            {
                ResultBox.Text = "Select measured/reference nets before thermal noise comparison.";
                return;
            }
            InvalidateRuntime("Accepted diode thermal bias / frozen noise comparison selected");
            int epoch = _runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation = new CancellationTokenSource();
            var token = _auditCancellation.Token;
            _passiveEffectBusy = true;
            try
            {
                int iterations;
                int points;
                int bands;
                if (!int.TryParse(DiodeThermalIterationsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out iterations) ||
                    !int.TryParse(NoisePointsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out points) ||
                    !int.TryParse(NoiseBandCountBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out bands))
                    throw new ArgumentException("Thermal iterations, noise points and audit bands must be integers within their documented limits.");
                var settings = new DiodeThermalSettings(iterations, RuntimeNumber(DiodeThermalRelaxationBox.Text),
                    RuntimeNumber(DiodeThermalStepBox.Text), RuntimeNumber(DiodeThermalToleranceBox.Text));
                var graph = new CircuitGraph();
                foreach (var net in _graph.Nets)
                    graph.AddNet(net.Id, net.IsGround);
                var primitives = new List<LabElement>(_unexpandedElements);
                var measured = _measuredNet;
                var reference = _groundNet;
                if (_probe != null && _probeMode != ProbeLoadingMode.RealisticButExcluded)
                    primitives.AddRange(_probe.LoadElements(reference));
                var diodes = new List<DiodeElement>(_diodes);
                var specs = new List<DiodeThermalSpecification>();
                double theta = RuntimeNumber(DiodeThermalThetaBox.Text);
                double minimum = RuntimeNumber(DiodeThermalMinBox.Text);
                double maximum = RuntimeNumber(DiodeThermalMaxBox.Text);
                string basis = DiodeThermalBasisBox.Text;
                foreach (var diode in diodes)
                    specs.Add(new DiodeThermalSpecification(diode.Owner, theta, minimum, maximum, basis));
                var values = new ValueMap();
                foreach (var id in _values.Ids)
                {
                    PartValue value;
                    if (_values.TryGet(id, out value))
                        values.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive,value.SourceDefinition,value.Junction));
                }
                double ambient = _ambientCelsius;
                double start = RuntimeNumber(FStartBox.Text);
                double stop = RuntimeNumber(FStopBox.Text);
                double pole = RuntimeNumber(NoiseReceiverPoleBox.Text);
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = "Solving diode thermal equilibrium, then identical-grid ambient/heated diffusion and Johnson spectra; all-or-nothing comparison…";
                var output = await Task.Run(() =>
                {
                    var report = DiodeThermalNoiseComparison.Run(graph, primitives, values, diodes, specs, settings,
                        ambient, start, stop, points, bands, measured, reference, pole, token);
                    token.ThrowIfCancellationRequested();
                    var result = new[] { report.ToText(token), report.ToCsv(token) };
                    token.ThrowIfCancellationRequested();
                    return result;
                }, token);
                if (epoch != _runtimeEpoch || token.IsCancellationRequested)
                    return;
                _lastAuditText = output[0];
                _lastDiodeThermalNoiseCsv = output[1];
                ResultBox.Text = _lastAuditText;
            }
            catch (OperationCanceledException)
            {
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Thermal noise comparison cancelled; no partial result published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Thermal noise comparison refused: " + ex.Message;
            }
            finally
            {
                _passiveEffectBusy = false;
            }
        }
        private void OnExportDiodeThermalNoise(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastDiodeThermalNoiseCsv == null)
            {
                ResultBox.Text = "Run a current accepted thermal noise comparison before export.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export thermal assumptions, both full spectra and signed source changes",
                Filter = "CSV (*.csv)|*.csv", DefaultExt = ".csv", AddExtension = true,
                FileName = "diode-thermal-noise-comparison.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName, _lastDiodeThermalNoiseCsv, System.Text.Encoding.UTF8);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Thermal noise comparison export failed: " + ex.Message;
            }
        }
    }
}
