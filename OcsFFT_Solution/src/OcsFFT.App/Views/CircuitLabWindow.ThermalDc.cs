using System;
using System.Collections.Generic;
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
        private async void OnElectrothermalOperatingPoint(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_passiveEffectBusy) return;
            if(_passiveCompilationFailure.Length>0) { ResultBox.Text="Electrothermal DC refused: "+_passiveCompilationFailure; return; }
            if(RejectGeneratorAc()||RejectSupplyDynamicAnalysis()) return;
            InvalidateRuntime("Static resistor thermal equilibrium selected"); int epoch=_runtimeEpoch;
            _auditCancellation?.Dispose(); _auditCancellation=new CancellationTokenSource(); var token=_auditCancellation.Token; _passiveEffectBusy=true;
            try
            {
                double ambient=_ambientCelsius;
                var graph=new CircuitGraph(); foreach(var n in _graph.Nets) graph.AddNet(n.Id,n.IsGround);
                var primitives=new List<LabElement>(_unexpandedElements); var diodes=new List<DiodeElement>(_diodes);
                var reference=_groundNet; if(reference.IsEmpty) throw new ArgumentException("Mark one circuit reference net first.");
                if(_probe!=null&&_probeMode!=ProbeLoadingMode.RealisticButExcluded) primitives.AddRange(_probe.LoadElements(reference));
                var values=new ValueMap(); foreach(var id in _values.Ids) { PartValue v; if(_values.TryGet(id,out v)) values.Set(id,new PartValue(v.Primary,v.Source,v.SeriesResistance,v.Passive,v.SourceDefinition,v.Junction,v.Magnetic,v.Potentiometer)); }
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e); ResultBox.Text="Solving coupled resistor-temperature and electrical DC equilibrium…";
                var result=await Task.Run(()=>ElectrothermalDcAnalysis.Solve(PassiveNetwork.Compile(graph,primitives,values,ambient),diodes,token),token);
                if(epoch!=_runtimeEpoch||token.IsCancellationRequested) return;
                var text=new StringBuilder("COUPLED RESISTOR DC THERMAL EQUILIBRIUM · NOT A TRANSIENT OR CALIBRATION\n");
                text.AppendLine(result.Stability).Append("Iterations ").Append(result.Iterations).Append(" · thermal residual ").Append(G(result.MaximumThermalResidualKelvin)).AppendLine(" K");
                foreach(var t in result.Resistors) text.Append(t.Component).Append(": ").Append(G(t.Celsius)).Append(" C · ").Append(G(t.PowerWatts)).Append(" W · R(T) ").Append(G(t.ResistanceOhms)).AppendLine(" ohm");
                text.AppendLine("Each configured resistor thermal mass balances its main-primitive I^2R against its own ambient path. Thermal capacitance controls stability/time constant, not the static equilibrium. Unbound parasitics and other components stay at ambient.")
                    .AppendLine("Numerically differentiated local stability is sufficient-only for multiple masses; an uncertified result must not be called stable. No shared-board heat, radiation, package field model, diode/C/L self-heating, PSU control-loop dynamics or damage law.")
                    .AppendLine("No values/clock/thermal history are committed. Play still starts its transient at ambient; this static solution does not preheat an existing run. Export audit saves this captured text. Cancel audit also cancels this solve.");
                _lastAuditText=text.ToString(); ResultBox.Text=_lastAuditText;
            }
            catch(OperationCanceledException) { if(epoch==_runtimeEpoch) ResultBox.Text="Electrothermal DC cancelled; no state changed."; }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { LabLogException(ex); if(epoch==_runtimeEpoch) ResultBox.Text="Electrothermal DC refused: "+ex.Message; }
            finally { _passiveEffectBusy=false; }
        }
    }
}
