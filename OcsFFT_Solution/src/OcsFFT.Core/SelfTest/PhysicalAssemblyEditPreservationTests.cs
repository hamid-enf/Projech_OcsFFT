using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.FunctionalEditFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalAssemblyEditPreservationTests
    {
        public static void Run()
        {
            InfrastructureMove();
            InfrastructureRewire();
            InfrastructureSplit();
            InfrastructureMerge();
            InfrastructureSession();
            AnalogMove();
            PrimitiveMove();
            UnchangedComponents();
            RemovalKeepsInfrastructure();
            AddKeepsInfrastructure();
            IdentityValidation();
            SplitValidation();
            MergeValidation();
            PoseValidation();
        }
        private static void InfrastructureMove()
        {
            var initial=Infrastructure();
            var before=Part(initial,"infrastructure");
            string model=AssemblyInfrastructureJson.Write(before.Infrastructure);
            var pose=new AssemblyPose(.16,.01,.02,45);
            var changed=PhysicalAssemblyEdits.Move(initial,before.Id,pose);
            var after=Part(changed,before.Id);
            Retained(before,after,"infrastructure move");
            Check(ReferenceEquals(after.Pose,pose),"infrastructure move retains explicit requested pose");
            Check(before.Terminals.SequenceEqual(after.Terminals),"infrastructure move never rewires interface pins");
            Check(AssemblyInfrastructureJson.Write(after.Infrastructure)==model,"infrastructure move preserves nested branch law record");
            Check(before.Infrastructure.Branches.Count==2,"fixture contains both contact and field storage");
            Check(after.Infrastructure.Branches.Any(b=>b.Kind==InfrastructureBranchKind.Capacitance),"move never drops internal capacitive state");
            Check(after.Infrastructure.Nodes.Any(n=>n.Pin==null),"move preserves hidden internal conductor node");
            string json=Bytes(changed);
            Check(Bytes(PhysicalAssemblyJson.Read(json))==json,"moved infrastructure survives complete graph roundtrip");
        }
        private static void InfrastructureRewire()
        {
            var initial=Infrastructure();
            var before=Part(initial,"infrastructure");
            var changed=PhysicalAssemblyEdits.Rewire(initial,before.Id,"P","output");
            var after=Part(changed,before.Id);
            Retained(before,after,"infrastructure rewire");
            Check(before.Node("P")=="input","old infrastructure pin mapping remains immutable");
            Check(after.Node("P")=="output","new interface mapping follows explicit requested graph node");
            Check(after.Node("N")==before.Node("N"),"rewiring one interface pin preserves other mapping");
            Check(ReferenceEquals(after.Pose,before.Pose),"interface rewire preserves exact physical pose");
            Check(after.Infrastructure.Nodes.Single(n=>n.Pin=="P").Id=="p","external rewiring never renames internal interface node");
            Check(after.Infrastructure.Branches.Single(b=>b.Id=="contact").Positive=="p","external rewire leaves internal branch incidence unchanged");
            Check(changed.Nodes.Count==initial.Nodes.Count,"shared source node remains declared when still in use");
        }
        private static void InfrastructureSplit()
        {
            var initial=Infrastructure();
            var before=Part(initial,"infrastructure");
            var changed=PhysicalAssemblyEdits.SplitTerminal(initial,before.Id,"P","isolated",.25);
            var after=Part(changed,before.Id);
            Retained(before,after,"infrastructure terminal split");
            Check(after.Node("P")=="isolated","split assigns new external interface node");
            Check(after.Node("N")=="0","split preserves explicit reference interface");
            Near(changed.Nodes.Single(n=>n.Id=="isolated").InitialVolts,.25,0,"split stores explicit independent initial voltage");
            Check(!initial.Nodes.Any(n=>n.Id=="isolated"),"split never mutates original node inventory");
            Check(changed.Nodes.Count==initial.Nodes.Count+1,"shared old interface node remains in source graph");
            Check(ReferenceEquals(after.Pose,before.Pose),"electrical split cannot move physical package");
            string json=Bytes(changed);
            Check(Bytes(PhysicalAssemblyJson.Read(json))==json,"split infrastructure mapping persists exactly");
        }
        private static void InfrastructureMerge()
        {
            var initial=Infrastructure();
            var before=Part(initial,"infrastructure");
            var changed=PhysicalAssemblyEdits.MergeNodes(initial,"output","input",.125);
            var after=Part(changed,before.Id);
            Retained(before,after,"infrastructure node merge");
            Check(after.Node("P")=="output","merge maps infrastructure interface to retained explicit node");
            Check(!changed.Nodes.Any(n=>n.Id=="input"),"merged source node removed from declared inventory");
            Near(changed.Nodes.Single(n=>n.Id=="output").InitialVolts,.125,0,"merge uses owner-selected retained initial voltage");
            Check(initial.Nodes.Any(n=>n.Id=="input"),"merge preserves old graph's original node");
            Check(Part(changed,"source").Node("P")=="output","merge updates every affected source terminal");
            Check(Part(changed,"resistor").Node("P")=="output","merge updates affected passive terminal");
            Check(Part(changed,"resistor").Node("N")=="output","explicit resistor short is retained, not silently repaired");
            Check(ReferenceEquals(after.Pose,before.Pose),"global electrical merge does not move infrastructure");
        }
        private static void InfrastructureSession()
        {
            var initial=Infrastructure();
            var session=new FunctionalGraphSession(initial);
            session.Move("infrastructure",.17,0,0,90);
            var moved=session.Current;
            session.Rewire("infrastructure","P","output");
            var wired=session.Current;
            session.Split("infrastructure","N","return-island",0);
            var split=session.Current;
            Check(ReferenceEquals(Part(split,"infrastructure").Infrastructure,Part(initial,"infrastructure").Infrastructure),
                "functional edit sequence preserves one exact infrastructure model");
            session.Undo();
            Check(ReferenceEquals(session.Current,wired),"split undo restores exact wired infrastructure graph");
            session.Undo();
            Check(ReferenceEquals(session.Current,moved),"rewire undo restores exact moved infrastructure graph");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"move undo restores compiled infrastructure graph");
            session.Redo();
            session.Redo();
            session.Redo();
            Check(ReferenceEquals(session.Current,split),"full redo restores infrastructure sequence endpoint");
        }
        private static void AnalogMove()
        {
            var initial=AssemblyAnalogRecipes.Amplifier();
            var before=initial.Components.First(p=>p.Analog!=null);
            var pose=new AssemblyPose(.02,.03,.01,30);
            var changed=PhysicalAssemblyEdits.Move(initial,before.Id,pose);
            var after=Part(changed,before.Id);
            Retained(before,after,"analog body move");
            Check(ReferenceEquals(before.Analog.Package,after.Analog.Package),"analog move preserves independent package construction");
            Check(ReferenceEquals(before.Analog.Amplifier,after.Analog.Amplifier),"analog move preserves amplifier electrical model");
            Check(before.Terminals.SequenceEqual(after.Terminals),"analog move preserves named electrical terminal mappings");
            Check(ReferenceEquals(after.Pose,pose),"analog body uses explicit selected pose");
        }
        private static void PrimitiveMove()
        {
            var initial=Passive();
            var before=Part(initial,"capacitor");
            var changed=PhysicalAssemblyEdits.Move(initial,before.Id,new AssemblyPose(.03,.01,0,180));
            var after=Part(changed,before.Id);
            Retained(before,after,"capacitor body move");
            Check(before.Terminals.SequenceEqual(after.Terminals),"capacitor movement cannot reverse signed terminal convention");
            Near(after.Pose.Degrees,180,0,"capacitor pose rotates without polarity inference");
            Check(initial.Nodes.SequenceEqual(changed.Nodes),"body movement reuses exact retained initial nodes");
            Near(changed.Duration,initial.Duration,0,"body movement preserves experiment duration");
            Near(changed.Step,initial.Step,0,"body movement preserves common step");
        }
        private static void UnchangedComponents()
        {
            var initial=Infrastructure();
            var moved=PhysicalAssemblyEdits.Move(initial,"infrastructure",new AssemblyPose(.18,0,0,0));
            foreach(var part in initial.Components.Where(p=>p.Id!="infrastructure"))
                Check(ReferenceEquals(part,Part(moved,part.Id)),"move preserves unrelated component identity "+part.Id);
            var rewired=PhysicalAssemblyEdits.Rewire(initial,"infrastructure","P","output");
            foreach(var part in initial.Components.Where(p=>p.Id!="infrastructure"))
                Check(ReferenceEquals(part,Part(rewired,part.Id)),"rewire preserves unrelated component identity "+part.Id);
            var split=PhysicalAssemblyEdits.SplitTerminal(initial,"infrastructure","P","split-input",0);
            foreach(var part in initial.Components.Where(p=>p.Id!="infrastructure"))
                Check(ReferenceEquals(part,Part(split,part.Id)),"split preserves unrelated component identity "+part.Id);
        }
        private static void RemovalKeepsInfrastructure()
        {
            var initial=Infrastructure();
            var removed=PhysicalAssemblyEdits.Remove(initial,"load");
            Check(!removed.Components.Any(p=>p.Id=="load"),"explicit removal removes only selected load");
            Check(ReferenceEquals(Part(initial,"infrastructure"),Part(removed,"infrastructure")),"removing another load retains exact infrastructure component");
            var withoutInfrastructure=PhysicalAssemblyEdits.Remove(initial,"infrastructure");
            Check(!withoutInfrastructure.Components.Any(p=>p.Infrastructure!=null),"explicit infrastructure removal is not silently undone");
            Check(initial.Components.Any(p=>p.Infrastructure!=null),"removal never mutates old graph");
            Check(initial.Nodes.Count==withoutInfrastructure.Nodes.Count,"shared infrastructure interface nodes remain if other parts use them");
        }
        private static void AddKeepsInfrastructure()
        {
            var initial=Infrastructure();
            var extra=Part(Passive(),"load");
            var renamed=new AssemblyComponent("extra-load",extra.Primitive,extra.Value,extra.SeriesOhms,
                extra.Length,extra.Width,extra.Height,extra.Instrumented,extra.Coupled,extra.Drive,extra.Environment,
                extra.Pose,extra.Terminals,extra.BodyMaterial,extra.LeadMaterial,extra.BodyEvidence);
            var added=PhysicalAssemblyEdits.Add(initial,renamed,Array.Empty<AssemblyNode>());
            Check(ReferenceEquals(Part(added,"infrastructure"),Part(initial,"infrastructure")),"adding an independent load preserves infrastructure identity");
            Check(ReferenceEquals(Part(added,"extra-load"),renamed),"added component is exactly the caller's validated construction");
            Check(added.Components.Count==initial.Components.Count+1,"add changes only explicit component inventory");
            Check(initial.Components.All(p=>added.Components.Contains(p)),"all pre-existing components retained on add");
        }
        private static void IdentityValidation()
        {
            var session=new FunctionalGraphSession(Infrastructure());
            Refuse(session,()=>session.Move("Infrastructure",.1,0,0,0),"case-mismatched infrastructure identity");
            Refuse(session,()=>session.Rewire("infrastructure","missing","input"),"unknown interface pin");
            Refuse(session,()=>session.Rewire("infrastructure","P","missing"),"unknown explicit target node");
            Refuse(session,()=>session.Rewire("infrastructure","p","input"),"case-mismatched interface pin");
            Refuse(session,()=>session.Rewire("missing","P","input"),"unknown component in interface rewire");
        }
        private static void SplitValidation()
        {
            var session=new FunctionalGraphSession(Infrastructure());
            Refuse(session,()=>session.Split("infrastructure","P","output",0),"split cannot reuse an existing node identity");
            Refuse(session,()=>session.Split("infrastructure","P","bad node",0),"split cannot create whitespace node identity");
            Refuse(session,()=>session.Split("infrastructure","missing","split",0),"split requires exact existing terminal");
            Refuse(session,()=>session.Split("infrastructure","P","split",double.NaN),"split cannot hide nonfinite initial voltage");
            Refuse(session,()=>session.Split("infrastructure","P","split",1001),"split initial voltage must remain in retained support");
        }
        private static void MergeValidation()
        {
            var graph=Infrastructure();
            string before=Bytes(graph);
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyEdits.MergeNodes(graph,"input","0",0),"merge cannot remove reference node");
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyEdits.MergeNodes(graph,"input","input",0),"merge requires distinct nodes");
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyEdits.MergeNodes(graph,"missing","output",0),"merge requires existing retained node");
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyEdits.MergeNodes(graph,"input","missing",0),"merge requires existing removed node");
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyEdits.MergeNodes(graph,"0","output",1),"merge cannot assign nonzero reference voltage");
            Check(Bytes(graph)==before,"refused merges preserve exact original graph record");
        }
        private static void PoseValidation()
        {
            var session=new FunctionalGraphSession(Infrastructure());
            Refuse(session,()=>session.Move("infrastructure",double.NaN,0,0,0),"NaN placement");
            Refuse(session,()=>session.Move("infrastructure",0,double.PositiveInfinity,0,0),"infinite placement");
            Refuse(session,()=>session.Move("infrastructure",0,0,0,361),"rotation beyond explicit pose domain");
            Refuse(session,()=>session.Move("infrastructure",.5,0,0,0),"body envelope outside retained view domain");
            Refuse(session,()=>session.Move("infrastructure",0,0,-.5,0),"negative body envelope outside retained view domain");
        }
    }
}
