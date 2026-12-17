using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DropReviewIntegrityTests
    {
        public static void Run()
        {
            DeterministicReview();
            NumericalNoTravel();
            HeadingWrapNoTravel();
            HalfTurnIsNotNoTravel();
            TextBudget();
            TerminalEvidenceIsProposal();
            RefusalCannotMasqueradeReady();
            MetadataSnapshot();
            RepeatedAuthorization();
            NoHiddenCancellationRepair();
            DatumReport();
            WholeDocumentGuard();
            MalformedNewerReadback();
            TerminalInventoryChanged();
            ConfirmationFingerprintStable();
        }
        private static void DeterministicReview()
        {
            var source = Free();
            var target = Destination(source);
            var a = NativeDropDraft.Prepare(source, Owner, target);
            var b = NativeDropDraft.Prepare(source, Owner, target);
            Check(a.Describe() == b.Describe(), "same source and pointer produce stable complete drop summary");
            Check(Accept(a, source).AfterFingerprint == Accept(b, source).AfterFingerprint, "same-source ordinary drop review freezes same candidate fingerprint");
            Check(a.TerminalContacts.Select(c => c.Pin).SequenceEqual(b.TerminalContacts.Select(c => c.Pin)), "deterministic reviews retain identical terminal ordering");
        }
        private static void NumericalNoTravel()
        {
            var source = DropFixture.Seated();
            var pose = Pose(source);
            pose.X += NativePoseGeometry.PositionTolerance / 2;
            var draft = NativeDropDraft.Prepare(source, Owner, pose);
            Is(draft, NativeDropOutcome.NoChange, "sub-tolerance mouse-up roundoff");
            Check(!draft.ChangesDocument, "sub-tolerance release cannot churn physical history");
            Check(NativePoseGeometry.Same(draft.Destination.Value, Pose(source)), "roundoff release retains saved original pose rather than serializing noise");
            SameSeats(source, Accept(draft, source).After(), Owner);
        }
        private static void HeadingWrapNoTravel()
        {
            var source = Free();
            var pose = Pose(source);
            pose.RotationRadians += 2 * Math.PI;
            var draft = NativeDropDraft.Prepare(source, Owner, pose);
            Is(draft, NativeDropOutcome.NoChange, "equivalent wrapped native heading");
            Check(!draft.ChangesDocument, "equivalent heading wrap does not create artificial drag edit");
            PublicationFixture.Equal(Accept(draft, source).After(), source, "equivalent heading wrap preserves canonical original document");
        }
        private static void HalfTurnIsNotNoTravel()
        {
            var source = Free();
            var pose = Pose(source);
            pose.RotationRadians += Math.PI;
            var draft = NativeDropDraft.Prepare(source, Owner, pose);
            Is(draft, NativeDropOutcome.FreeBench, "opposite named-terminal orientation is an actual pose change");
            Check(draft.ChangesDocument, "sine-zero half-turn cannot be mistaken for unchanged release");
            Check(!NativePoseGeometry.Same(Pose(source), draft.Destination.Value), "half-turn review preserves actual opposite heading");
        }
        private static void TextBudget()
        {
            var source = Free("potentiometer.rotary.educational");
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            string shortText = draft.Describe(1);
            string fullText = draft.Describe(64);
            Check(fullText.Length > shortText.Length, "larger summary budget exposes additional real terminal evidence");
            Check(shortText.Contains("omitted") && !fullText.Contains("omitted"), "terminal omission notice matches actual summary truncation");
            Reject(() => draft.Describe(-1), "negative drop summary budget");
            Check(draft.Contacts.Count == 3, "text budget never alters frozen actual target count");
        }
        private static void TerminalEvidenceIsProposal()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Check(draft.TerminalContacts.Count == 2, "review can expose complete proposed contact evidence before adoption");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "proposed contact evidence does not imply live physical seats");
            Check(draft.Describe().Contains("proposed terminal inventory"), "review text distinguishes proposal from authoritative contact inventory");
            Check(draft.Describe().Contains("confirmation never mutate"), "review text distinguishes decision from publication");
        }
        private static void RefusalCannotMasqueradeReady()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, new Placement(.6, .2, .03, 0));
            Check(draft.Outcome == NativeDropOutcome.Refused && !draft.Prepared, "refused bench geometry has no hidden ready candidate");
            Check(!draft.ChangesDocument, "refusal cannot advertise unpublished changes as adopted document");
            Reject(() => Accept(draft, source), "refused candidate has no ordinary publication permission");
            Check(draft.Describe().Contains("Refused"), "report includes explicit typed refusal outcome");
        }
        private static void MetadataSnapshot()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            double savedAmbient = draft.Original().AmbientCelsius;
            source.AmbientCelsius += 3;
            Near(draft.Original().AmbientCelsius, savedAmbient, "private drop original snapshot is detached from later ambient edits");
            Check(!draft.Matches(source), "later metadata edits invalidate frozen consent identity");
            Check(draft.Describe() == draft.Describe(), "frozen summary is not regenerated from live source metadata");
        }
        private static void RepeatedAuthorization()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            var a = Accept(draft, source);
            var b = Accept(draft, source);
            Check(a.AfterFingerprint == b.AfterFingerprint && a.BeforeFingerprint == b.BeforeFingerprint, "authorization is deterministic detached plan creation, not repeated mutation");
            Check(!draft.Matches(a.After()), "old before-state does not match newly accepted changed document");
            Reject(() => Accept(draft, a.After()), "same frozen review cannot be reapplied over its changed candidate as if original workspace");
        }
        private static void NoHiddenCancellationRepair()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            var cancelled = draft.Authorize(source, NativeDropDecision.KeepOriginal);
            Check(!cancelled.ChangesDocument, "cancellation is actual identity plan, not a compensating physical repair");
            Check(cancelled.InspectChanges().ChangedValueRecords.Count == 0, "cancellation cannot retune component values");
            Check(!cancelled.InspectChanges().LogicalGraphRecordsChanged, "cancellation cannot silently reconnect named nets");
        }
        private static void DatumReport()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            string report = draft.Describe();
            Check(report.Contains(DatumOwner.Value) && report.Contains(Board(source).Id.Value), "datum report identifies explicit owner and actual target board");
            Check(report.Contains("named reference net unchanged"), "datum report distinguishes physical contact move from ideal-net reassignment");
            Check(report.Contains("Camera"), "datum report states camera is outside document-edit scope");
        }
        private static void WholeDocumentGuard()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            var unrelated = new ComponentInstanceId("drop.unrelated.overlay");
            var newer = MixedBodyFixture.AddNative(source, unrelated, new Placement(.35, .2, .03, 0));
            Check(!draft.Matches(newer), "adding unrelated authoring object invalidates frozen whole-document review");
            Reject(() => Accept(draft, newer), "old review cannot erase newly added scene owner");
            Check(newer.Graph.Component(unrelated) != null, "stale confirmation refusal preserves newly added object");
        }
        private static void MalformedNewerReadback()
        {
            var source = DropFixture.Seated();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            source.Placements.Remove(Owner);
            Check(!draft.Matches(source), "invalid newer document is not silently repaired by old complete drop baseline");
            Reject(() => Accept(draft, source), "invalid newer source cannot authorize older complete candidate");
            Check(!source.Placements.TryGet(Owner, out _), "stale invalid-source refusal never inserts a guessed original pose");
        }
        private static void TerminalInventoryChanged()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Bench(source));
            var original=source.Graph.Component(Owner).Pins;
            var nets=original.Select(pin=>source.Graph.NetOf(PinId.Of(Owner,pin.Name))).ToArray();
            foreach(var pin in original) source.Graph.Disconnect(PinId.Of(Owner,pin.Name));
            source.Graph.SetPins(Owner, new[] {
                new PinDefinition("new.left", PinElectricalType.Passive, 1),
                new PinDefinition("new.right", PinElectricalType.Passive, 2)
            });
            source.Graph.Connect(PinId.Of(Owner,"new.left"),nets[0]);
            source.Graph.Connect(PinId.Of(Owner,"new.right"),nets[1]);
            Check(!draft.Matches(source), "same owner and body pose with renamed terminals is a different consent baseline");
            Reject(() => Accept(draft, source), "old terminal evidence cannot overwrite replacement pin inventory");
            Check(source.Graph.Component(Owner).Pins[0].Name == "new.left", "refused old confirmation retains newer named terminals");
        }
        private static void ConfirmationFingerprintStable()
        {
            var source = Free("capacitor.ceramic.x7r");
            var draft = NativeDropDraft.Prepare(source, Owner, Shunt(source));
            var first = draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt);
            var second = draft.Authorize(source, NativeDropDecision.ConfirmIntentionalShunt);
            Check(first.AfterFingerprint == second.AfterFingerprint, "repeated exact consent preparation never reruns a different short destination");
            Check(first.BeforeFingerprint == second.BeforeFingerprint, "repeated exact consent stays bound to identical whole-document origin");
            Check(draft.TerminalContacts.Count == 2, "repeated confirmation preparation cannot consume or duplicate terminal evidence");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "repeated confirmation preparation still cannot publish without external adoption");
        }
    }
}
