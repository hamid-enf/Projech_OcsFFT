using System;
using System.Windows;
using System.Windows.Input;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private bool _referencePlacementArmed;
        private void OnPlaceVoltageReference(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            CancelScopeAttachment(); CancelSupplyAttachment(); CancelGeneratorAttachment();
            if(_wireToolMode) OnToggleWireTool(sender,e);
            _referencePlacementArmed=true;
            StatusLine.Text="0 V reference: click a free hole on the desired return strip. This is a voltage datum, not a protective-earth bond. Esc cancels.";
        }
        private void PlaceVoltageReference(Point point)
        {
            var hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),true);
            BreadboardInstance board;
            if(!hit.BoardHit||!_breadboards.TryGet(hit.Board,out board)) { StatusLine.Text="Click a breadboard hole for the reference."; return; }
            System.Windows.Media.Media3D.Point3D world;
            if(!_scene.TryProjectToWorkbenchPlane(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),board.Placement.Z,out world)) return;
            double x,y,z; board.WorldToLocal(world.X,world.Y,world.Z,out x,out y,out z);
            BreadboardContactLocation hole; double hx,hy,distance;
            if(!board.Definition.TryFindNearestHole(x,y,board.Id,board.Definition.PitchM*.4,out hole,out hx,out hy,out distance)) return;
            if(_breadboardSeats.IsOccupied(hole)||_breadboards.IsJumperHoleOccupied(hole)||_dcSupply.IsOccupied(hole)||_generator.IsOccupied(hole)||_scope.IsOccupied(hole))
            { StatusLine.Text="Use a free hole on the same return strip."; return; }
            string reference=_editor.NextReference("REF");
            var owner=new ComponentInstanceId(reference.ToLowerInvariant());
            try
            {
                RequirePhysicalPublicationIdle();
                var original=SnapshotBenchDocument();
                var plan=Enf.OcsFFT.Core.Lab.Editing.WorkbenchTopologyCommands.PlaceReference(
                    original,owner,reference,hole);
                AdoptPhysicalProjectAtomically(plan.After(),original);
                _referencePlacementArmed=false;
                _lastPicked=owner;
                ShowValue(owner);
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                StatusLine.Text="Reference placement refused; document retained. "+error.Message;
                return;
            }
            StatusLine.Text="Local voltage datum placed, without bonding isolated domains. Two distinct explicit datums in one connected domain are refused at solve time. RET remains a wire, not protective earth.";
        }
    }
}
