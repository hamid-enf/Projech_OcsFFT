using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeSeatedRotationSessionTests
    {
        public static void Run()
        {
            AcceptedTerminalPreview();
            ActualPivotSurvives();
            PreparedPreviewMatchesReview();
            CancelRetainsSeats();
            SeatedHistory();
            BoardMotionInvalidates();
            RejectedAngleCanBeRevised();
            VisualLiftHasNoContactClaim();
        }
        private static LabProject Source() => TerminalFixture("led.red.generic", Math.PI);
        private static NativeRotationSession Session(LabProject source)
        {
            var session = new NativeRotationSession(source, Owner, NativeRotationPivot.SelectedTerminal, Pin(source));
            session.Propose(Math.PI);
            return session;
        }
        private static void AcceptedTerminalPreview()
        {
            var source = Source();
            var session = Session(source);
            Check(session.WasSeated, "actual terminal-pivot session remembers original seated board");
            Check(session.Review().ReadyForPreparation, "authored compatible terminal half-turn reviews as exact");
            Check(session.Review().Terminals.Count == 2, "compatible LED terminal preview reviews both anode and cathode");
            Stable(source, () => session.Review(), "compatible pivot review does not pre-adopt actual destination seats");
        }
        private static void ActualPivotSurvives()
        {
            var source = Source();
            var session = Session(source);
            var draft = session.Prepare(source);
            var next = draft.Candidate();
            Check(next.BreadboardSeats.TryGet(Pin(source), out var hole), "prepared terminal preview keeps named pivot actual contact");
            Check(hole.Equals(Contact(source)), "prepared pivot contact is original aperture, not neighboring snap");
            SameNets(source, next, Owner);
            Check(next.BreadboardSeats.Seats.Count(s => s.Pin.Owner == Owner) == 2, "prepared pivot turn has complete actual contact inventory");
        }
        private static void PreparedPreviewMatchesReview()
        {
            var source = Source();
            var session = Session(source);
            var review = session.Review();
            var draft = session.Prepare(source);
            Check(NativePoseGeometry.Same(review.Requested, draft.Requested), "review and prepared candidate use same frozen exact request");
            Check(NativePoseGeometry.Same(review.PlannerPose.Value, draft.Accepted), "review and authoritative insertion planner agree on destination pose");
            foreach(var terminal in review.Terminals)
                Check(draft.Candidate().BreadboardSeats.TryGet(terminal.Pin, out var hole) && hole.Equals(terminal.Hole.Value), "prepared actual contacts agree with exact preview terminal evidence");
        }
        private static void CancelRetainsSeats()
        {
            var source = Source();
            string saved = source.ToJson();
            var session = Session(source);
            session.PreviewSeats();
            session.Cancel();
            Check(source.ToJson() == saved, "cancelled actual pivot preview preserves exact full authoritative document");
            SameSeats(source, session.OriginalDocument(), Owner);
            Check(source.Breadboards.TryGetMount(Owner, out var board) && board == Board(source).Id, "cancelled pivot preview retains original native board mount");
        }
        private static void SeatedHistory()
        {
            var source = Source();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var session = Session(source);
            var draft = session.Prepare(source);
            journal.Apply(draft.Label, source, p => draft.Candidate(), workspace.Read, workspace.Publish).RequireAccepted();
            var accepted = workspace.Read();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, source, "seated pivot undo restores original terminal-hole map and pose");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, accepted, "seated pivot redo restores frozen destination contacts without new search");
        }
        private static void BoardMotionInvalidates()
        {
            var source = Source();
            var session = Session(source);
            var board = Board(source);
            var pose = board.Placement;
            pose.X += .01;
            board.SetPlacement(pose);
            Check(!session.Matches(source), "moving original board invalidates pivot preview baseline");
            Reject(() => session.Prepare(source), "stale board transform cannot accept old terminal-pivot world request");
            Near(Board(source).Placement.X, pose.X, "refused stale pivot keeps newer board position");
        }
        private static void RejectedAngleCanBeRevised()
        {
            var source = Source();
            var session = Session(source);
            session.Propose(.17);
            Check(!session.Review().ReadyForPreparation, "noncardinal seated pivot preview is explicitly incompatible");
            session.Propose(Math.PI);
            Check(session.Review().ReadyForPreparation, "user may revise active preview back to supported exact terminal angle");
            Check(session.Prepare(source).ChangesDocument, "revised compatible preview can prepare intended actual seated turn");
        }
        private static void VisualLiftHasNoContactClaim()
        {
            var source = Source();
            var session = Session(source);
            var seats = session.PreviewSeats();
            var pose = session.PreviewPlacements(.003)[Owner];
            for(int index = 0; index < 2; index++)
            {
                var lead = Lead(source, pose, index, seats: seats);
                Check(lead.Contact == NativeLeadContactDisplay.Free, "lifted rotating preview renders free exterior lead, not actual board contact");
                Check(!lead.Seat.HasValue, "lifted rotating preview never certifies saved aperture from baseline");
            }
            Check(source.BreadboardSeats.ContainsOwner(Owner), "visual detachment does not remove authoritative original seats");
        }
    }
}
