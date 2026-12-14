using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchWorkbenchTests
    {
        public static void Run()
        {
            foreach(var style in Enum.GetValues<SwitchPackageStyle>())
            {
                var assembly=SwitchEducationalFactory.Create(style);
                var plan=new SwitchActuationPlan(assembly.Electrical,assembly.Bounce,SwitchEducationalFactory.ExampleCommands(assembly.Electrical));
                var settings=Settings(.0002);
                var document=new SwitchExperimentDocument(assembly,plan,settings);
                var restored=SwitchExperimentDocument.FromJson(document.ToJson());
                SelfTestHost.Check(restored.Plan.Edges.Count==plan.Edges.Count,"switch strict round trip retains event inventory: "+style);
                SelfTestHost.Check(restored.Assembly.Physical.Pins.Count==assembly.Electrical.TerminalIds.Count,"switch package binds every explicit terminal: "+style);
                var geometry=new SwitchGeometrySnapshot(assembly.Physical,plan,.03);
                SelfTestHost.Check(geometry.Actuators.Count>0&&geometry.Contacts.Count==assembly.Electrical.Routes.Count,"separate switch actuator/contact snapshots: "+style);
                var audit=new SwitchPlanAudit(plan,settings.DurationSeconds);
                SelfTestHost.Check(audit.RouteDuty.All(d=>Math.Abs(d.ClosedSeconds+d.OpenSeconds-settings.DurationSeconds)<1e-12),"switch dwell partition covers horizon: "+style);
                var physical=new SwitchPhysicalInspection(assembly);
                SelfTestHost.Check(physical.Terminals.All(t=>t.ExposedLengthMetres>0),"switch physical geometry retained: "+style);
            }
            var push=SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton);
            var pushPlan=new SwitchActuationPlan(push.Electrical,push.Bounce,SwitchEducationalFactory.ExampleCommands(push.Electrical));
            var first=pushPlan.Edges.First();
            SelfTestHost.Check(pushPlan.ClosedAt(first.RouteId,first.Seconds)!=first.ClosedAfter,"exact switch event sample is left-sided");
            SelfTestHost.Check(pushPlan.ClosedAt(first.RouteId,first.Seconds,true)==first.ClosedAfter,"explicit right contact limit available for interval inspection");
            var coarse=new SwitchCircuitCompilation(pushPlan,Settings(.0002)).Run();
            var fine=new SwitchCircuitCompilation(pushPlan,Settings(.0001)).Run();
            SelfTestHost.Check(coarse.EndpointContacts.Count==push.Electrical.Routes.Count,"connected switch endpoint branches independently checked");
            SelfTestHost.Check(coarse.Accepted.PendingScheduledChanges==0,"all switch contact events accepted");
            var comparison=new SwitchRefinementComparison(coarse,fine);
            SelfTestHost.Check(comparison.Differences.Count==push.Electrical.Routes.Count,"same retained plan explicit step comparison");
            Reject(()=>new SwitchBouncePattern(new[] {.2,.1}),"nonordered bounce refused");
            Reject(()=>new SwitchBouncePattern(new[] {0.0}),"zero-time bounce refused");
            Reject(()=>new SwitchActuationPlan(push.Electrical,push.Bounce,new[] {
                new SwitchActuationCommand("press",.02,SwitchCommandKind.Press),new SwitchActuationCommand("release",.0201,SwitchCommandKind.Release)
            }),"unsupported interrupted motion refused");
            string json=new SwitchExperimentDocument(push,pushPlan,Settings(.0002)).ToJson();
            Reject(()=>SwitchExperimentDocument.FromJson(json.Replace("\"schemaVersion\": 1","\"schemaVersion\": 1, \"schemaVersion\": 1")),"duplicate switch JSON fields refused");
        }
        private static SwitchExperimentSettings Settings(double step)
        {
            return new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor,5,1,100,1e-5,1e4,25,step,.25,IntegrationMethod.BackwardEuler);
        }
        private static void Reject(Action action,string message)
        {
            bool rejected=false;
            try { action(); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,message);
        }
    }
}
