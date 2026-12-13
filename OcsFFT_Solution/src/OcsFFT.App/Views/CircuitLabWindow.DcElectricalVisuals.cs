using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private BenchDcElectricalVisualSnapshot _dcElectricalVisualSnapshot;
        private void CaptureDcElectricalVisuals(OperatingPointResult op,IList<LabElement> originalElements)
        {
            ResetElectricalVisualFrame("DC analysis selected; previous transient graphics removed");
            if(op==null||!op.Ok)
            {
                ElectricalVisualLegend.Text="DC graphics unavailable: operating point was not accepted. No old transient or failed trial is displayed.";
                return;
            }
            try
            {
                // Copy original solved electrical quantities now, while the
                // solution and exact compiled element inventory are paired.
                // Preferences later remap this detached snapshot, never solve.
                _dcElectricalVisualSnapshot=BenchDcElectricalVisualSnapshot.Capture(op,originalElements,_diodes,_graph,
                    _values,_breadboards,_passiveTerminalBindings,_dcSupply,_generator,_scope);
                PublishDcElectricalVisuals();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                _dcElectricalVisualSnapshot=null;
                _electricalVisualRefusal=ex.Message;
                _scene.ResetElectricalVisuals();
                ElectricalVisualLegend.Text="DC electrical graphics withheld: "+ex.Message;
                LabLogException(ex);
            }
        }
        private void PublishDcElectricalVisuals()
        {
            if(!_electricalPreferencesReady||_dcElectricalVisualSnapshot==null) return;
            if(!CurrentWorkbenchAppearanceSettings.ElectricalVisualsEnabled)
            {
                ElectricalVisualLegend.Text="DC result retained; electrical overlays globally OFF. Enabling remaps this accepted static point without rerunning the solver.";
                return;
            }
            try
            {
                var settings=CurrentWorkbenchAppearanceSettings;
                var frame=_dcElectricalVisualSnapshot.Frame(settings.ElectricalVoltageReference,settings.ElectricalCurrentReference);
                _lastElectricalVisualFrame=frame;
                _electricalVisualRefusal=null;
                RefreshElectricalSelectionReadout();
                ElectricalVisualLegend.Text=frame.Summary+" Residual "+(_dcElectricalVisualSnapshot.SolverResidual?.ToString("G5",CultureInfo.InvariantCulture)??"unavailable")
                    +"; iterations "+_dcElectricalVisualSnapshot.SolverIterations+". This is not a transient acquisition or thermal equilibrium.";
                if(IsVisible&&WindowState!=System.Windows.WindowState.Minimized) _scene.SetElectricalVisualFrame(frame);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                _lastElectricalVisualFrame=null;
                _scene.ResetElectricalVisuals();
                RefreshElectricalSelectionReadout();
                _electricalVisualRefusal=ex.Message;
                ElectricalVisualLegend.Text="Static electrical graphics remap refused: "+ex.Message;
                LabLogException(ex);
            }
        }
    }
}
