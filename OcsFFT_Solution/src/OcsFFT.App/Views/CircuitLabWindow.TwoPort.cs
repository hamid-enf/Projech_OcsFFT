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
        private string _lastTwoPortCsv;
        private void OnUseMeasuredPort1(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty)
            {
                ResultBox.Text="Select measured/reference nets before filling port 1.";
                return;
            }
            TwoPort1PositiveBox.Text=_measuredNet.Value;
            TwoPort1NegativeBox.Text=_groundNet.Value;
        }
        private async void OnRunTwoPort(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy)
                return;
            if(_passiveCompilationFailure.Length>0)
            {
                ResultBox.Text="Two-port refused: "+_passiveCompilationFailure;
                return;
            }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis())
                return;
            InvalidateRuntime("Local two-port characterization selected");
            int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            try
            {
                var first=new AcPort("User port 1",new NetId(TwoPort1PositiveBox.Text.Trim()),new NetId(TwoPort1NegativeBox.Text.Trim()),RuntimeNumber(TwoPort1ReferenceBox.Text));
                var second=new AcPort("User port 2",new NetId(TwoPort2PositiveBox.Text.Trim()),new NetId(TwoPort2NegativeBox.Text.Trim()),RuntimeNumber(TwoPort2ReferenceBox.Text));
                double frequency=RuntimeNumber(FrequencyBox.Text),ambient=_ambientCelsius;
                var graph=new CircuitGraph();
                foreach(var net in _graph.Nets)
                    graph.AddNet(net.Id,net.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements);
                var diodes=new List<DiodeElement>(_diodes);
                if(_probe!=null&&_probeMode!=ProbeLoadingMode.RealisticButExcluded)
                {
                    if(_groundNet.IsEmpty)
                        throw new ArgumentException("Probe load requires a declared reference net.");
                    primitives.AddRange(_probe.LoadElements(_groundNet));
                }
                var values=new ValueMap();
                foreach(var id in _values.Ids)
                {
                    PartValue value;
                    if(_values.TryGet(id,out value))
                        values.Set(id,new PartValue(value.Primary,value.Source,value.SeriesResistance,value.Passive,value.SourceDefinition,value.Junction,value.Magnetic,value.Potentiometer));
                }
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Solving two normalized open-circuit port experiments; all original AC source phasors suppressed, configured DC bias retained…";
                var report=await Task.Run(()=>AcTwoPort.Run(graph,primitives,values,diodes,frequency,ambient,first,second,token),token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested)
                    return;
                _lastAuditText=report.ToText();
                _lastTwoPortCsv=report.ToCsv();
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Two-port cancelled; no partial matrix published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Two-port refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnExportTwoPort(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastTwoPortCsv==null)
            {
                ResultBox.Text="Run a two-port analysis for the current circuit before exporting.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export local two-port Z/Y/S and port experiment qualifications",
                Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="ac-two-port.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_lastTwoPortCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Two-port export failed: "+ex.Message;
            }
        }
    }
}
