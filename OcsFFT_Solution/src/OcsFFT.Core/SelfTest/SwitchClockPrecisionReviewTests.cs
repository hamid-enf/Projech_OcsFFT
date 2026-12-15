using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchClockPrecisionReviewTests
    {
        public static void Run()
        {
            VanishingOperate();
            VanishingRelease();
            VanishingTransfer();
            VanishingBounce();
            VanishingMotion();
            VanishingBounceOffset();
            CoincidentBounceFractions();
            OrdinaryBounce();
            ZeroAllowed();
            TinyClockSupported();
            LateClockRepresentable();
            DistinctRouteSimultaneity();
            InputUnchanged();
            PrecisionDoesNotClamp();
            EmptyPatternStillChecksTail();
            FinalRestoreDistinct();
            AllPublishedEdgesIncrease();
        }
        private static void VanishingOperate()
        {
            var model = Timed(operate: double.Epsilon);
            Reject(() => Plan(model, Select("go", .02, 1)), "positive operate delay below clock precision cannot silently become zero");
            Check(model["operateDelay"].Typ == double.Epsilon, "precision refusal leaves attributed coefficient intact");
        }
        private static void VanishingRelease()
        {
            var model = Timed(release: double.Epsilon);
            Reject(() => Plan(model, Select("go", .02, 1), Select("home", .08, 0)), "positive release delay below return-clock precision refused");
            Check(model["releaseDelay"].Typ == double.Epsilon, "precision failure cannot normalize release delay");
        }
        private static void VanishingTransfer()
        {
            var model = Timed(transfer: double.Epsilon);
            Reject(() => Plan(model, Select("go", .02, 1)), "positive transfer interval cannot silently collapse into simultaneous transition");
            Check(model.Transfer == ContactTransfer.BreakBeforeMake, "precision refusal cannot change transfer semantics");
        }
        private static void VanishingBounce()
        {
            var model = Timed(bounce: double.Epsilon);
            Reject(() => Plan(model, Select("go", .02, 1)), "positive settling tail cannot disappear through clock rounding");
            Check(model["bounceSeconds"].Typ == double.Epsilon, "quiet bounce precision refusal preserves source duration");
        }
        private static void VanishingMotion()
        {
            var model = Timed(motion: double.Epsilon);
            Reject(() => Plan(model, Select("go", .02, 1)), "positive motion duration cannot silently become instantaneous");
            Check(model["motionSeconds"].Typ == double.Epsilon, "motion precision refusal preserves source duration");
        }
        private static void VanishingBounceOffset()
        {
            var model = Model();
            var pattern = new SwitchBouncePattern(new[] { double.Epsilon });
            var command = Select("go", .02, 1);
            Reject(() => new SwitchActuationPlan(model, pattern, new[] { command }), "positive normalized bounce product that underflows cannot become coincident edge");
            Check(pattern.NormalizedToggleTimes.Single() == double.Epsilon, "underflow refusal cannot edit normalized source pattern");
        }
        private static void CoincidentBounceFractions()
        {
            var model = Model();
            double later = Math.BitIncrement(.5);
            var pattern = new SwitchBouncePattern(new[] { .5, later });
            Check(later > .5, "fixture uses genuinely distinct normalized bounce fractions");
            Reject(() => new SwitchActuationPlan(model, pattern, new[] { Select("go", .02, 1) }), "distinct normalized fractions mapping to same physical route clock refused");
        }
        private static void OrdinaryBounce()
        {
            var model = Model();
            var pattern = new SwitchBouncePattern(new[] { .1, .25, .45, .7 });
            var plan = new SwitchActuationPlan(model, pattern, new[] { Select("go", .02, 1) });
            Check(plan.Edges.Count == 10, "ordinary bounce waveform remains supported after precision guards");
            Check(plan.Edges.Count(e => e.IsBounce) == 8, "ordinary four-toggle bounce retains exactly eight route bounce edges");
            Check(plan.PositionAt(0, plan.EndSeconds) == 1, "precision checks preserve ordinary target state");
        }
        private static void ZeroAllowed()
        {
            var model = Timed(0, 0, 0, 0, 0);
            var plan = Plan(model, Select("go", .02, 1));
            Check(plan.EndSeconds == .02, "explicit zero intervals remain distinct from unrepresentable positive ones");
            Check(plan.Edges.Count == 2, "explicit zero transfer keeps both actual electrical transitions");
            Check(plan.Edges.All(e => e.Seconds == .02), "zero intervals use exact command time");
        }
        private static void TinyClockSupported()
        {
            var model = Timed(double.Epsilon, double.Epsilon, double.Epsilon, 0, double.Epsilon);
            var command = Select("tiny", double.Epsilon, 1);
            var plan = Plan(model, command);
            Check(plan.EndSeconds == 3 * double.Epsilon, "subnormal intervals accepted when command-scale clock actually resolves them");
            Check(plan.Edges.All(e => e.Seconds > command.Seconds), "tiny delay advances represented clock");
            Check(plan.EndSeconds > command.Seconds, "tiny retained horizon remains positive beyond command");
        }
        private static void LateClockRepresentable()
        {
            var model = Timed(1e-6, 1e-6, 1e-6, 1e-6, 1e-6);
            var plan = Plan(model, Select("late", 999999, 1));
            Check(plan.EndSeconds > 999999, "late command with resolvable intervals remains supported");
            Check(plan.EndSeconds < 1000000, "late resolvable schedule stays inside supported horizon");
        }
        private static void DistinctRouteSimultaneity()
        {
            var model = Timed(transfer: 0);
            var plan = Plan(model, Select("go", .02, 1));
            Check(plan.Edges[0].Seconds == plan.Edges[1].Seconds, "precision guard permits simultaneous transitions on different routes");
            Check(plan.Edges[0].RouteId != plan.Edges[1].RouteId, "simultaneous permitted edges belong to different actual routes");
        }
        private static void InputUnchanged()
        {
            var model = Timed(motion: double.Epsilon);
            var command = Select("go", .02, 1);
            string before = model.Describe();
            Reject(() => Plan(model, command), "unrepresentable schedule refused without source mutation");
            Check(model.Describe() == before, "precision guard leaves source description unchanged");
            Check(command.Seconds == .02, "precision guard cannot shift caller time to representable neighbor");
        }
        private static void PrecisionDoesNotClamp()
        {
            var model = Timed(operate: double.Epsilon);
            Reject(() => Plan(model, Select("go", 999999, 1)), "precision guard does not replace tiny delay with one ULP");
            Check(model["operateDelay"].Typ == double.Epsilon, "source tiny delay not promoted to clock-dependent value");
        }
        private static void EmptyPatternStillChecksTail()
        {
            var model = Timed(bounce: double.Epsilon);
            var pattern = Quiet;
            Reject(() => new SwitchActuationPlan(model, pattern, new[] { Select("go", .02, 1) }), "absent bounce edges cannot bypass retained positive settling interval precision");
            Check(pattern.NormalizedToggleTimes.Count == 0, "quiet source remains quiet after refusal");
        }
        private static void FinalRestoreDistinct()
        {
            var model = Model();
            var pattern = new SwitchBouncePattern(new[] { .9 });
            var plan = new SwitchActuationPlan(model, pattern, new[] { Select("go", .02, 1) });
            foreach (var route in model.Routes)
            {
                var edges = plan.Edges.Where(e => e.RouteId == route.Id).ToArray();
                Check(edges[2].Seconds > edges[1].Seconds, "odd-pattern final restore has positive represented dwell");
                Check(edges[2].ClosedAfter == route.ClosedAt(1), "odd-pattern final restore reaches actual target topology");
            }
        }
        private static void AllPublishedEdgesIncrease()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Rotary, positions: 8);
            var plan = new SwitchActuationPlan(a.Electrical, a.Bounce, SwitchEducationalFactory.ExampleCommands(a.Electrical));
            foreach (var route in plan.Model.Routes)
            {
                var edges = plan.Edges.Where(e => e.RouteId == route.Id).ToArray();
                for (int i = 1; i < edges.Length; i++)
                {
                    Check(edges[i].Seconds > edges[i - 1].Seconds, "published route clock strictly increasing");
                    Check(edges[i].ClosedAfter != edges[i - 1].ClosedAfter, "published route transitions alternate");
                }
            }
        }
    }
}
