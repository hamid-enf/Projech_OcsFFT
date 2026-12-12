using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public struct BenchCablePoint
    {
        public double X,Y,Z;
        public BenchCablePoint(double x,double y,double z) { X=x; Y=y; Z=z; }
    }
    public sealed class BenchCableObstacle
    {
        public double Left,Right,Bottom,Top,Height;
        public bool Block;
        public bool Contains(double x,double y,double margin=0)
        { return x>=Left-margin&&x<=Right+margin&&y>=Bottom-margin&&y<=Top+margin; }
    }
    public sealed class BenchCableRoute
    {
        public readonly List<BenchCablePoint> Points=new List<BenchCablePoint>();
        public bool ElevatedFallback;
    }
    /// <summary>
    /// Deterministic bounded presentation router, not electrical wiring or cable
    /// mechanics. A* favours short, uncongested paths; height reservations separate
    /// crossings. One session per scene rebuild preserves stable route priority.
    /// </summary>
    public sealed class BenchCableRouter
    {
        private const int NX=201,NY=141;
        private const double Step=.01,Gap=.004;
        private readonly IReadOnlyList<BenchCableObstacle> _obstacles;
        private readonly double[] _traffic=new double[NX*NY],_heights=new double[NX*NY];
        private readonly double[] _costs=new double[NX*NY];
        private readonly int[] _parents=new int[NX*NY];
        private readonly bool[] _closed=new bool[NX*NY],_blocked=new bool[NX*NY];
        private struct Entry : IComparable<Entry>
        {
            public int Cell,Serial; public double Score;
            public int CompareTo(Entry b) { int c=Score.CompareTo(b.Score); return c!=0?c:Serial.CompareTo(b.Serial); }
        }
        public BenchCableRouter(IReadOnlyList<BenchCableObstacle> obstacles)
        {
            if(obstacles==null) throw new ArgumentNullException(nameof(obstacles));
            var copy=new List<BenchCableObstacle>();
            foreach(var o in obstacles)
            {
                if(o==null||!double.IsFinite(o.Left)||!double.IsFinite(o.Right)||!double.IsFinite(o.Bottom)||!double.IsFinite(o.Top)||!double.IsFinite(o.Height)
                    ||o.Left>o.Right||o.Bottom>o.Top) throw new ArgumentException("Invalid cable obstacle bounds.");
                copy.Add(new BenchCableObstacle {Left=o.Left,Right=o.Right,Bottom=o.Bottom,Top=o.Top,Height=o.Height,Block=o.Block});
            }
            _obstacles=copy;
        }
        private static int Cell(double x,double y)
        { return Math.Max(0,Math.Min(NX-1,(int)Math.Round((x+1)/Step)))+NX*Math.Max(0,Math.Min(NY-1,(int)Math.Round((y+.7)/Step))); }
        private static double X(int cell) { return (cell%NX)*Step-1; }
        private static double Y(int cell) { return (cell/NX)*Step-.7; }
        private bool Clear(BenchCablePoint a,BenchCablePoint b,BenchCablePoint start,BenchCablePoint end)
        {
            foreach(var o in _obstacles)
            {
                if(!o.Block||o.Contains(start.X,start.Y,.008)||o.Contains(end.X,end.Y,.008)) continue;
                double lo=0,hi=1,dx=b.X-a.X,dy=b.Y-a.Y;
                if(Clip(-dx,a.X-(o.Left-.006),ref lo,ref hi)&&Clip(dx,o.Right+.006-a.X,ref lo,ref hi)
                    &&Clip(-dy,a.Y-(o.Bottom-.006),ref lo,ref hi)&&Clip(dy,o.Top+.006-a.Y,ref lo,ref hi)) return false;
            }
            return true;
        }
        private static bool Clip(double direction,double distance,ref double lo,ref double hi)
        {
            if(Math.Abs(direction)<1e-15) return distance>=0;
            double t=distance/direction;
            if(direction<0) { if(t>hi) return false; lo=Math.Max(lo,t); }
            else { if(t<lo) return false; hi=Math.Min(hi,t); }
            return true;
        }
        private static double Distance(BenchCablePoint a,BenchCablePoint b)
        { double x=a.X-b.X,y=a.Y-b.Y; return Math.Sqrt(x*x+y*y); }
        private static List<BenchCablePoint> AngularLeg(BenchCablePoint a,BenchCablePoint b,WireRoutingMode mode,bool alternate)
        {
            var points=new List<BenchCablePoint> {a};
            double dx=b.X-a.X,dy=b.Y-a.Y;
            if(Math.Abs(dx)>1e-12&&Math.Abs(dy)>1e-12)
            {
                if(mode==WireRoutingMode.Orthogonal) points.Add(alternate?new BenchCablePoint(a.X,b.Y,0):new BenchCablePoint(b.X,a.Y,0));
                else
                {
                    double d=Math.Min(Math.Abs(dx),Math.Abs(dy));
                    points.Add(alternate?new BenchCablePoint(b.X-Math.Sign(dx)*d,b.Y-Math.Sign(dy)*d,0)
                        :new BenchCablePoint(a.X+Math.Sign(dx)*d,a.Y+Math.Sign(dy)*d,0));
                }
            }
            points.Add(b); return points;
        }
        private bool ClearPath(IList<BenchCablePoint> points,BenchCablePoint start,BenchCablePoint end)
        { for(int i=1;i<points.Count;i++) if(!Clear(points[i-1],points[i],start,end)) return false; return true; }
        private static bool Aligned(BenchCablePoint a,BenchCablePoint b,WireRoutingMode mode)
        {
            double x=Math.Abs(a.X-b.X),y=Math.Abs(a.Y-b.Y);
            return x<1e-10||y<1e-10||(mode==WireRoutingMode.Pcb45&&Math.Abs(x-y)<1e-10);
        }
        public BenchCableRoute Route(BenchCablePoint start,BenchCablePoint end,double radius,WireRoutingMode mode=WireRoutingMode.SmoothCurve)
        {
            if(!Enum.IsDefined(typeof(WireRoutingMode),mode)) throw new ArgumentOutOfRangeException(nameof(mode));
            bool angular=mode==WireRoutingMode.Pcb45||mode==WireRoutingMode.Orthogonal;
            foreach(double v in new[]{start.X,start.Y,start.Z,end.X,end.Y,end.Z,radius})
                if(double.IsNaN(v)||double.IsInfinity(v)) throw new ArgumentException("Cable coordinates must be finite.");
            if(radius<1e-6||radius>.005||Math.Abs(start.X)>1||Math.Abs(end.X)>1||Math.Abs(start.Y)>.7||Math.Abs(end.Y)>.7)
                throw new ArgumentException("Cable route must lie on the bounded bench.");
            int source=Cell(start.X,start.Y),target=Cell(end.X,end.Y),serial=0;
            var blocked=_blocked;
            var costs=_costs; var parent=_parents; var closed=_closed;
            SortedSet<Entry> open = null;
            // Visibility-first: a clear bench gets a straight XY cable, not
            // a grid-shaped imitation of cable slack. Crossings use Z clearance.
            var directPath=angular?AngularLeg(start,end,mode,false):new List<BenchCablePoint> {start,end};
            bool direct=ClearPath(directPath,start,end);
            if(angular&&!direct) { directPath=AngularLeg(start,end,mode,true); direct=ClearPath(directPath,start,end); }
            if (!direct)
            {
                Array.Clear(blocked,0,blocked.Length);
                foreach(var o in _obstacles) if(o.Block&&!o.Contains(start.X,start.Y,.008)&&!o.Contains(end.X,end.Y,.008))
                {
                    int lo=Cell(o.Left-.006,o.Bottom-.006),hi=Cell(o.Right+.006,o.Top+.006);
                    for(int y=lo/NX;y<=hi/NX;y++)
                        Array.Fill(blocked, true, lo%NX+NX*y, hi%NX-lo%NX+1);
                }
                Array.Clear(closed,0,closed.Length);
                Array.Fill(costs, double.PositiveInfinity);
                Array.Fill(parent, -1);
                costs[source]=0;
                open=new SortedSet<Entry>();
                open.Add(new Entry {Cell=source,Score=0,Serial=serial++});
            }
            bool found=direct; int budget=NX*NY;
            while(!direct&&open.Count>0&&budget-->0)
            {
                var item=open.Min; open.Remove(item); int c=item.Cell;
                if(closed[c]) continue; closed[c]=true;
                if(c==target) { found=true; break; }
                int cx=c%NX,cy=c/NX;
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
                {
                    int xx=cx+dx,yy=cy+dy;
                    if((mode==WireRoutingMode.Orthogonal&&dx!=0&&dy!=0)||(dx==0&&dy==0)||xx<0||yy<0||xx>=NX||yy>=NY) continue;
                    int next=xx+NX*yy;
                    if(closed[next]||blocked[next]) continue;
                    if(dx!=0&&dy!=0&&(blocked[c+dx]||blocked[c+dy*NX])) continue;
                    double turn=0;
                    if(parent[c]>=0) { int pc=parent[c]; if(cx-pc%NX!=dx||cy-pc/NX!=dy) turn=.18; }
                    double cost=costs[c]+(dx!=0&&dy!=0?1.41421356237:1)+_traffic[next]*2+turn;
                    if(cost>=costs[next]) continue;
                    costs[next]=cost; parent[next]=c;
                    double hx=xx-target%NX,hy=yy-target/NX;
                    open.Add(new Entry {Cell=next,Score=cost+Math.Sqrt(hx*hx+hy*hy),Serial=serial++});
                }
            }
            var result=new BenchCableRoute(); var raw=new List<BenchCablePoint>(); raw.Add(start);
            if(direct) { for(int i=1;i<directPath.Count-1;i++) raw.Add(directPath[i]); }
            if(found&&!direct)
            {
                var reverse=new List<BenchCablePoint>();
                for(int c=target;c!=source&&c>=0;c=parent[c]) reverse.Add(new BenchCablePoint(X(c),Y(c),0));
                reverse.Reverse(); raw.AddRange(reverse);
            }
            else if(!found) result.ElevatedFallback=true;
            raw.Add(end);
            if(angular)
            {
                var constrained=new List<BenchCablePoint> {raw[0]};
                for(int i=1;i<raw.Count;i++)
                {
                    var leg=AngularLeg(raw[i-1],raw[i],mode,false);
                    if(!ClearPath(leg,start,end)) leg=AngularLeg(raw[i-1],raw[i],mode,true);
                    if(!ClearPath(leg,start,end)) result.ElevatedFallback=true;
                    for(int k=1;k<leg.Count;k++) if(Distance(constrained[constrained.Count-1],leg[k])>1e-12||k==leg.Count-1) constrained.Add(leg[k]);
                }
                raw=constrained;
            }
            // Pull taut across the whole path while retaining exact obstacle
            // visibility. The old four-cell limit left gratuitous crookedness.
            var simple=new List<BenchCablePoint>(); simple.Add(raw[0]);
            for(int i=0;i<raw.Count-1;)
            {
                int j=raw.Count-1;
                while(j>i+1&&((angular&&!Aligned(raw[i],raw[j],mode))||!Clear(raw[i],raw[j],start,end))) j--;
                simple.Add(raw[j]); i=j;
            }
            // Small tangent fillets, accepted only when sampled visibility is
            // clear. This avoids the obstacle-cutting of unconstrained splines.
            var rounded=new List<BenchCablePoint> {simple[0]};
            for(int i=1;!angular&&i<simple.Count-1;i++)
            {
                var a=simple[i-1]; var b=simple[i]; var c=simple[i+1];
                double ab=Distance(a,b),bc=Distance(b,c),cut=Math.Min(.004,Math.Min(ab,bc)*.3);
                if(cut<1e-6) { rounded.Add(b); continue; }
                var u=new BenchCablePoint(b.X+(a.X-b.X)*cut/ab,b.Y+(a.Y-b.Y)*cut/ab,0);
                var v=new BenchCablePoint(b.X+(c.X-b.X)*cut/bc,b.Y+(c.Y-b.Y)*cut/bc,0);
                if(!Clear(u,v,start,end)) { rounded.Add(b); continue; }
                var fillet=new List<BenchCablePoint> {u}; bool clear=true;
                for(int k=1;k<=5;k++)
                {
                    double t=k/5.0,q=1-t;
                    var point=new BenchCablePoint(q*q*u.X+2*q*t*b.X+t*t*v.X,q*q*u.Y+2*q*t*b.Y+t*t*v.Y,0);
                    clear&=Clear(fillet[fillet.Count-1],point,start,end); fillet.Add(point);
                }
                if(clear) rounded.AddRange(fillet); else rounded.Add(b);
            }
            rounded.Add(simple[simple.Count-1]); if(!angular) simple=rounded;
            double total=0; for(int i=1;i<simple.Count;i++) total+=Distance(simple[i-1],simple[i]);
            double along=0;
            for(int i=1;i<simple.Count;i++)
            {
                var a=simple[i-1]; var b=simple[i]; double length=Distance(a,b); int samples=Math.Max(2,(int)Math.Ceiling(length/.003));
                for(int k=i==1?0:1;k<=samples;k++)
                {
                    double t=k/(double)samples,x=a.X+(b.X-a.X)*t,y=a.Y+(b.Y-a.Y)*t;
                    double distance=along+length*t,remaining=Math.Max(0,total-distance);
                    double approach=Math.Min(1,Math.Min(distance,remaining)/.025); approach=approach*approach*(3-2*approach);
                    double height=.002+radius;
                    foreach(var obstacle in _obstacles) if(obstacle.Contains(x,y,.012)) height=Math.Max(height,obstacle.Height+.008+radius);
                    int cell=Cell(x,y);
                    height=Math.Max(height,_heights[cell]+Gap+radius);
                    if(result.ElevatedFallback) height=Math.Max(height,.15);
                    double fraction=total>1e-9?distance/total:t;
                    double endpoint=start.Z+(end.Z-start.Z)*fraction;
                    result.Points.Add(new BenchCablePoint(x,y,endpoint*(1-approach)+height*approach));
                }
                along+=length;
            }
            // Smooth vertical crossing ramps without changing XY obstacle avoidance.
            for(int pass=0;pass<2;pass++)
            {
                if(pass==0) for(int i=1;i<result.Points.Count-1;i++) Raise(result.Points,i,i-1);
                else for(int i=result.Points.Count-2;i>0;i--) Raise(result.Points,i,i+1);
            }
            result.Points[0]=start; result.Points[result.Points.Count-1]=end;
            Reserve(result.Points,radius);
            return result;
        }
        /// <summary>Reserve the continuous supplied polyline, not only vertices.
        /// Stored height is the insulation TOP surface, not its centreline.</summary>
        public void Reserve(IReadOnlyList<BenchCablePoint> points,double radius=.0007)
        {
            if(points==null||points.Count<2||points.Count>100000||!double.IsFinite(radius)||radius<1e-6||radius>.005)
                throw new ArgumentException("Invalid cable reservation/radius.");
            long work=0;
            for(int i=0;i<points.Count;i++)
            {
                var p=points[i];
                if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!double.IsFinite(p.Z)||Math.Abs(p.X)>10||Math.Abs(p.Y)>10||Math.Abs(p.Z)>10)
                    throw new ArgumentException("Cable reservation coordinates must be finite within 10 metres.");
                if(i>0)
                {
                    var q=points[i-1]; double dx=p.X-q.X,dy=p.Y-q.Y,dz=p.Z-q.Z;
                    work+=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(dx*dx+dy*dy+dz*dz)/.003));
                    if(work>200000) throw new ArgumentException("Continuous cable reservation sample budget exceeded.");
                }
            }
            // All validation/budgeting precedes any traffic/height mutation.
            for(int i=1;i<points.Count;i++)
            {
                var a=points[i-1]; var b=points[i]; double dx=b.X-a.X,dy=b.Y-a.Y,dz=b.Z-a.Z;
                int samples=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(dx*dx+dy*dy+dz*dz)/.003));
                for(int k=i==1?0:1;k<=samples;k++)
                {
                    double f=k/(double)samples; ReservePoint(new BenchCablePoint(a.X+dx*f,a.Y+dy*f,a.Z+dz*f),radius);
                }
            }
        }
        private void ReservePoint(BenchCablePoint p,double radius)
        {
            int cell=Cell(p.X,p.Y),cx=cell%NX,cy=cell/NX;
            for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
            {
                int x=cx+dx,y=cy+dy; if(x<0||x>=NX||y<0||y>=NY) continue;
                int c=x+NX*y; _traffic[c]=Math.Min(12,_traffic[c]+.035);
                _heights[c]=Math.Max(_heights[c],p.Z+radius);
            }
        }
        private static void Raise(List<BenchCablePoint> path,int i,int neighbor)
        {
            var p=path[i]; p.Z=Math.Max(p.Z,path[neighbor].Z-Distance(p,path[neighbor])*.65); path[i]=p;
        }
    }
}
