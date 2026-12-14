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
        private string _lastCrossNoiseCsv;
        private void OnUseMeasuredCrossNoise(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty)
            {
                ResultBox.Text="Select measured/reference nets before copying output 2.";
                return;
            }
            CrossNoisePositiveBox.Text=_measuredNet.Value;
            CrossNoiseNegativeBox.Text=_groundNet.Value;
        }
        private async void OnCrossNoise(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy)
                return;
            if(_passiveCompilationFailure.Length>0)
            {
                ResultBox.Text="Cross noise refused: "+_passiveCompilationFailure;
                return;
            }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis())
                return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty)
            {
                ResultBox.Text="Select measured/reference nets for noise output 1.";
                return;
            }
            InvalidateRuntime("Two-output resistor cross-noise selected");
            int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            try
            {
                int points;
                if(!int.TryParse(NoisePointsBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out points))
                    throw new ArgumentException("Noise points must be an odd integer, 3..4097.");
                double start=RuntimeNumber(FStartBox.Text),stop=RuntimeNumber(FStopBox.Text),ambient=_ambientCelsius;
                double pole1=RuntimeNumber(NoiseReceiverPoleBox.Text),pole2=RuntimeNumber(CrossNoisePoleBox.Text);
                var first=new NoiseOutputPair(_measuredNet,_groundNet);
                var second=new NoiseOutputPair(new NetId(CrossNoisePositiveBox.Text.Trim()),new NetId(CrossNoiseNegativeBox.Text.Trim()));
                bool equilibrate=NoiseThermalEquilibriumCheck.IsChecked==true;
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
                ResultBox.Text="Integrating both responses of every independent resistor-noise source; retaining shared-output cross terms and complex receiver phases…";
                var report=await Task.Run(()=>
                {
                    var plan=ResistorNoisePlan.Create(graph,primitives,values,ambient,diodes,equilibrate,token);
                    return plan.IntegrateCross(start,stop,points,first,second,pole1,pole2,token);
                },token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested)
                    return;
                _lastAuditText=report.ToText();
                _lastCrossNoiseCsv=report.ToCsv();
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Cross-noise analysis cancelled; no partial report published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Cross-noise refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnExportCrossNoise(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastCrossNoiseCsv==null)
            {
                ResultBox.Text="Run a current-circuit cross-noise spectrum before export.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export resistor cross spectrum and differential noise",
                Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="resistor-cross-noise.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_lastCrossNoiseCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Cross-noise export failed: "+ex.Message;
            }
        }
    }
}
