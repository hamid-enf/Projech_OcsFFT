using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public void ResolveAuthoredWireEnds(CircuitGraph graph,IDictionary<ComponentInstanceId,Placement> placements,WireRoute route,
            out BenchCablePoint start,out BenchCablePoint end)
        {
            if(graph==null||placements==null||route==null)
                throw new ArgumentNullException();
            var net=graph.NetOf(route.StartPin);
            if(net.IsEmpty||net!=graph.NetOf(route.EndPin)||graph.Net(net)==null)
                throw new ArgumentException("Authored route pins no longer share a declared electrical net; repair connectivity explicitly first.");
            Point3D first,last;
            if(!TryGetPinPosition(graph,placements,route.StartPin,out first)||!TryGetPinPosition(graph,placements,route.EndPin,out last))
                throw new ArgumentException("Cannot resolve authored route endpoint placements.");
            // Match the existing renderer's endpoint lift exactly; never save endpoints as controls.
            start=new BenchCablePoint(first.X,first.Y,first.Z+.00045);
            end=new BenchCablePoint(last.X,last.Y,last.Z+.00045);
            CableGeometry.ValidatePoint(start);
            CableGeometry.ValidatePoint(end);
        }
        public bool ShowAuthoredWireBends(AuthoredWireBendPlan plan,int version)
        {
            if(plan==null)
                throw new ArgumentNullException(nameof(plan));
            if(version!=CableGeometryVersion)
                return false;
            var points=new List<Point3D>(plan.Bends.Points.Count);
            foreach(var point in plan.Bends.Points)
                points.Add(new Point3D(point.X,point.Y,point.Z));
            if(points.Count<2||CableGeometry.PolylineLength(plan.Bends.Points)<1e-12)
                throw new ArgumentException("Authored route candidate has no drawable length.");
            // Always amber: this path has not passed the scene clearance audit.
            var material=MakeMaterial(Color.FromRgb(245,165,35),Color.FromRgb(220,230,220),42);
            var overlay=new GeometryModel3D(CreateTubePath(points,plan.Source.RadiusMetres*1.15,10),material) {BackMaterial=material};
            FreezeGeometryAndMaterial(overlay);
            ClearCableGeometryPreview();
            _cableGeometryOverlay=overlay;
            _scene.Children.Add(overlay);
            return true;
        }
    }
}
