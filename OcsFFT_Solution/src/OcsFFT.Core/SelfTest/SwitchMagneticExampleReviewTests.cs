using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchMagneticExampleReviewTests
    {
        public static void Run()
        {
            DefaultPickup();
            MaximumPickup();
            NearMaximumPickup();
            LargeHysteresis();
            NarrowHysteresis();
            ZeroRelease();
            VerySmallPickup();
            NegativePolarity();
            HoldFromRest();
            HoldFromPickup();
            ExactOperate();
            ExactRelease();
            NoHiddenFieldModel();
            SourceOwnership();
            PortableMaximum();
            RepeatedExample();
            MultiPolePickup();
        }
        private static ContactSwitchModel Magnetic(double operate, double release)
        {
            var model = Model(SwitchPackageStyle.GlassReed);
            model = Edit(model, "fieldReleaseTesla", release);
            return Edit(model, "fieldOperateTesla", operate);
        }
        private static SwitchActuationPlan Example(ContactSwitchModel model)
        {
            return new SwitchActuationPlan(model, Quiet, SwitchEducationalFactory.ExampleCommands(model));
        }
        private static SwitchActuationCommand Field(string id, double time, double magnitude)
        {
            return new SwitchActuationCommand(id, time, SwitchCommandKind.MagneticField, fieldTesla: magnitude);
        }
        private static void DefaultPickup()
        {
            var model = Model(SwitchPackageStyle.GlassReed);
            var plan = Example(model);
            Check(plan.Commands[0].FieldTesla > model["fieldOperateTesla"].Typ, "ordinary magnetic example retains ten percent overdrive");
            Check(plan.Receipts[0].ChangesPosition, "ordinary magnetic example actually picks up");
            Check(plan.Receipts[2].ChangesPosition, "ordinary magnetic example actually releases");
        }
        private static void MaximumPickup()
        {
            var model = Magnetic(10, .002);
            var plan = Example(model);
            Check(plan.Commands[0].FieldTesla == 10, "maximum pickup example uses supported endpoint not eleven tesla");
            Check(plan.Receipts[0].ChangesPosition, "maximum endpoint still meets inclusive operate threshold");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "maximum pickup example completes release");
        }
        private static void NearMaximumPickup()
        {
            var model = Magnetic(9.5, .002);
            var plan = Example(model);
            Check(plan.Commands[0].FieldTesla == 10, "near maximum overdrive clamped to command support only");
            Check(model["fieldOperateTesla"].Typ == 9.5, "field example cannot lower model pickup threshold");
            Check(plan.Receipts[0].ChangesPosition, "clamped overdrive still operates model");
        }
        private static void LargeHysteresis()
        {
            var model = Magnetic(10, 0);
            var plan = Example(model);
            Check(plan.Commands[1].FieldTesla == 5, "wide hysteresis hold is explicit midpoint");
            Check(!plan.Receipts[1].ChangesPosition, "wide hold retains active history");
            Check(plan.Commands[2].FieldTesla == 0, "wide hysteresis release command explicit zero field");
        }
        private static void NarrowHysteresis()
        {
            var model = Magnetic(10, .004);
            model = Edit(model, "fieldReleaseTesla", 9.999);
            var plan = Example(model);
            Check(plan.Commands[1].FieldTesla > 9.999, "narrow hold exceeds release threshold");
            Check(plan.Commands[1].FieldTesla < 10, "narrow hold remains below pickup threshold");
            Check(!plan.Receipts[1].ChangesPosition, "narrow midpoint retains active state");
        }
        private static void ZeroRelease()
        {
            var model = Magnetic(.005, 0);
            var plan = Example(model);
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "inclusive zero release threshold releases at zero");
            Check(plan.Receipts.Last().ChangesPosition, "zero threshold release accounted as actual move");
        }
        private static void VerySmallPickup()
        {
            var model = Magnetic(1e-200, 0);
            var plan = Example(model);
            Check(plan.Commands[0].FieldTesla > 0, "small finite pickup not rounded to absent field");
            Check(plan.Receipts.First().ChangesPosition, "small supported pickup acts under existing magnitude law");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "small pickup example retains final release");
        }
        private static void NegativePolarity()
        {
            var model = Magnetic(10, 0);
            var plan = Plan(model, Field("negative", .02, -10), Field("off", .08, 0));
            Check(plan.Receipts.First().ChangesPosition, "negative supported endpoint uses magnitude pickup");
            Check(plan.Receipts.Last().ChangesPosition, "negative pickup still releases under explicit zero field");
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "negative pickup history returns rest");
        }
        private static void HoldFromRest()
        {
            var model = Magnetic(.005, .002);
            var plan = Plan(model, Field("hold", .02, .0035));
            Check(!plan.Receipts.Single().ChangesPosition, "hysteresis midpoint cannot pick up from inactive rest");
            Check(plan.Motions.Count == 0, "inactive midpoint invents no mechanical motion");
            Check(plan.Edges.Count == 0, "inactive midpoint invents no electrical transition");
        }
        private static void HoldFromPickup()
        {
            var model = Magnetic(.005, .002);
            var plan = Plan(model, Field("on", .02, .005), Field("hold", .08, .0035));
            Check(plan.PositionAt(0, plan.EndSeconds) == 1, "midpoint after pickup retains active position");
            Check(plan.Motions.Count == 1, "active midpoint adds no second motion");
            Check(!plan.Receipts.Last().ChangesPosition, "active hold receipt explicitly nonmoving");
        }
        private static void ExactOperate()
        {
            var model = Magnetic(10, 0);
            var plan = Plan(model, Field("on", .02, 10));
            Check(plan.PositionAt(0, plan.EndSeconds) == 1, "exact largest operate boundary inclusive");
            Check(plan.Commands.Single().FieldTesla == 10, "exact field endpoint retained not nudged");
        }
        private static void ExactRelease()
        {
            var model = Magnetic(.005, .002);
            var plan = Plan(model, Field("on", .02, .005), Field("off", .08, .002));
            Check(plan.PositionAt(0, plan.EndSeconds) == 0, "exact release boundary inclusive");
            Check(plan.Motions.Last().ToPosition == 0, "release interval target actual rest");
        }
        private static void NoHiddenFieldModel()
        {
            var model = Magnetic(10, 0);
            var plan = Example(model);
            Check(plan.Receipts.All(r => r.Interpretation.Contains("no magnet geometry")), "example receipts disclose absence of field extraction");
            Check(model.Describe().Contains("not measured random statistics"), "example cannot imply calibrated bounce statistics");
        }
        private static void SourceOwnership()
        {
            var model = Magnetic(10, 0);
            var before = model.Describe();
            Example(model);
            Check(model.Describe() == before, "magnetic example construction cannot relabel source model");
            Check(model["fieldOperateTesla"].Typ == 10, "overdrive clamp cannot clamp retained threshold");
        }
        private static void PortableMaximum()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.GlassReed);
            var model = Magnetic(10, 0);
            var assembly = new SwitchEducationalAssembly(model, a.Physical, a.Bounce);
            var source = Document(assembly);
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Plan.Commands.First().FieldTesla == 10, "portable example retains supported max field");
            Check(loaded.Assembly.Electrical["fieldOperateTesla"].Typ == 10, "portable model retains max threshold");
            Check(loaded.Plan.PositionAt(0, loaded.Plan.EndSeconds) == 0, "portable max field cycle complete");
        }
        private static void RepeatedExample()
        {
            var model = Magnetic(9.5, 0);
            var first = Example(model);
            var second = Example(model);
            Check(first.Commands.Select(c => c.FieldTesla).SequenceEqual(second.Commands.Select(c => c.FieldTesla)), "bounded magnetic example deterministic");
            Check(first.Edges.Select(e => e.ClosedAfter).SequenceEqual(second.Edges.Select(e => e.ClosedAfter)), "bounded field sequence produces deterministic retained topology");
        }
        private static void MultiPolePickup()
        {
            var model = Model(SwitchPackageStyle.GlassReed, poles: 3);
            model = Edit(model, "fieldOperateTesla", 10);
            var plan = Example(model);
            Check(plan.Motions.Count == 6, "three magnetic poles each pickup and release");
            Check(plan.Motions.Select(m => m.Pole).Distinct().Count() == 3, "magnetic example cannot merge independent terminal poles");
            Check(plan.Commands.Count == 3, "uniform prescribed field remains one gang history");
        }
    }
}
