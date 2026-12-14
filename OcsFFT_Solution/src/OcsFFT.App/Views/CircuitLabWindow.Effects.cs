using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private bool _passiveEffectBusy;
        private async void OnPassiveEffectReport(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy) return;
            if(_passiveCompilationFailure.Length>0) { ResultBox.Text="Effect report refused: "+_passiveCompilationFailure; return; }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis()) return;
            if(_measuredNet.IsEmpty||_groundNet.IsEmpty) { ResultBox.Text="Select the measured net and circuit reference first."; return; }
            InvalidateRuntime("AC effect report selected"); int epoch=_runtimeEpoch;
            _passiveEffectBusy=true;
            try
            {
                double frequency=RuntimeNumber(FrequencyBox.Text),ambient=_ambientCelsius;
                var selected=_lastPicked; var measured=_measuredNet; var reference=_groundNet;
                var graph=new CircuitGraph(); foreach(var net in _graph.Nets) graph.AddNet(net.Id,net.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements);
                var diodes=new List<DiodeElement>(_diodes); var excitations=AcExcitations();
                if(_probe!=null&&_probeMode!=ProbeLoadingMode.RealisticButExcluded) primitives.AddRange(_probe.LoadElements(reference));
                var values=new ValueMap(); foreach(var id in _values.Ids) { PartValue v; if(_values.TryGet(id,out v)) values.Set(id,new PartValue(v.Primary,v.Source,v.SeriesResistance,v.Passive,v.SourceDefinition,v.Junction,v.Magnetic,v.Potentiometer)); }
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Computing bounded one-at-a-time AC counterfactuals off the UI thread…";
                var report=await Task.Run(()=>PassiveEffectAnalysis.Analyze(graph,primitives,values,selected,frequency,ambient,measured,reference,diodes,excitations));
                if(epoch!=_runtimeEpoch) return;
                var text=new StringBuilder("INDICATIVE AC EFFECT REPORT · NOT A CALIBRATION OR ACCURACY CLAIM\n");
                text.Append(report.Component).Append(" · ").Append(G(frequency)).Append(" Hz · ").Append(G(ambient)).AppendLine(" °C")
                    .Append("Baseline: ").Append(G(report.Baseline.Magnitude)).Append(" V · ").Append(G(report.Baseline.PhaseDegrees)).AppendLine(" deg");
                foreach(var row in report.Effects)
                {
                    text.Append("Disable ").Append(row.Effect).Append(": ");
                    if(row.Failure!=null) { text.Append("REFUSED · ").AppendLine(row.Failure); continue; }
                    text.Append("|Δcomplex V| ").Append(G(row.ComplexDeltaVolts)).Append(" V · relative ")
                        .Append(double.IsFinite(row.RelativeComplexChangePercent)?G(row.RelativeComplexChangePercent)+"%":"undefined (baseline near zero)")
                        .Append(" · Δ|V| ").Append(double.IsFinite(row.MagnitudeChangePercent)?G(row.MagnitudeChangePercent)+"%":"undefined")
                        .Append(" · Δphase ").AppendLine(double.IsFinite(row.PhaseChangeDegrees)?G(row.PhaseChangeDegrees)+" deg":"undefined");
                }
                text.AppendLine("\nOne effect on ONE selected part is disabled at a time; every other model remains unchanged. Rows are not additive and are not error bars.")
                    .AppendLine("The all-ideal row removes all model coefficients only for that selected part. Absorption R/C are removed together. Every variant is DC-rebiased with diodes and material tangents together. AC excitation is independent of DC and identical in all variants.")
                    .AppendLine("Diode AC includes terminal conductance only, not junction/diffusion capacitance or recovery. Blank source ID uses legacy 1 V on every voltage source; otherwise only the named source is driven. Nominal tolerance is not sampled. No thermal evolution, hysteresis, calibrated material law, global omission ledger or manufacturer validation is inferred. Wire/board/instrument effects are held fixed, not ranked.");
                ResultBox.Text=text.ToString();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { LabLogException(ex); if(epoch==_runtimeEpoch) ResultBox.Text="Effect report refused: "+ex.Message; }
            finally { _passiveEffectBusy=false; }
        }
    }
}
