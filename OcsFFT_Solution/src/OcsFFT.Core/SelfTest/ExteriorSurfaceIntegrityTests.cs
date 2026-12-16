using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.ExteriorMeshFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ExteriorSurfaceIntegrityTests
    {
        public static void Run()
        {
            OutwardNormals();
            NoInternalFaces();
            CapCoverage();
            ConnectedSurface();
            SurfaceAreaBounds();
            TranslationDoesNotExposeInterior();
            CarrierIsSeparateClosedObject();
            TriangleBudget();
            ResolutionDoesNotChangeOutside();
            ExtremeAspectRatios();
        }
        private static void Faces(PackageExteriorMesh mesh, Action<ExteriorPoint, ExteriorPoint, ExteriorPoint> action)
        {
            for(int i = 0; i < mesh.Indices.Count; i += 3)
                action(mesh.Points[mesh.Indices[i]], mesh.Points[mesh.Indices[i + 1]], mesh.Points[mesh.Indices[i + 2]]);
        }
        private static ExteriorPoint Normal(ExteriorPoint a, ExteriorPoint b, ExteriorPoint c)
        {
            double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z;
            double u = c.X - a.X, v = c.Y - a.Y, w = c.Z - a.Z;
            return new ExteriorPoint(y * w - z * v, z * u - x * w, x * v - y * u);
        }

        private static void OutwardNormals()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var exterior = PackageExterior.For(Footprint(style));
                Faces(exterior.Shell(), (a, b, c) =>
                {
                    var n = Normal(a, b, c);
                    double x = (a.X + b.X + c.X) / 3;
                    double y = (a.Y + b.Y + c.Y) / 3;
                    double z = (a.Z + b.Z + c.Z) / 3 - exterior.ShellCentreZ;
                    Check(n.X * x + n.Y * y + n.Z * z > 0, "every closed-shell triangle faces away from package centre: " + style);
                });
            }
        }

        private static void NoInternalFaces()
        {
            foreach(var style in new[] {FootprintStyle.RadialBox, FootprintStyle.RadialCan, FootprintStyle.RadialDisc, FootprintStyle.AxialCan})
            {
                var exterior = PackageExterior.For(Footprint(style));
                var mesh = exterior.Shell();
                foreach(var point in mesh.Points)
                {
                    double normalized = Math.Max(Math.Abs(point.X) / exterior.Length,
                        Math.Max(Math.Abs(point.Y) / exterior.Width, Math.Abs(point.Z) / exterior.Height));
                    Check(normalized > .4, "outside vertices remain near package boundary rather than forming internal foil geometry");
                }
                Faces(mesh, (a, b, c) =>
                {
                    var n = Normal(a, b, c);
                    double d = Math.Abs(n.X * a.X + n.Y * a.Y + n.Z * a.Z);
                    Check(d > 0, "outside face never crosses central internal volume");
                });
            }
        }

        private static void CapCoverage()
        {
            foreach(var style in new[] {FootprintStyle.AxialCan, FootprintStyle.RadialCan, FootprintStyle.RadialDisc})
            {
                var mesh = PackageExterior.For(Footprint(style)).Shell(48);
                int flat = 0;
                Faces(mesh, (a, b, c) =>
                {
                    bool plane = style == FootprintStyle.AxialCan ? a.X == b.X && b.X == c.X
                        : style == FootprintStyle.RadialDisc ? a.Y == b.Y && b.Y == c.Y
                        : a.Z == b.Z && b.Z == c.Z;
                    if(plane) flat++;
                });
                Check(flat == 2 * (48 - 2), "closed can/disc includes full triangulated caps, not an open inspection end");
            }
        }

        private static void ConnectedSurface()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var mesh = PackageExterior.For(Footprint(style)).Shell(12);
                var visited = new System.Collections.Generic.HashSet<int> {0};
                bool added;
                do
                {
                    added = false;
                    for(int i = 0; i < mesh.Indices.Count; i += 3)
                    {
                        int a = mesh.Indices[i], b = mesh.Indices[i + 1], c = mesh.Indices[i + 2];
                        if(!visited.Contains(a) && !visited.Contains(b) && !visited.Contains(c)) continue;
                        added |= visited.Add(a);
                        added |= visited.Add(b);
                        added |= visited.Add(c);
                    }
                } while(added);
                Check(visited.Count == mesh.Points.Count, "outside shell has no detached internal parts or disconnected face islands");
            }
        }

        private static void SurfaceAreaBounds()
        {
            var exterior = PackageExterior.For(Footprint());
            double area = 0;
            Faces(exterior.Shell(), (a, b, c) => area += Math.Sqrt(AreaSquared(a, b, c)) * .5);
            double box = 2 * (exterior.Length * exterior.Width + exterior.Length * exterior.Height + exterior.Width * exterior.Height);
            Check(area > box * .8 && area < box, "molded exterior area stays near full envelope without interior layer multiplication");
        }

        private static void TranslationDoesNotExposeInterior()
        {
            var exterior = PackageExterior.For(Footprint(FootprintStyle.RadialDisc));
            var original = exterior.Shell();
            var moved = original.Transform(new Placement(.01, -.02, .03, .8));
            Check(moved.Indices.SequenceEqual(original.Indices), "drag transform cannot drop caps or expose inside surfaces");
            Check(moved.Points.Count == original.Points.Count, "drag transform cannot add hidden foil vertices");
            Closed(moved, "dragged closed ceramic package");
        }

        private static void CarrierIsSeparateClosedObject()
        {
            var exterior = PackageExterior.For(Footprint(FootprintStyle.SmdChipCarrier));
            var board = exterior.Carrier();
            var shell = exterior.Shell();
            Closed(board, "closed carrier board");
            Closed(shell, "closed physical chip");
            Check(board.Points.Count != shell.Points.Count, "carrier board is not confused with chip coating");
            Check(board.SignedVolume() > 0 && shell.SignedVolume() > 0, "carrier assembly has two finite exterior solids");
        }

        private static void TriangleBudget()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var mesh = PackageExterior.For(Footprint(style)).Shell(192);
                Check(mesh.Points.Count <= 768, "exterior mesh stays below bounded per-part vertex budget");
                Check(mesh.Indices.Count / 3 <= 1532, "exterior mesh stays below bounded per-part triangle budget");
                Check(mesh.Indices.All(i => i < 768), "no internal roll count can expand exterior index inventory");
            }
        }

        private static void ResolutionDoesNotChangeOutside()
        {
            var exterior = PackageExterior.For(Footprint(FootprintStyle.RadialCan));
            var low = exterior.Shell(12);
            var high = exterior.Shell(192);
            Relative(low.Points.Max(p => p.X), high.Points.Max(p => p.X), "resolution does not change declared outside x");
            Relative(low.Points.Max(p => p.Y), high.Points.Max(p => p.Y), "resolution does not change declared outside y");
            Relative(low.Points.Max(p => p.Z), high.Points.Max(p => p.Z), "resolution does not change declared outside z");
            Check(high.Points.Count > low.Points.Count, "resolution affects only visible faceting density");
        }

        private static void ExtremeAspectRatios()
        {
            foreach(var style in new[] {FootprintStyle.RadialCan, FootprintStyle.RadialDisc, FootprintStyle.RadialBox})
                foreach(var size in new[] {(L: .001, W: .002, H: .02), (L: .02, W: .001, H: .002), (L: .01, W: .02, H: .001)})
                {
                    var exterior = PackageExterior.For(Footprint(style, size.L, size.W, size.H));
                    Closed(exterior.Shell(12), "extreme aspect exterior " + style);
                    Bounds(exterior.Shell(12), size.L, size.W, size.H, 0, "extreme aspect SI dimensions");
                }
        }
    }
}
