using System;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void RequirePhysicalPublicationIdle()
        {
            if(!_componentDragOwner.IsEmpty||_movingInstrument!=null||_boardDrag!=null)
                throw new InvalidOperationException("Finish or cancel the active placement preview before another document publication.");
            if(_runtimeBusy||_runtimeTimer?.IsEnabled==true)
                throw new InvalidOperationException("Pause the runtime at an accepted publication before replacing the document or replaying document history.");
        }
        private Action<LabProject> PhysicalPublicationCallback()
        {
            var selectedPin=_lastPin;
            if(!selectedPin.IsEmpty&&(_lastPicked.IsEmpty||selectedPin.Owner!=_lastPicked))
                selectedPin=default(PinId);
            var selection=new WorkbenchSelectionBookmark(_lastPicked,selectedPin,_activeBoardId);
            var starter=_starterOrigin;
            var camera=_scene.CaptureCameraPose();
            string previousSelectionText=SelectionLine.Text;
            return project=>
            {
                try
                {
                    var current=SnapshotBenchDocument();
                    if(BenchInstrumentPresentationUpdate.TryPrepare(current,project,out var presentation))
                    {
                        _scene.InstrumentLayout=presentation.Layout(current);
                        _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    }
                    else if(WirePathPresentationUpdate.TryPrepare(current,project,out var wirePresentation))
                    {
                        var selectedRoute=_selectedWireRouteId;
                        _wireRoutes=wirePresentation.Routes(current);
                        InvalidateAuthoredBendPreparation();
                        _cableShapeCancellation?.Cancel();
                        _scene.ClearCableGeometryPreview();
                        _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                        RefreshWireRouteChoices(selectedRoute);
                    }
                    else AdoptProject(project,true,true);
                }
                finally
                {
                    _starterOrigin=starter;
                    // Also restore when rendering throws and publication rolls
                    // back. Camera is local UI state, not document content.
                    _scene.RestoreCameraPose(camera);
                }
                var resolved=selection.Resolve(project);
                _lastPicked=resolved.Component;
                _lastPin=resolved.Pin;
                if(!resolved.Board.IsEmpty)
                {
                    _activeBoardId=resolved.Board;
                    RefreshBreadboardChoices(_activeBoardId);
                }
                ShowValue(_lastPicked);
                SelectionLine.Text=resolved.SameSelection(selection)?previousSelectionText:
                    "Document adopted; removed selection identities were cleared.";
            };
        }
        private void ObservePhysicalPublicationReceipt(ProjectPublicationReceipt receipt)
        {
            _lastPhysicalDocumentReceipt=receipt??throw new ArgumentNullException(nameof(receipt));
            _physicalDocumentRecoveryRequired=receipt.Outcome==ProjectPublicationOutcome.RecoveryFailed;
            if(!receipt.Accepted)
                ResultBox.Text=receipt.Describe()+"\n\n"+_physicalPublicationJournal.Describe();
            receipt.RequireAccepted();
        }
        private void ReplayPhysicalDocument(bool redo)
        {
            try
            {
                RequirePhysicalPublicationIdle();
                if(!_componentDragOwner.IsEmpty)
                    throw new InvalidOperationException("Finish or cancel the active component drag before document replay.");
                if(_physicalDocumentRecoveryRequired)
                    throw new InvalidOperationException("Document recovery was not verified. Reload a known project before replaying history.");
                if(_physicalPublicationJournal==null)
                    throw new InvalidOperationException("No document publication history exists for this workspace.");
                var publish=PhysicalPublicationCallback();
                var receipt=redo
                    ?_physicalPublicationJournal.Redo(SnapshotBenchDocument,publish,PreflightPhysicalProject)
                    :_physicalPublicationJournal.Undo(SnapshotBenchDocument,publish,PreflightPhysicalProject);
                ObservePhysicalPublicationReceipt(receipt);
                SelectionLine.Text=(redo?"Redid":"Undid")+" document edit. Solver records were invalidated, not replayed.";
                ResultBox.Text=receipt.Describe()+"\n\n"+_physicalPublicationJournal.Describe();
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                ResultBox.Text="Document history replay refused. "+error.Message;
            }
        }
        private void OnUndoPhysicalDocument(object sender,RoutedEventArgs e)
        {
            ReplayPhysicalDocument(false);
        }
        private void OnRedoPhysicalDocument(object sender,RoutedEventArgs e)
        {
            ReplayPhysicalDocument(true);
        }
        private void OnResetPhysicalDocumentHistory(object sender,RoutedEventArgs e)
        {
            try
            {
                RequirePhysicalPublicationIdle();
                if(_physicalDocumentRecoveryRequired)
                    throw new InvalidOperationException("Resetting history cannot certify failed recovery. Reload a known project first.");
                if(!_componentDragOwner.IsEmpty)
                    throw new InvalidOperationException("Cancel the component drag before starting another history baseline.");
                if(MessageBox.Show(this,
                    "Use the current complete document as the new history baseline?\n\n"
                    +"This discards only the document undo/redo timeline. It does not undo edits, clear other history owners or restore solver trajectories.",
                    "Start document publication history",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                    MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                var source=SnapshotBenchDocument();
                if(_physicalPublicationJournal==null)
                    _physicalPublicationJournal=new ProjectPublicationJournal(source);
                else _physicalPublicationJournal.Reset(source);
                _lastPhysicalDocumentReceipt=null;
                ResultBox.Text="Started document history from the current authoritative snapshot.\n"+
                    _physicalPublicationJournal.Describe();
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                ResultBox.Text="Cannot reset document history. "+error.Message;
            }
        }
        private void OnReviewPhysicalDocumentHistory(object sender,RoutedEventArgs e)
        {
            try
            {
                if(_physicalPublicationJournal==null)
                {
                    ResultBox.Text="No document publication journal yet. The first retained edit or staged native insertion establishes its baseline.";
                    return;
                }
                bool matches=_physicalPublicationJournal.Matches(SnapshotBenchDocument());
                string nextChange="";
                if(matches&&!_physicalPublicationJournal.RequiresReset)
                {
                    if(_physicalPublicationJournal.CanUndo)
                        nextChange="\n\nNEXT UNDO RECORDS\n"+_physicalPublicationJournal.ReviewUndo().InspectChanges().Describe();
                    else if(_physicalPublicationJournal.CanRedo)
                        nextChange="\n\nNEXT REDO RECORDS\n"+_physicalPublicationJournal.ReviewRedo().InspectChanges().Describe();
                    var archive=_physicalPublicationJournal.ExportArchive(SnapshotBenchDocument());
                    if(archive.UndoCount>1)
                        nextChange+="\n\nRETAINED UNDO PATH (REVIEW ONLY)\n"+
                            ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Undo,archive.UndoCount).Describe();
                    if(archive.RedoCount>1)
                        nextChange+="\n\nRETAINED REDO PATH (REVIEW ONLY)\n"+
                            ProjectHistoryReview.Inspect(archive,ProjectHistoryDirection.Redo,archive.RedoCount).Describe();
                }
                ResultBox.Text=_physicalPublicationJournal.Describe()+
                    "\nAuthoritative document still matches: "+matches+
                    "\nUndo: "+_physicalPublicationJournal.UndoLabel+
                    "\nRedo: "+_physicalPublicationJournal.RedoLabel+
                    "\n\n"+(_lastPhysicalDocumentReceipt?.Describe()??"No publication receipt in this history baseline.")+
                    "\n\nHistory is not serialized into project files; explicit portable history archives are separate. " +
                    "It does not certify physics, recover charts or remember deleted selection identities."+nextChange;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                ResultBox.Text="Cannot inspect document history. "+error.Message;
            }
        }
    }
}
