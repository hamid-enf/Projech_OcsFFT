using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Mechanical board ownership is separate from electrical seating.
    /// Legacy wired fixtures can follow a board without inventing copper shorts.</summary>
    public static class BreadboardAssembly
    {
        public static void InferLegacyMounts(CircuitGraph graph, PlacementMap placements,
            BreadboardWorkspace workspace, BreadboardSeatMap seats)
        {
            foreach (ComponentInstance component in graph.Components)
            {
                var owners = new HashSet<BoardId>();
                foreach (BreadboardSeat seat in seats.Seats)
                    if (seat.Pin.Owner == component.Id) owners.Add(seat.Location.BoardId);
                if (owners.Count == 1)
                {
                    foreach (BoardId board in owners) workspace.Mount(component.Id,board);
                    continue;
                }
                if (owners.Count > 1) continue;
                Placement position;
                if (!placements.TryGet(component.Id,out position)) continue;
                BreadboardInstance match = null;
                bool ambiguous = false;
                foreach (BreadboardInstance board in workspace.Boards)
                {
                    double x,y,z;
                    board.WorldToLocal(position.X,position.Y,position.Z,out x,out y,out z);
                    if (Math.Abs(x) <= board.Definition.WidthM/2
                        && Math.Abs(y) <= board.Definition.DepthM/2 && z >= 0 && z <= 0.03)
                    {
                        if (match != null) { ambiguous = true; break; }
                        match = board;
                    }
                }
                if (!ambiguous && match != null) workspace.Mount(component.Id,match.Id);
            }
        }

        public static Placement Transform(Placement part, BreadboardInstance oldFrame,
            BreadboardInstance newFrame)
        {
            double x,y,z,wx,wy,wz;
            oldFrame.WorldToLocal(part.X,part.Y,part.Z,out x,out y,out z);
            newFrame.LocalToWorld(x,y,z,out wx,out wy,out wz);
            return new Placement(wx,wy,wz,part.RotationRadians-oldFrame.Placement.RotationRadians
                +newFrame.Placement.RotationRadians);
        }

        /// <summary>Plans and validates the entire assembly before committing.
        /// No electrical net or contact is changed by a board transform.</summary>
        public static EditResult Move(CircuitGraph graph, IDictionary<ComponentInstanceId,Placement> placements,
            BreadboardWorkspace workspace, BreadboardSeatMap seats, WireRouteMap routes,
            BoardId boardId, Placement proposed,ValueMap values=null,ProjectPhysicalPartMap physicalParts=null)
        {
            BreadboardInstance board;
            if (!workspace.TryGet(boardId,out board)) return EditResult.Refused("Board is missing.","");
            foreach (BreadboardInstance other in workspace.Boards)
                if (other.Id != boardId && BreadboardGeometry.Overlaps(board.Definition,proposed,
                    other.Definition,other.Placement))
                    return EditResult.Refused("Board would overlap " + other.Name + ".","");
            var oldFrame = board.Clone();
            var newFrame = board.Clone(); newFrame.SetPlacement(proposed);
            var changed = new Dictionary<ComponentInstanceId,Placement>();
            var seatedBoards = new Dictionary<ComponentInstanceId,HashSet<BoardId>>();
            foreach (BreadboardSeat seat in seats.Seats)
            {
                HashSet<BoardId> boards;
                if (!seatedBoards.TryGetValue(seat.Pin.Owner,out boards))
                    seatedBoards.Add(seat.Pin.Owner,boards=new HashSet<BoardId>());
                boards.Add(seat.Location.BoardId);
            }
            foreach (KeyValuePair<ComponentInstanceId,Placement> entry in placements)
            {
                HashSet<BoardId> owners;
                seatedBoards.TryGetValue(entry.Key,out owners);
                BoardId mount;
                bool mounted=workspace.TryGetMount(entry.Key,out mount);
                bool involved=(mounted&&mount==boardId)||(owners!=null&&owners.Contains(boardId));
                if (!involved) continue;
                int ownerCount=owners==null?0:owners.Count;
                if (mounted&&(owners==null||!owners.Contains(mount))) ownerCount++;
                if (ownerCount > 1)
                    return EditResult.Refused("Component " + entry.Key + " spans multiple boards.",
                        "Disconnect its contacts before moving this board.");
                changed[entry.Key] = Transform(entry.Value,oldFrame,newFrame);
            }
            foreach (BreadboardSeat seat in seats.Seats)
                if (seat.Location.BoardId == boardId && !placements.ContainsKey(seat.Pin.Owner))
                    return EditResult.Refused("A seated component has no placement.","");
            var testWorkspace = workspace.Clone();
            BreadboardInstance testBoard; testWorkspace.TryGet(boardId,out testBoard);
            testBoard.SetPlacement(proposed);
            var testPlacements = new PlacementMap();
            foreach (KeyValuePair<ComponentInstanceId,Placement> entry in placements)
                testPlacements.Set(entry.Key,changed.ContainsKey(entry.Key) ? changed[entry.Key] : entry.Value);
            foreach (GraphProblem problem in seats.Validate(graph,testPlacements,testWorkspace,values,physicalParts))
                if (problem.Severity != "warning")
                    return EditResult.Refused("Board move would invalidate a seated terminal.",problem.Detail);
            // Explicit routes whose two endpoints belong to the moved assembly
            // carry their intermediate world-space anchors through the same frame.
            var updatedRoutes = new List<WireRoute>();
            foreach (WireRoute route in routes.Routes)
            {
                if (!changed.ContainsKey(route.StartPin.Owner) || !changed.ContainsKey(route.EndPin.Owner)) continue;
                var points = new List<WireRoutePoint>();
                foreach (WireRoutePoint point in route.ControlPoints)
                {
                    Placement moved = Transform(new Placement(point.X,point.Y,point.Z,0),oldFrame,newFrame);
                    points.Add(new WireRoutePoint(moved.X,moved.Y,moved.Z));
                }
                updatedRoutes.Add(route.WithControlPoints(points));
            }
            board.SetPlacement(proposed);
            foreach (KeyValuePair<ComponentInstanceId,Placement> entry in changed) placements[entry.Key]=entry.Value;
            foreach (WireRoute route in updatedRoutes) routes.Set(route);
            return EditResult.Done("Moved " + board.Name + " with " + changed.Count
                + " mounted component(s); electrical connectivity is unchanged.");
        }
    }
}
