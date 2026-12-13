using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _scopeStepReferenceEventId;
        private bool _scopeWritingStepReference;

        private void ResetScopeEventBinding()
        {
            ClearHistoryQuery();
            _scopeStepReferenceEventId=null;
            if(ScopeCapturedEventCombo!=null) ScopeCapturedEventCombo.ItemsSource=null;
            if(ScopeCapturedEventHint!=null) ScopeCapturedEventHint.Text="No event binding in this trajectory. List accepted capture receipts to choose one explicitly.";
        }

        private void OnScopeStepReferenceEdited(object sender,TextChangedEventArgs e)
        {
            if(_scopeWritingStepReference) return;
            _scopeStepReferenceEventId=null;
            if(ScopeCapturedEventHint!=null)
                ScopeCapturedEventHint.Text="Manual captured-relative reference. It is not tied to an absolute event as a live record moves.";
        }

        private double ResolveScopeStepReference(ScopeFrame frame)
        {
            if(_scopeStepReferenceEventId==null) return RuntimeNumber(ScopeStepReferenceBox.Text);
            ScopeCapturedEvent entry;
            try { entry=new ScopeCapturedEventTimeline(frame).RequireRawStepReference(_scopeStepReferenceEventId); }
            catch(ArgumentException)
            {
                ScopeCapturedEventHint.Text="Bound event "+_scopeStepReferenceEventId+" is unavailable in this raw record. The box shows its last resolved relative time, which is NOT used. Hold an eligible capture or edit the box to unbind.";
                throw;
            }
            WriteScopeEventReference(entry.BoundaryRelativeSeconds.Value);
            ScopeCapturedEventHint.Text="Bound to acknowledged event "+entry.Id+" at absolute t="
                +entry.BoundaryAbsoluteSeconds.ToString("G9",CultureInfo.InvariantCulture)
                +" s. Relative time follows this raw record. Edit the reference box to return to manual mode. Connectivity/initial/target voltages are not inferred.";
            return entry.BoundaryRelativeSeconds.Value;
        }

        private void WriteScopeEventReference(double seconds)
        {
            _scopeWritingStepReference=true;
            try { ScopeStepReferenceBox.Text=seconds.ToString("R",CultureInfo.InvariantCulture); }
            finally { _scopeWritingStepReference=false; }
        }

        private void OnListScopeCapturedEvents(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var view=new ScopeCapturedEventTimeline(_scope.LastFrame);
                ScopeCapturedEventCombo.ItemsSource=view.Events;
                int selected=view.Events.Count-1;
                for(int i=view.Events.Count-1;i>=0;i--)
                    if(view.Events[i].CanReferenceRawStep) { selected=i; break; }
                ScopeCapturedEventCombo.SelectedIndex=selected;
                ScopeCapturedEventHint.Text=view.Events.Count+" shown / "+view.TotalReceiptCount+" captured receipts; "
                    +view.OmittedOldestCount+" older rows omitted from this bounded selector. "+view.Limitation;
            }
            catch(ArgumentException ex)
            {
                ScopeCapturedEventCombo.ItemsSource=null;
                ScopeCapturedEventHint.Text="Event positioning unavailable: "+ex.Message;
            }
        }

        private void OnUseScopeCapturedEvent(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var selected=ScopeCapturedEventCombo.SelectedItem as ScopeCapturedEvent;
                if(selected==null) throw new ArgumentException("List the current captured receipts, then choose one law boundary.");
                // A live acquisition may have replaced the frame since the
                // selector was filled. Resolve the ID against the new record
                // instead of trusting an obsolete relative time or coverage.
                var current=new ScopeCapturedEventTimeline(_scope.LastFrame);
                var entry=current.RequireRawStepReference(selected.Id);
                _scopeStepReferenceEventId=entry.Id;
                WriteScopeEventReference(entry.BoundaryRelativeSeconds.Value);
                ScopeCapturedEventHint.Text="Reference set to "+entry.Owner+" boundary at "+ScopeStepReferenceBox.Text
                    +" captured-relative s. First accepted new-law sample is "+entry.FirstNewLawAbsoluteSeconds.ToString("G9",CultureInfo.InvariantCulture)
                    +" absolute s. Verify selected receiver connectivity and enter its known initial/target values; none were inferred.";
                RenderScopeRawAnalysis(_scope.LastFrame);
            }
            catch(ArgumentException ex)
            {
                ScopeCapturedEventHint.Text="Step reference unchanged: "+ex.Message;
            }
        }
    }
}
