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
        private DiodeChargeAcReport _lastDiodeCharge;
        private string _lastDiodeChargeCsv;
        private void OnDiodeChargeRequestChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded)
                return;
            InvalidateRuntime("Explicit diode charge request changed");
        }
        private void OnLoadDiodeChargeRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load explicit junction charge request",
                Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                var info = new FileInfo(dialog.FileName);
                if (info.Length > 262144)
                    throw new ArgumentException("Charge request file exceeds 256 KiB UTF-8 budget.");
                string text = File.ReadAllText(dialog.FileName, Encoding.UTF8);
                var request = DiodeChargeAcText.Parse(text);
                DiodeChargeRequestBox.Text = DiodeChargeAcText.Format(request);
                ResultBox.Text = "Charge request loaded and parsed, not solved. Explicit model bases are user supplied, not calibrated by import.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                LabLogException(ex);
                ResultBox.Text = "Charge request import refused: " + ex.Message;
            }
        }
        private void OnSaveDiodeChargeRequest(object sender, RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                var request = DiodeChargeAcText.Parse(DiodeChargeRequestBox.Text);
                string text = DiodeChargeAcText.Format(request);
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save explicit junction charge request",
                    Filter = "Text (*.txt)|*.txt",
                    DefaultExt = ".txt",
                    AddExtension = true,
                    FileName = "diode-charge-request.txt"
                };
                if (dialog.ShowDialog(this) == true)
                    File.WriteAllText(dialog.FileName, text, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                LabLogException(ex);
                ResultBox.Text = "Charge request save refused: " + ex.Message;
            }
        }
        private async void OnDiodeChargeAc(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            if (_passiveCompilationFailure.Length > 0)
            {
                ResultBox.Text = "Charge AC refused: " + _passiveCompilationFailure;
                return;
            }
            if (RejectGeneratorAc() || RejectSupplyDynamicAnalysis())
                return;
            if (_measuredNet.IsEmpty || _groundNet.IsEmpty)
            {
                ResultBox.Text = "Select measured and reference nets before junction charge AC.";
                return;
            }
            InvalidateRuntime("Explicit diode junction charge AC selected");
            int epoch = _runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation = new CancellationTokenSource();
            var token = _auditCancellation.Token;
            _passiveEffectBusy = true;
            try
            {
                var request = DiodeChargeAcText.Parse(DiodeChargeRequestBox.Text);
                var graph = new CircuitGraph();
                foreach (var net in _graph.Nets)
                    graph.AddNet(net.Id, net.IsGround);
                var primitives = new List<LabElement>(_unexpandedElements);
                var diodes = new List<DiodeElement>(_diodes);
                var measured = _measuredNet;
                var reference = _groundNet;
                double ambient = _ambientCelsius;
                if (_probe != null && _probeMode != ProbeLoadingMode.RealisticButExcluded)
                    primitives.AddRange(_probe.LoadElements(reference));
                var values = new ValueMap();
                foreach (var id in _values.Ids)
                {
                    PartValue value;
                    if (_values.TryGet(id, out value))
                        values.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive,value.SourceDefinition,value.Junction));
                }
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = "Solving common DC bias, auditing dQ/dV and paired internal-Rs junction-charge AC. No transient recovery or thermal feedback is inferred…";
                DiodeChargeAcReport report = null;
                string text = null;
                string csv = null;
                await Task.Run(() =>
                {
                    report = DiodeChargeAc.Run(graph, primitives, values, diodes, request, ambient, measured, reference, token);
                    text = report.ToText(token);
                    csv = report.ToCsv(token) + "\n" + DiodeChargeDiagnostics.ToCsv(report, Math.Min(8, report.Points.Count), token);
                    token.ThrowIfCancellationRequested();
                }, token);
                if (epoch != _runtimeEpoch || token.IsCancellationRequested)
                    return;
                _lastDiodeCharge = report;
                _lastDiodeChargeCsv = csv;
                _lastAuditText = text;
                ResultBox.Text = text;
            }
            catch (OperationCanceledException)
            {
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Junction charge AC cancelled; no partial report published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Junction charge AC refused: " + ex.Message;
            }
            finally
            {
                _passiveEffectBusy = false;
            }
        }
        private void OnExportDiodeChargeAc(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastDiodeCharge == null || _lastDiodeChargeCsv == null)
            {
                ResultBox.Text = "Run a current-circuit junction charge analysis before export.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export explicit diode charge AC and sampled diagnostics",
                Filter = "CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "diode-junction-charge-ac.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                _lastDiodeCharge.Validate();
                File.WriteAllText(dialog.FileName, _lastDiodeChargeCsv, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Junction charge export refused: " + ex.Message;
            }
        }
        private void OnViewDiodeChargeAc(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastDiodeCharge == null)
            {
                ResultBox.Text = "Run a current junction-charge AC response first.";
                return;
            }
            try
            {
                _lastDiodeCharge.Validate();
                var window = new DiodeChargePlotWindow(_lastDiodeCharge) { Owner = this };
                window.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text = "Junction charge view refused: " + ex.Message;
            }
        }
    }
}
