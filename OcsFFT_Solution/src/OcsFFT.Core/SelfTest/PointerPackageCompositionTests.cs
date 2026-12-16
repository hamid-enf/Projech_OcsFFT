using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.DragInputFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PointerPackageCompositionTests
    {
        public static void Run()
        {
            NativeGrab();
            NativeFinalRelease();
            NativeProjectionFailure();
            NativeStaleDocument();
            RetainedGrab();
            RetainedCancellation();
            OverlayGrab();
            OverlayFinalRelease();
            DatumGrab();
            PresentationLiftIsNotPointerInput();
        }
        private static WorkbenchDragInput At(Placement pose)
        {
            return new WorkbenchDragInput(pose,200,150,800,600,Anchor);
        }
        private static void NativeGrab()
        {
            var source=DropFixture.Free();
            var saved=ProjectPhysicalEdits.Copy(source);
            var native=new NativeDragSession(source,CarrierBoundaryFixture.Owner);
            var input=At(native.Original);
            Move(input,.01,.02);
            var pose=native.ProposeOffset(input.OffsetX,input.OffsetY);
            Pose(pose,input.Proposed,"native package consumes absolute pointer displacement");
            DropGestureGuard.Require(source,native.Owner,pose,native:native);
            InstrumentMotionFixture.Same(source,saved,"native pointer preview does not mutate original document");
            Check(native.State==NativeDragState.Active,"pointer input does not prematurely prepare native drop");
            input.Cancel();
            native.Cancel();
            Pose(native.Proposed,native.Original,"native and pointer cancellation restore same mechanical origin");
        }
        private static void NativeFinalRelease()
        {
            var source=DropFixture.Free();
            var native=new NativeDragSession(source,CarrierBoundaryFixture.Owner);
            var input=At(native.Original);
            Move(input,.01,.01);
            native.ProposeOffset(input.OffsetX,input.OffsetY);
            Move(input,.03,.02,240,180);
            var proposal=native.ProposeOffset(input.OffsetX,input.OffsetY);
            input.Complete();
            var draft=native.ReviewDrop(source);
            Check(draft.Outcome==NativeDropOutcome.FreeBench,"final pointer proposal produces supported bench drop");
            var plan=native.CompleteDrop(draft,source,NativeDropDecision.AcceptOrdinaryDrop);
            Check(plan.After().Placements.TryGet(native.Owner,out var actual),"native pointer release produces saved pose");
            Pose(actual,proposal,"native publication uses final release instead of previous preview");
            Check(native.State==NativeDragState.Prepared,"native pointer release prepares exactly once");
            Check(!plan.After().BreadboardSeats.ContainsOwner(native.Owner),"bench pointer release does not create invented seats");
        }
        private static void NativeProjectionFailure()
        {
            var source=DropFixture.Free();
            var native=new NativeDragSession(source,CarrierBoundaryFixture.Owner);
            var input=At(native.Original);
            Move(input,.02,.02);
            native.ProposeOffset(input.OffsetX,input.OffsetY);
            input.Sample(240,180,800,600,false,default(ExteriorPoint));
            Check(!input.CanComplete,"missing release ray blocks package drop dispatch");
            Closed(()=>input.Complete(),"missing release ray cannot complete native pointer input");
            input.Cancel();
            native.Cancel();
            Pose(native.Proposed,native.Original,"missing projection cancels native preview without reseating");
            Check(native.State==NativeDragState.Cancelled,"missing projection leaves native session explicitly cancelled");
        }
        private static void NativeStaleDocument()
        {
            var source=DropFixture.Free();
            var native=new NativeDragSession(source,CarrierBoundaryFixture.Owner);
            var input=At(native.Original);
            Move(input,.02,.02);
            var pose=native.ProposeOffset(input.OffsetX,input.OffsetY);
            source.Title="newer edit while pointer captured";
            Bad(()=>DropGestureGuard.Require(source,native.Owner,pose,native:native),"valid pointer alone cannot authorize stale native document");
            Check(source.Title=="newer edit while pointer captured","stale dispatch preserves newer metadata");
            Check(input.CanComplete,"pointer geometry validity is separate from document acceptance");
            native.Cancel();
            input.Cancel();
        }
        private static void RetainedGrab()
        {
            var source=CarrierBoundaryFixture.Project(CarrierBoundaryFixture.Primitive());
            var drag=new PhysicalDragSession(source,CarrierBoundaryFixture.Owner);
            var input=At(drag.Original);
            Move(input,.01,-.01);
            var pose=drag.ProposeOffset(input.OffsetX,input.OffsetY);
            Pose(pose,input.Proposed,"retained package consumes same absolute pointer contract");
            DropGestureGuard.Require(source,drag.Owner,pose,retained:drag);
            Near(drag.RenderPose().Z,pose.Z+drag.PreviewLift,"retained lift is render-only after pointer proposal");
            Check(source.Placements.TryGet(drag.Owner,out var saved),"retained original pose still exists");
            Pose(saved,drag.Original,"retained pointer preview does not replace authoritative placement");
            drag.Cancel();
            input.Cancel();
        }
        private static void RetainedCancellation()
        {
            var source=CarrierBoundaryFixture.Project(CarrierBoundaryFixture.Primitive());
            var saved=ProjectPhysicalEdits.Copy(source);
            var drag=new PhysicalDragSession(source,CarrierBoundaryFixture.Owner);
            var input=At(drag.Original);
            Move(input,.02,0);
            drag.ProposeOffset(input.OffsetX,input.OffsetY);
            Move(input,.5,0,801,150);
            Check(!input.CanComplete,"outside viewport blocks retained pointer release");
            drag.Cancel();
            input.Cancel();
            InstrumentMotionFixture.Same(source,saved,"outside retained release leaves construction and contacts untouched");
            Check(drag.State==PhysicalDragState.Cancelled,"retained outside release explicitly cancelled");
        }
        private static void OverlayGrab()
        {
            var source=DropFixture.Overlay();
            var drag=new GlyphDragSession(source,DropFixture.Probe);
            var input=At(drag.Original);
            Move(input,.01,.02);
            var pose=drag.ProposeOffset(input.OffsetX,input.OffsetY);
            Pose(pose,input.Proposed,"measurement overlay shares pointer grab offset contract");
            DropGestureGuard.Require(source,drag.Owner,pose,glyph:drag);
            Check(drag.Kind==GlyphDragKind.MeasurementOverlay,"pointer motion does not change explicit glyph kind");
            var plan=drag.Prepare(source);
            plan.InspectChanges().RequireOnlySections(new[] {"placements"});
            Check(plan.After().Placements.TryGet(drag.Owner,out var actual),"overlay pointer candidate has saved pose");
            Pose(actual,pose,"overlay pointer proposal persists without native snap");
        }
        private static void OverlayFinalRelease()
        {
            var source=DropFixture.Overlay();
            var drag=new GlyphDragSession(source,DropFixture.Probe);
            var input=At(drag.Original);
            Move(input,.01,0);
            drag.ProposeOffset(input.OffsetX,input.OffsetY);
            Move(input,-.015,.02,230,190);
            var final=drag.ProposeOffset(input.OffsetX,input.OffsetY);
            input.Complete();
            var plan=drag.Prepare(source);
            Check(plan.After().Placements.TryGet(drag.Owner,out var actual),"overlay final release has saved placement");
            Pose(actual,final,"overlay final release does not publish penultimate move");
            Check(!plan.After().BreadboardSeats.ContainsOwner(drag.Owner),"overlay release never invents package contacts");
        }
        private static void DatumGrab()
        {
            var source=DropFixture.Datum();
            var drag=new GlyphDragSession(source,DropFixture.DatumOwner);
            var input=At(drag.Original);
            Move(input,.00254,0);
            var pose=drag.ProposeOffset(input.OffsetX,input.OffsetY);
            Pose(pose,input.Proposed,"datum pointer retains body grab displacement");
            Check(source.BreadboardSeats.ContainsOwner(drag.Owner),"datum pointer preview retains authoritative original contact");
            Check(!drag.PreviewSeats().ContainsOwner(drag.Owner),"datum render preview detaches ink from original aperture");
            drag.Cancel();
            input.Cancel();
            Check(source.BreadboardSeats.ContainsOwner(drag.Owner),"datum cancellation retains actual original contact");
        }
        private static void PresentationLiftIsNotPointerInput()
        {
            var source=DropFixture.Free();
            var native=new NativeDragSession(source,CarrierBoundaryFixture.Owner,.02);
            var input=At(native.Original);
            Move(input,.01,.02);
            native.ProposeOffset(input.OffsetX,input.OffsetY);
            Near(input.Proposed.Z,native.Original.Z,"input stores mechanical plane regardless of preview lift");
            var preview=native.PreviewPlacements();
            Near(preview[native.Owner].Z,native.Original.Z+.02,"native preview lift added only to render map");
            Near(native.Proposed.Z,native.Original.Z,"native accepted proposal has no render lift");
            Pose(input.Complete(),native.Proposed,"completed pointer pose matches unlifted native proposal");
        }
    }
}
