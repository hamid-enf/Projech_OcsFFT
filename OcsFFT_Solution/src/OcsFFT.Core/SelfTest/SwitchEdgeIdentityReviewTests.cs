using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchEdgeIdentityReviewTests
    {
        public static void Run()
        {
            OrdinaryIdentity();
            LongCommand();
            LongRoute();
            LongBoth();
            SharedPrefixes();
            RouteAttribution();
            CommandAttribution();
            BounceIdentity();
            RebuildDeterminism();
            CultureIndependence();
            PortableReconstruction();
            NoOpDoesNotCreateIds();
            IndependentPoleIdentity();
            IdentityDoesNotSortTime();
            EdgeBudget();
        }
        private static ContactSwitchModel LongRouteModel()
        {
            var model = Model();
            var routes = model.Routes.Select((r, i) => new SwitchContactRoute(new string('r', 119) + i,
                r.Pole, r.Throw, r.CommonPin, r.ThrowPin, r.ClosedPositions));
            var values = model.Parameters.ToDictionary(p => p.Name, p => p, StringComparer.Ordinal);
            return new ContactSwitchModel(model.Id, model.Action, model.Transfer, model.PoleCount,
                model.PositionCount, model.RestPosition, routes, values);
        }
        private static void OrdinaryIdentity()
        {
            var plan = Plan(null, Select("select", .02, 1));
            Check(plan.Edges.Count == 2, "ordinary two-way transition has two edge identities");
            Check(plan.Edges.All(e => e.Id.StartsWith("edge.", StringComparison.Ordinal)), "derived identity uses bounded ordinal namespace");
            Check(plan.Edges.Select(e => e.Id).Distinct().Count() == 2, "ordinary derived identities unique");
        }
        private static void LongCommand()
        {
            string id = new string('c', 120);
            var plan = Plan(null, Select(id, .02, 1));
            Check(plan.Edges.All(e => e.CommandId == id), "maximum command identity retained in attribution");
            Check(plan.Edges.All(e => e.Id.Length < 20), "maximum command cannot overflow derived identity budget");
            Check(plan.Commands.Single().Id == id, "derived identity repair cannot truncate actual command identity");
        }
        private static void LongRoute()
        {
            var model = LongRouteModel();
            var plan = Plan(model, Select("select", .02, 1));
            Check(plan.Edges.All(e => e.RouteId.Length == 120), "maximum route identity retained in attribution");
            Check(plan.Edges.All(e => e.Id.Length < 20), "maximum route cannot overflow derived identity budget");
            Check(plan.Model.Routes.All(r => r.Id.Length == 120), "source route identity not truncated");
        }
        private static void LongBoth()
        {
            var model = LongRouteModel();
            string id = new string('c', 120);
            var plan = Plan(model, Select(id, .02, 1));
            Check(plan.Edges.Count == 2, "independently valid maximum identities compose into valid plan");
            Check(plan.Edges.All(e => e.CommandId == id && e.RouteId.Length == 120), "both full independent authorities retained");
            Check(plan.EndSeconds > .02, "identity repair preserves actual settling horizon");
        }
        private static void SharedPrefixes()
        {
            string prefix = new string('c', 119);
            var plan = Plan(null, Select(prefix + "a", .02, 1), Select(prefix + "b", .08, 0));
            Check(plan.Edges.Select(e => e.Id).Distinct().Count() == 4, "long shared command prefixes cannot collide after shortening derived ids");
            Check(plan.Edges.Select(e => e.CommandId).Distinct().Count() == 2, "long command distinctions remain in attribution");
        }
        private static void RouteAttribution()
        {
            var model = LongRouteModel();
            var plan = Plan(model, Select("go", .02, 1));
            foreach (var edge in plan.Edges)
            {
                var route = model.Routes.Single(r => r.Id == edge.RouteId);
                Check(edge.ClosedAfter == route.ClosedAt(1), "edge attribution resolves exact retained target route");
                Check(route.Pole == 0, "edge attribution resolves actual pole");
            }
        }
        private static void CommandAttribution()
        {
            var plan = Plan(null, Select("away", .02, 1), Select("home", .08, 0));
            Check(plan.Edges.Count(e => e.CommandId == "away") == 2, "first command owns two explicit transfer edges");
            Check(plan.Edges.Count(e => e.CommandId == "home") == 2, "second command owns separate transfer edges");
            Check(plan.Edges.All(e => plan.Commands.Any(c => c.Id == e.CommandId)), "every derived edge resolves an actual command");
        }
        private static void BounceIdentity()
        {
            var model = Model();
            var bounce = new SwitchBouncePattern(new[] { .1, .3, .7 });
            var plan = new SwitchActuationPlan(model, bounce, new[] { Select(new string('c', 120), .02, 1) });
            Check(plan.Edges.Count == 10, "odd three-toggle pattern includes restoring edge per changed route");
            Check(plan.Edges.Select(e => e.Id).Distinct().Count() == 10, "bounce restoration cannot reuse primary edge identity");
            Check(plan.Edges.All(e => e.Id.Length < 20), "bounce identities bounded independent of command length");
        }
        private static void RebuildDeterminism()
        {
            var model = LongRouteModel();
            var c = Select(new string('c', 120), .02, 1);
            var first = Plan(model, c);
            var second = Plan(model, c);
            Check(first.Edges.Select(e => e.Id).SequenceEqual(second.Edges.Select(e => e.Id)), "rebuilding same retained plan yields identical derived ids");
            Check(first.Edges.Select(e => e.RouteId).SequenceEqual(second.Edges.Select(e => e.RouteId)), "deterministic ids remain attached to deterministic route order");
        }
        private static void CultureIndependence()
        {
            var before = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
                var plan = Plan(null, Select("go", .02, 1));
                Check(plan.Edges.All(e => e.Id.All(c => char.IsAsciiLetterOrDigit(c) || c == '.')), "derived ordinal identity remains ASCII under Persian culture");
                Check(plan.Edges.Select(e => e.Id).OrderBy(x => x).SequenceEqual(new[] { "edge.0", "edge.1" }), "derived ordinal formatting culture independent");
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        }
        private static void PortableReconstruction()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var model = LongRouteModel();
            var source = Document(new SwitchEducationalAssembly(model, a.Physical, a.Bounce), new[] { Select(new string('c', 120), .02, 1) });
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            Check(source.Plan.Edges.Select(e => e.Id).SequenceEqual(loaded.Plan.Edges.Select(e => e.Id)), "portable command authority reconstructs exact ordinal ids");
            Check(loaded.Plan.Edges.All(e => e.CommandId.Length == 120), "portable reconstruction retains full command attribution");
            Check(loaded.Plan.Edges.All(e => e.RouteId.Length == 120), "portable reconstruction retains full route attribution");
        }
        private static void NoOpDoesNotCreateIds()
        {
            var plan = Plan(null, Select("noop", .02, 0), Select("go", .08, 1));
            Check(plan.Edges.All(e => e.CommandId == "go"), "no-op command cannot consume attributed contact edges");
            Check(plan.Receipts.Count == 2, "no-op still has explicit receipt independent of edge ids");
            Check(plan.Edges.Select(e => e.Id).OrderBy(x => x).SequenceEqual(new[] { "edge.0", "edge.1" }), "first real transition begins actual edge ordinal sequence");
        }
        private static void IndependentPoleIdentity()
        {
            var model = Model(SwitchPackageStyle.DipBank, poles: 2);
            var plan = Plan(model, Select("p0", .02, 1, 0), Select("p1", .08, 1, 1));
            Check(plan.Edges.Count == 2, "two independent single-throw poles generate separate edges");
            Check(plan.Edges.Select(e => e.Id).Distinct().Count() == 2, "separate poles cannot reuse local ordinal id");
            Check(plan.Edges.Select(e => e.RouteId).Distinct().Count() == 2, "separate pole attribution survives global id sequence");
        }
        private static void IdentityDoesNotSortTime()
        {
            var model = Timed(transfer: .01);
            var plan = Plan(model, Select("z", .02, 1), Select("a", .08, 0));
            Check(plan.Edges.Select(e => e.Seconds).SequenceEqual(plan.Edges.Select(e => e.Seconds).OrderBy(t => t)), "edges sorted by clock not alphabetic command id");
            Check(plan.Edges.First().CommandId == "z", "earlier command remains first despite lexical order");
        }
        private static void EdgeBudget()
        {
            var model = Model(SwitchPackageStyle.Toggle, poles: 8);
            var bounce = new SwitchBouncePattern(Enumerable.Range(1, 32).Select(i => i / 33.0));
            var commands = Enumerable.Range(0, 20).Select(i => Select("c" + i, .02 + i * .02, i % 2));
            Reject(() => new SwitchActuationPlan(model, bounce, commands), "early derived-id allocation enforces 4096 edge budget");
            Check(model.PoleCount == 8, "edge budget refusal cannot silently drop topology");
        }
    }
}
