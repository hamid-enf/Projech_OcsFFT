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
        private AcTwoPortSweepReport _lastTwoPortSweep;
        private async void OnRunTwoPortSweep(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy)
                return;
            if(_passiveCompilationFailure.Length>0)
            {
                ResultBox.Text="Two-port sweep refused: "+_passiveCompilationFailure;
                return;
            }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis())
                return;
            InvalidateRuntime("Two-port frequency sweep selected");
            int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            try
            {
                int points;
                if(!int.TryParse(TwoPortSweepPointsBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out points))
                    throw new ArgumentException("Two-port sweep point count must be an integer, 3..513.");
                var first=new AcPort("User port 1",new NetId(TwoPort1PositiveBox.Text.Trim()),new NetId(TwoPort1NegativeBox.Text.Trim()),RuntimeNumber(TwoPort1ReferenceBox.Text));
                var second=new AcPort("User port 2",new NetId(TwoPort2PositiveBox.Text.Trim()),new NetId(TwoPort2NegativeBox.Text.Trim()),RuntimeNumber(TwoPort2ReferenceBox.Text));
                double start=RuntimeNumber(FStartBox.Text),stop=RuntimeNumber(FStopBox.Text),ambient=_ambientCelsius;
                var graph=new CircuitGraph();
                foreach(var net in _graph.Nets)
                    graph.AddNet(net.Id,net.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements);
                var diodes=new List<DiodeElement>(_diodes);
                if(_probe!=null&&_probeMode!=ProbeLoadingMode.RealisticButExcluded)
                    primitives.AddRange(_probe.LoadElements(_groundNet));
                var values=new ValueMap();
                foreach(var id in _values.Ids)
                {
                    PartValue value;
                    if(_values.TryGet(id,out value))
                        values.Set(id,new PartValue(value.Primary,value.Source,value.SeriesResistance,value.Passive,value.SourceDefinition,value.Junction,value.Magnetic,value.Potentiometer));
                }
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Sweeping two-port basis experiments; per-frequency refusals retained, no continuous-band or calibrated RF claim…";
                var report=await Task.Run(()=>AcTwoPortSweep.Run(graph,primitives,values,diodes,start,stop,points,ambient,first,second,token),token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested)
                    return;
                _lastTwoPortSweep=report;
                _lastAuditText=report.ToText();
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Two-port sweep cancelled; no partial campaign published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Two-port sweep refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnInspectTouchstone(object sender,RoutedEventArgs e)
        { LabLogOperation();
            var dialog=new Microsoft.Win32.OpenFileDialog
            {
                Title="Inspect strict Touchstone 2 Hz/S/RI two-port subset",
                Filter="Touchstone two-port (*.s2p)|*.s2p|All files (*.*)|*.*",CheckFileExists=true
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                if(new System.IO.FileInfo(dialog.FileName).Length>2*1024*1024)
                    throw new ArgumentException("Inspection file exceeds 2 MiB.");
                var data=TouchstoneTwoPortReader.Read(System.IO.File.ReadAllText(dialog.FileName));
                var text=new System.Text.StringBuilder("EXTERNAL TOUCHSTONE SUBSET INSPECTION — NOT LOADED INTO CIRCUIT\n");
                text.Append("References ").Append(data.Reference1Ohms.ToString("G17",CultureInfo.InvariantCulture)).Append(" / ")
                    .Append(data.Reference2Ohms.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" ohm");
                foreach(var point in data.Points)
                    text.Append(point.FrequencyHz.ToString("G17",CultureInfo.InvariantCulture)).Append(" Hz: |S11| ")
                        .Append(point.S11.Magnitude.ToString("G17",CultureInfo.InvariantCulture)).Append("; |S21| ")
                        .Append(point.S21.Magnitude.ToString("G17",CultureInfo.InvariantCulture)).AppendLine();
                text.AppendLine("Only Version 2, Hz S RI, explicit real references, Full matrix, 21_12 one-line records, 2..513 frequencies supported. Unsupported files are refused, not guessed.");
                text.AppendLine("File comments do not establish port-net identity or calibration. No interpolation, model replacement, de-embedding or comparison tolerance is inferred.");
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text=text.ToString();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Touchstone inspection refused/failed: "+ex.Message;
            }
        }
        private void OnExportTwoPortSweepCsv(object sender,RoutedEventArgs e){ LabLogOperation(); ExportTwoPortSweep(false); }
        private void OnExportTouchstone(object sender,RoutedEventArgs e){ LabLogOperation(); ExportTwoPortSweep(true); }
        private void ExportTwoPortSweep(bool standard)
        {
            if(_lastTwoPortSweep==null)
            {
                ResultBox.Text="Run a current-circuit two-port sweep before export.";
                return;
            }
            try
            {
                string content=standard?_lastTwoPortSweep.ToTouchstone2():_lastTwoPortSweep.ToCsv();
                if(standard)
                    TouchstoneTwoPortReader.Read(content);
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title=standard?"Export Touchstone 2 two-port S data":"Export all two-port sweep diagnostics",
                    Filter=standard?"Touchstone two-port (*.s2p)|*.s2p":"CSV (*.csv)|*.csv",
                    DefaultExt=standard?".s2p":".csv",AddExtension=true,FileName=standard?"local-two-port.s2p":"two-port-sweep.csv"
                };
                if(dialog.ShowDialog(this)!=true)
                    return;
                System.IO.File.WriteAllText(dialog.FileName,content,new System.Text.UTF8Encoding(false));
            }
            catch(Exception ex) when(ex is ArgumentException||ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Two-port sweep export refused/failed: "+ex.Message;
            }
        }
    }
}
