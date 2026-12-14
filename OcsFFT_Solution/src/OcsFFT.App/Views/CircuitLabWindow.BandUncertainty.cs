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
        private string _lastBandUncertaintyCsv;
        private AcBandUncertaintyReport _lastBandReport;
        private AcBandPlotWindow _bandPlotWindow;
        private void OnShowBandCurves(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastBandReport==null)
            {
                ResultBox.Text="Run a current-circuit band campaign before opening curves.";
                return;
            }
            if(_bandPlotWindow!=null)
            {
                _bandPlotWindow.Activate();
                return;
            }
            var window=new AcBandPlotWindow(this,_lastBandReport);
            _bandPlotWindow=window;
            window.Closed+=(s,args)=> {if(ReferenceEquals(_bandPlotWindow,window)) _bandPlotWindow=null;};
            window.Show();
        }
        private async void OnRunBandUncertainty(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy)
                return;
            if(_passiveCompilationFailure.Length>0)
            {
                ResultBox.Text="Band uncertainty refused: "+_passiveCompilationFailure;
                return;
            }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis())
                return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty)
            {
                ResultBox.Text="Select measured/reference nets before a band campaign.";
                return;
            }
            InvalidateRuntime("Banded AC uncertainty selected");
            int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            try
            {
                int samples,points;
                ulong seed;
                if(!int.TryParse(UncertaintySamplesBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out samples)||
                    !int.TryParse(BandUncertaintyPointsBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out points)||
                    !ulong.TryParse(UncertaintySeedBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out seed))
                    throw new ArgumentException("Enter integer sample/point counts and a nonnegative 64-bit seed.");
                double start=RuntimeNumber(FStartBox.Text),stop=RuntimeNumber(FStopBox.Text),ambient=_ambientCelsius;
                bool coefficients=UncertaintyCoefficientsCheck.IsChecked==true;
                var mode=UncertaintyModeBox.SelectedIndex==1?AcUncertaintySampling.JointEndpoints:AcUncertaintySampling.UniformDeclaredIntervals;
                AcBandMask mask=null;
                if(BandUncertaintyMaskCheck.IsChecked==true)
                {
                    double minimum=RuntimeNumber(BandUncertaintyMinBox.Text),maximum=RuntimeNumber(BandUncertaintyMaxBox.Text);
                    mask=new AcBandMask("User constant output-voltage limits (not calibrated gain limits)",new[]
                    {
                        new AcBandLimit(start,minimum,maximum),new AcBandLimit(stop,minimum,maximum)
                    });
                }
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
                ResultBox.Text="Sweeping one consistent joint assignment per curve; sampled envelopes only, no continuous-band acceptance guarantee…";
                var report=await Task.Run(()=>
                {
                    token.ThrowIfCancellationRequested();
                    var catalog=new AcUncertaintyCatalog(primitives,values,diodes,coefficients);
                    var design=new AcUncertaintyDesign(catalog,mode,samples,seed);
                    return AcBandUncertainty.Run(graph,catalog,design,start,stop,points,ambient,measured,reference,mask,drive,token);
                },token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested)
                    return;
                _lastAuditText=report.ToText();
                _lastBandUncertaintyCsv=report.ToCsv();
                _lastBandReport=report;
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Band uncertainty cancelled; no partial campaign published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Band uncertainty refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnExportBandUncertainty(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastBandUncertaintyCsv==null)
            {
                ResultBox.Text="Run a current-circuit band campaign before exporting.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export band uncertainty assignments, envelopes and all responses",
                Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="ac-band-uncertainty.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_lastBandUncertaintyCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Band uncertainty export failed: "+ex.Message;
            }
        }
    }
}
