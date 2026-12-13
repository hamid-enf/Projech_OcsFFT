using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class BreadboardCouplingOptimizationTests
    {
        internal static void Run()
        {
            foreach(int count in new[]{0,1,2,17,130,400})
                foreach(bool reverse in new[]{false,true})
                    foreach(bool reactive in new[]{false,true})
                        CompareLayout(count,reverse,reactive);
            foreach(double pitch in new[]{.0015,.00254,.005}) CompareLayout(130,true,true,pitch);
            var definition=BreadboardDefinition.CreateStandard830();
            foreach(var strip in definition.Strips)
            {
                SelfTestHost.Check(ReferenceEquals(definition.FindStrip(strip.Id),strip),
                    "breadboard definition index: exact original strip object returned");
                SelfTestHost.Check(definition.FindStrip(strip.Id.ToUpperInvariant())==null,
                    "breadboard definition index: ordinal case-sensitive lookup retained");
            }
            SelfTestHost.Check(definition.FindStrip(null)==null&&definition.FindStrip("")==null&&definition.FindStrip("missing")==null&&
                ReferenceEquals(definition.Strips,definition.Strips),
                "breadboard definition index: missing identifiers and immutable wrapper reuse");
        }
        private static void CompareLayout(int count,bool reverse,bool reactive,double pitch=0)
        {
            var provenance=new Provenance(SourceKind.UserDefined,"coupling parity fixture","explicit test parameters, not calibration",0);
            var profile=new BreadboardElectricalProfile(ParameterSpec.Exact("contact","ohm",.05,provenance),
                ParameterSpec.Exact("strip","ohm/pitch",.001,provenance),25,
                ParameterSpec.Exact("L","H/pitch",reactive?1e-8:0,provenance),
                ParameterSpec.Exact("C","F",reactive?2e-12:0,provenance));
            var workspace=BreadboardWorkspace.CreateDefault(profile);
            var definition=pitch==0?BreadboardDefinition.CreateStandard830():
                new BreadboardDefinition("custom.coupling","Custom parity board",63,5,pitch,4,50,.8,.3,.008,3*pitch,.2*pitch,8*pitch,pitch);
            BreadboardInstance main;
            workspace.TryGet(BreadboardWorkspace.MainBoardId,out main); main.SetDefinition(definition);
            var second=new BoardId("coupling.second");
            workspace.Add(new BreadboardInstance(second,"Second",definition,new Placement(.3,0,0,0),profile));
            var actualGraph=new CircuitGraph(); var expectedGraph=new CircuitGraph(); var seats=new BreadboardSeatMap();
            var locations=new List<BreadboardContactLocation>();
            foreach(var strip in definition.Strips)
                for(int position=0;position<strip.Count;position++)
                    locations.Add(new BreadboardContactLocation(new NetId(strip.Id),position,strip.Kind));
            // Interleave local rows/columns, not already sorted X or strip order.
            for(int n=0;n<count;n++)
            {
                int i=reverse?count-1-n:n;
                int hole=(i*137)%locations.Count;
                // 137 is coprime to the standard 830-hole count.
                var location=locations[hole];
                if(i%3==0) location=new BreadboardContactLocation(second,location.StripId,location.Position,location.Kind);
                var owner=new ComponentInstanceId("fixture"+i);
                foreach(var graph in new[]{actualGraph,expectedGraph})
                {
                    graph.AddComponent(owner,new ComponentDefinitionId("test.pin"),"P"+i);
                    graph.SetPins(owner,new[]{new PinDefinition("1",PinElectricalType.Passive,1)});
                    graph.Connect(PinId.Of(owner,"1"),graph.AddNet(new NetId("n"+i),false).Id);
                }
                seats.Seat(PinId.Of(owner,"1"),location);
            }
            BreadboardPhysicalNetworkReport a,b;
            var actual=BreadboardPhysicalNetworkBuilder.Build(actualGraph,seats,workspace,out a);
            var expected=LegacyBreadboardPhysicalNetworkBuilder.Build(expectedGraph,seats,workspace,out b);
            Compare(actual,expected,a,b,actualGraph,expectedGraph);
            // Rebuild with fewer seats to include private-node pruning and old
            // series-L nodes, not merely a clean first compilation.
            var reduced=new BreadboardSeatMap();
            for(int i=0;i<seats.Seats.Count;i+=3) reduced.Seat(seats.Seats[i].Pin,seats.Seats[i].Location);
            actual=BreadboardPhysicalNetworkBuilder.Build(actualGraph,reduced,workspace,out a);
            expected=LegacyBreadboardPhysicalNetworkBuilder.Build(expectedGraph,reduced,workspace,out b);
            Compare(actual,expected,a,b,actualGraph,expectedGraph);
        }
        private static void Compare(List<LabElement> actual,List<LabElement> expected,BreadboardPhysicalNetworkReport a,
            BreadboardPhysicalNetworkReport b,CircuitGraph ag,CircuitGraph bg)
        {
            bool same=actual.Count==expected.Count&&a.SeatedPins==b.SeatedPins&&a.ContactElements==b.ContactElements&&
                a.CopperSegments==b.CopperSegments&&a.InductiveSegments==b.InductiveSegments&&a.CouplingCapacitors==b.CouplingCapacitors&&
                a.JumperCount==b.JumperCount&&a.RejectedSeats==b.RejectedSeats&&a.UsesEstimatedParameters==b.UsesEstimatedParameters&&ag.Nets.Count==bg.Nets.Count;
            for(int i=0;same&&i<actual.Count;i++)
            {
                var x=actual[i]; var y=expected[i];
                same&=x.Owner==y.Owner&&x.Kind==y.Kind&&x.NetA==y.NetA&&x.NetB==y.NetB&&x.Primary.Name==y.Primary.Name&&
                    x.Primary.Unit==y.Primary.Unit&&x.Primary.Min==y.Primary.Min&&x.Primary.Typ==y.Primary.Typ&&x.Primary.Max==y.Primary.Max&&
                    ReferenceEquals(x.Primary.Provenance,y.Primary.Provenance);
            }
            for(int i=0;same&&i<ag.Nets.Count;i++) same&=ag.Nets[i].Id==bg.Nets[i].Id&&ag.Nets[i].Name==bg.Nets[i].Name&&ag.Nets[i].IsGround==bg.Nets[i].IsGround;
            SelfTestHost.Check(same,"breadboard coupling neighborhood: original ordered elements, owner serials, coefficients, report and graph pruning retained");
        }
    }
}
