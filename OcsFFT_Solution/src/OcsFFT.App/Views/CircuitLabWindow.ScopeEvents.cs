using System;
using System.Globalization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _scopeStepReferenceEventId;
        private string _scopeStepReferenceSourceBoundaryId;
        private bool _scopeWritingStepReference;

        private void ResetScopeEventBinding()
        {
            ClearHistoryQuery();
            ClearScopeBoundaryNeighborhood();
            ClearScopeExponentialCapture();
            ClearRuntimeThermalQuery();
            _scopeStepReferenceEventId=null;
            _scopeStepReferenceSourceBoundaryId=null;
            if(ScopeCapturedEventCombo!=null) ScopeCapturedEventCombo.ItemsSource=null;
            if(ScopeCapturedEventHint!=null) ScopeCapturedEventHint.Text="No event binding in this trajectory. List accepted capture receipts to choose one explicitly.";
        }

        private void OnScopeStepReferenceEdited(object sender,TextChangedEventArgs e)
        {
            if(_scopeWritingStepReference) return;
            _scopeStepReferenceEventId=null;
            _scopeStepReferenceSourceBoundaryId=null;
            if(ScopeCapturedEventHint!=null)
                ScopeCapturedEventHint.Text="Manual captured-relative reference. It is not tied to an absolute event as a live record moves.";
        }

        private double ResolveScopeStepReference(ScopeFrame frame)
        {
            if(_scopeStepReferenceSourceBoundaryId!=null) return ResolveScopeSourceBoundaryReference(frame);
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

        private double ResolveScopeSourceBoundaryReference(ScopeFrame frame)
        {
            try
            {
                var entry=new ScopeCapturedGeneratorBoundaries(frame).RequireRawStepReference(_scopeStepReferenceSourceBoundaryId);
                WriteScopeEventReference(entry.BoundaryRelativeSeconds.Value);
                ScopeCapturedEventHint.Text="Bound to GEN CH"+entry.Channel+" "+entry.Kind+" at absolute t="
                    +entry.BoundaryAbsoluteSeconds.ToString("G9",CultureInfo.InvariantCulture)
                    +" s; relative position follows this raw capture. Left/right SOURCE open-circuit values are NOT receiver initial/target levels. Edit the reference field to unbind.";
                return entry.BoundaryRelativeSeconds.Value;
            }
            catch(ArgumentException)
            {
                ScopeCapturedEventHint.Text="Bound finite source boundary is unavailable in this eligible raw record. Last displayed relative time is NOT used; hold an eligible record or edit the reference to unbind.";
                throw;
            }
        }

        private static double CapturedBoundaryTime(object entry)
        { return entry is ScopeCapturedGeneratorBoundary source?source.BoundaryAbsoluteSeconds:((ScopeCapturedEvent)entry).BoundaryAbsoluteSeconds; }
        private static bool CapturedBoundaryCanReference(object entry)
        { return entry is ScopeCapturedGeneratorBoundary source?source.CanReferenceRawStep:((ScopeCapturedEvent)entry).CanReferenceRawStep; }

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
                var sources=new ScopeCapturedGeneratorBoundaries(_scope.LastFrame);
                var items=new List<object>();
                foreach(var item in view.Events) items.Add(item);
                foreach(var item in sources.Events) items.Add(item);
                items.Sort((a,b)=>CapturedBoundaryTime(a).CompareTo(CapturedBoundaryTime(b)));
                if(items.Count>256) items.RemoveRange(0,items.Count-256);
                ScopeCapturedEventCombo.ItemsSource=items;
                int selected=items.Count-1;
                for(int i=items.Count-1;i>=0;i--)
                    if(CapturedBoundaryCanReference(items[i])) { selected=i; break; }
                ScopeCapturedEventCombo.SelectedIndex=selected;
                int total=view.TotalReceiptCount+sources.TotalReceiptCount;
                ScopeCapturedEventHint.Text=items.Count+" shown / "+total+" ordinary/source receipts; "
                    +(total-items.Count)+" older rows omitted. No receiver connectivity, initial/target levels or causal response is inferred. Pending or superseded source boundaries cannot define raw step references.";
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
                var source=ScopeCapturedEventCombo.SelectedItem as ScopeCapturedGeneratorBoundary;
                if(source!=null)
                {
                    var captured=new ScopeCapturedGeneratorBoundaries(_scope.LastFrame).RequireRawStepReference(source.Id);
                    _scopeStepReferenceEventId=null;
                    _scopeStepReferenceSourceBoundaryId=captured.Id;
                    ResolveScopeSourceBoundaryReference(_scope.LastFrame);
                    RenderScopeRawAnalysis(_scope.LastFrame);
                    return;
                }
                var selected=ScopeCapturedEventCombo.SelectedItem as ScopeCapturedEvent;
                if(selected==null) throw new ArgumentException("List the current captured receipts, then choose one law boundary.");
                // A live acquisition may have replaced the frame since the
                // selector was filled. Resolve the ID against the new record
                // instead of trusting an obsolete relative time or coverage.
                var current=new ScopeCapturedEventTimeline(_scope.LastFrame);
                var entry=current.RequireRawStepReference(selected.Id);
                _scopeStepReferenceSourceBoundaryId=null;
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
