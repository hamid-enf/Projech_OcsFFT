using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class WireRouteGeometryChange
    {
        public WireRoute Before { get; }
        public WireRoute After { get; }
        public bool Applied { get; private set; }
        public string Reason { get; }
        private readonly BenchCablePoint _start;
        private readonly BenchCablePoint _end;
        public WireRouteGeometryChange(WireRoute before,WireRoute after,BenchCablePoint start,BenchCablePoint end,string reason)
        {
            if(before==null||after==null||string.IsNullOrWhiteSpace(reason)||reason.Length>512)
                throw new ArgumentException("Geometry change needs before/after routes and a bounded reason.");
            if(before.Id!=after.Id||!before.StartPin.Equals(after.StartPin)||!before.EndPin.Equals(after.EndPin)||
                before.RadiusMetres!=after.RadiusMetres||before.ColorArgb!=after.ColorArgb)
                throw new ArgumentException("Geometry change cannot alter route identity, pin topology or insulation appearance.");
            CableGeometry.ValidatePoint(start);
            CableGeometry.ValidatePoint(end);
            Before=before; After=after; _start=start; _end=end; Reason=reason;
        }
        public static bool Same(WireRoute a,WireRoute b)
        {
            if(a==null||b==null||a.Id!=b.Id||!a.StartPin.Equals(b.StartPin)||!a.EndPin.Equals(b.EndPin)||a.Mode!=b.Mode||
                a.ColorArgb!=b.ColorArgb||a.RadiusMetres!=b.RadiusMetres||a.ControlPoints.Count!=b.ControlPoints.Count)
                return false;
            for(int i=0;i<a.ControlPoints.Count;i++)
                if(!a.ControlPoints[i].Equals(b.ControlPoints[i]))
                    return false;
            return true;
        }
        private void Validate(WireRouteMap routes,WireRoute expected,BenchCablePoint start,BenchCablePoint end)
        {
            if(routes==null)
                throw new ArgumentNullException(nameof(routes));
            WireRoute actual;
            if(!routes.TryGet(expected.Id,out actual)||!Same(actual,expected))
                throw new InvalidOperationException("Route was deleted or changed after preparation; stale geometry edit refused.");
            CableGeometry.ValidatePoint(start);
            CableGeometry.ValidatePoint(end);
            if(CableGeometry.Distance(start,_start)>1e-10||CableGeometry.Distance(end,_end)>1e-10)
                throw new InvalidOperationException("Resolved terminal positions changed; reprepare geometry before applying or undoing.");
        }
        public void Apply(WireRouteMap routes,BenchCablePoint start,BenchCablePoint end)
        {
            if(Applied)
                throw new InvalidOperationException("Geometry edit already applied; no duplicate write.");
            Validate(routes,Before,start,end);
            routes.Set(After);
            Applied=true;
        }
        public void Undo(WireRouteMap routes,BenchCablePoint start,BenchCablePoint end)
        {
            if(!Applied)
                throw new InvalidOperationException("Geometry edit is not applied.");
            Validate(routes,After,start,end);
            routes.Set(Before);
            Applied=false;
        }
    }
    public sealed class AuthoredWireBendPlan
    {
        public WireRoute Source { get; private set; }
        public CableBendPlan Bends { get; private set; }
        public WireRouteGeometryChange Change { get; private set; }
        public CablePathProfile BeforeProfile { get; private set; }
        public CablePathProfile AfterProfile { get; private set; }
        public AuthoredWireSelfCheck SelfCheck { get; private set; }
        public BenchCablePoint Start { get; private set; }
        public BenchCablePoint End { get; private set; }
        public static AuthoredWireBendPlan Create(WireRoute source,BenchCablePoint start,BenchCablePoint end,double radius,double tolerance,
            CancellationToken cancellation=default(CancellationToken))
        {
            if(source==null)
                throw new ArgumentNullException(nameof(source));
            if(source.Mode!=WireRoutingMode.Polyline)
                throw new ArgumentException("Persisted circular bends require an explicit authored Polyline. Convert routing mode deliberately first; no implicit smooth/automatic path baking.");
            CableGeometry.ValidatePoint(start);
            CableGeometry.ValidatePoint(end);
            var input=new List<BenchCablePoint> {start};
            foreach(var p in source.ControlPoints)
                input.Add(new BenchCablePoint(p.X,p.Y,p.Z));
            input.Add(end);
            for(int i=1;i<input.Count;i++)
                if(CableGeometry.Distance(input[i-1],input[i])<1e-10)
                    throw new ArgumentException("Duplicate/zero-length authored leg must be repaired before persisting bends.");
            if(source.ControlPoints.Count==0)
                throw new ArgumentException("Straight route has no authored corner to round.");
            if(radius<=source.RadiusMetres)
                throw new ArgumentException("Target centreline bend radius must exceed insulation radius; inner target tube radius cannot be nonpositive.");
            var bends=CableCircularBends.Create(input,radius,tolerance,WireRoute.MaximumControlPoints+2,cancellation);
            if(!bends.AllCornersRounded||bends.Bends.Count==0)
                throw new ArgumentException("Not every authored corner can be rounded at the requested radius; no partial route is committed. "+bends.ToText());
            if(bends.Points.Count>WireRoute.MaximumControlPoints+2)
                throw new ArgumentException("Rounded geometry exceeds persisted control-point budget; no decimation or tolerance relaxation applied.");
            var controls=new List<WireRoutePoint>();
            for(int i=1;i<bends.Points.Count-1;i++)
            {
                var point=bends.Points[i];
                controls.Add(new WireRoutePoint(point.X,point.Y,point.Z));
            }
            if(CableGeometry.Distance(start,bends.Points[0])>1e-12||CableGeometry.Distance(end,bends.Points[bends.Points.Count-1])>1e-12)
                throw new ArgumentException("Rounded geometry changed terminal positions.");
            var selfCheck=AuthoredWireSelfCheck.Analyze(source,input,bends.Points);
            selfCheck.RequirePassed();
            var after=source.WithControlPoints(controls).WithMode(WireRoutingMode.Polyline);
            return new AuthoredWireBendPlan
            {
                Source=source,Bends=bends,Start=start,End=end,SelfCheck=selfCheck,
                BeforeProfile=CablePathProfile.Analyze(source.Id.Value,input,radius),
                AfterProfile=CablePathProfile.Analyze(source.Id.Value,bends.Points,0),
                Change=new WireRouteGeometryChange(source,after,start,end,"Replace authored polyline corners with sampled circular-bend chords")
            };
        }
        public string ToText()
        {
            var text=new StringBuilder("AUTHORED ROUTE BEND EDIT — PREPARED, NOT APPLIED\n");
            text.Append("Route ").Append(Source.Id).Append("; pins ").Append(Source.StartPin).Append(" -> ").Append(Source.EndPin).AppendLine();
            text.Append("Controls before/after ").Append(Source.ControlPoints.Count).Append('/').Append(Change.After.ControlPoints.Count)
                .Append(" of ").Append(WireRoute.MaximumControlPoints).AppendLine();
            text.Append("Length before ").Append(CablePathProfile.F(BeforeProfile.LengthMetres)).Append(" m; stored chord length after ")
                .Append(CablePathProfile.F(AfterProfile.LengthMetres)).Append(" m; circular target length ").Append(CablePathProfile.F(Bends.AnalyticLength)).AppendLine(" m");
            text.Append("Requested target radius ").Append(CablePathProfile.F(Bends.RequestedRadius)).Append(" m; chord sagitta tolerance ")
                .Append(CablePathProfile.F(Bends.ChordTolerance)).AppendLine(" m");
            foreach(var arc in Bends.Bends)
                text.Append("corner ").Append(arc.Vertex).Append(": sweep ").Append(CablePathProfile.F(arc.SweepRadians))
                    .Append(" rad; chords ").Append(arc.Chords).Append("; maximum sagitta ").Append(CablePathProfile.F(arc.MaximumSagitta)).AppendLine(" m");
            text.AppendLine("Apply writes sampled interior points into the existing route map. Existing project save/load retains them. Endpoints remain resolved pins; no graph/net/conductor/electrical R/L changes.");
            text.AppendLine("Stored geometry is a POLYLINE, not a persisted analytic arc. Target bend radius is construction metadata in this report only, not a continuous-curvature certificate.");
            text.AppendLine(SelfCheck.ToText());
            text.AppendLine("No body/peer clearance certification is performed by this edit. Re-run rendered clearance diagnostics after applying. A tighter/shorter path can still collide.");
            text.AppendLine("Session undo/redo is allowed only while this exact route and terminal positions remain unchanged; it never overwrites an intervening edit.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var text=new StringBuilder("# Prepared authored route edit; not mechanical clearance certification\n");
            text.Append("# route=").Append(CablePathProfile.Csv(Source.Id.Value)).AppendLine();
            text.Append("# start_pin=").Append(CablePathProfile.Csv(Source.StartPin.ToString())).Append(",end_pin=").Append(CablePathProfile.Csv(Source.EndPin.ToString())).AppendLine();
            text.Append("# requested_radius_m=").Append(CablePathProfile.F(Bends.RequestedRadius)).Append(",chord_tolerance_m=").Append(CablePathProfile.F(Bends.ChordTolerance)).AppendLine();
            text.Append("# candidate_self_check_complete=").Append(SelfCheck.Complete).Append(",witnesses=").Append(SelfCheck.Findings.Count)
                .Append(",comparisons=").Append(SelfCheck.Comparisons).AppendLine();
            text.AppendLine("state,control_index,x_m,y_m,z_m");
            foreach(var route in new[]{Source,Change.After})
                for(int i=0;i<route.ControlPoints.Count;i++)
                {
                    var p=route.ControlPoints[i];
                    text.Append(ReferenceEquals(route,Source)?"before":"after").Append(',').Append(i).Append(',')
                        .Append(CablePathProfile.F(p.X)).Append(',').Append(CablePathProfile.F(p.Y)).Append(',').Append(CablePathProfile.F(p.Z)).AppendLine();
                }
            return text.ToString();
        }
    }
}
