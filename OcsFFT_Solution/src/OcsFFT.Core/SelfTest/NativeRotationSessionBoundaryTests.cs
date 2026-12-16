using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeRotationSessionBoundaryTests
    {
        public static void Run()
        {
            Cancel();
            ClosedPrepared();
            StalePlacement();
            StaleValues();
            StaleInstrument();
            InvalidAngles();
            InvalidLift();
            FreeBoardReview();
            WrongPivot();
            Nulls();
            TerminalCopyIsolation();
            RefusedCommit();
            CancelIsNotUndo();
        }
        private static void Closed(NativeRotationSession session, string label)
        {
            Invalid(() => session.Propose(.2), label + " cannot propose another angle");
            Invalid(() => session.PreviewPlacements(), label + " cannot render another document");
            Invalid(() => session.PreviewSeats(), label + " cannot borrow next document contacts");
            Invalid(() => session.TerminalAxes(), label + " cannot expose active terminal preview");
            Invalid(() => session.Prepare(session.OriginalDocument()), label + " cannot prepare twice");
            Invalid(() => session.Cancel(), label + " cannot transition twice");
        }
        private static void Cancel()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.9);
            session.Cancel();
            Check(session.State == NativeRotationState.Cancelled, "cancel closes rotation gesture");
            Check(session.Failure == null, "user cancellation is not labelled mechanical failure");
            Equal(session.OriginalDocument(), source, "cancel retains original independent baseline");
            Closed(session, "cancelled session");
        }
        private static void ClosedPrepared()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.4);
            session.Prepare(source);
            Closed(session, "prepared session");
        }
        private static void StalePlacement()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.4);
            source.Placements.Set(Owner, new Placement(.25, .1, .03, .3));
            string saved = source.ToJson();
            Reject(() => session.Prepare(source), "rotation commit against stale owner placement");
            Check(session.State == NativeRotationState.Refused, "stale commit closes gesture as refused");
            Check(session.Failure.Contains("changed"), "stale refusal tells user to restart gesture");
            Check(source.ToJson() == saved, "stale refusal never overwrites newer authoritative pose");
            Closed(session, "stale refused session");
        }
        private static void StaleValues()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            source.Values.Remove(Owner);
            Check(!session.Matches(source), "missing configured value invalidates frozen rotation before-state");
            Reject(() => session.Prepare(source), "value edit during rotation");
            Check(!source.Values.TryGet(Owner, out _), "stale rotation does not restore an intentionally edited value map");
        }
        private static void StaleInstrument()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            source.Scope.Channel(1).Attach(true, Hole(source));
            Check(!session.Matches(source), "instrument contact mutation invalidates prepared workspace identity");
            Reject(() => session.Prepare(source), "scope contact changed during rotation");
            Check(source.Scope.Channel(1).Tip.HasValue, "stale refusal preserves newer scope probe contact");
        }
        private static void InvalidAngles()
        {
            var session = new NativeRotationSession(Native(), Owner);
            session.Propose(.3);
            var previous = session.Proposed;
            Reject(() => session.Propose(double.NaN), "NaN preview angle");
            Reject(() => session.Propose(double.PositiveInfinity), "infinite preview angle");
            Reject(() => session.Propose(2 * Math.PI + .01), "positive preview exceeds one turn");
            Reject(() => session.Propose(-2 * Math.PI - .01), "negative preview exceeds one turn");
            Check(session.State == NativeRotationState.Active, "invalid pointer sample does not consume active session");
            Check(NativePoseGeometry.Same(previous, session.Proposed), "invalid pointer samples retain last valid proposal");
            Near(session.Radians, .3, "invalid angle does not update recorded absolute request");
        }
        private static void InvalidLift()
        {
            var session = new NativeRotationSession(Native(), Owner);
            Reject(() => session.PreviewPlacements(double.NaN), "NaN visual lift");
            Reject(() => session.PreviewPlacements(-.001), "negative visual lift");
            Reject(() => session.PreviewPlacements(.021), "excessive visual lift");
            Near(session.PreviewPlacements(0)[Owner].Z, session.Original.Z, "zero visual lift is supported");
            Near(session.PreviewPlacements(.02)[Owner].Z, session.Original.Z + .02, "maximum supported visual lift is bounded");
        }
        private static void FreeBoardReview()
        {
            var session = new NativeRotationSession(Native(), Owner);
            Invalid(() => session.Review(), "unseated preview cannot guess an original board");
            Check(session.State == NativeRotationState.Active, "missing original board review is recoverable by normal bench prepare");
            Check(session.Prepare(session.OriginalDocument()).Matches(session.OriginalDocument()), "free preview still supports explicit bench preparation");
        }
        private static void WrongPivot()
        {
            var source = Native();
            Reject(() => new NativeRotationSession(source, Owner, NativeRotationPivot.SelectedTerminal), "preview pivot selection is mandatory");
            Reject(() => new NativeRotationSession(source, Owner, NativeRotationPivot.SelectedTerminal, PinId.Of(Other, "1")), "preview cannot pivot around another owner");
            Reject(() => new NativeRotationSession(source, Owner, (NativeRotationPivot)88), "unknown preview pivot policy");
        }
        private static void Nulls()
        {
            Reject(() => new NativeRotationSession(null, Owner), "null preview source");
            var session = new NativeRotationSession(Native(), Owner);
            Reject(() => session.Matches(null), "null authoritative readback");
            Reject(() => session.Prepare(null), "null commit authoritative document");
            Check(session.State == NativeRotationState.Refused, "invalid commit document consumes failed gesture");
        }
        private static void TerminalCopyIsolation()
        {
            var session = new NativeRotationSession(Native(), Owner);
            var axes = session.TerminalAxes();
            session.Propose(.7);
            var rotated = session.TerminalAxes();
            Check(Math.Abs(axes[0].X - rotated[0].X) > 1e-8 || Math.Abs(axes[0].Y - rotated[0].Y) > 1e-8,
                "earlier terminal preview is detached from later angle changes");
            Check(axes.Count == rotated.Count, "angle revisions never truncate named terminal inventory");
        }
        private static void RefusedCommit()
        {
            var source = NativeReviewFixture.Seated();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.17);
            string saved = source.ToJson();
            Reject(() => session.Prepare(source), "nonlattice seated preview cannot silently snap on commit");
            Check(session.State == NativeRotationState.Refused, "mechanically refused commit closes gesture");
            Check(session.Failure.Length > 0, "mechanical refusal retains explicit diagnostic");
            Check(source.ToJson() == saved, "mechanical refusal preserves original seated body");
            Closed(session, "mechanically refused session");
        }
        private static void CancelIsNotUndo()
        {
            var source = Native();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.8);
            session.Cancel();
            Check(journal.UndoCount == 0 && journal.RedoCount == 0, "visual-only cancel adds no document history entry");
            Equal(workspace.Current, source, "visual-only cancel cannot publish an undo candidate");
        }
    }
}
