using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitReviewBoundaryTests
    {
        public static void Run()
        {
            MixedNativeInventory();
            NativeRouteCoverage();
            BlankHumanLabels();
            UnicodeLabels();
            SpreadsheetLabels();
            TargetPriority();
            UnknownTarget();
            ImmutableRows();
            CountsAreInventoryOnly();
            RelatedReload();
            HiddenRelatedSelection();
            ReportOrder();
            SourceRoundTrip();
            CultureDetails();
            DiagnosticKeys();
            TargetContracts();
            RowContracts();
        }

        private static ComponentInstanceId AddNative(LabProject project)
        {
            var template = PartLibrary.All.First(part => !part.IsSource);
            var owner = new ComponentInstanceId("native.part.with.dots");
            var editor = new LabEditor(project.Graph);
            var placed = editor.Place(owner, template.Definition, "N1", template.Pins);
            SelfTestHost.Check(placed.Ok, "authored mixed-document fixture uses existing native placement contract");
            project.Placements.Set(owner, new Placement(.24, .08, .03, 0));
            return owner;
        }

        private static void MixedNativeInventory()
        {
            var project = CircuitReviewFixture.Create();
            var owner = AddNative(project);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var row = snapshot.Component(owner);
            SelfTestHost.Check(snapshot.Counts.Components == 3 && snapshot.Counts.Retained == 2,
                "mixed native and retained document counts both without conflating record types");
            SelfTestHost.Check(row.Tags.Contains("native") && !row.Tags.Contains("retained"),
                "native definition is not silently converted into a retained package");
            SelfTestHost.Check(row.State == "Native", "native inventory state is explicit");
            SelfTestHost.Check(row.Detail.Contains("does not substitute", StringComparison.Ordinal),
                "native detail does not claim a physical law adapter was synthesized");
            var graph = project.Graph.Component(owner);
            SelfTestHost.Check(row.Related.Count == graph.Pins.Count, "native component retains actual external pin contract");
            foreach (var pin in graph.Pins)
            {
                var terminal = snapshot.Terminal(PinId.Of(owner, pin.Name));
                SelfTestHost.Check(terminal.Target.Component == owner && terminal.Name == pin.Name,
                    "native terminal has actual typed owner and original pin label");
                SelfTestHost.Check(snapshot.Resolve(terminal.Target) == terminal, "native terminal is navigable even without retained free-wire controls");
            }
        }

        private static void NativeRouteCoverage()
        {
            var project = CircuitReviewFixture.Create();
            var owner = AddNative(project);
            string name = project.Graph.Component(owner).Pins[0].Name;
            var native = PinId.Of(owner, name);
            project.Graph.Connect(native, CircuitReviewFixture.Signal);
            var retained = CircuitReviewFixture.Pin(CircuitReviewFixture.First, "P");
            var routeId = new WireRouteId("native.to.retained");
            project.WireRoutes.Add(new WireRoute(routeId, native, retained, Array.Empty<WireRoutePoint>(),
                WireRoutingMode.Polyline, 0xFF4488DD, .00045));
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var row = snapshot.Route(routeId);
            SelfTestHost.Check(row.Tags.Contains("backed"), "native-to-retained route can have genuine common-net backing");
            SelfTestHost.Check(row.Tags.Contains("endpoint-unavailable"),
                "missing retained geometry support is distinguished from actual electrical connectivity");
            SelfTestHost.Check(!snapshot.Findings.Any(finding => finding.Code == "unbacked-route" && finding.Target.Route == routeId),
                "physical endpoint coverage cannot falsely negate a real main-net connection");
            SelfTestHost.Check(snapshot.Findings.Any(finding => finding.Code == "endpoint-unavailable" && finding.Target.Route == routeId),
                "native physical coverage limitation remains visible with an explicit remedy");
        }

        private static void BlankHumanLabels()
        {
            var project = CircuitReviewFixture.Create();
            project.Graph.Component(CircuitReviewFixture.First).Reference = "";
            project.Graph.Net(CircuitReviewFixture.Signal).Name = "";
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var component = snapshot.Component(CircuitReviewFixture.First);
            var net = snapshot.Net(CircuitReviewFixture.Signal);
            SelfTestHost.Check(component.Reference == CircuitReviewFixture.First.Value,
                "empty human reference falls back to actual identity without changing it");
            SelfTestHost.Check(net.Name == CircuitReviewFixture.Signal.Value, "empty human net name has readable identity fallback");
            SelfTestHost.Check(!snapshot.Findings.Any(row => row.Code == "duplicate-reference"),
                "blank labels are not grouped into an invented duplicate reference conflict");
            SelfTestHost.Check(!snapshot.Findings.Any(row => row.Code == "duplicate-net-name"),
                "blank net names do not merge independent unnamed nets");
            SelfTestHost.Check(component.Target.Label.Contains(CircuitReviewFixture.First.Value, StringComparison.Ordinal),
                "fallback navigation label still disambiguates actual owner");
        }

        private static void UnicodeLabels()
        {
            var project = CircuitReviewFixture.Create();
            project.Graph.Component(CircuitReviewFixture.First).Reference = "مقاومت یک";
            project.Graph.Net(CircuitReviewFixture.Signal).Name = "سیگنال µV";
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var component = snapshot.Component(CircuitReviewFixture.First);
            SelfTestHost.Check(component.Reference == "مقاومت یک", "Persian human reference is retained without transliteration");
            SelfTestHost.Check(snapshot.Net(CircuitReviewFixture.Signal).Name == "سیگنال µV", "Unicode unit-bearing net name remains literal human label");
            var found = new CircuitReviewQuery("ref:\"مقاومت یک\"", kind: CircuitReviewKind.Component).Apply(snapshot.Rows);
            SelfTestHost.Check(found.Count == 1 && found[0] == component, "quoted non-Latin reference is searchable without identity parsing");
            string report = CircuitReviewExport.Report(snapshot, found);
            SelfTestHost.Check(report.Contains("مقاومت یک", StringComparison.Ordinal), "review report retains non-Latin readable reference");
            SelfTestHost.Check(CircuitReviewExport.Csv(snapshot, new[] { component }).Contains("مقاومت یک", StringComparison.Ordinal),
                "CSV does not replace non-Latin human labels with guessed ASCII identifiers");
        }

        private static void SpreadsheetLabels()
        {
            var project = CircuitReviewFixture.Create();
            project.Graph.Component(CircuitReviewFixture.First).Reference = "=1+1";
            project.Graph.Net(CircuitReviewFixture.Signal).Name = "@SUM(1)";
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var row = snapshot.Component(CircuitReviewFixture.First);
            string csv = CircuitReviewExport.Csv(snapshot, new[] { row, snapshot.Net(CircuitReviewFixture.Signal) });
            SelfTestHost.Check(csv.Contains("\"'=1+1\"", StringComparison.Ordinal), "saved formula-like reference exported as spreadsheet literal");
            SelfTestHost.Check(csv.Contains("\"'@SUM(1)\"", StringComparison.Ordinal), "saved formula-like net name exported as spreadsheet literal");
            SelfTestHost.Check(row.Reference == "=1+1", "CSV safety does not mutate actual human reference in inspection");
            SelfTestHost.Check(project.Graph.Net(CircuitReviewFixture.Signal).Name == "@SUM(1)",
                "CSV safety does not sanitize owner graph labels in place");
        }

        private static void TargetPriority()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var pin = CircuitReviewFixture.Pin(CircuitReviewFixture.First, "P");
            var target = new CircuitReviewTarget("same typed endpoint", component: CircuitReviewFixture.First,
                pin: pin, net: CircuitReviewFixture.Signal, route: CircuitReviewFixture.Route);
            SelfTestHost.Check(snapshot.Resolve(target) == snapshot.Terminal(pin), "specific actual terminal takes precedence over owner, net and route");
            var route = new CircuitReviewTarget("route plus net", net: CircuitReviewFixture.Signal, route: CircuitReviewFixture.Route);
            SelfTestHost.Check(snapshot.Resolve(route) == snapshot.Route(CircuitReviewFixture.Route), "route target takes precedence over associated net");
            var net = new CircuitReviewTarget("net plus owner", component: CircuitReviewFixture.First, net: CircuitReviewFixture.Signal);
            SelfTestHost.Check(snapshot.Resolve(net) == snapshot.Net(CircuitReviewFixture.Signal), "actual net target takes precedence over fallback owner");
            SelfTestHost.Check(target.ToString() == "same typed endpoint", "target display label is never used as the navigation identity");
        }

        private static void UnknownTarget()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var target = new CircuitReviewTarget("R2 / P");
            SelfTestHost.CheckThrows<ArgumentException>(() => snapshot.Resolve(target),
                "matching human label alone cannot navigate to a guessed actual terminal");
            var related = snapshot.RelatedTo(target);
            SelfTestHost.Check(related.Count == 0, "label-only target cannot fabricate typed relationships");
            var fallback = new CircuitReviewTarget("unknown pin with real owner", component: CircuitReviewFixture.First,
                pin: PinId.Of(CircuitReviewFixture.First, "missing"));
            SelfTestHost.Check(snapshot.Resolve(fallback) == snapshot.Component(CircuitReviewFixture.First),
                "explicit real owner remains valid fallback when more-specific saved target no longer exists");
        }

        private static void ImmutableRows()
        {
            var target = new CircuitReviewTarget("test", component: CircuitReviewFixture.First);
            var tags = new List<string> { "one", "ONE", "two" };
            var related = new List<CircuitReviewTarget> { target };
            var row = new CircuitReviewRow("row", CircuitReviewKind.Component, "Test", "R", "Family", "State", "Net", "Detail",
                target, related, tags);
            tags.Clear();
            related.Clear();
            SelfTestHost.Check(row.Tags.Count == 2, "row defensively snapshots and case-deduplicates classification tags");
            SelfTestHost.Check(row.Related.Count == 1, "row defensively snapshots related typed objects");
            SelfTestHost.Check(row.SearchText.Contains("Detail", StringComparison.Ordinal), "row precomputes literal search inventory");
            SelfTestHost.Check(row.ToString() == "Test · State", "row display is readable but not an identity serialization");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewRow("", CircuitReviewKind.Component, "Name", "", "", "", "", "", target),
                "row constructor refuses empty stable key");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewRow("key", CircuitReviewKind.Component, "", "", "", "", "", "", target),
                "row constructor refuses unnamed review object");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewRow("key", CircuitReviewKind.Component, "Name", "", "", "", "", "", null),
                "row constructor refuses absent typed navigation object");
        }

        private static void CountsAreInventoryOnly()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var counts = snapshot.Counts;
            SelfTestHost.Check(counts.Errors == snapshot.Findings.Count(row => row.Severity == CircuitReviewSeverity.Error),
                "review error total counts findings, not textual occurrences of error");
            SelfTestHost.Check(counts.Attention == snapshot.Findings.Count(row => row.Severity == CircuitReviewSeverity.Attention),
                "review attention total counts exact structured classification");
            SelfTestHost.Check(!counts.Summary.Contains("accepted", StringComparison.OrdinalIgnoreCase),
                "inventory summary does not call document accepted");
            SelfTestHost.Check(!counts.Summary.Contains("converged", StringComparison.OrdinalIgnoreCase),
                "inventory summary does not imply solver convergence");
        }

        private static void RelatedReload()
        {
            var project = CircuitReviewFixture.Create();
            var workspace = new CircuitReviewWorkspace(project);
            workspace.ShowRelated(workspace.Snapshot.Net(CircuitReviewFixture.Signal).Target);
            workspace.Filter(new CircuitReviewQuery(kind: CircuitReviewKind.Terminal));
            SelfTestHost.Check(workspace.Visible.Count == 2, "authored related filter begins with signal member terminals");
            workspace.Reload(project);
            SelfTestHost.Check(!workspace.HasRelatedFilter, "reloading document explicitly clears old object relationship restriction");
            SelfTestHost.Check(workspace.Visible.Count == 4 && workspace.Query.Kind == CircuitReviewKind.Terminal,
                "reload retains applied literal/category query while clearing old relation scope");
        }

        private static void HiddenRelatedSelection()
        {
            var workspace = new CircuitReviewWorkspace(CircuitReviewFixture.Create());
            var unrelated = workspace.Snapshot.Terminal(CircuitReviewFixture.Pin(CircuitReviewFixture.Second, "N"));
            workspace.Select(unrelated.Key);
            workspace.ShowRelated(workspace.Snapshot.Net(CircuitReviewFixture.Signal).Target);
            SelfTestHost.Check(workspace.Selected == null, "related view clears selection that does not belong to selected actual net");
            workspace.ClearRelated();
            SelfTestHost.Check(workspace.Selected == null, "clearing relation does not guess a replacement selected object");
            SelfTestHost.Check(workspace.HistoryCount == 1, "changing relation scope preserves inspection navigation receipt");
        }

        private static void ReportOrder()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var a = snapshot.Component(CircuitReviewFixture.First);
            var b = snapshot.Component(CircuitReviewFixture.Second);
            string report = CircuitReviewExport.Report(snapshot, new[] { b, a });
            int first = report.IndexOf("Identity: " + b.Key, StringComparison.Ordinal);
            int second = report.IndexOf("Identity: " + a.Key, StringComparison.Ordinal);
            SelfTestHost.Check(first >= 0 && second > first, "text report retains caller's explicit visible ordering");
            string csv = CircuitReviewExport.Csv(snapshot, new[] { b, a });
            SelfTestHost.Check(csv.IndexOf(CircuitReviewExport.Cell(CircuitReviewFixture.Second.Value), StringComparison.Ordinal)
                < csv.IndexOf(CircuitReviewExport.Cell(CircuitReviewFixture.First.Value), StringComparison.Ordinal),
                "CSV retains visible row order rather than re-sorting by internal identity");
        }

        private static void SourceRoundTrip()
        {
            var project = CircuitReviewFixture.Create(route: true);
            var first = CircuitReviewSnapshot.Inspect(project);
            var reopened = LabProject.FromJson(project.ToJson());
            SelfTestHost.Check(reopened.Ok, "authored review fixture uses existing valid project persistence");
            var second = CircuitReviewSnapshot.Inspect(reopened.Project);
            SelfTestHost.Check(first.Rows.Select(row => row.Key).SequenceEqual(second.Rows.Select(row => row.Key)),
                "strict project persistence preserves review inventory identities");
            SelfTestHost.Check(first.Rows.Select(row => row.State).SequenceEqual(second.Rows.Select(row => row.State)),
                "strict project persistence preserves inspected graph and presentation states");
            SelfTestHost.Check(first.Findings.Select(row => row.Code).SequenceEqual(second.Findings.Select(row => row.Code)),
                "review findings are reconstructed from existing saved facts, not a hidden UI issue database");
        }

        private static void CultureDetails()
        {
            var project = CircuitReviewFixture.Create(route: true);
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                var invariant = CircuitReviewSnapshot.Inspect(project);
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
                var local = CircuitReviewSnapshot.Inspect(project);
                SelfTestHost.Check(invariant.Component(CircuitReviewFixture.First).Detail == local.Component(CircuitReviewFixture.First).Detail,
                    "saved SI geometry and coefficient detail uses invariant numbers across current UI cultures");
                SelfTestHost.Check(invariant.Route(CircuitReviewFixture.Route).Detail == local.Route(CircuitReviewFixture.Route).Detail,
                    "authored route geometry detail does not change decimal convention silently");
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        private static void DiagnosticKeys()
        {
            var project = CircuitReviewFixture.Create(connect: false);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var terminals = snapshot.Rows.Where(row => row.Kind == CircuitReviewKind.Terminal).ToArray();
            SelfTestHost.Check(terminals.Length == 4, "authored disconnected document retains every real pin");
            foreach (var terminal in terminals)
            {
                var finding = snapshot.Findings.Single(row => row.Code == "unconnected-terminal" && row.Target.Pin == terminal.Target.Pin);
                SelfTestHost.Check(finding.Key != terminal.Key, "finding identity cannot collide with its subject inventory row");
            }
            SelfTestHost.Check(snapshot.Findings.Count(row => row.Code == "empty-net") == 3,
                "independent empty declared nets have independent stable diagnostic rows");
            SelfTestHost.Check(snapshot.Rows.Select(row => row.Key).Distinct(StringComparer.Ordinal).Count() == snapshot.Rows.Count,
                "namespace-separated keys remain unique when many facts share human labels");
        }
        private static void TargetContracts()
        {
            var pin = CircuitReviewFixture.Pin(CircuitReviewFixture.First, "P");
            var target = new CircuitReviewTarget("terminal only", pin: pin);
            SelfTestHost.Check(target.Component == CircuitReviewFixture.First,
                "typed terminal owner is recovered from PinId API, never from its human label");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewTarget("mismatched",
                component: CircuitReviewFixture.Second, pin: pin), "mismatched terminal-owner target cannot misdirect review navigation");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewTarget("empty", component: default(ComponentInstanceId)),
                "empty nullable component target is not treated as a real component identity");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewTarget("empty", pin: default(PinId)),
                "empty nullable terminal target is refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewTarget("empty", net: default(NetId)),
                "empty nullable net target is refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewTarget("empty", route: default(WireRouteId)),
                "empty nullable authored-route target is refused");
        }

        private static void RowContracts()
        {
            var target = new CircuitReviewTarget("component", component: CircuitReviewFixture.First);
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewRow("k", (CircuitReviewKind)999,
                "Name", "", "", "", "", "", target), "review row refuses unknown inventory category");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewRow("k", CircuitReviewKind.Component,
                "Name", "", "", "", "", "", target, severity: (CircuitReviewSeverity)999),
                "review row refuses unknown severity instead of displaying numeric pseudo-classification");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewRow("k", CircuitReviewKind.Component,
                "Name", "", "", "", "", "", target, related: new CircuitReviewTarget[] { null }),
                "related navigation cannot contain null pseudo-object");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewRow("k", CircuitReviewKind.Component,
                "Name", "", "", "", "", "", target, tags: new[] { "" }),
                "empty tag cannot become a universal accidental classification match");
            var row = new CircuitReviewRow("k", CircuitReviewKind.Component, "Name", null, null, null, null, null, target);
            SelfTestHost.Check(row.Reference == "" && row.Family == "" && row.Detail == "",
                "optional inspection text is normalized without inventing missing facts");
            SelfTestHost.Check(row.Related.Count == 0 && row.Tags.Count == 0,
                "absent optional relationships remain explicitly empty");
        }
    }
}
