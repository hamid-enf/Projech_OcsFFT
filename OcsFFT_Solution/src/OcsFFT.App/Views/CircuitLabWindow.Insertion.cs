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
        private GlyphDragSession _componentGlyphDrag;
        private Placement _componentDragOriginal, _componentDragProposed;
        private Point3D _componentDragAnchor;
        private bool _componentDragAnchorValid;
        private WorkbenchDragInput _componentDragInput;
        private WorkbenchProjectionFrame _componentDragProjection;

        private void BeginComponentDrag(ComponentInstanceId owner)
        {
            if(!_componentDragOwner.IsEmpty) CancelComponentDrag();
            CancelBoardDrag();
            StopWorkbenchNavigation();
            Placement original;
            if (!_placements.TryGetValue(owner,out original)) return;
            _componentPhysicalDrag=null;
            _componentNativeDrag=null;
            _componentGlyphDrag=null;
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
                if(ReferenceMarkerPlacement.IsMarker(component) || MeasurementOverlayMotion.Supports(component))
                {
                    try { _componentGlyphDrag=new GlyphDragSession(SnapshotBenchDocument(),owner); }
                    catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
                    {
                        SelectionLine.Text="Cannot begin glyph drag: "+error.Message;
                        return;
                    }
                }
                else if(component!=null&&PartLibrary.Resolve(component,_values)?.Footprint!=null)
                {
                    try { _componentNativeDrag=new NativeDragSession(SnapshotBenchDocument(),owner); }
                    catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
                    {
                        SelectionLine.Text="Cannot begin native drag: "+error.Message;
                        return;
                    }
                }
            }
            if(_componentPhysicalDrag==null && _componentNativeDrag==null && _componentGlyphDrag==null)
            {
                SelectionLine.Text="This owner has no supported drag path; unknown packages are not treated as measurement glyphs.";
                return;
            }
            _componentDragOwner=owner;
            _componentDragOriginal=original;
            _componentDragProposed=original;
            var down=Mouse.GetPosition(LabViewport);
            _componentDragAnchorValid=_scene.TryCaptureWorkbenchProjection(
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),out _componentDragProjection);
            if(_componentDragAnchorValid && _componentDragProjection.TryProject(down.X,down.Y,0,out var anchor))
                _componentDragAnchor=new Point3D(anchor.X,anchor.Y,anchor.Z);
            else _componentDragAnchorValid=false;
            if(!_componentDragAnchorValid)
            {
                CancelComponentDrag();
                SelectionLine.Text="Cannot begin drag: pointer has no finite workbench-plane projection.";
                return;
            }
            try
            {
                _componentDragInput=new WorkbenchDragInput(original,down.X,down.Y,
                    LabViewport.ActualWidth,LabViewport.ActualHeight,
                    new ExteriorPoint(_componentDragAnchor.X,_componentDragAnchor.Y,_componentDragAnchor.Z));
            }
            catch(ArgumentException error)
            {
                CancelComponentDrag();
                SelectionLine.Text="Cannot begin drag: "+error.Message;
            }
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
            if(_componentDragInput==null) return;
            if(!_scene.TryCaptureWorkbenchProjection(
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),out var frame)
                || !_componentDragProjection.Matches(frame))
                throw new ArgumentException("Camera or viewport changed during drag; restart from the current view.");
            bool projected=_componentDragProjection.TryProject(pointer.X,pointer.Y,0,out var current);
            var outcome=_componentDragInput.Sample(pointer.X,pointer.Y,
                LabViewport.ActualWidth,LabViewport.ActualHeight,projected,
                new ExteriorPoint(current.X,current.Y,current.Z));
            if(outcome!=WorkbenchDragSampleOutcome.Accepted)
            {
                if(outcome!=WorkbenchDragSampleOutcome.BelowThreshold)
                    SelectionLine.Text="Release here will cancel: pointer must project inside the unchanged viewport.";
                return;
            }
            _componentDragProposed=_componentDragInput.Proposed;
            double offsetX=_componentDragInput.OffsetX;
            double offsetY=_componentDragInput.OffsetY;
            var previewPlacements=new Dictionary<ComponentInstanceId,Placement>(_placements);
            if(_componentGlyphDrag!=null)
            {
                _componentDragProposed=_componentGlyphDrag.ProposeOffset(offsetX,offsetY);
                var glyphPlacements=_componentGlyphDrag.PreviewPlacements();
                // VH-02: transform-only preview; a refused fast path keeps
                // the full rebuild it replaces.
                if(!_scene.TryPreviewComponentPose(_componentDragOwner,
                    glyphPlacements[_componentDragOwner],glyphPlacements))
                    _scene.RebuildPlacementPreview(_graph,glyphPlacements,
                        _componentGlyphDrag.PreviewSeats(),_breadboards,_wireRoutes);
                SelectionLine.Text=_componentGlyphDrag.Kind==GlyphDragKind.VoltageDatum
                    ?"Move datum glyph · release near a free actual aperture on the active board; named reference net stays unchanged"
                    :"Move measurement overlay · presentation only, no physical contact implied; Esc cancels";
                return;
            }
            if(_physicalParts.TryGet(_componentDragOwner,out var retained))
            {
                if(_componentPhysicalDrag!=null)
                {
                    _componentPhysicalDrag.ProposeOffset(offsetX,offsetY);
                    _componentDragProposed=_componentPhysicalDrag.Proposed;
                    previewPlacements[_componentDragOwner]=_componentPhysicalDrag.RenderPose();
                }
                else previewPlacements[_componentDragOwner]=_componentDragProposed;
                var detachedPreview=_breadboardSeats.Clone();
                detachedPreview.RemoveComponent(_componentDragOwner);
                // VH-02: transform-only preview; the detached seat map is
                // only needed by the full-rebuild fallback.
                if(!_scene.TryPreviewComponentPose(_componentDragOwner,
                    previewPlacements[_componentDragOwner],previewPlacements))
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
                    offsetX,offsetY);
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
            // VH-02: the stratified fast path moves the part by transform and
            // rebuilds only the wires; a refused lookup keeps the full path.
            if(!_scene.TryPreviewComponentPose(_componentDragOwner,renderPose,previewPlacements))
                _scene.RebuildPlacementPreview(_graph,previewPlacements,previewSeats,_breadboards,_wireRoutes);
            if (target!=null) _scene.ShowInsertionTargets(target.Contacts,preview.Ok,target.ShuntsComponent);
            SelectionLine.Text=preview.Ok
                ? "Release to seat on "+target.Board+(target.ShuntsComponent ? " · short-circuit confirmation required" : " · all lead holes available")
                : "No seated preview: "+preview.Detail+" · Outside all boards, release to move onto bench with contacts detached; Esc cancels";
        }

        private void FinishComponentDrag()
        {
            if (_componentDragOwner.IsEmpty) return;
            // Mouse-up can arrive without a final MouseMove. Never publish the
            // previous preview when release has a different or invalid ray.
            PreviewComponentDragAt(Mouse.GetPosition(LabViewport));
            if(_componentDragOwner.IsEmpty) return;
            if(_componentDragInput==null || !_componentDragInput.CanComplete)
            {
                CancelComponentDrag();
                SelectionLine.Text="Drag cancelled: no valid release projection; original contacts retained.";
                return;
            }
            _componentDragInput.Complete();
            _componentDragInput=null;
            _componentDragProjection=null;
            ComponentInstanceId owner=_componentDragOwner;
            Placement proposed=_componentDragProposed;
            proposed.Z=_componentDragOriginal.Z;
            _componentDragOwner=default(ComponentInstanceId);
            _componentDragAnchorValid=false;
            var retainedDrag=_componentPhysicalDrag;
            _componentPhysicalDrag=null;
            var nativeDrag=_componentNativeDrag;
            _componentNativeDrag=null;
            var glyphDrag=_componentGlyphDrag;
            _componentGlyphDrag=null;
            CommitComponentDrop(owner,proposed,retainedDrag,nativeDrag,glyphDrag);
        }

        private void CancelComponentDrag()
        {
            if (_componentDragOwner.IsEmpty) return;
            _componentDragOwner=default(ComponentInstanceId);
            _componentDragAnchorValid=false;
            if(_componentDragInput!=null
                && (_componentDragInput.State==WorkbenchDragInputState.Armed
                    || _componentDragInput.State==WorkbenchDragInputState.Moving))
                _componentDragInput.Cancel();
            _componentDragInput=null;
            _componentDragProjection=null;
            if(_componentPhysicalDrag?.State==PhysicalDragState.Active) _componentPhysicalDrag.Cancel();
            _componentPhysicalDrag=null;
            if(_componentNativeDrag?.State==NativeDragState.Active) _componentNativeDrag.Cancel();
            _componentNativeDrag=null;
            if(_componentGlyphDrag?.State==GlyphDragState.Active) _componentGlyphDrag.Cancel();
            _componentGlyphDrag=null;
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
        }

        private void CommitComponentDrop(ComponentInstanceId owner,Placement proposed,PhysicalDragSession retainedDrag=null,NativeDragSession nativeDrag=null,GlyphDragSession glyphDrag=null)
        {
            // ONE JSON round-trip serves both the gesture guard and the drop
            // itself: nothing between this snapshot and the dispatch mutates
            // the document (same dispatcher turn, no modal in between), and
            // DropGestureGuard.Require only reads the project it is given.
            // The native path still re-reads AFTER its shunt-confirmation
            // modal — that second read is mandatory, not wasteful (VH-01).
            LabProject dropBaseline;
            try
            {
                dropBaseline=SnapshotBenchDocument();
                DropGestureGuard.Require(dropBaseline,owner,proposed,retainedDrag,nativeDrag,glyphDrag);
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Mouse-up refused before package dispatch: "+error.Message;
                return;
            }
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
                    var source=dropBaseline;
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
            if(ReferenceMarkerPlacement.IsMarker(component) || MeasurementOverlayMotion.Supports(component))
            {
                try
                {
                    var source=dropBaseline;
                    if(glyphDrag!=null && glyphDrag.Owner!=owner)
                        throw new ArgumentException("Glyph drag owner does not match mouse-up selection.");
                    var plan=glyphDrag!=null ? glyphDrag.Prepare(source,_activeBoardId)
                        :ReferenceMarkerPlacement.IsMarker(component)
                            ?ReferenceMarkerDrop.Prepare(source,owner,_activeBoardId,proposed).Authorize(source)
                            :MeasurementOverlayMotion.MoveTo(source,owner,proposed);
                    if(plan.ChangesDocument) AdoptPhysicalProjectAtomically(plan.After(),plan.Before());
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Glyph drop reviewed transactionally; named wiring and earlier Undo retained. No native package substitution.";
                }
                catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
                {
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Glyph drop refused; original document retained. "+error.Message;
                }
                return;
            }
            bool nativePublished=false;
            try
            {
                if(template==null) throw new ArgumentException("Unknown package is not a measurement overlay; no direct pose mutation is permitted.");
                var source=dropBaseline;
                if(nativeDrag!=null && nativeDrag.Owner!=owner)
                    throw new ArgumentException("Native drag owner does not match mouse-up selection.");
                var review=nativeDrag==null ? NativeDropDraft.Prepare(source,owner,proposed)
                    :nativeDrag.ReviewDrop(source);
                if(!NativePoseGeometry.Same(review.Proposed,proposed))
                    throw new ArgumentException("Mouse-up pose differs from the frozen gesture proposal; restart drag.");
                if(!review.Prepared)
                    throw new ArgumentException(review.Describe());
                var decision=NativeDropDecision.AcceptOrdinaryDrop;
                if(review.RequiresShuntConfirmation)
                {
                    bool approved=MessageBox.Show(this,review.Describe()
                        +"\n\nConfirm only this deliberate short-circuit experiment?",
                        "Breadboard short-circuit warning",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                        MessageBoxResult.No)==MessageBoxResult.Yes;
                    decision=approved?NativeDropDecision.ConfirmIntentionalShunt:NativeDropDecision.KeepOriginal;
                }
                // Re-read after modal interaction. The frozen candidate and its
                // consent cannot be applied to a changed workspace or new pose.
                var current=SnapshotBenchDocument();
                var plan=nativeDrag==null ? review.Authorize(current,decision)
                    :nativeDrag.CompleteDrop(review,current,decision);
                if(!plan.ChangesDocument)
                {
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Native drop cancelled or unchanged; original contacts and redo retained.";
                    return;
                }
                AdoptPhysicalProjectAtomically(plan.After(),plan.Before());
                nativePublished=true;
                if(!review.Board.IsEmpty)
                {
                    _activeBoardId=review.Board;
                    RefreshBreadboardChoices(_activeBoardId);
                    _scene.ShowInsertionFeedback(owner);
                }
                SelectionLine.Text=review.Detail;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text=(nativePublished
                    ?"Native drop document was published; subsequent visual feedback failed. "
                    :"Native drop refused; original document retained. ")+error.Message;
            }
        }
    }
}
