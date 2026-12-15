using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountMotionFixture
    {
        internal static LabProject Free()
        {
            return Project(Primitive().WithCarrier());
        }
        internal static Placement Current(LabProject project)
        {
            return PhysicalRetainedMotion.Pose(project,Owner);
        }
        internal static LabProject SeatOn(LabProject source,BoardId boardId)
        {
            var part=source.PhysicalParts.Require(Owner);
            if(part.Carrier==null) throw new ArgumentException("Authored exact fixture requires explicit carrier.");
            if(!source.Breadboards.TryGet(boardId,out var board))
                throw new ArgumentException("Authored board missing.");
            double offset=part.Carrier.Columns%2==0?board.Definition.PitchM*.5:0;
            board.LocalToWorld(offset,0,DipBreakoutCarrier.HeaderLength-.001,out double x,out double y,out double z);
            var pose=new Placement(x,y,z,board.Placement.RotationRadians);
            var free=source.BreadboardSeats.ContainsOwner(Owner)
                ?ProjectPhysicalSeating.Detach(source,Owner):ProjectPhysicalEdits.Copy(source);
            free=ProjectPhysicalEdits.Move(free,Owner,pose);
            var targets=PhysicalMountGeometry.ExactTargets(free,Owner,boardId,pose);
            return ProjectPhysicalSeating.Seat(free,Owner,targets,.001);
        }
        internal static LabProject SeatedPrimitive()
        {
            var free=Free();
            return SeatOn(free,Board(free).Id);
        }
        internal static LabProject SeatedIc()
        {
            var free=Project(Adapted());
            return SeatOn(free,Board(free).Id);
        }
        internal static LabProject RotatedBoard()
        {
            var source=Free();
            Board(source).SetPlacement(new Placement(.08,-.04,.012,Math.PI*.5));
            return SeatOn(source,Board(source).Id);
        }
        internal static BreadboardInstance AddBoard(LabProject project,string id,Placement pose)
        {
            var board=new BreadboardInstance(new BoardId(id),id,
                BreadboardDefinition.CreateStandard830(),pose,BreadboardElectricalProfile.CreateGenericEstimate());
            project.Breadboards.Add(board);
            return board;
        }
        internal static void SamePose(Placement actual,Placement expected,string detail)
        {
            Near(actual.X,expected.X,detail+" x");
            Near(actual.Y,expected.Y,detail+" y");
            Near(actual.Z,expected.Z,detail+" z");
            Near(PhysicalMountGeometry.AngleDifference(actual.RotationRadians,expected.RotationRadians),0,detail+" angle");
        }
        internal static void SameNets(LabProject source,LabProject next)
        {
            foreach(var name in source.PhysicalParts.Require(Owner).Pins)
            {
                var pin=PinId.Of(Owner,name);
                Check(source.Graph.NetOf(pin)==next.Graph.NetOf(pin),"rigid edit preserves named logical terminal net: "+name);
            }
        }
        internal static void SameSeatCount(LabProject source,LabProject next)
        {
            int before=source.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner);
            int after=next.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner);
            Check(before==after,"rigid seated edit preserves complete physical contact count");
            CheckFit(next);
        }
        internal static void RefuseUnchanged(LabProject source,Action action,string detail)
        {
            string before=source.ToJson();
            Reject(action,detail);
            CheckNoSourceMutation(source,before,detail);
        }
    }
}
