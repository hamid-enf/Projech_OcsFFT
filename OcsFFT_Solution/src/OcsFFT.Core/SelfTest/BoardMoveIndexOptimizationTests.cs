using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core
{
    internal static class BoardMoveIndexOptimizationTests
    {
        internal static void Run()
        {
            for(int variant=0;variant<5;variant++)
            {
                var fixture=LabFixtures.RcDivider();
                var positions=new Dictionary<ComponentInstanceId,Placement>
                {
                    {new ComponentInstanceId("v1"),new Placement(-.045,.004,.003,0)},
                    {new ComponentInstanceId("r1"),new Placement(-.015,.004,.003,0)},
                    {new ComponentInstanceId("c1"),new Placement(.018,.00508,.003,0)}
                };
                var workspace=new BreadboardWorkspace(); var seats=new BreadboardSeatMap();
                var routes=new WireRouteMap();
                routes.Add(new WireRoute(new WireRouteId("index.route"),PinId.Of(new ComponentInstanceId("v1"),"pos"),
                    PinId.Of(new ComponentInstanceId("r1"),"1"),new[]{new WireRoutePoint(-.03,.01,.008)},
                    WireRoutingMode.SmoothCurve,0xFFDB4D4Du,.0004));
                if(variant==0)
                {
                    var placements=new PlacementMap(); foreach(var pair in positions) placements.Set(pair.Key,pair.Value);
                    BreadboardAssembly.InferLegacyMounts(fixture.Graph,placements,workspace,seats);
                }
                else
                    foreach(var pair in new List<KeyValuePair<ComponentInstanceId,Placement>>(positions))
                    {
                        BreadboardInsertionPlan plan;
                        var inserted=BreadboardInsertion.Insert(fixture.Graph,positions,workspace,seats,pair.Key,pair.Value,false,out plan);
                        SelfTestHost.Check(inserted.Ok,"indexed board move: comparison starts with real seated fixture");
                    }
                var second=new BoardId("index.second");
                workspace.Add(new BreadboardInstance(second,"Second",BreadboardDefinition.CreateStandard830(),new Placement(.5,0,0,0),null));
                if(variant==2)
                    seats.Seat(PinId.Of(new ComponentInstanceId("r1"),"2"),
                        new BreadboardContactLocation(second,new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
                if(variant==3) positions.Remove(new ComponentInstanceId("r1"));
                var proposed=variant==4?new Placement(.5,0,0,0):new Placement(.18,-.07,0,.63);
                var oldWorkspace=workspace.Clone(); var oldSeats=seats.Clone(); var oldRoutes=routes.Clone();
                var oldPositions=new Dictionary<ComponentInstanceId,Placement>(positions);
                var a=BreadboardAssembly.Move(fixture.Graph,positions,workspace,seats,routes,BreadboardWorkspace.MainBoardId,proposed);
                var b=LegacyBreadboardAssembly.Move(fixture.Graph,oldPositions,oldWorkspace,oldSeats,oldRoutes,BreadboardWorkspace.MainBoardId,proposed);
                bool same=a.Ok==b.Ok&&a.Detail==b.Detail&&a.Remedy==b.Remedy&&positions.Count==oldPositions.Count&&
                    workspace.Boards.Count==oldWorkspace.Boards.Count&&seats.Count==oldSeats.Count&&routes.Routes.Count==oldRoutes.Routes.Count;
                foreach(var pair in positions) same&=oldPositions[pair.Key].Equals(pair.Value);
                foreach(var board in workspace.Boards)
                {
                    BreadboardInstance old; same&=oldWorkspace.TryGet(board.Id,out old)&&board.Placement.Equals(old.Placement);
                }
                for(int i=0;same&&i<routes.Routes.Count;i++)
                {
                    var x=routes.Routes[i]; var y=oldRoutes.Routes[i];
                    same&=x.StartPin.Equals(y.StartPin)&&x.EndPin.Equals(y.EndPin)&&x.ControlPoints.Count==y.ControlPoints.Count;
                    for(int j=0;same&&j<x.ControlPoints.Count;j++)
                        same&=x.ControlPoints[j].X==y.ControlPoints[j].X&&x.ControlPoints[j].Y==y.ControlPoints[j].Y&&x.ControlPoints[j].Z==y.ControlPoints[j].Z;
                }
                SelfTestHost.Check(same,"indexed board ownership: original mount/seat union, cross-board/missing-placement/overlap refusal and exact route transforms retained");
            }
        }
    }
}
