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
    internal static class NativeRotationSessionTests
    {
        public static void Run()
        {
            InitialState();
            AbsoluteAngles();
            ProposalDoesNotPublish();
            RenderLiftOnly();
            PreviewIsolation();
            ContactIsolation();
            TerminalAxes();
            TerminalPivot();
            CommitDraft();
            CommitNoOp();
            WholeTurn();
            SnapshotAccess();
            BoardReview();
        }
        private static void InitialState()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            Check(session.Owner == Owner, "rotation session owns explicit native component");
            Check(session.State == NativeRotationState.Active, "rotation preview starts active");
            Check(!session.WasSeated, "bench session does not claim original board");
            Check(session.PivotKind == NativeRotationPivot.BodyCentre && session.PivotPin.IsEmpty, "default preview is body-centred");
            Check(NativePoseGeometry.Same(session.Original, Pose(source)), "preview records authoritative original pose");
            Check(NativePoseGeometry.Same(session.Proposed, session.Original), "preview starts with zero displacement");
            Near(session.Radians, 0, "initial preview has no accumulated turn");
            Check(session.Failure == null, "new preview has no fabricated failure");
        }
        private static void AbsoluteAngles()
        {
            var session = new NativeRotationSession(Native(), Owner);
            var first = session.Propose(.2);
            var second = session.Propose(.4);
            Near(first.RotationRadians, session.Original.RotationRadians + .2, "first angle is relative to original");
            Near(second.RotationRadians, session.Original.RotationRadians + .4, "second angle is not cumulatively added to previous preview");
            for(int i = 0; i < 10; i++) session.Propose(.4);
            Check(NativePoseGeometry.Same(second, session.Proposed), "repeated identical pointer angle does not drift pose");
            session.Propose(0);
            Check(NativePoseGeometry.Same(session.Original, session.Proposed), "zero absolute angle restores preview to original");
        }
        private static void ProposalDoesNotPublish()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            Stable(source, () => session.Propose(.5), "pointer turn leaves authoritative source byte-identical");
            Stable(source, () => session.PreviewPlacements(), "preview placement extraction cannot publish document");
            Stable(source, () => session.PreviewSeats(), "preview seat extraction cannot unseat authoritative owner");
        }
        private static void RenderLiftOnly()
        {
            var session = new NativeRotationSession(Native(), Owner);
            session.Propose(.5);
            var rendered = session.PreviewPlacements(.004)[Owner];
            Near(rendered.Z, session.Original.Z + .004, "render-only lift is explicit");
            Near(session.Proposed.Z, session.Original.Z, "physical proposal never contains hover lift");
            Near(rendered.X, session.Proposed.X, "render-only lift retains exact requested x");
            Near(rendered.RotationRadians, session.Proposed.RotationRadians, "render-only lift retains exact requested heading");
            var draft = session.Prepare(session.OriginalDocument());
            Near(draft.Accepted.Z, session.Original.Z, "prepared candidate never serializes render-only lift");
        }
        private static void PreviewIsolation()
        {
            var session = new NativeRotationSession(Native(), Owner);
            session.Propose(.4);
            var map = session.PreviewPlacements();
            map[Owner] = new Placement(.4, .3, .05, 1);
            var again = session.PreviewPlacements();
            Near(again[Owner].X, session.Proposed.X, "caller cannot edit next preview through prior map");
            Near(again[Owner].RotationRadians, session.Proposed.RotationRadians, "preview heading backing is private");
            Check(again.Count == map.Count, "preview extraction returns complete document placement inventory");
        }
        private static void ContactIsolation()
        {
            var source = NativeReviewFixture.Seated();
            var session = new NativeRotationSession(source, Owner);
            var preview = session.PreviewSeats();
            Check(!preview.ContainsOwner(Owner), "rotating preview has no certified selected-owner copper contacts");
            Check(source.BreadboardSeats.ContainsOwner(Owner), "preview does not detach source seats before commit");
            preview.Seat(Pin(source), Contact(source));
            Check(!session.PreviewSeats().ContainsOwner(Owner), "preview contact map does not alias next extraction");
            Check(session.WasSeated, "original seated identity remains known despite detached display");
        }
        private static void TerminalAxes()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.8);
            var points = session.TerminalAxes();
            Check(points.Count == source.Graph.Component(Owner).Pins.Count, "preview includes every terminal axis");
            for(int index = 0; index < points.Count; index++)
            {
                var expected = NativePoseGeometry.Terminal(session.Proposed, Footprint(source), index, points.Count);
                Near(points[index].X, expected.X, "preview terminal axis x derives from rigid proposal");
                Near(points[index].Y, expected.Y, "preview terminal axis y derives from rigid proposal");
                Near(points[index].Z, expected.Z, "preview terminal axis z excludes temporary hover");
            }
            Check(!(points is ExteriorPoint[]), "preview terminal list cannot expose mutable array");
        }
        private static void TerminalPivot()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner, NativeRotationPivot.SelectedTerminal, Pin(source));
            var before = session.TerminalAxes()[0];
            session.Propose(-.9);
            var after = session.TerminalAxes()[0];
            Near(before.X, after.X, "terminal preview pivot holds exact first-terminal x");
            Near(before.Y, after.Y, "terminal preview pivot holds exact first-terminal y");
            Check(session.PivotPin == Pin(source), "session pivot evidence retains named selected pin");
            var draft = session.Prepare(source);
            Check(draft.PivotKind == NativeRotationPivot.SelectedTerminal, "session prepares selected-terminal rotation, not centre substitution");
        }
        private static void CommitDraft()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.3);
            var draft = session.Prepare(source);
            Check(session.State == NativeRotationState.Prepared, "successful preparation closes preview gesture");
            Check(draft.ChangesDocument, "nonzero accepted preview creates explicit document draft");
            Check(draft.Matches(source), "prepared rotation retains frozen expected-before guard");
            Check(NativePoseGeometry.Same(draft.Accepted, session.Proposed), "commit cannot substitute other pose for preview");
            Equal(draft.Original(), source, "prepared preview original is authoritative source");
        }
        private static void CommitNoOp()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            var draft = session.Prepare(source);
            Check(!draft.ChangesDocument, "untouched preview prepares explicit no-op");
            Check(session.State == NativeRotationState.Prepared, "no-op still closes one gesture");
            Equal(draft.Candidate(), source, "no-op preview candidate preserves full source");
        }
        private static void WholeTurn()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(2 * Math.PI);
            Check(NativePoseGeometry.Same(session.Proposed, session.Original), "whole-turn preview returns exactly original pose");
            Check(!session.Prepare(source).ChangesDocument, "whole-turn preview does not add redundant history");
        }
        private static void SnapshotAccess()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            var original = session.OriginalDocument();
            original.Values.Remove(Owner);
            Equal(session.OriginalDocument(), source, "preview source accessor is detached from retained baseline");
            source.Placements.Set(Owner, new Placement(.4, .3, .02, .1));
            Check(!session.Matches(source), "source changes after construction are detected");
            Check(session.OriginalDocument().Values.TryGet(Owner, out _), "source mutation does not affect retained values");
        }
        private static void BoardReview()
        {
            var source = NativeReviewFixture.Seated();
            var session = new NativeRotationSession(source, Owner);
            var review = session.Review();
            Check(review.ReadyForPreparation, "unchanged seated preview reviews as exact original pose");
            session.Propose(.1);
            Check(!session.Review().ReadyForPreparation, "noncardinal preview gets explicit incompatible terminal review");
            Check(session.State == NativeRotationState.Active, "review refusal alone does not finish gesture; user may adjust angle");
            session.Propose(0);
            Check(session.Review().ReadyForPreparation, "revised angle can return to compatible actual pose");
        }
    }
}
