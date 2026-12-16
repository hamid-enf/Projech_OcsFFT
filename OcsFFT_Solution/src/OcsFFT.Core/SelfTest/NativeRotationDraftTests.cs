using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeRotationDraftTests
    {
        public static void Run()
        {
            FreeCentreTurn();
            FreeTerminalTurn();
            WholeTurn();
            IndependentCopies();
            StaleGuard();
            InverseTurn();
            NamedWiring();
            PublicationHistory();
            InvalidOwner();
            InvalidPivot();
            InvalidTurn();
            ExactSeatedOrRefused();
        }
        private static void FreeCentreTurn()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var pose);
            string saved = source.ToJson();
            var draft = NativeRotationDraft.Prepare(source, Owner, Math.PI / 2);
            Check(draft.Owner == Owner, "native rotation draft has explicit owner");
            Check(!draft.WasSeated, "free native rotation does not fabricate contact history");
            Check(draft.PivotKind == NativeRotationPivot.BodyCentre && draft.PivotPin.IsEmpty, "default pivot is explicit body centre");
            Near(draft.Accepted.X, pose.X, "free rotation cannot silently shift centre x");
            Near(draft.Accepted.Y, pose.Y, "free rotation cannot silently shift centre y");
            Near(draft.Accepted.Z, pose.Z, "free rotation cannot silently change centre height");
            Near(draft.Accepted.RotationRadians, pose.RotationRadians + Math.PI / 2, "free rotation adopts requested heading");
            Check(source.ToJson() == saved, "native rotation preparation never edits authoritative source");
            Check(!draft.Candidate().BreadboardSeats.ContainsOwner(Owner), "free rotation creates no actual seats");
            Check(draft.Describe().Contains("No nearest-centre shift"), "rotation evidence explains exact pose policy");
        }
        private static void FreeTerminalTurn()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var pose);
            var component = source.Graph.Component(Owner);
            var footprint = PartLibrary.Resolve(component, source.Values).Footprint;
            var pin = PinId.Of(Owner, component.Pins[0].Name);
            var before = NativePoseGeometry.Terminal(pose, footprint, 0, component.Pins.Count);
            var draft = NativeRotationDraft.Prepare(source, Owner, -.7, NativeRotationPivot.SelectedTerminal, pin);
            var after = NativePoseGeometry.Terminal(draft.Accepted, footprint, 0, component.Pins.Count);
            Near(after.X, before.X, "selected native terminal pivot retains world x");
            Near(after.Y, before.Y, "selected native terminal pivot retains world y");
            Near(after.Z, before.Z, "selected native terminal pivot retains world z");
            Check(draft.PivotPin == pin, "terminal-pivot evidence preserves named terminal identity");
        }
        private static void WholeTurn()
        {
            var source = Native();
            foreach(double angle in new[] {0.0, 2 * Math.PI, -2 * Math.PI})
            {
                var draft = NativeRotationDraft.Prepare(source, Owner, angle);
                Check(!draft.ChangesDocument, "zero or full native turn creates no redundant history entry");
                Equal(draft.Candidate(), source, "whole-turn candidate is unchanged document");
                Equal(draft.Original(), source, "whole-turn original is exact document");
            }
        }
        private static void IndependentCopies()
        {
            var draft = NativeRotationDraft.Prepare(Native(), Owner, .4);
            var expected = draft.Candidate();
            var copy = draft.Candidate();
            copy.Values.Remove(Owner);
            copy.Placements.Set(Owner, new Placement(.3, .2, .04, 0));
            Equal(draft.Candidate(), expected, "candidate accessor cannot alias retained private rotation snapshot");
            var original = draft.Original();
            original.Values.Remove(Owner);
            Check(draft.Original().Values.TryGet(Owner, out _), "original accessor cannot alias private before snapshot");
        }
        private static void StaleGuard()
        {
            var source = Native();
            var draft = NativeRotationDraft.Prepare(source, Owner, .4);
            Check(draft.Matches(source), "prepared rotation recognizes unchanged authoritative document");
            source.Placements.TryGet(Owner, out var pose);
            pose.X += .001;
            source.Placements.Set(Owner, pose);
            Check(!draft.Matches(source), "prepared rotation refuses authoritative placement changes");
        }
        private static void InverseTurn()
        {
            var source = Native();
            var next = NativeRotationDraft.Prepare(source, Owner, .7).Candidate();
            var restored = NativeRotationDraft.Prepare(next, Owner, -.7).Candidate();
            source.Placements.TryGet(Owner, out var old);
            restored.Placements.TryGet(Owner, out var actual);
            Check(NativePoseGeometry.Same(old, actual), "opposite body rotations return native package to original rigid pose");
            SameNets(source, restored, Owner);
            SameSeats(source, restored, Owner);
        }
        private static void NamedWiring()
        {
            var source = Native();
            var draft = NativeRotationDraft.Prepare(source, Owner, .5);
            SameNets(source, draft.Candidate(), Owner);
            Check(draft.Candidate().Values.TryGet(Owner, out _), "native rotation retains component value definition");
            Check(LabProject.FromJson(draft.Candidate().ToJson()).Ok, "native rotation candidate passes strict project reopen");
        }
        private static void PublicationHistory()
        {
            var workspace = new Workspace(Native());
            var before = workspace.Read();
            var draft = NativeRotationDraft.Prepare(before, Owner, .5);
            var journal = new ProjectPublicationJournal(before);
            var applied = journal.Apply(draft.Label, before, p => draft.Candidate(), workspace.Read, workspace.Publish);
            Check(applied.Accepted, "rotation publishes through verified document journal");
            Equal(workspace.Read(), draft.Candidate(), "history publication adopts exact prepared candidate");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Read(), before, "undo restores original native pose and physical contact inventory");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Read(), draft.Candidate(), "redo restores exact rotated candidate");
        }
        private static void InvalidOwner()
        {
            var source = Native();
            Reject(() => NativeRotationDraft.Prepare(source, Other, .5), "rotation missing native owner");
            Reject(() => NativeRotationDraft.Prepare(Project(), Owner, .5), "retained package cannot be substituted with native inline footprint");
            Reject(() => NativeRotationDraft.Prepare(null, Owner, .5), "null native rotation source");
        }
        private static void InvalidPivot()
        {
            var source = Native();
            Reject(() => NativeRotationDraft.Prepare(source, Owner, .5, (NativeRotationPivot)99), "undefined pivot policy");
            Reject(() => NativeRotationDraft.Prepare(source, Owner, .5, NativeRotationPivot.SelectedTerminal), "terminal pivot without terminal");
            Reject(() => NativeRotationDraft.Prepare(source, Owner, .5, NativeRotationPivot.SelectedTerminal, PinId.Of(Other, "1")), "unrelated owner pivot");
            Reject(() => NativeRotationDraft.Prepare(source, Owner, .5, NativeRotationPivot.SelectedTerminal, PinId.Of(Owner, "missing")), "missing named pivot terminal");
            Reject(() => NativeRotationDraft.Prepare(source, Owner, .5, NativeRotationPivot.BodyCentre, PinId.Of(Owner, "1")), "body-centre pivot cannot hide an ignored terminal argument");
        }
        private static void InvalidTurn()
        {
            var source = Native();
            string saved = source.ToJson();
            Reject(() => NativeRotationDraft.Prepare(source, Owner, double.NaN), "NaN turn");
            Reject(() => NativeRotationDraft.Prepare(source, Owner, double.NegativeInfinity), "infinite turn");
            Reject(() => NativeRotationDraft.Prepare(source, Owner, 3 * Math.PI), "excessive turn");
            Check(source.ToJson() == saved, "all invalid rotation requests leave complete source unchanged");
        }
        private static void ExactSeatedOrRefused()
        {
            var source = NativeKeyboardMotionTests.Centre();
            source.Placements.TryGet(Owner, out var pose);
            string saved = source.ToJson();
            NativeRotationDraft draft = null;
            try { draft = NativeRotationDraft.Prepare(source, Owner, Math.PI / 2); }
            catch(ArgumentException) { }
            Check(source.ToJson() == saved, "seated rotation planning success or refusal leaves authoritative seats untouched");
            if(draft == null) return;
            Check(draft.WasSeated && draft.Board == Board(source).Id, "accepted seated rotation retains original board identity");
            Near(draft.Accepted.X, pose.X, "accepted seated rotation cannot snap body centre x");
            Near(draft.Accepted.Y, pose.Y, "accepted seated rotation cannot snap body centre y");
            Near(draft.Accepted.Z, pose.Z, "accepted seated rotation cannot alter insertion height");
            Check(draft.Candidate().BreadboardSeats.ContainsOwner(Owner), "accepted seated rotation has reviewed actual terminal contacts");
        }
    }
}
