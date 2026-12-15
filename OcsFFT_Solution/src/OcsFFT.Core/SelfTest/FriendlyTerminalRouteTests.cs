using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class FriendlyTerminalRouteTests
    {
        public static void Run()
        {
            RouteRemoval();
            OriginalDestinationCancellation();
            ReviewOrder();
            DatumLabels();
            NetMemberCounts();
        }

        private static LabProject Project()
        {
            var part = new AnalogCatalog().Entries.First(entry => entry.IsPhysical
                && entry.PhysicalPart.Construction().Analog?.Semiconductor != null).PhysicalPart;
            var project = ProjectPhysicalEdits.Add(new LabProject(), new ComponentInstanceId("route.first"), part,
                new Placement(.12, .08, .03, 0), "Q2");
            project = ProjectPhysicalEdits.Add(project, new ComponentInstanceId("route.second"), part,
                new Placement(.18, .08, .03, 0), "Q1");
            project.Graph.AddNet(new NetId("route.original"), false);
            project.Graph.AddNet(new NetId("route.destination"), false);
            var pins = new FriendlyTerminalWiring(project).Terminals.Select(terminal => terminal.Pin).ToArray();
            foreach (var pin in pins)
            {
                project.Graph.Disconnect(pin);
                project.Graph.Connect(pin, new NetId("route.original"));
            }
            project.WireRoutes.Add(new WireRoute(new WireRouteId("route.affected"), pins[0], pins[1],
                new[] { new WireRoutePoint(.14, .09, .04) }, WireRoutingMode.Polyline, 0xFF4488DD, .00045));
            project.WireRoutes.Add(new WireRoute(new WireRouteId("route.unaffected"), pins[2], pins[3],
                new[] { new WireRoutePoint(.16, .09, .04) }, WireRoutingMode.Polyline, 0xFF4488DD, .00045));
            return project;
        }

        private static void RouteRemoval()
        {
            var project = Project();
            var affected = project.WireRoutes.Routes.Single(route => route.Id.Value == "route.affected");
            var unaffected = project.WireRoutes.Routes.Single(route => route.Id.Value == "route.unaffected");
            var draft = new FriendlyTerminalWiring(project);
            draft.Assign(affected.StartPin, new NetId("route.destination"));
            var difference = draft.Changes().Single();
            SelfTestHost.Check(difference.RemovedRoutes == 1, "friendly review reports actual authored route affected by reassignment");
            SelfTestHost.Check(draft.Describe().Contains("1 distinct authored route", StringComparison.Ordinal),
                "review counts distinct route removals rather than merely connection rows");
            var result = draft.ApplyTo(project);
            SelfTestHost.Check(!result.WireRoutes.TryGet(affected.Id, out _), "rewired terminal's stale route geometry is removed");
            SelfTestHost.Check(result.WireRoutes.TryGet(unaffected.Id, out var retained), "unaffected route geometry is retained");
            SelfTestHost.Check(retained.StartPin == unaffected.StartPin && retained.EndPin == unaffected.EndPin,
                "unaffected route keeps exact real terminal endpoints");
            SelfTestHost.Check(retained.ControlPoints.SequenceEqual(unaffected.ControlPoints),
                "unaffected authored route control points are not rerouted heuristically");
            SelfTestHost.Check(project.WireRoutes.Routes.Count == 2, "route edit leaves caller route inventory untouched");
            SelfTestHost.Check(project.Graph.NetOf(affected.StartPin) == new NetId("route.original"),
                "route-aware application leaves caller electrical graph untouched");
            var both = new FriendlyTerminalWiring(project);
            both.Assign(affected.StartPin, new NetId("route.destination"));
            both.Assign(affected.EndPin, new NetId("route.destination"));
            SelfTestHost.Check(both.Changes().Sum(change => change.RemovedRoutes) == 2,
                "per-terminal review honestly shows that both terminal edits touch same route");
            SelfTestHost.Check(both.Describe().Contains("1 distinct authored route", StringComparison.Ordinal),
                "aggregate review deduplicates a route touched at both ends");
            var resultBoth = both.ApplyTo(project);
            SelfTestHost.Check(resultBoth.WireRoutes.Routes.Count == 1, "shared affected route is removed once atomically");
        }

        private static void OriginalDestinationCancellation()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            var terminal = draft.Terminals[0];
            draft.Assign(terminal.Pin, new NetId("route.destination"));
            SelfTestHost.Check(draft.PendingCount == 1, "changed existing destination is queued");
            draft.Assign(terminal.Pin, terminal.CurrentNet);
            SelfTestHost.Check(draft.PendingCount == 0, "choosing original destination cancels pending reassignment");
            SelfTestHost.Check(draft.Destination(terminal.Pin).Id == terminal.CurrentNet,
                "cancelled pending choice displays original real net");
            SelfTestHost.Check(draft.Changes().Count == 0, "cancelled choice removes difference review entry");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Plan(), "cancelled only choice cannot apply stale plan");
            SelfTestHost.Check(project.WireRoutes.Routes.Count == 2, "cancelling chooser never removes actual authored route");
            draft.Reset(terminal.Pin);
            draft.Reset(terminal.Pin);
            SelfTestHost.Check(draft.PendingCount == 0, "reset is idempotent for a known terminal");
        }

        private static void ReviewOrder()
        {
            var project = Project();
            var first = new FriendlyTerminalWiring(project);
            var second = new FriendlyTerminalWiring(project);
            foreach (var terminal in first.Terminals)
                first.Assign(terminal.Pin, new NetId("route.destination"));
            foreach (var terminal in second.Terminals.Reverse())
                second.Assign(terminal.Pin, new NetId("route.destination"));
            SelfTestHost.Check(first.Changes().Select(change => change.Terminal.Pin)
                .SequenceEqual(second.Changes().Select(change => change.Terminal.Pin)),
                "review order is human-terminal order, independent of click history");
            SelfTestHost.Check(first.Describe() == second.Describe(), "same explicit batch has deterministic readable review");
            SelfTestHost.Check(first.Plan().Connections.Select(connection => connection.Pin)
                .SequenceEqual(second.Plan().Connections.Select(connection => connection.Pin)),
                "harness transaction order is deterministic for same terminal choices");
            SelfTestHost.Check(first.Terminals.First().Reference == "Q1", "terminal view sorts by human reference before internal owner");
            SelfTestHost.Check(first.Terminals.Select(terminal => terminal.Pin).SequenceEqual(second.Terminals.Select(terminal => terminal.Pin)),
                "separate view snapshots preserve stable terminal ordering");
        }

        private static void DatumLabels()
        {
            var project = Project();
            var datum = project.Graph.Nets.FirstOrDefault(net => net.IsGround);
            if (datum == null)
            {
                datum = project.Graph.AddNet(new NetId("explicit.reference"), true);
            }
            datum.Name = "Reference node";
            var draft = new FriendlyTerminalWiring(project);
            var choice = draft.Nets.Single(net => net.Id == datum.Id);
            SelfTestHost.Check(choice.IsDatum, "real graph datum appears explicitly in named choices");
            SelfTestHost.Check(choice.Label.Contains("datum", StringComparison.Ordinal), "real datum gets visible datum label");
            SelfTestHost.Check(draft.Nets.First().IsDatum, "explicit datum is discoverable at top of net choices");
            var ordinary = draft.Nets.Single(net => net.Id == new NetId("route.destination"));
            SelfTestHost.Check(!ordinary.IsDatum, "ordinary net is not labelled datum");
            SelfTestHost.Check(!ordinary.Label.Contains("· datum", StringComparison.Ordinal), "ordinary name cannot acquire datum badge");
        }

        private static void NetMemberCounts()
        {
            var project = Project();
            var draft = new FriendlyTerminalWiring(project);
            foreach (var choice in draft.Nets)
            {
                SelfTestHost.Check(choice.TerminalCount == project.Graph.Net(choice.Id).Pins.Count,
                    "net choice terminal count is actual graph inventory");
            }
            var original = draft.Nets.Single(net => net.Id == new NetId("route.original"));
            var destination = draft.Nets.Single(net => net.Id == new NetId("route.destination"));
            SelfTestHost.Check(destination.TerminalCount == 0, "unused declared net is still selectable with zero members");
            draft.Assign(draft.Terminals[0].Pin, destination.Id);
            SelfTestHost.Check(destination.TerminalCount == 0, "queued choice does not pretend graph net membership already changed");
            var edited = draft.ApplyTo(project);
            var reloaded = new FriendlyTerminalWiring(edited);
            SelfTestHost.Check(reloaded.Nets.Single(net => net.Id == destination.Id).TerminalCount == 1,
                "reloaded choice reflects actual applied destination membership");
            SelfTestHost.Check(reloaded.Nets.Single(net => net.Id == original.Id).TerminalCount == original.TerminalCount - 1,
                "reloaded original net count reflects exact reassignment");
        }
    }
}
