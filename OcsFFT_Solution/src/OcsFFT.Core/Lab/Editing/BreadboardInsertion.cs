using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class BreadboardInsertionPlan
    {
        public ComponentInstanceId Component;
        public BoardId Board;
        public Placement Placement;
        public BreadboardContactLocation First, Second;
        public bool ShuntsComponent;
        public BreadboardContactLocation[] LeadContacts;
        public IReadOnlyList<BreadboardContactLocation> Contacts => LeadContacts??new[]{First,Second};
    }

    /// <summary>Footprint-aware, board-aware two-terminal insertion. Planning
    /// does not mutate any document state. Commit seats both leads or neither.</summary>
    public static partial class BreadboardInsertion
    {
        public static EditResult Plan(CircuitGraph graph,
            IDictionary<ComponentInstanceId,Placement> placements, BreadboardWorkspace workspace,
            BreadboardSeatMap seats, ComponentInstanceId owner, Placement proposed,
            out BreadboardInsertionPlan plan, DcPowerSupply supply = null, SignalGenerator generator = null, BenchOscilloscope scope = null,ValueMap values=null)
        {
            plan = null;
            ComponentInstance component = graph.Component(owner);
            PartTemplate template = component == null ? null : PartLibrary.Resolve(component,values);
            if(template!=null&&(component.Pins.Count==4&&RgbLedModel.IsDefinition(component.Definition.Value)||MagneticAssemblyModel.IsDefinition(component.Definition.Value)||component.Pins.Count==3&&PotentiometerModel.Supports(component.Definition.Value)))
                return PlanInline(graph,placements,workspace,seats,owner,proposed,out plan,supply,generator,scope,values);
            if (template == null || template.Footprint == null || component.Pins.Count != 2)
                return EditResult.Refused("This component has no supported two-lead footprint.","");
            foreach (PinDefinition pin in component.Pins)
            {
                NetId net=graph.NetOf(PinId.Of(owner,pin.Name));
                if (!net.IsEmpty && net.Value.StartsWith("bb.",StringComparison.Ordinal))
                    return EditResult.Refused("This part still uses a legacy ideal breadboard net.",
                        "Disconnect its legacy bb.* assignments before adding physical contacts.");
            }
            PartFootprint footprint = template.Footprint;
            double best = double.PositiveInfinity;
            foreach (BreadboardInstance board in workspace.Boards)
            {
                double x,y,z;
                board.WorldToLocal(proposed.X,proposed.Y,proposed.Z,out x,out y,out z);
                if (Math.Abs(x) > board.Definition.WidthM/2 + board.Definition.PitchM
                    || Math.Abs(y) > board.Definition.DepthM/2 + board.Definition.PitchM) continue;
                double rotation = Math.Round((proposed.RotationRadians-board.Placement.RotationRadians)
                    /(Math.PI/2),MidpointRounding.AwayFromZero)*(Math.PI/2);
                Placement local;
                if (!BreadboardLayout.TrySnapPlacement(new Placement(x,y,z,rotation),footprint,
                    board.Definition,out local)) continue;
                double distance = Math.Sqrt((local.X-x)*(local.X-x)+(local.Y-y)*(local.Y-y));
                if (distance > board.Definition.PitchM*1.25 || distance >= best) continue;
                double halfX = Math.Abs(Math.Cos(rotation))*Math.Max(footprint.BodyLengthM,footprint.PinPitchM)/2
                    + Math.Abs(Math.Sin(rotation))*footprint.BodyWidthM/2;
                double halfY = Math.Abs(Math.Sin(rotation))*Math.Max(footprint.BodyLengthM,footprint.PinPitchM)/2
                    + Math.Abs(Math.Cos(rotation))*footprint.BodyWidthM/2;
                if (Math.Abs(local.X)+halfX > board.Definition.WidthM/2
                    || Math.Abs(local.Y)+halfY > board.Definition.DepthM/2) continue;
                double height = (footprint.AxialLeads)
                    ? Math.Max(0.002,footprint.BodyHeightM/2+0.0007)
                    : footprint.BodyHeightM/2+0.0012;
                double wx,wy,wz;
                board.LocalToWorld(local.X,local.Y,height,out wx,out wy,out wz);
                var world = new Placement(wx,wy,wz,rotation+board.Placement.RotationRadians);
                BreadboardContactLocation first,second;
                if (!Contact(board,world,footprint,-0.5,out first)
                    || !Contact(board,world,footprint,0.5,out second)) continue;
                plan = new BreadboardInsertionPlan { Component=owner,Board=board.Id,Placement=world,
                    First=first,Second=second,
                    ShuntsComponent=board.ElectricalProfile.EffectiveStripId(first)
                        ==board.ElectricalProfile.EffectiveStripId(second) };
                best = distance;
            }
            if (plan == null) return EditResult.Refused("No compatible pair of holes near this drop.",
                "Drop closer to a board. Package pitch must match its physical holes.");
            if(scope!=null&&(scope.IsOccupied(plan.First)||scope.IsOccupied(plan.Second)))
                return EditResult.Refused("A destination hole is occupied by a scope probe.","Choose free holes.");
            if(generator!=null&&(generator.IsOccupied(plan.First)||generator.IsOccupied(plan.Second)))
                return EditResult.Refused("A destination hole is occupied by a generator tip.","Choose free holes.");
            if (supply != null && (supply.IsOccupied(plan.First)||supply.IsOccupied(plan.Second)))
                return EditResult.Refused("A destination hole is occupied by a supply tip.","Choose two free holes.");
            foreach (BreadboardSeat seat in seats.Seats)
                if (seat.Pin.Owner != owner && (seat.Location.Equals(plan.First)||seat.Location.Equals(plan.Second)))
                    return EditResult.Refused("A destination hole is occupied by another component.","Choose two free holes.");
            if (workspace.IsJumperHoleOccupied(plan.First)||workspace.IsJumperHoleOccupied(plan.Second))
                return EditResult.Refused("A destination hole is occupied by a jumper.","Choose two free holes.");
            foreach (KeyValuePair<ComponentInstanceId,Placement> other in placements)
            {
                if (other.Key == owner) continue;
                ComponentInstance otherComponent = graph.Component(other.Key);
                PartTemplate otherTemplate = otherComponent == null ? null : PartLibrary.Resolve(otherComponent,values);
                if (otherTemplate != null && EnvelopesOverlap(plan.Placement,footprint,
                    other.Value,otherTemplate.Footprint))
                    return EditResult.Refused("The package overlaps " + otherComponent.Reference + ".",
                        "Choose a free package-sized space.");
            }
            return EditResult.Done("Both leads fit exact physical hole centres.");
        }

        public static bool ContactsAvailable(BreadboardInstance board,PartFootprint footprint,
            Placement proposed,BreadboardSeatMap seats,BreadboardWorkspace workspace,
            ComponentInstanceId ignoredOwner, DcPowerSupply supply = null, SignalGenerator generator = null, BenchOscilloscope scope = null,ValueMap values=null)
        {
            BreadboardContactLocation first,second;
            if (!Contact(board,proposed,footprint,-0.5,out first)
                || !Contact(board,proposed,footprint,0.5,out second)) return false;
            if (board.ElectricalProfile.EffectiveStripId(first)==board.ElectricalProfile.EffectiveStripId(second))
                return false;
            foreach (BreadboardSeat seat in seats.Seats)
                if (seat.Pin.Owner!=ignoredOwner && (seat.Location.Equals(first)||seat.Location.Equals(second))) return false;
            if(scope!=null&&(scope.IsOccupied(first)||scope.IsOccupied(second))) return false;
            if(generator!=null&&(generator.IsOccupied(first)||generator.IsOccupied(second))) return false;
            if(supply!=null&&(supply.IsOccupied(first)||supply.IsOccupied(second))) return false;
            return !workspace.IsJumperHoleOccupied(first)&&!workspace.IsJumperHoleOccupied(second);
        }

        private static bool Contact(BreadboardInstance board, Placement pose, PartFootprint footprint,
            double fraction,out BreadboardContactLocation contact)
        {
            return board.TryGetContactLocationFromWorld(
                pose.X+fraction*footprint.PinPitchM*Math.Cos(pose.RotationRadians),
                pose.Y+fraction*footprint.PinPitchM*Math.Sin(pose.RotationRadians),out contact);
        }

        /// <summary>One physical XY clearance rule for placement, drag and rotation.
        /// Body height is vertical and must never inflate the footprint width.</summary>
        public static bool PlacementOccupied(BreadboardInstance board,Placement pose,PartFootprint footprint,
            CircuitGraph graph,IDictionary<ComponentInstanceId,Placement> placements,ComponentInstanceId ignored,ValueMap values=null)
        {
            if(board==null||footprint==null||graph==null||placements==null) throw new ArgumentNullException();
            double x,y,z; board.WorldToLocal(pose.X,pose.Y,pose.Z,out x,out y,out z);
            double angle=pose.RotationRadians-board.Placement.RotationRadians,c=Math.Abs(Math.Cos(angle)),sn=Math.Abs(Math.Sin(angle));
            double length=Math.Max(footprint.BodyLengthM,footprint.PinPitchM);
            if(Math.Abs(x)+(length*c+footprint.BodyWidthM*sn)/2>board.Definition.WidthM/2
                ||Math.Abs(y)+(length*sn+footprint.BodyWidthM*c)/2>board.Definition.DepthM/2) return true;
            foreach(var pair in placements)
            {
                if(pair.Key==ignored) continue;
                var component=graph.Component(pair.Key); var template=component==null?null:PartLibrary.Resolve(component,values);
                if(template!=null&&EnvelopesOverlap(pose,footprint,pair.Value,template.Footprint)) return true;
            }
            return false;
        }
        /// <summary>Search complete insertion plans, never a view-only envelope
        /// guess that may select a candidate which insertion immediately rejects.</summary>
        public static bool FindFreePlacement(CircuitGraph graph,IDictionary<ComponentInstanceId,Placement> placements,
            BreadboardWorkspace workspace,BreadboardSeatMap seats,ComponentInstanceId owner,BoardId boardId,
            out BreadboardInsertionPlan plan,DcPowerSupply supply=null,SignalGenerator generator=null,BenchOscilloscope scope=null,ValueMap values=null,
            Func<Placement,bool> acceptPose=null)
        {
            plan=null; BreadboardInstance board;
            var component=graph.Component(owner); var template=component==null?null:PartLibrary.Resolve(component,values);
            if(template==null||!workspace.TryGet(boardId,out board)) return false;
            foreach(var hole in board.Definition.EnumerateHolePoints(0))
                for(int quarter=0;quarter<2;quarter++)
                {
                    double angle=quarter*Math.PI/2,half=template.Footprint.PinPitchM/2;
                    double x,y,z; board.LocalToWorld(hole.X+half*Math.Cos(angle),hole.Y+half*Math.Sin(angle),0,out x,out y,out z);
                    var pose=new Placement(x,y,z,angle+board.Placement.RotationRadians);
                    if(PlacementOccupied(board,pose,template.Footprint,graph,placements,owner,values)
                        ||(component.Pins.Count==2&&!ContactsAvailable(board,template.Footprint,pose,seats,workspace,owner,supply,generator,scope))) continue;
                    BreadboardInsertionPlan candidate;
                    var result=Plan(graph,placements,workspace,seats,owner,pose,out candidate,supply,generator,scope,values);
                    if(result.Ok&&candidate.Board==boardId&&!candidate.ShuntsComponent
                        &&(acceptPose==null||acceptPose(candidate.Placement))) { plan=candidate; return true; }
                }
            return false;
        }

        private static bool EnvelopesOverlap(Placement a,PartFootprint fa,Placement b,PartFootprint fb)
        {
            double[] axes={a.RotationRadians,a.RotationRadians+Math.PI/2,
                b.RotationRadians,b.RotationRadians+Math.PI/2};
            foreach(double axis in axes)
            {
                double distance=Math.Abs((a.X-b.X)*Math.Cos(axis)+(a.Y-b.Y)*Math.Sin(axis));
                double da=a.RotationRadians-axis, db=b.RotationRadians-axis;
                double ra=Math.Abs(Math.Cos(da))*Math.Max(fa.BodyLengthM,fa.PinPitchM)/2
                    +Math.Abs(Math.Sin(da))*fa.BodyWidthM/2;
                double rb=Math.Abs(Math.Cos(db))*Math.Max(fb.BodyLengthM,fb.PinPitchM)/2
                    +Math.Abs(Math.Sin(db))*fb.BodyWidthM/2;
                if(distance >= ra+rb+0.0003) return false;
            }
            return true;
        }

        public static EditResult Insert(CircuitGraph graph,
            IDictionary<ComponentInstanceId,Placement> placements,BreadboardWorkspace workspace,
            BreadboardSeatMap seats,ComponentInstanceId owner,Placement proposed,bool allowShunt,
            out BreadboardInsertionPlan plan, DcPowerSupply supply = null, SignalGenerator generator = null, BenchOscilloscope scope = null,ValueMap values=null)
        {
            EditResult result=Plan(graph,placements,workspace,seats,owner,proposed,out plan,supply,generator,scope,values);
            if(!result.Ok) return result;
            if(plan.ShuntsComponent && !allowShunt)
                return EditResult.Refused("Both leads would share continuous copper and shunt the component.",
                    "Explicitly confirm this short-circuit experiment or choose different strips.");
            ComponentInstance component=graph.Component(owner);
            var pins=new PinId[component.Pins.Count];
            var oldNets=new NetId[pins.Length];
            for(int i=0;i<pins.Length;i++) { pins[i]=PinId.Of(owner,component.Pins[i].Name); oldNets[i]=graph.NetOf(pins[i]); }
            if(plan.Contacts.Count!=pins.Length) return EditResult.Refused("Insertion plan has the wrong lead count.","Replan the complete package.");
            var oldSeats=new BreadboardContactLocation?[pins.Length];
            for(int i=0;i<pins.Length;i++)
            { BreadboardContactLocation location; if(seats.TryGet(pins[i],out location)) oldSeats[i]=location; }
            var created=new List<NetId>();
            Placement oldPlacement;
            bool hadPlacement=placements.TryGetValue(owner,out oldPlacement);
            BoardId oldMount; bool hadMount=workspace.TryGetMount(owner,out oldMount);
            try
            {
                for(int i=0;i<pins.Length;i++)
                    if(oldNets[i].IsEmpty)
                    {
                        int suffix=1; NetId node;
                        do { node=new NetId("terminal."+pins[i].Value+"."+suffix++); }
                        while(graph.Net(node)!=null);
                        graph.AddNet(node,false); created.Add(node); graph.Connect(pins[i],node);
                    }
                for(int i=0;i<pins.Length;i++) seats.Seat(pins[i],plan.Contacts[i]);
                placements[owner]=plan.Placement; workspace.Mount(owner,plan.Board);
            }
            catch
            {
                for(int i=0;i<pins.Length;i++)
                {
                    graph.Disconnect(pins[i]); if(!oldNets[i].IsEmpty) graph.Connect(pins[i],oldNets[i]);
                    seats.Unseat(pins[i]); if(oldSeats[i].HasValue) seats.Seat(pins[i],oldSeats[i].Value);
                }
                foreach(NetId node in created) graph.RemoveEmptyNet(node);
                if(hadPlacement) placements[owner]=oldPlacement; else placements.Remove(owner);
                if(hadMount) workspace.Mount(owner,oldMount); else workspace.Unmount(owner);
                throw;
            }
            return EditResult.Done("Seated all "+pins.Length+" leads in "+plan.Board+". Contacts are part of the electrical model.");
        }
    }
}
