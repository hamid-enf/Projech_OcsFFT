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
            var net=new NetId("reference."+owner.Value);
            if(_graph.Component(owner)!=null||_graph.Net(net)!=null) { StatusLine.Text="Reference identity is already in use."; return; }
            _graph.AddComponent(owner,new ComponentDefinitionId("reference.voltage"),reference);
            _graph.SetPins(owner,new[]{new PinDefinition("ref",PinElectricalType.Passive,1)});
            _graph.AddNet(net,_graph.Ground==null); _graph.Connect(PinId.Of(owner,"ref"),net);
            board.LocalToWorld(hx,hy,.004,out x,out y,out z);
            _placements[owner]=new Placement(x,y,z,board.Placement.RotationRadians);
            _breadboardSeats.Seat(PinId.Of(owner,"ref"),hole);
            _referencePlacementArmed=false;
            RebuildElements();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            RefreshNetChoices();
            StatusLine.Text="Local voltage datum placed, without bonding isolated domains. Two distinct explicit datums in one connected domain are refused at solve time. RET remains a wire, not protective earth.";
        }
    }
}
