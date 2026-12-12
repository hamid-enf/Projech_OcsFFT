using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public BreadboardContactLocation? JumperStart { get; set; }

        private static bool TryJumperPoint(BreadboardWorkspace workspace,
            BreadboardContactLocation location, out Point3D point)
        {
            point = new Point3D();
            BreadboardInstance board;
            double x, y;
            if (!workspace.TryGet(location.BoardId, out board)
                || !board.Definition.TryGetHolePosition(location, out x, out y)) return false;
            double wx, wy, wz;
            board.LocalToWorld(x, y, 0, out wx, out wy, out wz);
            point = new Point3D(wx, wy, wz);
            return true;
        }

        private static List<Point3D> RoundJumperCorners(IList<Point3D> points)
        {
            var result = new List<Point3D> { points[0] };
            for (int i=1;i<points.Count-1;i++)
            {
                Point3D corner = points[i];
                Vector3D incoming = points[i-1]-corner, outgoing = points[i+1]-corner;
                if (incoming.Length < 1e-9 || outgoing.Length < 1e-9) continue;
                double radius = Math.Min(0.002,Math.Min(incoming.Length,outgoing.Length)*0.25);
                Point3D before = corner + incoming*(radius/incoming.Length);
                Point3D after = corner + outgoing*(radius/outgoing.Length);
                result.Add(before);
                for (int sample=1;sample<=8;sample++)
                {
                    double t=sample/8.0, u=1-t;
                    result.Add(before+(corner-before)*(2*u*t)+(after-before)*(t*t));
                }
            }
            result.Add(points[points.Count-1]);
            return result;
        }

        private void AddBreadboardJumpers(BreadboardWorkspace workspace)
        {
            foreach (BreadboardJumper wire in workspace.Jumpers)
            {
                Point3D start, end;
                if (!TryJumperPoint(workspace, wire.Start, out start)
                    || !TryJumperPoint(workspace, wire.End, out end))
                    throw new InvalidOperationException("Cannot render invalid jumper " + wire.Id);
                double lift = Math.Max(start.Z, end.Z) + 0.006;
                var path = new List<Point3D> { start, new Point3D(start.X,start.Y,lift) };
                BreadboardInstance source;
                workspace.TryGet(wire.Start.BoardId,out source);
                foreach (WireRoutePoint bend in wire.Bends)
                {
                    double wx,wy,wz;
                    source.LocalToWorld(bend.X,bend.Y,bend.Z,out wx,out wy,out wz);
                    path.Add(new Point3D(wx,wy,wz));
                }
                path.Add(new Point3D(end.X,end.Y,lift)); path.Add(end);
                Color colour = (Color)ColorConverter.ConvertFromString(wire.ColorHex);
                Material insulation = MakeMaterial(colour, Color.FromRgb(180,185,183), 38);
                var routed=wire.Bends.Count==0?RouteCable(start,end,.00055):RoundJumperCorners(path);
                if(wire.Bends.Count>0) ReserveCable(routed,.00055);
                var model = new GeometryModel3D(CreateTubePath(routed, 0.00055, 10), insulation)
                    { BackMaterial = insulation };
                FreezeGeometryAndMaterial(model);
                _scene.Children.Add(model);
                _pickables.Add(new MeshHit(model, wire.Id));
                Material boot = MakeMaterial(colour, Color.FromRgb(211,214,211), 25);
                foreach (Point3D point in new[] { start, end })
                {
                    var sleeve = new GeometryModel3D(Box(new Point3D(point.X,point.Y,point.Z+0.0016),
                        0.0013,0.0013,0.0024),boot) { BackMaterial = boot };
                    FreezeGeometryAndMaterial(sleeve);
                    _scene.Children.Add(sleeve);
                    _pickables.Add(new MeshHit(sleeve,wire.Id));
                }
            }
            if (JumperStart.HasValue)
            {
                Point3D point;
                if (TryJumperPoint(workspace,JumperStart.Value,out point))
                    AddDynamicMesh(Sphere(0.0009,12,new Point3D(point.X,point.Y,point.Z+0.001)),
                        MakeMaterial(Color.FromRgb(48,214,169),null,8));
            }
        }
    }
}
