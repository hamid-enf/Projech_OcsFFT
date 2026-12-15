using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchMotionShapeReviewTests
    {
        public static void Run()
        {
            DepartureEndpoints();
            ReturnEndpoints();
            DepartureQuarter();
            DepartureMidpoint();
            DepartureThreeQuarter();
            ReturnQuarter();
            ReturnMidpoint();
            SymmetricShape();
            MotionClock();
            IndependentSettling();
            GangIntervals();
            MultiPositionScale();
            RestBetweenMoves();
            SettledAfterMoves();
            NoOpHasNoInterval();
            DirectAndPlanAgree();
            SnapshotUsesPlan();
            SlowContactNoMotionStretch();
            SlowMotionNoContactStretch();
            RetainedCommandIdentity();
        }
        private static SwitchActuationPlan Cycle()
        {
            return Plan(Timed(motion: .04), Select("away", .1, 1), Select("home", .3, 0));
        }
        private static double At(SwitchMotionInterval motion, double fraction)
        {
            return motion.PositionAt(motion.StartSeconds + fraction * (motion.EndSeconds - motion.StartSeconds));
        }
        private static void DepartureEndpoints()
        {
            var motion = Cycle().Motions[0];
            Check(motion.FromPosition == 0, "departure records actual rest source");
            Check(motion.ToPosition == 1, "departure records explicit commanded target");
            Check(At(motion, 0) == 0, "departure starts exactly at source position");
            Check(At(motion, 1) == 1, "departure ends exactly at target position");
        }
        private static void ReturnEndpoints()
        {
            var motion = Cycle().Motions[1];
            Check(motion.FromPosition == 1, "return starts from prior retained selection");
            Check(motion.ToPosition == 0, "return target is actual rest");
            Check(At(motion, 0) == 1, "return start sample at selection");
            Check(At(motion, 1) == 0, "return endpoint sample at rest");
        }
        private static void DepartureQuarter()
        {
            var motion = Cycle().Motions[0];
            Near(At(motion, .25), .15625, "existing cubic smoothstep quarter value");
            Check(At(motion, .25) < .25, "departure begins slower than linear interpolation");
        }
        private static void DepartureMidpoint()
        {
            var motion = Cycle().Motions[0];
            Near(At(motion, .5), .5, "existing cubic midpoint exact within roundoff");
            Check(At(motion, .5) > At(motion, .25), "departure monotonic through midpoint");
        }
        private static void DepartureThreeQuarter()
        {
            var motion = Cycle().Motions[0];
            Near(At(motion, .75), .84375, "existing cubic three-quarter value");
            Check(At(motion, .75) > .75, "departure approaches target faster than linear interior position");
        }
        private static void ReturnQuarter()
        {
            var motion = Cycle().Motions[1];
            Near(At(motion, .25), .84375, "return quarter mirrors departure position");
            Check(At(motion, .25) < 1, "return leaves previous selection");
        }
        private static void ReturnMidpoint()
        {
            var motion = Cycle().Motions[1];
            Near(At(motion, .5), .5, "return midpoint");
            Check(At(motion, .75) < At(motion, .5), "return position monotonically decreases");
        }
        private static void SymmetricShape()
        {
            var plan = Cycle();
            Near(At(plan.Motions[0], .25) + At(plan.Motions[1], .25), 1, "departure and return are complementary under same retained kinematics");
            Near(At(plan.Motions[0], .75) + At(plan.Motions[1], .75), 1, "complementary shape retained near endpoints");
        }
        private static void MotionClock()
        {
            var plan = Cycle();
            Check(plan.Motions[0].StartSeconds == .1, "departure starts at actual command clock");
            Check(plan.Motions[1].StartSeconds == .3, "return starts at actual return command clock");
            Near(plan.Motions[0].EndSeconds - plan.Motions[0].StartSeconds, .04, "motion duration retained independently of command spacing");
        }
        private static void IndependentSettling()
        {
            var motion = Cycle().Motions[0];
            Check(motion.EndSeconds > motion.SettledSeconds, "slow kinematics can finish after electrical contact settling");
            Check(motion.SettledSeconds > motion.StartSeconds, "electrical settling still retains positive independent delay");
        }
        private static void GangIntervals()
        {
            var model = Timed(motion: .04, model: Model(poles: 3));
            var plan = Plan(model, Select("all", .1, 1));
            Check(plan.Motions.Count == 3, "gang command creates explicit interval per electrical pole");
            Check(plan.Motions.All(m => m.StartSeconds == .1), "gang poles share actual prescribed clock");
            Check(plan.Motions.Select(m => m.Pole).SequenceEqual(new[] { 0, 1, 2 }), "gang intervals retain actual pole order");
        }
        private static void MultiPositionScale()
        {
            var model = Timed(motion: .04, model: Model(SwitchPackageStyle.Rotary, positions: 8));
            var plan = Plan(model, Select("last", .1, 7));
            Near(At(plan.Motions.Single(), .5), 3.5, "rotary interval interpolates actual position coordinate not binary state");
            Check(plan.PositionAt(0, plan.EndSeconds) == 7, "multi-position endpoint retains actual last index");
        }
        private static void RestBetweenMoves()
        {
            var plan = Cycle();
            Check(plan.PositionAt(0, 0) == 0, "before first command actuator at actual rest");
            Check(plan.PositionAt(0, .2) == 1, "between completed moves actuator retains prior selection");
            Check(plan.PositionAt(0, .3) == 1, "return start is continuous with retained selected dwell");
        }
        private static void SettledAfterMoves()
        {
            var plan = Cycle();
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "complete cycle ends exactly at rest");
            Check(plan.PositionAt(0, 1) == 0, "complete cycle holds rest after all motion");
        }
        private static void NoOpHasNoInterval()
        {
            var plan = Plan(null, Select("rest", .1, 0));
            Check(plan.Motions.Count == 0, "explicit same-position command produces no fake motion shape");
            Check(!plan.Receipts.Single().ChangesPosition, "no-op motion absence agrees with action receipt");
        }
        private static void DirectAndPlanAgree()
        {
            var plan = Cycle();
            var motion = plan.Motions[0];
            double time = motion.StartSeconds + .25 * (motion.EndSeconds - motion.StartSeconds);
            Check(plan.PositionAt(0, time) == motion.PositionAt(time), "public plan and retained interval agree at interior clock");
            Check(plan.PositionAt(0, motion.EndSeconds) == motion.PositionAt(motion.EndSeconds), "public plan and interval agree at endpoint");
        }
        private static void SnapshotUsesPlan()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var model = Timed(motion: .04, model: a.Electrical);
            var plan = Plan(model, Select("go", .1, 1));
            var motion = plan.Motions.Single();
            double time = (motion.StartSeconds + motion.EndSeconds) / 2;
            var snapshot = new SwitchGeometrySnapshot(a.Physical, plan, time);
            Check(snapshot.Actuators.Single().NormalizedPosition == plan.PositionAt(0, time), "snapshot consumes actual plan position without second animation clock");
        }
        private static void SlowContactNoMotionStretch()
        {
            var model = Timed(bounce: .1, motion: .004);
            var plan = Plan(model, Select("go", .1, 1));
            Near(plan.Motions.Single().EndSeconds - .1, .004, "slow contact settling cannot stretch kinematic duration");
            Check(plan.EndSeconds > plan.Motions.Single().EndSeconds, "complete horizon still waits for contact law");
        }
        private static void SlowMotionNoContactStretch()
        {
            var model = Timed(motion: .1);
            var plan = Plan(model, Select("go", .1, 1));
            Check(plan.Edges.Max(e => e.Seconds) < plan.Motions.Single().EndSeconds, "slow kinematics cannot delay electrical edges beyond retained contact law");
            Check(plan.EndSeconds == plan.Motions.Single().EndSeconds, "complete horizon includes slow actuator tail");
        }
        private static void RetainedCommandIdentity()
        {
            var plan = Cycle();
            Check(plan.Motions[0].CommandId == "away", "departure interval attributed to actual departure command");
            Check(plan.Motions[1].CommandId == "home", "return interval attributed to actual return command");
            Check(plan.Motions.All(m => plan.Commands.Any(c => c.Id == m.CommandId)), "every motion resolves actual retained command authority");
        }
    }
}
