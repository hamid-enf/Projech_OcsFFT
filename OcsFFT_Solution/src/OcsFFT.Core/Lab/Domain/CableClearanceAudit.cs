using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class CableClearanceFinding
    {
        public string Route { get; internal set; }
        public string Other { get; internal set; }
        public string Kind { get; internal set; }
        public BenchCablePoint Location { get; internal set; }
        public double? SurfaceGapMetres { get; internal set; }
    }
    /// <summary>Bounded geometric diagnostic for supplied polylines and conservative
    /// axis-aligned body envelopes. Not electrical DRC or flexible cable mechanics.</summary>
    public sealed class CableClearanceAudit
    {
        private sealed class Cable
        {
            public string Id; public double Radius,Clearance,TerminalAccess; public List<BenchCablePoint> Points; public double[] Along; public double Length;
            public Dictionary<(int,int,int),List<int>> SpatialGrid;
            public int GridWorkUnits;
        }
        private readonly List<BenchCableObstacle> _bodies=new List<BenchCableObstacle>();
        private readonly List<Cable> _cables=new List<Cable>();
        private readonly List<CableClearanceFinding> _findings=new List<CableClearanceFinding>();
        private readonly HashSet<string> _ids=new HashSet<string>(StringComparer.Ordinal);
        private readonly int _budget;
        private int _checks;
        public bool Complete { get; private set; }=true;
        public int ComparisonCount => _checks;
        public IReadOnlyList<CableClearanceFinding> Findings => _findings.AsReadOnly();
        public CableClearanceAudit(IReadOnlyList<BenchCableObstacle> bodies,int comparisonBudget=250000)
        {
            if(bodies==null||comparisonBudget<1||comparisonBudget>2000000) throw new ArgumentException("Invalid clearance bodies/budget.");
            _budget=comparisonBudget;
            foreach(var b in bodies)
            {
                if(b==null||!double.IsFinite(b.Left)||!double.IsFinite(b.Right)||!double.IsFinite(b.Bottom)||!double.IsFinite(b.Top)||!double.IsFinite(b.Height)
                    ||b.Left>b.Right||b.Bottom>b.Top||b.Height<0||Math.Abs(b.Left)>10||Math.Abs(b.Right)>10||Math.Abs(b.Bottom)>10||Math.Abs(b.Top)>10||b.Height>10) throw new ArgumentException("Invalid clearance body envelope.");
                _bodies.Add(new BenchCableObstacle {Left=b.Left,Right=b.Right,Bottom=b.Bottom,Top=b.Top,Height=b.Height,Block=b.Block});
            }
        }
        private bool Spend()
        {
            if(_checks>=_budget) { Complete=false; return false; }
            _checks++; return true;
        }
        public void Add(string id,IReadOnlyList<BenchCablePoint> points,double radius,double clearance=.001,double terminalAccess=.008)
        {
            if(string.IsNullOrWhiteSpace(id)||_ids.Contains(id)||points==null||points.Count<2||points.Count>10000
                ||!double.IsFinite(radius)||radius<1e-6||radius>.01||!double.IsFinite(clearance)||clearance<0||clearance>.05
                ||!double.IsFinite(terminalAccess)||terminalAccess<0||terminalAccess>.1) throw new ArgumentException("Invalid/duplicate clearance cable geometry.");
            var c=new Cable {Id=id,Radius=radius,Clearance=clearance,TerminalAccess=terminalAccess,Points=new List<BenchCablePoint>(points.Count),Along=new double[points.Count]};
            foreach(var p in points)
            {
                if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!double.IsFinite(p.Z)||Math.Abs(p.X)>10||Math.Abs(p.Y)>10||Math.Abs(p.Z)>10)
                    throw new ArgumentException("Clearance coordinates must be finite within a 10 metre support envelope.");
                c.Points.Add(p);
            }
            for(int i=1;i<points.Count;i++) c.Along[i]=c.Along[i-1]+Length(Sub(points[i],points[i-1]));
            c.Length=c.Along[c.Along.Length-1];
            // Finish all input validation before changing this diagnostic session.
            _ids.Add(id);
            if(Complete)
            {
                CheckSelf(c);
                for(int body=0;body<_bodies.Count&&Complete;body++)
                {
                    var b=_bodies[body]; double margin=radius+clearance;
                    double trimStart=Inside(c.Points[0],b,margin)?terminalAccess:0,trimEnd=Inside(c.Points[c.Points.Count-1],b,margin)?terminalAccess:0;
                    for(int i=1;i<c.Points.Count;i++)
                    {
                        if(!Spend()) break;
                        BenchCablePoint a,z; if(!Segment(c,i,trimStart,trimEnd,out a,out z)) continue;
                        double t; if(Box(a,z,b,margin,out t))
                        {
                            Record(new CableClearanceFinding {Route=id,Other="body-envelope:"+body,Kind="body envelope proximity/intrusion",Location=Lerp(a,z,t)}); break;
                        }
                    }
                }
                foreach(var old in _cables)
                {
                    if(!Complete) break;
                    bool startShared=Shared(c.Points[0],old),endShared=Shared(c.Points[c.Points.Count-1],old);
                    bool oldStartShared=Shared(old.Points[0],c),oldEndShared=Shared(old.Points[old.Points.Count-1],c);
                    var grid=Grid(old);
                    bool found=false;
                    for(int i=1;i<c.Points.Count&&!found&&Complete;i++)
                    {
                        BenchCablePoint a,b; if(!Segment(c,i,startShared?terminalAccess:0,endShared?terminalAccess:0,out a,out b)) continue;
                        double requested=radius+old.Radius+Math.Max(clearance,old.Clearance);
                        foreach(int j in Candidates(grid,a,b,requested))
                        {
                            if(!Spend()) break;
                            BenchCablePoint x,y; if(!Segment(old,j,oldStartShared?old.TerminalAccess:0,oldEndShared?old.TerminalAccess:0,out x,out y)) continue;
                            if(!NearBounds(a,b,x,y,requested)) continue;
                            BenchCablePoint onCurrent,onOther; double distance=SegmentDistance(a,b,x,y,out onCurrent,out onOther);
                            if(distance<requested)
                            {
                                Record(new CableClearanceFinding {Route=id,Other=old.Id,Kind="cable surface clearance",Location=Lerp(onCurrent,onOther,.5),SurfaceGapMetres=distance-radius-old.Radius}); found=true; break;
                            }
                        }
                    }
                }
            }
            _cables.Add(c);
        }
        private IEnumerable<(int,int,int)> Cells(BenchCablePoint a,BenchCablePoint b,double margin)
        {
            const double size=.01;
            int x0=(int)Math.Floor((Math.Min(a.X,b.X)-margin)/size),x1=(int)Math.Floor((Math.Max(a.X,b.X)+margin)/size);
            int y0=(int)Math.Floor((Math.Min(a.Y,b.Y)-margin)/size),y1=(int)Math.Floor((Math.Max(a.Y,b.Y)+margin)/size);
            int z0=(int)Math.Floor((Math.Min(a.Z,b.Z)-margin)/size),z1=(int)Math.Floor((Math.Max(a.Z,b.Z)+margin)/size);
            for(int x=x0;x<=x1;x++) for(int y=y0;y<=y1;y++) for(int z=z0;z<=z1;z++)
            { if(!Spend()) yield break; yield return (x,y,z); }
        }
        private void Insert(Dictionary<(int,int,int),List<int>> grid,Cable c,int segment)
        {
            foreach(var key in Cells(c.Points[segment-1],c.Points[segment],0))
            {
                List<int> ids; if(!grid.TryGetValue(key,out ids)) { ids=new List<int>(); grid.Add(key,ids); }
                ids.Add(segment);
            }
        }
        private Dictionary<(int,int,int),List<int>> Grid(Cable cable)
        {
            if (cable.SpatialGrid != null)
            {
                // Replaying logical work preserves the diagnostic's original
                // cutoff, ComparisonCount and INCOMPLETE semantics. Geometry
                // and insertion order are immutable after Add's input copy.
                int remaining = _budget - _checks;
                if (cable.GridWorkUnits > remaining)
                {
                    _checks = _budget;
                    Complete = false;
                }
                else _checks += cable.GridWorkUnits;
                return cable.SpatialGrid;
            }
            int before = _checks;
            var grid=new Dictionary<(int,int,int),List<int>>();
            for(int i=1;i<cable.Points.Count&&Complete;i++) Insert(grid,cable,i);
            // An incomplete index must never be reused as a complete one.
            if (Complete)
            {
                cable.SpatialGrid = grid;
                cable.GridWorkUnits = _checks - before;
            }
            return grid;
        }
        private IEnumerable<int> Candidates(Dictionary<(int,int,int),List<int>> grid,BenchCablePoint a,BenchCablePoint b,double margin)
        {
            var visited=new HashSet<int>();
            foreach(var key in Cells(a,b,margin))
            {
                List<int> indices; if(!grid.TryGetValue(key,out indices)) continue;
                foreach(int index in indices) if(visited.Add(index)) yield return index;
            }
        }
        private void CheckSelf(Cable cable)
        {
            double requested=2*cable.Radius+cable.Clearance;
            double neighbourhood=Math.Max(.002,2*requested);
            bool closed=Length(Sub(cable.Points[0],cable.Points[cable.Points.Count-1]))<=1e-7;
            double endpoint=closed?cable.TerminalAccess:0;
            var grid=new Dictionary<(int,int,int),List<int>>();
            for(int i=1;i<cable.Points.Count&&Complete;i++)
            {
                BenchCablePoint currentStart,currentEnd;
                if(Segment(cable,i,endpoint,endpoint,out currentStart,out currentEnd))
                foreach(int j in Candidates(grid,currentStart,currentEnd,requested))
                {
                    if(!Spend()) return;
                    if(j>=i-1||cable.Along[i]<cable.Along[j]+neighbourhood) continue;
                    BenchCablePoint a,b,x,y;
                    if(!Segment(cable,j,endpoint,endpoint,out a,out b)||!Segment(cable,i,Math.Max(endpoint,cable.Along[j]+neighbourhood),endpoint,out x,out y)) continue;
                    if(!NearBounds(a,b,x,y,requested)) continue;
                    BenchCablePoint first,second; double distance=SegmentDistance(a,b,x,y,out first,out second);
                    if(distance<requested)
                    {
                        Record(new CableClearanceFinding {Route=cable.Id,Other=cable.Id,Kind="distant self-clearance",Location=Lerp(first,second,.5),SurfaceGapMetres=distance-2*cable.Radius}); return;
                    }
                }
                if(Complete) Insert(grid,cable,i);
            }
        }
        private void Record(CableClearanceFinding finding)
        {
            if(_findings.Count>=256) { Complete=false; return; }
            _findings.Add(finding);
        }
        private static bool Shared(BenchCablePoint p,Cable cable)
        { return Length(Sub(p,cable.Points[0]))<=1e-7||Length(Sub(p,cable.Points[cable.Points.Count-1]))<=1e-7; }
        private static bool Segment(Cable c,int i,double start,double end,out BenchCablePoint a,out BenchCablePoint b)
        {
            a=c.Points[i-1]; b=c.Points[i]; double length=c.Along[i]-c.Along[i-1];
            if(length<1e-12) return c.Along[i]>=start&&c.Along[i]<=c.Length-end;
            double lo=Math.Max(0,(start-c.Along[i-1])/length),hi=Math.Min(1,(c.Length-end-c.Along[i-1])/length);
            if(lo>hi) return false;
            var original=a; a=Lerp(original,b,lo); b=Lerp(original,b,hi); return true;
        }
        private static bool Inside(BenchCablePoint p,BenchCableObstacle b,double m)
        { return b.Contains(p.X,p.Y,m)&&p.Z>=-m&&p.Z<=b.Height+m; }
        private static bool Box(BenchCablePoint a,BenchCablePoint b,BenchCableObstacle o,double m,out double entry)
        {
            double lo=0,hi=1;
            bool hit=Slab(a.X,b.X-a.X,o.Left-m,o.Right+m,ref lo,ref hi)&&Slab(a.Y,b.Y-a.Y,o.Bottom-m,o.Top+m,ref lo,ref hi)
                &&Slab(a.Z,b.Z-a.Z,-m,o.Height+m,ref lo,ref hi); entry=lo; return hit;
        }
        private static bool Slab(double origin,double delta,double min,double max,ref double lo,ref double hi)
        {
            if(Math.Abs(delta)<1e-15) return origin>=min&&origin<=max;
            double a=(min-origin)/delta,b=(max-origin)/delta; if(a>b) { double x=a; a=b; b=x; }
            lo=Math.Max(lo,a); hi=Math.Min(hi,b); return lo<=hi;
        }
        private static bool NearBounds(BenchCablePoint a,BenchCablePoint b,BenchCablePoint c,BenchCablePoint d,double m)
        { return Math.Min(a.X,b.X)<=Math.Max(c.X,d.X)+m&&Math.Min(c.X,d.X)<=Math.Max(a.X,b.X)+m
            &&Math.Min(a.Y,b.Y)<=Math.Max(c.Y,d.Y)+m&&Math.Min(c.Y,d.Y)<=Math.Max(a.Y,b.Y)+m
            &&Math.Min(a.Z,b.Z)<=Math.Max(c.Z,d.Z)+m&&Math.Min(c.Z,d.Z)<=Math.Max(a.Z,b.Z)+m; }
        /// <summary>Closest points of finite 3D segments, including parallel and
        /// degenerate cases. Does not sample endpoints and miss interior crossings.</summary>
        public static double SegmentDistance(BenchCablePoint p,BenchCablePoint q,BenchCablePoint x,BenchCablePoint y,
            out BenchCablePoint onFirst,out BenchCablePoint onSecond)
        {
            var u=Sub(q,p); var v=Sub(y,x); var r=Sub(p,x); double a=Dot(u,u),e=Dot(v,v),f=Dot(v,r),s,t;
            if(a<=1e-24&&e<=1e-24) { s=0; t=0; }
            else if(a<=1e-24) { s=0; t=Math.Clamp(f/e,0,1); }
            else
            {
                double c=Dot(u,r);
                if(e<=1e-24) { t=0; s=Math.Clamp(-c/a,0,1); }
                else
                {
                    double b=Dot(u,v),den=a*e-b*b;
                    s=den>1e-14*a*e?Math.Clamp((b*f-c*e)/den,0,1):0;
                    t=(b*s+f)/e;
                    if(t<0) { t=0; s=Math.Clamp(-c/a,0,1); } else if(t>1) { t=1; s=Math.Clamp((b-c)/a,0,1); }
                }
            }
            onFirst=Lerp(p,q,s); onSecond=Lerp(x,y,t); return Length(Sub(onFirst,onSecond));
        }
        private static BenchCablePoint Lerp(BenchCablePoint a,BenchCablePoint b,double t)=>new BenchCablePoint(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,a.Z+(b.Z-a.Z)*t);
        private static BenchCablePoint Sub(BenchCablePoint a,BenchCablePoint b)=>new BenchCablePoint(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        private static double Dot(BenchCablePoint a,BenchCablePoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
        private static double Length(BenchCablePoint a)=>Math.Sqrt(Dot(a,a));
        public string ToText()
        {
            var b=new StringBuilder("PRESENTATION CABLE CLEARANCE · NOT ELECTRICAL DRC OR MECHANICAL CERTIFICATION\n");
            b.Append("Routes ").Append(_cables.Count).Append(" · work units ").Append(_checks).Append(" · ").AppendLine(Complete?"supplied geometry checked within budget":"INCOMPLETE: comparison/witness budget exhausted; unexamined geometry remains");
            foreach(var f in _findings)
            {
                b.Append(f.Route).Append(" / ").Append(f.Other).Append(" · ").Append(f.Kind).Append(" · near mm ")
                    .Append((f.Location.X*1000).ToString("G6",CultureInfo.InvariantCulture)).Append(", ").Append((f.Location.Y*1000).ToString("G6",CultureInfo.InvariantCulture)).Append(", ").Append((f.Location.Z*1000).ToString("G6",CultureInfo.InvariantCulture));
                if(f.SurfaceGapMetres.HasValue) b.Append(" · witness-pair surface gap ").Append((f.SurfaceGapMetres.Value*1000).ToString("G6",CultureInfo.InvariantCulture)).Append(" mm"); b.AppendLine();
            }
            b.AppendLine("One witness per route/body or route pair, not globally minimum gap. Body boxes are conservative axis-aligned envelopes inflated by radius+requested gap; corner proximity may be a false positive. Local terminal access zones are excluded, not certified.");
            b.AppendLine("Self-clearance excludes local arclength/closed-terminal zones. No cable mechanics/bend-radius/tension, connector contact certification, insulation voltage or PCB layer/via/trace DRC. Route labels are rebuild-local presentation IDs. Connectivity is unchanged."); return b.ToString();
        }
    }
}
