using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum WirePathFindingKind { DuplicateLeg, OutsideWorkspace, NonAdjacentControlRepeat }
    public sealed class WirePathFinding
    {
        public WirePathFindingKind Kind { get; }
        public int Index { get; }
        public int OtherIndex { get; }
        internal WirePathFinding(WirePathFindingKind kind,int index,int other=-1)
        {
            Kind=kind;
            Index=index;
            OtherIndex=other;
        }
    }
    /// <summary>
    /// Exact authored control-polygon evidence only. Smooth/automatic rendering
    /// can differ; no physical length or conductor parameter is inferred.
    /// Endpoint locations must come from the same captured scene as the route.
    /// </summary>
    public sealed class WirePathInspection
    {
        public WireRouteId Route { get; }
        public WireRoutingMode Mode { get; }
        public IReadOnlyList<WireRoutePoint> Points { get; }
        public IReadOnlyList<WirePathFinding> Findings { get; }
        public double ControlPolygonLength { get; }
        public double EndpointDistance { get; }
        public double ExcessControlPolygonLength=>Math.Max(0,ControlPolygonLength-EndpointDistance);
        public bool IsRenderedPolyline=>Mode==WireRoutingMode.Polyline;
        private WirePathInspection(WireRoute route,WireRoutePoint start,WireRoutePoint end)
        {
            if(route==null) throw new ArgumentNullException(nameof(route));
            Route=route.Id;
            Mode=route.Mode;
            var points=new List<WireRoutePoint> {start};
            points.AddRange(route.ControlPoints);
            points.Add(end);
            Points=points.AsReadOnly();
            var findings=new List<WirePathFinding>();
            double sum=0;
            for(int i=0;i<points.Count;i++)
            {
                var p=points[i];
                if(Math.Abs(p.X)>.5||Math.Abs(p.Y)>.5||Math.Abs(p.Z)>.5)
                    findings.Add(new WirePathFinding(WirePathFindingKind.OutsideWorkspace,i));
                if(i>0)
                {
                    double length=Distance(points[i-1],p);
                    sum+=length;
                    if(!double.IsFinite(sum)) throw new ArgumentException("Authored polygon length is not representable; no finite geometry report was produced.");
                    if(length<=1e-12) findings.Add(new WirePathFinding(WirePathFindingKind.DuplicateLeg,i-1,i));
                }
                for(int j=0;j<i-1;j++)
                    if(Distance(points[j],p)<=1e-12)
                        findings.Add(new WirePathFinding(WirePathFindingKind.NonAdjacentControlRepeat,j,i));
            }
            ControlPolygonLength=sum;
            EndpointDistance=Distance(start,end);
            Findings=findings.AsReadOnly();
        }
        internal static double Distance(WireRoutePoint a,WireRoutePoint b)
        {
            double x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;
            double scale=Math.Max(Math.Abs(x),Math.Max(Math.Abs(y),Math.Abs(z)));
            if(scale==0) return 0;
            if(double.IsInfinity(scale)) return double.PositiveInfinity;
            return scale*Math.Sqrt((x/scale)*(x/scale)+(y/scale)*(y/scale)+(z/scale)*(z/scale));
        }

        public static WirePathInspection Inspect(WireRoute route,WireRoutePoint start,WireRoutePoint end)
            =>new WirePathInspection(route,start,end);
        public string Describe()
        {
            return "Route "+Route+"; authored control polygon "+ControlPolygonLength.ToString("G9",CultureInfo.InvariantCulture)+
                " m, endpoint chord "+EndpointDistance.ToString("G9",CultureInfo.InvariantCulture)+" m; "+Findings.Count+
                " geometry observations. "+(IsRenderedPolyline?"Polyline mode.":"Rendered interpolation may differ from this polygon.")+
                " No conductor length, tension, bend radius or body-clearance certification.";
        }
    }
    public sealed class WireControlPick
    {
        public int Index { get; }
        public double Distance { get; }
        public bool Ambiguous { get; }
        internal WireControlPick(int index,double distance,bool ambiguous)
        {
            Index=index;
            Distance=distance;
            Ambiguous=ambiguous;
        }
    }
    public sealed class WireLegPick
    {
        public int Leg { get; }
        public double Fraction { get; }
        public WireRoutePoint Closest { get; }
        public double Distance { get; }
        public bool Ambiguous { get; }
        public int InsertionIndex=>Leg;
        internal WireLegPick(int leg,double fraction,WireRoutePoint closest,double distance,bool ambiguous)
        {
            Leg=leg;
            Fraction=fraction;
            Closest=closest;
            Distance=distance;
            Ambiguous=ambiguous;
        }
    }
    public static class WirePathPicking
    {
        private static void RequireRadius(double radius)
        {
            if(!double.IsFinite(radius)||radius<0||radius>1)
                throw new ArgumentOutOfRangeException(nameof(radius),"Pick radius must be a finite workspace distance in metres.");
        }
        public static WireControlPick Control(WireRoute route,WireRoutePoint point,double radius)
        {
            if(route==null) throw new ArgumentNullException(nameof(route));
            RequireRadius(radius);
            int index=-1;
            double best=double.PositiveInfinity;
            bool ambiguous=false;
            for(int i=0;i<route.ControlPoints.Count;i++)
            {
                double distance=WirePathInspection.Distance(point,route.ControlPoints[i]);
                if(distance>radius) continue;
                if(distance<best-1e-12)
                {
                    best=distance;
                    index=i;
                    ambiguous=false;
                }
                else if(Math.Abs(distance-best)<=1e-12) ambiguous=true;
            }
            return index<0?null:new WireControlPick(index,best,ambiguous);
        }
        public static WireLegPick Leg(WirePathInspection inspection,WireRoutePoint point,double radius)
        {
            if(inspection==null) throw new ArgumentNullException(nameof(inspection));
            RequireRadius(radius);
            if(!inspection.IsRenderedPolyline)
                throw new ArgumentException("Leg insertion picking requires explicit Polyline; no implicit baking of rendered curves.");
            WireLegPick best=null;
            for(int i=0;i<inspection.Points.Count-1;i++)
            {
                var a=inspection.Points[i];
                var b=inspection.Points[i+1];
                WirePathEdit.RequireWorkspace(a);
                WirePathEdit.RequireWorkspace(b);
                double x=b.X-a.X,y=b.Y-a.Y,z=b.Z-a.Z;
                double square=x*x+y*y+z*z;
                if(square<=1e-24) continue;
                double fraction=((point.X-a.X)*x+(point.Y-a.Y)*y+(point.Z-a.Z)*z)/square;
                fraction=Math.Clamp(fraction,0,1);
                var closest=new WireRoutePoint(a.X+fraction*x,a.Y+fraction*y,a.Z+fraction*z);
                double distance=WirePathInspection.Distance(point,closest);
                if(distance>radius) continue;
                if(best==null||distance<best.Distance-1e-12)
                    best=new WireLegPick(i,fraction,closest,distance,false);
                else if(Math.Abs(distance-best.Distance)<=1e-12)
                    best=new WireLegPick(best.Leg,best.Fraction,best.Closest,best.Distance,true);
            }
            return best;
        }
    }
}
