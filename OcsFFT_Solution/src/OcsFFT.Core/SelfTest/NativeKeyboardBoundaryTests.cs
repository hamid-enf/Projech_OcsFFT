using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeKeyboardBoundaryTests
    {
        public static void Run()
        {
            PartialContacts();
            MissingPose();
            NoMutationOnFailure();
            FiniteBudgetEdges();
            SameStateAfterRepeatedInspection();
            DifferentSelections();
            NonPhysicalMarker();
            RenderFailureBeforeAdoption();
            MissingPublisherAdoption();
            PriorStateSurvivesNoOp();
            SignedOppositeMovement();
            CandidateOwnerInventory();
        }
        private static LabProject Source() => NativeKeyboardMotionTests.Centre();

        private static void PartialContacts()
        {
            var source = Source();
            var first = source.BreadboardSeats.Seats.First(s => s.Pin.Owner == Owner);
            source.BreadboardSeats.RemoveComponent(Owner);
            source.BreadboardSeats.Seat(first.Pin, first.Location);
            string saved = source.ToJson();
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, .00254, 0), "partially seated native package cannot guess a rigid complete contact pattern");
            Check(source.ToJson() == saved, "partial-contact refusal preserves original explicit partial state");
        }
        private static void MissingPose()
        {
            var source = Source();
            source.Placements.Remove(Owner);
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, .00254, 0), "native keyboard command refuses seated package with missing saved pose");
            Check(!source.Placements.TryGet(Owner, out _), "missing-pose refusal does not invent origin placement");
        }
        private static void NoMutationOnFailure()
        {
            var source = Source();
            string saved = source.ToJson();
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, double.NaN, 0), "invalid keyboard proposal fails before changing source");
            Check(source.ToJson() == saved, "invalid keyboard proposal preserves full source bytes");
            Reject(() => NativeKeyboardMotion.Prepare(source, Other, .00254, 0), "missing keyboard selection has no fallback owner");
            Check(source.ToJson() == saved, "missing keyboard selection retains original body and contacts");
        }
        private static void FiniteBudgetEdges()
        {
            var source = Source();
            string saved = source.ToJson();
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, -.00254 * 101, 0), "negative excessive keyboard travel is refused");
            Reject(() => NativeKeyboardMotion.Prepare(source, Owner, 0, .00254 * 101), "row excessive keyboard travel is refused");
            Check(source.ToJson() == saved, "out-of-budget row and column requests do not alter seating");
        }
        private static void SameStateAfterRepeatedInspection()
        {
            var source = Source();
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            string before = move.Original().ToJson();
            string after = move.Candidate().ToJson();
            for(int i = 0; i < 4; i++)
            {
                Check(move.Original().ToJson() == before, "keyboard original snapshot is stable across repeated review");
                Check(move.Candidate().ToJson() == after, "keyboard candidate snapshot is stable across repeated review");
                Check(move.Describe() == move.Describe(), "keyboard review diagnostic has no stateful rendering dependency");
            }
        }
        private static void DifferentSelections()
        {
            var source = Source();
            source = MixedBodyFixture.AddNative(source, Other, new Placement(.3, .2, .04, .5),
                PartLibrary.Find(new ComponentDefinitionId("resistor.carbon-film")));
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            var candidate = move.Candidate();
            Check(candidate.Placements.TryGet(Other, out var a) && source.Placements.TryGet(Other, out var b) && a.Equals(b), "native keyboard movement cannot move unrelated unseated selection");
            Check(Value(candidate, Other).Primary.Typ == Value(source, Other).Primary.Typ, "native keyboard movement cannot edit unrelated authored value");
            SameNets(source, candidate, Other);
        }
        private static void NonPhysicalMarker()
        {
            var source = Source();
            source = Reference(source, strip: 40, position: 4).After();
            var datum = new ComponentInstanceId("reference.one");
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            SameSeats(source, move.Candidate(), datum);
            SameNets(source, move.Candidate(), datum);
            Check(move.Candidate().Graph.Ground.Id == source.Graph.Ground.Id, "native body movement cannot replace datum ground identity");
        }
        private static void RenderFailureBeforeAdoption()
        {
            var workspace = new Workspace(Source());
            var before = workspace.Read();
            var move = NativeKeyboardMotion.Prepare(before, Owner, .00254, 0);
            var receipt = new ProjectDocumentPublisher().Publish(move.Publication(), workspace.Read, workspace.Publish,
                next => throw new ArgumentException("synthetic exterior preflight refusal"));
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "keyboard closed-package preflight failure");
            Check(workspace.Publications == 0, "preflight failure never adopts trial physical contacts");
            Equal(workspace.Current, before, "preflight failure retains exact original source");
        }
        private static void MissingPublisherAdoption()
        {
            var workspace = new Workspace(Source());
            var before = workspace.Read();
            var move = NativeKeyboardMotion.Prepare(before, Owner, .00254, 0);
            workspace.OnPublish = (next, call) => { if(call > 1) workspace.Current = ProjectPhysicalEdits.Copy(next); };
            var receipt = new ProjectDocumentPublisher().Publish(move.Publication(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "keyboard publisher returning without exact candidate adoption");
            Equal(workspace.Current, before, "missing adoption does not count as accepted keyboard movement");
        }
        private static void PriorStateSurvivesNoOp()
        {
            var source = Source();
            source.Scope.SetHold(true);
            var candidate = NativeKeyboardMotion.Prepare(source, Owner, 0, 0).Candidate();
            Check(source.Scope.Hold, "zero keyboard preparation does not mutate live nonserialized scope hold");
            Check(!NativeKeyboardMotion.Prepare(source, Owner, 0, 0).ChangesDocument, "scope hold is not misrepresented as a serialized movement delta");
            Equal(candidate, source, "zero keyboard request retains exact saved instrument configuration and wiring");
        }
        private static void SignedOppositeMovement()
        {
            var source = Source();
            var right = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            var left = NativeKeyboardMotion.Prepare(source, Owner, -.00254, 0);
            source.Placements.TryGet(Owner, out var centre);
            Near(right.Accepted.X - centre.X, centre.X - left.Accepted.X, "opposite native arrows use symmetric exact metric displacement");
            Check(right.Columns == -left.Columns, "opposite native arrows retain signed board column identity");
        }
        private static void CandidateOwnerInventory()
        {
            var source = Source();
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            var delta = ProjectDocumentChangeInventory.Inspect(source, move.Candidate());
            Check(delta.AddedOwners.Count == 0, "native movement adds no invisible adapter owner");
            Check(delta.RemovedOwners.Count == 0, "native movement removes no original component owner");
            Check(delta.ChangedPlacements.Count == 1 && delta.ChangedPlacements.Contains(Owner.Value), "native movement changes only selected graphical pose");
            Check(delta.ChangedValueRecords.Count == 0, "native movement changes no internal physical coefficients");
        }
    }
}
