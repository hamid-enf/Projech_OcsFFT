using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _lastLoadedTwoPortCsv;
        private async void OnLoadTwoPort(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_passiveEffectBusy)
                return;
            if (_lastTwoPortSweep == null)
            {
                ResultBox.Text = "Run a current-circuit two-port sweep before applying external small-signal terminations.";
                return;
            }
            if (LoadedTwoPortBiasCheck.IsChecked != true)
            {
                ResultBox.Text = "Acknowledge that external terminations do NOT recompute DC bias and the 1 V RMS source is infinitesimal normalization only.";
                return;
            }
            var original = _lastTwoPortSweep;
            int epoch = _runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation = new CancellationTokenSource();
            var token = _auditCancellation.Token;
            _passiveEffectBusy = true;
            _lastLoadedTwoPortCsv = null;
            try
            {
                var source = new TwoPortTermination(RuntimeNumber(LoadedSourceRBox.Text),
                    RuntimeNumber(LoadedSourceLBox.Text), RuntimeNumber(LoadedSourceCBox.Text));
                var load = new TwoPortTermination(RuntimeNumber(LoadedLoadRBox.Text),
                    RuntimeNumber(LoadedLoadLBox.Text), RuntimeNumber(LoadedLoadCBox.Text));
                OnOpenWorkspaceDock(new Button { Tag = "analysis" }, e);
                ResultBox.Text = "Solving explicit source/load small-signal RLC terminations from captured Z matrices; DC bias unchanged…";
                var output = await Task.Run(() =>
                {
                    var report = LoadedTwoPort.Run(original, source, load, token);
                    token.ThrowIfCancellationRequested();
                    string text = report.ToText();
                    string csv = report.ToCsv() + "\n# ORIGINAL TWO-PORT SWEEP / MODEL QUALIFICATIONS\n" + original.ToCsv();
                    token.ThrowIfCancellationRequested();
                    return new[] { text, csv };
                }, token);
                if (epoch != _runtimeEpoch || token.IsCancellationRequested || !ReferenceEquals(original, _lastTwoPortSweep))
                    return;
                _lastLoadedTwoPortCsv = output[1];
                _lastAuditText = output[0];
                ResultBox.Text = _lastAuditText;
            }
            catch (OperationCanceledException)
            {
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Loaded two-port analysis cancelled; no partial result published.";
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                LabLogException(ex);
                if (epoch == _runtimeEpoch)
                    ResultBox.Text = "Loaded two-port analysis refused: " + ex.Message;
            }
            finally
            {
                _passiveEffectBusy = false;
            }
        }
        private void OnExportLoadedTwoPort(object sender, RoutedEventArgs e)
        { LabLogOperation();
            if (_lastLoadedTwoPortCsv == null)
            {
                ResultBox.Text = "Run a current-circuit loaded two-port analysis before export.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export loaded two-port and original sweep diagnostics",
                Filter = "CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "loaded-two-port.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName, _lastLoadedTwoPortCsv, System.Text.Encoding.UTF8);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text = "Loaded two-port export failed: " + ex.Message;
            }
        }
    }
}
