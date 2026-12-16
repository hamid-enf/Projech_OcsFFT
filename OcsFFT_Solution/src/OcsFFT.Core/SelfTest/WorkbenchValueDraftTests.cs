using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchValueDraftTests
    {
        public static void Run()
        {
            PrivatePreparation();
            DetachedOriginal();
            DetachedCandidate();
            ReplacementAliasing();
            ShapeName();
            ShapeUnits();
            ShapeSource();
            MissingOwner();
            MissingConfiguredValue();
            RetainedSubstitution();
            InvalidLabel();
            NullArguments();
            StaleReadback();
            ChangeInventory();
            PublishExact();
            NoOpValue();
            UnrelatedOwnerPreserved();
            IndependentDrafts();
            DiagnosticScope();
        }

        private static void PrivatePreparation()
        {
            var source = Native();
            string saved = source.ToJson();
            var draft = WorkbenchValueDraft.Prepare(source, Owner, Resistor(1234));
            Check(draft.Owner == Owner, "native draft owns explicit selection identity");
            Check(draft.ChangesDocument, "native draft recognizes coefficient delta");
            Check(draft.BeforeFingerprint != draft.AfterFingerprint, "native draft fingerprints identify distinct documents");
            Check(Value(draft.Candidate()).Primary.Typ == 1234, "native draft carries exact authored resistance");
            Check(source.ToJson() == saved, "native draft preparation does not mutate live value map");
            Check(draft.Matches(source), "native draft matches original authority");
            Check(LabProject.FromJson(draft.Candidate().ToJson()).Ok, "native value candidate strictly reopens");
        }

        private static void DetachedOriginal()
        {
            var source = Native();
            string saved = source.ToJson();
            var draft = WorkbenchValueDraft.Prepare(source, Owner, Resistor(1234));
            var original = draft.Original();
            original.Values.Set(Owner, Resistor(5678));
            Check(draft.Original().ToJson() == saved, "native draft original accessor returns detached maps");
            Check(source.ToJson() == saved, "native draft original accessor cannot alias source");
            Check(draft.Matches(source), "detached original mutation does not corrupt before fingerprint");
        }

        private static void DetachedCandidate()
        {
            var draft = WorkbenchValueDraft.Prepare(Native(), Owner, Resistor(1234));
            var candidate = draft.Candidate();
            string saved = candidate.ToJson();
            candidate.Values.Set(Owner, Resistor(9876));
            candidate.Placements.Set(Owner, new Placement(.3, .2, .1, 0));
            Check(draft.Candidate().ToJson() == saved, "native draft candidate accessor returns detached complete document");
            Check(Value(draft.Candidate()).Primary.Typ == 1234, "native draft private coefficient survives caller mutation");
        }

        private static void ReplacementAliasing()
        {
            var replacement = Resistor(1234);
            var draft = WorkbenchValueDraft.Prepare(Native(), Owner, replacement);
            replacement.Primary = ParameterSpec.Exact("R", "ohm", 9876, Evidence);
            Check(Value(draft.Candidate()).Primary.Typ == 1234, "mutable PartValue input is frozen at preparation time");
            Check(draft.Publication().MatchesAfter(draft.Candidate()), "input mutation cannot desynchronize publication snapshot");
        }

        private static void ShapeName()
        {
            var source = Native();
            string saved = source.ToJson();
            var incompatible = new PartValue(ParameterSpec.Exact("C", "ohm", 1, Evidence));
            Reject(() => WorkbenchValueDraft.Prepare(source, Owner, incompatible), "native draft rejects primary symbol substitution");
            Check(source.ToJson() == saved, "rejected symbol substitution leaves original document intact");
        }

        private static void ShapeUnits()
        {
            var source = Native();
            var incompatible = new PartValue(ParameterSpec.Exact("R", "F", 1, Evidence));
            Reject(() => WorkbenchValueDraft.Prepare(source, Owner, incompatible), "native draft rejects primary unit substitution");
            Check(Value(source).Primary.Unit == "ohm", "rejected units do not overwrite configured resistance");
        }

        private static void ShapeSource()
        {
            var source = Native();
            var incompatible = new PartValue(null, ParameterSpec.Exact("V", "V", 1, Evidence));
            Reject(() => WorkbenchValueDraft.Prepare(source, Owner, incompatible), "native draft cannot turn resistor into voltage source through ValueMap");
            var voltage = Native("source.dc.ideal");
            Reject(() => WorkbenchValueDraft.Prepare(voltage, Owner, Resistor(1)), "native draft cannot turn voltage source into resistor");
        }

        private static void MissingOwner()
        {
            var source = Native();
            Reject(() => WorkbenchValueDraft.Prepare(source, Other, Resistor(1)), "native draft requires existing selected owner");
            Check(source.Graph.Component(Other) == null, "value editing cannot create missing graph owner");
        }

        private static void MissingConfiguredValue()
        {
            var source = Native();
            source.Values.Remove(Owner);
            Reject(() => WorkbenchValueDraft.Prepare(source, Owner, Resistor(1)), "native draft does not invent prior configured value");
            Check(!source.Values.TryGet(Owner, out _), "missing-value refusal leaves absence explicit");
        }

        private static void RetainedSubstitution()
        {
            var source = Project(Primitive());
            Reject(() => WorkbenchValueDraft.Prepare(source, Owner, Resistor(1)), "native draft cannot replace retained construction with nominal value");
            Check(!source.Values.TryGet(Owner, out _), "retained refusal does not add nominal placeholder");
            Check(source.PhysicalParts.Require(Owner) != null, "retained refusal preserves original construction record");
        }

        private static void InvalidLabel()
        {
            foreach(string invalid in new[] {"", " ", new string('x', 301)})
                Reject(() => WorkbenchValueDraft.Prepare(Native(), Owner, Resistor(1), invalid), "native value history labels are bounded and nonempty");
        }

        private static void NullArguments()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchValueDraft.Prepare(null, Owner, Resistor(1)), "native draft requires original document");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchValueDraft.Prepare(Native(), Owner, null), "native draft requires replacement value");
            var draft = WorkbenchValueDraft.Prepare(Native(), Owner, Resistor(1));
            SelfTestHost.CheckThrows<ArgumentNullException>(() => draft.Matches(null), "native draft comparison requires authoritative document");
        }

        private static void StaleReadback()
        {
            var source = Native();
            var draft = WorkbenchValueDraft.Prepare(source, Owner, Resistor(1234));
            var current = ProjectPhysicalEdits.Copy(source);
            current.AmbientCelsius += 1;
            Check(!draft.Matches(current), "value draft detects unrelated document edit during modal editor");
            var workspace = new Workspace(current);
            var publisher = new ProjectDocumentPublisher();
            var receipt = publisher.Publish(draft.Publication(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "stale native value draft");
            Check(workspace.Publications == 0, "stale value editor cannot overwrite newer workspace");
            Equal(workspace.Current, current, "stale draft refusal preserves authoritative document");
        }

        private static void ChangeInventory()
        {
            var source = Native();
            var draft = WorkbenchValueDraft.Prepare(source, Owner, Resistor(1234));
            var changes = draft.InspectChanges();
            Check(changes.ChangedValueRecords.Contains(Owner.Value), "value draft inventory identifies exact edited owner");
            Check(changes.ChangedPlacements.Count == 0, "value draft has no placement delta");
            Check(!changes.LogicalGraphRecordsChanged, "value draft has no logical graph delta");
            Check(changes.AddedOwners.Count == 0 && changes.RemovedOwners.Count == 0, "value draft cannot add or remove owner");
            SameNets(source, draft.Candidate(), Owner);
            SameSeats(source, draft.Candidate(), Owner);
        }

        private static void PublishExact()
        {
            var workspace = new Workspace(Native());
            var draft = WorkbenchValueDraft.Prepare(workspace.Read(), Owner, Resistor(1234));
            var publisher = new ProjectDocumentPublisher();
            var receipt = publisher.Publish(draft.Publication(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.Applied, "native value draft exact publication");
            Equal(workspace.Current, draft.Candidate(), "published value document equals immutable candidate");
            Check(!draft.Matches(workspace.Current), "old value draft before guard no longer matches after publication");
        }

        private static void NoOpValue()
        {
            var source = Native();
            var draft = WorkbenchValueDraft.Prepare(source, Owner, Value(source));
            Check(!draft.ChangesDocument, "identical complete native value is no-op when no runtime state exists");
            Check(draft.BeforeFingerprint == draft.AfterFingerprint, "no-op value draft shares before/after digest");
        }

        private static void UnrelatedOwnerPreserved()
        {
            var source = MixedBodyFixture.AddNative(Native(), Other,
                new Placement(.3, .2, .03, 0), PartLibrary.Find(new ComponentDefinitionId("resistor.carbon-film")));
            var before = Value(source, Other).Primary.Typ;
            var draft = WorkbenchValueDraft.Prepare(source, Owner, Resistor(1234));
            Check(Value(draft.Candidate(), Other).Primary.Typ == before, "native value editor cannot retune unrelated owner");
            Check(draft.InspectChanges().ChangedValueRecords.Count == 1, "native value delta owns one value record");
        }

        private static void IndependentDrafts()
        {
            var source = Native();
            var first = WorkbenchValueDraft.Prepare(source, Owner, Resistor(1234));
            var second = WorkbenchValueDraft.Prepare(source, Owner, Resistor(5678));
            Check(first.BeforeFingerprint == second.BeforeFingerprint, "independent value drafts share exact reviewed baseline");
            Check(first.AfterFingerprint != second.AfterFingerprint, "independent value drafts retain distinct candidates");
            Check(Value(first.Candidate()).Primary.Typ == 1234, "second value draft does not modify first candidate");
        }

        private static void DiagnosticScope()
        {
            var draft = WorkbenchValueDraft.Prepare(Native(), Owner, Resistor(1234));
            Check(draft.Describe().Contains(Owner.Value), "value draft review includes stable owner identity");
            Check(draft.Describe().Contains("not recomputed"), "value draft review does not imply simulation acceptance");
            Check(draft.Describe() == draft.Describe(), "value draft review deterministic");
        }
    }
}
