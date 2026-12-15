using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class FriendlyTerminalWiringTests
    {
        public static void Run()
        {
            EmptyDocument();
            TerminalInventory();
            HumanLabels();
            Filtering();
            QueueAndReset();
            AtomicAssignment();
            SourceIsolation();
            StaleDraft();
            DuplicateReferences();
            EncodedIdentities();
            BatchAssignment();
            NoImplicitDatum();
            NoWireGeometry();
            InvalidChoices();
            UndoableAdoption();
            SerializedChoices();
        }

        private static ProjectPhysicalPart Part()
        {
            return new AnalogCatalog().Entries.First(entry => entry.IsPhysical
                && entry.PhysicalPart.Construction().Analog?.Semiconductor != null).PhysicalPart;
        }

        private static LabProject Project(string owner = "student.transistor")
        {
            var project = ProjectPhysicalEdits.Add(new LabProject(), new ComponentInstanceId(owner), Part(),
                new Placement(.12, .08, .03, 0), "Q1");
            project.Graph.AddNet(new NetId("student.signal"), false).Name = "Signal";
            project.Graph.AddNet(new NetId("student.return"), false).Name = "Return";
            return project;
        }

        private static FriendlyTerminal First(FriendlyTerminalWiring draft)
        {
            return draft.Terminals.First();
        }

        private static FriendlyNetChoice Signal(FriendlyTerminalWiring draft)
        {
            return draft.Nets.Single(net => net.Id == new NetId("student.signal"));
        }

        private static FriendlyNetChoice Return(FriendlyTerminalWiring draft)
        {
            return draft.Nets.Single(net => net.Id == new NetId("student.return"));
        }

        private static void EmptyDocument()
        {
            var project = new LabProject();
            var draft = new FriendlyTerminalWiring(project);
            SelfTestHost.Check(draft.Terminals.Count == 0, "empty project does not acquire invented terminals");
            SelfTestHost.Check(draft.Nets.Count == project.Graph.NetCount, "empty terminal view uses only real graph nets");
            SelfTestHost.Check(draft.PendingCount == 0, "empty draft has no hidden connections");
            SelfTestHost.Check(draft.Search("").Count == 0, "empty terminal search is well defined");
            SelfTestHost.Check(draft.Changes().Count == 0, "empty view has no differences");
            SelfTestHost.Check(draft.Describe().Contains("unchanged", StringComparison.Ordinal), "empty review states graph is unchanged");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Plan(), "an empty selection is not applied as an unexplained harness");
        }

        private static void TerminalInventory()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var component = project.Graph.Components.Single();
            var part = project.PhysicalParts.Require(component.Id);
            SelfTestHost.Check(draft.Terminals.Count == part.Pins.Count, "one visible row per actual retained package terminal");
            SelfTestHost.Check(draft.Terminals.Select(terminal => terminal.Pin).Distinct().Count() == draft.Terminals.Count,
                "friendly rows never duplicate terminal identity");
            foreach (var terminal in draft.Terminals)
            {
                SelfTestHost.Check(terminal.Owner == component.Id, "visible terminal carries real typed component owner");
                SelfTestHost.Check(component.HasPin(terminal.PinName), "visible terminal label comes from actual pin contract");
                SelfTestHost.Check(terminal.Pin == PinId.Of(component.Id, terminal.PinName), "pin encoding is round-tripped through authoritative API");
                SelfTestHost.Check(terminal.CurrentNet == project.Graph.NetOf(terminal.Pin), "current net is read from authoritative graph");
                SelfTestHost.Check(!terminal.IsSeated, "bench component is not falsely marked breadboard seated");
                SelfTestHost.Check(!draft.IsPending(terminal.Pin), "loading real terminals never queues assignments");
                var destination = draft.Destination(terminal.Pin);
                SelfTestHost.Check(terminal.CurrentNet.IsEmpty ? destination == null : destination.Id == terminal.CurrentNet,
                    "initial destination reflects existing graph rather than a guessed ground");
            }
        }

        private static void HumanLabels()
        {
            var draft = new FriendlyTerminalWiring(Project());
            foreach (var terminal in draft.Terminals)
            {
                SelfTestHost.Check(terminal.Reference == "Q1", "human reference is used for terminal discovery");
                SelfTestHost.Check(terminal.PartName == Part().Name, "terminal row names selected retained part");
                SelfTestHost.Check(terminal.Label.Contains(terminal.PinName, StringComparison.Ordinal), "human terminal label includes pin name");
                SelfTestHost.Check(terminal.Label.Contains("Q1", StringComparison.Ordinal), "human terminal label includes component reference");
                SelfTestHost.Check(terminal.Label.Contains(terminal.Owner.Value, StringComparison.Ordinal),
                    "internal owner shown as disambiguation without making it mandatory input");
                SelfTestHost.Check(terminal.ToString() == terminal.Label, "combo presentation uses readable terminal label");
            }
            foreach (var net in draft.Nets)
            {
                SelfTestHost.Check(net.ToString() == net.Label, "combo presentation uses readable net label");
                SelfTestHost.Check(net.Label.Contains(net.Id.Value, StringComparison.Ordinal), "net identity disambiguates duplicate names");
                SelfTestHost.Check(net.TerminalCount >= 0, "net choice states actual nonnegative terminal count");
            }
            SelfTestHost.Check(Signal(draft).Name == "Signal", "net friendly name is retained independently from identity");
            SelfTestHost.Check(Return(draft).Name == "Return", "return label does not imply ground semantics");
        }

        private static void Filtering()
        {
            var draft = new FriendlyTerminalWiring(Project());
            var first = First(draft);
            SelfTestHost.Check(draft.Search("").Count == draft.Terminals.Count, "blank search shows all real terminals");
            SelfTestHost.Check(draft.Search(null).Count == draft.Terminals.Count, "null terminal query is treated as blank");
            SelfTestHost.Check(draft.Search("Q1").Count == draft.Terminals.Count, "reference search finds package terminals");
            SelfTestHost.Check(draft.Search("q1").Count == draft.Terminals.Count, "reference search ignores case for discovery only");
            SelfTestHost.Check(draft.Search(first.PartName).Count == draft.Terminals.Count, "part name search finds actual terminals");
            SelfTestHost.Check(draft.Search(first.Family).Count == draft.Terminals.Count, "family search finds actual terminals");
            SelfTestHost.Check(draft.Search("does-not-exist").Count == 0, "unknown terminal search does not fabricate suggestions");
            SelfTestHost.Check(draft.Search("Q1 does-not-exist").Count == 0, "all search words must match");
            SelfTestHost.Check(draft.Search("", false, true).Count == draft.Terminals.Count,
                "editable-only filter keeps ordinary bench terminals");
            SelfTestHost.Check(draft.Search("", true).All(terminal => terminal.CurrentNet.IsEmpty),
                "unconnected-only filter is based on graph membership, not label spelling");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Search(new string('x', 401)), "terminal query size is bounded");
        }

        private static void QueueAndReset()
        {
            var draft = new FriendlyTerminalWiring(Project());
            var terminal = First(draft);
            draft.Assign(terminal.Pin, Signal(draft).Id);
            SelfTestHost.Check(draft.PendingCount == 1, "one explicit destination queues one change");
            SelfTestHost.Check(draft.IsPending(terminal.Pin), "queued terminal is marked pending");
            SelfTestHost.Check(draft.Destination(terminal.Pin).Id == Signal(draft).Id, "queued destination is shown before application");
            draft.Assign(terminal.Pin, Return(draft).Id);
            SelfTestHost.Check(draft.PendingCount == 1, "changing a queued terminal replaces its destination without duplicate row");
            SelfTestHost.Check(draft.Destination(terminal.Pin).Id == Return(draft).Id, "queue contains latest explicit choice");
            draft.Reset(terminal.Pin);
            SelfTestHost.Check(draft.PendingCount == 0 && !draft.IsPending(terminal.Pin), "single reset removes only queued assignment");
            SelfTestHost.Check(draft.Destination(terminal.Pin)?.Id == (terminal.CurrentNet.IsEmpty ? (NetId?)null : terminal.CurrentNet),
                "single reset restores original graph destination");
            foreach (var row in draft.Terminals)
                draft.Assign(row.Pin, Signal(draft).Id);
            SelfTestHost.Check(draft.PendingCount > 0, "multiple terminal choices can be queued");
            draft.ResetAll();
            SelfTestHost.Check(draft.PendingCount == 0 && draft.Changes().Count == 0, "clear queue does not keep hidden assignments");
        }

        private static void AtomicAssignment()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var terminal = First(draft);
            draft.Assign(terminal.Pin, Signal(draft).Id);
            var plan = draft.Plan();
            SelfTestHost.Check(plan.Connections.Count == 1, "simple chooser creates existing harness plan");
            SelfTestHost.Check(plan.CreateNets.Count == 0, "named choices cannot implicitly create nets");
            SelfTestHost.Check(plan.Routes.Count == 0, "electrical assignment cannot invent physical routes");
            var result = draft.ApplyTo(project);
            SelfTestHost.Check(result.Graph.NetOf(terminal.Pin) == Signal(draft).Id, "atomic application changes real main graph");
            SelfTestHost.Check(result.Graph.ComponentCount == project.Graph.ComponentCount, "wiring transaction cannot add components");
            SelfTestHost.Check(result.Graph.NetCount == project.Graph.NetCount, "wiring transaction retains exact net inventory");
            SelfTestHost.Check(result.PhysicalParts.Count == project.PhysicalParts.Count, "wiring transaction retains constitutive inventory");
            foreach (var row in draft.Terminals.Where(row => row.Pin != terminal.Pin))
                SelfTestHost.Check(result.Graph.NetOf(row.Pin) == row.CurrentNet, "unselected terminal keeps actual connectivity");
        }

        private static void SourceIsolation()
        {
            var project = Project();
            string before = project.ToJson();
            var draft = new FriendlyTerminalWiring(project);
            draft.Assign(First(draft).Pin, Signal(draft).Id);
            SelfTestHost.Check(project.ToJson() == before, "queuing does not mutate caller project");
            draft.Describe();
            draft.Changes();
            draft.Plan();
            SelfTestHost.Check(project.ToJson() == before, "review and plan do not mutate caller project");
            var result = draft.ApplyTo(project);
            SelfTestHost.Check(project.ToJson() == before, "successful harness returns new document without modifying caller");
            SelfTestHost.Check(!ReferenceEquals(result, project), "friendly harness adoption is copy based");
            SelfTestHost.Check(draft.PendingCount == 1, "core draft retains receipt until UI reloads staged document");
            var reloaded = new FriendlyTerminalWiring(result);
            SelfTestHost.Check(reloaded.PendingCount == 0, "reloaded document starts with no queued choices");
        }

        private static void StaleDraft()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            draft.Assign(First(draft).Pin, Signal(draft).Id);
            project.Graph.Net(Signal(draft).Id).Name = "Renamed after terminal list loaded";
            string changed = project.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.ApplyTo(project),
                "stale choices cannot overwrite a staged document that changed after loading");
            SelfTestHost.Check(project.ToJson() == changed, "stale refusal preserves current document");
            SelfTestHost.Check(draft.PendingCount == 1, "stale refusal leaves choices available for review");
            var fresh = new FriendlyTerminalWiring(project);
            fresh.Assign(First(fresh).Pin, Signal(fresh).Id);
            SelfTestHost.Check(fresh.ApplyTo(project).Graph.NetOf(First(fresh).Pin) == Signal(fresh).Id,
                "reloading updated document permits explicit reapplication");
        }

        private static void DuplicateReferences()
        {
            var project = Project("first.device");
            project = ProjectPhysicalEdits.Add(project, new ComponentInstanceId("second.device"), Part(),
                new Placement(.18, .08, .03, 0), "Q1");
            project.Graph.Net(new NetId("student.signal")).Name = "Duplicate net name";
            project.Graph.Net(new NetId("student.return")).Name = "Duplicate net name";
            var draft = new FriendlyTerminalWiring(project);
            var owners = draft.Search("Q1").Select(terminal => terminal.Owner).Distinct().ToArray();
            SelfTestHost.Check(owners.Length == 2, "duplicate human references remain discoverable without aliasing owners");
            SelfTestHost.Check(draft.Terminals.Select(terminal => terminal.Label).Distinct().Count() == draft.Terminals.Count,
                "duplicate reference labels include typed-identity disambiguation");
            SelfTestHost.Check(Signal(draft).Label != Return(draft).Label, "duplicate net names remain distinguishable in combo");
            var first = draft.Terminals.First(terminal => terminal.Owner == owners[0]);
            var second = draft.Terminals.First(terminal => terminal.Owner == owners[1]);
            draft.Assign(first.Pin, Signal(draft).Id);
            draft.Assign(second.Pin, Return(draft).Id);
            var result = draft.ApplyTo(project);
            SelfTestHost.Check(result.Graph.NetOf(first.Pin) == Signal(draft).Id, "first duplicate reference gets explicitly selected destination");
            SelfTestHost.Check(result.Graph.NetOf(second.Pin) == Return(draft).Id, "second duplicate reference does not reuse first display-label identity");
        }

        private static void EncodedIdentities()
        {
            var project = Project("student.part.with.dots");
            var draft = new FriendlyTerminalWiring(project);
            foreach (var terminal in draft.Terminals)
            {
                SelfTestHost.Check(terminal.Owner.Value == "student.part.with.dots", "friendly chooser preserves dotted owner identity");
                SelfTestHost.Check(terminal.PinName == terminal.Pin.PinName, "friendly chooser uses decoded terminal API");
                draft.Assign(terminal.Pin, Signal(draft).Id);
            }
            var result = draft.ApplyTo(project);
            SelfTestHost.Check(draft.Terminals.All(terminal => result.Graph.NetOf(terminal.Pin) == Signal(draft).Id),
                "encoded owner terminals are connected without splitting rendered IDs");
            var part = new AnalogCatalog().Entries.Where(entry => entry.IsPhysical)
                .Select(entry => entry.PhysicalPart).First(item => item.Pins.Contains("IN+"));
            var plusProject = ProjectPhysicalEdits.Add(new LabProject(), new ComponentInstanceId("amplifier.with.dots"), part,
                new Placement(.12, .08, .03, 0), "U1");
            plusProject.Graph.AddNet(new NetId("external.signal"), false);
            var plusDraft = new FriendlyTerminalWiring(plusProject);
            var plus = plusDraft.Terminals.Single(terminal => terminal.PinName == "IN+");
            plusDraft.Assign(plus.Pin, new NetId("external.signal"));
            var next = plusDraft.ApplyTo(plusProject);
            SelfTestHost.Check(next.Graph.NetOf(PinId.Of(plus.Owner, "IN+")) == new NetId("external.signal"),
                "plus-sign terminal is never interpreted as an expression or encoded-string fragment");
        }

        private static void BatchAssignment()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var rows = draft.Terminals.ToArray();
            for (int i = 0; i < rows.Length; i++)
                draft.Assign(rows[i].Pin, i % 2 == 0 ? Signal(draft).Id : Return(draft).Id);
            var changes = draft.Changes();
            SelfTestHost.Check(changes.Count == rows.Length, "review includes each queued terminal once");
            SelfTestHost.Check(changes.All(change => change.ChangesConnectivity), "queued inventory excludes original-destination no-ops");
            SelfTestHost.Check(changes.Select(change => change.Terminal.Pin).Distinct().Count() == changes.Count,
                "batch differences have unique real terminal identities");
            var result = draft.ApplyTo(project);
            for (int i = 0; i < rows.Length; i++)
            {
                var expected = i % 2 == 0 ? Signal(draft).Id : Return(draft).Id;
                SelfTestHost.Check(result.Graph.NetOf(rows[i].Pin) == expected, "complete batch applied to actual graph");
            }
            SelfTestHost.Check(draft.Describe().Contains("intentionally joins", StringComparison.Ordinal),
                "review warns that sharing a destination intentionally creates electrical connectivity");
        }

        private static void NoImplicitDatum()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var before = project.Graph.Nets.Where(net => net.IsGround).Select(net => net.Id).ToArray();
            var terminal = First(draft);
            draft.Assign(terminal.Pin, Return(draft).Id);
            var next = draft.ApplyTo(project);
            SelfTestHost.Check(next.Graph.Nets.Where(net => net.IsGround).Select(net => net.Id).SequenceEqual(before),
                "named Return choice cannot become a hidden datum operation");
            SelfTestHost.Check(!next.Graph.Net(Return(draft).Id).IsGround, "return label does not silently ground destination");
            SelfTestHost.Check(!Return(draft).IsDatum, "combo communicates actual datum flag, not inferred label meaning");
            SelfTestHost.Check(draft.Describe().Contains("No wire geometry, datum", StringComparison.Ordinal),
                "review states no inferred datum or drawing semantics");
        }

        private static void NoWireGeometry()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var terminal = First(draft);
            draft.Assign(terminal.Pin, Signal(draft).Id);
            var change = draft.Changes().Single();
            SelfTestHost.Check(change.RemovedRoutes == 0, "unrouted bench terminal has no fabricated route removals");
            SelfTestHost.Check(change.ToString().Contains(terminal.PinName, StringComparison.Ordinal), "review names actual terminal");
            SelfTestHost.Check(change.ToString().Contains(Signal(draft).Label, StringComparison.Ordinal), "review names actual chosen net");
            SelfTestHost.Check(draft.ApplyTo(project).WireRoutes.Routes.Count() == project.WireRoutes.Routes.Count(),
                "ordinary assignment cannot draw new routes without explicit route operation");
        }

        private static void InvalidChoices()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => new FriendlyTerminalWiring(null), "terminal chooser needs actual document");
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var terminal = First(draft);
            var unknown = PinId.Of(new ComponentInstanceId("missing.part"), "P");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Assign(unknown, Signal(draft).Id), "unknown terminal cannot be queued");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Assign(terminal.Pin, new NetId("unknown.net")),
                "unknown net cannot be created by a friendly label");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Assign(terminal.Pin, default(NetId)), "empty destination cannot mean hidden disconnection");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Reset(unknown), "unknown terminal reset refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Destination(unknown), "unknown terminal lookup refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.IsPending(unknown), "unknown terminal has no invented queue status");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => draft.ApplyTo(null), "application needs current actual staged graph");
            SelfTestHost.Check(draft.PendingCount == 0, "invalid chooser operations leave no queued connection");
        }

        private static void UndoableAdoption()
        {
            var project = Project();
            var session = new ProjectPhysicalEditSession(project);
            var draft = new FriendlyTerminalWiring(session.Snapshot());
            var terminal = First(draft);
            draft.Assign(terminal.Pin, Signal(draft).Id);
            bool changed = session.Apply("Student terminal selection", current => draft.ApplyTo(current));
            SelfTestHost.Check(changed, "friendly wiring is one real staged document edit");
            SelfTestHost.Check(session.CanUndo, "friendly wiring has existing complete-document undo");
            SelfTestHost.Check(session.Snapshot().Graph.NetOf(terminal.Pin) == Signal(draft).Id,
                "session contains actual selected connectivity");
            SelfTestHost.Check(session.Undo().Graph.NetOf(terminal.Pin) == terminal.CurrentNet,
                "undo restores original graph membership rather than only text controls");
            SelfTestHost.Check(session.CanRedo, "friendly wiring can be redone through existing receipt");
            SelfTestHost.Check(session.Redo().Graph.NetOf(terminal.Pin) == Signal(draft).Id,
                "redo restores complete chosen graph membership");
            SelfTestHost.Check(project.Graph.NetOf(terminal.Pin) == terminal.CurrentNet,
                "even undoable staging has not adopted owner source document");
        }

        private static void SerializedChoices()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var terminal = First(draft);
            draft.Assign(terminal.Pin, Signal(draft).Id);
            var edited = draft.ApplyTo(project);
            var reopened = LabProject.FromJson(edited.ToJson());
            SelfTestHost.Check(reopened.Ok, "edited wiring project strictly reopens");
            var choices = new FriendlyTerminalWiring(reopened.Project);
            var row = choices.Terminals.Single(item => item.Pin == terminal.Pin);
            SelfTestHost.Check(row.CurrentNet == Signal(draft).Id, "friendly wiring persists through existing project format");
            SelfTestHost.Check(choices.Destination(row.Pin).Id == row.CurrentNet, "reopened chooser reflects retained graph");
            SelfTestHost.Check(choices.PendingCount == 0, "serialized connectivity is not mistaken for pending UI work");
            choices.Assign(row.Pin, row.CurrentNet);
            SelfTestHost.Check(choices.PendingCount == 0, "choosing current net cancels rather than queues a no-op");
            SelfTestHost.Check(choices.Changes().Count == 0, "same-net choice has no misleading electrical difference");
        }
    }
}
