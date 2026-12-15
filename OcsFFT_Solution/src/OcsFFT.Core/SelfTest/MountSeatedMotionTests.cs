using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountSeatedMotionTests
    {
        public static void Run()
        {
            ActualBoard();
            StepColumn();
            StepNegativeColumn();
            StepMultipleColumns();
            ZeroStep();
            PreserveDevice();
            PreserveNets();
            PreserveDepth();
            ColumnRoundTrip();
            SubPitchTranslate();
            VerticalTranslate();
            NegativeVerticalTranslate();
            LargeStep();
            MinimumInteger();
            FreeStepRefusal();
            NullStep();
            IncompleteSeats();
            InvalidSavedPose();
            InvalidSavedHeader();
            PlaceFreeSeated();
        }
        private static void ActualBoard()
        {
            var source=SeatedPrimitive();
            Check(PhysicalRetainedMotion.SeatedBoard(source,Owner)==Board(source).Id,"seated identity comes from actual terminal contacts");
            CheckFit(source);
        }
        private static void StepColumn()
        {
            var source=SeatedPrimitive();
            var previous=Current(source);
            string before=source.ToJson();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            Near(Current(next).X-previous.X,Board(source).Definition.PitchM,"one-column step follows actual pitch");
            Near(Current(next).Y,previous.Y,"column step preserves row centre");
            SameSeatCount(source,next);
            CheckNoSourceMutation(source,before,"one-column seated step");
        }
        private static void StepNegativeColumn()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,-1,0);
            Near(Current(next).X-Current(source).X,-Board(source).Definition.PitchM,"negative-column step moves left on board");
            SameSeatCount(source,next);
        }
        private static void StepMultipleColumns()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,3,0);
            Near(Current(next).X-Current(source).X,3*Board(source).Definition.PitchM,"multiple-column step not rounded to nearest old pose");
            SameSeatCount(source,next);
        }
        private static void ZeroStep()
        {
            var source=SeatedPrimitive();
            string before=source.ToJson();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,0,0);
            Check(next.ToJson()==before,"zero seated step preserves full document including physical contacts");
            Check(!ReferenceEquals(source,next),"zero step returns independent snapshot");
        }
        private static void PreserveDevice()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            CheckOriginalPackage(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
            CheckPins(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
        }
        private static void PreserveNets()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,-2,0);
            SameNets(source,next);
            Check(source.Graph.Components.Count==next.Graph.Components.Count,"seated step does not clone another logical device");
        }
        private static void PreserveDepth()
        {
            var source=SeatedPrimitive();
            var board=Board(source).Id;
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,2,0);
            double first=PhysicalMountGeometry.Insertion(source,Owner,board,Current(source));
            double second=PhysicalMountGeometry.Insertion(next,Owner,board,Current(next));
            Near(first,second,"lattice step preserves actual header insertion");
            Near(Current(source).Z,Current(next).Z,"lattice step does not vertically jump assembly");
        }
        private static void ColumnRoundTrip()
        {
            var source=SeatedPrimitive();
            var moved=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            var next=PhysicalRetainedMotion.StepOnBoard(moved,Owner,-1,0);
            SamePose(Current(next),Current(source),"column step inverse");
            SameNets(source,next);
            foreach(var seat in source.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==Owner))
                Check(next.BreadboardSeats.Seats.Any(s=>s.Pin==seat.Pin&&s.Location.Equals(seat.Location)),"inverse step restores actual named hole");
        }
        private static void SubPitchTranslate()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,.001,0),"arbitrary sub-pitch seated displacement cannot preserve fictitious contacts");
        }
        private static void VerticalTranslate()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,0,0,.0001),"seated upward edit requires explicit detach");
        }
        private static void NegativeVerticalTranslate()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,0,0,-.0001),"seated downward edit cannot silently alter insertion");
        }
        private static void LargeStep()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,101,0),"column step exceeds interaction bound");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,0,-101),"row step exceeds interaction bound");
        }
        private static void MinimumInteger()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,int.MinValue,0),"integer minimum cannot overflow absolute-step guard");
        }
        private static void FreeStepRefusal()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0),"unseated part cannot invent lattice-board ownership");
        }
        private static void NullStep()
        {
            Reject(()=>PhysicalRetainedMotion.StepOnBoard(null,Owner,1,0),"null source board step");
        }
        private static void IncompleteSeats()
        {
            var source=SeatedPrimitive();
            source.BreadboardSeats.RemoveComponent(Owner);
            var part=source.PhysicalParts.Require(Owner);
            var board=Board(source).Id;
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,board,Current(source));
            source.BreadboardSeats.Seat(PinId.Of(Owner,part.Pins[0]),targets[part.Pins[0]]);
            Reject(()=>PhysicalRetainedMotion.SeatedBoard(source,Owner),"partially saved contacts cannot be treated as complete rigid mounting");
        }
        private static void InvalidSavedPose()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.X+=.001;
            source.Placements.Set(Owner,pose);
            Reject(()=>PhysicalRetainedMotion.SeatedBoard(source,Owner),"stale saved hole alignment must be repaired before movement");
        }
        private static void InvalidSavedHeader()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z+=.02;
            source.Placements.Set(Owner,pose);
            Reject(()=>PhysicalRetainedMotion.SeatedBoard(source,Owner),"withdrawn saved header cannot claim actual board seating");
        }
        private static void PlaceFreeSeated()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.PlaceFree(source,Owner,new Placement(.2,.1,.04,0)),"free-pose operation cannot implicitly detach saved contacts");
        }
    }
}
