using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchDwellPartitionReviewTests
    {
        public static void Run()
        {
            EmptyRest();
            SingleTransfer();
            FullCycle();
            AllRoutesCovered();
            DutyConservation();
            EdgeAccounting();
            ShortestDwell();
            LongestDwell();
            ContactBoundaryState();
            ContactBoundarySides();
            PoleCoverage();
            PoleContiguity();
            UncommandedPole();
            QuietBounceObservation();
            MotionBeforeSettling();
            SettlingBeforeMotion();
            ForceLimitation();
            AuditOwnership();
        }
        private static SwitchActuationPlan Cycle()
        {
            return Plan(null, Select("go", .02, 1), Select("home", .08, 0));
        }
        private static void EmptyRest()
        {
            var plan = Plan();
            var audit = Audit(plan);
            Check(audit.ContactDwells.Count == 2, "empty two-way plan has one rest dwell per route");
            Check(audit.PoleDwells.Count == 1, "empty gang plan has one pole dwell");
            Check(audit.ContactDwells.All(d => d.DurationSeconds == 1), "each empty-route dwell covers full horizon");
            Check(audit.PoleDwells[0].ClosedRoutes.Single() == Route(plan.Model, 0), "rest pole dwell retains actual rest closure");
        }
        private static void SingleTransfer()
        {
            var plan = Plan(null, Select("go", .02, 1));
            var audit = Audit(plan);
            Check(audit.ContactDwells.Count == 4, "one quiet transition splits both changed routes");
            CheckPartition(audit, Route(plan.Model, 0));
            CheckPartition(audit, Route(plan.Model, 1));
            Check(audit.ContactDwells.Count(d => d.Closed) == 2, "one old and one new closed interval retained");
        }
        private static void FullCycle()
        {
            var plan = Cycle();
            var audit = Audit(plan);
            Check(audit.ContactDwells.Count == 6, "full cycle produces three intervals per changed route");
            CheckPartition(audit, Route(plan.Model, 0));
            CheckPartition(audit, Route(plan.Model, 1));
            Check(audit.RouteDuty.Count == 2, "one duty record per actual route");
        }
        private static void AllRoutesCovered()
        {
            var model = Model(SwitchPackageStyle.Rotary, positions: 4);
            var plan = Plan(model, Select("third", .02, 2));
            var audit = Audit(plan);
            Check(audit.RouteDuty.Select(d => d.RouteId).SequenceEqual(model.Routes.Select(r => r.Id)), "untouched selector routes still appear in audit");
            Check(audit.ContactDwells.Single(d => d.RouteId == Route(model, 3)).DurationSeconds == 1, "never-selected throw retains full open interval");
            Check(audit.RouteDuty.Single(d => d.RouteId == Route(model, 3)).ClosedSeconds == 0, "never-selected throw has zero closed duty");
        }
        private static void DutyConservation()
        {
            var audit = Audit(Cycle());
            foreach (var duty in audit.RouteDuty)
            {
                Near(duty.ClosedSeconds + duty.OpenSeconds, 1, "route open plus closed seconds conserve horizon");
                Check(duty.ClosedFraction >= 0 && duty.ClosedFraction <= 1, "route closed fraction bounded");
                Check(double.IsFinite(duty.ClosedFraction), "route closed fraction finite");
            }
        }
        private static void EdgeAccounting()
        {
            var audit = Audit(Cycle());
            foreach (var duty in audit.RouteDuty)
            {
                Check(duty.ClosingEdges == 1, "full cycle has one closure per route");
                Check(duty.OpeningEdges == 1, "full cycle has one opening per route");
                Check(duty.BounceEdges == 0, "quiet plan has no claimed bounce edges");
            }
        }
        private static void ShortestDwell()
        {
            var audit = Audit(Cycle());
            foreach (var duty in audit.RouteDuty)
            {
                var rows = audit.ContactDwells.Where(d => d.RouteId == duty.RouteId).ToArray();
                Check(duty.ShortestDwellSeconds == rows.Min(d => d.DurationSeconds), "shortest dwell derived from actual route partition");
                Check(duty.ShortestDwellSeconds > 0, "all reported shortest dwells physically positive");
            }
        }
        private static void LongestDwell()
        {
            var audit = Audit(Cycle());
            foreach (var duty in audit.RouteDuty)
            {
                var rows = audit.ContactDwells.Where(d => d.RouteId == duty.RouteId).ToArray();
                Check(duty.LongestDwellSeconds == rows.Max(d => d.DurationSeconds), "longest dwell derived from actual route partition");
                Check(duty.LongestDwellSeconds >= duty.ShortestDwellSeconds, "longest dwell cannot precede shortest numerically");
            }
        }
        private static void ContactBoundaryState()
        {
            var plan = Cycle();
            var audit = Audit(plan);
            foreach (var dwell in audit.ContactDwells)
            {
                Check(dwell.Closed == plan.ClosedAt(dwell.RouteId, dwell.StartSeconds, true), "interval state corresponds to right side of starting boundary");
                Check(dwell.Closed == plan.ClosedAt(dwell.RouteId, dwell.EndSeconds, false), "interval state corresponds to left side of ending boundary");
            }
        }
        private static void ContactBoundarySides()
        {
            var plan = Cycle();
            var audit = Audit(plan);
            foreach (var edge in plan.Edges)
            {
                var before = audit.ContactDwells.Single(d => d.RouteId == edge.RouteId && d.EndSeconds == edge.Seconds);
                var after = audit.ContactDwells.Single(d => d.RouteId == edge.RouteId && d.StartSeconds == edge.Seconds);
                Check(before.Closed != after.Closed, "edge boundary separates opposite contact states");
                Check(after.Closed == edge.ClosedAfter, "right-side dwell uses exact retained edge state");
            }
        }
        private static void PoleCoverage()
        {
            var audit = Audit(Cycle());
            Near(audit.PoleDwells.Sum(d => d.DurationSeconds), 1, "pole dwell partition covers full audit horizon");
            Check(audit.PoleDwells.First().StartSeconds == 0, "pole partition begins at initialization");
            Check(audit.PoleDwells.Last().EndSeconds == 1, "pole partition ends at requested horizon");
        }
        private static void PoleContiguity()
        {
            var rows = Audit(Cycle()).PoleDwells;
            for (int i = 1; i < rows.Count; i++)
            {
                Check(rows[i].StartSeconds == rows[i - 1].EndSeconds, "pole intervals contiguous across every event");
                Check(rows[i].DurationSeconds > 0, "distinct pole boundaries produce positive duration");
            }
        }
        private static void UncommandedPole()
        {
            var model = Model(SwitchPackageStyle.DipBank, poles: 2);
            var audit = Audit(Plan(model, Select("other", .02, 1, 1)));
            var rows = audit.PoleDwells.Where(d => d.Pole == 0).ToArray();
            Check(rows.Length == 1, "untouched bank pole not fragmented by other pole edges");
            Check(rows[0].AllOpen, "normally-open untouched bank pole remains open");
            Check(rows[0].DurationSeconds == 1, "untouched bank pole full horizon retained");
        }
        private static void QuietBounceObservation()
        {
            var audit = Audit(Cycle());
            Check(audit.Observations.Any(s => s.Contains("no random bounce is invented")), "quiet bounce annotation preserves deterministic limitation");
            Check(audit.RouteDuty.All(d => d.BounceEdges == 0), "quiet bounce observation cannot synthesize statistical edges");
        }
        private static void MotionBeforeSettling()
        {
            var model = Timed(motion: .001, bounce: .01);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Check(audit.Observations.Any(s => s.Contains("kinematic actuator stops before contact settling")), "audit distinguishes ended animation from electrical stability");
        }
        private static void SettlingBeforeMotion()
        {
            var model = Timed(motion: .1);
            var audit = Audit(Plan(model, Select("go", .02, 1)));
            Check(audit.Observations.Any(s => s.Contains("contact settles before kinematic actuator travel ends")), "audit distinguishes stable contact from ended actuator motion");
        }
        private static void ForceLimitation()
        {
            var audit = Audit(Cycle());
            Check(audit.Observations.Any(s => s.Contains("No spring/mass/friction law")), "audit cannot infer mechanics from operating force input");
            Check(audit.Report().Contains("not solved circuit evidence"), "dwell audit explicitly not solver evidence");
        }
        private static void AuditOwnership()
        {
            var plan = Cycle();
            var audit = Audit(plan);
            Check(ReferenceEquals(audit.Plan, plan), "audit bound to actual retained plan authority");
            Check(plan.Commands.Count == 2, "audit construction cannot modify command history");
            Check(plan.Edges.Count == 4, "audit construction cannot change electrical schedule");
        }
    }
}
