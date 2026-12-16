using System;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class BenchInstrumentLayoutTests
    {
        public static void Run()
        {
            var layout=new BenchInstrumentLayout();
            SelfTestHost.Check(layout.Y("$generator")==layout.Y("$scope")&&layout.X("$generator")<layout.X("$scope"),
                "instrument layout: generator and scope start side by side, not one behind the other");
            SelfTestHost.Check(layout.TryPlace("$generator",-.5,.3),"instrument layout: free desk position accepts a body move");
            var snapshot=layout.Clone();
            SelfTestHost.Check(!layout.TryPlace("$generator",.125,.132)&&!layout.TryPlace("$scope",double.NaN,0)
                &&!layout.TryPlace("$supply",.99,0)&&layout.ToJson()==snapshot.ToJson(),
                "instrument layout: overlap/nonfinite/outside-desk moves are refused atomically");
            snapshot.TryPlace("$scope",-.2,-.2);
            SelfTestHost.Check(snapshot.ToJson()!=layout.ToJson(),"instrument layout: cancellation snapshot is independent");
            SelfTestHost.Check(layout.TryRotate("$generator",90)&&layout.Angle("$generator")==90,"instrument layout: quarter-turn rotation is supported");
            var edge=new BenchInstrumentLayout(); bool placed=edge.TryPlace("$scope",.85,.57); string before=edge.ToJson();
            SelfTestHost.Check(placed&&!edge.TryRotate("$scope",90)&&edge.ToJson()==before,"instrument layout: rotated footprint outside desk is refused atomically");
            SelfTestHost.Check(!layout.TryRotate("$scope",22.5),"instrument layout: unsupported partial turns are refused");
            foreach(string id in new[]{"$supply","$generator","$scope"})
            {
                var diagonal=new BenchInstrumentLayout();
                SelfTestHost.Check(diagonal.TryPlace(id,0,-.3),"45-degree instrument: isolated test placement "+id);
                for(int step=1;step<=8;step++)
                {
                    SelfTestHost.Check(diagonal.TryRotate(id,45),"45-degree instrument: step "+step+" "+id);
                    double expected=(step%8)*45;
                    SelfTestHost.Check(diagonal.Angle(id)==expected,"45-degree instrument: exact angle "+id);
                    double r=expected*Math.PI/180;
                    double length=id=="$generator"?.118:.109;
                    SelfTestHost.Check(Math.Abs(diagonal.HalfX(id)-(Math.Abs(Math.Cos(r))*length+Math.Abs(Math.Sin(r))*.051))<1e-12
                        &&Math.Abs(diagonal.HalfY(id)-(Math.Abs(Math.Sin(r))*length+Math.Abs(Math.Cos(r))*.051))<1e-12,
                        "45-degree instrument: rotated bounds "+id);
                    using(var saved=JsonDocument.Parse(diagonal.ToJson()))
                        SelfTestHost.Check(BenchInstrumentLayout.Read(saved.RootElement).ToJson()==diagonal.ToJson(),
                            "45-degree instrument: diagonal persistence "+id);
                }
                SelfTestHost.Check(diagonal.TryRotate(id,-45)&&diagonal.Angle(id)==315,
                    "45-degree instrument: inverse turn "+id);
                string unchanged=diagonal.ToJson();
                foreach(double invalid in new[]{double.NaN,double.PositiveInfinity,22.5})
                    SelfTestHost.Check(!diagonal.TryRotate(id,invalid)&&diagonal.ToJson()==unchanged,
                        "45-degree instrument: invalid input atomic "+id);
            }
            using(var oldLayout=JsonDocument.Parse("[[0.125,0.132],[-0.405,0.132],[-0.145,0.132]]"))
            {
                var old=BenchInstrumentLayout.Read(oldLayout.RootElement);
                SelfTestHost.Check(old.Angle("$scope")==0&&old.Angle("$generator")==0&&old.Angle("$supply")==0,
                    "instrument layout: schema12 two-coordinate rows migrate with zero rotation");
            }
            var project=new LabProject {InstrumentLayout=layout}; string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.InstrumentLayout.ToJson()==layout.ToJson()&&loaded.Project.ToJson()==json,
                "instrument layout: schema13 round trip preserves positions and rotation",loaded.Detail);
            string legacy=json.Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 11");
            int start=legacy.IndexOf("  \"instrumentLayout\":",StringComparison.Ordinal);
            int end=start<0?-1:legacy.IndexOf('\n',start);
            SelfTestHost.Check(start>=0&&end>start,"instrument layout: migration fixture contains the layout field");
            if(start>=0&&end>start) legacy=legacy.Remove(start,end-start+1);
            var migrated=LabProject.FromJson(legacy);
            SelfTestHost.Check(migrated.Ok&&migrated.Project.InstrumentLayout.ToJson()==new BenchInstrumentLayout().ToJson(),
                "instrument layout: old projects migrate to the unobstructed layout",migrated.Detail);
        }
    }
}
