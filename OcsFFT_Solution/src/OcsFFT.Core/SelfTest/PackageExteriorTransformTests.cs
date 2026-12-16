using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.ExteriorMeshFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PackageExteriorTransformTests
    {
        public static void Run()
        {
            Identity();
            Translation();
            QuarterTurn();
            ArbitraryTurn();
            InverseRoundTrip();
            TransformedVolume();
            ImmutableTransform();
            FaceMarks();
            DiscMarks();
            AxialMarks();
            CarrierMarks();
            InvalidMarks();
            InvalidPose();
            TransformOverflow();
            NoDisplayNormalization();
        }

        private static void Identity()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var mesh = PackageExterior.For(Footprint(style)).Shell();
                Same(mesh, mesh.Transform(new Placement()), "identity exterior transform " + style);
            }
        }

        private static void Translation()
        {
            var mesh = PackageExterior.For(Footprint()).Shell();
            var moved = mesh.Transform(new Placement(.2, -.1, .03, 0));
            for(int i = 0; i < mesh.Points.Count; i++)
            {
                Near(moved.Points[i].X, mesh.Points[i].X + .2, "shell translation x");
                Near(moved.Points[i].Y, mesh.Points[i].Y - .1, "shell translation y");
                Near(moved.Points[i].Z, mesh.Points[i].Z + .03, "shell translation z");
            }
            Check(mesh.Indices.SequenceEqual(moved.Indices), "translation cannot alter exterior triangle topology");
        }

        private static void QuarterTurn()
        {
            var point = new ExteriorPoint(.004, -.002, .003);
            var rotated = point.World(new Placement(0, 0, 0, Math.PI / 2));
            Near(rotated.X, .002, "quarter-turn local y maps to negative world x");
            Near(rotated.Y, .004, "quarter-turn local x maps to world y");
            Near(rotated.Z, .003, "package heading leaves height invariant");
            var mesh = PackageExterior.For(Footprint()).Shell().Transform(new Placement(0, 0, 0, Math.PI / 2));
            Bounds(mesh, .004, .008, .01, 0, "quarter-turn swaps world length and width");
        }

        private static void ArbitraryTurn()
        {
            var p = new ExteriorPoint(.004, .003, -.002);
            foreach(double angle in new[] {-.7, .2, 1.1, 2.9, 6.7})
            {
                var world = p.World(new Placement(.1, -.2, .03, angle));
                Near(world.X, .1 + p.X * Math.Cos(angle) - p.Y * Math.Sin(angle), "outside arbitrary heading x");
                Near(world.Y, -.2 + p.X * Math.Sin(angle) + p.Y * Math.Cos(angle), "outside arbitrary heading y");
                Near(world.Z, .028, "outside arbitrary heading z");
                Near(Math.Pow(world.X - .1, 2) + Math.Pow(world.Y + .2, 2), p.X * p.X + p.Y * p.Y, "heading preserves metric radial distance");
            }
        }

        private static void InverseRoundTrip()
        {
            var mesh = PackageExterior.For(Footprint(FootprintStyle.RadialDisc)).Shell();
            double angle = .83;
            var pose = new Placement(.1, -.12, .025, angle);
            var moved = mesh.Transform(pose);
            for(int i = 0; i < mesh.Points.Count; i++)
            {
                var point = moved.Points[i];
                double x = point.X - pose.X;
                double y = point.Y - pose.Y;
                Near(x * Math.Cos(angle) + y * Math.Sin(angle), mesh.Points[i].X, "inverse world transform reconstructs local exterior x");
                Near(-x * Math.Sin(angle) + y * Math.Cos(angle), mesh.Points[i].Y, "inverse world transform reconstructs local exterior y");
                Near(point.Z - pose.Z, mesh.Points[i].Z, "inverse world transform reconstructs local exterior z");
            }
        }

        private static void TransformedVolume()
        {
            foreach(var style in new[] {FootprintStyle.RadialDisc, FootprintStyle.RadialBox, FootprintStyle.AxialCan, FootprintStyle.SmdCanCarrier})
            {
                var mesh = PackageExterior.For(Footprint(style)).Shell();
                var rotated = mesh.Transform(new Placement(0, 0, 0, .7));
                Relative(rotated.SignedVolume(), mesh.SignedVolume(), "rotation preserves signed outside volume");
                var moved = mesh.Transform(new Placement(.02, -.01, .03, .7));
                Check(Math.Abs(moved.SignedVolume() - mesh.SignedVolume()) < mesh.SignedVolume() * 1e-7, "rigid translated exterior preserves cubic metres within cancellation tolerance");
            }
        }

        private static void ImmutableTransform()
        {
            var exterior = PackageExterior.For(Footprint());
            var original = exterior.Shell();
            var expected = exterior.Shell();
            original.Transform(new Placement(.2, .1, .03, .9));
            Same(original, expected, "world transform never changes local package source");
            Same(exterior.Shell(), expected, "world transform never changes next local shell build");
        }

        private static void FaceMarks()
        {
            var exterior = PackageExterior.For(Footprint());
            foreach(double u in new[] {-1.0, -.5, 0, .5, 1})
                foreach(double v in new[] {-1.0, 0, 1})
                {
                    var p = exterior.TopMark(u, v);
                    Check(Math.Abs(p.X) < exterior.Length * .5, "molded ink remains inside outside face length");
                    Check(Math.Abs(p.Y) < exterior.Width * .5, "molded ink remains inside outside face width");
                    Check(p.Z > exterior.Height * .5 && p.Z < exterior.Height * .51, "molded ink floats only a small amount outside closed lid");
                }
        }

        private static void DiscMarks()
        {
            var exterior = PackageExterior.For(Footprint(FootprintStyle.RadialDisc));
            foreach(double u in new[] {-1.0, 0, 1})
                foreach(double v in new[] {-1.0, 0, 1})
                {
                    var p = exterior.TopMark(u, v);
                    double radius = Math.Pow(2 * p.X / exterior.Length, 2) + Math.Pow(2 * p.Z / exterior.Height, 2);
                    Check(radius < 1, "disc ink remains inside coated face ellipse");
                    Check(p.Y < -exterior.Width * .5, "disc ink sits outside front face, not in internal dielectric stack");
                }
        }

        private static void AxialMarks()
        {
            var exterior = PackageExterior.For(Footprint(FootprintStyle.AxialCan));
            foreach(double v in new[] {-1.0, -.5, 0, .5, 1})
            {
                var p = exterior.TopMark(.5, v);
                double ellipse = Math.Pow(2 * p.Y / exterior.Width, 2) + Math.Pow(2 * p.Z / exterior.Height, 2);
                Check(ellipse > 1 && ellipse < 1.03, "axial ink follows outside curved surface without entering can");
                Check(p.X > 0 && p.X < exterior.Length * .5, "axial ink remains between closed end caps");
            }
        }

        private static void CarrierMarks()
        {
            foreach(var style in new[] {FootprintStyle.SmdChipCarrier, FootprintStyle.SmdCanCarrier})
            {
                var exterior = PackageExterior.For(Footprint(style));
                var p = exterior.TopMark(1, 1);
                Check(p.Z > exterior.ShellCentreZ + exterior.ShellHeight * .5, "carrier ink is on part top, not buried in carrier board");
                Check(p.X < exterior.ShellLength * .5 && p.Y < exterior.ShellWidth * .5, "carrier ink remains on smaller physical part");
            }
        }

        private static void InvalidMarks()
        {
            var exterior = PackageExterior.For(Footprint());
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1.01, 1.01})
            {
                Reject(() => exterior.TopMark(invalid, 0), "outside ink refuses invalid normalized horizontal coordinate");
                Reject(() => exterior.TopMark(0, invalid), "outside ink refuses invalid normalized vertical coordinate");
            }
        }

        private static void InvalidPose()
        {
            var mesh = PackageExterior.For(Footprint()).Shell();
            var invalid = new Placement();
            invalid.X = double.NaN;
            Reject(() => mesh.Transform(invalid), "shell transform refuses nonfinite position");
            invalid = new Placement();
            invalid.RotationRadians = double.PositiveInfinity;
            Reject(() => mesh.Transform(invalid), "shell transform refuses nonfinite heading");
        }

        private static void TransformOverflow()
        {
            var point = new ExteriorPoint(double.MaxValue, double.MaxValue, 0);
            Reject(() => point.World(new Placement(double.MaxValue, 0, 0, 0)), "world transform cannot produce infinite exterior vertex");
        }

        private static void NoDisplayNormalization()
        {
            var small = PackageExterior.For(Footprint(FootprintStyle.RadialDisc, .004, .001, .004));
            var large = PackageExterior.For(Footprint(FootprintStyle.RadialDisc, .008, .002, .008));
            Relative(large.Shell().SignedVolume(), small.Shell().SignedVolume() * 8, "larger outside package is not normalized to same render volume");
            Check(large.Shell().Points.Max(p => p.X) == small.Shell().Points.Max(p => p.X) * 2, "outside length keeps actual physical ratio");
            Check(large.Shell().Points.Max(p => p.Y) == small.Shell().Points.Max(p => p.Y) * 2, "outside width keeps actual physical ratio");
            Check(large.Shell().Points.Max(p => p.Z) == small.Shell().Points.Max(p => p.Z) * 2, "outside height keeps actual physical ratio");
        }
    }
}
