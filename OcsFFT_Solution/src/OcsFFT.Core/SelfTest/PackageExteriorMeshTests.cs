using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.ExteriorMeshFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PackageExteriorMeshTests
    {
        public static void Run()
        {
            ShapeSelection();
            CompleteShells();
            ExactOutside();
            Tessellation();
            BoxVolume();
            CylinderVolume();
            BevelsStayInside();
            PositiveScale();
            NarrowPackages();
            CarrierOutside();
            CarrierSeparation();
            NoForcedCarrier();
            Determinism();
            DetachedMeshes();
            ImmutableLists();
            InvalidResolution();
            InvalidBox();
            NullFootprint();
            FinitePoints();
            NoticeBoundary();
        }

        private static void ShapeSelection()
        {
            Check(PackageExterior.For(Footprint(FootprintStyle.RadialDisc)).Shape == PackageExteriorShape.CoatedDisc, "ceramic outside is a coated disc");
            Check(PackageExterior.For(Footprint(FootprintStyle.RadialCan)).Shape == PackageExteriorShape.UprightCan, "radial electrolytic outside is a closed upright can");
            Check(PackageExterior.For(Footprint(FootprintStyle.AxialCan)).Shape == PackageExteriorShape.AxialCan, "axial can preserves physical axis");
            Check(PackageExterior.For(Footprint(FootprintStyle.Axial)).Shape == PackageExteriorShape.AxialCan, "axial coated passive preserves physical axis");
            Check(PackageExterior.For(Footprint(FootprintStyle.RadialBox)).Shape == PackageExteriorShape.MoldedBox, "film box outside is molded enclosure");
            Check(PackageExterior.For(Footprint(FootprintStyle.SmdChipCarrier)).Shape == PackageExteriorShape.CarrierChip, "chip keeps its original carrier style");
            Check(PackageExterior.For(Footprint(FootprintStyle.SmdCanCarrier)).Shape == PackageExteriorShape.CarrierCan, "carrier can keeps cylindrical enclosure");
            Check(PackageExterior.For(Footprint(FootprintStyle.SupercapModule)).Shape == PackageExteriorShape.MoldedBox, "module stays closed without exposing cells");
        }

        private static void CompleteShells()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var exterior = PackageExterior.For(Footprint(style));
                Closed(exterior.Shell(), "closed outside " + style);
                if(exterior.HasCarrier) Closed(exterior.Carrier(), "closed carrier " + style);
            }
        }

        private static void ExactOutside()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var exterior = PackageExterior.For(Footprint(style));
                Bounds(exterior.Shell(), exterior.ShellLength, exterior.ShellWidth,
                    exterior.ShellHeight, exterior.ShellCentreZ, "outside metres " + style);
            }
        }

        private static void Tessellation()
        {
            foreach(var style in new[] {FootprintStyle.AxialCan, FootprintStyle.RadialCan, FootprintStyle.RadialDisc})
            {
                var exterior = PackageExterior.For(Footprint(style));
                foreach(int count in new[] {12, 16, 32, 48, 96, 192})
                {
                    var mesh = exterior.Shell(count);
                    Check(mesh.Points.Count == count * 4, "cylinder retains four complete exterior rings");
                    Check(mesh.Indices.Count / 3 == 8 * count - 4, "closed cylinder face inventory includes both caps");
                    Closed(mesh, "resolution " + style + " " + count);
                    Bounds(mesh, exterior.Length, exterior.Width, exterior.Height, 0, "resolution has exact cardinal extrema");
                }
            }
        }

        private static void BoxVolume()
        {
            var mesh = PackageExterior.Box(.01, .02, .03, 0);
            Closed(mesh, "box topology");
            Relative(mesh.SignedVolume(), .01 * .02 * .03, "box exterior volume is actual cubic metres");
            Check(mesh.Points.Count == 8, "box uses one welded corner inventory");
            Check(mesh.Indices.Count == 36, "box has twelve outward triangles");
            var offset = PackageExterior.Box(.01, .02, .03, .04);
            Relative(offset.SignedVolume(), mesh.SignedVolume(), "shell volume is independent of centre height");
            Bounds(offset, .01, .02, .03, .04, "offset box bounds");
        }

        private static void CylinderVolume()
        {
            var exterior = PackageExterior.For(Footprint(FootprintStyle.RadialCan));
            double full = Math.PI * exterior.Length * exterior.Width * exterior.Height * .25;
            double previous = 0;
            foreach(int count in new[] {12, 24, 48, 96, 192})
            {
                double volume = exterior.Shell(count).SignedVolume();
                Check(volume > full * .85 && volume < full, "chamfered can remains inside full declared elliptical cylinder");
                Check(volume > previous, "finer can tessellation converges monotonically from inside");
                previous = volume;
            }
        }

        private static void BevelsStayInside()
        {
            var exterior = PackageExterior.For(Footprint());
            var mesh = exterior.Shell();
            Check(mesh.Points.Count == 32, "molded shell has four eight-corner rings");
            Check(mesh.SignedVolume() < exterior.Length * exterior.Width * exterior.Height, "cosmetic bevel cannot grow package volume");
            Check(mesh.SignedVolume() > exterior.Length * exterior.Width * exterior.Height * .8, "cosmetic bevel does not hollow the enclosure");
            Check(mesh.Points.Where(p => Math.Abs(p.Z) == exterior.Height * .5).All(p => Math.Abs(p.X) < exterior.Length * .5), "molded top and bottom rims inset from side extremum");
            Check(mesh.Points.Any(p => Math.Abs(p.X) == exterior.Length * .5), "molded side retains declared outer length");
        }

        private static void PositiveScale()
        {
            foreach(double scale in new[] {.1, 1.0, 10})
            {
                var a = PackageExterior.For(Footprint(FootprintStyle.RadialCan));
                var b = PackageExterior.For(Footprint(FootprintStyle.RadialCan, a.Length * scale, a.Width * scale, a.Height * scale));
                Relative(b.Shell().SignedVolume(), a.Shell().SignedVolume() * scale * scale * scale, "shell uses cubic SI scale rather than normalized display size");
                Bounds(b.Shell(), b.Length, b.Width, b.Height, 0, "scaled package exact outside");
            }
        }

        private static void NarrowPackages()
        {
            foreach(var style in new[] {FootprintStyle.RadialBox, FootprintStyle.RadialDisc, FootprintStyle.AxialCan})
            {
                var exterior = PackageExterior.For(Footprint(style, .006, .0002, .012));
                Closed(exterior.Shell(), "narrow shell " + style);
                Bounds(exterior.Shell(), .006, .0002, .012, 0, "narrow package aspect ratio");
                Check(exterior.Shell().SignedVolume() > 0, "thin closed outside never degenerates to inspection plane");
            }
        }

        private static void CarrierOutside()
        {
            foreach(var style in new[] {FootprintStyle.SmdChipCarrier, FootprintStyle.SmdCanCarrier, FootprintStyle.SmdMoldedCarrier, FootprintStyle.SmdShieldedCarrier})
            {
                var exterior = PackageExterior.For(Footprint(style));
                Check(exterior.HasCarrier, "carrier style remains explicit");
                Relative(exterior.CarrierThickness, exterior.Height * .12, "carrier thickness stays inside declared outside");
                Bounds(exterior.Carrier(), exterior.Length, exterior.Width, exterior.CarrierThickness,
                    -exterior.Height * .5 + exterior.CarrierThickness * .5, "carrier independent board");
                Closed(exterior.Carrier(), "carrier board enclosure");
            }
        }

        private static void CarrierSeparation()
        {
            var exterior = PackageExterior.For(Footprint(FootprintStyle.SmdCanCarrier));
            var body = exterior.Shell();
            var board = exterior.Carrier();
            Relative(board.Points.Max(p => p.Z), body.Points.Min(p => p.Z), "carrier top and shell bottom share one support plane");
            Check(body.Points.Max(p => p.X) < board.Points.Max(p => p.X), "carrier edge remains visible around package");
            Check(body.Points.Max(p => p.Y) < board.Points.Max(p => p.Y), "carrier lateral ledge remains visible");
            Relative(body.Points.Max(p => p.Z), exterior.Height * .5, "carrier assembly does not raise top beyond independent envelope");
        }

        private static void NoForcedCarrier()
        {
            foreach(var style in new[] {FootprintStyle.RadialDisc, FootprintStyle.RadialCan, FootprintStyle.AxialCan, FootprintStyle.RadialBox})
            {
                var exterior = PackageExterior.For(Footprint(style));
                Check(!exterior.HasCarrier && exterior.CarrierThickness == 0, "native outside never adds an adapter to compatible leads");
                SelfTestHost.CheckThrows<InvalidOperationException>(() => exterior.Carrier(), "native exterior refuses an undeclared carrier mesh");
            }
        }

        private static void Determinism()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var footprint = Footprint(style);
                Same(PackageExterior.For(footprint).Shell(), PackageExterior.For(footprint).Shell(), "deterministic exterior " + style);
            }
        }

        private static void DetachedMeshes()
        {
            var exterior = PackageExterior.For(Footprint());
            var first = exterior.Shell();
            var second = exterior.Shell();
            Check(!ReferenceEquals(first, second), "exterior calls return independent mesh descriptors");
            Check(!ReferenceEquals(first.Points, second.Points), "exterior calls do not expose shared mutable vertex lists");
            Check(!ReferenceEquals(first.Indices, second.Indices), "exterior calls do not expose shared mutable triangle lists");
            Same(first, second, "independent calls preserve stable shape");
        }

        private static void ImmutableLists()
        {
            var mesh = PackageExterior.For(Footprint()).Shell();
            var points = (IList<ExteriorPoint>)mesh.Points;
            var indices = (IList<int>)mesh.Indices;
            SelfTestHost.CheckThrows<NotSupportedException>(() => points[0] = new ExteriorPoint(0, 0, 0), "exterior vertices cannot be overwritten");
            SelfTestHost.CheckThrows<NotSupportedException>(() => indices[0] = 3, "exterior indices cannot be overwritten");
            SelfTestHost.CheckThrows<NotSupportedException>(() => points.Clear(), "exterior vertices cannot be erased");
            SelfTestHost.CheckThrows<NotSupportedException>(() => indices.Clear(), "exterior indices cannot be erased");
        }

        private static void InvalidResolution()
        {
            var exterior = PackageExterior.For(Footprint());
            foreach(int invalid in new[] {int.MinValue, -1, 0, 4, 11, 13, 191, 193, int.MaxValue})
                Reject(() => exterior.Shell(invalid), "unbounded or incompatible shell tessellation refused");
        }

        private static void InvalidBox()
        {
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 0, 1e-14, 11})
            {
                Reject(() => PackageExterior.Box(invalid, .01, .01, 0), "box requires finite supported outside length");
                Reject(() => PackageExterior.Box(.01, invalid, .01, 0), "box requires finite supported outside width");
                Reject(() => PackageExterior.Box(.01, .01, invalid, 0), "box requires finite supported outside height");
            }
            Reject(() => PackageExterior.Box(.01, .01, .01, double.NaN), "box requires finite centre height");
        }

        private static void NullFootprint()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => PackageExterior.For(null), "outside requires actual independent footprint");
        }

        private static void FinitePoints()
        {
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity})
            {
                Reject(() => new ExteriorPoint(invalid, 0, 0), "outside vertex x must be finite");
                Reject(() => new ExteriorPoint(0, invalid, 0), "outside vertex y must be finite");
                Reject(() => new ExteriorPoint(0, 0, invalid), "outside vertex z must be finite");
            }
        }

        private static void NoticeBoundary()
        {
            var exterior = PackageExterior.For(Footprint());
            Check(exterior.Notice.Contains("Closed exterior"), "outside descriptor explicitly excludes cutaways");
            Check(exterior.Notice.Contains("physical model"), "outside descriptor preserves separation from internal physics");
            Check(exterior.Notice.Contains("seating") && exterior.Notice.Contains("connectivity"), "outside descriptor does not claim new insertion or electrical evidence");
        }
    }
}
