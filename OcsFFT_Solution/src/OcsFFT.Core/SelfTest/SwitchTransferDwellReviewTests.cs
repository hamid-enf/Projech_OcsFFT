using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchTransferDwellReviewTests
    {
        public static void Run()
        {
            BreakGap();
            MakeOverlap();
            BreakNoBridge();
            MakeNoGap();
            ReturnGap();
            ReturnOverlap();
            ZeroTransfer();
            GangGap();
            GangOverlap();
            BouncePartitions();
            OddBounceRestoration();
            BounceCounts();
            BounceChangesDuty();
            IndependentPoleDwells();
            MultipleClosedPositions();
            ZeroDurationRejected();
            EqualHorizonRejected();
            NonfiniteHorizonRejected();
        }
        private static ContactSwitchModel Transfer(ContactTransfer kind, double seconds = .003, int poles = 1)
        {
            var model = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle, poles, transfer: kind).Electrical;
            return Timed(transfer: seconds, model: model);
        }
        private static void BreakGap()
        {
            var model = Transfer(ContactTransfer.BreakBeforeMake);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Near(audit.PoleDwells.Where(d => d.AllOpen).Sum(d => d.DurationSeconds), .003, "quiet BBM all-open interval equals retained transfer time");
            Check(audit.PoleDwells.Count(d => d.AllOpen) == 1, "one BBM move creates one transfer gap");
        }
        private static void MakeOverlap()
        {
            var model = Transfer(ContactTransfer.MakeBeforeBreak);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Near(audit.PoleDwells.Where(d => d.Bridged).Sum(d => d.DurationSeconds), .003, "quiet MBM bridged interval equals retained transfer time");
            Check(audit.PoleDwells.Count(d => d.Bridged) == 1, "one MBM move creates one explicit overlap interval");
        }
        private static void BreakNoBridge()
        {
            var model = Transfer(ContactTransfer.BreakBeforeMake);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Check(audit.PoleDwells.All(d => !d.Bridged), "quiet single-closure BBM topology has no bridge");
            Check(audit.PoleDwells.Where(d => !d.AllOpen).All(d => d.ClosedRoutes.Count == 1), "BBM non-gap intervals have exactly one closure");
        }
        private static void MakeNoGap()
        {
            var model = Transfer(ContactTransfer.MakeBeforeBreak);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Check(audit.PoleDwells.All(d => !d.AllOpen), "quiet MBM topology never enters all-open interval");
            Check(audit.PoleDwells.Where(d => d.Bridged).All(d => d.ClosedRoutes.Count == 2), "MBM overlap retains both actual routes");
        }
        private static void ReturnGap()
        {
            var model = Transfer(ContactTransfer.BreakBeforeMake);
            var audit = Audit(Plan(model, Select("go", .02, 1), Select("home", .08, 0)));
            Near(audit.PoleDwells.Where(d => d.AllOpen).Sum(d => d.DurationSeconds), .006, "BBM full cycle includes two transfer gaps");
            Check(audit.PoleDwells.Count(d => d.AllOpen) == 2, "departure and return gaps separately retained");
        }
        private static void ReturnOverlap()
        {
            var model = Transfer(ContactTransfer.MakeBeforeBreak);
            var audit = Audit(Plan(model, Select("go", .02, 1), Select("home", .08, 0)));
            Near(audit.PoleDwells.Where(d => d.Bridged).Sum(d => d.DurationSeconds), .006, "MBM full cycle includes two bridge intervals");
            Check(audit.PoleDwells.Count(d => d.Bridged) == 2, "departure and return overlaps separately retained");
        }
        private static void ZeroTransfer()
        {
            var model = Transfer(ContactTransfer.BreakBeforeMake, 0);
            var plan = Plan(model, Select("go", .02, 1));
            var audit = Audit(plan);
            Check(plan.Edges[0].Seconds == plan.Edges[1].Seconds, "zero transfer allows simultaneous edges on distinct routes");
            Check(audit.PoleDwells.All(d => !d.AllOpen && !d.Bridged), "simultaneous distinct-route transfer cannot invent finite gap or overlap");
            Check(audit.PoleDwells.Count == 2, "simultaneous boundary counted once for pole partition");
        }
        private static void GangGap()
        {
            var model = Transfer(ContactTransfer.BreakBeforeMake, poles: 3);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Check(audit.PoleDwells.Count(d => d.AllOpen) == 3, "gang BBM retains separate gap per independent electrical pole");
            Near(audit.PoleDwells.Where(d => d.AllOpen).Sum(d => d.DurationSeconds), .009, "sum over poles does not pretend simultaneous gaps are one route");
        }
        private static void GangOverlap()
        {
            var model = Transfer(ContactTransfer.MakeBeforeBreak, poles: 3);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Check(audit.PoleDwells.Count(d => d.Bridged) == 3, "gang MBM retains separate bridge per pole");
            Check(audit.PoleDwells.Where(d => d.Bridged).All(d => d.ClosedRoutes.Count == 2), "gang bridge inventories never merge different poles");
        }
        private static void BouncePartitions()
        {
            var model = Model();
            var bounce = new SwitchBouncePattern(new[] { .1, .4, .8 });
            var plan = new SwitchActuationPlan(model, bounce, new[] { Select("go", .02, 1) });
            var audit = Audit(plan);
            CheckPartition(audit, Route(model, 0));
            CheckPartition(audit, Route(model, 1));
            Check(audit.ContactDwells.All(d => d.DurationSeconds > 0), "explicit distinct bounce edges retain finite positive dwell");
        }
        private static void OddBounceRestoration()
        {
            var model = Model();
            var plan = new SwitchActuationPlan(model, new SwitchBouncePattern(new[] { .5 }), new[] { Select("go", .02, 1) });
            var audit = Audit(plan);
            Check(audit.ContactDwells.Last(d => d.RouteId == Route(model, 0)).Closed == false, "odd bounce restores old throw open");
            Check(audit.ContactDwells.Last(d => d.RouteId == Route(model, 1)).Closed, "odd bounce restores selected throw closed");
            Check(audit.RouteDuty.All(d => d.BounceEdges == 2), "odd single toggle includes final restoring bounce edge");
        }
        private static void BounceCounts()
        {
            var model = Model();
            var bounce = new SwitchBouncePattern(new[] { .25, .75 });
            var plan = new SwitchActuationPlan(model, bounce, new[] { Select("go", .02, 1) });
            var audit = Audit(plan);
            Check(audit.RouteDuty.All(d => d.BounceEdges == 2), "even bounce toggles need no extra restoring edge");
            Check(audit.RouteDuty.All(d => d.ClosingEdges + d.OpeningEdges == 3), "one transfer plus two bounce transitions accounted per route");
            Check(plan.Edges.Count == 6, "two changed routes retain six total events");
        }
        private static void BounceChangesDuty()
        {
            var model = Model();
            var command = Select("go", .02, 1);
            var quiet = Audit(Plan(model, command));
            var bouncing = Audit(new SwitchActuationPlan(model, new SwitchBouncePattern(new[] { .25, .75 }), new[] { command }));
            var route = Route(model, 1);
            Check(bouncing.RouteDuty.Single(d => d.RouteId == route).ClosedSeconds < quiet.RouteDuty.Single(d => d.RouteId == route).ClosedSeconds, "explicit selected-route bounce reduces integrated closed dwell");
        }
        private static void IndependentPoleDwells()
        {
            var model = Model(SwitchPackageStyle.DipBank, poles: 2);
            var plan = Plan(model, Select("second", .02, 1, 1));
            var audit = Audit(plan);
            Check(audit.RouteDuty.Single(d => d.RouteId == model.Routes[0].Id).ClosedSeconds == 0, "unselected normally-open bank pole has zero duty");
            Check(audit.RouteDuty.Single(d => d.RouteId == model.Routes[1].Id).ClosedSeconds > 0, "selected bank pole has positive duty");
        }
        private static void MultipleClosedPositions()
        {
            var model = Model();
            var routes = model.Routes.Select(r => new SwitchContactRoute(r.Id, r.Pole, r.Throw, r.CommonPin, r.ThrowPin, new[] { 0, 1 }));
            var values = model.Parameters.ToDictionary(p => p.Name, p => p, StringComparer.Ordinal);
            var explicitModel = new ContactSwitchModel(model.Id, model.Action, model.Transfer, 1, 2, 0, routes, values);
            var audit = Audit(Plan(explicitModel));
            Check(audit.PoleDwells.Single().Bridged, "explicit multiple closure topology retained even under BBM label");
            Check(audit.Observations.Any(s => s.Contains("BBM label does not guarantee")), "audit warns that transfer label cannot override explicit closure topology");
        }
        private static void ZeroDurationRejected()
        {
            Reject(() => new SwitchPlanAudit(Plan(), 0), "zero audit duration refused");
            Reject(() => new SwitchPlanAudit(Plan(), -1), "negative audit horizon refused");
        }
        private static void EqualHorizonRejected()
        {
            var plan = Plan(null, Select("go", .02, 1));
            Reject(() => new SwitchPlanAudit(plan, plan.EndSeconds), "audit requires actual final settled dwell beyond event horizon");
        }
        private static void NonfiniteHorizonRejected()
        {
            Reject(() => new SwitchPlanAudit(Plan(), double.NaN), "NaN audit horizon refused");
            Reject(() => new SwitchPlanAudit(Plan(), double.PositiveInfinity), "infinite audit horizon refused");
        }
    }
}
