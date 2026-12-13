using System;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnReviewSelectedObservationLimits(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(_lastElectricalVisualFrame?.IsStaticOperatingPoint==true)
            {
                var selected=SelectedElectricalVisual();
                if(selected==null)
                {
                    ShowBenchInspectionText("No selected static electrical target",
                        "Choose a component, jumper or explicit attached instrument lead present in the pinned static frame. No unknown target, zero value or transient history is substituted.");
                    return;
                }
                string staticEpoch=_electricalVisualEpoch;
                var staticReview=new BenchStaticObservationWindow(selected,check=>PinStaticObservation(check,staticEpoch)) {Owner=this};
                staticReview.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                staticReview.ShowDialog();
                return;
            }
            var history=SelectedElectricalHistory();
            if(history==null||history.Samples.Count==0)
            {
                ShowBenchInspectionText("No selected original publication history",
                    "Select a component, jumper or explicit attached instrument lead with retained accepted transient publications. Unknown or absent quantities are not zero. Global graphics may remain OFF; this action will not turn them on, acquire scope data or run the circuit.");
                return;
            }
            string epoch=_electricalVisualEpoch;
            if(string.IsNullOrWhiteSpace(epoch))
            {
                ShowBenchInspectionText("Local trajectory identity unavailable",
                    "No explicit trajectory label is available for this retained history; an observation result is not linked to an invented run identifier.");
                return;
            }
            string target=ElectricalHistoryTargetKey(history);
            var review=new BenchObservationWindow(history,epoch,publication=>InspectPinnedObservation(epoch,target,publication),PinTransientObservation) {Owner=this};
            review.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            review.ShowDialog();
        }

        private void InspectPinnedObservation(string epoch,string target,long publication)
        {
            var current=SelectedElectricalHistory();
            if(epoch!=_electricalVisualEpoch||current==null||ElectricalHistoryTargetKey(current)!=target)
            {
                ShowBenchInspectionText("Pinned publication is not current selected trajectory",
                    "The pinned check remains valid only as its original bounded observation record. Current target/trajectory changed. No live cursor, circuit selection, solver rewind or replacement sample was created.");
                return;
            }
            BenchElectricalTargetSample found=null;
            foreach(var sample in current.Samples)
            {
                if(sample.Publication==publication)
                {
                    found=sample;
                    break;
                }
            }
            if(found==null)
            {
                ShowBenchInspectionText("Pinned original publication no longer retained live",
                    "Publication #"+publication+" was evicted or is otherwise absent from the current bounded history. The pinned check keeps its original evidence; no nearest-time point or generated value is substituted.");
                return;
            }
            // Cursor inspection is separate from circuit/wire selection. It
            // never opens the right dock or changes simulation time.
            SelectElectricalHistoryCursor(publication);
        }
    }
}
