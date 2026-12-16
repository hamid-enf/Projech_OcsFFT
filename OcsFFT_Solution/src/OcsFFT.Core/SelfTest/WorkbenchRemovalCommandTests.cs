using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchRemovalCommandTests
    {
        public static void Run()
        {
            NativeRecords();
            RetainedRecords();
            UnrelatedNative();
            ProtectedOwner();
            MissingOwner();
            NullSource();
            ContactRemoval();
            OtherContacts();
            NamedNetPreserved();
            AuthoredRootPreserved();
            BreadboardEmptyNet();
            DatumRoot();
            OtherDatumRoot();
            PrivatePlan();
            StalePlan();
            History();
            RemoveAfterValueEdit();
            StrictReopen();
        }

        private static void NativeRecords()
        {
            var source = Native();
            var next = WorkbenchTopologyCommands.RemoveComponent(source, Owner).After();
            Check(next.Graph.Component(Owner) == null, "native removal deletes graph owner");
            Check(!next.Values.TryGet(Owner, out _), "native removal deletes configured value");
            Check(!next.Placements.TryGet(Owner, out _), "native removal deletes graphical placement");
            Check(!next.Breadboards.TryGetMount(Owner, out _), "native removal leaves no mount record");
            Check(!next.BreadboardSeats.Seats.Any(s => s.Pin.Owner == Owner), "native removal leaves no actual owner contacts");
        }

        private static void RetainedRecords()
        {
            var source = Project(Primitive());
            var next = WorkbenchTopologyCommands.RemoveComponent(source, Owner).After();
            Check(!next.PhysicalParts.TryGet(Owner, out _), "retained removal deletes construction record with owner");
            Check(next.Graph.Component(Owner) == null, "retained removal deletes external terminal owner");
            Check(!next.Placements.TryGet(Owner, out _), "retained removal deletes external construction pose");
            Check(source.PhysicalParts.Require(Owner) != null, "retained removal preparation preserves original construction");
        }

        private static void UnrelatedNative()
        {
            var source = MixedBodyFixture.AddNative(Native(), Other, new Placement(.3, .2, .03, 0),
                PartLibrary.Find(new ComponentDefinitionId("resistor.carbon-film")));
            var next = WorkbenchTopologyCommands.RemoveComponent(source, Owner).After();
            Check(next.Graph.Component(Other) != null, "removal retains unrelated graph owner");
            Check(Value(next, Other).Primary.Typ == Value(source, Other).Primary.Typ, "removal retains unrelated configured coefficient");
            Check(next.Placements.TryGet(Other, out var a) && source.Placements.TryGet(Other, out var b) && a.Equals(b), "removal retains unrelated graphical pose");
            SameNets(source, next, Other);
        }

        private static void ProtectedOwner()
        {
            var source = Native();
            string saved = source.ToJson();
            Reject(() => WorkbenchTopologyCommands.RemoveComponent(source, Owner, Owner), "protected measurement-system owner cannot be removed");
            Check(source.ToJson() == saved, "protected owner refusal leaves whole source untouched");
            var allowed = WorkbenchTopologyCommands.RemoveComponent(source, Owner, Other).After();
            Check(allowed.Graph.Component(Owner) == null, "different protected owner does not block selected deletion");
        }

        private static void MissingOwner()
        {
            var source = Native();
            Reject(() => WorkbenchTopologyCommands.RemoveComponent(source, Other), "missing deletion selection cannot create no-op history entry");
            Check(source.Graph.Component(Owner) != null, "missing deletion selection does not fall back to first graph owner");
        }

        private static void NullSource()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => WorkbenchTopologyCommands.RemoveComponent(null, Owner), "deletion command requires original authoritative document");
        }

        private static void ContactRemoval()
        {
            var source = Reference(new LabProject()).After();
            var datum = new ComponentInstanceId("reference.one");
            var next = WorkbenchTopologyCommands.RemoveComponent(source, datum).After();
            Check(!next.BreadboardSeats.IsOccupied(Hole(source)), "deleting reference marker frees exact occupied aperture");
            Check(next.Graph.Component(datum) == null, "deleting reference marker removes terminal owner");
            Check(!next.Placements.TryGet(datum, out _), "deleting reference marker removes visual glyph pose");
        }

        private static void OtherContacts()
        {
            var source = Reference(new LabProject()).After();
            source = Reference(source, "reference.two", 1).After();
            var other = new ComponentInstanceId("reference.two");
            var next = WorkbenchTopologyCommands.RemoveComponent(source, new ComponentInstanceId("reference.one")).After();
            Check(next.BreadboardSeats.TryGet(PinId.Of(other, "ref"), out var seat) && seat.Equals(Hole(source, 1)), "deleting first marker preserves exact second-marker aperture");
            Check(next.BreadboardSeats.IsOccupied(Hole(source, 1)), "unrelated marker contact stays reserved");
        }

        private static void NamedNetPreserved()
        {
            var source = Native();
            var net = new NetId("authored.unconnected");
            source.Graph.AddNet(net, false);
            var next = WorkbenchTopologyCommands.RemoveComponent(source, Owner).After();
            Check(next.Graph.Net(net) != null, "ordinary deletion cannot erase isolated user-named net");
            Check(!next.Graph.Net(net).IsGround, "ordinary deletion cannot change isolated named-net role");
        }

        private static void AuthoredRootPreserved()
        {
            var source = Native();
            var net = new NetId("authored.root");
            source.Graph.AddNet(net, true);
            var next = WorkbenchTopologyCommands.RemoveComponent(source, Owner).After();
            Check(next.Graph.Net(net) != null && next.Graph.Net(net).IsGround, "ordinary deletion retains explicit isolated logical ground root");
            Check(next.Graph.Ground.Id == net, "ordinary deletion does not choose a different ground domain");
        }

        private static void BreadboardEmptyNet()
        {
            var source = Native();
            var net = new NetId("bb.deletion.empty");
            source.Graph.AddNet(net, false);
            var next = WorkbenchTopologyCommands.RemoveComponent(source, Owner).After();
            Check(next.Graph.Net(net) == null, "deletion prunes generated empty breadboard net");
            Check(source.Graph.Net(net) != null, "generated-net cleanup is private until publication");
        }

        private static void DatumRoot()
        {
            var source = Reference(new LabProject()).After();
            var datum = new ComponentInstanceId("reference.one");
            var net = source.Graph.NetOf(PinId.Of(datum, "ref"));
            var next = WorkbenchTopologyCommands.RemoveComponent(source, datum).After();
            Check(next.Graph.Net(net) != null, "datum deletion preserves named datum net for deliberate reuse");
            Check(!next.Graph.Net(net).IsGround, "empty datum deletion removes obsolete root flag");
            Check(next.Graph.Ground == null, "datum deletion does not invent replacement ground root");
        }

        private static void OtherDatumRoot()
        {
            var source = Reference(new LabProject()).After();
            source = Reference(source, "reference.two", 1).After();
            var next = WorkbenchTopologyCommands.RemoveComponent(source, new ComponentInstanceId("reference.two")).After();
            Check(next.Graph.Ground != null && next.Graph.Ground.Id == source.Graph.Ground.Id, "deleting nonroot datum preserves original ground identity");
            Check(next.Graph.Component(new ComponentInstanceId("reference.one")) != null, "deleting nonroot datum preserves original marker owner");
        }

        private static void PrivatePlan()
        {
            var source = Native();
            string saved = source.ToJson();
            var plan = WorkbenchTopologyCommands.RemoveComponent(source, Owner);
            var candidate = plan.After();
            candidate.AmbientCelsius += 5;
            Check(source.ToJson() == saved, "deletion plan creation and accessor edits leave source unchanged");
            Check(plan.After().AmbientCelsius == source.AmbientCelsius, "deletion plan candidate is immutable behind detached accessor");
            Check(plan.MatchesBefore(source), "deletion plan retains exact before readback guard");
        }

        private static void StalePlan()
        {
            var source = Native();
            var plan = WorkbenchTopologyCommands.RemoveComponent(source, Owner);
            source.AmbientCelsius += 5;
            var workspace = new Workspace(source);
            var publisher = new ProjectDocumentPublisher();
            var receipt = publisher.Publish(plan, workspace.Read, workspace.Publish);
            Is(receipt, ProjectPublicationOutcome.RefusedBeforePublication, "stale deletion plan");
            Check(workspace.Publications == 0, "stale deletion cannot erase a newer live component");
            Equal(workspace.Current, source, "stale deletion preserves exact current document");
        }

        private static void History()
        {
            var workspace = new Workspace(Native());
            var before = workspace.Read();
            var plan = WorkbenchTopologyCommands.RemoveComponent(before, Owner);
            var journal = new ProjectPublicationJournal(before);
            journal.Apply(plan.Label, before, p => plan.After(), workspace.Read, workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "deletion undo restores owner, values and pose in one entry");
            journal.Redo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, plan.After(), "deletion redo restores exact complete removal candidate");
        }

        private static void RemoveAfterValueEdit()
        {
            var workspace = new Workspace(Native());
            var before = workspace.Read();
            var journal = new ProjectPublicationJournal(before);
            var value = WorkbenchValueCommands.Nominal(before, Owner, 4700, Evidence);
            journal.Apply(value.Label, before, p => value.Candidate(), workspace.Read, workspace.Publish).RequireAccepted();
            var changed = workspace.Read();
            var deletion = WorkbenchTopologyCommands.RemoveComponent(changed, Owner);
            journal.Apply(deletion.Label, changed, p => deletion.After(), workspace.Read, workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Check(Value(workspace.Current).Primary.Typ == 4700, "undo deletion restores most recent value, not pre-editor default");
            journal.Undo(workspace.Read, workspace.Publish).RequireAccepted();
            Equal(workspace.Current, before, "undo after deletion continues through preceding native value edit");
        }

        private static void StrictReopen()
        {
            foreach(var source in new[] {Native(), Project(Primitive())})
            {
                var candidate = WorkbenchTopologyCommands.RemoveComponent(source, Owner).After();
                Check(LabProject.FromJson(candidate.ToJson()).Ok, "complete removal candidate passes strict persistence reopen");
                Check(candidate.State == null, "complete removal invalidates saved runtime observations without recomputation");
            }
        }
    }
}
