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
        private string _lastDiffusionNoiseCsv;
        private async void OnDiffusionNoise(object sender,RoutedEventArgs e)
        { LabLogOperation();
            await RunDiffusionNoise(false,e);
        }
        private async void OnRefineDiffusionNoise(object sender,RoutedEventArgs e)
        { LabLogOperation();
            await RunDiffusionNoise(true,e);
        }
        private async Task RunDiffusionNoise(bool refine,RoutedEventArgs e)
        {
            if(_passiveEffectBusy)
                return;
            if(DiffusionNoiseAssumptionCheck.IsChecked!=true)
            {
                ResultBox.Text="Explicitly acknowledge the n=1 exponential-region, low-frequency memoryless diffusion-noise assumption before running.";
                return;
            }
            if(_passiveCompilationFailure.Length>0)
            {
                ResultBox.Text="Diffusion noise refused: "+_passiveCompilationFailure;
                return;
            }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis())
                return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty)
            {
                ResultBox.Text="Select measured/reference nets first.";
                return;
            }
            if(NoiseThermalEquilibriumCheck.IsChecked==true)
            {
                ResultBox.Text="Combined diffusion noise currently uses ambient physical resistors and configured diode temperature only. Disable resistor equilibrium or use the separate resistor-only equilibrium analysis; thermal coupling is not silently ignored.";
                return;
            }
            InvalidateRuntime("Restricted diode diffusion noise selected");
            int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            try
            {
                int bands;
                if(!int.TryParse(NoiseBandCountBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out bands)||bands<1||bands>128)
                    throw new ArgumentException("Use 1..128 logarithmic audit bands.");
                int points;
                if(!int.TryParse(NoisePointsBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out points))
                    throw new ArgumentException("Use an odd integer noise point count from 3 to 4097.");
                var refinement=refine?ReadNoiseRefinementSettings(points,bands):null;
                double start=RuntimeNumber(FStartBox.Text),stop=RuntimeNumber(FStopBox.Text),ambient=_ambientCelsius,pole=RuntimeNumber(NoiseReceiverPoleBox.Text);
                var measured=_measuredNet; var reference=_groundNet;
                var graph=new CircuitGraph();
                foreach(var net in _graph.Nets)
                    graph.AddNet(net.Id,net.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements);
                var diodes=new List<DiodeElement>(_diodes);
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
                ResultBox.Text="Solving n=1 diffusion-region bias and combined shot/internal-Rs/physical-resistor spectrum; unsupported physics refuses rather than extrapolates…";
                var result=await Task.Run(()=>
                {
                    if(refine)
                    {
                        var refined=NoiseGridRefinement.Run(graph,primitives,values,diodes,start,stop,ambient,measured,reference,pole,refinement,token);
                        return RefinedNoiseOutput(refined,token);
                    }
                    var report=DiffusionNoiseSpectrum.Integrate(graph,primitives,values,diodes,start,stop,points,ambient,measured,reference,pole,token);
                    var audit=NoiseBandAudit.Logarithmic(report,bands,token);
                    token.ThrowIfCancellationRequested();
                    return new[] {report.ToText()+"\n"+audit.ToText(),report.ToCsv()+"\n"+audit.ToCsv()};
                },token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested)
                    return;
                _lastAuditText=result[0];
                _lastDiffusionNoiseCsv=result[1];
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Diffusion noise cancelled; no partial spectrum published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Diffusion noise refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnExportDiffusionNoise(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastDiffusionNoiseCsv==null)
            {
                ResultBox.Text="Run a current-circuit diffusion-noise spectrum before export.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export restricted diode diffusion plus resistor noise spectrum",
                Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="diffusion-johnson-noise.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_lastDiffusionNoiseCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Diffusion-noise export failed: "+ex.Message;
            }
        }
    }
}
