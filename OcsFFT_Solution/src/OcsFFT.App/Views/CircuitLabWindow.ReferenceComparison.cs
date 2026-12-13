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
        private string _lastReferenceComparisonCsv;
        private async void OnCompareTwoPortReference(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy)
                return;
            if(_lastTwoPortSweep==null)
            {
                ResultBox.Text="Run a current-circuit two-port sweep before choosing a reference.";
                return;
            }
            var dialog=new Microsoft.Win32.OpenFileDialog
            {
                Title="Compare current two-port sweep to strict Touchstone 2 reference",
                Filter="Touchstone two-port (*.s2p)|*.s2p",CheckFileExists=true
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            var model=_lastTwoPortSweep;
            int epoch=_runtimeEpoch;
            _auditCancellation?.Cancel();
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            _lastReferenceComparisonCsv=null;
            try
            {
                var options=new TwoPortComparisonOptions(RuntimeNumber(ReferenceAbsoluteToleranceBox.Text),RuntimeNumber(ReferenceRelativeToleranceBox.Text),
                    ReferenceInterpolationCheck.IsChecked==true,RuntimeNumber(ReferenceMaximumGapBox.Text));
                string path=dialog.FileName;
                string label=System.IO.Path.GetFileName(path);
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Comparing exact complex S entries under explicit tolerances; no automatic calibration, reference renormalization or port reordering…";
                var report=await Task.Run(()=>
                {
                    token.ThrowIfCancellationRequested();
                    if(new System.IO.FileInfo(path).Length>2*1024*1024)
                        throw new ArgumentException("Reference file exceeds 2 MiB.");
                    byte[] bytes=System.IO.File.ReadAllBytes(path);
                    if(bytes.Length>2*1024*1024)
                        throw new ArgumentException("Reference file grew beyond 2 MiB during read.");
                    var reference=TouchstoneTwoPortReader.Read(System.Text.Encoding.UTF8.GetString(bytes));
                    var comparison=TwoPortReferenceComparison.Compare(model,reference,options,label,token);
                    comparison.ReferenceSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                    return comparison;
                },token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested||!ReferenceEquals(model,_lastTwoPortSweep))
                    return;
                _lastAuditText=report.ToText();
                _lastReferenceComparisonCsv=report.ToCsv();
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Reference comparison cancelled; no partial report published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Reference comparison refused/failed: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnExportReferenceComparison(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastReferenceComparisonCsv==null)
            {
                ResultBox.Text="Complete a current-sweep reference comparison before export.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export explicit-tolerance S reference comparison",
                Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="two-port-reference-comparison.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_lastReferenceComparisonCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Comparison export failed: "+ex.Message;
            }
        }
    }
}
