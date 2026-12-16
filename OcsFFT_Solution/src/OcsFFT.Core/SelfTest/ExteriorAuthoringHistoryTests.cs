using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.ExteriorMeshFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ExteriorAuthoringHistoryTests
    {
        public static void Run()
        {
            RenderingCreatesNoHistory();
            RenderingRetainsRedo();
            ValueThenMovement();
            MovementThenDelete();
            ReferenceThenMovement();
            FullWorkflowReplay();
            FailedMoveRetainsUndo();
            NoOpRetainsRedo();
            SavedHistoryReopen();
            ExteriorAfterUndo();
            ExteriorAfterRedo();
            StaleMoveAfterValueEdit();
            RefusedSearchRetainsHistory();
            MultipleExteriorReviews();
        }
        private static void Skin(LabProject source, ComponentInstanceId owner)
        {
            var template = PartLibrary.Resolve(source.Graph.Component(owner), source.Values);
            var exterior = PackageExterior.For(template.Footprint);
            exterior.Shell();
            if(exterior.HasCarrier) exterior.Carrier();
        }
        private static void Publish(ProjectPublicationJournal journal, Workspace workspace, ProjectPublicationPlan plan)
        {
            journal.Apply(plan.Label, workspace.Read(), p => plan.After(), workspace.Read, workspace.Publish).RequireAccepted();
        }

        private static void RenderingCreatesNoHistory()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var journal = new ProjectPublicationJournal(workspace.Read());
            string saved = workspace.Current.ToJson();
            Skin(workspace.Current, Owner);
            Check(!journal.CanUndo && !journal.CanRedo, "outside review alone creates no hidden undo history");
            Check(journal.Matches(workspace.Read()), "outside review leaves journal aligned with authoritative document");
            Check(workspace.Current.ToJson() == saved, "outside review leaves complete serialized document untouched");
        }

        private static void RenderingRetainsRedo()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var journal = new ProjectPublicationJournal(workspace.Read());
            var move = NativeKeyboardMotion.Prepare(workspace.Read(), Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Skin(workspace.Current, Owner);
            Check(journal.CanRedo, "outside refresh cannot silently discard existing native movement redo");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, move.Candidate(), "redo after outside refresh restores exact prior destination");
        }

        private static void ValueThenMovement()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            var value = WorkbenchValueCommands.Nominal(before, Owner, 3300, Evidence);
            Publish(journal, workspace, value.Publication());
            Skin(workspace.Current, Owner);
            var move = NativeKeyboardMotion.Prepare(workspace.Read(), Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            Check(Value(workspace.Current).Primary.Typ == 3300, "keyboard move after outside refresh retains authored resistance");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, value.Candidate(), "first undo restores exact post-value pre-move document");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "second undo reaches original pre-value document");
        }

        private static void MovementThenDelete()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            var move = NativeKeyboardMotion.Prepare(before, Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            Skin(workspace.Current, Owner);
            var deletion = WorkbenchTopologyCommands.RemoveComponent(workspace.Read(), Owner);
            Publish(journal, workspace, deletion);
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, move.Candidate(), "undo delete restores most recent moved actual contacts");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "undo movement after delete restores original physical seating");
        }

        private static void ReferenceThenMovement()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            var datum = Reference(before, strip: 40, position: 4);
            Publish(journal, workspace, datum);
            var marker = new ComponentInstanceId("reference.one");
            var markerMove = ReferenceMarkerMotion.MoveTo(workspace.Read(), marker, Hole(workspace.Current, 42, 4));
            Publish(journal, workspace, markerMove);
            Skin(workspace.Current, Owner);
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, datum.After(), "outside refresh preserves undo through datum relocation");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "outside refresh preserves undo through original datum placement");
        }

        private static void FullWorkflowReplay()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var original = workspace.Read();
            var journal = new ProjectPublicationJournal(original);
            var states = new List<LabProject> {original};
            var value = WorkbenchValueCommands.Nominal(workspace.Read(), Owner, 2200, Evidence);
            Publish(journal, workspace, value.Publication());
            states.Add(workspace.Read());
            var move = NativeKeyboardMotion.Prepare(workspace.Read(), Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            states.Add(workspace.Read());
            var reference = Reference(workspace.Read(), strip: 40, position: 4);
            Publish(journal, workspace, reference);
            states.Add(workspace.Read());
            var deletion = WorkbenchTopologyCommands.RemoveComponent(workspace.Read(), Owner);
            Publish(journal, workspace, deletion);
            states.Add(workspace.Read());
            for(int i = states.Count - 2; i >= 0; i--)
            {
                journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
                Equal(workspace.Current, states[i], "composed outside authoring undo restores exact state " + i);
                if(workspace.Current.Graph.Component(Owner) != null) Skin(workspace.Current, Owner);
            }
            for(int i = 1; i < states.Count; i++)
            {
                journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
                Equal(workspace.Current, states[i], "composed outside authoring redo restores exact state " + i);
                if(workspace.Current.Graph.Component(Owner) != null) Skin(workspace.Current, Owner);
            }
        }

        private static void FailedMoveRetainsUndo()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var original = workspace.Read();
            var journal = new ProjectPublicationJournal(original);
            var value = WorkbenchValueCommands.Nominal(original, Owner, 2200, Evidence);
            Publish(journal, workspace, value.Publication());
            var reviewed = workspace.Read();
            var move = NativeKeyboardMotion.Prepare(reviewed, Owner, .00254, 0);
            int calls = 0;
            workspace.OnPublish = (next, call) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(next);
                if(++calls == 1) throw new InvalidOperationException("synthetic closed-shell rebuild failure");
            };
            var receipt = journal.Apply(move.Label, reviewed, p => move.Candidate(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "closed-shell movement recovery with existing history");
            Equal(workspace.Current, reviewed, "failed move recovers prior value-edited document");
            workspace.OnPublish = null;
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, original, "failed outside redraw does not silently discard preceding value undo");
        }

        private static void NoOpRetainsRedo()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var journal = new ProjectPublicationJournal(workspace.Read());
            var move = NativeKeyboardMotion.Prepare(workspace.Read(), Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            var noOp = NativeKeyboardMotion.Prepare(workspace.Read(), Owner, 0, 0);
            Publish(journal, workspace, noOp.Publication());
            Check(journal.CanRedo, "zero keyboard movement does not silently truncate changed redo branch");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, move.Candidate(), "zero movement preserves original redo candidate");
        }

        private static void SavedHistoryReopen()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var journal = new ProjectPublicationJournal(workspace.Read());
            var move = NativeKeyboardMotion.Prepare(workspace.Read(), Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            var archive = journal.ExportArchive(workspace.Read());
            Check(archive != null, "outside-aware exact keyboard history can export immutable archive");
            Check(LabProject.FromJson(workspace.Current.ToJson()).Ok, "outside-aware authoring current document strictly reopens");
            Skin(workspace.Current, Owner);
            Check(journal.Matches(workspace.Read()), "reopened exterior review leaves exported-history authority aligned");
        }

        private static void ExteriorAfterUndo()
        {
            var source = NativeKeyboardMotionTests.Centre();
            var f = PartLibrary.Resolve(source.Graph.Component(Owner), source.Values).Footprint;
            var before = PackageExterior.For(f).Shell();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Same(before, PackageExterior.For(f).Shell(), "undo movement restores pose without changing independent outer package mesh");
        }

        private static void ExteriorAfterRedo()
        {
            var source = NativeKeyboardMotionTests.Centre();
            var f = PartLibrary.Resolve(source.Graph.Component(Owner), source.Values).Footprint;
            var before = PackageExterior.For(f).Shell();
            var workspace = new Workspace(source);
            var journal = new ProjectPublicationJournal(source);
            var move = NativeKeyboardMotion.Prepare(source, Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Same(before, PackageExterior.For(f).Shell(), "redo movement keeps same outside geometry rather than rebuilding from internal state");
        }

        private static void StaleMoveAfterValueEdit()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var original = workspace.Read();
            var move = NativeKeyboardMotion.Prepare(original, Owner, .00254, 0);
            var journal = new ProjectPublicationJournal(original);
            var value = WorkbenchValueCommands.Nominal(original, Owner, 4700, Evidence);
            Publish(journal, workspace, value.Publication());
            var receipt = new ProjectDocumentPublisher().Publish(move.Publication(), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "keyboard proposal prepared before later value edit");
            Equal(workspace.Current, value.Candidate(), "stale keyboard movement cannot overwrite more recent model physics");
        }

        private static void RefusedSearchRetainsHistory()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var journal = new ProjectPublicationJournal(workspace.Read());
            var move = NativeKeyboardMotion.Prepare(workspace.Read(), Owner, .00254, 0);
            Publish(journal, workspace, move.Publication());
            var beforeSearch = workspace.Read();
            var template = PartLibrary.Find(new ComponentDefinitionId("resistor.carbon-film"));
            var refused = WorkbenchNativePlacement.Prepare(beforeSearch, template, template.NewValue(),
                BreadboardWorkspace.MainBoardId, Other, "R2", cancelled: () => true);
            Check(!refused.Ready, "cancelled addition is not published over existing native history");
            Check(journal.CanUndo && journal.Matches(workspace.Read()), "cancelled library discovery leaves existing movement undo aligned");
            Equal(workspace.Current, beforeSearch, "cancelled library discovery leaves authority untouched");
        }

        private static void MultipleExteriorReviews()
        {
            var workspace = new Workspace(NativeKeyboardMotionTests.Centre());
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            for(int i = 0; i < 10; i++) Skin(workspace.Current, Owner);
            Check(workspace.Publications == 0, "repeated outside redraw requests create no publication churn");
            Check(journal.Matches(workspace.Read()), "repeated outside redraw keeps journal baseline aligned");
            Equal(workspace.Current, before, "repeated outside redraw preserves complete graph and material provenance");
        }
    }
}
