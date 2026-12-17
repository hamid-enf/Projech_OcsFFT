using System;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core
{
    internal static class BreadboardReactiveTests
    {
        public static void Run()
        {
            EmptyBoardDoesNotInventCircuit();
            DerivedPhysicalNodesUseCompilationClone();
            BreadboardCouplingOptimizationTests.Run();
            var provenance=new Provenance(SourceKind.UserDefined,"test","explicit test values",0);
            var profile=new BreadboardElectricalProfile(ParameterSpec.Exact("R","ohm",.05,provenance),
                ParameterSpec.Exact("R","ohm/pitch",.001,provenance),0,
                ParameterSpec.Exact("L","H/pitch",1e-8,provenance),ParameterSpec.Exact("C","F",2e-12,provenance));
            var graph=new CircuitGraph(); var seats=new BreadboardSeatMap();
            for(int i=0;i<3;i++)
            {
                var id=new ComponentInstanceId("test"+i);
                graph.AddComponent(id,new ComponentDefinitionId("test.pin"),"P"+i);
                graph.SetPins(id,new[]{new PinDefinition("1",PinElectricalType.Passive,1)});
                graph.Connect(PinId.Of(id,"1"),graph.AddNet(new NetId("n"+i),false).Id);
                seats.Seat(PinId.Of(id,"1"),new BreadboardContactLocation(new NetId(i==2?"bb.tl.04":"bb.tl.03"),i==1?4:0,BreadboardContactKind.TerminalStrip));
            }
            BreadboardPhysicalNetworkReport report;
            var elements=BreadboardPhysicalNetworkBuilder.Build(graph,seats,profile,out report);
            SelfTestHost.Check(report.InductiveSegments==4&&report.CouplingCapacitors==1&&report.CopperSegments==4,
                "breadboard reactive: four real series L segments and one adjacent occupied-pair C");
            int nodes=graph.NetCount;
            var repeated=BreadboardPhysicalNetworkBuilder.Build(graph,seats,profile,out report);
            SelfTestHost.Check(nodes==graph.NetCount&&elements.Count==repeated.Count,"breadboard reactive: rebuild does not leak private series nodes");
            BreadboardPhysicalNetworkBuilder.Build(graph,seats,BreadboardElectricalProfile.CreateGenericEstimate(),out report);
            SelfTestHost.Check(report.InductiveSegments==0&&report.CouplingCapacitors==0&&graph.NetCount==nodes-4,
                "breadboard reactive: disabled coefficients prune series nodes and preserve legacy resistive model");
            var project=new LabProject(); project.Breadboards.MainBoardProfile=profile;
            var restored=LabProject.FromJson(project.ToJson());
            SelfTestHost.Check(restored.Ok&&restored.Project.Breadboards.MainBoardProfile.CopperInductancePerPitch.Typ==1e-8
                &&restored.Project.Breadboards.MainBoardProfile.AdjacentContactCapacitance.Typ==2e-12,"breadboard reactive: coefficient persistence",restored.Detail);
        }
        private static void DerivedPhysicalNodesUseCompilationClone()
        {
            var profile=new BreadboardElectricalProfile(
                ParameterSpec.Exact("Rcontact","ohm",.05,new Provenance(SourceKind.UserDefined,"clone isolation fixture")),
                ParameterSpec.Exact("Rstrip","ohm/pitch",.001,new Provenance(SourceKind.UserDefined,"clone isolation fixture")));
            var workspace=BreadboardWorkspace.CreateDefault(profile);
            var seats=new BreadboardSeatMap();
            var documentGraph=new CircuitGraph();
            for(int i=0;i<2;i++)
            {
                var owner=new ComponentInstanceId("document"+i);
                documentGraph.AddComponent(owner,new ComponentDefinitionId("test.pin"),"P"+i);
                documentGraph.SetPins(owner,new[]{new PinDefinition("1",PinElectricalType.Passive,1)});
                var net=documentGraph.AddNet(new NetId("authored"+i),false);
                documentGraph.Connect(PinId.Of(owner,"1"),net.Id);
                seats.Seat(PinId.Of(owner,"1"),new BreadboardContactLocation(
                    BreadboardWorkspace.MainBoardId,new NetId("bb.tl.03"),i==0?0:4,BreadboardContactKind.TerminalStrip));
            }
            string originalNetlist=documentGraph.ToNetlistText();
            int originalNetCount=documentGraph.NetCount;
            var compilationGraph=documentGraph.Clone();
            BreadboardPhysicalNetworkReport report;
            var elements=BreadboardPhysicalNetworkBuilder.Build(compilationGraph,seats,workspace,out report);
            SelfTestHost.Check(documentGraph.NetCount==originalNetCount
                &&documentGraph.ToNetlistText()==originalNetlist
                &&compilationGraph.NetCount>originalNetCount
                &&report.SeatedPins==2&&report.CopperSegments==4&&elements.Count>0,
                "physical solver compilation adds its private copper nodes only to a cloned graph, never the serialized document graph");
        }
        private static void EmptyBoardDoesNotInventCircuit()
        {
            var graph=new CircuitGraph();
            var workspace=new BreadboardWorkspace();
            var seats=new BreadboardSeatMap();
            BreadboardPhysicalNetworkReport report;
            var elements=BreadboardPhysicalNetworkBuilder.Build(graph,seats,workspace,out report,
                new DcPowerSupply(),new SignalGenerator(),new BenchOscilloscope());
            var compiled=Enf.OcsFFT.Core.Lab.Solver.PassiveNetwork.Compile(graph,elements,new ValueMap(),25);
            SelfTestHost.Check(workspace.Count==1&&workspace.Jumpers.Count==0&&seats.Count==0&&graph.Components.Count==0&&graph.NetCount==0&&
                elements.Count==0&&compiled.Elements.Count==0&&compiled.Graph.NetCount==0&&report.ContactElements==0&&report.CouplingCapacitors==0,
                "empty startup board: disconnected instruments and physical compilation do not invent parts, nets, contacts or coupling");
        }
    }
}
