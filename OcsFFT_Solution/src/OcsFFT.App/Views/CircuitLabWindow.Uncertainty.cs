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
        private string _lastUncertaintyCsv;
        private async void OnRunAcUncertainty(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy)
                return;
            if(_passiveCompilationFailure.Length>0)
            {
                ResultBox.Text="Uncertainty campaign refused: "+_passiveCompilationFailure;
                return;
            }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis())
                return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty)
            {
                ResultBox.Text="Select measured/reference nets before an uncertainty campaign.";
                return;
            }
            InvalidateRuntime("Joint AC uncertainty campaign selected");
            int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose();
            _auditCancellation=new CancellationTokenSource();
            var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            _lastUncertaintyCsv=null;
            try
            {
                int samples;
                ulong seed;
                if(!int.TryParse(UncertaintySamplesBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out samples))
                    throw new ArgumentException("Enter an integer sample count (2..256 in uniform mode).");
                if(!ulong.TryParse(UncertaintySeedBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out seed))
                    throw new ArgumentException("Enter a nonnegative 64-bit integer seed.");
                double frequency=RuntimeNumber(FrequencyBox.Text);
                double ambient=_ambientCelsius;
                bool coefficients=UncertaintyCoefficientsCheck.IsChecked==true;
                var mode=UncertaintyModeBox.SelectedIndex==1?AcUncertaintySampling.JointEndpoints:AcUncertaintySampling.UniformDeclaredIntervals;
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
                ResultBox.Text="Running bounded joint uncertainty samples; each accepted sample recompiles the circuit and solves its own diode/material DC bias…";
                var report=await Task.Run(()=>
                {
                    token.ThrowIfCancellationRequested();
                    var catalog=new AcUncertaintyCatalog(primitives,values,diodes,coefficients);
                    var design=new AcUncertaintyDesign(catalog,mode,samples,seed);
                    return AcUncertaintyCampaign.Run(graph,catalog,design,frequency,ambient,measured,reference,drive,token);
                },token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested)
                    return;
                var ranks=AcUncertaintyRanks.Analyze(report);
                _lastAuditText=report.ToText()+AcSensitivityReport.RankText(report,ranks);
                _lastUncertaintyCsv=report.ToCsv()+AcSensitivityReport.RankCsv(ranks);
                ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException)
            {
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Uncertainty campaign cancelled; no partial successful report published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(epoch==_runtimeEpoch)
                    ResultBox.Text="Uncertainty campaign refused: "+ex.Message;
            }
            finally
            {
                _passiveEffectBusy=false;
            }
        }
        private void OnExportAcUncertainty(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastUncertaintyCsv==null)
            {
                ResultBox.Text="Run an uncertainty campaign for the current circuit before exporting.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export AC uncertainty assumptions and samples",
                Filter="CSV (*.csv)|*.csv",
                DefaultExt=".csv",
                AddExtension=true,
                FileName="ac-uncertainty-campaign.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_lastUncertaintyCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Uncertainty export failed: "+ex.Message;
            }
        }
    }
}
