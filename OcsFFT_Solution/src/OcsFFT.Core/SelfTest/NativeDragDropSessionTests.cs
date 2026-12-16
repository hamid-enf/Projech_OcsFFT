using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDragDropSessionTests
    {
        public static void Run()
        {
            FrozenMouseUp();
            FreeCompletion();
            SeatedCompletion();
            ConfirmedShunt();
            DeclinedShunt();
            NoTravelCompletion();
            AbsolutePointer();
            VisualLiftExcluded();
            OriginalSnapshot();
            ReviewIsNotFinish();
            RepeatedReview();
            UnchangedSource();
        }
        private static NativeDragSession At(LabProject source, Placement proposed)
        {
            var session = new NativeDragSession(source, Owner);
            var old = Pose(source);
            session.ProposeOffset(proposed.X - old.X, proposed.Y - old.Y);
            return session;
        }
        private static void FrozenMouseUp()
        {
            var source = Free();
            var session = At(source, Destination(source));
            var draft = session.ReviewDrop(source);
            Check(session.State == NativeDragState.Active, "mouse-up review does not prematurely mark gesture prepared");
            Check(draft.Matches(source), "mouse-up review and gesture share complete authoritative baseline");
            Check(NativePoseGeometry.Same(draft.Proposed, session.Proposed), "frozen mouse-up review describes current exact pointer proposal");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "mouse-up review does not create authoritative contacts");
        }
        private static void FreeCompletion()
        {
            var source = DropFixture.Seated();
            var session = At(source, Bench(source));
            var draft = session.ReviewDrop(source);
            var plan = session.CompleteDrop(draft, source, NativeDropDecision.AcceptOrdinaryDrop);
            Check(session.State == NativeDragState.Prepared, "off-board completion closes native gesture, unlike loose bench shortcut");
            Check(!plan.After().BreadboardSeats.ContainsOwner(Owner), "complete off-board gesture detaches only selected contacts");
            Check(!plan.After().Breadboards.TryGetMount(Owner, out _), "complete off-board gesture detaches selected mount");
            SameNets(source, plan.After(), Owner);
        }
        private static void SeatedCompletion()
        {
            var source = DropFixture.Seated();
            var session = At(source, Next(source));
            var review = session.ReviewDrop(source);
            var plan = session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop);
            Check(session.State == NativeDragState.Prepared, "complete reseat gesture closes once");
            Check(plan.After().BreadboardSeats.ContainsOwner(Owner), "complete reseat gesture contains actual reviewed terminal contacts");
            Check(plan.BeforeFingerprint == review.Authorize(source, NativeDropDecision.AcceptOrdinaryDrop).BeforeFingerprint, "gesture completion retains exact reviewed original fingerprint");
            Check(NativePoseGeometry.Same(Pose(plan.After()), review.Destination.Value), "gesture completion adopts frozen reviewed destination");
        }
        private static NativeDragSession AtShunt(LabProject source)
        {
            var target = Shunt(source);
            var old = Pose(source);
            // A drag translates XY; it does not rotate the package or change
            // insertion height. Align the unseated fixture before pointer-down.
            source.Placements.Set(Owner,
                new Placement(old.X, old.Y, target.Z, target.RotationRadians));
            var session = At(source, target);
            Check(NativePoseGeometry.Same(session.Proposed, target),
                "shunt gesture reaches the complete authored pose by translation alone");
            return session;
        }
        private static void ConfirmedShunt()
        {
            var source = Free("capacitor.ceramic.x7r");
            var session = AtShunt(source);
            var review = session.ReviewDrop(source);
            Check(review.RequiresShuntConfirmation, "gesture review marks physical shared-copper destination before consent");
            Is(review, NativeDropOutcome.IntentionalShuntReview, "confirmed gesture reviews actual copper sharing");
            Reject(() => review.Authorize(source, NativeDropDecision.AcceptOrdinaryDrop),
                "ordinary consent cannot authorize the shunt reviewed by the gesture");
            var plan = session.CompleteDrop(review, source, NativeDropDecision.ConfirmIntentionalShunt);
            Check(plan.ChangesDocument, "explicit gesture consent authorizes frozen deliberate short candidate");
            Check(session.State == NativeDragState.Prepared, "explicit gesture consent closes prepared state once");
            Check(plan.After().BreadboardSeats.Seats.Count == 2, "explicit gesture consent retains complete actual pair");
        }
        private static void DeclinedShunt()
        {
            var source = Free("capacitor.ceramic.x7r");
            var session = AtShunt(source);
            var review = session.ReviewDrop(source);
            Is(review, NativeDropOutcome.IntentionalShuntReview, "declined gesture reviews an actual shunt, not an ordinary move");
            var plan = session.CompleteDrop(review, source, NativeDropDecision.KeepOriginal);
            Check(session.State == NativeDragState.Cancelled, "declined frozen short closes gesture as cancelled, not prepared");
            Check(!plan.ChangesDocument, "declined short does not create serialized edit");
            PublicationFixture.Equal(plan.After(), source, "declined gesture retains entire original document");
        }
        private static void NoTravelCompletion()
        {
            var source = DropFixture.Seated();
            var session = new NativeDragSession(source, Owner);
            var review = session.ReviewDrop(source);
            Is(review, NativeDropOutcome.NoChange, "no-travel native gesture");
            var plan = session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop);
            Check(!plan.ChangesDocument && session.State == NativeDragState.Prepared, "no-op finish still closes gesture without history delta");
            SameSeats(source, plan.After(), Owner);
        }
        private static void AbsolutePointer()
        {
            var source = Free();
            var session = new NativeDragSession(source, Owner);
            var first = session.ProposeOffset(.01, -.02);
            session.ProposeOffset(.02, -.04);
            var repeated = session.ProposeOffset(.01, -.02);
            Check(NativePoseGeometry.Same(first, repeated), "returning pointer offset restores absolute proposal instead of accumulated translation");
            var review = session.ReviewDrop(source);
            Check(NativePoseGeometry.Same(review.Proposed, first), "frozen review describes current absolute pointer location");
        }
        private static void VisualLiftExcluded()
        {
            var source = Free();
            var session = new NativeDragSession(source, Owner, .007);
            session.ProposeOffset(.01, 0);
            Near(session.RenderPose().Z, Pose(source).Z + .007, "drag rendering includes explicit temporary lift");
            var review = session.ReviewDrop(source);
            Near(review.Proposed.Z, Pose(source).Z, "frozen drop proposal excludes preview lift");
            var plan = session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop);
            Near(Pose(plan.After()).Z, Pose(source).Z, "bench candidate never serializes temporary lift");
        }
        private static void OriginalSnapshot()
        {
            var source = Free();
            var session = At(source, Bench(source));
            var copy = session.OriginalSnapshot();
            copy.Placements.Remove(Owner);
            Check(session.OriginalSnapshot().Placements.TryGet(Owner, out _), "drag original snapshot accessor cannot corrupt completion baseline");
            var review = session.ReviewDrop(source);
            Check(review.Matches(session.OriginalSnapshot()), "review retains original private baseline after accessor mutation");
        }
        private static void ReviewIsNotFinish()
        {
            var source = Free();
            var session = At(source, Bench(source));
            session.ReviewDrop(source);
            session.ProposeOffset(.02, .01);
            Check(session.State == NativeDragState.Active, "read-only mouse-up review still permits explicit proposal revision before completion");
            Near(session.ReviewDrop(source).Proposed.X, Pose(source).X + .02, "new review uses revised current pointer pose");
        }
        private static void RepeatedReview()
        {
            var source = Free();
            var session = At(source, Bench(source));
            var a = session.ReviewDrop(source);
            var b = session.ReviewDrop(source);
            Check(a.Describe() == b.Describe(), "unchanged pointer and workspace produce stable complete drop review");
            Check(a.Authorize(source, NativeDropDecision.AcceptOrdinaryDrop).AfterFingerprint == b.Authorize(source, NativeDropDecision.AcceptOrdinaryDrop).AfterFingerprint,
                "unchanged review retains deterministic complete candidate fingerprint");
        }
        private static void UnchangedSource()
        {
            var source = DropFixture.Seated();
            var session = At(source, Bench(source));
            var review = session.ReviewDrop(source);
            Unchanged(source, () => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "gesture completion prepares only; external verified publication still required");
        }
    }
}
