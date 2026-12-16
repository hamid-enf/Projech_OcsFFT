using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchPotentiometerDocumentTests
    {
        public static void Run()
        {
            NativeResolution();
            NativeIncrement();
            NativeDecrement();
            NativeFineIncrement();
            AllCoefficientsPreserved();
            TaperPreserved();
            NoPlacementChange();
            NoContactChange();
            NoSourceMutation();
            FreshCopies();
            UpperAndLowerTravel();
            MissingOwner();
            NonPotentiometer();
            NullSource();
            InvalidDirection();
            HistoryReplay();
            FailedPublication();
            RetainedCarrierPreserved();
            EveryManualFamily();
        }

        private static PartTemplate Template(string definition = "potentiometer.rotary.educational")
        {
            return PartLibrary.Find(new ComponentDefinitionId(definition));
        }

        private static LabProject Source(string definition = "potentiometer.rotary.educational")
        {
            return AddNative(new LabProject(), Owner, new Placement(.2, .1, .03, .2), Template(definition));
        }

        private static PotentiometerModel Model(LabProject project)
        {
            project.Values.TryGet(Owner, out var value);
            return value.Potentiometer;
        }

        private static void NativeResolution()
        {
            var source = Source();
            Check(WorkbenchPotentiometerEdit.TryPosition(source, Owner, out var position), "native manual pot resolves from configured value map");
            Near(position, Model(source).Position, "native manual pot uses model mechanical position");
            Check(!source.PhysicalParts.TryGet(Owner, out _), "native pot resolution does not require forced retained conversion");
        }

        private static void NativeIncrement()
        {
            var source = Source();
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            Near(Model(next).Position, WorkbenchPotentiometerEdit.Destination(Model(source).Position, 1, false), "native normal right command applies one shaft step");
            Check(next.Graph.Component(Owner).Definition == source.Graph.Component(Owner).Definition, "native shaft command preserves definition identity");
        }

        private static void NativeDecrement()
        {
            var source = Source();
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, -1);
            Near(Model(next).Position, WorkbenchPotentiometerEdit.Destination(Model(source).Position, -1, false), "native normal left command applies negative shaft step");
        }

        private static void NativeFineIncrement()
        {
            var source = Source();
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1, true);
            Near(Model(next).Position, WorkbenchPotentiometerEdit.Destination(Model(source).Position, 1, true), "native shift command uses finer shaft step");
            Check(Model(next).Position - Model(source).Position < .002, "native fine command does not use navigation speed multiplier");
        }

        private static void AllCoefficientsPreserved()
        {
            var source = Source();
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            foreach(var rule in PotentiometerModel.Rules.Where(r => r.Key != "position"))
            {
                var before = Model(source).Parameter(rule.Key);
                var after = Model(next).Parameter(rule.Key);
                Check(after.Typ == before.Typ, "native shaft edit retains coefficient: " + rule.Key);
                Check(after.Unit == before.Unit, "native shaft edit retains coefficient units: " + rule.Key);
                Check(after.Provenance.Reference == before.Provenance.Reference, "native shaft edit retains unrelated evidence: " + rule.Key);
            }
            source.Values.TryGet(Owner, out var a);
            next.Values.TryGet(Owner, out var b);
            Check(a.Primary.Typ == b.Primary.Typ, "native shaft edit does not replace primary with loaded equivalent resistance");
        }

        private static void TaperPreserved()
        {
            var source = Source();
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            Check(Model(next).Taper == Model(source).Taper, "native shaft adjustment preserves taper law");
            Check(Model(next).Id == Model(source).Id, "native shaft adjustment preserves model identity");
            Near(Model(next).Fraction, Model(next).FractionAt(Model(next).Position), "native shaft adjustment recomputes electrical fraction through original taper");
        }

        private static void NoPlacementChange()
        {
            var source = Source();
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            source.Placements.TryGet(Owner, out var before);
            next.Placements.TryGet(Owner, out var after);
            Check(before.Equals(after), "native shaft adjustment cannot nudge or rotate body");
            var changes = ProjectDocumentChangeInventory.Inspect(source, next);
            Check(changes.ChangedPlacements.Count == 0, "native shaft adjustment has no placement section delta");
            Check(!changes.LogicalGraphRecordsChanged, "native shaft adjustment has no graph delta");
            Check(changes.ChangedValueRecords.Contains(Owner.Value), "native shaft adjustment identifies actual configured value owner");
        }

        private static void NoContactChange()
        {
            var template = Template("potentiometer.trimmer.educational");
            var staged = WorkbenchNativePlacement.Prepare(new LabProject(), template, template.NewValue(),
                BreadboardWorkspace.MainBoardId, Owner, "RV1");
            var source = staged.Candidate();
            var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            foreach(var pin in source.Graph.Component(Owner).Pins)
            {
                var id = PinId.Of(Owner, pin.Name);
                Check(source.BreadboardSeats.TryGet(id, out var before), "seated native pot fixture has actual pin contact");
                Check(next.BreadboardSeats.TryGet(id, out var after) && after.Equals(before), "shaft adjustment preserves each actual seated contact");
                Check(next.Graph.NetOf(id) == source.Graph.NetOf(id), "shaft adjustment preserves each named net");
            }
            Check(next.Breadboards.TryGetMount(Owner, out var board) && board == BreadboardWorkspace.MainBoardId, "native shaft adjustment retains board mount");
        }

        private static void NoSourceMutation()
        {
            var source = Source();
            string saved = source.ToJson();
            WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            Check(source.ToJson() == saved, "native shaft preparation cannot mutate authoritative source");
            WorkbenchPotentiometerEdit.Prepare(source, Owner, -1, true);
            Check(source.ToJson() == saved, "native reverse fine preparation also preserves source");
        }

        private static void FreshCopies()
        {
            var source = Source();
            var first = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1);
            var second = WorkbenchPotentiometerEdit.Prepare(source, Owner, -1);
            string saved = second.ToJson();
            first.Values.Remove(Owner);
            Check(second.ToJson() == saved, "separate shaft candidates do not alias value maps");
            Check(source.Values.TryGet(Owner, out _), "candidate map mutation does not corrupt source value map");
        }

        private static void UpperAndLowerTravel()
        {
            var source = Source();
            foreach(double position in new[] {0.0, 1.0})
            {
                var model = Model(source).At(position);
                source.Values.Set(Owner, new PartValue(model.Primary(), potentiometer:model));
                int outward = position == 0 ? -1 : 1;
                var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, outward);
                Check(Model(next).Position == position, "native shaft command clamps exact mechanical stop");
                var inward = WorkbenchPotentiometerEdit.Prepare(source, Owner, -outward);
                Check(Model(inward).Position != position, "native shaft can move away from exact mechanical stop");
            }
        }

        private static void MissingOwner()
        {
            var source = Source();
            Check(!WorkbenchPotentiometerEdit.TryPosition(source, Other, out var position) && position == 0, "missing selected owner does not resolve invented shaft");
            Reject(() => WorkbenchPotentiometerEdit.Prepare(source, Other, 1), "missing selected owner cannot receive shaft edit");
        }

        private static void NonPotentiometer()
        {
            var source = NativeSource();
            Check(!WorkbenchPotentiometerEdit.TryPosition(source, Owner, out _), "ordinary resistor is not treated as knob");
            Reject(() => WorkbenchPotentiometerEdit.Prepare(source, Owner, 1), "ordinary resistor refuses shaft command");
            var retained = Project(Primitive());
            Check(!WorkbenchPotentiometerEdit.TryPosition(retained, Owner, out _), "retained primitive has no invented actuator");
        }

        private static void NullSource()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchPotentiometerEdit.TryPosition(null, Owner, out _), "shaft resolution requires actual document");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchPotentiometerEdit.Prepare(null, Owner, 1), "shaft edit requires actual document");
        }

        private static void InvalidDirection()
        {
            var source = Source();
            string saved = source.ToJson();
            foreach(int direction in new[] {int.MinValue, -2, 0, 2, int.MaxValue})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => WorkbenchPotentiometerEdit.Prepare(source, Owner, direction), "native shaft direction bounded to left or right");
            Check(source.ToJson() == saved, "invalid shaft directions cannot change original document");
        }

        private static void HistoryReplay()
        {
            var workspace = new Workspace(Source());
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            journal.Apply("Turn shaft", initial, p => WorkbenchPotentiometerEdit.Prepare(p, Owner, 1), workspace.Read, workspace.Publish).RequireAccepted();
            var turned = workspace.Read();
            Check(journal.UndoCount == 1, "native shaft edit is an ordinary document undo step");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, initial, "shaft undo restores entire original configured model");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, turned, "shaft redo restores exact prescribed fraction and evidence");
        }

        private static void FailedPublication()
        {
            var workspace = new Workspace(Source());
            var initial = workspace.Read();
            var journal = new ProjectPublicationJournal(initial);
            workspace.OnPublish = (candidate, count) =>
            {
                workspace.Current = ProjectPhysicalEdits.Copy(candidate);
                if(count == 1) throw new InvalidOperationException("authored knob render failure");
            };
            var receipt = journal.Apply("Turn shaft", initial,
                p => WorkbenchPotentiometerEdit.Prepare(p, Owner, 1), workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.FailedAndRecovered, "shaft render failure rollback");
            Equal(workspace.Current, initial, "failed shaft rendering restores model and prescribed position");
            Check(journal.UndoCount == 0 && !journal.RequiresReset, "verified shaft rollback keeps prior history healthy");
        }

        private static void RetainedCarrierPreserved()
        {
            var source = PhysicalPersistenceFixture.Project();
            var owner = source.PhysicalParts.Ids.Single(id => source.PhysicalParts.Require(id).Construction().Analog?.Potentiometer != null);
            var part = source.PhysicalParts.Require(owner);
            var withCarrier = ProjectPhysicalEdits.Replace(source, owner, part.WithCarrier());
            var before = withCarrier.PhysicalParts.Require(owner).Carrier;
            var next = WorkbenchPotentiometerEdit.Prepare(withCarrier, owner, 1);
            var after = next.PhysicalParts.Require(owner).Carrier;
            Check(after != null, "turning retained shaft does not remove separate adapter");
            Check(after.Pitch == before.Pitch && after.RowSpacing == before.RowSpacing, "turning retained shaft preserves header lattice");
            Check(after.Terminals.Select(t => t.Pin).SequenceEqual(before.Terminals.Select(t => t.Pin)), "turning retained shaft preserves named header mapping");
        }

        private static void EveryManualFamily()
        {
            foreach(string definition in new[] {"potentiometer.rotary.educational", "potentiometer.slide.educational", "potentiometer.trimmer.educational"})
            {
                var source = Source(definition);
                var next = WorkbenchPotentiometerEdit.Prepare(source, Owner, 1, true);
                Check(Model(next).Position > Model(source).Position, "each manual family accepts selected-part fine adjustment: " + definition);
                Check(LabProject.FromJson(next.ToJson()).Ok, "each manual family shaft candidate survives save/reopen: " + definition);
            }
        }
    }
}
