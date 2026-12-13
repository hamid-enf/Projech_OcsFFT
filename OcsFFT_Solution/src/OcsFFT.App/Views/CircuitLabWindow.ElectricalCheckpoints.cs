using System;
using System.Collections.Generic;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _electricalVisualEpoch=Guid.NewGuid().ToString("N");
        private BenchElectricalVisualCheckpoint _electricalCheckpoint;
        private BenchElectricalPresentationPolicy CaptureElectricalPresentationPolicy()
        {
            var settings=CurrentWorkbenchAppearanceSettings;
            bool visible=!_studioClosed&&IsVisible&&WindowState!=WindowState.Minimized;
            return new BenchElectricalPresentationPolicy(settings.ElectricalVisualsEnabled,settings.ElectricalCurrentVisible,
                settings.ElectricalVoltageVisible,settings.ElectricalMotionEnabled,
                visible&&settings.ElectricalMotionEnabled&&SystemParameters.ClientAreaAnimation,visible,
                _scene.ElectricalRenderedItemCount,_scene.ElectricalVisibleMarkerCount,_scene.ElectricalUnrenderableItemCount);
        }
        private BenchElectricalVisualCheckpoint CurrentElectricalCheckpoint(string label,BenchElectricalVisualFrame frame)
        {
            return frame==null?null:new BenchElectricalVisualCheckpoint(_electricalVisualEpoch,label,frame,CaptureElectricalPresentationPolicy());
        }
        private void OnInspectElectricalPresentation(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var frame=_lastElectricalVisualFrame;
            var policy=CaptureElectricalPresentationPolicy();
            var text=new System.Text.StringBuilder();
            text.AppendLine(new BenchElectricalPresentationAudit(frame,policy).ToText());
            text.AppendLine();
            text.AppendLine(new BenchElectricalVisualAudit(frame).ToText());
            try
            {
                text.AppendLine();
                text.AppendLine(_scene.ElectricalPresentationDiagnostics(frame));
            }
            catch(ArgumentException ex)
            {
                text.Append("Exact renderer evidence unavailable: ").AppendLine(ex.Message);
                text.AppendLine("The electrical inventory above is independent. No missing geometry is reconstructed and no older frame is substituted.");
            }
            if(_dcElectricalVisualSnapshot!=null&&frame?.IsStaticOperatingPoint==true)
            {
                text.AppendLine();
                text.AppendLine(_dcElectricalVisualSnapshot.OriginalPointDiagnostics);
            }
            if(!string.IsNullOrEmpty(_electricalVisualRefusal))
                text.Append("Last publication refusal: ").AppendLine(_electricalVisualRefusal);
            ShowBenchInspectionText("Why is a V/I marker absent? · captured policy and exact inventory",text.ToString());
        }
        private void OnPinElectricalCheckpoint(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(_lastElectricalVisualFrame==null)
            {
                ElectricalCheckpointStatus.Text="Cannot pin: no accepted electrical display frame. Enable overlays and publish a DC or transient result; no trial or zero frame is substituted.";
                return;
            }
            _electricalCheckpoint=CurrentElectricalCheckpoint("Owner-pinned accepted display",_lastElectricalVisualFrame);
            ElectricalCheckpointStatus.Text="Historical pin: "+_electricalCheckpoint.Frame.ClockLabel
                +". Retained across reset only for explicit comparison, never re-rendered or reused as solver state.";
        }
        private void OnCompareElectricalCheckpoint(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(_electricalCheckpoint==null)
            {
                ElectricalCheckpointStatus.Text="Pin one accepted V/I frame first. This does not run an analysis or create a test result.";
                return;
            }
            var comparison=new BenchElectricalCheckpointComparison(_electricalCheckpoint,
                CurrentElectricalCheckpoint("Current accepted display",_lastElectricalVisualFrame));
            ElectricalCheckpointStatus.Text=comparison.Summary;
            ShowBenchInspectionText("V/I historical pin comparison · exact published observations",comparison.Describe());
        }
        private void OnClearElectricalCheckpoint(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            _electricalCheckpoint=null;
            ElectricalCheckpointStatus.Text="Historical V/I checkpoint cleared. Current solver, scene and accepted frame are unchanged.";
        }
        private void AddElectricalCheckpointExport(IDictionary<string,string> files,BenchElectricalVisualFrame pinned)
        {
            var current=CurrentElectricalCheckpoint("Current frame pinned for export",pinned);
            if(current!=null)
            {
                files.Add("current-presentation-policy.txt",current.Policy.Describe());
                files.Add("current-presentation-consistency.txt",new BenchElectricalPresentationAudit(current.Frame,current.Policy).ToText());
            }
            if(_electricalCheckpoint==null)
            {
                files.Add("historical-checkpoint.txt","No explicit historical checkpoint was pinned. Export does not fabricate a before/after observation or owner test verdict.");
                return;
            }
            files.Add("historical-checkpoint.txt",_electricalCheckpoint.Describe());
            var comparison=new BenchElectricalCheckpointComparison(_electricalCheckpoint,current);
            foreach(var entry in BenchElectricalCheckpointExport.Create(comparison))
                files.Add("historical-comparison/"+entry.Key,entry.Value);
            foreach(var entry in BenchElectricalVisualExport.Create(_electricalCheckpoint.Frame))
                files.Add("historical-checkpoint/"+entry.Key,entry.Value);
        }
    }
}
