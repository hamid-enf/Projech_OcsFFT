using System;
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
            var project=new LabProject {InstrumentLayout=layout}; string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.InstrumentLayout.ToJson()==layout.ToJson()&&loaded.Project.ToJson()==json,
                "instrument layout: schema12 round trip preserves all three presentation positions",loaded.Detail);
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
