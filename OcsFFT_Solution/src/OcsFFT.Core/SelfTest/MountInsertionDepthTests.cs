using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountInsertionDepthTests
    {
        public static void Run()
        {
            DeclaredDepth();
            RotatedDepth();
            RaisedBoard();
            MinimumDepth();
            MaximumDepth();
            BelowMinimum();
            AboveMaximum();
            WithdrawnTip();
            ZeroDepth();
            NegativeDepth();
            MissingBoard();
            MissingOwner();
            NullSource();
            MutableNan();
            NoMutation();
            DepthDoesNotSeat();
            DepthDoesNotFitXY();
            DepthDoesNotRewritePackage();
            HalfTurnDepth();
            DepthAfterColumnStep();
        }
        private static void DeclaredDepth()
        {
            var source=SeatedPrimitive();
            Near(PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,Current(source)),.001,"declared standard header insertion recovered exactly");
        }
        private static void RotatedDepth()
        {
            var source=RotatedBoard();
            Near(PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,Current(source)),.001,"board planar rotation does not alter insertion");
        }
        private static void RaisedBoard()
        {
            var source=Free();
            Board(source).SetPlacement(new Placement(.03,.04,.1,0));
            source=SeatOn(source,Board(source).Id);
            Near(PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,Current(source)),.001,"raised board top is actual insertion reference");
        }
        private static void MinimumDepth()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z=Board(source).Placement.Z+DipBreakoutCarrier.HeaderLength-ProjectPhysicalSeating.MinimumInsertion;
            Near(PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),ProjectPhysicalSeating.MinimumInsertion,"minimum represented insertion survives floating subtraction");
        }
        private static void MaximumDepth()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z=Board(source).Placement.Z+DipBreakoutCarrier.HeaderLength-ProjectPhysicalSeating.MaximumInsertion;
            Near(PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),ProjectPhysicalSeating.MaximumInsertion,"maximum represented insertion recovered");
        }
        private static void BelowMinimum()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z=DipBreakoutCarrier.HeaderLength-.0001;
            Reject(()=>PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),"insertion below explicit support");
        }
        private static void AboveMaximum()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z=DipBreakoutCarrier.HeaderLength-.0041;
            Reject(()=>PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),"insertion above explicit support");
        }
        private static void WithdrawnTip()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z+=.01;
            RefuseUnchanged(source,()=>PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),"withdrawn header cannot be an actual inserted contact");
        }
        private static void ZeroDepth()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z=DipBreakoutCarrier.HeaderLength;
            Reject(()=>PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),"zero insertion is not electrical seating");
        }
        private static void NegativeDepth()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z=DipBreakoutCarrier.HeaderLength+.001;
            Reject(()=>PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),"negative insertion cannot be clamped into supported contact");
        }
        private static void MissingBoard()
        {
            var source=Free();
            Reject(()=>PhysicalMountGeometry.Insertion(source,Owner,new BoardId("absent"),Current(source)),"depth cannot infer missing board top");
        }
        private static void MissingOwner()
        {
            var source=Free();
            Reject(()=>PhysicalMountGeometry.Insertion(source,Other,Board(source).Id,Current(source)),"depth requires complete actual named terminal inventory");
        }
        private static void NullSource()
        {
            Reject(()=>PhysicalMountGeometry.Insertion(null,Owner,default(BoardId),new Placement()),"null source depth");
        }
        private static void MutableNan()
        {
            var source=Free();
            var pose=Current(source);
            pose.Z=double.NaN;
            Reject(()=>PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),"mutable NaN pose cannot bypass insertion validation");
        }
        private static void NoMutation()
        {
            var source=SeatedPrimitive();
            string before=source.ToJson();
            PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,Current(source));
            CheckNoSourceMutation(source,before,"actual depth review");
        }
        private static void DepthDoesNotSeat()
        {
            var source=Free();
            var pose=new Placement(0,0,.005,0);
            Near(PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),.001,"depth can be reviewed independently from contact adoption");
            Check(!source.BreadboardSeats.ContainsOwner(Owner),"depth review does not create contacts");
        }
        private static void DepthDoesNotFitXY()
        {
            var source=Free();
            var pose=new Placement(.2,.1,.005,0);
            Near(PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,pose),.001,"depth-only review does not certify lateral fit");
            Reject(()=>PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,pose),"off-board XY still refused separately");
        }
        private static void DepthDoesNotRewritePackage()
        {
            var source=SeatedIc();
            string before=Bytes(source.PhysicalParts.Require(Owner));
            PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,Current(source));
            Check(Bytes(source.PhysicalParts.Require(Owner))==before,"depth inspection cannot bend or shorten original package leads");
        }
        private static void HalfTurnDepth()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            Near(PhysicalMountGeometry.Insertion(next,Owner,Board(next).Id,Current(next)),.001,"half-turn preserves actual header depth");
        }
        private static void DepthAfterColumnStep()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,2,0);
            Near(PhysicalMountGeometry.Insertion(next,Owner,Board(next).Id,Current(next)),.001,"all IC terminals retain common insertion after translation");
        }
    }
}
