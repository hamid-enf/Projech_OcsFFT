using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDragDropBoundaryTests
    {
        public static void Run()
        {
            WrongOwnerReview();
            WrongBaselineReview();
            ChangedPointer();
            ChangedAmbient();
            ChangedProbe();
            NullReview();
            InvalidConsent();
            ClosedPrepared();
            ClosedCancelled();
            FailedConsentCloses();
            MalformedReadback();
            ReviewStaleDoesNotPublish();
        }
        private static NativeDragSession Session(LabProject source)
        {
            var session = new NativeDragSession(source, Owner);
            session.ProposeOffset(.01, 0);
            return session;
        }
        private static void WrongOwnerReview()
        {
            var source = Free();
            source = MixedBodyFixture.AddNative(source, Other, new Placement(.3, .2, .03, 0));
            var session = Session(source);
            var review = NativeDropDraft.Prepare(source, Other, new Placement(.31, .2, .03, 0));
            Reject(() => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "one native gesture cannot adopt another owner's reviewed candidate");
            Check(session.State == NativeDragState.Refused, "owner mismatch closes refused gesture");
            Check(source.Graph.Component(Other) != null, "owner mismatch cannot remove unrelated package");
        }
        private static void WrongBaselineReview()
        {
            var source = Free();
            var session = Session(source);
            var different = ProjectPhysicalEdits.Copy(source);
            different.AmbientCelsius += 1;
            var review = NativeDropDraft.Prepare(different, Owner, session.Proposed);
            Reject(() => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "same owner and pointer do not authorize review from another whole-document baseline");
            Check(session.Failure.Contains("review"), "baseline mismatch retains meaningful review ownership diagnostic");
        }
        private static void ChangedPointer()
        {
            var source = Free();
            var session = Session(source);
            var review = session.ReviewDrop(source);
            session.ProposeOffset(.02, 0);
            Reject(() => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "old modal consent cannot follow a revised pointer proposal");
            Check(session.State == NativeDragState.Refused, "proposal mismatch closes gesture rather than silently rerunning nearest-fit planner");
        }
        private static void ChangedAmbient()
        {
            var source = Free();
            var session = Session(source);
            var review = session.ReviewDrop(source);
            source.AmbientCelsius += 1;
            Reject(() => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "ambient edit during confirmation invalidates frozen drop");
            Check(!session.Matches(source), "native gesture stale guard covers metadata as well as selected pose");
        }
        private static void ChangedProbe()
        {
            var source = Free();
            var session = Session(source);
            var review = session.ReviewDrop(source);
            source.Scope.Channel(1).Attach(true, WorkbenchCommandFixture.Hole(source));
            Reject(() => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "new instrument tip during confirmation invalidates drop baseline");
            Check(source.Scope.Channel(1).Tip.HasValue, "stale completion cannot overwrite newer instrument contact");
        }
        private static void NullReview()
        {
            var source = Free();
            var session = Session(source);
            Reject(() => session.CompleteDrop(null, source, NativeDropDecision.AcceptOrdinaryDrop), "missing mouse-up review cannot be guessed");
            Check(session.State == NativeDragState.Refused, "missing review ends refused completion");
        }
        private static void InvalidConsent()
        {
            var source = Free();
            var session = Session(source);
            var review = session.ReviewDrop(source);
            Reject(() => session.CompleteDrop(review, source, (NativeDropDecision)44), "undefined completion decision");
            Check(session.Failure.Length > 0, "undefined consent captures explicit refusal evidence");
        }
        private static void Closed(NativeDragSession session, NativeDropDraft review, LabProject source)
        {
            Invalid(() => session.ReviewDrop(source), "completed gesture cannot review another drop");
            Invalid(() => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "completed gesture cannot finish twice");
            Invalid(() => session.ProposeOffset(.03, 0), "completed gesture cannot alter pointer origin");
            Invalid(() => session.PreviewSeats(), "completed gesture cannot borrow another document's contacts");
        }
        private static void ClosedPrepared()
        {
            var source = Free();
            var session = Session(source);
            var review = session.ReviewDrop(source);
            session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop);
            Closed(session, review, source);
        }
        private static void ClosedCancelled()
        {
            var source = Free();
            var session = Session(source);
            var review = session.ReviewDrop(source);
            session.CompleteDrop(review, source, NativeDropDecision.KeepOriginal);
            Closed(session, review, source);
        }
        private static void FailedConsentCloses()
        {
            var source = Free("capacitor.ceramic.x7r");
            var target = Shunt(source);
            var pose = Pose(source);
            source.Placements.Set(Owner,new Placement(pose.X,pose.Y,target.Z,target.RotationRadians));
            var session = new NativeDragSession(source, Owner);
            session.ProposeOffset(target.X - pose.X, target.Y - pose.Y);
            var review = session.ReviewDrop(source);
            Reject(() => session.CompleteDrop(review, source, NativeDropDecision.AcceptOrdinaryDrop), "ordinary acceptance of intentional short gesture");
            Check(session.State == NativeDragState.Refused, "missing short confirmation consumes failed gesture");
            Closed(session, review, source);
        }
        private static void MalformedReadback()
        {
            var source = DropFixture.Seated();
            var session = new NativeDragSession(source, Owner);
            source.Placements.Remove(Owner);
            Check(!session.Matches(source), "malformed newer document is not frozen valid drag baseline");
            Reject(() => session.ReviewDrop(source), "invalid newer document cannot borrow older source for mouse-up review");
        }
        private static void ReviewStaleDoesNotPublish()
        {
            var source = Free();
            var session = Session(source);
            source.AmbientCelsius += 1;
            string saved = source.ToJson();
            Reject(() => session.ReviewDrop(source), "stale pre-confirmation mouse-up review");
            Check(source.ToJson() == saved, "stale review refusal cannot publish old pointer proposal");
            Check(session.State == NativeDragState.Active, "read-only review refusal leaves explicit cancellation available");
            session.Cancel();
            Check(session.State == NativeDragState.Cancelled, "stale review can be explicitly cancelled without publication");
        }
    }
}
