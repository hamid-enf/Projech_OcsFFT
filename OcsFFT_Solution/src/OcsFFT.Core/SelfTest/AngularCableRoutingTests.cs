using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class AngularCableRoutingTests
    {
        public static void Run()
        {
            foreach(var mode in new[]{WireRoutingMode.Pcb45,WireRoutingMode.Orthogonal})
                foreach(bool blocked in new[]{false,true})
                {
                    var obstacles=new List<BenchCableObstacle>();
                    if(blocked) obstacles.Add(new BenchCableObstacle {Left=-.04,Right=.04,Bottom=-.06,Top=.06,Height=.08,Block=true});
                    var start=new BenchCablePoint(-.203,-.031,.006); var end=new BenchCablePoint(.217,.049,.008);
                    var result=new BenchCableRouter(obstacles).Route(start,end,.0007,mode);
                    bool aligned=true,clear=true;
                    for(int i=1;i<result.Points.Count;i++)
                    {
                        var a=result.Points[i-1]; var b=result.Points[i]; double x=Math.Abs(a.X-b.X),y=Math.Abs(a.Y-b.Y);
                        aligned&=x<1e-9||y<1e-9||(mode==WireRoutingMode.Pcb45&&Math.Abs(x-y)<1e-9);
                        if(blocked) clear&=!obstacles[0].Contains(b.X,b.Y,.002);
                    }
                    SelfTestHost.Check(!result.ElevatedFallback&&aligned&&clear,
                        "angular routing: "+mode+" uses only allowed XY directions and avoids "+(blocked?"blocking body":"artificial curves"));
                    var first=result.Points[0]; var last=result.Points[result.Points.Count-1];
                    SelfTestHost.Check(first.X==start.X&&first.Y==start.Y&&first.Z==start.Z&&last.X==end.X&&last.Y==end.Y&&last.Z==end.Z,
                        "angular routing: off-grid endpoint XYZ stays exact for "+mode);
                }
            var project=new LabProject {AutomaticCableMode=WireRoutingMode.Orthogonal};
            var template=PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            var aId=new ComponentInstanceId("a"); var bId=new ComponentInstanceId("b");
            project.Graph.AddComponent(aId,template.Definition,"R1"); project.Graph.SetPins(aId,template.Pins);
            project.Graph.AddComponent(bId,template.Definition,"R2"); project.Graph.SetPins(bId,template.Pins);
            var signal=new NetId("signal"); var ground=new NetId("gnd"); project.Graph.AddNet(signal,false); project.Graph.AddNet(ground,true);
            foreach(var id in new[]{aId,bId}) { project.Graph.Connect(PinId.Of(id,"1"),signal); project.Graph.Connect(PinId.Of(id,"2"),ground); }
            var anchor=new WireRoutePoint(.011,.019,.006);
            var route=new WireRoute(new WireRouteId("pcb"),PinId.Of(aId,"1"),PinId.Of(bId,"1"),new[]{anchor},WireRoutingMode.Pcb45,0xFFCC4444,.0004);
            project.WireRoutes.Set(route);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            bool preserved=false;
            if(loaded.Ok) foreach(var restored in loaded.Project.WireRoutes.Routes)
                preserved|=restored.Mode==WireRoutingMode.Pcb45&&restored.ControlPoints.Count==1&&restored.ControlPoints[0].Equals(anchor);
            SelfTestHost.Check(loaded.Ok&&preserved&&loaded.Project.AutomaticCableMode==WireRoutingMode.Orthogonal&&loaded.Project.ToJson()==json,
                "angular routing: saved per-wire style/anchors and automatic cable mode round-trip",loaded.Detail);
            SelfTestHost.Check(project.Graph.NetOf(PinId.Of(aId,"1"))==signal&&project.Graph.NetOf(PinId.Of(bId,"1"))==signal,
                "angular routing: geometry selection never changes endpoint connectivity");
        }
    }
}
