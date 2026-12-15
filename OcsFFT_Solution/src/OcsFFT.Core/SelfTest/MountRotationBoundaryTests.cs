using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountRotationBoundaryTests
    {
        public static void Run()
        {
            FreeQuarter();
            FreeNegative();
            FreeHalf();
            ZeroRotation();
            FullTurn();
            InvalidAngle();
            ExcessTurn();
            NegativeExcessTurn();
            SeatedHalf();
            SeatedIcHalf();
            SeatedQuarterRefused();
            PreserveNamedNets();
            OriginalBodyUnchanged();
            HeaderPermutationExplicit();
            InverseHalf();
            RotatedBoardHalf();
            FreeCollisionRefusal();
            UnknownOwner();
            NullSource();
            FailedSeatedRotationImmutable();
        }
        private static void FreeQuarter()
        {
            var source=Free();
            string before=source.ToJson();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI*.5);
            SamePose(Current(next),new Placement(.2,.1,.03,Math.PI*.5),"free quarter-turn");
            CheckNoSourceMutation(source,before,"free rotation");
        }
        private static void FreeNegative()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,-Math.PI*.5);
            SamePose(Current(next),new Placement(.2,.1,.03,-Math.PI*.5),"free negative quarter-turn");
        }
        private static void FreeHalf()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            Near(Current(next).X,Current(source).X,"free half-turn preserves body centre x");
            Near(Current(next).Y,Current(source).Y,"free half-turn preserves body centre y");
            Near(Current(next).Z,Current(source).Z,"free half-turn preserves body centre z");
        }
        private static void ZeroRotation()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,0);
            Check(next.ToJson()==source.ToJson(),"zero seated rotation retains complete main document");
            Check(!ReferenceEquals(source,next),"zero rotation returns independent snapshot");
        }
        private static void FullTurn()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,2*Math.PI);
            SamePose(Current(next),Current(source),"full turn returns equivalent rigid pose");
            SameSeatCount(source,next);
        }
        private static void InvalidAngle()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Owner,double.NaN),"NaN rotation");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Owner,double.PositiveInfinity),"infinite rotation");
        }
        private static void ExcessTurn()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Owner,2*Math.PI+.01),"excess positive single rotation");
        }
        private static void NegativeExcessTurn()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Owner,-2*Math.PI-.01),"excess negative single rotation");
        }
        private static void SeatedHalf()
        {
            var source=SeatedPrimitive();
            string before=source.ToJson();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            Near(Current(next).X,Current(source).X,"seated half-turn keeps centre x");
            Near(Current(next).Y,Current(source).Y,"seated half-turn keeps centre y");
            SameSeatCount(source,next);
            CheckNoSourceMutation(source,before,"seated half-turn");
        }
        private static void SeatedIcHalf()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            SameSeatCount(source,next);
            Check(next.PhysicalParts.Require(Owner).Pins.Count==source.PhysicalParts.Require(Owner).Pins.Count,"IC half-turn preserves every control and supply header");
        }
        private static void SeatedQuarterRefused()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Owner,Math.PI*.5),"quarter-turn pointing headers into trench cannot invent apertures");
        }
        private static void PreserveNamedNets()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            SameNets(source,next);
            Check(source.PhysicalParts.Require(Owner).Carrier.PinMap()==next.PhysicalParts.Require(Owner).Carrier.PinMap(),"rotation cannot renumber carrier to fake original copper connections");
        }
        private static void OriginalBodyUnchanged()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            CheckOriginalPackage(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
            CheckPins(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
        }
        private static void HeaderPermutationExplicit()
        {
            var source=SeatedPrimitive();
            var first=source.BreadboardSeats.Seats.First(s=>s.Pin.Owner==Owner);
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            var moved=next.BreadboardSeats.Seats.Single(s=>s.Pin==first.Pin);
            Check(!first.Location.Equals(moved.Location),"half-turn moves same named header to opposite actual hole, not relabeled old contact");
        }
        private static void InverseHalf()
        {
            var source=SeatedIc();
            var rotated=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            var next=PhysicalRetainedMotion.Rotate(rotated,Owner,-Math.PI);
            SamePose(Current(next),Current(source),"inverse half-turn");
            SameNets(source,next);
            CheckFit(next);
        }
        private static void RotatedBoardHalf()
        {
            var source=RotatedBoard();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            SameSeatCount(source,next);
            Near(Current(next).Z,Current(source).Z,"rotated elevated board retains insertion plane through half-turn");
        }
        private static void FreeCollisionRefusal()
        {
            var source=Free();
            source=ProjectPhysicalEdits.Add(source,Other,Primitive().WithCarrier(),new Placement(.2,.1,.03,0),"R2");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Owner,.2),"free rotation cannot publish retained-body intersection");
        }
        private static void UnknownOwner()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Other,0),"zero angle cannot bypass actual owner validation");
        }
        private static void NullSource()
        {
            Reject(()=>PhysicalRetainedMotion.Rotate(null,Owner,.1),"null source rotation");
        }
        private static void FailedSeatedRotationImmutable()
        {
            var source=SeatedIc();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Rotate(source,Owner,.1),"off-lattice seated angle cannot detach only some headers");
        }
    }
}
