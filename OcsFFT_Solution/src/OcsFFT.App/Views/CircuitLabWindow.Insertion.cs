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
        private Placement _componentDragOriginal, _componentDragProposed;
        private Point3D _componentDragAnchor;
        private bool _componentDragAnchorValid;

        private void BeginComponentDrag(ComponentInstanceId owner)
        {
            Placement original;
            if (!_placements.TryGetValue(owner,out original)) return;
            _componentDragOwner=owner;
            _componentDragOriginal=original;
            _componentDragProposed=original;
            _componentDragAnchorValid=_scene.TryProjectToWorkbenchPlane(Mouse.GetPosition(LabViewport),
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),0,out _componentDragAnchor);
        }

        private void PreviewComponentDragAt(Point pointer)
        {
            if (_componentDragOwner.IsEmpty || !_componentDragAnchorValid) return;
            Point3D current;
            if (!_scene.TryProjectToWorkbenchPlane(pointer,
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),0,out current)) return;
            _componentDragProposed=new Placement(_componentDragOriginal.X+current.X-_componentDragAnchor.X,
                _componentDragOriginal.Y+current.Y-_componentDragAnchor.Y,
                _componentDragOriginal.Z+0.003,_componentDragOriginal.RotationRadians);
            var previewPlacements=new Dictionary<ComponentInstanceId,Placement>(_placements);
            if(_physicalParts.TryGet(_componentDragOwner,out var retained))
            {
                previewPlacements[_componentDragOwner]=_componentDragProposed;
                var detachedPreview=_breadboardSeats.Clone();
                detachedPreview.RemoveComponent(_componentDragOwner);
                _scene.Rebuild(_graph,previewPlacements,detachedPreview,_breadboards,_wireRoutes);
                SelectionLine.Text=retained.Carrier==null
                    ?"Move retained package · release over board for exact lead fit or a separate DIP carrier; Esc cancels"
                    :"Move package and DIP carrier together · release over board to reseat all named headers; Esc cancels";
                return;
            }
            BreadboardInsertionPlan target;
            EditResult preview=BreadboardInsertion.Plan(_graph,_placements,_breadboards,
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
            _scene.Rebuild(_graph,previewPlacements,previewSeats,_breadboards,_wireRoutes);
            if (target!=null) _scene.ShowInsertionTargets(target.Contacts,preview.Ok,target.ShuntsComponent);
            SelectionLine.Text=preview.Ok
                ? "Release to seat on "+target.Board+(target.ShuntsComponent ? " · short-circuit confirmation required" : " · all lead holes available")
                : "Cannot insert here: "+preview.Detail+" · Esc restores the original";
        }

        private void FinishComponentDrag()
        {
            if (_componentDragOwner.IsEmpty) return;
            Placement proposed=_componentDragProposed;
            _componentDragOwner=default(ComponentInstanceId);
            _componentDragAnchorValid=false;
            CommitComponentDrop(proposed);
        }

        private void CancelComponentDrag()
        {
            if (_componentDragOwner.IsEmpty) return;
            _componentDragOwner=default(ComponentInstanceId);
            _componentDragAnchorValid=false;
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
        }

        private void CommitComponentDrop(Placement proposed)
        {
            if(_physicalParts.TryGet(_lastPicked,out _))
            {
                try
                {
                    proposed.Z=_componentDragOriginal.Z;
                    var result=PhysicalCarrierPlacement.Drop(SnapshotBenchDocument(),_lastPicked,proposed,_activeBoardId);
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
            ComponentInstance component=_graph.Component(_lastPicked);
            PartTemplate template=component==null ? null : PartLibrary.Resolve(component,_values);
            if (template==null)
            {
                // The internal measurement marker is not a through-hole part.
                _placements[_lastPicked]=proposed;
                _breadboards.Unmount(_lastPicked);
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Moved measurement marker; no physical insertion was claimed.";
                return;
            }
            BreadboardInsertionPlan plan;
            EditResult planned=BreadboardInsertion.Plan(_graph,_placements,_breadboards,
                _breadboardSeats,_lastPicked,proposed,out plan,_dcSupply,_generator,_scope,_values);
            if (!planned.Ok)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Drop refused; original placement and contacts retained. "+planned;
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
            EditResult inserted=BreadboardInsertion.Insert(_graph,_placements,_breadboards,
                _breadboardSeats,_lastPicked,proposed,allowShunt,out plan,_dcSupply,_generator,_scope,_values);
            if (!inserted.Ok)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text=inserted.ToString();
                return;
            }
            _activeBoardId=plan.Board;
            RefreshBreadboardChoices(plan.Board);
            RefreshAfterConnectivityEdit();
            _scene.ShowInsertionFeedback(_lastPicked);
            SelectionLine.Text=inserted.Detail;
        }
    }
}
