using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPortableScheduleReviewTests
    {
        public static void Run()
        {
            TinyOperate();
            TinyRelease();
            TinyTransfer();
            TinyBounce();
            TinyMotion();
            TinyFraction();
            CoincidentFractions();
            ClockReorder();
            ClockDuplicate();
            CommandIdentityDuplicate();
            DerivedEdgesNotAuthority();
            DerivedMotionsNotAuthority();
            DerivedReceiptsNotAuthority();
            ZeroTimingRoundtrip();
            SlowExamplesRoundtrip();
            SourceAfterFailure();
            SameJsonRebuild();
            DistinctImportedInstances();
            ExplicitPlanModelIdentity();
            ExplicitBounceIdentity();
            QuietPatternRoundtrip();
            MaxIdentityRoundtrip();
        }
        private static JsonObject Tiny(string key)
        {
            var root = Record();
            root["electrical"]["settings"][key]["value"] = double.Epsilon;
            return root;
        }
        private static void TinyOperate()
        {
            var root = Tiny("operateDelay");
            Refuse(root, "portable positive operate interval cannot disappear in rebuilt physical clock");
        }
        private static void TinyRelease()
        {
            var root = Tiny("releaseDelay");
            Refuse(root, "portable positive release interval cannot collapse during imported return command");
        }
        private static void TinyTransfer()
        {
            var root = Tiny("transferSeconds");
            Refuse(root, "portable positive transfer cannot collapse into zero-duration topology");
        }
        private static void TinyBounce()
        {
            var root = Tiny("bounceSeconds");
            Refuse(root, "portable positive bounce cannot collapse into coincident imported edges");
        }
        private static void TinyMotion()
        {
            var root = Tiny("motionSeconds");
            Refuse(root, "portable positive motion cannot collapse to instantaneous preview");
        }
        private static void TinyFraction()
        {
            var root = Record();
            root["bounce"] = new JsonArray(double.Epsilon);
            Refuse(root, "portable normalized positive fraction whose clock product vanishes refused");
        }
        private static void CoincidentFractions()
        {
            var root = Record();
            root["bounce"] = new JsonArray(.5, Math.BitIncrement(.5));
            Refuse(root, "portable distinct fractions cannot create same-route coincident physical events");
        }
        private static void ClockReorder()
        {
            var root = Record();
            root["commands"][1]["seconds"] = .01;
            Refuse(root, "import cannot reorder caller commands to repair clock order");
        }
        private static void ClockDuplicate()
        {
            var root = Record();
            root["commands"][1]["seconds"] = .02;
            Refuse(root, "same-clock command authority cannot be merged silently");
        }
        private static void CommandIdentityDuplicate()
        {
            var root = Record();
            root["commands"][1]["id"] = root["commands"][0]["id"].GetValue<string>();
            Refuse(root, "duplicate command identities cannot alias receipt authority");
        }
        private static void DerivedEdgesNotAuthority()
        {
            var root = Record();
            root["edges"] = new JsonArray();
            Refuse(root, "import refuses external derived-edge authority alongside actual command source");
        }
        private static void DerivedMotionsNotAuthority()
        {
            var root = Record();
            root["motions"] = new JsonArray();
            Refuse(root, "import refuses external motion authority independent of retained time coefficients");
        }
        private static void DerivedReceiptsNotAuthority()
        {
            var root = Record();
            root["receipts"] = new JsonArray();
            Refuse(root, "import refuses preclaimed action interpretation authority");
        }
        private static void ZeroTimingRoundtrip()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var model = Timed(0, 0, 0, 0, 0, a.Electrical);
            var source = Document(new SwitchEducationalAssembly(model, a.Physical, a.Bounce));
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Plan.EndSeconds == source.Plan.Commands.Last().Seconds, "explicit zero timing stays zero on reconstruction");
            Check(loaded.Plan.Edges.Count == 4, "zero timing roundtrip keeps actual two-route complete cycle");
            Check(loaded.Plan.Edges.All(e => !e.IsBounce), "zero bounce duration does not invent pattern edges");
        }
        private static void SlowExamplesRoundtrip()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var model = Timed(motion: .2, model: a.Electrical);
            var source = Document(new SwitchEducationalAssembly(model, a.Physical, a.Bounce));
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Plan.Commands[1].Seconds > .22, "portable example retains necessary slow-motion command spacing");
            Check(loaded.Plan.EndSeconds == source.Plan.EndSeconds, "portable example preserves complete slow-motion horizon");
            Check(loaded.Assembly.Electrical["motionSeconds"].Typ == .2, "portable example cannot shorten source motion");
        }
        private static void SourceAfterFailure()
        {
            var source = Document();
            string before = source.ToJson();
            var root = Record(source);
            root["bounce"] = new JsonArray(double.Epsilon);
            Refuse(root, "failed portable physical-clock reconstruction atomic");
            Check(source.ToJson() == before, "failed reconstruction cannot mutate existing document");
        }
        private static void SameJsonRebuild()
        {
            var source = Document();
            string text = source.ToJson();
            var a = SwitchExperimentDocument.FromJson(text);
            var b = SwitchExperimentDocument.FromJson(text);
            Check(a.ToJson() == b.ToJson(), "same retained JSON reconstructs deterministic source records");
            Check(a.Plan.Edges.Select(e => e.Id).SequenceEqual(b.Plan.Edges.Select(e => e.Id)), "same retained JSON reconstructs deterministic derived ids");
            Check(a.Plan.Edges.Select(e => e.Seconds).SequenceEqual(b.Plan.Edges.Select(e => e.Seconds)), "same retained JSON reconstructs deterministic physical clocks");
        }
        private static void DistinctImportedInstances()
        {
            string text = Document().ToJson();
            var a = SwitchExperimentDocument.FromJson(text);
            var b = SwitchExperimentDocument.FromJson(text);
            Check(!ReferenceEquals(a.Assembly.Electrical, b.Assembly.Electrical), "separate imports own independently validated models");
            Check(!ReferenceEquals(a.Plan, b.Plan), "separate imports own independently derived plans");
            Check(!ReferenceEquals(a.Assembly.Physical, b.Assembly.Physical), "separate imports own independent physical authorities");
        }
        private static void ExplicitPlanModelIdentity()
        {
            var loaded = SwitchExperimentDocument.FromJson(Document().ToJson());
            Check(ReferenceEquals(loaded.Plan.Model, loaded.Assembly.Electrical), "imported plan references exact imported electrical authority");
            Check(loaded.Plan.Model.Id == loaded.Assembly.Electrical.Id, "imported identity not substituted from different lookalike model");
        }
        private static void ExplicitBounceIdentity()
        {
            var loaded = SwitchExperimentDocument.FromJson(Document().ToJson());
            Check(ReferenceEquals(loaded.Plan.Bounce, loaded.Assembly.Bounce), "imported plan references actual imported bounce authority");
            Check(loaded.Plan.Bounce.NormalizedToggleTimes.Count == 4, "import retains exact explicit factory bounce inventory");
        }
        private static void QuietPatternRoundtrip()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var source = Document(new SwitchEducationalAssembly(a.Electrical, a.Physical, Quiet));
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Plan.Bounce.NormalizedToggleTimes.Count == 0, "explicit quiet pattern not replaced by example pattern");
            Check(loaded.Plan.Edges.Count == 4, "quiet portable complete cycle retains exactly four electrical transitions");
            Check(loaded.Plan.Edges.All(e => !e.IsBounce), "quiet imported edges never labeled stochastic bounce");
        }
        private static void MaxIdentityRoundtrip()
        {
            var source = Document(commands: new[] { Select(new string('c', 120), .02, 1) });
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            Check(loaded.Plan.Commands.Single().Id.Length == 120, "portable maximum command identity untruncated");
            Check(loaded.Plan.Edges.All(e => e.Id.Length < 20), "portable derived edge identities independent of source identity budget");
            Check(loaded.Plan.Edges.All(e => e.CommandId.Length == 120), "portable derived edges keep full command attribution");
        }
    }
}
