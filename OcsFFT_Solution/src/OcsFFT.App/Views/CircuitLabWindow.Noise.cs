using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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
        private string _lastNoiseCsv;
        private async void OnCircuitNoiseSpectrum(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy) return;
            if(_passiveCompilationFailure.Length>0) { ResultBox.Text="Noise spectrum refused: "+_passiveCompilationFailure; return; }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis()) return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty) { ResultBox.Text="Select measured/reference nets first."; return; }
            InvalidateRuntime("Resistor noise spectrum selected"); int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose(); _auditCancellation=new CancellationTokenSource(); var token=_auditCancellation.Token;
            _passiveEffectBusy=true;
            try
            {
                double start=RuntimeNumber(FStartBox.Text),stop=RuntimeNumber(FStopBox.Text),ambient=_ambientCelsius,pole=RuntimeNumber(NoiseReceiverPoleBox.Text);
                int points; if(!int.TryParse(NoisePointsBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out points)||points<3||points>4097||points%2==0)
                    throw new ArgumentException("Noise spectrum requires an odd point count from 3 to 4097.");
                if(start<=0||stop<=start||pole<0) throw new ArgumentException("Use 0 < sweep start < stop and a nonnegative receiver pole.");
                var measured=_measuredNet; var reference=_groundNet; bool equilibrate=NoiseThermalEquilibriumCheck.IsChecked==true;
                var graph=new CircuitGraph(); foreach(var net in _graph.Nets) graph.AddNet(net.Id,net.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements); var diodes=new List<DiodeElement>(_diodes);
                if(_probe!=null&&_probeMode!=ProbeLoadingMode.RealisticButExcluded) primitives.AddRange(_probe.LoadElements(reference));
                var values=new ValueMap(); foreach(var id in _values.Ids) { PartValue v; if(_values.TryGet(id,out v)) values.Set(id,new PartValue(v.Primary,v.Source,v.SeriesResistance,v.Passive,v.SourceDefinition,v.Junction,v.Magnetic,v.Potentiometer)); }
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Integrating output resistor-noise PSD over the AC sweep band; DC bias held fixed, all signal phasors suppressed…";
                var spectrum=await Task.Run(()=>
                {
                    token.ThrowIfCancellationRequested();
                    var plan=ResistorNoisePlan.Create(graph,primitives,values,ambient,diodes,equilibrate,token);
                    return plan.Integrate(start,stop,points,measured,reference,pole,token);
                },token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested) return;
                _lastNoiseCsv=spectrum.ToCsv();
                var text=new StringBuilder("FINITE-BAND RESISTOR JOHNSON NOISE · NOT TOTAL PHYSICAL NOISE\n");
                text.Append(G(start)).Append(" .. ").Append(G(stop)).Append(" Hz · ").Append(points).Append(" logarithmic samples · ").Append(G(ambient)).AppendLine(" C")
                    .Append("Output RMS: ").Append(G(spectrum.RmsVolts)).Append(" V · variance ").Append(G(spectrum.OutputVariance)).AppendLine(" V^2")
                    .Append("Fine/coarse variance difference: ").Append(G(spectrum.QuadratureDifference)).AppendLine(" V^2 (diagnostic, NOT a guaranteed error bound)")
                    .Append("Ideal first-order receiver pole: ").Append(pole==0?"disabled":G(pole)+" Hz").AppendLine();
                if(spectrum.ThermalEquilibrium!=null)
                {
                    text.AppendLine(spectrum.ThermalEquilibrium.Stability);
                    foreach(var t in spectrum.ThermalEquilibrium.Resistors) text.Append(t.Component).Append(" equilibrium ").Append(G(t.Celsius)).Append(" C · ").Append(G(t.PowerWatts)).Append(" W · ").Append(G(t.ResistanceOhms)).AppendLine(" ohm");
                }
                foreach(var row in spectrum.Contributions) text.Append(row.Primitive).Append(" / ").Append(row.Model).Append(": ").Append(G(row.RmsVolts)).AppendLine(" V RMS contribution");
                text.AppendLine("\nUncorrelated variances add; RMS contributions do not. Integration uses PSD * linear-frequency interval, not log-frequency interval. Finite requested band only; reduce/extend band and refine samples as needed.")
                    .AppendLine("Unbound resistors remain at ambient; optional configured resistor DC equilibrium is frozen during noise AC (no dynamic electrothermal feedback). Diode/material DC tangents are held fixed; diode derivative resistances are not Johnson resistors. No shot/flicker/excess/correlated/quantum noise, semiconductor charge/recovery or calibrated receiver. The optional receiver pole is analytic weighting, not the scope acquisition pipeline.")
                    .AppendLine("AC source amplitude/phase fields do not drive this noise calculation; all independent signal phasors are zero while configured DC source values retain bias. Noise analysis fields are session-only. Export CSV retains spectrum, cumulative variance and per-primitive integrals.");
                ResultBox.Text=text.ToString();
            }
            catch(OperationCanceledException) { if(epoch==_runtimeEpoch) ResultBox.Text="Noise spectrum cancelled; no partial result exported."; }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { LabLogException(ex); if(epoch==_runtimeEpoch) ResultBox.Text="Noise spectrum refused: "+ex.Message; }
            finally { _passiveEffectBusy=false; }
        }
        private void OnExportNoiseSpectrum(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_lastNoiseCsv==null) { ResultBox.Text="Compute the noise spectrum before exporting."; return; }
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export resistor-noise spectrum",Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="resistor-noise-spectrum.csv"};
            if(dialog.ShowDialog(this)!=true) return;
            try { System.IO.File.WriteAllText(dialog.FileName,_lastNoiseCsv,Encoding.UTF8); }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException) { LabLogException(ex); ResultBox.Text="Noise export failed: "+ex.Message; }
        }
    }
}
