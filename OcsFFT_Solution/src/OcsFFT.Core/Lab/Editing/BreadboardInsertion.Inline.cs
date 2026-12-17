using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static partial class BreadboardInsertion
    {
        private static EditResult PlanInline(CircuitGraph graph,IDictionary<ComponentInstanceId,Placement> placements,
            BreadboardWorkspace workspace,BreadboardSeatMap seats,ComponentInstanceId owner,Placement proposed,
            out BreadboardInsertionPlan plan,DcPowerSupply supply,SignalGenerator generator,BenchOscilloscope scope,ValueMap values)
        {
            plan=null;
            var component=graph.Component(owner);
            var template=PartLibrary.Resolve(component,values);
            if(!(component.Pins.Count==4&&RgbLedModel.IsDefinition(component.Definition.Value))&&!MagneticAssemblyModel.IsDefinition(component.Definition.Value)&&!(component.Pins.Count==3&&PotentiometerModel.Supports(component.Definition.Value)))
                return EditResult.Refused("Unsupported inline multi-terminal package.","Choose an implemented electrical topology.");
            foreach(var pin in component.Pins)
            {
                var net=graph.NetOf(PinId.Of(owner,pin.Name));
                if(!net.IsEmpty&&net.Value.StartsWith("bb.",StringComparison.Ordinal))
                    return EditResult.Refused("Legacy bb.* net cannot become a physical inline seat.","Disconnect legacy assignments first.");
            }
            double best=double.PositiveInfinity;
            string rejection="No complete inline multi-lead match near this drop.";
            foreach(var board in workspace.Boards)
            {
                board.WorldToLocal(proposed.X,proposed.Y,proposed.Z,out double x,out double y,out double z);
                if(Math.Abs(x)>board.Definition.WidthM/2+board.Definition.PitchM||Math.Abs(y)>board.Definition.DepthM/2+board.Definition.PitchM) continue;
                double rotation=Math.Round((proposed.RotationRadians-board.Placement.RotationRadians)/(Math.PI/2),MidpointRounding.AwayFromZero)*(Math.PI/2);
                if(!BreadboardLayout.TrySnapPlacement(new Placement(x,y,z,rotation),template.Footprint,board.Definition,out var local)) continue;
                double distance=Math.Sqrt((local.X-x)*(local.X-x)+(local.Y-y)*(local.Y-y));
                if(distance>board.Definition.PitchM*1.25||distance>=best) continue;
                double height=NativeSeatGeometry.BodyHeight(template.Footprint,component.Pins.Count);
                board.LocalToWorld(local.X,local.Y,height,out double wx,out double wy,out double wz);
                var pose=new Placement(wx,wy,wz,rotation+board.Placement.RotationRadians);
                if(PlacementOccupied(board,pose,template.Footprint,graph,placements,owner,values))
                { rejection="Complete inline package envelope overlaps or lies outside its board."; continue; }
                var contacts=new BreadboardContactLocation[component.Pins.Count];
                var locations=new HashSet<BreadboardContactLocation>();
                var strips=new HashSet<NetId>();
                bool valid=true,shunts=false;
                for(int i=0;i<contacts.Length;i++)
                {
                    double fraction=(double)i/(contacts.Length-1)-.5;
                    if(!Contact(board,pose,template.Footprint,fraction,out contacts[i])||!locations.Add(contacts[i]))
                    { valid=false; rejection="Every inline pin must match a distinct real hole centre."; break; }
                    if(!strips.Add(board.ElectricalProfile.EffectiveStripId(contacts[i]))) shunts=true;
                    if(HoleOccupied(contacts[i],owner,seats,workspace,supply,generator,scope))
                    { valid=false; rejection="An inline destination is occupied, including an interior lead."; break; }
                }
                if(!valid) continue;
                plan=new BreadboardInsertionPlan {Component=owner,Board=board.Id,Placement=pose,
                    First=contacts[0],Second=contacts[contacts.Length-1],LeadContacts=contacts,ShuntsComponent=shunts};
                best=distance;
            }
            return plan==null?EditResult.Refused(rejection,"All inline pins must fit, with independent color/common strips and a clear body envelope."):
                EditResult.Done("All physical inline leads fit; no two-pin substitution.");
        }
        private static bool HoleOccupied(BreadboardContactLocation contact,ComponentInstanceId owner,BreadboardSeatMap seats,
            BreadboardWorkspace workspace,DcPowerSupply supply,SignalGenerator generator,BenchOscilloscope scope)
        {
            if(workspace.IsJumperHoleOccupied(contact)||supply?.IsOccupied(contact)==true||generator?.IsOccupied(contact)==true||scope?.IsOccupied(contact)==true) return true;
            foreach(var seat in seats.Seats) if(seat.Pin.Owner!=owner&&seat.Location.Equals(contact)) return true;
            return false;
        }
    }
}
