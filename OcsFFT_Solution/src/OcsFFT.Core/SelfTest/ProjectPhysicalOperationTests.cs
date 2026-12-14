using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class ProjectPhysicalOperationTests
    {
        public static void Run()
        {
            MechanicalPosition();
            IndependentGeometry();
            HarnessRoundtrip();
            MergeAndSplit();
            GroupMovement();
            ScheduleRecords();
            RepresentationComparison();
            BalanceReceipts();
            IncrementalSession();
            ExposureWindows();
        }
        private static LabProject Pot() => ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
        private static ComponentInstanceId Manual(LabProject project) => project.PhysicalParts.Ids.Single(id=>project.PhysicalParts.Require(id).Construction().Analog?.Potentiometer!=null);
        private static void MechanicalPosition()
        {
            var before=Pot();
            var id=Manual(before);
            var after=ProjectPhysicalOperation.SetConstant(before,id,"position",.75);
            SelfTestHost.Check(after.PhysicalParts.Require(id).Construction().Analog.Potentiometer.Position==.75,"main physical actuator retains actual manual wiper position");
            SelfTestHost.Check(before.PhysicalParts.Require(id).Construction().Analog.Potentiometer.Position!=.75,"main actuator edit never mutates source construction");
            foreach(var pin in before.PhysicalParts.Require(id).Pins)
                SelfTestHost.Check(before.Graph.NetOf(PinId.Of(id,pin))==after.Graph.NetOf(PinId.Of(id,pin)),"mechanical position preserves every actual terminal connection");
            Reject(()=>ProjectPhysicalOperation.SetConstant(before,id,"drive",1));
            Reject(()=>ProjectPhysicalOperation.SetConstant(before,id,"position",1.01));
        }
        private static void IndependentGeometry()
        {
            var before=Pot();
            var id=before.PhysicalParts.Ids.First(p=>before.PhysicalParts.Require(p).Construction().Primitive.HasValue);
            var law=before.PhysicalParts.Require(id).Construction();
            var after=ProjectPhysicalGeometryEdits.PrimitiveBody(before,id,.02,.006,.004,"Explicit test body","Explicit test leads","Unrun authored geometry contract");
            var edited=after.PhysicalParts.Require(id).Construction();
            SelfTestHost.Check(edited.Length==.02&&edited.Value.Typ==law.Value.Typ&&edited.SeriesOhms==law.SeriesOhms,"physical body changes never infer a new electrical coefficient");
            SelfTestHost.Check(ProjectPhysicalGeometryEdits.Terminals(after,id).Count==2,"actual physical endpoint ledger follows edited primitive body");
            Reject(()=>ProjectPhysicalGeometryEdits.PrimitiveBody(before,Manual(before),.02,.006,.004,"body","lead","unrun contract"));
        }
        private static void HarnessRoundtrip()
        {
            var before=Pot();
            var text=ProjectPhysicalHarness.Export(before);
            var plan=ProjectPhysicalHarness.Parse(before,text);
            var after=ProjectPhysicalHarness.Apply(before,plan);
            SelfTestHost.Check(ProjectPhysicalHarness.Export(after)==text,"explicit main harness export/parser preserves exact actual terminal topology");
            var component=before.Graph.Components.First();
            var pin=PinId.Of(component.Id,component.Pins[0].Name);
            string snapshot=before.ToJson();
            Reject(()=>ProjectPhysicalHarness.Apply(before,new[] {new ProjectPhysicalConnection(pin,new NetId("nonexistent"))}));
            SelfTestHost.Check(before.ToJson()==snapshot,"failed batch harness cannot leak partial destination nodes or routes");
            Reject(()=>ProjectPhysicalHarness.Parse(before,pin+" = unknown\n"+pin+" = unknown",true));
        }
        private static void MergeAndSplit()
        {
            var before=Pot();
            var available=before.Graph.Nets.Where(n=>!n.IsGround&&n.Pins.Count>0).Take(2).ToArray();
            SelfTestHost.Check(available.Length==2,"authored split/merge contract requires two explicit main nets");
            var merged=ProjectPhysicalHarness.Merge(before,available[0].Id,available[1].Id,true);
            SelfTestHost.Check(merged.Graph.Net(available[1].Id)==null,"explicit merge removes absorbed main net after moving its terminals");
            var move=available[1].Pins.ToArray();
            var split=ProjectPhysicalHarness.Split(merged,available[0].Id,new NetId("explicit.split"),move);
            foreach(var pin in move) SelfTestHost.Check(split.Graph.NetOf(pin)==new NetId("explicit.split"),"explicit split moves precisely the requested actual terminals");
            SelfTestHost.Check(!split.Graph.Net(new NetId("explicit.split")).IsGround,"net split never creates a hidden datum");
        }
        private static void GroupMovement()
        {
            var before=Pot();
            var id=Manual(before);
            var terminals=ProjectPhysicalGeometryEdits.Terminals(before,id);
            var after=ProjectPhysicalHarness.TransformGroup(before,new[] {id},.01,.02,0,0,0,0);
            var moved=ProjectPhysicalGeometryEdits.Terminals(after,id);
            for(int i=0;i<terminals.Count;i++)
            {
                Close(moved[i].World.X-terminals[i].World.X,.01,1e-12,"world endpoint follows actual rigid body translation");
                Close(moved[i].World.Y-terminals[i].World.Y,.02,1e-12,"world endpoint follows actual rigid body translation");
                SelfTestHost.Check(moved[i].Net==terminals[i].Net,"rigid movement cannot change electrical topology");
            }
        }
        private static void ScheduleRecords()
        {
            var drive=ProjectPhysicalSchedule.Timeline("initial,0\n0.0001,1\n0.0002,0","Unrun user schedule contract");
            SelfTestHost.Check(drive.At(0)==0&&drive.At(.0001)==1&&drive.At(.0002)==0,"explicit boundary timeline retains exact right-continuous edge values");
            var reopened=ProjectPhysicalSchedule.Timeline(ProjectPhysicalSchedule.Export(drive),"Unrun roundtrip contract");
            SelfTestHost.Check(reopened.Timeline.Edges.Count==2,"boundary export/import preserves edge inventory without fabricating a fixture");
            Reject(()=>ProjectPhysicalSchedule.Timeline("0,1\n.1,0","unrun contract"));
            Reject(()=>ProjectPhysicalSchedule.Timeline("initial,0\n.1,1\n.1,0","unrun contract"));
            Reject(()=>ProjectPhysicalDigitalProgram.ParseFrames(".001,FF,0"));
            SelfTestHost.Check(ProjectPhysicalSchedule.SwitchCommands("# explicit rest state").Count==0,"an empty retained manual-switch plan preserves the rest state");
        }
        private static void RepresentationComparison()
        {
            var coarse=new ProjectPhysicalTrace("ramp","V",PhysicalTraceRepresentation.EndpointLinear,new[] {(0.0,0.0),(1.0,1.0)});
            var fine=new ProjectPhysicalTrace("ramp","V",PhysicalTraceRepresentation.EndpointLinear,new[] {(0.0,0.0),(.25,.25),(.75,.75),(1.0,1.0)});
            var difference=new ProjectPhysicalTraceDifference("same ramp",coarse,fine);
            Close(difference.MaximumAbsolute,0,1e-14,"union-clock linear comparison does not invent nearest-sample errors");
            var a=new ProjectPhysicalTrace("hold","A",PhysicalTraceRepresentation.AcceptedIntervalHold,new[] {(0.0,1.0),(1.0,1.0)});
            var b=new ProjectPhysicalTrace("hold","A",PhysicalTraceRepresentation.AcceptedIntervalHold,new[] {(0.0,2.0),(.5,2.0),(1.0,0.0)});
            var held=new ProjectPhysicalTraceDifference("held difference",a,b);
            Close(held.RmsDifference,1,1e-14,"interval-held comparison integrates separate accepted clock partitions");
            Close(held.SignedIntegralDifference,0,1e-14,"signed held discrepancy cancels with correct actual interval duration");
        }
        private static void BalanceReceipts()
        {
            var project=Pot();
            var run=ProjectPhysicalRun.Solve(project);
            var balance=ProjectPhysicalConservation.Analyze(run);
            SelfTestHost.Check(balance.Intervals.Count==run.Samples.Count-1,"all-terminal conservation includes every accepted interval and no initial fake current");
            SelfTestHost.Check(balance.Nodes.Count==run.Compilation.NodeOwners.Count,"conservation covers actual main nodes including explicit datum");
            SelfTestHost.Check(balance.Components.Count==run.Compilation.ComponentOwners.Count,"conservation never drops an active physical family");
            var refined=ProjectPhysicalRun.Solve(project,maximumStep:run.Run.MaximumStep*.5);
            var comparison=new ProjectPhysicalComparison(run,refined);
            SelfTestHost.Check(comparison.Differences.Count>=run.Compilation.TerminalOwners.Count,"refinement compares actual main pin inventories");
        }
        private static void IncrementalSession()
        {
            var project=Pot();
            var session=new ProjectPhysicalSession(project);
            SelfTestHost.Check(session.State==PhysicalAssemblySessionState.Ready&&session.AcceptedSteps==0,"physical session begins with explicit initial state, never a fabricated accepted current");
            session.Step();
            var first=session.Snapshot();
            SelfTestHost.Check(session.State==PhysicalAssemblySessionState.Paused&&session.AcceptedSteps==1&&!first.IsComplete,"physical single-step commits one interval then pauses without completing the record");
            double time=session.Time;
            session.Pause();
            SelfTestHost.Check(session.Time==time,"physical pause retains all accepted internal state without advancing time");
            var cancellation=new System.Threading.CancellationTokenSource();
            cancellation.Cancel();
            bool cancelled=false;
            try { session.Step(cancellation.Token); }
            catch(System.OperationCanceledException) { cancelled=true; }
            SelfTestHost.Check(cancelled&&session.Time==time,"cancelled physical trial cannot publish a new endpoint or destroy prior accepted state");
            session.Play();
            while(session.State==PhysicalAssemblySessionState.Running) session.AdvanceUntil(session.EndSeconds,.01);
            var finished=session.Snapshot();
            SelfTestHost.Check(finished.IsComplete&&first.Samples.Count==2,"physical prefix snapshots are immutable when the live session advances");
            var batch=ProjectPhysicalRun.Solve(project);
            SelfTestHost.Check(batch.Samples.Count==finished.Samples.Count,"batch and live physical runs use the same accepted-step engine");
            for(int i=0;i<batch.Samples.Count;i++)
                foreach(var net in batch.Compilation.NodeOwners.Values)
                    Close(batch.Node(i,net),finished.Node(i,net),1e-12,"pause/resume does not reinitialize shared physical states");
        }
        private static void ExposureWindows()
        {
            var ramp=new ProjectPhysicalTrace("ramp","V",PhysicalTraceRepresentation.EndpointLinear,new[] {(0.0,0.0),(2.0,2.0)});
            var above=ProjectPhysicalExposure.Analyze(ramp,1,true);
            Close(above.Duration,1,1e-14,"represented ramp threshold duration uses analytic segment crossing");
            Close(above.Integral,1.5,1e-14,"represented ramp exposure integral retains linear segment shape");
            var clipped=ProjectPhysicalExposure.Window(ramp,.5,1.5);
            var measure=ProjectPhysicalMeasurement.Analyze(clipped);
            Close(measure.Mean,1,1e-14,"represented clipping inserts exact interpolated endpoints");
            var held=new ProjectPhysicalTrace("current","A",PhysicalTraceRepresentation.AcceptedIntervalHold,new[] {(0.0,999.0),(1.0,2.0),(2.0,0.0)});
            var region=ProjectPhysicalExposure.Analyze(held,1,true,.5,1.5);
            Close(region.Duration,.5,1e-14,"held exposure never treats initial sentinel as an operating current or interpolates a physical switching edge");
            Close(region.Integral,1,1e-14,"held exposure integrates accepted interval current over clipped duration");
        }
        private static void Close(double actual,double expected,double tolerance,string message) => SelfTestHost.Check(Math.Abs(actual-expected)<=tolerance,message);
        private static void Reject(Action action)
        {
            bool rejected=false;
            try { action(); }
            catch(ArgumentException) { rejected=true; }
            catch(InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,"invalid actual-main physical operation is refused without substitution");
        }
    }
}
