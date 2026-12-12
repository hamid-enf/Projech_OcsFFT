using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class JumperAuthoredPath
    {
        public static WireRoutePoint Hole(BreadboardWorkspace workspace, BreadboardContactLocation location)
        {
            if (workspace == null)
                throw new ArgumentNullException(nameof(workspace));
            BreadboardInstance board;
            double x, y, wx, wy, wz;
            if (!workspace.TryGet(location.BoardId, out board) || !board.Definition.TryGetHolePosition(location, out x, out y))
                throw new ArgumentException("Jumper endpoint does not resolve to a physical hole.");
            board.LocalToWorld(x, y, 0, out wx, out wy, out wz);
            return new WireRoutePoint(wx, wy, wz);
        }
        public static IReadOnlyList<WireRoutePoint> ControlPath(BreadboardWorkspace workspace, BreadboardJumper wire)
        {
            if (wire == null)
                throw new ArgumentNullException(nameof(wire));
            var start = Hole(workspace, wire.Start);
            var end = Hole(workspace, wire.End);
            if (wire.ExactPolyline)
                return DirectPath(workspace, wire, start, end);
            double lift = Math.Max(start.Z, end.Z) + .006;
            var path = new List<WireRoutePoint> { start, new WireRoutePoint(start.X, start.Y, lift) };
            BreadboardInstance source;
            workspace.TryGet(wire.Start.BoardId, out source);
            foreach (var bend in wire.Bends)
            {
                double x, y, z;
                source.LocalToWorld(bend.X, bend.Y, bend.Z, out x, out y, out z);
                path.Add(new WireRoutePoint(x, y, z));
            }
            path.Add(new WireRoutePoint(end.X, end.Y, lift));
            path.Add(end);
            return path.AsReadOnly();
        }
        private static IReadOnlyList<WireRoutePoint> DirectPath(BreadboardWorkspace workspace, BreadboardJumper wire,
            WireRoutePoint start, WireRoutePoint end)
        {
            BreadboardInstance board;
            if (!workspace.TryGet(wire.Start.BoardId, out board))
                throw new ArgumentException("Polyline start-board frame is missing.");
            var result = new List<WireRoutePoint> { start };
            foreach (var point in wire.Bends)
            {
                double x, y, z;
                board.LocalToWorld(point.X, point.Y, point.Z, out x, out y, out z);
                result.Add(new WireRoutePoint(x, y, z));
            }
            result.Add(end);
            return result.AsReadOnly();
        }
        private static WireRoutePoint Lerp(WireRoutePoint a, WireRoutePoint b, double t)
        {
            return new WireRoutePoint(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y), a.Z + t * (b.Z - a.Z));
        }
        private static double Distance(WireRoutePoint a, WireRoutePoint b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            double result = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (!double.IsFinite(result))
                throw new ArgumentException("Authored jumper path length exceeds finite support.");
            return result;
        }
        public static IReadOnlyList<WireRoutePoint> Rounded(BreadboardWorkspace workspace, BreadboardJumper wire, int subdivisions = 8)
        {
            if (subdivisions < 1 || subdivisions > 128)
                throw new ArgumentException("Jumper presentation rounding uses 1..128 subdivisions per quadratic corner.");
            var points = ControlPath(workspace, wire);
            return wire.ExactPolyline ? points : Round(points, subdivisions);
        }
        public static IReadOnlyList<WireRoutePoint> Round(IReadOnlyList<WireRoutePoint> points, int subdivisions = 8)
        {
            if (points == null || points.Count < 2 || points.Count > 260 || subdivisions < 1 || subdivisions > 128)
                throw new ArgumentException("Bounded jumper rounding requires 2..260 control points and 1..128 corner samples.");
            var result = new List<WireRoutePoint> { points[0] };
            for (int i = 1; i < points.Count - 1; i++)
            {
                var corner = points[i];
                double incoming = Distance(points[i - 1], corner);
                double outgoing = Distance(points[i + 1], corner);
                if (incoming < 1e-9 || outgoing < 1e-9)
                    continue;
                double cut = Math.Min(.002, Math.Min(incoming, outgoing) * .25);
                var before = Lerp(corner, points[i - 1], cut / incoming);
                var after = Lerp(corner, points[i + 1], cut / outgoing);
                result.Add(before);
                for (int sample = 1; sample <= subdivisions; sample++)
                {
                    double t = sample / (double)subdivisions;
                    var first = Lerp(before, corner, t);
                    var second = Lerp(corner, after, t);
                    result.Add(Lerp(first, second, t));
                }
            }
            result.Add(points[points.Count - 1]);
            return result.AsReadOnly();
        }
        public static double ChordLength(IReadOnlyList<WireRoutePoint> path)
        {
            if (path == null || path.Count < 2)
                throw new ArgumentException("Path length requires at least two points.");
            double total = 0;
            for (int i = 1; i < path.Count; i++)
            {
                total += Distance(path[i - 1], path[i]);
                if (!double.IsFinite(total))
                    throw new ArgumentException("Authored jumper total length exceeds finite support.");
            }
            return total;
        }
    }
}
