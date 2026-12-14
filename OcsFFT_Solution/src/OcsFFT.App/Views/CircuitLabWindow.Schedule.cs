using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private IReadOnlyList<TransientScheduleEntry> _runtimeScheduleRows=Array.Empty<TransientScheduleEntry>();
        private IReadOnlyList<TransientEventReceipt> _runtimeScheduleReceipts=Array.Empty<TransientEventReceipt>();
        private bool _refreshingRuntimeSchedule;
        private IReadOnlyList<GeneratorBoundaryReceipt> _runtimeGeneratorBoundaryReceipts=Array.Empty<GeneratorBoundaryReceipt>();
        private IReadOnlyList<GeneratorFiniteBoundary> _runtimeGeneratorBoundaryPending=Array.Empty<GeneratorFiniteBoundary>();

        private TransientSession RequireRuntimeScheduleOwner()
        {
            if(_runtimeBusy) throw new InvalidOperationException("Wait until the solver acknowledges Pause; a worker still owns this trajectory.");
            if(_runtimeSession==null) throw new InvalidOperationException("Start a trajectory, then Pause before authoring its physical events.");
            if(_runtimeSession.State!=SimulationRunState.Ready&&_runtimeSession.State!=SimulationRunState.Paused)
                throw new InvalidOperationException("Pause the trajectory before editing or exporting its pending schedule.");
            return _runtimeSession;
        }

        private void OnRuntimeScheduleExpanded(object sender,RoutedEventArgs e)
        { if(RuntimeScheduleStatus!=null) RefreshRuntimeSchedule(); }

        private void OnRefreshRuntimeSchedule(object sender,RoutedEventArgs e)
        { LabLogOperation(); RefreshRuntimeSchedule(); }

        private void RefreshRuntimeSchedule()
        {
            if(RuntimeScheduleStatus==null||RuntimeEventTargetCombo==null||RuntimePendingEvents==null||_refreshingRuntimeSchedule) return;
            _refreshingRuntimeSchedule=true;
            try
            {
                bool editable=!_runtimeBusy&&_runtimeSession!=null
                    &&(_runtimeSession.State==SimulationRunState.Ready||_runtimeSession.State==SimulationRunState.Paused);
                RuntimeAddEventButton.IsEnabled=editable;
                RuntimeCancelEventButton.IsEnabled=editable;
                RuntimeImportEventButton.IsEnabled=editable;
                if(_runtimeSession==null)
                {
                    RuntimeEventTargetCombo.ItemsSource=null;
                    RuntimePendingEvents.ItemsSource=null;
                    _runtimeScheduleRows=Array.Empty<TransientScheduleEntry>();
                    _runtimeScheduleReceipts=Array.Empty<TransientEventReceipt>();
                    RuntimeEventTargetHint.Text="No active compiled trajectory. Start and Pause to list existing editable laws.";
                    RuntimeScheduleStatus.Text="No session schedule. Reset/recompile discards the old session's pending commands.";
                    RuntimeAppliedEvents.Text="";
                    _runtimeGeneratorBoundaryReceipts=Array.Empty<GeneratorBoundaryReceipt>();
                    _runtimeGeneratorBoundaryPending=Array.Empty<GeneratorFiniteBoundary>();
                    RuntimeGeneratorBoundariesText.Text="No source timeline in an active trajectory.";
                    if(_projectPhysicalSession!=null)
                    {
                        RuntimeEventTargetHint.Text="Retained physical trajectory: use Operate MAIN physical part for full boundary/switch source plans. Mid-run law replacement is not allowed to reset stored state silently.";
                        RuntimeScheduleStatus.Text="MAIN PHYSICAL session; legacy source/resistor scheduling is unavailable. Accepted electrical/thermal/mechanical state is retained across Pause.";
                        RuntimeGeneratorBoundariesText.Text="Physical source edges, contact plans, connector ramps and PWM boundaries come from the retained complete main document.";
                    }
                    return;
                }
                if(editable)
                {
                    var selected=RuntimeEventTargetCombo.SelectedItem as TransientScheduleTarget;
                    string selectedOwner=selected?.Owner.Value;
                    var targets=_runtimeSession.ScheduleTargetsSnapshot();
                    RuntimeEventTargetCombo.ItemsSource=targets;
                    int selection=targets.Count>0?0:-1;
                    for(int i=0;i<targets.Count;i++) if(targets[i].Owner.Value==selectedOwner) { selection=i; break; }
                    RuntimeEventTargetCombo.SelectedIndex=selection;
                    _runtimeScheduleRows=TransientScheduleDocument.FromChanges(_runtimeSession.ScheduledChangesSnapshot()).Entries;
                    _runtimeScheduleReceipts=_runtimeSession.ScheduledReceiptsSnapshot();
                    _runtimeGeneratorBoundaryReceipts=_runtimeSession.GeneratorBoundaryReceiptsSnapshot();
                    _runtimeGeneratorBoundaryPending=_runtimeSession.PendingGeneratorBoundariesSnapshot();
                    RuntimePendingEvents.ItemsSource=_runtimeScheduleRows;
                    RuntimeScheduleStatus.Text="EDITABLE · accepted t = "+_runtimeSession.Time.ToString("G9",CultureInfo.InvariantCulture)
                        +" s · "+_runtimeScheduleRows.Count+" pending · "+_runtimeSession.ReservedScheduledChangeIds+" reserved IDs. C/L history is preserved.";
                    ShowRuntimeScheduleTarget(false);
                }
                else
                {
                    if(_runtimeLastPublished!=null)
                    {
                        _runtimeScheduleReceipts=_runtimeLastPublished.ScheduledEventReceipts;
                        _runtimeGeneratorBoundaryReceipts=_runtimeLastPublished.GeneratorBoundaryReceipts;
                    }
                    string pending=_runtimeLastPublished==null?"unknown":_runtimeLastPublished.PendingScheduledChanges.ToString(CultureInfo.InvariantCulture);
                    RuntimeScheduleStatus.Text=(_runtimeBusy?"WORKER OWNS TRAJECTORY":"READ ONLY · "+_runtimeSession.State)
                        +" · latest published pending count "+pending+". The list is the last paused editor snapshot; Pause + Refresh for current pending rows.";
                }
                RuntimeAppliedEvents.Text=TransientScheduleReport.AppliedText(_runtimeScheduleReceipts,6);
                RuntimeGeneratorBoundariesText.Text=(editable?"":"Future list below is the LAST PAUSED snapshot, not a worker-owned live queue.\n")
                    +GeneratorBoundaryReport.PendingText(_runtimeGeneratorBoundaryPending,4)+"\n"
                    +GeneratorBoundaryReport.AcceptedText(_runtimeGeneratorBoundaryReceipts,4);
            }
            finally { _refreshingRuntimeSchedule=false; }
        }

        private void OnRuntimeEventTargetChanged(object sender,SelectionChangedEventArgs e)
        {
            if(!_refreshingRuntimeSchedule) ShowRuntimeScheduleTarget(true);
        }

        private void ShowRuntimeScheduleTarget(bool replaceValue)
        {
            if(RuntimeEventTargetHint==null) return;
            var target=RuntimeEventTargetCombo.SelectedItem as TransientScheduleTarget;
            if(target==null) { RuntimeEventTargetHint.Text="No ordinary source/resistor primitive is available in this trajectory."; return; }
            RuntimeEventTargetHint.Text=target.Owner+" · new value in "+target.Unit+" · ordered terminals "+target.TerminalA+" → "+target.TerminalB
                +(target.CanSchedule?" · baseline is the current accepted law, not another pending event": " · LOCKED: "+target.RefusalReason);
            if(replaceValue&&RuntimeEventValueBox!=null) RuntimeEventValueBox.Text=target.CurrentValue.ToString("R",CultureInfo.InvariantCulture);
        }

        private void OnUseRuntimeEventTime(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            RunRuntimeScheduleAction(()=>
            {
                var session=RequireRuntimeScheduleOwner();
                RuntimeEventTimeBox.Text=session.Time.ToString("R",CultureInfo.InvariantCulture);
                RuntimeEventTimeUnit.SelectedIndex=0;
                return "Boundary set to the current accepted time. A change there applies only to the next electrical interval.";
            });
        }

        private void OnAddRuntimeEvent(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            RunRuntimeScheduleAction(()=>
            {
                var session=RequireRuntimeScheduleOwner();
                var target=RuntimeEventTargetCombo.SelectedItem as TransientScheduleTarget;
                if(target==null) throw new ArgumentException("Select an existing compiled source or resistor law.");
                double at=RuntimeSeconds(RuntimeEventTimeBox.Text,RuntimeEventTimeUnit.SelectedIndex);
                double value=RuntimeNumber(RuntimeEventValueBox.Text);
                string description=RuntimeEventDescriptionBox.Text;
                string id="authored-"+Guid.NewGuid().ToString("N");
                IReadOnlyList<TransientScheduledChange> changes;
                int pattern=RuntimeEventPatternCombo.SelectedIndex;
                if(pattern==0) changes=new[]{target.CreateChange(id,at,value,description)};
                else
                {
                    double width=RuntimeNumber(RuntimeEventWidthBox.Text);
                    int count=RuntimeScheduleCount(RuntimeEventCountBox.Text);
                    if(pattern==1) changes=TransientSchedulePattern.Pulses(target,id,at,value,width,
                        RuntimeNumber(RuntimeEventPeriodBox.Text),count,description);
                    else if(pattern==2) changes=TransientSchedulePattern.Ramp(target,id,at,at+width,value,count,description);
                    else throw new ArgumentException("Choose a supported finite-law authoring pattern.");
                }
                session.ScheduleChanges(changes);
                return "Queued "+changes.Count+" event(s) atomically. No physical time or storage state advanced. Resume Play to solve them.";
            });
        }

        private void OnCancelRuntimeEvents(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            RunRuntimeScheduleAction(()=>
            {
                var session=RequireRuntimeScheduleOwner();
                var ids=new List<string>();
                foreach(var item in RuntimePendingEvents.SelectedItems)
                {
                    var entry=item as TransientScheduleEntry;
                    if(entry!=null) ids.Add(entry.Id);
                }
                if(ids.Count==0) throw new ArgumentException("Select pending rows to cancel. Accepted laws are not rolled back.");
                int removed=session.CancelScheduledChanges(ids);
                return "Canceled "+removed+" pending command(s). Accepted circuit state is unchanged; their IDs remain reserved.";
            });
        }

        private void RunRuntimeScheduleAction(Func<string> action)
        {
            try
            {
                string result=action();
                RefreshRuntimeSchedule();
                RuntimeScheduleStatus.Text+="\n"+result;
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                RefreshRuntimeSchedule();
                RuntimeScheduleStatus.Text+="\nSchedule action refused: "+ex.Message;
            }
        }

        private static int RuntimeScheduleCount(string text)
        {
            int value;
            if(!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value)||value<1||value>TransientSession.MaximumPendingChanges)
                throw new ArgumentException("Pattern count must be a positive integer within the finite event budget.");
            return value;
        }
    }
}
