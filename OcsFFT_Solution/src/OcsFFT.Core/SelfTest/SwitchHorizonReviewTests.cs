using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchHorizonReviewTests
    {
        public static void Run()
        {
            LateOperate();
            LateRelease();
            LateTransfer();
            LateBounce();
            LateMotion();
            ExactMaximum();
            ZeroTimingAtMaximum();
            NoOpAtMaximum();
            EmptyPlan();
            MotionSampleNaN();
            MotionSampleInfinite();
            MotionSampleNegative();
            MotionSampleMaximum();
            MotionBeforeStart();
            MotionAfterEnd();
            HorizonIncludesQuietBounce();
            EventInsideSupport();
            RefusalLeavesInput();
            ReturnHorizon();
            BankHorizon();
        }
        private static void LateOperate()
        {
            var model = Timed(operate: 60);
            Reject(() => Plan(model, Select("late", 999999, 1)), "operate delay cannot push settling beyond query clock support");
            Check(model["operateDelay"].Typ == 60, "horizon refusal cannot reduce retained operate delay");
        }
        private static void LateRelease()
        {
            var model = Timed(release: 60);
            Reject(() => Plan(model, Select("go", .02, 1), Select("late", 999999, 0)), "return delay cannot push horizon beyond clock support");
            Check(model.RestPosition == 0, "release horizon refusal cannot rewrite rest position");
        }
        private static void LateTransfer()
        {
            var model = Timed(transfer: 60);
            Reject(() => Plan(model, Select("late", 999999, 1)), "transfer tail beyond clock support refused");
            Check(model["transferSeconds"].Typ == 60, "transfer refusal cannot silently shorten transfer interval");
        }
        private static void LateBounce()
        {
            var model = Timed(bounce: 60);
            Reject(() => Plan(model, Select("late", 999999, 1)), "quiet bounce settling tail beyond query horizon refused");
            Check(model["bounceSeconds"].Typ == 60, "quiet bounce duration retained after refused plan");
        }
        private static void LateMotion()
        {
            var model = Timed(motion: 60);
            Reject(() => Plan(model, Select("late", 999999, 1)), "kinematic tail beyond query support refused even if contacts settle sooner");
            Check(model["motionSeconds"].Typ == 60, "refused motion horizon cannot alter physical time input");
        }
        private static void ExactMaximum()
        {
            var model = Timed(1, 1, 0, 0, 1);
            var plan = Plan(model, Select("last", 999999, 1));
            Check(plan.EndSeconds == 1000000, "settling exactly at maximum query clock accepted");
            Check(plan.PositionAt(0, 1000000) == 1, "accepted maximum horizon is mechanically queryable");
            Check(plan.ClosedAt(Route(model, 1), 1000000, true), "accepted maximum horizon electrically queryable on right side");
        }
        private static void ZeroTimingAtMaximum()
        {
            var model = Timed(0, 0, 0, 0, 0);
            var plan = Plan(model, Select("last", 1000000, 1));
            Check(plan.EndSeconds == 1000000, "zero-duration transition at maximum clock accepted");
            Check(plan.Edges.All(e => e.Seconds == 1000000), "zero-duration electrical transitions retain exact max clock");
            Check(plan.ClosedAt(Route(model, 1), 1000000, true), "right-sided maximum-clock closure accessible");
        }
        private static void NoOpAtMaximum()
        {
            var plan = Plan(null, Select("noop", 1000000, 0));
            Check(plan.EndSeconds == 1000000, "maximum-clock no-op retains explicit command horizon");
            Check(plan.Edges.Count == 0, "no-op cannot add settling tail without motion");
            Check(plan.Motions.Count == 0, "no-op cannot invent actuator interval");
        }
        private static void EmptyPlan()
        {
            var plan = Plan();
            Check(plan.EndSeconds == 0, "empty schedule horizon remains exactly zero");
            Check(plan.PositionAt(0, 1000000) == 0, "empty rest extends through supported clock");
            Check(plan.Commands.Count == 0, "empty schedule cannot inject educational examples");
        }
        private static SwitchMotionInterval Motion()
        {
            return Plan(null, Select("go", .02, 1)).Motions.Single();
        }
        private static void MotionSampleNaN()
        {
            var motion = Motion();
            Reject(() => motion.PositionAt(double.NaN), "direct interval query cannot leak NaN blend");
            Check(motion.FromPosition == 0 && motion.ToPosition == 1, "bad interval query cannot mutate endpoints");
        }
        private static void MotionSampleInfinite()
        {
            var motion = Motion();
            Reject(() => motion.PositionAt(double.PositiveInfinity), "direct interval query cannot accept infinite settled clock");
            Reject(() => motion.PositionAt(double.NegativeInfinity), "direct interval query cannot accept negative infinite rest clock");
        }
        private static void MotionSampleNegative()
        {
            var motion = Motion();
            Reject(() => motion.PositionAt(-double.Epsilon), "direct interval clock shares plan nonnegative support");
            Reject(() => motion.PositionAt(-1), "negative interval clock refused rather than silently returning initial position");
        }
        private static void MotionSampleMaximum()
        {
            var motion = Motion();
            Check(motion.PositionAt(1000000) == 1, "direct interval allows maximum finite supported clock");
            Reject(() => motion.PositionAt(1000001), "direct interval rejects clock above plan query support");
        }
        private static void MotionBeforeStart()
        {
            var motion = Motion();
            Check(motion.PositionAt(0) == 0, "supported pre-motion sample retains from position");
            Check(motion.PositionAt(motion.StartSeconds) == 0, "exact motion start remains from position");
            Check(motion.StartSeconds == .02, "direct samples cannot shift motion start");
        }
        private static void MotionAfterEnd()
        {
            var motion = Motion();
            Check(motion.PositionAt(motion.EndSeconds) == 1, "exact finite motion endpoint reaches target");
            Check(motion.PositionAt(motion.EndSeconds + .1) == 1, "supported post-motion sample retains target");
            Check(motion.ToPosition == 1, "sampling cannot modify target state");
        }
        private static void HorizonIncludesQuietBounce()
        {
            var model = Timed(1, 1, 2, 3, 1);
            var plan = Plan(model, Select("go", 10, 1));
            Check(plan.EndSeconds == 16, "plan horizon includes delay transfer and quiet bounce");
            Check(plan.Edges.Max(e => e.Seconds) == 13, "quiet bounce cannot invent toggle at horizon");
            Check(plan.Motions.Single().SettledSeconds == 16, "motion record discloses independent electrical settling");
        }
        private static void EventInsideSupport()
        {
            var model = Timed(1, 1, 1, 1, 1);
            var pattern = new SwitchBouncePattern(new[] { .25, .75 });
            var plan = new SwitchActuationPlan(model, pattern, new[] { Select("last", 999997, 1) });
            Check(plan.EndSeconds == 1000000, "combined timing can exactly consume remaining support");
            Check(plan.Edges.All(e => e.Seconds <= 1000000), "every retained edge belongs to supported clock interval");
            Check(plan.Edges.All(e => e.Seconds > 999997), "positive electrical delay retained at late clock");
        }
        private static void RefusalLeavesInput()
        {
            var model = Timed(60, 60, 60, 60, 60);
            var command = Select("late", 999999, 1);
            Reject(() => Plan(model, command), "unsupported total horizon refused atomically");
            Check(command.Seconds == 999999 && command.Position == 1, "plan refusal cannot retime caller command");
            Check(model["bounceSeconds"].Typ == 60, "plan refusal cannot trim source settling law");
        }
        private static void ReturnHorizon()
        {
            var model = Timed(1, 2, 0, 0, 1);
            var plan = Plan(model, Select("go", 1, 1), Select("home", 999998, 0));
            Check(plan.EndSeconds == 1000000, "return-specific release timing included at supported endpoint");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "return horizon reaches actual rest target");
        }
        private static void BankHorizon()
        {
            var model = Timed(1, 1, 0, 0, 1, Model(SwitchPackageStyle.DipBank, poles: 2));
            var plan = Plan(model, Select("last", 999999, 1, 1));
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "late bank command leaves unselected pole at rest");
            Check(plan.PositionAt(1, plan.EndSeconds) == 1, "late bank command reaches selected pole endpoint");
            Check(plan.EndSeconds == 1000000, "bank uses same global supported horizon");
        }
    }
}
