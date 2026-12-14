using System;
using System.Collections.Generic;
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
        private string _lastSensitivityCsv;
        private async void OnRunAcSensitivity(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy)
                return;
            if(_passiveCompilationFailure.Length>0)
            {
                ResultBox.Text="Local sensitivity refused: "+_passiveCompilationFailure;
                return;
            }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis())
                return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty)
            {
                ResultBox.Text="Select measured/reference nets before local sensitivity.";
                return;
            }
            InvalidateRuntime("Local rebiasing sensitivity selected");
            int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            _lastSensitivityCsv=null;
            try
            {
                double step=RuntimeNumber(SensitivityStepBox.Text);
                double frequency=RuntimeNumber(FrequencyBox.Text);
                double ambient=_ambientCelsius;
                bool coefficients=UncertaintyCoefficientsCheck.IsChecked==true;
                var graph=new CircuitGraph();
                foreach(var net in _graph.Nets)
                    graph.AddNet(net.Id,net.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements);
                var diodes=new List<DiodeElement>(_diodes);
                var drive=AcExcitations();
                var measured=_measuredNet;
                var reference=_groundNet;
                if(_probe!=null&&_probeMode!=ProbeLoadingMode.RealisticButExcluded)
                    primitives.AddRange(_probe.LoadElements(reference));
                var values=new ValueMap();
                foreach(var id in _values.Ids)
                {
                    PartValue value;
                    if(_values.TryGet(id,out value))
                        values.Set(id,new PartValue(value.Primary,value.Source,value.SeriesResistance,value.Passive,value.SourceDefinition,value.Junction,value.Magnetic,value.Potentiometer));
                }
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Computing local fine/coarse secants; each perturbation recompiles and re-solves supported DC bias…";
                var report=await Task.Run(()=>
                {
                    token.ThrowIfCancellationRequested();
                    var catalog=new AcUncertaintyCatalog(primitives,values,diodes,coefficients);
                    return AcLocalSensitivity.Run(graph,catalog,frequency,ambient,measured,reference,step,drive,token);
                },token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested)
                    return;
                _lastAuditText=AcSensitivityReport.ToText(report);
                _lastSensitivityCsv=AcSensitivityReport.ToCsv(report);
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Local sensitivity cancelled; no partial report published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Local sensitivity refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnExportAcSensitivity(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastSensitivityCsv==null)
            {
                ResultBox.Text="Run a current-circuit local sensitivity analysis before export.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export local AC sensitivity and attempted perturbations",
                Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="ac-local-sensitivity.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_lastSensitivityCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Sensitivity export failed: "+ex.Message;
            }
        }
    }
}
