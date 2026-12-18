using System;
using System.Collections.Generic;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private BoardDragSession _boardDrag;
        private void BeginBoardDrag(BoardId board,Point pointer)
        {
            CancelBoardDrag();
            if(!_componentDragOwner.IsEmpty) CancelComponentDrag();
            if(_movingInstrument!=null) FinishInstrumentMove(true);
            StopWorkbenchNavigation();
            try
            {
                RequirePhysicalPublicationIdle();
                if(!_scene.TryCaptureWorkbenchProjection(
                    new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),out var frame))
                    throw new ArgumentException("No finite perspective workbench frame available.");
                _boardDrag=new BoardDragSession(SnapshotBenchDocument(),board,frame,pointer.X,pointer.Y);
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _boardDrag=null;
                SelectionLine.Text="Cannot begin board drag: "+error.Message;
            }
        }
        private void PreviewBoardDrag(Point pointer)
        {
            if(_boardDrag==null) return;
            try
            {
                _scene.TryCaptureWorkbenchProjection(
                    new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),out var frame);
                if(!_boardDrag.Propose(frame,pointer.X,pointer.Y))
                {
                    if(_boardDrag.Failure!=null)
                        SelectionLine.Text="Board release here will cancel: "+_boardDrag.Failure;
                    return;
                }
                var candidate=_boardDrag.Preview();
                var placements=new Dictionary<ComponentInstanceId,Placement>();
                foreach(var id in candidate.Placements.Ids)
                    if(candidate.Placements.TryGet(id,out var pose)) placements.Add(id,pose);
                // VH-02 board path: translate the rigid set and re-draw only
                // the hole-riding overlays; any non-rigid candidate refuses
                // and this stays on the verbatim full-preview rebuild.
                if(!_scene.TryPreviewBoardMove(candidate.Breadboards,placements))
                    _scene.RebuildPlacementPreview(candidate.Graph,placements,candidate.BreadboardSeats,
                        candidate.Breadboards,candidate.WireRoutes);
                var review=_boardDrag.Review();
                SelectionLine.Text=review.Inventory.Describe()+" Release for one Undo step."
                    +(review.BodyCoverageComplete?"":" Body coverage incomplete for "+review.UnresolvedBodies.Count+" owner(s).");
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                CancelBoardDrag();
                SelectionLine.Text="Board preview refused; authoritative assembly unchanged. "+error.Message;
            }
        }
        private void FinishBoardDrag(Point pointer)
        {
            if(_boardDrag==null) return;
            PreviewBoardDrag(pointer);
            var drag=_boardDrag;
            if(drag==null) return;
            _boardDrag=null;
            try
            {
                if(!drag.CanPrepare)
                {
                    drag.Cancel();
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Board drag cancelled; original assembly and contacts retained.";
                    return;
                }
                var source=SnapshotBenchDocument();
                var plan=drag.Prepare(source);
                if(plan.ChangesDocument) AdoptPhysicalProjectAtomically(plan.After(),source,plan.Label);
                else _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Board assembly published as one history step; actual aperture and wiring identities unchanged.";
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Board release refused; no stale assembly published. "+error.Message;
            }
        }
        private void CancelBoardDrag()
        {
            var drag=_boardDrag;
            _boardDrag=null;
            if(drag==null) return;
            if(drag.State==BoardDragState.Active) drag.Cancel();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
        }
    }
}
