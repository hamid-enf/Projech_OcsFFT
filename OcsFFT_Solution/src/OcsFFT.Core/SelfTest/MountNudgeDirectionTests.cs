using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountNudgeDirectionTests
    {
        public static void Run()
        {
            TinyRight();
            TinyLeft();
            ExactRight();
            TwoColumns();
            Zero();
            RotatedWorldUp();
            RotatedWorldDown();
            RotatedStepLocal();
            DiagonalTiny();
            HalfPitch();
            BadX();
            BadY();
            ExcessDisplacement();
            FreeDirection();
            SeatedInvalidRow();
            PositiveAndNegative();
            PoseAnglePreserved();
            NetIdentityPreserved();
            CarrierMapPreserved();
            UnknownOwner();
        }
        private static void TinyRight()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,.0005,0);
            Near(Current(next).X-Current(source).X,Board(source).Definition.PitchM,"small right-arrow advances exactly one actual hole column");
            SameSeatCount(source,next);
        }
        private static void TinyLeft()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,-.0005,0);
            Near(Current(next).X-Current(source).X,-Board(source).Definition.PitchM,"small left-arrow advances negative column, not zero rounded movement");
        }
        private static void ExactRight()
        {
            var source=SeatedPrimitive();
            double pitch=Board(source).Definition.PitchM;
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,pitch,0);
            Near(Current(next).X-Current(source).X,pitch,"exact-pitch key motion retains requested step");
        }
        private static void TwoColumns()
        {
            var source=SeatedPrimitive();
            double pitch=Board(source).Definition.PitchM;
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,2*pitch,0);
            Near(Current(next).X-Current(source).X,2*pitch,"multi-pitch displacement retains step magnitude");
        }
        private static void Zero()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,0);
            Check(next.ToJson()==source.ToJson(),"zero direction preserves all saved contacts and accepted document data");
        }
        private static void RotatedWorldUp()
        {
            var source=RotatedBoard();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,.0005);
            Near(Current(next).Y-Current(source).Y,Board(source).Definition.PitchM,"world-up arrow on quarter-turned board follows positive local column");
            Near(Current(next).X,Current(source).X,"world-up board nudge does not create lateral drift");
        }
        private static void RotatedWorldDown()
        {
            var source=RotatedBoard();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,-.0005);
            Near(Current(next).Y-Current(source).Y,-Board(source).Definition.PitchM,"world-down arrow follows negative local column");
        }
        private static void RotatedStepLocal()
        {
            var source=RotatedBoard();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,2,0);
            Near(Current(next).Y-Current(source).Y,2*Board(source).Definition.PitchM,"explicit local-column stepping rotates into world y");
            SameSeatCount(source,next);
        }
        private static void DiagonalTiny()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,.0006,.0002);
            Near(Current(next).X-Current(source).X,Board(source).Definition.PitchM,"tiny diagonal key direction picks dominant column");
            Near(Current(next).Y,Current(source).Y,"tiny diagonal direction does not jump two axes");
        }
        private static void HalfPitch()
        {
            var source=SeatedPrimitive();
            double pitch=Board(source).Definition.PitchM;
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,pitch*.5,0);
            Near(Current(next).X-Current(source).X,pitch,"half-pitch key magnitude rounds away from zero");
        }
        private static void BadX()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,double.NaN,0),"NaN key x direction");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,double.PositiveInfinity,0),"infinite key x direction");
        }
        private static void BadY()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,double.NaN),"NaN key y direction");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,double.NegativeInfinity),"infinite key y direction");
        }
        private static void ExcessDisplacement()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,1,0),"unbounded keyboard step cannot scan for a distant free pattern");
        }
        private static void FreeDirection()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,.0006,.0002);
            Near(Current(next).X-Current(source).X,.0006,"unseated x remains continuous requested motion");
            Near(Current(next).Y-Current(source).Y,.0002,"unseated y not quantized to arbitrary active board");
        }
        private static void SeatedInvalidRow()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,.0005),"row nudge across trench cannot preserve phantom header aperture");
        }
        private static void PositiveAndNegative()
        {
            var source=SeatedPrimitive();
            var right=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,.0005,0);
            var next=PhysicalRetainedMotion.NudgeWorldDirection(right,Owner,-.0005,0);
            SamePose(Current(next),Current(source),"opposite key directions cancel actual column movement");
        }
        private static void PoseAnglePreserved()
        {
            var source=RotatedBoard();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,.0005);
            Near(PhysicalMountGeometry.AngleDifference(Current(next).RotationRadians,Current(source).RotationRadians),0,"key movement cannot rotate package to force fit");
        }
        private static void NetIdentityPreserved()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,.0005,0);
            SameNets(source,next);
        }
        private static void CarrierMapPreserved()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,.0005,0);
            Check(source.PhysicalParts.Require(Owner).Carrier.PinMap()==next.PhysicalParts.Require(Owner).Carrier.PinMap(),"keyboard motion cannot relabel carrier pads");
        }
        private static void UnknownOwner()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.NudgeWorldDirection(source,Other,0,0),"zero key direction cannot bypass unknown-owner refusal");
        }
    }
}
