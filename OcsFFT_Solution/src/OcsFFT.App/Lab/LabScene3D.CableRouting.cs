using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private BenchCableRouter _cableRouter;
        private CableClearanceAudit _cableClearance;
        private double _cableSafeHeight = .18;
        private int _clearanceRouteSerial;
        private string _clearanceFailure="";
        public int CableClearanceWarnings => _cableClearance?.Findings.Count??0;
        /// <summary>How many route parts the current capture has recorded.
        /// A preview refresh must recapture (reset, then record the fresh
        /// set) rather than accumulate across pointer moves — the control
        /// tests assert this count stays stable during a drag
        /// (continuation-18).</summary>
        public int CableClearanceRouteCount => _clearanceRouteSerial;
        public bool CableClearanceIncomplete => _cableClearance==null||!_cableClearance.Complete||_clearanceFailure.Length>0;
        public string CableClearanceReport => (_cableClearance?.ToText()??"No cable clearance snapshot available.")+(_clearanceFailure.Length>0?"\nINCOMPLETE geometry: "+_clearanceFailure:"");
        private readonly Dictionary<WireRouteId,List<Point3D>> _preparedWirePaths=new Dictionary<WireRouteId,List<Point3D>>();
        public WireRoutingMode AutomaticCableMode { get; set; }=WireRoutingMode.SmoothCurve;
        public event Action<int> CableRoutesUpdated;
        public int ElevatedCableFallbacks { get; private set; }
        private void BeginCableRouting(IDictionary<ComponentInstanceId,Placement> placements,
            BreadboardWorkspace boards = null)
        {
            BreadboardWorkspace workspace = boards ?? _activeBreadboards;
            CheckProjectPhysicalPublication(placements);
            _preparedWirePaths.Clear(); _clearanceRouteSerial=0; _clearanceFailure="";
            ResetCableGeometryCapture();
            var obstacles=new List<BenchCableObstacle>(); ElevatedCableFallbacks=0;
            foreach(string id in new[]{"$supply","$generator","$scope"})
            {
                double x=InstrumentLayout.X(id),y=InstrumentLayout.Y(id);
                obstacles.Add(new BenchCableObstacle {Left=x-InstrumentLayout.HalfX(id),Right=x+InstrumentLayout.HalfX(id),
                    Bottom=y-InstrumentLayout.HalfY(id),Top=y+InstrumentLayout.HalfY(id),Height=.085,Block=true});
            }
            foreach(var board in workspace.Boards)
            {
                double a=board.Placement.RotationRadians,c=Math.Abs(Math.Cos(a)),s=Math.Abs(Math.Sin(a));
                double w=(board.Definition.WidthM*c+board.Definition.DepthM*s)/2,h=(board.Definition.WidthM*s+board.Definition.DepthM*c)/2;
                obstacles.Add(new BenchCableObstacle {Left=board.Placement.X-w,Right=board.Placement.X+w,
                    Bottom=board.Placement.Y-h,Top=board.Placement.Y+h,Height=board.Placement.Z+board.Definition.HeightM,Block=false});
            }
            foreach(var pair in placements)
            {
                var component=_activeGraph.Component(pair.Key);
                if(component!=null&&PhysicalParts!=null&&PhysicalParts.TryGet(component.Id,out var physical))
                {
                    obstacles.Add(ProjectPhysicalEnvelope.Create(physical,pair.Value).CableObstacle());
                    continue;
                }
                var template=component==null?null:PartLibrary.Resolve(component,PartValues);
                if(template==null||template.Footprint==null) continue;
                var f=template.Footprint; var p=pair.Value;
                double c=Math.Abs(Math.Cos(p.RotationRadians)),s=Math.Abs(Math.Sin(p.RotationRadians));
                double w=(f.BodyLengthM*c+f.BodyWidthM*s)/2,h=(f.BodyLengthM*s+f.BodyWidthM*c)/2;
                obstacles.Add(new BenchCableObstacle {Left=p.X-w,Right=p.X+w,Bottom=p.Y-h,Top=p.Y+h,Height=p.Z+f.BodyHeightM,Block=false});
            }
            // The outside-grid fallback is an overhead route, not a route
            // inside the A* domain. Place its horizontal span above the tallest
            // known instrument/package envelope plus cable clearance.
            _cableSafeHeight = .18;
            foreach (var obstacle in obstacles)
                _cableSafeHeight = Math.Max(_cableSafeHeight, obstacle.Height + .025);
            _cableGeometryWorkspace=new CableGeometryWorkspace(obstacles);
            _cableRouter=new BenchCableRouter(obstacles); _cableClearance=new CableClearanceAudit(obstacles);
            // User-authored routes are immutable obstacles for automatic leads.
            foreach(var route in _activeWireRoutes.Routes) if(route.ControlPoints.Count>0||route.Mode!=WireRoutingMode.SmoothCurve)
            {
                NetId net=_activeGraph.NetOf(route.StartPin);
                if(net.IsEmpty||net!=_activeGraph.NetOf(route.EndPin)||_activeGraph.Net(net)==null) continue;
                Point3D start,end;
                if(TryGetPinPosition(_activeGraph,placements,route.StartPin,out start)&&TryGetPinPosition(_activeGraph,placements,route.EndPin,out end))
                {
                    var path=BuildWireRoutePath(route,start,end);
                    // Angular legs already reserve themselves. Cache exactly
                    // the path displayed so it never reroutes around its own
                    // earlier reservation during the drawing pass.
                    if(route.Mode!=WireRoutingMode.Pcb45&&route.Mode!=WireRoutingMode.Orthogonal) ReserveCable(path,route.RadiusMetres,authoredRoute:route.Id.Value);
                    _preparedWirePaths[route.Id]=path;
                }
            }
        }
        private void ReserveCable(IList<Point3D> path,double radius=.0007,double terminalAccess=.008,string authoredRoute=null,string jumperId=null)
        {
            var points=new List<BenchCablePoint>(path.Count); foreach(var p in path) points.Add(new BenchCablePoint(p.X,p.Y,p.Z));
            _cableRouter.Reserve(points,radius); RecordCableClearancePoints(points,radius,terminalAccess,authoredRoute,jumperId);
        }
        private void RecordCableClearance(IList<Point3D> path,double radius,double terminalAccess=.008,string authoredRoute=null,string jumperId=null)
        {
            var points=new List<BenchCablePoint>(path.Count); foreach(var p in path) points.Add(new BenchCablePoint(p.X,p.Y,p.Z));
            RecordCableClearancePoints(points, radius, terminalAccess, authoredRoute, jumperId);
        }
        private void RecordCableClearancePoints(IReadOnlyList<BenchCablePoint> points,double radius,double terminalAccess,
            string authoredRoute,string jumperId)
        {
            string id="route-part:"+(++_clearanceRouteSerial);
            try
            {
                _cableGeometryWorkspace.Add(id,points,radius,terminalAccess,authoredRoute,jumperId);
                _cableClearance.Add(id,points,radius,terminalAccess:terminalAccess);
            }
            catch(ArgumentException ex)
            {
                _clearanceFailure=ex.Message;
                _cableGeometryWorkspace.MarkIncomplete(ex.Message);
            }
        }
        private List<Point3D> RouteCable(Point3D start,Point3D end,double radius,WireRoutingMode? mode=null,string jumperId=null)
        {
            if(Math.Abs(start.X)>1||Math.Abs(end.X)>1||Math.Abs(start.Y)>.7||Math.Abs(end.Y)>.7)
            {
                ElevatedCableFallbacks++;
                double overhead = Math.Max(_cableSafeHeight + radius,
                    Math.Max(start.Z, end.Z) + .025 + radius);
                var fallback=new List<Point3D>
                {
                    start,
                    new Point3D(start.X,start.Y,overhead),
                    new Point3D(end.X,end.Y,overhead),
                    end
                };
                RecordCableClearance(fallback,radius,jumperId:jumperId);
                return fallback;
            }
            var route=_cableRouter.Route(new BenchCablePoint(start.X,start.Y,start.Z),new BenchCablePoint(end.X,end.Y,end.Z),radius,mode??AutomaticCableMode);
            if(route.ElevatedFallback) ElevatedCableFallbacks++;
            var points=new List<Point3D>(route.Points.Count); foreach(var p in route.Points) points.Add(new Point3D(p.X,p.Y,p.Z)); RecordCableClearance(points,radius,jumperId:jumperId); return points;
        }
        private List<Point3D> InstrumentCable(Point3D socket,Point3D escape,Point3D end,double radius)
        {
            // Fixed strain-relief segment exits the rotated front before A*.
            // The socket and probe ends never migrate to convenient grid cells.
            var path=RouteCable(escape,end,radius);
            for(int i=7;i>=0;i--) path.Insert(0,socket+(escape-socket)*(i/8.0));
            ReserveCable(path.GetRange(0,Math.Min(9,path.Count)),radius,.04);
            return path;
        }
    }
}
