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
        private string _lastRebiasedTerminationCsv;
        private async void OnRebiasedTermination(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            if (_passiveCompilationFailure.Length > 0)
            {
                ResultBox.Text = "Terminated rebias refused: " + _passiveCompilationFailure;
                return;
            }
            if (RejectGeneratorAc() || RejectSupplyDynamicAnalysis())
                return;
            if (RebiasedTerminationAssumptionCheck.IsChecked != true)
            {
                ResultBox.Text = "Acknowledge analysis-copy terminations, retained original DC sources, and infinitesimal AC normalization before rebias.";
                return;
            }
            InvalidateRuntime("Terminated circuit common DC rebias selected");
            int epoch = _runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation = new CancellationTokenSource();
            var token = _auditCancellation.Token;
            _passiveEffectBusy = true;
            try
            {
                int points;
                if (!int.TryParse(TwoPortSweepPointsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out points))
                    throw new ArgumentException("Use a terminated sweep point count from 3 to 513.");
                var first = new AcPort("Terminated input", new NetId(TwoPort1PositiveBox.Text.Trim()),
                    new NetId(TwoPort1NegativeBox.Text.Trim()), RuntimeNumber(TwoPort1ReferenceBox.Text));
                var second = new AcPort("Terminated output", new NetId(TwoPort2PositiveBox.Text.Trim()),
                    new NetId(TwoPort2NegativeBox.Text.Trim()), RuntimeNumber(TwoPort2ReferenceBox.Text));
                var source = new TwoPortTermination(RuntimeNumber(LoadedSourceRBox.Text),
                    RuntimeNumber(LoadedSourceLBox.Text), RuntimeNumber(LoadedSourceCBox.Text));
                var load = new TwoPortTermination(RuntimeNumber(LoadedLoadRBox.Text),
                    RuntimeNumber(LoadedLoadLBox.Text), RuntimeNumber(LoadedLoadCBox.Text));
                double dc = RuntimeNumber(TerminationSourceDcBox.Text);
                double start = RuntimeNumber(FStartBox.Text);
                double stop = RuntimeNumber(FStopBox.Text);
                double ambient = _ambientCelsius;
                var graph = new CircuitGraph();
                foreach (var net in _graph.Nets)
                    graph.AddNet(net.Id, net.IsGround);
                var elements = new List<LabElement>(_unexpandedElements);
                var diodes = new List<DiodeElement>(_diodes);
                if (_probe != null && _probeMode != ProbeLoadingMode.RealisticButExcluded)
                {
                    if (_groundNet.IsEmpty)
                        throw new ArgumentException("Probe loading requires a declared reference net.");
                    elements.AddRange(_probe.LoadElements(_groundNet));
                }
                var values = new ValueMap();
                foreach (var id in _values.Ids)
                {
                    PartValue value;
                    if (_values.TryGet(id, out value))
                        values.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive,value.SourceDefinition,value.Junction));
                }
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = "Stamping explicit source/load into analysis copy; recomputing common DC bias, then sweeping local AC derivatives…";
                var output = await Task.Run(() =>
                {
                    var report = RebiasedTermination.Run(graph, elements, values, diodes, first, second,
                        source, load, dc, start, stop, points, ambient, token);
                    token.ThrowIfCancellationRequested();
                    var result = new[] { report.ToText(), report.ToCsv() };
                    token.ThrowIfCancellationRequested();
                    return result;
                }, token);
                if (epoch != _runtimeEpoch || token.IsCancellationRequested)
                    return;
                _lastAuditText = output[0];
                _lastRebiasedTerminationCsv = output[1];
                ResultBox.Text = _lastAuditText;
            }
            catch (OperationCanceledException)
            {
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Terminated rebias cancelled; no partial result published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Terminated rebias refused: " + ex.Message;
            }
            finally
            {
                _passiveEffectBusy = false;
            }
        }
        private void OnExportRebiasedTermination(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastRebiasedTerminationCsv == null)
            {
                ResultBox.Text = "Run a current terminated common-bias analysis before export.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export recomputed terminated bias and AC response",
                Filter = "CSV (*.csv)|*.csv", DefaultExt = ".csv", AddExtension = true,
                FileName = "terminated-rebiased-response.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName, _lastRebiasedTerminationCsv, System.Text.Encoding.UTF8);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Terminated rebias export failed: " + ex.Message;
            }
        }
    }
}
