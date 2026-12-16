using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropDraftTests
    {
        public static void Run()
        {
            FreeMove();
            NativeInsertion();
            SeatedMove();
            DetachToBench();
            FreeNoOp();
            SeatedNoOp();
            NoSourceMutation();
            DetachedOriginal();
            FrozenDestination();
            BoundedDescription();
            NoCandidateEscape();
        }
        private static void FreeMove()
        {
            var source = Free();
            var pose = Bench(source);
            var draft = NativeDropDraft.Prepare(source, Owner, pose);
            Is(draft, NativeDropOutcome.FreeBench, "clear off-board drop");
            Check(draft.Prepared && draft.ChangesDocument, "bench drop holds complete changed document");
            Check(draft.Board.IsEmpty && draft.Contacts.Count == 0, "bench drop does not fabricate board destination");
            Check(NativePoseGeometry.Same(draft.Destination.Value, pose), "bench destination remains exact pointer proposal");
            var candidate = Accept(draft, source).After();
            Check(NativePoseGeometry.Same(Pose(candidate), pose), "authorized bench drop retains requested rigid pose");
            SameNets(source, candidate, Owner);
        }
        private static void NativeInsertion()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Is(draft, NativeDropOutcome.SeatOnBoard, "compatible mouse drop");
            Check(draft.Prepared && draft.InsertionEvidence.Ready, "native drop backed by original private insertion preparation");
            Check(draft.Board == Board(source).Id && draft.Contacts.Count == 2, "native drop freezes complete actual board target inventory");
            var candidate = Accept(draft, source).After();
            Check(candidate.BreadboardSeats.ContainsOwner(Owner), "authorized insertion contains actual native seats");
            Check(candidate.Breadboards.TryGetMount(Owner, out var board) && board == draft.Board, "authorized insertion keeps planned board mount");
            Check(!candidate.PhysicalParts.TryGet(Owner, out _), "compatible native insertion does not fabricate carrier");
        }
        private static void SeatedMove()
        {
            var source = DropFixture.Seated();
            var next = Next(source);
            var draft = NativeDropDraft.Prepare(source, Owner, next);
            Is(draft, NativeDropOutcome.SeatOnBoard, "fully seated exact column drop");
            Check(draft.OriginalContactCount == 2, "reseat review retains original complete contact count");
            Check(draft.TerminalContacts.All(c => c.OriginalHole.HasValue), "reseat evidence retains original aperture of every named lead");
            var candidate = Accept(draft, source).After();
            Check(NativePoseGeometry.Same(Pose(candidate), next), "seated drop adopts exact known compatible target");
            SameNets(source, candidate, Owner);
        }
        private static void DetachToBench()
        {
            var source = DropFixture.Seated();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            Is(draft, NativeDropOutcome.FreeBench, "seated package bench detachment");
            Check(draft.OriginalContactCount == 2 && draft.Contacts.Count == 0, "bench review exposes removal of original contacts without inventing target holes");
            var next = Accept(draft, source).After();
            Check(!next.BreadboardSeats.ContainsOwner(Owner), "bench authorization detaches selected actual contacts");
            Check(!next.Breadboards.TryGetMount(Owner, out _), "bench authorization detaches selected mount");
            SameNets(source, next, Owner);
        }
        private static void FreeNoOp()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Pose(source));
            Is(draft, NativeDropOutcome.NoChange, "no-travel free release");
            Check(!draft.ChangesDocument && draft.Prepared, "no-travel release is an explicit complete no-op plan");
            PublicationFixture.Equal(Accept(draft, source).After(), source, "no-travel free release retains full document");
            Check(draft.OriginalContactCount == 0 && draft.TerminalContacts.Count == 0, "free no-op never invents contact evidence");
        }
        private static void SeatedNoOp()
        {
            var source = DropFixture.Seated();
            var draft = NativeDropDraft.Prepare(source, Owner, Pose(source));
            Is(draft, NativeDropOutcome.NoChange, "no-travel seated release");
            Check(draft.OriginalContactCount == 2 && draft.TerminalContacts.Count == 2, "no-op preserves original complete named contact evidence");
            Check(draft.TerminalContacts.All(c => c.RetainsOriginalAperture), "no-op cannot reorder original apertures");
            SameSeats(source, Accept(draft, source).After(), Owner);
        }
        private static void NoSourceMutation()
        {
            var source = Free();
            Unchanged(source, () => NativeDropDraft.Prepare(source, Owner, Destination(source)), "drop review never pre-adopts source contacts");
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            Unchanged(source, () => Accept(draft, source), "ordinary authorization never invokes external publisher");
        }
        private static void DetachedOriginal()
        {
            var source = DropFixture.Seated();
            var draft = NativeDropDraft.Prepare(source, Owner, Next(source));
            var original = draft.Original();
            original.BreadboardSeats.RemoveComponent(Owner);
            original.Values.Remove(Owner);
            PublicationFixture.Equal(draft.Original(), source, "drop baseline accessor cannot alias frozen whole document");
            Check(draft.Matches(source), "baseline accessor mutation cannot invalidate real original identity");
        }
        private static void FrozenDestination()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            var candidate = Accept(draft, source).After();
            candidate.Placements.Remove(Owner);
            candidate.BreadboardSeats.RemoveComponent(Owner);
            var next = Accept(draft, source).After();
            Check(next.Placements.TryGet(Owner, out _), "authorized endpoint access cannot corrupt private frozen destination");
            Check(next.BreadboardSeats.ContainsOwner(Owner), "authorized endpoint access cannot corrupt frozen contacts");
        }
        private static void BoundedDescription()
        {
            var source = Seated("potentiometer.rotary.educational");
            var draft = NativeDropDraft.Prepare(source, Owner, Next(source));
            string text = draft.Describe(1);
            Check(text.Contains("omitted"), "summary reports omitted terminal evidence honestly");
            Check(draft.TerminalContacts.Count == 3, "short textual report never truncates frozen complete target inventory");
            Check(text.Contains("Verified publication"), "drop report does not imply review applied the document");
            Reject(() => draft.Describe(0), "empty drop report terminal budget");
            Reject(() => draft.Describe(65), "unbounded drop report terminal budget");
        }
        private static void NoCandidateEscape()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = NativeDropDraft.Prepare(source, Owner, Shunt(source));
            Reject(() => Accept(draft, source), "ordinary acceptance cannot expose intentional short candidate");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "failed ordinary acceptance never inserts one lead partially");
            Check(draft.RequiresShuntConfirmation, "failed consent attempt does not change frozen review meaning");
        }
    }
}
