using System;
using System.Windows;
using System.Windows.Input;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _selectedBenchInstrument;
        private string _movingInstrument;
        private BenchInstrumentDragSession _instrumentDrag;
        private string _instrumentPreviewBytes;

        private bool BeginInstrumentMove(string id,Point pointer)
        {
            if(id!="$supply"&&id!="$generator"&&id!="$scope") return false;
            if(_movingInstrument!=null) FinishInstrumentMove(true);
            CancelBoardDrag();
            if(!_componentDragOwner.IsEmpty) CancelComponentDrag();
            StopWorkbenchNavigation();
            try
            {
                RequirePhysicalPublicationIdle();
                if(!_scene.TryCaptureWorkbenchProjection(
                    new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),out var frame)) return false;
                _instrumentDrag=new BenchInstrumentDragSession(SnapshotBenchDocument(),id,frame,pointer.X,pointer.Y);
                _selectedBenchInstrument=id;
                _movingInstrument=id;
                _instrumentPreviewBytes=_scene.InstrumentLayout.ToJson();
                LabViewport.Focus();
                LabViewport.CaptureMouse();
                SelectionLine.Text="Drag body to move; click to edit; Space rotates. Esc cancels. Body movement supports Undo; probe contacts stay fixed.";
                return true;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _instrumentDrag=null;
                _movingInstrument=null;
                _instrumentPreviewBytes=null;
                SelectionLine.Text="Cannot begin instrument drag: "+error.Message;
                return false;
            }
        }

        private void MoveInstrument(Point pointer)
        {
            if(_instrumentDrag==null) return;
            try
            {
                _scene.TryCaptureWorkbenchProjection(
                    new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),out var frame);
                if(_instrumentDrag.Propose(frame,pointer.X,pointer.Y))
                {
                    _scene.InstrumentLayout=_instrumentDrag.PreviewLayout();
                    _instrumentPreviewBytes=_scene.InstrumentLayout.ToJson();
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Instrument preview only — release to publish one Undo step; electrical contacts unchanged.";
                }
                else if(_instrumentDrag.Failure!=null)
                    SelectionLine.Text=_instrumentDrag.Failure+" Release here cancels; Esc restores the original layout.";
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                FinishInstrumentMove(true);
                SelectionLine.Text="Instrument preview refused: "+error.Message;
            }
        }

        private bool RotateBenchInstrument(double delta)
        {
            string id=_movingInstrument??_selectedBenchInstrument;
            if(id==null) return false;
            if(_movingInstrument!=null)
            {
                SelectionLine.Text="Finish or cancel instrument dragging before rotation.";
                return true;
            }
            try
            {
                var source=SnapshotBenchDocument();
                var plan=BenchInstrumentMotion.Rotate(source,id,delta);
                if(plan.ChangesDocument) AdoptPhysicalProjectAtomically(plan.After(),source,plan.Label);
                SelectionLine.Text="Instrument rotation published; Undo restores the old body pose. Attached probes unchanged.";
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                SelectionLine.Text="Instrument rotation refused: "+error.Message;
            }
            return true;
        }

        private void RestoreInstrumentPreview(BenchInstrumentDragSession drag)
        {
            // Only remove the temporary layout we installed. An unrelated
            // control may already have replaced it with a newer document.
            if(_scene.InstrumentLayout.ToJson()==_instrumentPreviewBytes)
                _scene.InstrumentLayout=drag.OriginalLayout();
        }

        private void FinishInstrumentMove(bool cancel)
        {
            string id=_movingInstrument;
            var drag=_instrumentDrag;
            if(id==null||drag==null) return;
            if(!cancel) MoveInstrument(Mouse.GetPosition(LabViewport));
            // A failed final projection may have cancelled through the helper.
            if(_movingInstrument==null) return;
            bool click=!cancel&&!drag.HasMotion&&drag.Failure==null;
            _movingInstrument=null;
            _instrumentDrag=null;
            try
            {
                RestoreInstrumentPreview(drag);
                var authoritative=SnapshotBenchDocument();
                if(cancel||click||!drag.CanPrepare)
                {
                    if(drag.State==BenchInstrumentDragState.Active) drag.Cancel();
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    if(!click) SelectionLine.Text="Instrument move cancelled; no document edit or Undo entry published.";
                }
                else
                {
                    var plan=drag.Prepare(authoritative);
                    if(plan.ChangesDocument) AdoptPhysicalProjectAtomically(plan.After(),authoritative,plan.Label);
                    else _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    SelectionLine.Text="Instrument layout published; Undo available. Probe contacts and circuit values unchanged.";
                }
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Instrument move refused; no stale preview published. "+error.Message;
                click=false;
            }
            finally
            {
                _instrumentPreviewBytes=null;
                if(LabViewport.IsMouseCaptured) LabViewport.ReleaseMouseCapture();
            }
            if(click)
            {
                if(id=="$scope") SelectScopeHit(id);
                else if(id=="$generator") SelectGeneratorHit(id);
                else SelectSupplyHit(id);
            }
        }
    }
}
