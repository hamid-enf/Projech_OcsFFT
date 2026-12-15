using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchReviewFixture
    {
        internal static readonly Provenance Evidence = new Provenance(SourceKind.UserDefined, "Authored switch source-review witness; not executed evidence");
        internal static void Check(bool value, string detail)
        {
            SelfTestHost.Check(value, "switch source review: " + detail);
        }
        internal static void Reject(Action action, string detail)
        {
            SelfTestHost.CheckThrows<ArgumentException>(action, "switch source refusal: " + detail);
        }
        internal static void Near(double actual, double expected, string detail)
        {
            Check(double.IsFinite(actual), detail + " finite");
            Check(Math.Abs(actual - expected) <= 1e-11 * Math.Max(Math.Abs(expected), 1e-10), detail + " value");
        }
        internal static ContactSwitchModel Model(SwitchPackageStyle style = SwitchPackageStyle.Toggle, int poles = 1, int positions = 2, ContactSwitchAction? action = null)
        {
            return SwitchEducationalFactory.Create(style, poles, positions, actionOverride: action).Electrical;
        }
        internal static ContactSwitchModel Edit(ContactSwitchModel model, string key, double value)
        {
            return model.With(key, value, Evidence);
        }
        internal static ContactSwitchModel Timed(double operate = .001, double release = .001, double transfer = .003, double bounce = .002, double motion = .004, ContactSwitchModel model = null)
        {
            var result = model ?? Model();
            result = Edit(result, "operateDelay", operate);
            result = Edit(result, "releaseDelay", release);
            result = Edit(result, "transferSeconds", transfer);
            result = Edit(result, "bounceSeconds", bounce);
            return Edit(result, "motionSeconds", motion);
        }
        internal static SwitchActuationCommand Select(string id, double seconds, int position, int? pole = null)
        {
            return new SwitchActuationCommand(id, seconds, SwitchCommandKind.Select, position, pole);
        }
        internal static SwitchActuationCommand Act(string id, double seconds, SwitchCommandKind kind)
        {
            return new SwitchActuationCommand(id, seconds, kind);
        }
        internal static SwitchBouncePattern Quiet => new SwitchBouncePattern(Array.Empty<double>());
        internal static SwitchActuationPlan Plan(ContactSwitchModel model = null, params SwitchActuationCommand[] commands)
        {
            return new SwitchActuationPlan(model ?? Model(), Quiet, commands);
        }
        internal static SwitchExperimentDocument Document(SwitchEducationalAssembly assembly = null, IEnumerable<SwitchActuationCommand> commands = null)
        {
            var a = assembly ?? SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var p = new SwitchActuationPlan(a.Electrical, a.Bounce, commands ?? SwitchEducationalFactory.ExampleCommands(a.Electrical));
            var settings = new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor, 5, 1, 100, 1e-6, 1e5, 25, .001, 1, IntegrationMethod.BackwardEuler);
            return new SwitchExperimentDocument(a, p, settings);
        }
        internal static JsonObject Record(SwitchExperimentDocument document = null)
        {
            return JsonNode.Parse((document ?? Document()).ToJson()).AsObject();
        }
        internal static void Refuse(JsonObject record, string detail)
        {
            string text = record.ToJsonString();
            Reject(() => SwitchExperimentDocument.FromJson(text), detail);
            Check(record.ToJsonString() == text, detail + " leaves caller tree unchanged");
        }
        internal static SwitchPackageModel Body(SwitchPackageModel original, IEnumerable<SwitchPackagePin> pins)
        {
            return new SwitchPackageModel(original.Id, original.Style, original.BodyMaterial,
                original.Length, original.Width, original.Height,
                original.ActuatorLength, original.ActuatorWidth, original.ActuatorHeight,
                original.ActuatorAngleRadians, pins, original.Provenance);
        }
        internal static string Route(ContactSwitchModel model, int contactThrow, int pole = 0)
        {
            return model.Routes.Single(r => r.Throw == contactThrow && r.Pole == pole).Id;
        }
        internal static SwitchPlanAudit Audit(SwitchActuationPlan plan, double horizon = 1)
        {
            return new SwitchPlanAudit(plan, horizon);
        }
        internal static void CheckPartition(SwitchPlanAudit audit, string route)
        {
            var rows = audit.ContactDwells.Where(d => d.RouteId == route).ToArray();
            Check(rows.Length > 0, "route has dwell rows");
            Check(rows[0].StartSeconds == 0, "route partition starts at rest clock");
            Check(rows.Last().EndSeconds == audit.DurationSeconds, "route partition reaches horizon");
            Near(rows.Sum(d => d.DurationSeconds), audit.DurationSeconds, "route partition duration conserved");
            for (int i = 1; i < rows.Length; i++)
            {
                Check(rows[i].StartSeconds == rows[i - 1].EndSeconds, "adjacent dwell boundaries contiguous");
                Check(rows[i].Closed != rows[i - 1].Closed, "adjacent route dwell states alternate");
            }
        }
    }
}
