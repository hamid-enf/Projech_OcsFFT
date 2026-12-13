using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private AuthoredWireBendPlan _authoredBendPlan;
        private CheckedAuthoredWirePlan _checkedAuthoredBends;
        private readonly WireRouteGeometryHistory _authoredBendHistory=new WireRouteGeometryHistory();
        private int _authoredBendVersion;
        private string _authoredBendFingerprint;
        private string _authoredBendCsv;
        private bool _authoredBendBusy;
        private void ResetAuthoredBendHistory()
        {
            InvalidateAuthoredBendPreparation();
            _authoredBendHistory.Clear();
            _cableShapeCancellation?.Cancel();
        }
        private void InvalidateAuthoredBendPreparation()
        {
            _authoredBendPlan=null;
            _checkedAuthoredBends=null;
            _authoredBendCsv=null;
        }
        private async void OnPrepareAuthoredWireBends(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_authoredBendBusy||_cableShapeBusy||_cableGeometryClosed)
                return;
            WireRoute route;
            if(!TryGetSelectedWireRoute(out route))
            {
                StatusLine.Text="Select a saved Polyline wire route first.";
                return;
            }
            InvalidateAuthoredBendPreparation();
            _cableShapeCancellation?.Cancel();
            _cableShapeCancellation?.Dispose();
            _cableShapeCancellation=new CancellationTokenSource();
            var token=_cableShapeCancellation.Token;
            _authoredBendBusy=true;
            int version=_scene.CableGeometryVersion;
            try
            {
                BenchCablePoint start,end;
                _scene.ResolveAuthoredWireEnds(_graph,_placements,route,out start,out end);
                double radius=RequestedCableRadius();
                double tolerance=RuntimeNumber(CableChordToleranceBox.Text)/1000;
                string fingerprint=_editor.ConnectivityFingerprint(ElementsWithProbe());
                OnOpenWorkspaceDock(new Button {Tag="analysis"},e);
                ResultBox.Text="Preparing persisted circular-bend chord geometry for selected authored Polyline; no mutation yet…";
                var snapshot=_scene.CableGeometrySnapshot?.CandidateSnapshot();
                if(snapshot==null)
                    throw new ArgumentException("No complete candidate geometry snapshot available.");
                var checkedPlan=await Task.Run(()=>CheckedAuthoredWirePlan.Create(route,start,end,radius,tolerance,snapshot,cancellation:token),token);
                var plan=checkedPlan.Plan;
                WireRoute current;
                if(_cableGeometryClosed||token.IsCancellationRequested||version!=_scene.CableGeometryVersion||
                    !TryGetSelectedWireRoute(out current)||!WireRouteGeometryChange.Same(route,current))
                    return;
                if(!_scene.ShowAuthoredWireBends(plan,version))
                    return;
                _scene.ShowCandidateWitnesses(checkedPlan.Clearance,version);
                _authoredBendPlan=plan;
                _checkedAuthoredBends=checkedPlan;
                _authoredBendVersion=version;
                _authoredBendFingerprint=fingerprint;
                _authoredBendCsv=checkedPlan.ToCsv();
                AuthoredBendAcknowledgement.IsChecked=false;
                ResultBox.Text=checkedPlan.ToText()+"\nAmber overlay is enlarged 15% for visibility; red crosses mark up to 64 candidate witnesses. Supplied checks are not physical certification. Check acknowledgement then Apply to persist.\n"+_authoredBendHistory.Describe();
            }
            catch(OperationCanceledException)
            {
                if(!_cableGeometryClosed&&version==_scene.CableGeometryVersion)
                    ResultBox.Text="Authored route bend preparation cancelled.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                if(!_cableGeometryClosed&&version==_scene.CableGeometryVersion)
                    ResultBox.Text="Authored route bends refused: "+ex.Message;
            }
            finally
            {
                _authoredBendBusy=false;
            }
        }
        private void OnApplyAuthoredWireBends(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_authoredBendPlan==null||_authoredBendVersion!=_scene.CableGeometryVersion)
            {
                ResultBox.Text="Prepare a current selected-route bend candidate first.";
                return;
            }
            if(AuthoredBendAcknowledgement.IsChecked!=true)
            {
                ResultBox.Text="Acknowledge that clearance is not certified and this writes persistent route geometry.";
                return;
            }
            var plan=_authoredBendPlan;
            try
            {
                WireRoute current;
                if(!TryGetSelectedWireRoute(out current)||!WireRouteGeometryChange.Same(current,plan.Source))
                    throw new InvalidOperationException("Selected authored route changed; reprepare.");
                if(_editor.ConnectivityFingerprint(ElementsWithProbe())!=_authoredBendFingerprint)
                    throw new InvalidOperationException("Circuit connectivity/element snapshot changed; reprepare.");
                BenchCablePoint start,end;
                _scene.ResolveAuthoredWireEnds(_graph,_placements,current,out start,out end);
                if(_checkedAuthoredBends==null||!ReferenceEquals(_checkedAuthoredBends.Plan,plan))
                    throw new InvalidOperationException("Mandatory body/peer clearance report is missing.");
                _checkedAuthoredBends.Apply(_authoredBendHistory,_wireRoutes,start,end);
                FinishAuthoredGeometryEdit(current.Id,"Rounded chord points applied. Existing project save retains them; re-run clearance diagnostics.");
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text="Authored route application refused: "+ex.Message;
            }
        }
        private void OnUndoAuthoredWireBends(object sender,RoutedEventArgs e){ LabLogOperation(); StepAuthoredGeometry(false); }
        private void OnRedoAuthoredWireBends(object sender,RoutedEventArgs e){ LabLogOperation(); StepAuthoredGeometry(true); }
        private async void StepAuthoredGeometry(bool redo)
        {
            if(_authoredBendBusy||_cableShapeBusy||_cableGeometryClosed)
                return;
            _authoredBendBusy=true;
            try
            {
                var change=redo?_authoredBendHistory.NextRedo:_authoredBendHistory.NextUndo;
                if(change==null)
                    throw new InvalidOperationException("No matching session geometry history entry.");
                WireRoute current;
                if(!TryGetSelectedWireRoute(out current)||current.Id!=change.Before.Id)
                    throw new InvalidOperationException("Select history route "+change.Before.Id+" before undo/redo.");
                BenchCablePoint start,end;
                _scene.ResolveAuthoredWireEnds(_graph,_placements,current,out start,out end);
                var target=redo?change.After:change.Before;
                int version=_scene.CableGeometryVersion;
                var snapshot=_scene.CableGeometrySnapshot?.CandidateSnapshot();
                if(snapshot==null)
                    throw new InvalidOperationException("No captured geometry for history revalidation.");
                _cableShapeCancellation?.Cancel();
                _cableShapeCancellation?.Dispose();
                _cableShapeCancellation=new CancellationTokenSource();
                var token=_cableShapeCancellation.Token;
                var clearance=await Task.Run(()=>CheckedAuthoredWirePlan.CheckHistory(current,target,start,end,snapshot,cancellation:token),token);
                if(_cableGeometryClosed||token.IsCancellationRequested||version!=_scene.CableGeometryVersion)
                    return;
                WireRoute stillSelected;
                if(!TryGetSelectedWireRoute(out stillSelected)||!WireRouteGeometryChange.Same(stillSelected,current))
                    throw new InvalidOperationException("Selected route changed during history revalidation.");
                clearance.RequirePassed();
                if(redo)
                    _authoredBendHistory.Redo(_wireRoutes,start,end);
                else
                    _authoredBendHistory.Undo(_wireRoutes,start,end);
                FinishAuthoredGeometryEdit(current.Id,redo?"Session route geometry redone.":"Original route geometry restored.");
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text="Route geometry undo/redo refused: "+ex.Message;
            }
            catch(OperationCanceledException)
            {
                if(!_cableGeometryClosed) ResultBox.Text="Route geometry history revalidation cancelled.";
            }
            finally
            {
                _authoredBendBusy=false;
            }
        }
        private void FinishAuthoredGeometryEdit(WireRouteId id,string message)
        {
            InvalidateAuthoredBendPreparation();
            _cableShapeCancellation?.Cancel();
            _scene.ClearCableGeometryPreview();
            AuthoredBendAcknowledgement.IsChecked=false;
            // Geometry-only change: do not rebuild electrical stamps or infer net membership.
            try
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                RefreshWireRouteChoices(id);
                ResultBox.Text=message+"\n"+_authoredBendHistory.Describe()+"\nGraph topology, conductor gauge and electrical R/L were not changed.";
                StatusLine.Text=message;
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                ResultBox.Text="Route map edit succeeded but scene refresh failed: "+ex.Message+". Undo remains available; do not assume a failed edit.";
            }
        }
        private void OnExportAuthoredWireBends(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_authoredBendCsv==null||_authoredBendPlan==null||_authoredBendVersion!=_scene.CableGeometryVersion)
            {
                ResultBox.Text="Prepare a current authored bend candidate before exporting its before/after points.";
                return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export prepared authored route geometry (not clearance certification)",
                Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="authored-wire-bends.csv"
            };
            if(dialog.ShowDialog(this)!=true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName,_authoredBendCsv,System.Text.Encoding.UTF8);
            }
            catch(Exception ex) when(ex is System.IO.IOException||ex is UnauthorizedAccessException)
            {
                LabLogException(ex);
                ResultBox.Text="Authored bend export failed: "+ex.Message;
            }
        }
    }
}
