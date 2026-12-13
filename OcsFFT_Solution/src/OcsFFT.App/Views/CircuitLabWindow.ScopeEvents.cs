using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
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
                ScopeStepReferenceBox.Text=entry.BoundaryRelativeSeconds.Value.ToString("R",CultureInfo.InvariantCulture);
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
