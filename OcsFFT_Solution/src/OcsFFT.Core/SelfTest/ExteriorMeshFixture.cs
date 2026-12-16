using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ExteriorMeshFixture
    {
        internal static PartFootprint Footprint(FootprintStyle style = FootprintStyle.RadialBox,
            double length = .008, double width = .004, double height = .01)
        {
            return new PartFootprint("exterior.regression." + style, style,
                length, width, height, Math.Max(.0254, length + .00508), .0005);
        }
        internal static void Relative(double actual, double expected, string detail)
        {
            Check(double.IsFinite(actual) && Math.Abs(actual - expected) <= Math.Max(1e-20, Math.Abs(expected) * 1e-9), detail);
        }
        internal static double AreaSquared(ExteriorPoint a, ExteriorPoint b, ExteriorPoint c)
        {
            double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z;
            double u = c.X - a.X, v = c.Y - a.Y, w = c.Z - a.Z;
            double nx = y * w - z * v;
            double ny = z * u - x * w;
            double nz = x * v - y * u;
            return nx * nx + ny * ny + nz * nz;
        }
        internal static void Closed(PackageExteriorMesh mesh, string detail)
        {
            Check(mesh.Points.Count >= 8, detail + " finite closed volume vertex inventory");
            Check(mesh.Indices.Count >= 36 && mesh.Indices.Count % 3 == 0, detail + " complete triangles");
            var edges = new Dictionary<(int, int), (int Count, int Direction)>();
            var used = new HashSet<int>();
            for(int index = 0; index < mesh.Indices.Count; index += 3)
            {
                int a = mesh.Indices[index];
                int b = mesh.Indices[index + 1];
                int c = mesh.Indices[index + 2];
                Check(a >= 0 && b >= 0 && c >= 0 && a < mesh.Points.Count && b < mesh.Points.Count && c < mesh.Points.Count,
                    detail + " triangle indices name retained shell vertices");
                Check(a != b && b != c && a != c, detail + " triangle has three distinct vertices");
                Check(AreaSquared(mesh.Points[a], mesh.Points[b], mesh.Points[c]) > 0, detail + " triangle has nonzero area");
                Add(a, b);
                Add(b, c);
                Add(c, a);
                used.Add(a);
                used.Add(b);
                used.Add(c);
            }
            foreach(var edge in edges.Values)
            {
                Check(edge.Count == 2, detail + " each exterior edge has exactly two incident faces");
                Check(edge.Direction == 0, detail + " neighboring exterior triangles have consistent winding");
            }
            Check(used.Count == mesh.Points.Count, detail + " no unused or detached shell vertices");
            Check(mesh.Points.Count - edges.Count + mesh.Indices.Count / 3 == 2, detail + " closed genus-zero exterior topology");
            Check(mesh.SignedVolume() > 0, detail + " positive outward shell volume");
            foreach(var point in mesh.Points)
                Check(double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z), detail + " finite shell vertex");
            void Add(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                edges.TryGetValue(key, out var value);
                edges[key] = (value.Count + 1, value.Direction + (a < b ? 1 : -1));
            }
        }
        internal static void Bounds(PackageExteriorMesh mesh, double length, double width, double height,
            double centreZ, string detail)
        {
            Relative(mesh.Points.Min(p => p.X), -length * .5, detail + " minimum x");
            Relative(mesh.Points.Max(p => p.X), length * .5, detail + " maximum x");
            Relative(mesh.Points.Min(p => p.Y), -width * .5, detail + " minimum y");
            Relative(mesh.Points.Max(p => p.Y), width * .5, detail + " maximum y");
            Relative(mesh.Points.Min(p => p.Z), centreZ - height * .5, detail + " minimum z");
            Relative(mesh.Points.Max(p => p.Z), centreZ + height * .5, detail + " maximum z");
        }
        internal static void Same(PackageExteriorMesh first, PackageExteriorMesh second, string detail)
        {
            Check(first.Points.Count == second.Points.Count && first.Indices.Count == second.Indices.Count, detail + " mesh inventory");
            for(int i = 0; i < first.Points.Count; i++)
            {
                Relative(first.Points[i].X, second.Points[i].X, detail + " vertex x");
                Relative(first.Points[i].Y, second.Points[i].Y, detail + " vertex y");
                Relative(first.Points[i].Z, second.Points[i].Z, detail + " vertex z");
            }
            Check(first.Indices.SequenceEqual(second.Indices), detail + " triangle identity");
        }
    }
}
