using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ComponentInstanceId _componentDragOwner;
        private PhysicalDragSession _componentPhysicalDrag;
        private NativeDragSession _componentNativeDrag;
        private Placement _componentDragOriginal, _componentDragProposed;
        private Point3D _componentDragAnchor;
        private bool _componentDragAnchorValid;

        private void BeginComponentDrag(ComponentInstanceId owner)
        {
            if(!_componentDragOwner.IsEmpty) CancelComponentDrag();
            Placement original;
            if (!_placements.TryGetValue(owner,out original)) return;
            _componentPhysicalDrag=null;
            _componentNativeDrag=null;
            if(_physicalParts.TryGet(owner,out _))
            {
                try { _componentPhysicalDrag=new PhysicalDragSession(SnapshotBenchDocument(),owner); }
                catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
                {
                    SelectionLine.Text="Cannot begin retained drag: "+error.Message;
                    return;
                }
            }
            else
            {
                var component=_graph.Component(owner);
                if(component!=null&&PartLibrary.Resolve(component,_values)?.Footprint!=null)
                {
                    try { _componentNativeDrag=new NativeDragSession(SnapshotBenchDocument(),owner); }
                    catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
                    {
                        SelectionLine.Text="Cannot begin native drag: "+error.Message;
                        return;
                    }
                }
            }
            _componentDragOwner=owner;
            _componentDragOriginal=original;
            _componentDragProposed=original;
            _componentDragAnchorValid=_scene.TryProjectToWorkbenchPlane(Mouse.GetPosition(LabViewport),
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),0,out _componentDragAnchor);
        }

        private void PreviewComponentDragAt(Point pointer)
        {
            if (_componentDragOwner.IsEmpty || !_componentDragAnchorValid) return;
            try { PreviewComponentDragCore(pointer); }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                CancelComponentDrag();
                SelectionLine.Text="Preview refused; authoritative placement and contacts retained. "+error.Message;
            }
        }

        private void PreviewComponentDragCore(Point pointer)
        {
            Point3D current;
            if (!_scene.TryProjectToWorkbenchPlane(pointer,
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),0,out current)) return;
            _componentDragProposed=new Placement(_componentDragOriginal.X+current.X-_componentDragAnchor.X,
                _componentDragOriginal.Y+current.Y-_componentDragAnchor.Y,
                _componentDragOriginal.Z+0.003,_componentDragOriginal.RotationRadians);
            var previewPlacements=new Dictionary<ComponentInstanceId,Placement>(_placements);
            if(_physicalParts.TryGet(_componentDragOwner,out var retained))
            {
                if(_componentPhysicalDrag!=null)
                {
                    _componentPhysicalDrag.ProposeOffset(current.X-_componentDragAnchor.X,
                        current.Y-_componentDragAnchor.Y);
                    _componentDragProposed=_componentPhysicalDrag.Proposed;
                    previewPlacements[_componentDragOwner]=_componentPhysicalDrag.RenderPose();
                }
                else previewPlacements[_componentDragOwner]=_componentDragProposed;
                var detachedPreview=_breadboardSeats.Clone();
                detachedPreview.RemoveComponent(_componentDragOwner);
                _scene.RebuildPlacementPreview(_graph,previewPlacements,detachedPreview,_breadboards,_wireRoutes);
                SelectionLine.Text=retained.Carrier==null
                    ?"Move retained package · release over board for exact lead fit or a separate DIP carrier; Esc cancels"
                    :"Move package and DIP carrier together · release over board to reseat all named headers; Esc cancels";
                return;
            }
            BreadboardInsertionPlan target;
            EditResult preview;
            if(_componentNativeDrag!=null)
            {
                _componentDragProposed=_componentNativeDrag.ProposeOffset(
                    current.X-_componentDragAnchor.X,current.Y-_componentDragAnchor.Y);
                preview=_componentNativeDrag.Review(out target);
            }
            else preview=BreadboardInsertion.Plan(_graph,_placements,_breadboards,
                _breadboardSeats,_componentDragOwner,_componentDragProposed,out target,_dcSupply,_generator,_scope,_values);
            Placement renderPose=_componentDragProposed;
            if (preview.Ok)
            {
                renderPose=target.Placement;
                renderPose.Z+=0.002;
            }
            previewPlacements[_componentDragOwner]=renderPose;
            BreadboardSeatMap previewSeats=_breadboardSeats.Clone();
            previewSeats.RemoveComponent(_componentDragOwner);
            // A temporary render snapshot only: neither physical contacts nor
            // the graph/solver elements are modified while the pointer moves.
            _scene.RebuildPlacementPreview(_graph,previewPlacements,previewSeats,_breadboards,_wireRoutes);
            if (target!=null) _scene.ShowInsertionTargets(target.Contacts,preview.Ok,target.ShuntsComponent);
            SelectionLine.Text=preview.Ok
                ? "Release to seat on "+target.Board+(target.ShuntsComponent ? " · short-circuit confirmation required" : " · all lead holes available")
                : "No seated preview: "+preview.Detail+" · Outside all boards, release to move onto bench with contacts detached; Esc cancels";
        }

        private void FinishComponentDrag()
        {
            if (_componentDragOwner.IsEmpty) return;
            ComponentInstanceId owner=_componentDragOwner;
            Placement proposed=_componentDragProposed;
            proposed.Z=_componentDragOriginal.Z;
            _componentDragOwner=default(ComponentInstanceId);
            _componentDragAnchorValid=false;
            var retainedDrag=_componentPhysicalDrag;
            _componentPhysicalDrag=null;
            var nativeDrag=_componentNativeDrag;
            _componentNativeDrag=null;
            CommitComponentDrop(owner,proposed,retainedDrag,nativeDrag);
        }

        private void CancelComponentDrag()
        {
            if (_componentDragOwner.IsEmpty) return;
            _componentDragOwner=default(ComponentInstanceId);
            _componentDragAnchorValid=false;
            if(_componentPhysicalDrag?.State==PhysicalDragState.Active) _componentPhysicalDrag.Cancel();
            _componentPhysicalDrag=null;
            if(_componentNativeDrag?.State==NativeDragState.Active) _componentNativeDrag.Cancel();
            _componentNativeDrag=null;
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
        }

        private void CommitComponentDrop(ComponentInstanceId owner,Placement proposed,PhysicalDragSession retainedDrag=null,NativeDragSession nativeDrag=null)
        {
            if(_graph.Component(owner)==null||
                (retainedDrag!=null&&!_physicalParts.TryGet(owner,out _)))
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Drop refused: original drag owner was removed or replaced.";
                return;
            }
            if(_physicalParts.TryGet(owner,out _))
            {
                try
                {
                    var source=SnapshotBenchDocument();
                    if(retainedDrag!=null&&retainedDrag.Owner!=owner)
                        throw new ArgumentException("Drag owner changed; no drop was applied.");
                    var result=retainedDrag==null
                        ?PhysicalCarrierPlacement.Drop(source,owner,proposed,_activeBoardId)
                        :retainedDrag.Commit(source,_activeBoardId);
                    if(!result.Seated&&TryGetActiveBreadboard(out var dropBoard))
                    {
                        dropBoard.WorldToLocal(proposed.X,proposed.Y,proposed.Z,out double x,out double y,out _);
                        if(Math.Abs(x)<=dropBoard.Definition.WidthM*.5&&Math.Abs(y)<=dropBoard.Definition.DepthM*.5)
                            throw new ArgumentException(result.Notice);
                    }
                    AdoptPhysicalProjectAtomically(result.Project);
                    SelectionLine.Text=result.Notice;
                }
                catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
                {
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Physical drop refused; original package, carrier and contacts retained. "+error.Message;
                }
                return;
            }
            ComponentInstance component=_graph.Component(owner);
            PartTemplate template=component==null ? null : PartLibrary.Resolve(component,_values);
            if (template==null)
            {
                // The internal measurement marker is not a through-hole part.
                _placements[owner]=proposed;
                _breadboards.Unmount(owner);
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Moved measurement marker; no physical insertion was claimed.";
                return;
            }
            // Off-board movement is an explicit unseating operation, not a
            // failed insertion that sends the part back to its old position.
            try
            {
                var freeSource=SnapshotBenchDocument();
                if(!NativeBenchMotion.IsOverBoard(freeSource,proposed))
                {
                    if(nativeDrag!=null&&!nativeDrag.Matches(freeSource))
                        throw new ArgumentException("Workspace changed during drag; restart the gesture.");
                    var freeCandidate=NativeBenchMotion.Prepare(freeSource,owner,proposed);
                    AdoptPhysicalProjectAtomically(freeCandidate,freeSource);
                    SelectionLine.Text="Moved native package to bench; actual board seats detached. Named wire nets retained; no board copper contact is claimed.";
                    return;
                }
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Bench movement refused; original document retained. "+error.Message;
                return;
            }
            BreadboardInsertionPlan plan;
            EditResult planned=BreadboardInsertion.Plan(_graph,_placements,_breadboards,
                _breadboardSeats,owner,proposed,out plan,_dcSupply,_generator,_scope,_values);
            if (!planned.Ok)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Drop refused; original placement and contacts retained. "+planned;
                return;
            }
            LabProject nativeDropSource;
            try { nativeDropSource=SnapshotBenchDocument(); }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Cannot stage native insertion: "+error.Message;
                return;
            }
            bool allowShunt=false;
            if (plan.ShuntsComponent)
            {
                allowShunt=MessageBox.Show(this,
                    "Both leads would enter the same continuous copper strip, shunting this component.\n\n"
                    +"Continue only for a deliberate short-circuit experiment.","Breadboard short-circuit warning",
                    MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
                if (!allowShunt)
                {
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Insertion cancelled; the original placement and contacts are unchanged.";
                    return;
                }
            }
            bool nativePublished=false;
            try
            {
                var prepared=nativeDrag==null
                    ?NativeProjectInsertion.Prepare(nativeDropSource,owner,proposed,allowShunt)
                    :nativeDrag.Prepare(nativeDropSource,allowShunt);
                if(!prepared.Ready)
                {
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Drop refused; original native contacts retained. "+prepared.Result;
                    return;
                }
                AdoptPhysicalProjectAtomically(prepared.Candidate(),nativeDropSource);
                nativePublished=true;
                _activeBoardId=prepared.Plan.Board;
                RefreshBreadboardChoices(_activeBoardId);
                _scene.ShowInsertionFeedback(owner);
                SelectionLine.Text=prepared.Result.Detail;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text=(nativePublished
                    ?"Native insertion document was published; subsequent visual feedback failed. "
                    :"Native insertion publication refused. ")+error.Message;
            }
        }
    }
}
