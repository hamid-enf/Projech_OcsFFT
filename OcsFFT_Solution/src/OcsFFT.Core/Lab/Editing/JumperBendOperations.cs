using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class JumperBendOperations
    {
        private static List<WireRoutePoint> Bends(BreadboardJumper wire)
        {
            if (wire == null)
                throw new ArgumentNullException(nameof(wire));
            return new List<WireRoutePoint>(wire.Bends);
        }
        private static void Index(int index, int count, bool allowEnd)
        {
            if (index < 0 || index > count || !allowEnd && index == count)
                throw new ArgumentOutOfRangeException(nameof(index), "Select a retained bend index; insertion alone may use count.");
        }
        public static BreadboardJumper Insert(BreadboardJumper wire, int index, WireRoutePoint point)
        {
            var bends = Bends(wire);
            Index(index, bends.Count, true);
            if (bends.Count >= 256)
                throw new ArgumentException("A jumper cannot exceed 256 bends.");
            bends.Insert(index, point);
            return JumperEditValue.WithBends(wire, bends);
        }
        public static BreadboardJumper Replace(BreadboardJumper wire, int index, WireRoutePoint point)
        {
            var bends = Bends(wire);
            Index(index, bends.Count, false);
            bends[index] = point;
            return JumperEditValue.WithBends(wire, bends);
        }
        public static BreadboardJumper Remove(BreadboardJumper wire, int index)
        {
            var bends = Bends(wire);
            Index(index, bends.Count, false);
            bends.RemoveAt(index);
            return JumperEditValue.WithBends(wire, bends);
        }
        public static BreadboardJumper MoveIndex(BreadboardJumper wire, int from, int to)
        {
            var bends = Bends(wire);
            Index(from, bends.Count, false);
            Index(to, bends.Count, false);
            var point = bends[from];
            bends.RemoveAt(from);
            bends.Insert(to, point);
            return JumperEditValue.WithBends(wire, bends);
        }
        public static BreadboardJumper Translate(BreadboardJumper wire, WireRoutePoint delta)
        {
            var bends = Bends(wire);
            for (int i = 0; i < bends.Count; i++)
                bends[i] = new WireRoutePoint(bends[i].X + delta.X, bends[i].Y + delta.Y, bends[i].Z + delta.Z);
            return JumperEditValue.WithBends(wire, bends);
        }
        public static BreadboardJumper SetHeight(BreadboardJumper wire, double localHeight)
        {
            if (!double.IsFinite(localHeight))
                throw new ArgumentException("Jumper local height must be finite.");
            var bends = Bends(wire);
            for (int i = 0; i < bends.Count; i++)
                bends[i] = new WireRoutePoint(bends[i].X, bends[i].Y, localHeight);
            return JumperEditValue.WithBends(wire, bends);
        }
        public static BreadboardJumper Rotate(BreadboardJumper wire, WireRoutePoint pivot, double radians)
        {
            if (!double.IsFinite(radians))
                throw new ArgumentException("Bend rotation must be finite.");
            var bends = Bends(wire);
            double c = Math.Cos(radians), s = Math.Sin(radians);
            for (int i = 0; i < bends.Count; i++)
            {
                double dx = bends[i].X - pivot.X;
                double dy = bends[i].Y - pivot.Y;
                bends[i] = new WireRoutePoint(pivot.X + c * dx - s * dy, pivot.Y + s * dx + c * dy, bends[i].Z);
            }
            return JumperEditValue.WithBends(wire, bends);
        }
        public static BreadboardJumper Mirror(BreadboardJumper wire, double coordinate, bool acrossLocalX)
        {
            if (!double.IsFinite(coordinate))
                throw new ArgumentException("Mirror coordinate must be finite.");
            var bends = Bends(wire);
            for (int i = 0; i < bends.Count; i++)
                bends[i] = acrossLocalX ? new WireRoutePoint(bends[i].X, 2 * coordinate - bends[i].Y, bends[i].Z) :
                    new WireRoutePoint(2 * coordinate - bends[i].X, bends[i].Y, bends[i].Z);
            return JumperEditValue.WithBends(wire, bends);
        }
        public static IReadOnlyList<WireRoutePoint> Rebase(BreadboardWorkspace workspace, BoardId from, BoardId to,
            IEnumerable<WireRoutePoint> source)
        {
            if (workspace == null || source == null)
                throw new ArgumentNullException();
            BreadboardInstance oldBoard, newBoard;
            if (!workspace.TryGet(from, out oldBoard) || !workspace.TryGet(to, out newBoard))
                throw new ArgumentException("Both local frames must exist before rebasing bends.");
            var result = new List<WireRoutePoint>();
            foreach (var point in source)
            {
                double wx, wy, wz, lx, ly, lz;
                oldBoard.LocalToWorld(point.X, point.Y, point.Z, out wx, out wy, out wz);
                newBoard.WorldToLocal(wx, wy, wz, out lx, out ly, out lz);
                result.Add(new WireRoutePoint(lx, ly, lz));
                if (result.Count > 256)
                    throw new ArgumentException("Rebased jumper exceeds bend budget.");
            }
            return result.AsReadOnly();
        }
        public static BreadboardJumper Retarget(BreadboardWorkspace workspace, BreadboardJumper source,
            BreadboardContactLocation start, BreadboardContactLocation end, bool preserveWorldBends)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            var bends = preserveWorldBends ? Rebase(workspace, source.Start.BoardId, start.BoardId, source.Bends) : source.Bends;
            return new BreadboardJumper(source.Id, start, end, source.Role, source.ColorHex,
                JumperEditValue.Copy(source.Resistance), bends, JumperEditValue.Copy(source.Conductor), source.ExactPolyline);
        }
        public static BreadboardJumper Reverse(BreadboardWorkspace workspace, BreadboardJumper source)
        {
            var bends = new List<WireRoutePoint>(Rebase(workspace, source.Start.BoardId, source.End.BoardId, source.Bends));
            bends.Reverse();
            return new BreadboardJumper(source.Id, source.End, source.Start, source.Role, source.ColorHex,
                JumperEditValue.Copy(source.Resistance), bends, JumperEditValue.Copy(source.Conductor), source.ExactPolyline);
        }
        public static BreadboardJumper Simplify(BreadboardJumper source, double toleranceMetres)
        {
            if (!double.IsFinite(toleranceMetres) || toleranceMetres < 0 || toleranceMetres > .01)
                throw new ArgumentException("Jumper simplification tolerance must be 0..10 mm.");
            var bends = Bends(source);
            for (int i = bends.Count - 1; i > 0; i--)
                if (Distance(bends[i], bends[i - 1]) <= toleranceMetres)
                    bends.RemoveAt(i);
            bool changed = true;
            while (changed && bends.Count > 2)
            {
                changed = false;
                for (int i = 1; i < bends.Count - 1; i++)
                {
                    double error = SegmentDistance(bends[i], bends[i - 1], bends[i + 1]);
                    if (error <= toleranceMetres)
                    {
                        bends.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
            }
            return JumperEditValue.WithBends(source, bends);
        }
        internal static double Distance(WireRoutePoint a, WireRoutePoint b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            double distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (!double.IsFinite(distance))
                throw new ArgumentException("Jumper point distance exceeds finite support.");
            return distance;
        }
        internal static double SegmentDistance(WireRoutePoint p, WireRoutePoint a, WireRoutePoint b)
        {
            double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z;
            double square = x * x + y * y + z * z;
            if (!double.IsFinite(square))
                throw new ArgumentException("Jumper segment exceeds finite support.");
            if (square == 0)
                return Distance(p, a);
            double fraction = Math.Max(0, Math.Min(1, ((p.X - a.X) * x + (p.Y - a.Y) * y + (p.Z - a.Z) * z) / square));
            return Distance(p, new WireRoutePoint(a.X + fraction * x, a.Y + fraction * y, a.Z + fraction * z));
        }
    }
}
