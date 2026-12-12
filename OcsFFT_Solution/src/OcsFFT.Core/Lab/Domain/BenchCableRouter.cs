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
        { _obstacles=obstacles??throw new ArgumentNullException(nameof(obstacles)); }
        private static int Cell(double x,double y)
        { return Math.Max(0,Math.Min(NX-1,(int)Math.Round((x+1)/Step)))+NX*Math.Max(0,Math.Min(NY-1,(int)Math.Round((y+.7)/Step))); }
        private static double X(int cell) { return (cell%NX)*Step-1; }
        private static double Y(int cell) { return (cell/NX)*Step-.7; }
        private bool Blocked(double x,double y,BenchCablePoint start,BenchCablePoint end)
        {
            foreach(var o in _obstacles) if(o.Block&&!o.Contains(start.X,start.Y,.008)&&!o.Contains(end.X,end.Y,.008)&&o.Contains(x,y,.006)) return true;
            return false;
        }
        private bool Clear(BenchCablePoint a,BenchCablePoint b,BenchCablePoint start,BenchCablePoint end)
        {
            int n=Math.Max(1,(int)Math.Ceiling(Distance(a,b)/.003));
            for(int i=0;i<=n;i++) if(Blocked(a.X+(b.X-a.X)*i/n,a.Y+(b.Y-a.Y)*i/n,start,end)) return false;
            return true;
        }
        private static double Distance(BenchCablePoint a,BenchCablePoint b)
        { double x=a.X-b.X,y=a.Y-b.Y; return Math.Sqrt(x*x+y*y); }
        public BenchCableRoute Route(BenchCablePoint start,BenchCablePoint end,double radius)
        {
            foreach(double v in new[]{start.X,start.Y,start.Z,end.X,end.Y,end.Z,radius})
                if(double.IsNaN(v)||double.IsInfinity(v)) throw new ArgumentException("Cable coordinates must be finite.");
            if(radius<=0||radius>.005||Math.Abs(start.X)>1||Math.Abs(end.X)>1||Math.Abs(start.Y)>.7||Math.Abs(end.Y)>.7)
                throw new ArgumentException("Cable route must lie on the bounded bench.");
            var blocked=_blocked; Array.Clear(blocked,0,blocked.Length);
            foreach(var o in _obstacles) if(o.Block&&!o.Contains(start.X,start.Y,.008)&&!o.Contains(end.X,end.Y,.008))
            {
                int lo=Cell(o.Left-.006,o.Bottom-.006),hi=Cell(o.Right+.006,o.Top+.006);
                for(int y=lo/NX;y<=hi/NX;y++) for(int x=lo%NX;x<=hi%NX;x++) blocked[x+NX*y]=true;
            }
            int source=Cell(start.X,start.Y),target=Cell(end.X,end.Y),serial=0;
            var costs=_costs; var parent=_parents; var closed=_closed; Array.Clear(closed,0,closed.Length);
            for(int i=0;i<costs.Length;i++) { costs[i]=double.PositiveInfinity; parent[i]=-1; }
            costs[source]=0; var open=new SortedSet<Entry>(); open.Add(new Entry {Cell=source,Score=0,Serial=serial++});
            bool found=false; int budget=NX*NY;
            while(open.Count>0&&budget-->0)
            {
                var item=open.Min; open.Remove(item); int c=item.Cell;
                if(closed[c]) continue; closed[c]=true;
                if(c==target) { found=true; break; }
                int cx=c%NX,cy=c/NX;
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
                {
                    int xx=cx+dx,yy=cy+dy;
                    if((dx==0&&dy==0)||xx<0||yy<0||xx>=NX||yy>=NY) continue;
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
            if(found)
            {
                var reverse=new List<BenchCablePoint>();
                for(int c=target;c!=source&&c>=0;c=parent[c]) reverse.Add(new BenchCablePoint(X(c),Y(c),0));
                reverse.Reverse(); raw.AddRange(reverse);
            }
            else result.ElevatedFallback=true;
            raw.Add(end);
            // Visibility simplification retains obstacle clearance and avoids
            // erasing congestion detours by limiting each shortcut to 4 cells.
            var simple=new List<BenchCablePoint>(); simple.Add(raw[0]);
            for(int i=0;i<raw.Count-1;)
            {
                int j=Math.Min(raw.Count-1,i+4);
                while(j>i+1&&!Clear(raw[i],raw[j],start,end)) j--;
                simple.Add(raw[j]); i=j;
            }
            // Small tangent fillets, accepted only when sampled visibility is
            // clear. This avoids the obstacle-cutting of unconstrained splines.
            var rounded=new List<BenchCablePoint> {simple[0]};
            for(int i=1;i<simple.Count-1;i++)
            {
                var a=simple[i-1]; var b=simple[i]; var c=simple[i+1];
                double ab=Distance(a,b),bc=Distance(b,c),cut=Math.Min(.004,Math.Min(ab,bc)*.3);
                if(cut<1e-6) { rounded.Add(b); continue; }
                var u=new BenchCablePoint(b.X+(a.X-b.X)*cut/ab,b.Y+(a.Y-b.Y)*cut/ab,0);
                var v=new BenchCablePoint(b.X+(c.X-b.X)*cut/bc,b.Y+(c.Y-b.Y)*cut/bc,0);
                if(!Clear(u,v,start,end)) { rounded.Add(b); continue; }
                rounded.Add(u);
                for(int k=1;k<=5;k++) { double t=k/5.0,q=1-t; rounded.Add(new BenchCablePoint(q*q*u.X+2*q*t*b.X+t*t*v.X,q*q*u.Y+2*q*t*b.Y+t*t*v.Y,0)); }
            }
            rounded.Add(simple[simple.Count-1]); simple=rounded;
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
                    height=Math.Max(height,_heights[cell]+Gap+2*radius);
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
            Reserve(result.Points);
            return result;
        }
        public void Reserve(IReadOnlyList<BenchCablePoint> points)
        {
            foreach(var p in points)
            {
                int cell=Cell(p.X,p.Y),cx=cell%NX,cy=cell/NX;
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
                {
                    int x=cx+dx,y=cy+dy; if(x<0||x>=NX||y<0||y>=NY) continue;
                    int c=x+NX*y; _traffic[c]=Math.Min(12,_traffic[c]+.035);
                    _heights[c]=Math.Max(_heights[c],p.Z);
                }
            }
        }
        private static void Raise(List<BenchCablePoint> path,int i,int neighbor)
        {
            var p=path[i]; p.Z=Math.Max(p.Z,path[neighbor].Z-Distance(p,path[neighbor])*.65); path[i]=p;
        }
    }
}
