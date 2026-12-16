using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchNativeRelocationTests
    {
        public static void Run()
        {
            SamePoseReseating();
            BenchRoundTrip();
            BoardLatticeNudge();
            RotationReview();
            RepeatedMouseSamples();
            PublicationSequence();
            DifferentOwnerDuringGesture();
            UnknownObstacleScope();
            ReportedFamilyCoverage();
        }

        private static PartTemplate[] Templates()
        {
            return PartLibrary.All.Where(t => t.Definition.Value == "capacitor.ceramic.x7r"
                || t.NewValue().Potentiometer != null
                || t.Footprint?.Style == FootprintStyle.LedRadial).ToArray();
        }

        private static LabProject Seated(PartTemplate template)
        {
            var staged = WorkbenchNativePlacement.Prepare(new LabProject(), template,
                template.NewValue(), BreadboardWorkspace.MainBoardId, Owner, "N1");
            Check(staged.Ready, "reported-family relocation fixture stages exact contacts: " + template.Definition);
            return staged.Candidate();
        }

        private static void SamePoseReseating()
        {
            foreach(var template in Templates())
            {
                var source = Seated(template);
                source.Placements.TryGet(Owner, out var original);
                string saved = source.ToJson();
                var prepared = NativeProjectInsertion.Prepare(source, Owner, original);
                Check(prepared.Ready, "same-pose drop cannot fail solely because configured native construction exists: " + template.Definition);
                Check(source.ToJson() == saved, "same-pose review retains original authoritative contacts");
                var next = prepared.Candidate();
                Check(next.Placements.TryGet(Owner, out var actual) && actual.Equals(prepared.Plan.Placement), "same-pose candidate uses exact planned placement");
                foreach(var pin in source.Graph.Component(Owner).Pins)
                {
                    var id = PinId.Of(Owner, pin.Name);
                    source.BreadboardSeats.TryGet(id, out var before);
                    Check(next.BreadboardSeats.TryGet(id, out var after) && before.Equals(after), "same-pose seating preserves each named lead contact");
                }
            }
        }

        private static void BenchRoundTrip()
        {
            foreach(var template in Templates())
            {
                var seated = Seated(template);
                seated.Placements.TryGet(Owner, out var original);
                var bench = NativeBenchMotion.Prepare(seated, Owner, new Placement(.25, .15, .04, original.RotationRadians));
                Check(!bench.BreadboardSeats.ContainsOwner(Owner), "reported package can leave board without silently keeping copper paths");
                var back = NativeProjectInsertion.Prepare(bench, Owner, original);
                Check(back.Ready, "reported package can return to original free exact holes");
                var returned = back.Candidate();
                Check(returned.BreadboardSeats.ContainsOwner(Owner), "round-trip return restores actual seating");
                foreach(var pin in seated.Graph.Component(Owner).Pins)
                {
                    var id = PinId.Of(Owner, pin.Name);
                    Check(returned.Graph.NetOf(id) == seated.Graph.NetOf(id), "bench round-trip preserves named terminal wiring");
                }
            }
        }

        private static void BoardLatticeNudge()
        {
            foreach(var template in Templates())
            {
                var source = Seated(template);
                source.Placements.TryGet(Owner, out var old);
                var proposed = old;
                proposed.X += Board(source).Definition.PitchM;
                var prepared = NativeProjectInsertion.Prepare(source, Owner, proposed);
                Check(prepared.Ready, "reported native package can move one exact column from initial free placement: " + template.Definition);
                var next = prepared.Candidate();
                next.Placements.TryGet(Owner, out var actual);
                Near(actual.X - old.X, Board(source).Definition.PitchM, "native lattice move does not jump back to previous x");
                Near(actual.RotationRadians, old.RotationRadians, "native lattice move does not reverse terminal order");
                Check(source.Placements.TryGet(Owner, out var stillOld) && stillOld.Equals(old), "native lattice candidate does not mutate live original");
            }
        }

        private static void RotationReview()
        {
            foreach(var template in Templates())
            {
                var source = Seated(template);
                source.Placements.TryGet(Owner, out var original);
                string saved = source.ToJson();
                foreach(double turn in new[] {-Math.PI * .5, Math.PI * .5, Math.PI})
                {
                    var proposed = original;
                    proposed.RotationRadians += turn;
                    var prepared = NativeProjectInsertion.Prepare(source, Owner, proposed, true);
                    Check(source.ToJson() == saved, "rotation review never detaches source, including refused geometry");
                    if(!prepared.Ready)
                    {
                        Check(!string.IsNullOrWhiteSpace(prepared.Result.Detail), "native rotation refusal explains actual destination limitation");
                        Invalid(() => prepared.Candidate(), "refused rotation has no partial candidate");
                        continue;
                    }
                    var next = prepared.Candidate();
                    Check(next.Placements.TryGet(Owner, out var actual), "successful native rotation carries exact pose");
                    Near(PhysicalMountGeometry.AngleDifference(actual.RotationRadians, proposed.RotationRadians), 0, "successful native rotation does not secretly restore old angle");
                    Check(next.Graph.Component(Owner).Pins.Select(p => p.Name).SequenceEqual(source.Graph.Component(Owner).Pins.Select(p => p.Name)), "successful native rotation preserves ordered pin inventory");
                }
            }
        }

        private static void RepeatedMouseSamples()
        {
            foreach(var template in Templates())
            {
                var source = Seated(template);
                string saved = source.ToJson();
                var drag = new NativeDragSession(source, Owner);
                double pitch = Board(source).Definition.PitchM;
                for(int sample = 0; sample <= 10; sample++)
                {
                    drag.ProposeOffset(pitch * sample / 10, 0);
                    drag.Review(out _);
                }
                Near(drag.Proposed.X - drag.Original.X, pitch, "native ten pointer samples represent one displacement, not sum of samples");
                Check(source.ToJson() == saved, "native pointer preview never writes intermediate contacts");
                var prepared = drag.Prepare(source, false);
                Check(prepared.Ready, "native final pointer sample commits same one-column destination");
                prepared.Candidate().Placements.TryGet(Owner, out var actual);
                Near(actual.X - drag.Original.X, pitch, "native release preserves final pointer proposal");
            }
        }

        private static void PublicationSequence()
        {
            foreach(var template in Templates())
            {
                var source = Seated(template);
                var workspace = new Workspace(source);
                var journal = new ProjectPublicationJournal(source);
                source.Placements.TryGet(Owner, out var original);
                journal.Apply("Move reported package to bench", source,
                    p => NativeBenchMotion.Prepare(p, Owner, new Placement(.25, .15, .04, original.RotationRadians)),
                    workspace.Read, workspace.Publish).RequireAccepted();
                var bench = workspace.Read();
                journal.Apply("Reseat reported package", workspace.Read(),
                    p => NativeProjectInsertion.Prepare(p, Owner, original).Candidate(),
                    workspace.Read, workspace.Publish).RequireAccepted();
                Check(journal.UndoCount == 2, "native move and reseat create two normal history steps");
                journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
                Equal(workspace.Current, bench, "first native round-trip undo restores bench document");
                journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
                Equal(workspace.Current, source, "second native round-trip undo restores complete original seating");
                Check(journal.RedoCount == 2, "native round-trip forward path remains available");
            }
        }

        private static void DifferentOwnerDuringGesture()
        {
            var source = Seated(Templates()[0]);
            var drag = new NativeDragSession(source, Owner);
            var next = MixedBodyFixture.AddRetained(source, Other.Value, new Placement(.3, .2, .04, 0));
            string saved = next.ToJson();
            Reject(() => drag.Prepare(next, false), "new obstacle added during native drag invalidates stale preparation");
            Check(next.ToJson() == saved, "stale drag cannot overwrite newly added obstacle");
            Check(drag.State == NativeDragState.Refused, "stale obstacle context ends native gesture safely");
        }

        private static void UnknownObstacleScope()
        {
            var source = Seated(Templates()[0]);
            source.Placements.TryGet(Owner, out var pose);
            var unknown = MixedBodyFixture.Unknown(source);
            var prepared = NativeProjectInsertion.Prepare(unknown, Owner, pose);
            Check(prepared.Ready, "known-body insertion policy remains explicit with unrelated unresolved owner");
            Check(!prepared.BodyReview.Complete, "unknown obstacle is not silently promoted to complete geometry");
            var strict = NativeProjectInsertion.Prepare(unknown, Owner, pose, false, NativeInsertionBodyPolicy.CompleteInventory);
            Check(!strict.Ready, "strict complete-inventory policy still refuses unresolved obstacle");
        }

        private static void ReportedFamilyCoverage()
        {
            var templates = Templates();
            Check(templates.Any(t => t.Definition.Value == "capacitor.ceramic.x7r"), "native relocation matrix includes reported Class 2 disc capacitor");
            Check(templates.Count(t => t.NewValue().Potentiometer != null) == 3, "native relocation matrix includes all manual potentiometer body styles");
            Check(templates.Any(t => t.Footprint.Style == FootprintStyle.LedRadial), "native relocation matrix includes reported LED family");
        }
    }
}
