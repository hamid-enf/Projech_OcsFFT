using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchExampleTimingReviewTests
    {
        public static void Run()
        {
            DefaultMaintained();
            DefaultMomentary();
            DefaultLatch();
            DefaultEmergency();
            DefaultBank();
            SlowOperate();
            SlowRelease();
            SlowTransfer();
            SlowBounce();
            SlowMotion();
            MaximumTiming();
            EightWaySelector();
            EightPoleBank();
            SlowMomentary();
            SlowLatch();
            SlowEmergency();
            SlowField();
            ZeroTiming();
            StableRepetition();
            NullModel();
        }
        private static SwitchActuationPlan Example(ContactSwitchModel model)
        {
            var commands = SwitchEducationalFactory.ExampleCommands(model);
            return new SwitchActuationPlan(model, Quiet, commands);
        }
        private static void DefaultMaintained()
        {
            var model = Model();
            var commands = SwitchEducationalFactory.ExampleCommands(model);
            Check(commands.Count == 2, "default maintained example retains two explicit commands");
            Check(commands[0].Seconds == .02, "default maintained first nominal time retained");
            Check(commands[1].Seconds == .06, "default maintained rest nominal time retained");
            Check(commands[1].Position == 0, "default maintained final target rest");
        }
        private static void DefaultMomentary()
        {
            var model = Model(SwitchPackageStyle.PushButton);
            var commands = SwitchEducationalFactory.ExampleCommands(model);
            Check(commands.Count == 4, "momentary example retains two press/release pairs");
            Check(commands[1].Seconds == .08, "default momentary release nominal time retained");
            Check(commands[2].Seconds == .12, "default momentary second press time retained");
            Check(commands[3].Seconds == .18, "default momentary final release time retained");
        }
        private static void DefaultLatch()
        {
            var model = Model(SwitchPackageStyle.PushButton, action: ContactSwitchAction.PushLatch);
            var plan = Example(model);
            Check(plan.Commands.Count == 4, "push latch keeps release history in example");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "push latch example ends at rest after second press");
            Check(plan.Receipts.Count(r => r.ChangesPosition) == 2, "push latch example has exactly two actual position changes");
        }
        private static void DefaultEmergency()
        {
            var model = Model(SwitchPackageStyle.PushButton, action: ContactSwitchAction.EmergencyLatch);
            var plan = Example(model);
            Check(plan.Commands.Last().Kind == SwitchCommandKind.Reset, "emergency example contains explicit reset");
            Check(plan.Commands.Count == 3, "emergency history not replaced by selector shortcut");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "emergency example returns only after reset");
        }
        private static void DefaultBank()
        {
            var model = Model(SwitchPackageStyle.DipBank, poles: 3);
            var plan = Example(model);
            Check(plan.Commands.Count == 3, "bank example contains one actual command per pole");
            Check(plan.Commands.Select(c => c.Pole.Value).SequenceEqual(new[] { 0, 1, 2 }), "bank example retains pole declaration order");
            Check(plan.Commands.All(c => c.Position == 1), "bank example explicitly selects each pole");
        }
        private static void SlowOperate()
        {
            var model = Timed(operate: .2);
            var plan = Example(model);
            Check(plan.Commands[1].Seconds > .22, "example rest command waits for slow pickup");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "slow pickup example remains complete");
            Check(plan.Model["operateDelay"].Typ == .2, "example does not shorten physical delay");
        }
        private static void SlowRelease()
        {
            var model = Timed(release: .2);
            var plan = Example(model);
            Check(plan.EndSeconds > plan.Commands.Last().Seconds + .2, "release tail retained beyond last example command");
            Check(plan.Model["releaseDelay"].Typ == .2, "example cannot normalize slow release to factory default");
        }
        private static void SlowTransfer()
        {
            var model = Timed(transfer: .4);
            var plan = Example(model);
            Check(plan.Commands[1].Seconds > .42, "slow transfer determines safe example spacing");
            Check(plan.Edges.Count == 4, "quiet two-way transfer still contains actual opening/closing edges");
            Check(plan.Model["transferSeconds"].Typ == .4, "transfer interval not clamped");
        }
        private static void SlowBounce()
        {
            var model = Timed(bounce: .7);
            var plan = Example(model);
            Check(plan.Commands[1].Seconds > .72, "retained bounce horizon matters even without toggles");
            Check(plan.Bounce.NormalizedToggleTimes.Count == 0, "timing correction cannot invent bounce waveform");
            Check(plan.EndSeconds > 1.4, "last settling tail remains represented");
        }
        private static void SlowMotion()
        {
            var model = Timed(motion: .9);
            var plan = Example(model);
            Check(plan.Commands[1].Seconds > .92, "example spacing respects actuator motion horizon");
            Check(plan.Motions.All(m => m.EndSeconds - m.StartSeconds > .899), "slow kinematic motion retained for both transitions");
        }
        private static void MaximumTiming()
        {
            var model = Timed(60, 60, 60, 60, 60);
            var plan = Example(model);
            Check(plan.EndSeconds < 1000, "maximum supported timing example remains inside global clock support");
            Check(plan.Commands[1].Seconds > 180, "example waits for delay plus transfer plus bounce");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "maximum supported timing retains final rest");
        }
        private static void EightWaySelector()
        {
            var model = Timed(operate: .1, model: Model(SwitchPackageStyle.Rotary, positions: 8));
            var plan = Example(model);
            Check(plan.Commands.Count == 8, "eight-way selector visits seven nonrest positions then rest");
            Check(plan.Commands.Take(7).Select(c => c.Position).SequenceEqual(Enumerable.Range(1, 7)), "selector path preserves each requested position");
            Check(plan.Motions.Count == 8, "all selector moves retained despite retiming");
        }
        private static void EightPoleBank()
        {
            var model = Timed(motion: .1, model: Model(SwitchPackageStyle.DipBank, poles: 8));
            var plan = Example(model);
            Check(plan.Motions.Count == 8, "slow bank keeps one independent motion per pole");
            Check(plan.Motions.Select(m => m.Pole).Distinct().Count() == 8, "slow bank cannot gang poles to save time");
            Check(plan.Commands.Last().Seconds > .7, "slow bank example explicitly extends its clock");
        }
        private static void SlowMomentary()
        {
            var model = Timed(.1, .2, .3, .4, .5, Model(SwitchPackageStyle.PushButton));
            var plan = Example(model);
            Check(plan.Motions.Count == 4, "slow momentary retains four mechanical moves");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "slow momentary final release reaches rest");
            Check(plan.Commands[1].Seconds > .9, "conservative spacing includes slower return law");
        }
        private static void SlowLatch()
        {
            var model = Timed(motion: .2, model: Model(SwitchPackageStyle.PushButton, action: ContactSwitchAction.PushLatch));
            var plan = Example(model);
            Check(plan.Commands.Count == 4, "slow latch retains explicit release commands");
            Check(plan.Motions.Count == 2, "retiming cannot turn latch releases into motion");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "slow latch complete cycle returns rest");
        }
        private static void SlowEmergency()
        {
            var model = Timed(release: .5, model: Model(SwitchPackageStyle.PushButton, action: ContactSwitchAction.EmergencyLatch));
            var plan = Example(model);
            Check(!plan.Receipts[1].ChangesPosition, "slow emergency release remains nonresetting");
            Check(plan.Receipts[2].ChangesPosition, "slow emergency explicit reset still moves");
            Check(plan.Commands[2].Seconds > plan.Commands[1].Seconds, "slow emergency clocks remain strictly ordered");
        }
        private static void SlowField()
        {
            var model = Timed(transfer: .5, model: Model(SwitchPackageStyle.GlassReed));
            var plan = Example(model);
            Check(plan.Commands.Count == 3, "slow magnetic history keeps pickup/hold/release");
            Check(!plan.Receipts[1].ChangesPosition, "retimed hysteresis hold does not move contacts");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "slow magnetic final zero field releases");
        }
        private static void ZeroTiming()
        {
            var model = Timed(0, 0, 0, 0, 0);
            var plan = Example(model);
            Check(plan.Commands[0].Seconds == .02, "zero timing does not erase positive first command clock");
            Check(plan.Commands[1].Seconds == .06, "zero timing preserves nominal selector rest clock");
            Check(plan.EndSeconds == .06, "zero timing horizon equals final explicit command");
        }
        private static void StableRepetition()
        {
            var model = Timed(motion: .3);
            var first = SwitchEducationalFactory.ExampleCommands(model);
            var second = SwitchEducationalFactory.ExampleCommands(model);
            Check(first.Select(c => c.Seconds).SequenceEqual(second.Select(c => c.Seconds)), "example retiming deterministic");
            Check(first.Select(c => c.Id).SequenceEqual(second.Select(c => c.Id)), "example identities deterministic");
            Check(model["motionSeconds"].Typ == .3, "example production leaves source model unchanged");
        }
        private static void NullModel()
        {
            Reject(() => SwitchEducationalFactory.ExampleCommands(null), "missing example model rejected explicitly");
        }
    }
}
