using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class CheckedAuthoredWirePlan
    {
        public AuthoredWireBendPlan Plan { get; private set; }
        public CableCandidateCheck Clearance { get; private set; }
        public bool Applicable=>Clearance.Passed&&!Plan.Change.Applied;
        public static CheckedAuthoredWirePlan Create(WireRoute source,BenchCablePoint start,BenchCablePoint end,double radius,double tolerance,
            CableCandidateWorkspace snapshot,double margin=.001,int budget=250000,CancellationToken cancellation=default(CancellationToken))
        {
            if(snapshot==null)
                throw new ArgumentNullException(nameof(snapshot));
            var plan=AuthoredWireBendPlan.Create(source,start,end,radius,tolerance,cancellation);
            var clearance=snapshot.Check(source.Id.Value,plan.BeforeProfile.Points,plan.Bends.Points,source.RadiusMetres,margin,budget,cancellation);
            return new CheckedAuthoredWirePlan {Plan=plan,Clearance=clearance};
        }
        public void Apply(WireRouteGeometryHistory history,WireRouteMap routes,BenchCablePoint start,BenchCablePoint end)
        {
            if(history==null)
                throw new ArgumentNullException(nameof(history));
            Clearance.RequirePassed();
            if(!Applicable)
                throw new InvalidOperationException("Checked authored geometry plan is no longer applicable.");
            history.Commit(Plan.Change,routes,start,end);
        }
        public string ToText()
        {
            return Plan.ToText()+"\n"+Clearance.ToText()+"\nBody/peer gate is mandatory. Candidate snapshot must still match current scene version before UI commits. No clearance override is supplied.";
        }
        public string ToCsv()=>Plan.ToCsv()+"\n"+Clearance.ToCsv();
        public static IReadOnlyList<BenchCablePoint> StoredPath(WireRoute route,BenchCablePoint start,BenchCablePoint end)
        {
            if(route==null||route.Mode!=WireRoutingMode.Polyline)
                throw new ArgumentException("Checked geometry history targets explicit polylines only.");
            CableGeometry.ValidatePoint(start);
            CableGeometry.ValidatePoint(end);
            var result=new List<BenchCablePoint> {start};
            foreach(var point in route.ControlPoints)
                result.Add(new BenchCablePoint(point.X,point.Y,point.Z));
            result.Add(end);
            return CableGeometry.Snapshot(result,66).AsReadOnly();
        }
        public static CableCandidateCheck CheckHistory(WireRoute current,WireRoute target,BenchCablePoint start,BenchCablePoint end,
            CableCandidateWorkspace snapshot,double margin=.001,int budget=250000,CancellationToken cancellation=default(CancellationToken))
        {
            if(current==null||target==null||snapshot==null||current.Id!=target.Id||!current.StartPin.Equals(target.StartPin)||!current.EndPin.Equals(target.EndPin))
                throw new ArgumentException("Geometry history clearance needs matching source/target route identities and endpoints.");
            var before=StoredPath(current,start,end);
            var after=StoredPath(target,start,end);
            return snapshot.Check(current.Id.Value,before,after,target.RadiusMetres,margin,budget,cancellation);
        }
    }
}
