using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativePlacementContinuationTests
    {
        public static void Run()
        {
            SearchEvidence();
            CancelledAddition();
            AttemptLimitedAddition();
            SourceRetainedOnCancellation();
            RetainedObstacleContinuation();
            UnknownBodyPolicy();
            CandidateIsDetached();
            FinalPlanReopens();
            SelectedBoardOnly();
            ExistingReferenceOccupation();
            SequentialKnownBodies();
            CancelledNoHistory();
            PublicationRecovery();
            ReviewCounters();
            OpaqueSkinDoesNotBypassClearance();
        }
        private static PartTemplate Template() => PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
        private static WorkbenchNativePlacement Prepare(LabProject source,
            PlacementSearchOptions options = null, Func<bool> cancelled = null)
        {
            var template = Template();
            return WorkbenchNativePlacement.Prepare(source, template, template.NewValue(),
                BreadboardWorkspace.MainBoardId, Owner, "R1", options, cancelled);
        }

        private static void SearchEvidence()
        {
            var prepared = Prepare(new LabProject());
            Check(prepared.Ready, "native authoring still stages ordinary empty-board addition");
            Check(prepared.SearchReport != null && prepared.SearchReport.Found, "native authoring exposes its complete bounded search report");
            Check(prepared.ClearanceReviews == prepared.SearchReport.BodyReviews, "native authoring counter matches bounded-search review inventory");
            Check(prepared.BodyRefusals == prepared.SearchReport.BodyRefusals, "native authoring refusal counter matches bounded-search report");
            Check(!prepared.SearchBudgetExhausted, "ordinary native authoring does not misreport exhausted budget");
        }

        private static void CancelledAddition()
        {
            var prepared = Prepare(new LabProject(), cancelled: () => true);
            Check(!prepared.Ready, "pre-cancelled native addition has no ready candidate");
            Check(prepared.SearchReport.Outcome == PlacementSearchOutcome.Cancelled, "cancelled native addition preserves exact search stop reason");
            Check(prepared.ClearanceReviews == 0, "cancelled addition performs no body review");
            SelfTestHost.CheckThrows<InvalidOperationException>(() => prepared.Candidate(), "cancelled native addition exposes no partial owner");
        }

        private static void AttemptLimitedAddition()
        {
            var source = new LabProject();
            var seed=Prepare(source);
            Check(seed.Ready,"attempt-limit fixture first resolves an actual candidate");
            source=MixedBodyFixture.AddNative(source,Other,seed.SearchReport.Plan().Placement,Template());
            var prepared = Prepare(source, new PlacementSearchOptions(1, 1));
            Check(!prepared.Ready, "occupied first candidate does not create a false accepted native addition");
            Check(prepared.SearchBudgetExhausted, "attempt-limited native authoring explicitly reports exhausted budget");
            Check(prepared.Result.Detail.Contains("AttemptBudgetExhausted"), "attempt-limited refusal names stop condition rather than claiming physical no-fit");
        }

        private static void SourceRetainedOnCancellation()
        {
            var source = ProjectPhysicalEdits.Add(new LabProject(), Other, Primitive(), new Placement(.2, .1, .03, 0), "R2");
            string saved = source.ToJson();
            var prepared = Prepare(source, cancelled: () => true);
            Check(prepared.SearchReport.Outcome == PlacementSearchOutcome.Cancelled, "retained-obstacle fixture actually exercises cancellation rather than duplicate owner refusal");
            Check(source.ToJson() == saved, "cancelled addition never leaves partial graph owner, value or pose in source");
            Check(source.Graph.Component(Other) != null, "cancelled authoring preserves original retained owner");
            Check(source.PhysicalParts.Require(Other) != null, "cancelled authoring cannot erase retained construction");
        }

        private static void RetainedObstacleContinuation()
        {
            var first = Prepare(new LabProject());
            var pose = first.Placement;
            var source = ProjectPhysicalEdits.Add(new LabProject(), Other, Primitive(), pose, "OBSTACLE");
            string saved = source.ToJson();
            var prepared = Prepare(source);
            Check(prepared.Ready, "known retained obstacle at first native pose does not end board search");
            Check(prepared.BodyRefusals > 0, "retained obstacle continuation records at least one real known-body refusal");
            Check(prepared.ClearanceReviews > prepared.BodyRefusals, "continued search eventually reviews accepted body candidate");
            Check(!prepared.Placement.Equals(pose), "continued native search does not accept initially colliding retained pose");
            Check(source.ToJson() == saved, "retained-body search continuation leaves source unchanged");
            MixedBodyClearance.Inspect(prepared.Candidate(), Owner, prepared.Placement).RequireKnownClear();
        }

        private static void UnknownBodyPolicy()
        {
            var source = MixedBodyFixture.Unknown(new LabProject());
            var prepared = Prepare(source);
            Check(prepared.Ready, "existing known-body authoring policy does not convert unrelated unknown object into invented obstruction");
            var review = MixedBodyClearance.Inspect(prepared.Candidate(), Owner, prepared.Placement);
            Check(review.Unresolved.Count > 0, "unresolved scene owner remains disclosed after bounded search");
            SelfTestHost.CheckThrows<ArgumentException>(() => review.RequireCompleteClear(), "known-body acceptance does not claim complete unknown-scene clearance");
        }

        private static void CandidateIsDetached()
        {
            var prepared = Prepare(new LabProject());
            var expected = prepared.Candidate();
            var caller = prepared.Candidate();
            caller.BreadboardSeats.RemoveComponent(Owner);
            caller.Graph.RemoveComponent(Owner);
            Equal(prepared.Candidate(), expected, "continued-search candidate remains private after accessor mutation");
            Check(prepared.SearchReport.Found, "caller mutation cannot rewrite search report outcome");
        }

        private static void FinalPlanReopens()
        {
            var prepared = Prepare(new LabProject());
            var candidate = prepared.Candidate();
            Check(LabProject.FromJson(candidate.ToJson()).Ok, "bounded native addition passes strict physical-seat reopen");
            Check(candidate.BreadboardSeats.Seats.Count(s => s.Pin.Owner == Owner) == Template().Pins.Count, "bounded native addition seats every actual declared terminal");
            Check(candidate.Breadboards.TryGetMount(Owner, out var board) && board == BreadboardWorkspace.MainBoardId, "bounded addition records actual selected board mount");
        }

        private static void SelectedBoardOnly()
        {
            var source = new LabProject();
            var id = new BoardId("board.search.target");
            source.Breadboards.Add(new BreadboardInstance(id, "Target", BreadboardInstance.FullSize830DefinitionId,
                new Placement(.2, -.2, .015, .4), Board(source).ElectricalProfile));
            var template = Template();
            var prepared = WorkbenchNativePlacement.Prepare(source, template, template.NewValue(), id, Owner, "R1");
            Check(prepared.Ready, "bounded authoring can discover independent selected-board pose");
            Check(prepared.SearchReport.Plan().Board == id, "search report honors exact selected board identity");
            Check(prepared.Candidate().BreadboardSeats.Seats.Where(s => s.Pin.Owner == Owner).All(s => s.Location.BoardId == id), "final authoring cannot silently fall back to main board");
        }

        private static void ExistingReferenceOccupation()
        {
            var first = Prepare(new LabProject());
            var firstHole = first.SearchReport.Plan().First;
            var source = WorkbenchTopologyCommands.PlaceReference(new LabProject(), Other, "REF1", firstHole).After();
            var prepared = Prepare(source);
            Check(prepared.Ready, "bounded native addition continues around explicit datum aperture");
            Check(!prepared.SearchReport.Plan().Contacts.Contains(firstHole), "datum occupied aperture is not consumed by package");
            Check(prepared.Candidate().Graph.Component(Other) != null, "native addition retains datum owner");
        }

        private static void SequentialKnownBodies()
        {
            var source = new LabProject();
            var template = Template();
            for(int i = 0; i < 4; i++)
            {
                var owner = new ComponentInstanceId("search.series." + i);
                var prepared = WorkbenchNativePlacement.Prepare(source, template, template.NewValue(),
                    BreadboardWorkspace.MainBoardId, owner, "R" + i);
                Check(prepared.Ready, "sequential native authoring continues past earlier package reserves");
                source = prepared.Candidate();
                Check(source.BreadboardSeats.Seats.Count() == (i + 1) * 2, "sequential authoring adds precisely two actual contacts");
            }
            Check(LabProject.FromJson(source.ToJson()).Ok, "sequential bounded additions strictly reopen together");
        }

        private static void CancelledNoHistory()
        {
            var workspace = new Workspace(new LabProject());
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            var prepared = Prepare(before, cancelled: () => true);
            Check(!prepared.Ready, "cancelled authoring is not eligible for publication");
            Check(workspace.Publications == 0, "cancelled discovery never invokes workspace publisher");
            Equal(workspace.Current, before, "cancelled discovery preserves complete authoritative document");
            Check(!journal.CanUndo, "cancelled discovery added no hidden undo entry");
            SelfTestHost.CheckThrows<InvalidOperationException>(() => journal.Undo(workspace.Read, workspace.Publish), "cancelled discovery leaves nothing to undo");
        }

        private static void PublicationRecovery()
        {
            var workspace = new Workspace(new LabProject());
            var before = workspace.Read();
            var prepared = Prepare(before);
            var plan = new ProjectPublicationPlan("Add exact searched native package", before, prepared.Candidate());
            workspace.OnPublish = (candidate, count) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(count == 1) throw new InvalidOperationException("synthetic searched-package render failure");
            };
            var receipt = new ProjectDocumentPublisher().Publish(plan, workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "searched native addition recovery");
            Equal(workspace.Current, before, "failed searched addition restores graph, actual holes and values");
        }

        private static void ReviewCounters()
        {
            var prepared = Prepare(new LabProject());
            var report = prepared.SearchReport;
            Check(report.BodyReviews >= 1, "native authoring performs explicit mixed-body review before final insertion");
            Check(report.Attempts >= report.CompatiblePoses, "compatible pose count cannot exceed attempted candidates");
            Check(report.CompatiblePoses >= report.BodyReviews, "body-review count cannot exceed compatible unique candidates");
            Check(report.BodyRefusals <= report.BodyReviews, "body refusal count cannot exceed actual reviews");
            Check(prepared.LastBodyRefusal == report.LastBodyRefusal, "authoring copies bounded final body diagnostic exactly");
        }

        private static void OpaqueSkinDoesNotBypassClearance()
        {
            var prepared = Prepare(new LabProject());
            var source = ProjectPhysicalEdits.Add(new LabProject(), Other, Primitive(), prepared.Placement, "BLOCK");
            PackageExterior.For(Template().Footprint).Shell();
            var next = Prepare(source);
            Check(next.Ready && next.BodyRefusals > 0, "building closed exterior never disables real retained-body collision review");
            Check(!next.Placement.Equals(prepared.Placement), "opaque rendering cannot justify accepting colliding first pose");
        }
    }
}
