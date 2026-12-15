using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalSettingsGraphBoundaryTests
    {
        public static void Run()
        {
            EmptyValidation();
            PresentValidation();
            MissingValidation();
            NullValidation();
            GroundZero();
            GroundNonzero();
            GroundNegative();
            MixedGround();
            EmptyPrune();
            PresentPrune();
            MissingPrune();
            MixedPrune();
            NullEmptyPrune();
            NullPopulatedPrune();
            PruneKeepsTiming();
            PruneKeepsPolicy();
            PruneIsolation();
            WithInitialExisting();
            WithInitialNew();
            WithInitialZero();
            WithInitialBounds();
            WithInitialBudget();
            WithTiming();
            InvalidTiming();
            GraphUnchanged();
            GraphGrowth();
            GroundValidationIsSeparate();
        }
        private static void EmptyValidation()
        {
            var settings=Settings();
            var graph=Graph();
            settings.Validate(graph);
            Check(settings.InitialVolts.Count==0,"empty settings validate empty graph");
            Check(graph.NetCount==0,"validation cannot synthesize missing reference net");
            Check(settings.Step==.00001,"validation does not change timing");
        }
        private static void PresentValidation()
        {
            var settings=Settings(new[] {Initial("node",2)});
            var graph=Graph("node");
            settings.Validate(graph);
            Check(settings.Initial(new NetId("node"))==2,"valid graph-backed initial retained");
            Check(graph.NetCount==1,"validation cannot duplicate graph net");
            Check(!graph.Net(new NetId("node")).IsGround,"validation cannot invent ground designation");
        }
        private static void MissingValidation()
        {
            var settings=Settings(new[] {Initial("missing",2)});
            var graph=Graph("other");
            Reject(()=>settings.Validate(graph),"initial on missing graph net refused");
            Check(settings.InitialVolts.ContainsKey("missing"),"validation cannot silently prune missing state");
            Check(graph.NetCount==1,"invalid initial cannot create graph net");
            Check(graph.Net(new NetId("missing"))==null,"missing net remains absent after refusal");
        }
        private static void NullValidation()
        {
            Reject(()=>Settings().Validate(null),"null graph refused for empty settings");
            Reject(()=>Settings(new[] {Initial("node",1)}).Validate(null),"null graph refused for populated settings");
            Check(Settings().InitialVolts.Count==0,"null validation creates no global state");
        }
        private static CircuitGraph GroundGraph()
        {
            var graph=Graph();
            graph.AddNet(new NetId("ground"),true);
            return graph;
        }
        private static void GroundZero()
        {
            var settings=Settings(new[] {Initial("ground",0)});
            var graph=GroundGraph();
            settings.Validate(graph);
            Check(graph.Net(new NetId("ground")).IsGround,"zero reference initial retains graph reference");
            Check(settings.InitialVolts.ContainsKey("ground"),"explicit zero reference state retained");
            Check(settings.Initial(new NetId("ground"))==0,"reference initial stays zero");
        }
        private static void GroundNonzero()
        {
            var settings=Settings(new[] {Initial("ground",1)});
            var graph=GroundGraph();
            Reject(()=>settings.Validate(graph),"positive initial on reference refused");
            Check(settings.Initial(new NetId("ground"))==1,"refusal cannot silently clamp source metadata");
            Check(graph.Net(new NetId("ground")).IsGround,"refusal cannot remove graph reference designation");
        }
        private static void GroundNegative()
        {
            var settings=Settings(new[] {Initial("ground",-1)});
            Reject(()=>settings.Validate(GroundGraph()),"negative initial on reference refused");
            Check(settings.Initial(new NetId("ground"))== -1,"refusal cannot silently rewrite signed initial");
        }
        private static void MixedGround()
        {
            var settings=Settings(new[] {Initial("ground",0),Initial("signal",3)});
            var graph=GroundGraph();
            graph.AddNet(new NetId("signal"),false);
            settings.Validate(graph);
            Check(settings.Initial(new NetId("signal"))==3,"reference validation does not zero nonreference net");
            Check(settings.Initial(new NetId("ground"))==0,"mixed reference initial stays zero");
            Check(settings.InitialVolts.Count==2,"mixed validation retains both explicit records");
        }
        private static void EmptyPrune()
        {
            var source=Settings();
            var next=source.Prune(Graph());
            Check(next.InitialVolts.Count==0,"pruning empty settings returns empty inventory");
            Check(!ReferenceEquals(source,next),"prune returns independent settings value");
            Check(source.InitialVolts.Count==0,"empty prune cannot mutate source");
        }
        private static void PresentPrune()
        {
            var source=Settings(new[] {Initial("node",2)});
            var next=source.Prune(Graph("node"));
            Check(next.InitialVolts.Count==1,"prune retains graph-backed initial");
            Check(next.Initial(new NetId("node"))==2,"prune retains actual potential");
            Check(source.InitialVolts.Count==1,"prune does not remove source initial");
        }
        private static void MissingPrune()
        {
            var source=Settings(new[] {Initial("missing",2)});
            var next=source.Prune(Graph());
            Check(next.InitialVolts.Count==0,"prune removes orphan initial only from result");
            Check(source.InitialVolts.Count==1,"prune retains original inventory for undo");
            Check(source.Initial(new NetId("missing"))==2,"prune cannot erase original signed value");
        }
        private static void MixedPrune()
        {
            var source=Settings(new[] {Initial("keep",2),Initial("drop",3)});
            var next=source.Prune(Graph("keep"));
            Check(next.InitialVolts.Count==1,"mixed prune keeps only graph-backed record");
            Check(next.InitialVolts.ContainsKey("keep"),"mixed prune retains matching identity");
            Check(!next.InitialVolts.ContainsKey("drop"),"mixed prune drops orphan identity");
            Check(source.InitialVolts.Count==2,"mixed prune leaves source inventory intact");
        }
        private static void NullEmptyPrune()
        {
            var source=Settings();
            Reject(()=>source.Prune(null),"empty prune must validate null graph eagerly");
            Check(source.InitialVolts.Count==0,"null empty prune refusal has no side effect");
        }
        private static void NullPopulatedPrune()
        {
            var source=Settings(new[] {Initial("node",1)});
            Reject(()=>source.Prune(null),"populated prune has controlled null graph refusal");
            Check(source.Initial(new NetId("node"))==1,"null populated prune cannot remove source initial");
        }
        private static void PruneKeepsTiming()
        {
            var source=new ProjectPhysicalSettings(.00002,.002,new[] {Initial("node",2)});
            var next=source.Prune(Graph());
            Check(next.Step==.00002,"prune retains explicit integration step");
            Check(next.Duration==.002,"prune retains explicit duration");
            Check(next.InitialVolts.Count==0,"prune still removes orphan state");
        }
        private static void PruneKeepsPolicy()
        {
            var source=Settings(new[] {Initial("node",2)},true);
            var next=source.Prune(Graph());
            Check(next.UseNominalInfrastructure,"prune retains explicit infrastructure policy");
            Check(source.UseNominalInfrastructure,"prune cannot clear source policy");
            Check(next.InitialVolts.Count==0,"policy retention does not retain orphan initials");
        }
        private static void PruneIsolation()
        {
            var source=Settings(new[] {Initial("node",2)});
            var next=source.Prune(Graph("node"));
            var edited=next.WithInitial(new NetId("node"),3);
            Check(source.Initial(new NetId("node"))==2,"editing pruned result cannot mutate original");
            Check(next.Initial(new NetId("node"))==2,"editing pruned result remains functional");
            Check(edited.Initial(new NetId("node"))==3,"new initial adopted only in returned value");
        }
        private static void WithInitialExisting()
        {
            var source=Settings(new[] {Initial("node",2)});
            var next=source.WithInitial(new NetId("node"),3);
            Check(next.InitialVolts.Count==1,"existing initial update does not duplicate identity");
            Check(next.Initial(new NetId("node"))==3,"existing initial update adopts value");
            Check(source.Initial(new NetId("node"))==2,"existing initial update leaves source intact");
        }
        private static void WithInitialNew()
        {
            var source=Settings(new[] {Initial("a",2)});
            var next=source.WithInitial(new NetId("b"),3);
            Check(next.InitialVolts.Count==2,"new initial appended within budget");
            Check(next.Initial(new NetId("a"))==2,"new initial keeps previous value");
            Check(next.Initial(new NetId("b"))==3,"new initial retains explicit identity");
            Check(!source.InitialVolts.ContainsKey("b"),"functional update cannot append to source");
        }
        private static void WithInitialZero()
        {
            var source=Settings(new[] {Initial("node",2)});
            var next=source.WithInitial(new NetId("node"),0);
            Check(next.InitialVolts.ContainsKey("node"),"zero update remains explicit record");
            Check(next.Initial(new NetId("node"))==0,"zero update retained");
            Check(source.Initial(new NetId("node"))==2,"zero update cannot mutate old potential");
        }
        private static void WithInitialBounds()
        {
            var source=Settings();
            Reject(()=>source.WithInitial(new NetId("node"),double.NaN),"NaN initial update refused");
            Reject(()=>source.WithInitial(new NetId("node"),1001),"overrange initial update refused");
            Reject(()=>source.WithInitial(new NetId("node"),-1001),"underrange initial update refused");
            Check(source.InitialVolts.Count==0,"invalid update cannot append record");
        }
        private static void WithInitialBudget()
        {
            var source=Settings(Enumerable.Range(0,64).Select(i=>Initial("net."+i,i)));
            var next=source.WithInitial(new NetId("net.0"),3);
            Check(next.InitialVolts.Count==64,"replacement at maximum nodal budget accepted");
            Check(next.Initial(new NetId("net.0"))==3,"replacement at maximum budget adopts value");
            Reject(()=>source.WithInitial(new NetId("extra"),1),"new identity at maximum budget refused");
            Check(source.Initial(new NetId("net.0"))==0,"failed extra update leaves source first state");
        }
        private static void WithTiming()
        {
            var source=Settings(new[] {Initial("node",2)},true);
            var next=source.WithTiming(.00002,.002);
            Check(next.Step==.00002,"timing update adopts explicit step");
            Check(next.Duration==.002,"timing update adopts explicit duration");
            Check(next.Initial(new NetId("node"))==2,"timing update retains initial states");
            Check(next.UseNominalInfrastructure,"timing update retains policy");
            Check(source.Step==.00001,"timing update cannot mutate source");
        }
        private static void InvalidTiming()
        {
            var source=Settings(new[] {Initial("node",2)});
            Reject(()=>source.WithTiming(0,.001),"zero integration step refused");
            Reject(()=>source.WithTiming(double.NaN,.001),"nonfinite integration step refused");
            Reject(()=>source.WithTiming(.00001,-1),"negative duration refused");
            Check(source.Initial(new NetId("node"))==2,"bad timing cannot erase retained initial");
        }
        private static void GraphUnchanged()
        {
            var graph=Graph("a","b");
            var source=Settings(new[] {Initial("a",2),Initial("missing",3)});
            source.Prune(graph);
            Check(graph.NetCount==2,"prune cannot edit graph inventory");
            Check(graph.Net(new NetId("missing"))==null,"prune cannot synthesize orphan net");
            Check(!graph.Net(new NetId("a")).IsGround,"prune cannot change reference designation");
        }
        private static void GraphGrowth()
        {
            var source=Settings(new[] {Initial("node",2)});
            var graph=Graph();
            var first=source.Prune(graph);
            graph.AddNet(new NetId("node"),false);
            var second=source.Prune(graph);
            Check(first.InitialVolts.Count==0,"earlier pruned snapshot stays independent of later graph growth");
            Check(second.InitialVolts.Count==1,"later prune reflects current graph authority");
            Check(source.InitialVolts.Count==1,"graph evolution cannot mutate source settings");
        }
        private static void GroundValidationIsSeparate()
        {
            var source=Settings(new[] {Initial("ground",1)});
            var graph=GroundGraph();
            var pruned=source.Prune(graph);
            Check(pruned.InitialVolts.Count==1,"prune retains existing net even if reference state needs review");
            Reject(()=>pruned.Validate(graph),"validation still refuses nonzero reference state");
            Check(pruned.Initial(new NetId("ground"))==1,"validation cannot silently clamp reference potential");
        }
    }
}
