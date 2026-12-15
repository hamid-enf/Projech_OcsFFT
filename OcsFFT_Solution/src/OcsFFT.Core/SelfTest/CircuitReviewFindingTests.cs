using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitReviewFindingTests
    {
        public static void Run()
        {
            Disconnected();
            EmptyAndSingleton();
            PresentationGap();
            UnbackedRoute();
            MissingEndpoint();
            SharedTerminals();
            DuplicateReferences();
            DuplicateNetNames();
            GraphWarnings();
            ExplicitDatum();
            MissingPlacement();
            FindingTargets();
            FindingDoesNotRepair();
            ExistingMessages();
        }

        private static void Disconnected()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var finding = CircuitReviewFixture.Finding(snapshot, "unconnected-terminal");
            var pin = CircuitReviewFixture.Pin(CircuitReviewFixture.Second, "N");
            SelfTestHost.Check(finding.Target.Pin == pin, "disconnected finding targets real absent graph connection");
            SelfTestHost.Check(finding.Severity == CircuitReviewSeverity.Attention, "unconnected terminal is review attention, not fabricated electrical failure");
            SelfTestHost.Check(finding.Remedy.Contains("may be deliberate", StringComparison.Ordinal), "unused terminals are not universally declared a circuit error");
            SelfTestHost.Check(finding.Detail.Contains("no graph net", StringComparison.Ordinal), "finding explains actual graph condition");
            SelfTestHost.Check(snapshot.Resolve(finding.Target).Kind == CircuitReviewKind.Terminal, "disconnected finding navigates to actual terminal row");
            var all = CircuitReviewSnapshot.Inspect(CircuitReviewFixture.Create(connect: false));
            SelfTestHost.Check(all.Findings.Count(row => row.Code == "unconnected-terminal") == 4,
                "each genuinely unconnected terminal gets an independent navigable review item");
        }

        private static void EmptyAndSingleton()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var empty = CircuitReviewFixture.Finding(snapshot, "empty-net");
            SelfTestHost.Check(empty.Target.Net == CircuitReviewFixture.Empty, "empty finding names actual empty net");
            SelfTestHost.Check(empty.Severity == CircuitReviewSeverity.Information, "declared unused net is information rather than invented solver rejection");
            var singleton = CircuitReviewFixture.Finding(snapshot, "singleton-net");
            SelfTestHost.Check(singleton.Target.Net == CircuitReviewFixture.Return, "singleton finding identifies actual one-terminal net");
            SelfTestHost.Check(singleton.Remedy.Contains("intentional", StringComparison.Ordinal), "singleton review allows deliberate dangling branch");
            SelfTestHost.Check(!snapshot.Findings.Any(row => row.Code == "singleton-net" && row.Target.Net == CircuitReviewFixture.Signal),
                "multi-terminal signal is not misclassified as singleton");
        }

        private static void PresentationGap()
        {
            var project = CircuitReviewFixture.Create(route: false);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var gap = CircuitReviewFixture.Finding(snapshot, "presentation-gap");
            SelfTestHost.Check(gap.Target.Net == CircuitReviewFixture.Signal, "presentation gap targets graph-connected signal net");
            SelfTestHost.Check(gap.Severity == CircuitReviewSeverity.Information, "missing saved route is a presentation distinction");
            SelfTestHost.Check(gap.Detail.Contains("already connects", StringComparison.Ordinal), "gap finding explicitly retains real electrical connectivity");
            SelfTestHost.Check(gap.Remedy.Contains("only if", StringComparison.Ordinal), "route authoring remains optional and explicit");
            var withRoute = CircuitReviewFixture.Snapshot();
            SelfTestHost.Check(!withRoute.Findings.Any(row => row.Code == "presentation-gap" && row.Target.Net == CircuitReviewFixture.Signal),
                "complete saved route tree removes presentation gap in next snapshot");
            SelfTestHost.Check(project.Graph.NetOf(CircuitReviewFixture.Pin(CircuitReviewFixture.First, "P"))
                == project.Graph.NetOf(CircuitReviewFixture.Pin(CircuitReviewFixture.Second, "P")),
                "presentation diagnosis never disconnects actual same-net terminals");
        }

        private static void UnbackedRoute()
        {
            var project = CircuitReviewFixture.Create(route: true);
            var end = CircuitReviewFixture.Pin(CircuitReviewFixture.Second, "P");
            project.Graph.Disconnect(end);
            project.Graph.Connect(end, CircuitReviewFixture.Return);
            string before = project.ToJson();
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var finding = CircuitReviewFixture.Finding(snapshot, "unbacked-route");
            SelfTestHost.Check(finding.Target.Route == CircuitReviewFixture.Route, "unbacked finding targets actual saved route identity");
            SelfTestHost.Check(finding.Severity == CircuitReviewSeverity.Error, "misleading route gets explicit review error classification");
            SelfTestHost.Check(finding.Detail.Contains("cannot establish connectivity", StringComparison.Ordinal),
                "unbacked visual route is not treated as an ideal electrical wire");
            SelfTestHost.Check(snapshot.Route(CircuitReviewFixture.Route).Tags.Contains("unbacked"), "route inventory agrees with finding");
            SelfTestHost.Check(snapshot.Counts.Errors >= 1, "error summary counts actual route review finding");
            CircuitReviewFixture.CheckSourceUnchanged(project, before, "unbacked route review");
            SelfTestHost.Check(project.WireRoutes.Routes.Count == 1, "inspection does not silently delete misleading route");
        }

        private static void MissingEndpoint()
        {
            var project = CircuitReviewFixture.Create(route: true);
            project.Placements.Remove(CircuitReviewFixture.First);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var finding = CircuitReviewFixture.Finding(snapshot, "endpoint-unavailable");
            SelfTestHost.Check(finding.Target.Route == CircuitReviewFixture.Route, "endpoint-unavailable finding names exact authored route");
            SelfTestHost.Check(finding.Severity == CircuitReviewSeverity.Information,
                "unavailable retained endpoint does not automatically mean missing native model");
            SelfTestHost.Check(finding.Remedy.Contains("Native/instrument", StringComparison.Ordinal),
                "missing physical endpoint remedy distinguishes retained coverage from native electrical support");
            SelfTestHost.Check(snapshot.Route(CircuitReviewFixture.Route).Tags.Contains("endpoint-unavailable"),
                "route row exposes unavailable endpoint rather than fabricated zero distance");
        }

        private static void SharedTerminals()
        {
            var project = CircuitReviewFixture.Create();
            var n = CircuitReviewFixture.Pin(CircuitReviewFixture.First, "N");
            project.Graph.Disconnect(n);
            project.Graph.Connect(n, CircuitReviewFixture.Signal);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var finding = CircuitReviewFixture.Finding(snapshot, "shared-terminals");
            SelfTestHost.Check(finding.Target.Component == CircuitReviewFixture.First,
                "same-component net finding names real component rather than parsed warning text");
            SelfTestHost.Check(finding.Related.Count(target => target.Pin.HasValue) == 2,
                "shared-terminal finding links exact intentionally joined terminal subset");
            SelfTestHost.Check(finding.Detail.Contains("can be intentional", StringComparison.Ordinal),
                "shared terminals are reviewed without automatically deleting an intended short");
            SelfTestHost.Check(finding.Related.Any(target => target.Net == CircuitReviewFixture.Signal),
                "shared-terminal review links actual shared main net");
            SelfTestHost.Check(finding.Remedy.Contains("does not infer constitutive behavior", StringComparison.Ordinal),
                "generic review does not pretend to predict device law under a short");
        }

        private static void DuplicateReferences()
        {
            var project = CircuitReviewFixture.Create();
            project.Graph.Component(CircuitReviewFixture.First).Reference = "R1";
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var duplicates = snapshot.Findings.Where(row => row.Code == "duplicate-reference").ToArray();
            SelfTestHost.Check(duplicates.Length == 2, "duplicate reference finding is navigable for each distinct component");
            SelfTestHost.Check(duplicates.All(row => row.Severity == CircuitReviewSeverity.Information),
                "duplicate human reference is not declared an electrical identity collision");
            SelfTestHost.Check(duplicates.Select(row => row.Target.Component).Distinct().Count() == 2,
                "duplicate labels keep separate typed component targets");
            SelfTestHost.Check(duplicates.All(row => row.Detail.Contains("identities remain distinct", StringComparison.Ordinal)),
                "duplicate-reference message explains display names are not electrical identity");
        }

        private static void DuplicateNetNames()
        {
            var project = CircuitReviewFixture.Create();
            project.Graph.Net(CircuitReviewFixture.Return).Name = "signal";
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var duplicates = snapshot.Findings.Where(row => row.Code == "duplicate-net-name").ToArray();
            SelfTestHost.Check(duplicates.Length == 2, "case-insensitive duplicate human names produce one review per real net");
            SelfTestHost.Check(duplicates.Select(row => row.Target.Net).Distinct().Count() == 2, "equal human net names never merge typed targets");
            SelfTestHost.Check(duplicates.All(row => row.Detail.Contains("do not merge", StringComparison.Ordinal)),
                "duplicate-name finding rejects implicit same-name electrical merge");
            SelfTestHost.Check(project.Graph.Net(CircuitReviewFixture.Signal).Pins.Count == 2
                && project.Graph.Net(CircuitReviewFixture.Return).Pins.Count == 1,
                "duplicate label inspection leaves separate net memberships unchanged");
        }

        private static void GraphWarnings()
        {
            var project = CircuitReviewFixture.Create();
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var findings = snapshot.Findings.Where(row => row.Code == "graph-validation").ToArray();
            var warnings = project.Graph.Validate();
            SelfTestHost.Check(findings.Length == warnings.Count, "existing graph validation inventory is retained in review");
            foreach (var warning in warnings)
            {
                SelfTestHost.Check(findings.Any(row => row.Detail == warning.Detail && row.Remedy == warning.Remedy),
                    "graph validator's original detail and remedy are not replaced with invented physics");
            }
            SelfTestHost.Check(findings.All(row => row.Tags.Contains("graph-validator")), "existing validator provenance is explicit");
        }

        private static void ExplicitDatum()
        {
            var project = CircuitReviewFixture.Create();
            var noDatum = CircuitReviewSnapshot.Inspect(project);
            SelfTestHost.Check(noDatum.Findings.Any(row => row.Code == "graph-validation" && row.Detail.Contains("no ground", StringComparison.Ordinal)),
                "existing no-datum validator warning is visible");
            project.Graph.AddNet(new NetId("explicit.datum"), true).Name = "Reference";
            var withDatum = CircuitReviewSnapshot.Inspect(project);
            SelfTestHost.Check(!withDatum.Findings.Any(row => row.Code == "graph-validation" && row.Detail.Contains("no ground", StringComparison.Ordinal)),
                "explicit graph datum removes only the corresponding existing graph warning");
            SelfTestHost.Check(withDatum.Net(new NetId("explicit.datum")).Tags.Contains("datum"), "explicit datum badge follows graph flag");
            SelfTestHost.Check(!withDatum.Net(CircuitReviewFixture.Return).Tags.Contains("datum"), "Return label stays independent of actual datum choice");
        }

        private static void MissingPlacement()
        {
            var project = CircuitReviewFixture.Create();
            project.Placements.Remove(CircuitReviewFixture.First);
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            var finding = CircuitReviewFixture.Finding(snapshot, "missing-placement");
            SelfTestHost.Check(finding.Target.Component == CircuitReviewFixture.First, "missing pose review targets retained graph component");
            SelfTestHost.Check(finding.Remedy.Contains("No guessed pose", StringComparison.Ordinal), "inspection does not synthesize an arbitrary physical placement");
            SelfTestHost.Check(snapshot.Component(CircuitReviewFixture.First).Tags.Contains("unplaced"), "component inventory agrees with pose finding");
        }

        private static void FindingTargets()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            foreach (var finding in snapshot.Findings.Where(row => row.Code != "graph-validation"))
            {
                var resolved = snapshot.Resolve(finding.Target);
                SelfTestHost.Check(resolved.Kind != CircuitReviewKind.Finding, "finding target resolves to real inventory object, not recursively to another message");
                SelfTestHost.Check(finding.Code.Length > 0 && finding.Remedy.Length > 0, "each structured finding has stable class and review remedy");
                SelfTestHost.Check(finding.Key.StartsWith("finding:", StringComparison.Ordinal), "finding keys are namespaced separately from inventory");
            }
            SelfTestHost.Check(snapshot.Findings.Select(row => row.Key).Distinct().Count() == snapshot.Findings.Count,
                "multiple conditions on same net retain independent stable finding keys");
        }

        private static void FindingDoesNotRepair()
        {
            var project = CircuitReviewFixture.Create();
            string before = project.ToJson();
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            foreach (var finding in snapshot.Findings)
            {
                CircuitReviewExport.Detail(snapshot, finding);
                new CircuitReviewQuery("code:" + finding.Code).Matches(finding);
            }
            CircuitReviewFixture.CheckSourceUnchanged(project, before, "finding details and remedies");
            SelfTestHost.Check(project.Graph.Ground == null, "reading missing-datum remedy does not ground an arbitrary net");
            SelfTestHost.Check(project.WireRoutes.Routes.Count == 0, "reading presentation-gap remedy does not auto-author routes");
        }

        private static void ExistingMessages()
        {
            var project = CircuitReviewFixture.Create();
            var expected = ProjectPhysicalTopology.Inspect(project).Warnings;
            var actual = CircuitReviewSnapshot.Inspect(project).ExistingTopologyWarnings;
            SelfTestHost.Check(actual.SequenceEqual(expected), "all existing topology warning strings remain available verbatim");
            SelfTestHost.Check(actual.Count > 0, "existing topology warning channel is not silently emptied");
            SelfTestHost.Check(CircuitReviewSnapshot.Disclaimer.Contains("galvanic-isolation", StringComparison.Ordinal),
                "generic topology findings never imply isolation qualification");
        }
    }
}
