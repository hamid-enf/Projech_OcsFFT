using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MixedBodyTransactionTests
    {
        public static void Run()
        {
            FreeMoveRefusal();
            TranslateRefusal();
            AttachRefusal();
            RemoveRefusal();
            DragCommitRefusal();
            DragBaselineUnchanged();
            FreeMoveAllowed();
            TranslateAllowed();
            KnownGuardWithUnknownOwner();
            UnknownNotInventedAsSolid();
            CarrierOriginalUnchanged();
            NativeUnchangedAfterRefusal();
            IndependentResults();
            RefusedDragCannotReplay();
            NewDocumentInvalidatesGesture();
            UnrelatedOwnerPoseInvalidatesGesture();
        }
        private static LabProject TargetNative()
        {
            return AddNative(Project(Primitive()),Other,new Placement(.25,.1,.03,0));
        }
        private static Placement Target()
        {
            return new Placement(.25,.1,.03,0);
        }
        private static void FreeMoveRefusal()
        {
            var source=TargetNative();
            string before=source.ToJson();
            Reject(()=>PhysicalRetainedMotion.PlaceFree(source,Owner,Target()),"mixed obstacle blocks free edit at target");
            SameDocument(source,before,"free mixed refusal preserves serialized source");
            SamePose(Current(source),new Placement(.2,.1,.03,0),"source free pose after collision refusal");
        }
        private static void TranslateRefusal()
        {
            var source=TargetNative();
            string before=source.ToJson();
            Reject(()=>PhysicalRetainedMotion.Translate(source,Owner,.05,0),"nudge translation cannot bypass native reserve");
            SameDocument(source,before,"nudge collision refusal preserves source");
        }
        private static void AttachRefusal()
        {
            var source=CoincidentNative();
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Attach(source,Owner),"carrier attachment cannot overlap supported native reserve");
            SameDocument(source,before,"failed attach does not leave new carrier metadata installed");
            Check(source.PhysicalParts.Require(Owner).Carrier==null,"failed attach preserves bare package");
        }
        private static void RemoveRefusal()
        {
            var source=AddNative(Free(),Other,Current(Free()));
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Remove(source,Owner),"lowered original after carrier removal must not overlap native body");
            SameDocument(source,before,"failed removal preserves carrier and exact original pose");
            Check(source.PhysicalParts.Require(Owner).Carrier!=null,"failed removal leaves actual carrier metadata present");
        }
        private static void DragCommitRefusal()
        {
            var source=TargetNative();
            string before=source.ToJson();
            var drag=new PhysicalDragSession(source,Owner);
            drag.ProposeOffset(.05,0);
            Reject(()=>drag.Commit(source,default(BoardId)),"drag drop routes through mixed retained motion guard");
            SameDocument(source,before,"drop collision does not adopt partially changed project");
            Check(drag.State==PhysicalDragState.Refused,"collision drag lifecycle refused");
        }
        private static void DragBaselineUnchanged()
        {
            var source=TargetNative();
            var drag=new PhysicalDragSession(source,Owner);
            string before=drag.OriginalSnapshot().ToJson();
            drag.ProposeOffset(.05,0);
            Reject(()=>drag.Commit(source,default(BoardId)),"collision failure exercised");
            Check(drag.OriginalSnapshot().ToJson()==before,"failed drag preserves private original baseline for diagnostics");
        }
        private static void FreeMoveAllowed()
        {
            var source=TargetNative();
            var target=new Placement(.15,.1,.03,0);
            var result=PhysicalRetainedMotion.PlaceFree(source,Owner,target);
            SamePose(Current(result),target,"clear mixed free move target adopted in returned document");
            SamePose(Current(source),new Placement(.2,.1,.03,0),"clear mixed move does not mutate source");
            SameNets(source,result);
        }
        private static void TranslateAllowed()
        {
            var source=TargetNative();
            var result=PhysicalRetainedMotion.Translate(source,Owner,-.01,0);
            Near(Current(result).X,.19,"clear mixed nudge exact distance");
            Near(Current(source).X,.2,"source unchanged after successful mixed nudge");
            SameNets(source,result);
        }
        private static void KnownGuardWithUnknownOwner()
        {
            var source=Unknown(TargetNative());
            string before=source.ToJson();
            Reject(()=>PhysicalRetainedMotion.PlaceFree(source,Owner,Target()),"unknown native elsewhere cannot suppress actual known collision");
            SameDocument(source,before,"known collision still transactional with partial coverage");
        }
        private static void UnknownNotInventedAsSolid()
        {
            var source=Unknown(Project(Primitive()));
            var target=new Placement(.22,.1,.03,0);
            var review=MixedBodyClearance.Inspect(source,Owner,target);
            Check(review.Clear&&!review.Complete,"unknown owner explicit incomplete category, not arbitrary fallback solid");
            var result=PhysicalRetainedMotion.PlaceFree(source,Owner,target);
            SamePose(Current(result),target,"known-clear-only legacy edit does not claim complete native review");
            Reject(()=>MixedBodyClearance.Inspect(result,Owner,target).RequireCompleteClear(),"complete acceptance still refused after known-clear edit");
        }
        private static void CarrierOriginalUnchanged()
        {
            var source=AddNative(Free(),Other,new Placement(.25,.1,.03,0));
            string original=Bytes(source.PhysicalParts.Require(Owner));
            Reject(()=>PhysicalRetainedMotion.PlaceFree(source,Owner,Target()),"carrier PCB conflict exercised");
            Check(Bytes(source.PhysicalParts.Require(Owner))==original,"collision refusal cannot substitute device original package");
            CheckPins(source.PhysicalParts.Require(Owner).WithoutCarrier(),source.PhysicalParts.Require(Owner));
        }
        private static void NativeUnchangedAfterRefusal()
        {
            var source=TargetNative();
            var native=NativeBodyBounds.Inspect(source,Other);
            string package=native.PackageId;
            Reject(()=>PhysicalRetainedMotion.PlaceFree(source,Owner,Target()),"native obstacle refusal exercised");
            var after=NativeBodyBounds.Inspect(source,Other);
            Check(after.PackageId==package,"failed retained edit does not rewrite native package identity");
            Near(after.Bodies.Boxes[0].X,.25,"failed retained edit does not move native obstacle aside");
        }
        private static void IndependentResults()
        {
            var source=TargetNative();
            var result=PhysicalRetainedMotion.PlaceFree(source,Owner,new Placement(.15,.1,.03,0));
            result.Placements.Set(Other,new Placement(-.2,-.2,.03,0));
            Check(source.Placements.TryGet(Other,out var original)&&original.X==.25,"returned movement document does not share mutable native placement map with source");
        }
        private static void RefusedDragCannotReplay()
        {
            var source=TargetNative();
            var drag=new PhysicalDragSession(source,Owner);
            drag.ProposeOffset(.05,0);
            Reject(()=>drag.Commit(source,default(BoardId)),"first colliding commit refused");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>drag.ProposeOffset(-.01,0),"failed gesture cannot retarget a later selection");
            var restarted=new PhysicalDragSession(source,Owner);
            restarted.ProposeOffset(-.01,0);
            Check(restarted.Commit(source,default(BoardId)).Project!=null,"new explicit gesture may succeed after prior refusal");
        }
        private static void NewDocumentInvalidatesGesture()
        {
            var source=Project(Primitive());
            var drag=new PhysicalDragSession(source,Owner);
            var changed=AddNative(source,Other,new Placement(-.2,-.2,.03,0));
            Reject(()=>drag.Commit(changed,default(BoardId)),"new supported native owner invalidates old gesture baseline even far away");
            Check(changed.Graph.Component(Other)!=null,"stale drag cannot erase newly placed owner");
        }
        private static void UnrelatedOwnerPoseInvalidatesGesture()
        {
            var source=TargetNative();
            var drag=new PhysicalDragSession(source,Owner);
            source.Placements.Set(Other,new Placement(-.2,-.2,.03,0));
            string before=source.ToJson();
            Reject(()=>drag.Commit(source,default(BoardId)),"moving obstacle while dragging invalidates full captured document");
            SameDocument(source,before,"stale commit preserves newer obstacle pose");
        }
    }
}
