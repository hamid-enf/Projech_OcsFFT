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
        private CancellationTokenSource _auditCancellation;
        private string _lastAuditText;
        private async void OnCircuitAcAudit(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy) return;
            if(_passiveCompilationFailure.Length>0) { ResultBox.Text="Audit refused: "+_passiveCompilationFailure; return; }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis()) return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty) { ResultBox.Text="Select the measured and reference nets first."; return; }
            InvalidateRuntime("Whole circuit AC audit selected"); int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose(); _auditCancellation=new CancellationTokenSource(); var token=_auditCancellation.Token;
            _passiveEffectBusy=true; _lastAuditText=null;
            try
            {
                double frequency=RuntimeNumber(FrequencyBox.Text),ambient=_ambientCelsius;
                var measured=_measuredNet; var reference=_groundNet;
                var graph=new CircuitGraph(); foreach(var net in _graph.Nets) graph.AddNet(net.Id,net.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements);
                var diodes=new List<DiodeElement>(_diodes); var excitations=AcExcitations();
                string drive=excitations==null?"Legacy 1 V on every voltage source; zero-valued current/readout sources have no AC.":"Only source "+AcSourceIdBox.Text.Trim()+" driven; peak "+AcMagnitudeBox.Text+" V/A, phase "+AcPhaseBox.Text+" deg; all other sources zero AC.";
                if(_probe!=null&&_probeMode!=ProbeLoadingMode.RealisticButExcluded) primitives.AddRange(_probe.LoadElements(reference));
                var values=new ValueMap(); foreach(var id in _values.Ids) { PartValue v; if(_values.TryGet(id,out v)) values.Set(id,new PartValue(v.Primary,v.Source,v.SeriesResistance,v.Passive,v.SourceDefinition,v.Junction,v.Magnetic,v.Potentiometer)); }
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Computing whole-circuit passive ablations, joint primary endpoint samples and isothermal resistor-noise transfers…";
                var report=await Task.Run(()=>CircuitAcAudit.Analyze(graph,primitives,values,frequency,ambient,measured,reference,diodes,excitations,token),token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested) return;
                _lastAuditText=report.ToText()+"\nEXCITATION\n"+drive;
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException) { if(epoch==_runtimeEpoch) ResultBox.Text="Audit cancelled; no partial report published."; }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { LabLogException(ex); if(epoch==_runtimeEpoch) ResultBox.Text="Audit refused: "+ex.Message; }
            finally { _passiveEffectBusy=false; }
        }
        private void OnCableClearanceReport(object sender,RoutedEventArgs e)
        { LabLogOperation();
            OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
            ResultBox.Text=_scene.CableClearanceReport;
        }
        private void OnCancelCircuitAudit(object sender,RoutedEventArgs e) { LabLogOperation(); _auditCancellation?.Cancel(); }
        private void OnExportCircuitAudit(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastAuditText==null) { ResultBox.Text="Compute an audit for the current circuit before exporting."; return; }
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export circuit AC audit",Filter="Text report (*.txt)|*.txt",DefaultExt=".txt",AddExtension=true,FileName="circuit-ac-audit.txt"};
            if(dialog.ShowDialog(this)!=true) return;
            try { System.IO.File.WriteAllText(dialog.FileName,_lastAuditText,System.Text.Encoding.UTF8); }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException) { LabLogException(ex); ResultBox.Text="Audit export failed: "+ex.Message; }
        }
    }
}
