using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Transactional rigid edits. A refused edit never returns a detached partial document.</summary>
    public static class PhysicalRetainedMotion
    {
        public static Placement Pose(LabProject project,ComponentInstanceId owner)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            project.PhysicalParts.Require(owner).Validate(project.Graph.Component(owner));
            if(!project.Placements.TryGet(owner,out var pose))
                throw new ArgumentException("Retained part lacks an authoritative world pose.");
            return PhysicalMountGeometry.RequirePose(pose);
        }
        public static BoardId SeatedBoard(LabProject project,ComponentInstanceId owner)
        {
            Pose(project,owner);
            var seats=project.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==owner).ToArray();
            if(seats.Length==0) return default(BoardId);
            var part=project.PhysicalParts.Require(owner);
            if(seats.Length!=part.Pins.Count||part.Pins.Any(pin=>!seats.Any(s=>s.Pin==PinId.Of(owner,pin))))
                throw new ArgumentException("Rigid seated movement requires a complete actual terminal seating inventory.");
            var boards=seats.Select(s=>s.Location.BoardId).Distinct().ToArray();
            if(boards.Length!=1)
                throw new ArgumentException("Rigid movement cannot bridge independently placed boards.");
            foreach(var seat in seats)
            {
                string failure=ProjectPhysicalSeating.Failure(project.Graph,project.Placements,
                    project.Breadboards,project.PhysicalParts,seat);
                if(failure!=null)
                    throw new ArgumentException("Repair invalid saved seating before moving: "+failure);
            }
            return boards[0];
        }
        public static LabProject PlaceFree(LabProject source,ComponentInstanceId owner,Placement proposed)
        {
            Pose(source,owner);
            if(source.BreadboardSeats.ContainsOwner(owner))
                throw new ArgumentException("Explicit detachment is required for a free-space movement.");
            PhysicalRetainedClearance.RequireClear(source,owner,proposed);
            var next=ProjectPhysicalEdits.Move(source,owner,proposed);
            next.Breadboards.Unmount(owner);
            return ProjectPhysicalEdits.Copy(next);
        }
        public static LabProject ReseatAt(LabProject source,ComponentInstanceId owner,BoardId board,Placement proposed)
        {
            Pose(source,owner);
            var targets=PhysicalMountGeometry.ExactTargets(source,owner,board,proposed);
            double insertion=PhysicalMountGeometry.Insertion(source,owner,board,proposed);
            PhysicalRetainedClearance.RequireClear(source,owner,proposed);
            var detached=source.BreadboardSeats.ContainsOwner(owner)
                ?ProjectPhysicalSeating.Detach(source,owner):ProjectPhysicalEdits.Copy(source);
            var seated=ProjectPhysicalSeating.Seat(detached,owner,targets,insertion);
            var actual=Pose(seated,owner);
            if(PhysicalMountGeometry.PlanarDistance(actual,proposed)>ProjectPhysicalSeating.PositionTolerance||
                Math.Abs(actual.Z-proposed.Z)>ProjectPhysicalSeating.PositionTolerance||
                Math.Abs(PhysicalMountGeometry.AngleDifference(actual.RotationRadians,proposed.RotationRadians))>1e-6)
                throw new ArgumentException("Exact movement cannot substitute another nearby orientation or body centre.");
            return seated;
        }
        public static LabProject Translate(LabProject source,ComponentInstanceId owner,double dx,double dy,double dz=0)
        {
            var current=Pose(source,owner);
            if(!double.IsFinite(dx)||!double.IsFinite(dy)||!double.IsFinite(dz))
                throw new ArgumentException("Finite explicit rigid displacement required.");
            var proposed=new Placement(current.X+dx,current.Y+dy,current.Z+dz,current.RotationRadians);
            var board=SeatedBoard(source,owner);
            if(dx==0&&dy==0&&dz==0) return ProjectPhysicalEdits.Copy(source);
            if(board.IsEmpty) return PlaceFree(source,owner,proposed);
            if(dz!=0)
                throw new ArgumentException("Seated movement cannot silently change insertion depth. Detach explicitly first.");
            return ReseatAt(source,owner,board,proposed);
        }
        public static LabProject StepOnBoard(LabProject source,ComponentInstanceId owner,int columns,int rows)
        {
            if(Math.Abs((long)columns)>100||Math.Abs((long)rows)>100)
                throw new ArgumentException("A single board nudge is bounded to 100 actual lattice steps per axis.");
            var current=Pose(source,owner);
            var boardId=SeatedBoard(source,owner);
            if(boardId.IsEmpty)
                throw new ArgumentException("Board-local lattice stepping requires an actually seated retained package.");
            if(!source.Breadboards.TryGet(boardId,out var board))
                throw new ArgumentException("Seated board no longer exists.");
            double pitch=board.Definition.PitchM;
            double angle=board.Placement.RotationRadians;
            double x=columns*pitch;
            double y=rows*pitch;
            var proposed=new Placement(current.X+x*Math.Cos(angle)-y*Math.Sin(angle),
                current.Y+x*Math.Sin(angle)+y*Math.Cos(angle),current.Z,current.RotationRadians);
            if(columns==0&&rows==0) return ProjectPhysicalEdits.Copy(source);
            return ReseatAt(source,owner,boardId,proposed);
        }
        public static LabProject Rotate(LabProject source,ComponentInstanceId owner,double radians)
        {
            if(!double.IsFinite(radians)||Math.Abs(radians)>2*Math.PI)
                throw new ArgumentException("One rigid rotation must be finite and no more than a complete turn.");
            var current=Pose(source,owner);
            var proposed=new Placement(current.X,current.Y,current.Z,
                Math.Atan2(Math.Sin(current.RotationRadians),Math.Cos(current.RotationRadians))+radians);
            if(radians==0) return ProjectPhysicalEdits.Copy(source);
            var board=SeatedBoard(source,owner);
            if(board.IsEmpty) return PlaceFree(source,owner,proposed);
            return ReseatAt(source,owner,board,proposed);
        }
        public static LabProject DetachTo(LabProject source,ComponentInstanceId owner,Placement proposed)
        {
            Pose(source,owner);
            var part=source.PhysicalParts.Require(owner);
            PhysicalMountGeometry.RequireWorkspace(part,proposed);
            PhysicalRetainedClearance.RequireClear(source,owner,proposed);
            var detached=source.BreadboardSeats.ContainsOwner(owner)
                ?ProjectPhysicalSeating.Detach(source,owner):ProjectPhysicalEdits.Copy(source);
            detached.Breadboards.Unmount(owner);
            return ProjectPhysicalEdits.Move(detached,owner,proposed);
        }
        public static LabProject NudgeWorldDirection(LabProject source,ComponentInstanceId owner,double dx,double dy)
        {
            Pose(source,owner);
            if(!double.IsFinite(dx)||!double.IsFinite(dy))
                throw new ArgumentException("Finite keyboard direction required.");
            var boardId=SeatedBoard(source,owner);
            if(boardId.IsEmpty) return Translate(source,owner,dx,dy);
            if(dx==0&&dy==0) return ProjectPhysicalEdits.Copy(source);
            if(!source.Breadboards.TryGet(boardId,out var board))
                throw new ArgumentException("Cannot nudge a package on a missing board.");
            double cosine=Math.Cos(board.Placement.RotationRadians);
            double sine=Math.Sin(board.Placement.RotationRadians);
            double localX=dx*cosine+dy*sine;
            double localY=-dx*sine+dy*cosine;
            double pitch=board.Definition.PitchM;
            int Step(double value)
            {
                if(Math.Abs(value)<1e-12) return 0;
                double steps=Math.Round(value/pitch,MidpointRounding.AwayFromZero);
                if(Math.Abs(steps)>100) throw new ArgumentException("Keyboard displacement exceeds bounded board movement.");
                return steps==0?Math.Sign(value):(int)steps;
            }
            // Pick one board axis for tiny screen/world arrows at a rotated board.
            // A single right-arrow must not silently become a diagonal two-hole move.
            if(Math.Max(Math.Abs(localX),Math.Abs(localY))<pitch*.5)
            {
                if(Math.Abs(localX)>=Math.Abs(localY)) localY=0;
                else localX=0;
            }
            return StepOnBoard(source,owner,Step(localX),Step(localY));
        }
    }
}
