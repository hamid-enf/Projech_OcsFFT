using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum PackageExteriorShape
    {
        MoldedBox,
        UprightCan,
        AxialCan,
        CoatedDisc,
        CarrierChip,
        CarrierCan
    }

    public readonly struct ExteriorPoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public ExteriorPoint(double x, double y, double z)
        {
            if(!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                throw new ArgumentException("Exterior point must be finite.");
            X = x;
            Y = y;
            Z = z;
        }
        public ExteriorPoint World(Placement pose)
        {
            if(!double.IsFinite(pose.X) || !double.IsFinite(pose.Y)
                || !double.IsFinite(pose.Z) || !double.IsFinite(pose.RotationRadians))
                throw new ArgumentException("Exterior transform requires a finite package pose.");
            double c = Math.Cos(pose.RotationRadians);
            double s = Math.Sin(pose.RotationRadians);
            return new ExteriorPoint(pose.X + X * c - Y * s,
                pose.Y + X * s + Y * c, pose.Z + Z);
        }
    }

    /// <summary>Closed cosmetic shell; not a new collision or constitutive model.</summary>
    public sealed class PackageExteriorMesh
    {
        public IReadOnlyList<ExteriorPoint> Points { get; }
        public IReadOnlyList<int> Indices { get; }
        internal PackageExteriorMesh(List<ExteriorPoint> points, List<int> indices)
        {
            Points = new ReadOnlyCollection<ExteriorPoint>(points.ToArray());
            Indices = new ReadOnlyCollection<int>(indices.ToArray());
        }
        public PackageExteriorMesh Transform(Placement pose)
        {
            var points = new List<ExteriorPoint>(Points.Count);
            foreach(var point in Points) points.Add(point.World(pose));
            return new PackageExteriorMesh(points, new List<int>(Indices));
        }
        public double SignedVolume()
        {
            double sum = 0;
            for(int i = 0; i < Indices.Count; i += 3)
            {
                var a = Points[Indices[i]];
                var b = Points[Indices[i + 1]];
                var c = Points[Indices[i + 2]];
                sum += a.X * (b.Y * c.Z - b.Z * c.Y)
                    + a.Y * (b.Z * c.X - b.X * c.Z)
                    + a.Z * (b.X * c.Y - b.Y * c.X);
            }
            return sum / 6;
        }
    }

    /// <summary>
    /// Exterior dimensions come only from the independent physical footprint.
    /// No foil, charge, dielectric, pore, model state or solver result is read.
    /// Electrical construction may change without exposing its internal mesh.
    /// </summary>
    public sealed class PackageExterior
    {
        public PartFootprint Footprint { get; }
        public PackageExteriorShape Shape { get; }
        public double Length => Footprint.BodyLengthM;
        public double Width => Footprint.BodyWidthM;
        public double Height => Footprint.BodyHeightM;
        public bool HasCarrier => Footprint.IsSmdCarrier;
        public double CarrierThickness => HasCarrier ? Height * .12 : 0;
        public double ShellCentreZ => HasCarrier ? CarrierThickness * .5 : 0;
        public double ShellLength => HasCarrier ? Length * .82 : Length;
        public double ShellWidth => HasCarrier ? Width * .82 : Width;
        public double ShellHeight => Height - CarrierThickness;
        public string Notice => "Closed exterior package only. Internal construction remains in the physical model; this cosmetic mesh does not change lead seating, clearance acceptance or connectivity.";

        private PackageExterior(PartFootprint footprint)
        {
            Footprint = footprint ?? throw new ArgumentNullException(nameof(footprint));
            switch(footprint.Style)
            {
                case FootprintStyle.Axial:
                case FootprintStyle.AxialCan:
                case FootprintStyle.FerriteRod:
                case FootprintStyle.AirSolenoid:
                    Shape = PackageExteriorShape.AxialCan;
                    break;
                case FootprintStyle.RadialDisc:
                    Shape = PackageExteriorShape.CoatedDisc;
                    break;
                case FootprintStyle.RadialCan:
                case FootprintStyle.RadialDrum:
                case FootprintStyle.CoinCan:
                case FootprintStyle.RadialFilmCylinder:
                    Shape = PackageExteriorShape.UprightCan;
                    break;
                case FootprintStyle.SmdCanCarrier:
                    Shape = PackageExteriorShape.CarrierCan;
                    break;
                case FootprintStyle.SmdChipCarrier:
                case FootprintStyle.SmdMoldedCarrier:
                case FootprintStyle.SmdShieldedCarrier:
                    Shape = PackageExteriorShape.CarrierChip;
                    break;
                default:
                    Shape = PackageExteriorShape.MoldedBox;
                    break;
            }
        }

        public static PackageExterior For(PartFootprint footprint)
        {
            return new PackageExterior(footprint);
        }

        public PackageExteriorMesh Shell(int segments = 48)
        {
            if(segments < 12 || segments > 192 || segments % 4 != 0)
                throw new ArgumentException("Exterior tessellation requires 12..192 segments in multiples of four.");
            switch(Shape)
            {
                case PackageExteriorShape.AxialCan:
                    return Ellipse(Length, Width, Height, 0, segments, 0);
                case PackageExteriorShape.CoatedDisc:
                    return Ellipse(Width, Height, Length, 0, segments, 1);
                case PackageExteriorShape.UprightCan:
                case PackageExteriorShape.CarrierCan:
                    return Ellipse(ShellHeight, ShellLength, ShellWidth, ShellCentreZ, segments, 2);
                default:
                    return BeveledBox(ShellLength, ShellWidth, ShellHeight, ShellCentreZ);
            }
        }

        public PackageExteriorMesh Carrier()
        {
            if(!HasCarrier) throw new InvalidOperationException("Native compatible leads do not require a cosmetic carrier.");
            return Box(Length, Width, CarrierThickness, -Height * .5 + CarrierThickness * .5);
        }

        public ExteriorPoint TopMark(double u, double v)
        {
            if(!double.IsFinite(u) || !double.IsFinite(v) || Math.Abs(u) > 1 || Math.Abs(v) > 1)
                throw new ArgumentException("Exterior marking coordinates must lie in the normalized face.");
            double epsilon = Math.Min(Height, Math.Min(Length, Width)) * .002;
            if(Shape == PackageExteriorShape.CoatedDisc)
                return new ExteriorPoint(u * Length * .32, -Width * .5 - epsilon, v * Height * .32);
            if(Shape == PackageExteriorShape.AxialCan)
            {
                double y = v * Width * .25;
                double z = Height * .5 * Math.Sqrt(Math.Max(0, 1 - 4 * y * y / (Width * Width)));
                return new ExteriorPoint(u * Length * .32, y, z + epsilon);
            }
            return new ExteriorPoint(u * ShellLength * .3, v * ShellWidth * .3,
                ShellCentreZ + ShellHeight * .5 + epsilon);
        }

        public static PackageExteriorMesh Box(double length, double width, double height, double centreZ)
        {
            RequireDimension(length);
            RequireDimension(width);
            RequireDimension(height);
            if(!double.IsFinite(centreZ)) throw new ArgumentException("Finite shell centre required.");
            var points = new List<ExteriorPoint>();
            foreach(int z in new[] {-1, 1})
            {
                points.Add(new ExteriorPoint(-length * .5, -width * .5, centreZ + z * height * .5));
                points.Add(new ExteriorPoint(length * .5, -width * .5, centreZ + z * height * .5));
                points.Add(new ExteriorPoint(length * .5, width * .5, centreZ + z * height * .5));
                points.Add(new ExteriorPoint(-length * .5, width * .5, centreZ + z * height * .5));
            }
            var indices = new List<int>();
            Quad(indices, 0, 3, 2, 1);
            Quad(indices, 4, 5, 6, 7);
            for(int i = 0; i < 4; i++) Quad(indices, i, (i + 1) % 4, (i + 1) % 4 + 4, i + 4);
            return new PackageExteriorMesh(points, indices);
        }

        private static void RequireDimension(double value)
        {
            if(!double.IsFinite(value) || value < 1e-12 || value > 10)
                throw new ArgumentException("Exterior dimensions must be finite physical metres within the supported 10 m envelope.");
        }

        private static PackageExteriorMesh BeveledBox(double length, double width, double height, double centreZ)
        {
            RequireDimension(length);
            RequireDimension(width);
            RequireDimension(height);
            double bevel = Math.Min(length, Math.Min(width, height)) * .08;
            var points = new List<ExteriorPoint>();
            var indices = new List<int>();
            for(int ring = 0; ring < 4; ring++)
            {
                double inset = ring == 0 || ring == 3 ? bevel : 0;
                double x = length * .5 - inset;
                double y = width * .5 - inset;
                double corner = bevel * .6;
                double z = ring == 0 ? -height * .5 : ring == 1 ? -height * .5 + bevel
                    : ring == 2 ? height * .5 - bevel : height * .5;
                points.Add(new ExteriorPoint(-x + corner, -y, z + centreZ));
                points.Add(new ExteriorPoint(x - corner, -y, z + centreZ));
                points.Add(new ExteriorPoint(x, -y + corner, z + centreZ));
                points.Add(new ExteriorPoint(x, y - corner, z + centreZ));
                points.Add(new ExteriorPoint(x - corner, y, z + centreZ));
                points.Add(new ExteriorPoint(-x + corner, y, z + centreZ));
                points.Add(new ExteriorPoint(-x, y - corner, z + centreZ));
                points.Add(new ExteriorPoint(-x, -y + corner, z + centreZ));
            }
            for(int ring = 0; ring < 3; ring++)
                for(int i = 0; i < 8; i++)
                    Quad(indices, ring * 8 + i, ring * 8 + (i + 1) % 8,
                        (ring + 1) * 8 + (i + 1) % 8, (ring + 1) * 8 + i);
            for(int i = 1; i < 7; i++)
            {
                Triangle(indices, 0, i + 1, i);
                Triangle(indices, 24, 24 + i, 25 + i);
            }
            return new PackageExteriorMesh(points, indices);
        }

        private static PackageExteriorMesh Ellipse(double axial, double diameterA, double diameterB,
            double centreZ, int segments, int axis)
        {
            RequireDimension(axial);
            RequireDimension(diameterA);
            RequireDimension(diameterB);
            var points = new List<ExteriorPoint>();
            var indices = new List<int>();
            double bevel = Math.Min(axial * .06, Math.Min(diameterA, diameterB) * .04);
            for(int ring = 0; ring < 4; ring++)
            {
                double z = ring == 0 ? -axial * .5 : ring == 1 ? -axial * .5 + bevel
                    : ring == 2 ? axial * .5 - bevel : axial * .5;
                double inset = ring == 0 || ring == 3 ? .04 : 0;
                for(int i = 0; i < segments; i++)
                {
                    double angle = i * 2 * Math.PI / segments;
                    double a = diameterA * .5 * (1 - inset) * Math.Cos(angle);
                    double b = diameterB * .5 * (1 - inset) * Math.Sin(angle);
                    points.Add(axis == 0 ? new ExteriorPoint(z, a, b)
                        : axis == 1 ? new ExteriorPoint(b, z, a)
                        : new ExteriorPoint(a, b, z + centreZ));
                }
            }
            for(int ring = 0; ring < 3; ring++)
                for(int i = 0; i < segments; i++)
                    Quad(indices, ring * segments + i, ring * segments + (i + 1) % segments,
                        (ring + 1) * segments + (i + 1) % segments, (ring + 1) * segments + i);
            for(int i = 1; i < segments - 1; i++)
            {
                Triangle(indices, 0, i + 1, i);
                Triangle(indices, segments * 3, segments * 3 + i, segments * 3 + i + 1);
            }
            return new PackageExteriorMesh(points, indices);
        }

        private static void Quad(List<int> indices, int a, int b, int c, int d)
        {
            Triangle(indices, a, b, c);
            Triangle(indices, a, c, d);
        }
        private static void Triangle(List<int> indices, int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }
    }
}
