using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchGeometryRegressionTests
    {
        private static PlacementMap Map(IDictionary<ComponentInstanceId,Placement> positions)
        { var map=new PlacementMap(); foreach(var p in positions) map.Set(p.Key,p.Value); return map; }
        public static void Run()
        {
            foreach(var template in PartLibrary.All)
            {
                var graph=new CircuitGraph(); var owner=new ComponentInstanceId("device");
                graph.AddComponent(owner,template.Definition,"DUT"); graph.SetPins(owner,template.Pins);
                var workspace=new BreadboardWorkspace(); var id=new BoardId("rotated-test");
                var board=new BreadboardInstance(id,"rotated test board",BreadboardDefinition.CreateStandard830(),new Placement(.3,-.15,.012,.7),null);
                workspace.Add(board); var seats=new BreadboardSeatMap(); var positions=new Dictionary<ComponentInstanceId,Placement>();
                BreadboardInsertionPlan plan;
                bool found=BreadboardInsertion.FindFreePlacement(graph,positions,workspace,seats,owner,id,out plan);
                SelfTestHost.Check(found&&plan!=null&&plan.Board==id&&!plan.ShuntsComponent,
                    "geometry: complete insertion search finds valid rotated-board plan for "+template.Definition);
                SelfTestHost.Check(graph.Nets.Count==0&&positions.Count==0&&seats.Count==0,
                    "geometry: placement search does not mutate graph, placements or contacts for "+template.Definition);
                // Assert a missing precondition instead of silently skipping.
                if(plan==null) throw new InvalidOperationException("No insertion plan for "+template.Definition);
                var inserted=BreadboardInsertion.Insert(graph,positions,workspace,seats,owner,plan.Placement,false,out plan);
                SelfTestHost.Check(inserted.Ok,"geometry: discovered plan commits both leads for "+template.Definition,inserted.ToString());
                bool valid=true; foreach(var problem in seats.Validate(graph,Map(positions),workspace)) valid&=problem.Severity!="error";
                SelfTestHost.Check(valid&&positions.ContainsKey(owner),"geometry: seated lead coordinates agree with physical network after placement of "+template.Definition);
                var second=new ComponentInstanceId("second"); graph.AddComponent(second,template.Definition,"DUT2"); graph.SetPins(second,template.Pins);
                BreadboardInsertionPlan next;
                bool secondFound=BreadboardInsertion.FindFreePlacement(graph,positions,workspace,seats,second,id,out next);
                SelfTestHost.Check(secondFound&&next!=null&&!next.First.Equals(plan.First)&&!next.First.Equals(plan.Second)
                    &&!next.Second.Equals(plan.First)&&!next.Second.Equals(plan.Second),
                    "geometry: occupied first candidate is skipped, not reported as a failed insertion for "+template.Definition);
            }
            VerticalHeightIsNotPlanarWidth(); MarkingsFollowActualValues();
        }
        private static void VerticalHeightIsNotPlanarWidth()
        {
            var workspace=new BreadboardWorkspace(); BreadboardInstance board;
            bool exists=workspace.TryGet(BreadboardWorkspace.MainBoardId,out board);
            SelfTestHost.Check(exists,"geometry: default board exists for clearance regression");
            if(!exists) throw new InvalidOperationException("Default board missing.");
            var graph=new CircuitGraph(); var positions=new Dictionary<ComponentInstanceId,Placement>();
            var shortBody=new PartFootprint("short",FootprintStyle.RadialCan,.005,.005,.002,.00254,.0005);
            var tallBody=new PartFootprint("tall",FootprintStyle.RadialCan,.005,.005,.5,.00254,.0005);
            var pose=new Placement(0,0,.26,.37);
            bool low=BreadboardInsertion.PlacementOccupied(board,pose,shortBody,graph,positions,default(ComponentInstanceId));
            bool high=BreadboardInsertion.PlacementOccupied(board,pose,tallBody,graph,positions,default(ComponentInstanceId));
            SelfTestHost.Check(!low&&low==high,"geometry: tall capacitor height never expands its board-plane footprint");
        }
        private static void MarkingsFollowActualValues()
        {
            int[] thousand=ResistorColourCode.Encode(1000,5);
            SelfTestHost.Check(thousand.Length==5&&thousand[0]==1&&thousand[1]==0&&thousand[2]==0&&thousand[3]==1&&thousand[4]==10,
                "graphics: 1k 5% marking is brown-black-black-brown-gold, not hardcoded unrelated bands");
            int[] fraction=ResistorColourCode.Encode(.1,1);
            SelfTestHost.Check(fraction.Length==4&&fraction[0]==1&&fraction[1]==0&&fraction[2]==11&&fraction[3]==1,
                "graphics: fractional-ohm markings use the silver multiplier correctly");
            SelfTestHost.Check(ResistorColourCode.Encode(0,0).Length==1&&ResistorColourCode.Encode(0,0)[0]==0,
                "graphics: zero-ohm link has a single black band");
            SelfTestHost.Check(ResistorColourCode.Encode(Math.PI,5).Length==0&&ResistorColourCode.Encode(1000,0).Length==0,
                "graphics: unrepresentable user values/tolerances are unmarked rather than falsely encoded");
        }
    }
}
