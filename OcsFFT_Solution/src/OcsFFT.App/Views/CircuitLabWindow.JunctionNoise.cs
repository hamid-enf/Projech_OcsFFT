using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
        private JunctionNoiseReport _lastJunctionNoise;
        private string _lastJunctionNoiseCsv;
        private void OnJunctionNoiseRequestChanged(object sender, TextChangedEventArgs e)
        {
            if (IsLoaded)
                InvalidateRuntime("Junction charge/noise request changed");
        }
        private void OnLoadJunctionNoiseRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load restricted junction charge noise request",
                Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 262144)
                    throw new ArgumentException("Junction noise request exceeds 256 KiB file budget.");
                var request = JunctionNoiseText.Parse(File.ReadAllText(dialog.FileName, Encoding.UTF8));
                JunctionNoiseRequestBox.Text = JunctionNoiseText.Format(request);
                ResultBox.Text = "Junction noise request loaded. White carrier assumption and model attribution remain user assertions, not calibrated by import.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                LabLogException(ex);
                ResultBox.Text = "Junction noise import refused: " + ex.Message;
            }
        }
        private void OnSaveJunctionNoiseRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                string text = JunctionNoiseText.Format(JunctionNoiseText.Parse(JunctionNoiseRequestBox.Text));
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save explicit junction charge noise request",
                    Filter = "Text (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "junction-charge-noise-request.txt"
                };
                if (dialog.ShowDialog(this) == true)
                    File.WriteAllText(dialog.FileName, text, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                LabLogException(ex);
                ResultBox.Text = "Junction noise request save refused: " + ex.Message;
            }
        }
        private async void OnJunctionNoise(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            if (_passiveCompilationFailure.Length > 0)
            {
                ResultBox.Text = "Junction noise refused: " + _passiveCompilationFailure;
                return;
            }
            if (RejectGeneratorAc() || RejectSupplyDynamicAnalysis())
                return;
            InvalidateRuntime("Junction charge noise selected");
            int epoch = _runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation = new CancellationTokenSource();
            var token = _auditCancellation.Token;
            _passiveEffectBusy = true;
            try
            {
                var request = JunctionNoiseText.Parse(JunctionNoiseRequestBox.Text);
                var graph = new CircuitGraph();
                foreach (var net in _graph.Nets)
                    graph.AddNet(net.Id, net.IsGround);
                var primitives = new List<LabElement>(_unexpandedElements);
                var diodes = new List<DiodeElement>(_diodes);
                if (_probe != null && _probeMode != ProbeLoadingMode.RealisticButExcluded)
                    primitives.AddRange(_probe.LoadElements(request.Reference));
                var values = new ValueMap();
                foreach (var id in _values.Ids)
                {
                    PartValue value;
                    if (_values.TryGet(id, out value))
                        values.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive,value.SourceDefinition,value.Junction));
                }
                double ambient = _ambientCelsius;
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = "Solving common bias and paired two-channel internal junction/Rs noise transfers. White low-frequency source assumption only; no thermal feedback or recovery…";
                JunctionNoiseReport report = null;
                string text = null;
                string csv = null;
                await Task.Run(() =>
                {
                    report = JunctionNoiseSpectrum.Run(graph, primitives, values, diodes, request, ambient, token);
                    text = report.ToText(token);
                    csv = report.ToCsv(token) + "\n" + JunctionNoiseBands.ToCsv(report, 8, token) + "\n" +
                        JunctionNoiseTerminalAudit.ToCsv(report, token) + "\n" + JunctionNoiseComparison.ToCsv(report, token) + "\n" +
                        JunctionNoiseQuantiles.ToCsv(report, token);
                    token.ThrowIfCancellationRequested();
                }, token);
                if (epoch != _runtimeEpoch || token.IsCancellationRequested)
                    return;
                _lastJunctionNoise = report;
                _lastJunctionNoiseCsv = csv;
                _lastAuditText = text;
                ResultBox.Text = text;
            }
            catch (OperationCanceledException)
            {
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Junction charge/noise cancelled; no partial covariance or integral published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Junction noise refused: " + ex.Message;
            }
            finally
            {
                _passiveEffectBusy = false;
            }
        }
        private void OnExportJunctionNoise(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastJunctionNoise == null || _lastJunctionNoiseCsv == null)
            {
                ResultBox.Text = "Run a current-circuit junction-noise analysis before export.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export junction charge white-noise/covariance ledger",
                Filter = "CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "junction-charge-noise.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                _lastJunctionNoise.Validate();
                File.WriteAllText(dialog.FileName, _lastJunctionNoiseCsv, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Junction noise export refused: " + ex.Message;
            }
        }
        private void OnViewJunctionNoise(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastJunctionNoise == null)
            {
                ResultBox.Text = "Run a complete current-circuit junction-noise analysis first.";
                return;
            }
            try
            {
                _lastJunctionNoise.Validate();
                new JunctionNoiseWindow(_lastJunctionNoise) { Owner = this }.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Junction noise view refused: " + ex.Message;
            }
        }
    }
}
