using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchReferenceDomainTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"independent reference regression")); }
        internal static void Run()
        {
            IndependentSources(); LegacyUnknownNet(); ConflictingMarkers(); ReceiverContinuity(); TimelineEpoch();
        }
        private static void IndependentSources()
        {
            var graph=new CircuitGraph();
            var a=new NetId("a"); var b=new NetId("b"); var c=new NetId("c"); var d=new NetId("d");
            graph.AddNet(a,true); graph.AddNet(b,false); graph.AddNet(c,false); graph.AddNet(d,false);
            var elements=new List<LabElement> {
                new LabElement(new ComponentInstanceId("v1"),ElementKind.VoltageSource,b,a,null,source:P("V","V",5)),
                new LabElement(new ComponentInstanceId("r1"),ElementKind.Resistor,b,a,P("R","ohm",100)),
                new LabElement(new ComponentInstanceId("v2"),ElementKind.VoltageSource,d,c,null,source:P("V","V",3)),
                new LabElement(new ComponentInstanceId("r2"),ElementKind.Resistor,d,c,P("R","ohm",200))};
            string description; var prepared=BenchReference.Prepare(graph,null,null,out description);
            var op=DcAnalysis.OperatingPoint(prepared,elements,null);
            SelfTestHost.Check(op.Ok&&op.System.ReferenceDomains.Count==2,"reference domains: independent loaded sources retain two gauges",op.FailureDetail);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltageBetween(b,a)-5)<1e-10&&Math.Abs(op.VoltageBetween(d,c)-3)<1e-10,
                "reference domains: each independent differential voltage remains defined");
            SelfTestHost.Check(op.Ok&&double.IsNaN(op.VoltageBetween(b,d))&&double.IsNaN(op.VoltsAt(d))&&double.IsNaN(op.VoltsAt(new NetId("unknown"))),
                "reference domains: unrelated zeros are not measurable common-mode voltages");
            prepared.AddNet(new NetId("unused.report.net"),false);
            var report=new OperatingPointReferenceReport(op,prepared);
            SelfTestHost.Check(report.DomainCount==2&&report.VoltageBetween(b,a).HasValue
                &&Math.Abs(report.VoltageBetween(b,a).Value-5)<1e-10&&!report.VoltageBetween(b,d).HasValue
                &&!report.VoltageBetween(new NetId("unused.report.net"),a).HasValue,
                "DC reference report: local potentials preserve datum identity and absent nets do not become zero");
            SelfTestHost.Check(report.ExportFiles()["operating-point-local-potentials.csv"].Contains("unused.report.net")
                &&report.Describe().Contains("not bond"),
                "DC reference report: exported node table and human report distinguish numerical gauges from physical bonds");
            elements.Add(new LabElement(new ComponentInstanceId("realbond"),ElementKind.Resistor,a,c,P("R","ohm",.01)));
            var bonded=DcAnalysis.OperatingPoint(prepared,elements,null);
            SelfTestHost.Check(bonded.Ok&&bonded.System.ReferenceDomains.Count==1&&Math.Abs(bonded.VoltageBetween(b,d)-2)<1e-8,
                "reference domains: only an actual stamped bond establishes cross-domain voltage",bonded.FailureDetail);
            SelfTestHost.Check(!graph.IndependentIslandDatums&&graph.Nets.Count==4,"reference domains: preparation does not mutate the document graph");
        }
        private static void LegacyUnknownNet()
        {
            var graph=new CircuitGraph(); var ground=new NetId("legacy.g"); var node=new NetId("legacy.n");
            var unused=new NetId("legacy.unused");
            graph.AddNet(ground,true); graph.AddNet(node,false); graph.AddNet(unused,false);
            var elements=new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("legacy.v"),ElementKind.VoltageSource,node,ground,null,P("V","V",2)),
                new LabElement(new ComponentInstanceId("legacy.r"),ElementKind.Resistor,node,ground,P("R","ohm",1000))
            };
            var op=DcAnalysis.OperatingPoint(graph,elements,null);
            SelfTestHost.Check(op.Ok&&op.System.ReferenceDomains==null&&op.System.ReferenceNet==ground
                &&op.VoltsAt(ground)==0&&Math.Abs(op.VoltageBetween(node,ground)-2)<1e-12,
                "legacy DC readback: the actual declared reference remains zero without independent-domain metadata",op.FailureDetail);
            SelfTestHost.Check(double.IsNaN(op.VoltsAt(unused))&&double.IsNaN(op.VoltsAt(new NetId("not.declared")))
                &&double.IsNaN(op.VoltsAt(default(NetId)))&&double.IsNaN(op.VoltageBetween(node,unused)),
                "legacy DC readback: missing/unused/empty nets never masquerade as a measured zero-volt ground");
            double ignored;
            SelfTestHost.Check(!op.System.TryLocalVoltage(Array.Empty<double>(),node,out ignored)
                &&!op.System.TryLocalVoltage(op.X,unused,out ignored),
                "accepted potential lookup: truncated solutions and unused terminals do not yield zero-voltage observations");
            bool transientRefused=false,diodeRefused=false;
            var missingBranch=new LabElement(new ComponentInstanceId("missing.readback"),ElementKind.Resistor,unused,ground,P("R","ohm",100));
            try { TransientSolver.ElementVoltage(op.System,op.X,missingBranch); } catch(ArgumentException) { transientRefused=true; }
            try { DiodeElement.NetVoltage(op.System,op.X,unused); } catch(ArgumentException) { diodeRefused=true; }
            SelfTestHost.Check(transientRefused&&diodeRefused,
                "accepted branch readback: transient and diode terminal helpers refuse a missing row instead of inventing ground");
        }

        private static void ConflictingMarkers()
        {
            var graph=new CircuitGraph(); var a=new NetId("datum.a"); var b=new NetId("datum.b");
            graph.AddNet(a,true); graph.AddNet(b,false); graph.IndependentIslandDatums=true;
            graph.ExplicitSolverDatums.Add(a); graph.ExplicitSolverDatums.Add(b);
            var elements=new List<LabElement> { new LabElement(new ComponentInstanceId("link"),ElementKind.Resistor,a,b,P("R","ohm",100)) };
            AssemblyFailure failure; string detail;
            var system=MnaAssembler.AssembleDc(elements,graph,out failure,out detail);
            SelfTestHost.Check(system==null&&failure==AssemblyFailure.ConflictingReferences,
                "reference domains: conflicting explicit datums cannot erase a KCL equation",detail);
        }
        private static void ReceiverContinuity()
        {
            var settings=new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0,receiverBandwidthHz:1000);
            var time=new double[401]; var input=new double[401];
            for(int i=0;i<time.Length;i++) { time[i]=i*1e-5; input[i]=Math.Sin(2*Math.PI*173*time[i]); }
            var replay=ScopeReceiver.Process(settings,time,input); var live=new ScopeReceiverState(settings);
            bool identical=true;
            for(int i=0;i<time.Length;i++) { live=live.Accept(time[i],input[i]); identical&=live.OutputVolts==replay[i]; }
            SelfTestHost.Check(identical,"scope receiver: accepted streaming state equals whole-record replay across display eviction boundaries");
            var accepted=live; bool refused=false;
            try { live.Accept(live.TimeSeconds,0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused&&ReferenceEquals(accepted,live)&&live.OutputVolts==replay[400],
                "scope receiver: rejected nonmonotonic time cannot mutate accepted filter history");
        }
        private static void TimelineEpoch()
        {
            var generator=new SignalGenerator(); var channel=generator.Channel(1);
            channel.Configure(GeneratorSettings.Default.WithEnabled(true));
            channel.Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            channel.Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            var timeline=new GeneratorTimeline(generator,2); var settings=channel.Settings;
            double first=timeline.OpenCircuitVolts(1,2.000137);
            timeline.OpenCircuitVolts(1,9);
            SelfTestHost.Check(first==timeline.OpenCircuitVolts(1,2.000137)&&first==settings.SourceVolts(2.000137-2),
                "source timeline: arbitrary evaluation order cannot advance physical phase");
            channel.Configure(settings.WithEnabled(false));
            SelfTestHost.Check(first==timeline.OpenCircuitVolts(1,2.000137),"source timeline: document edits cannot mutate captured source settings");
            bool refused=false; try { timeline.OpenCircuitVolts(1,1); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"source timeline: pre-epoch evaluation is explicit failure, not wrapped negative time");
        }
    }
}
