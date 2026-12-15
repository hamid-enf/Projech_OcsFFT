using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitReviewSnapshotTests
    {
        public static void Run()
        {
            Empty();
            Inventory();
            ComponentDetails();
            TerminalDetails();
            NetDetails();
            RouteDetails();
            Lookup();
            Relationships();
            SnapshotIsolation();
            DuplicateLabels();
            DottedOwnersAndPlusPins();
            ReadOnlyCollections();
            StableOrdering();
            PrescribedNotSolved();
        }

        private static void Empty()
        {
            var snapshot = CircuitReviewSnapshot.Inspect(new LabProject());
            SelfTestHost.Check(snapshot.Rows.Count == 0, "empty document has no invented inventory or findings");
            SelfTestHost.Check(snapshot.Counts.Components == 0 && snapshot.Counts.Terminals == 0, "empty review counts no components or pins");
            SelfTestHost.Check(snapshot.Counts.Nets == 0 && snapshot.Counts.Routes == 0, "empty review counts no nets or routes");
            SelfTestHost.Check(snapshot.Findings.Count == 0, "empty document is not assigned a fake missing-datum failure");
            SelfTestHost.Check(snapshot.Matches(new LabProject()), "equivalent empty documents match review snapshot");
            SelfTestHost.Check(!snapshot.Matches(null), "missing current project cannot match an inspection");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => CircuitReviewSnapshot.Inspect(null), "review requires an actual document");
        }

        private static void Inventory()
        {
            var project = CircuitReviewFixture.Create(route: true);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            SelfTestHost.Check(snapshot.Counts.Components == 2, "review includes actual placed components");
            SelfTestHost.Check(snapshot.Counts.Terminals == 4, "review includes exact retained pin inventory");
            SelfTestHost.Check(snapshot.Counts.Nets == 3, "review includes explicit empty nets as well as populated nets");
            SelfTestHost.Check(snapshot.Counts.Routes == 1, "review includes actual authored route inventory");
            SelfTestHost.Check(snapshot.Counts.Retained == 2, "review distinguishes retained construction records");
            SelfTestHost.Check(snapshot.Counts.Disconnected == 1, "review counts unconnected actual terminal");
            SelfTestHost.Check(snapshot.Counts.Seated == 0, "bench poses do not become inferred breadboard seats");
            SelfTestHost.Check(snapshot.Rows.Select(row => row.Key).Distinct(StringComparer.Ordinal).Count() == snapshot.Rows.Count,
                "all inventory and finding keys are unique");
            SelfTestHost.Check(snapshot.Counts.Findings == snapshot.Findings.Count, "summary finding count is exact inventory size");
            SelfTestHost.Check(snapshot.Counts.Summary.Contains("2 components", StringComparison.Ordinal), "summary names actual component count");
            SelfTestHost.Check(snapshot.Counts.Summary.Contains("1 authored routes", StringComparison.Ordinal), "summary labels routes as authored presentation");
        }

        private static void ComponentDetails()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var row = snapshot.Component(CircuitReviewFixture.First);
            SelfTestHost.Check(row.Kind == CircuitReviewKind.Component, "component lookup resolves correct inventory category");
            SelfTestHost.Check(row.Reference == "R2", "review uses saved human component reference");
            SelfTestHost.Check(row.Name == CircuitReviewFixture.Part().Name, "review uses retained component display name");
            SelfTestHost.Check(row.Tags.Contains("retained") && row.Tags.Contains("analog"), "retained analog classification is visible");
            SelfTestHost.Check(row.Target.Component == CircuitReviewFixture.First, "component row carries typed identity");
            SelfTestHost.Check(row.Target.Pin == null && row.Target.Route == null, "component target does not invent a terminal or route");
            SelfTestHost.Check(row.Detail.Contains("Actual definition:", StringComparison.Ordinal), "component detail identifies actual graph definition");
            SelfTestHost.Check(row.Detail.Contains("Placement m:", StringComparison.Ordinal), "component detail states saved physical pose");
            SelfTestHost.Check(row.Detail.Contains("Optional simple-editor inputs:", StringComparison.Ordinal), "component detail discloses available existing parameter controls");
            SelfTestHost.Check(row.Detail.Contains("UserDefined", StringComparison.Ordinal), "coefficient evidence is exposed without manufacturer promotion");
            SelfTestHost.Check(row.Related.Count == 2, "component detail links each external terminal");
            SelfTestHost.Check(row.Related.All(target => target.Pin.HasValue), "component terminal links retain typed pins");
        }

        private static void TerminalDetails()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var pin = CircuitReviewFixture.Pin(CircuitReviewFixture.First, "P");
            var row = snapshot.Terminal(pin);
            SelfTestHost.Check(row.Name == "P" && row.Reference == "R2", "terminal row separates pin label from human reference");
            SelfTestHost.Check(row.Target.Pin == pin && row.Target.Component == CircuitReviewFixture.First,
                "terminal navigation retains actual pin and owner");
            SelfTestHost.Check(row.Target.Net == CircuitReviewFixture.Signal, "connected terminal target includes actual net identity");
            SelfTestHost.Check(row.NetName == "Signal", "connected terminal displays actual human net name");
            SelfTestHost.Check(row.Tags.Contains("connected") && !row.Tags.Contains("disconnected"), "connected state is graph membership");
            SelfTestHost.Check(row.Related.Any(target => target.Route == CircuitReviewFixture.Route), "terminal links actual authored route endpoint");
            SelfTestHost.Check(row.Related.Any(target => target.Net == CircuitReviewFixture.Signal), "terminal links actual main net");
            SelfTestHost.Check(row.Detail.Contains("R1 / P", StringComparison.Ordinal), "terminal detail lists real other net member");
            var disconnected = snapshot.Terminal(CircuitReviewFixture.Pin(CircuitReviewFixture.Second, "N"));
            SelfTestHost.Check(disconnected.Target.Net == null, "unconnected terminal has no fictional zero or return net target");
            SelfTestHost.Check(disconnected.NetName == "Unconnected", "unconnected state is readable without internal IDs");
            SelfTestHost.Check(disconnected.State == "Unconnected", "unconnected terminal remains explicit in inventory");
        }

        private static void NetDetails()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var signal = snapshot.Net(CircuitReviewFixture.Signal);
            SelfTestHost.Check(signal.Target.Net == CircuitReviewFixture.Signal, "net row carries exact graph identity");
            SelfTestHost.Check(signal.Related.Count == 2, "net related inventory includes actual two member terminals");
            SelfTestHost.Check(signal.Detail.Contains("Saved authored routes on net: 1", StringComparison.Ordinal), "net detail uses existing topology route count");
            SelfTestHost.Check(signal.Detail.Contains("Saved visible-route groups: 1", StringComparison.Ordinal), "net detail distinguishes visible route group count");
            var empty = snapshot.Net(CircuitReviewFixture.Empty);
            SelfTestHost.Check(empty.Tags.Contains("empty"), "declared empty net is labelled empty");
            SelfTestHost.Check(empty.Related.Count == 0, "empty net does not gain synthetic member terminals");
            var singleton = snapshot.Net(CircuitReviewFixture.Return);
            SelfTestHost.Check(singleton.Tags.Contains("singleton"), "one-terminal return is identified by actual member count");
            SelfTestHost.Check(!singleton.Tags.Contains("datum"), "human Return label does not confer datum semantics");
        }

        private static void RouteDetails()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var row = snapshot.Route(CircuitReviewFixture.Route);
            SelfTestHost.Check(row.Tags.Contains("backed"), "saved route common-net backing is inspected");
            SelfTestHost.Check(row.Target.Route == CircuitReviewFixture.Route, "route row carries actual authored route ID");
            SelfTestHost.Check(row.Related.Count(target => target.Pin.HasValue) == 2, "route links both actual terminal endpoints");
            SelfTestHost.Check(row.Detail.Contains("Authored control points: 1", StringComparison.Ordinal), "route detail describes authored controls");
            SelfTestHost.Check(row.Detail.Contains("not a verified conductor gauge", StringComparison.Ordinal), "appearance radius is not promoted to electrical gauge");
            SelfTestHost.Check(row.Detail.Contains("Authored-control polyline:", StringComparison.Ordinal), "route length is labelled authored-control approximation");
            SelfTestHost.Check(row.Detail.Contains("not inferred", StringComparison.Ordinal), "route inspection retains existing unknown electrical qualifications");
        }

        private static void Lookup()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            foreach (var row in snapshot.Rows)
                SelfTestHost.Check(ReferenceEquals(snapshot.Require(row.Key), row), "stable key lookup returns same immutable row");
            foreach (var row in snapshot.Rows.Where(row => row.Kind != CircuitReviewKind.Finding))
                SelfTestHost.Check(ReferenceEquals(snapshot.Resolve(row.Target), row), "typed target resolves exact inventory object");
            SelfTestHost.CheckThrows<ArgumentException>(() => snapshot.Require("missing"), "unknown row keys are not parsed into guessed objects");
            SelfTestHost.CheckThrows<ArgumentException>(() => snapshot.Require(null), "null row key is refused explicitly");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => snapshot.Resolve(null), "typed navigation needs a real target");
            SelfTestHost.CheckThrows<ArgumentException>(() => snapshot.Component(new ComponentInstanceId("missing")), "missing component lookup refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => snapshot.Terminal(PinId.Of(CircuitReviewFixture.First, "missing")), "missing terminal lookup refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => snapshot.Net(new NetId("missing")), "missing net lookup refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => snapshot.Route(new WireRouteId("missing")), "missing route lookup refused");
        }

        private static void Relationships()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var pin = snapshot.Terminal(CircuitReviewFixture.Pin(CircuitReviewFixture.First, "P"));
            var related = snapshot.RelatedTo(pin.Target);
            SelfTestHost.Check(related.Contains(pin), "terminal relationship includes selected actual terminal");
            SelfTestHost.Check(related.Contains(snapshot.Component(CircuitReviewFixture.First)), "terminal relationship links its owner");
            SelfTestHost.Check(related.Contains(snapshot.Net(CircuitReviewFixture.Signal)), "terminal relationship links its main net");
            SelfTestHost.Check(related.Contains(snapshot.Route(CircuitReviewFixture.Route)), "terminal relationship links endpoint route");
            SelfTestHost.Check(!related.Contains(snapshot.Terminal(CircuitReviewFixture.Pin(CircuitReviewFixture.First, "N"))),
                "specific terminal target does not expand to every pin on same owner");
            var netRelated = snapshot.RelatedTo(snapshot.Net(CircuitReviewFixture.Signal).Target);
            SelfTestHost.Check(netRelated.Contains(pin), "net relationship includes graph terminal member");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => snapshot.RelatedTo(null), "related search requires actual target");
        }

        private static void SnapshotIsolation()
        {
            var project = CircuitReviewFixture.Create(route: true);
            string before = project.ToJson();
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            CircuitReviewFixture.CheckSourceUnchanged(project, before, "snapshot construction");
            project.Graph.Net(CircuitReviewFixture.Signal).Name = "Renamed later";
            SelfTestHost.Check(snapshot.Net(CircuitReviewFixture.Signal).Name == "Signal", "source rename cannot mutate old immutable review");
            SelfTestHost.Check(!snapshot.Matches(project), "snapshot identifies later source mutation");
            var reopened = LabProject.FromJson(before);
            SelfTestHost.Check(reopened.Ok && snapshot.Matches(reopened.Project), "equivalent strictly reopened document matches snapshot");
            var next = CircuitReviewSnapshot.Inspect(project);
            SelfTestHost.Check(next.Net(CircuitReviewFixture.Signal).Name == "Renamed later", "new review reflects explicitly reloaded document");
        }

        private static void DuplicateLabels()
        {
            var project = CircuitReviewFixture.Create();
            project.Graph.Component(CircuitReviewFixture.First).Reference = "R1";
            project.Graph.Net(CircuitReviewFixture.Return).Name = "Signal";
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var first = snapshot.Component(CircuitReviewFixture.First);
            var second = snapshot.Component(CircuitReviewFixture.Second);
            SelfTestHost.Check(first.Reference == second.Reference, "duplicate human references remain unchanged by review");
            SelfTestHost.Check(first.Key != second.Key && first.Target.Label != second.Target.Label,
                "duplicate references keep distinct keys and disambiguated navigation labels");
            var signal = snapshot.Net(CircuitReviewFixture.Signal);
            var other = snapshot.Net(CircuitReviewFixture.Return);
            SelfTestHost.Check(signal.Name == other.Name && signal.Key != other.Key, "duplicate net names do not merge identities");
            SelfTestHost.Check(signal.Target.Label != other.Target.Label, "related net choices carry identity suffix disambiguation");
        }

        private static void DottedOwnersAndPlusPins()
        {
            var part = new AnalogCatalog().Entries.Where(entry => entry.IsPhysical)
                .Select(entry => entry.PhysicalPart).First(item => item.Pins.Contains("IN+"));
            var owner = new ComponentInstanceId("lab.amplifier.with.dots");
            var project = ProjectPhysicalEdits.Add(new LabProject(), owner, part, new Placement(.12, .08, .03, 0), "U1");
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var pin = PinId.Of(owner, "IN+");
            var row = snapshot.Terminal(pin);
            SelfTestHost.Check(row.Name == "IN+", "plus pin is decoded through PinId API rather than expression parsing");
            SelfTestHost.Check(row.Target.Component == owner && row.Target.Pin == pin, "dotted owner navigation retains typed identity");
            SelfTestHost.Check(row.Target.Label.Contains("IN+", StringComparison.Ordinal), "readable label retains actual plus terminal spelling");
            SelfTestHost.Check(snapshot.Resolve(row.Target) == row, "encoded identity resolves without splitting display text");
        }

        private static void ReadOnlyCollections()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            SelfTestHost.Check(((IList<CircuitReviewRow>)snapshot.Rows).IsReadOnly, "inventory collection is immutable to views");
            SelfTestHost.Check(((IList<CircuitReviewRow>)snapshot.Findings).IsReadOnly, "finding inventory is immutable to views");
            var row = snapshot.Component(CircuitReviewFixture.First);
            SelfTestHost.Check(((IList<CircuitReviewTarget>)row.Related).IsReadOnly, "related navigation cannot be rewritten by a view");
            SelfTestHost.Check(((IList<string>)row.Tags).IsReadOnly, "review classifications are read-only snapshots");
            SelfTestHost.CheckThrows<NotSupportedException>(() => ((IList<CircuitReviewRow>)snapshot.Rows).Clear(), "inventory cannot be cleared through cast");
        }

        private static void StableOrdering()
        {
            var project = CircuitReviewFixture.Create(route: true);
            var first = CircuitReviewSnapshot.Inspect(project);
            var second = CircuitReviewSnapshot.Inspect(project);
            SelfTestHost.Check(first.Rows.Select(row => row.Key).SequenceEqual(second.Rows.Select(row => row.Key)),
                "equivalent snapshots have stable document ordering");
            SelfTestHost.Check(first.Findings.Select(row => row.Key).SequenceEqual(second.Findings.Select(row => row.Key)),
                "finding order is stable independently of view clicks");
            SelfTestHost.Check(first.Rows.Where(row => row.Kind == CircuitReviewKind.Component).First().Reference == "R1",
                "component rows sort by readable reference before internal identity");
        }

        private static void PrescribedNotSolved()
        {
            var project = CircuitReviewFixture.Create();
            project.PhysicalSettings = project.PhysicalSettings.WithInitial(CircuitReviewFixture.Signal, 2.5);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var row = snapshot.Net(CircuitReviewFixture.Signal);
            SelfTestHost.Check(row.Detail.Contains("Initial potential: 2.5 V", StringComparison.Ordinal), "review exposes retained prescribed initial potential");
            SelfTestHost.Check(row.Detail.Contains("not a solved result", StringComparison.Ordinal), "initial potential is never described as an operating-point result");
            SelfTestHost.Check(CircuitReviewSnapshot.Disclaimer.Contains("Not solver convergence", StringComparison.Ordinal),
                "snapshot always discloses inspection is not runtime acceptance");
        }
    }
}
