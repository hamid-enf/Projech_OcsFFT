using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum IcArtworkRole
    {
        Die,
        Passivation,
        BondPad,
        Interconnect,
        InputStage,
        GainStage,
        OutputStage,
        Compensation,
        Index,
        Legend
    }

    public readonly struct IcArtworkBox
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public IcArtworkRole Role { get; }

        public IcArtworkBox(double x, double y, double z, double length,
            double width, double height, IcArtworkRole role)
        {
            RequireFinite(x, nameof(x));
            RequireFinite(y, nameof(y));
            RequireFinite(z, nameof(z));
            RequirePositive(length, nameof(length));
            RequirePositive(width, nameof(width));
            RequirePositive(height, nameof(height));
            if(!Enum.IsDefined(typeof(IcArtworkRole), role))
                throw new ArgumentException("Known artwork material role required.");
            X = x;
            Y = y;
            Z = z;
            Length = length;
            Width = width;
            Height = height;
            Role = role;
        }

        private static void RequireFinite(double value, string name)
        {
            if(!double.IsFinite(value)) throw new ArgumentOutOfRangeException(name);
        }

        private static void RequirePositive(double value, string name)
        {
            if(!double.IsFinite(value) || value <= 0)
                throw new ArgumentOutOfRangeException(name);
        }
    }

    public readonly struct IcArtworkLine
    {
        public IsolatedPackagePoint Start { get; }
        public IsolatedPackagePoint End { get; }
        public double Radius { get; }
        public IcArtworkRole Role { get; }

        public IcArtworkLine(IsolatedPackagePoint start, IsolatedPackagePoint end,
            double radius, IcArtworkRole role)
        {
            if(!double.IsFinite(radius) || radius <= 0)
                throw new ArgumentOutOfRangeException(nameof(radius));
            if(!Enum.IsDefined(typeof(IcArtworkRole), role))
                throw new ArgumentException("Known artwork material role required.");
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double dz = end.Z - start.Z;
            if(!double.IsFinite(dx) || !double.IsFinite(dy) || !double.IsFinite(dz)
                || dx * dx + dy * dy + dz * dz < 1e-24)
                throw new ArgumentException("Representable nonzero artwork line required.");
            Start = start;
            End = end;
            Radius = radius;
            Role = role;
        }
    }

    public sealed class EducationalIcArtwork
    {
        public const string Scope = "Illustrative functional artwork, not manufacturer die layout, CAD or electrical geometry. No solver terminals are created.";
        public IReadOnlyList<IcArtworkBox> Boxes { get; }
        public IReadOnlyList<IcArtworkLine> Lines { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public int Channels { get; }

        private EducationalIcArtwork(double length, double width, double height,
            int channels, List<IcArtworkBox> boxes, List<IcArtworkLine> lines)
        {
            Length = length;
            Width = width;
            Height = height;
            Channels = channels;
            Boxes = new ReadOnlyCollection<IcArtworkBox>(boxes.ToArray());
            Lines = new ReadOnlyCollection<IcArtworkLine>(lines.ToArray());
        }

        public static EducationalIcArtwork Amplifier(double length, double width,
            double height, int channels = 1)
        {
            RequireDimension(length, nameof(length));
            RequireDimension(width, nameof(width));
            RequireDimension(height, nameof(height));
            if(channels < 1 || channels > 4)
                throw new ArgumentOutOfRangeException(nameof(channels));
            var boxes = new List<IcArtworkBox>();
            var lines = new List<IcArtworkLine>();
            void Box(double x, double y, double z, double l, double w, double h,
                IcArtworkRole role)
            {
                boxes.Add(new IcArtworkBox(x * length, y * width, z * height,
                    l * length, w * width, h * height, role));
            }
            void Line(double x1, double y1, double x2, double y2,
                double z, IcArtworkRole role)
            {
                lines.Add(new IcArtworkLine(
                    new IsolatedPackagePoint(x1 * length, y1 * width, z * height),
                    new IsolatedPackagePoint(x2 * length, y2 * width, z * height),
                    Math.Min(height, Math.Min(length, width)) * .0025, role));
            }
            Box(0, 0, -.09, .70, .68, .10, IcArtworkRole.Die);
            Box(0, 0, -.025, .66, .64, .025, IcArtworkRole.Passivation);
            // A narrow longitudinal power bus leaves all channel outlines
            // distinct, including the compact four-channel educational view.
            Line(-.29, -.27, .29, -.27, .035, IcArtworkRole.Interconnect);
            Line(-.29, .27, .29, .27, .035, IcArtworkRole.Interconnect);
            for(int channel = 0; channel < channels; channel++)
            {
                double centre = (channel - (channels - 1) * .5) * .56 / channels;
                double span = .49 / channels;
                double input = centre - span * .32;
                double gain = centre;
                double output = centre + span * .32;
                Box(input, -.075, .025, span * .17, .11, .035, IcArtworkRole.InputStage);
                Box(input, .075, .025, span * .17, .11, .035, IcArtworkRole.InputStage);
                Box(gain, 0, .025, span * .18, .19, .035, IcArtworkRole.GainStage);
                Box(output, -.055, .025, span * .19, .07, .035, IcArtworkRole.OutputStage);
                Box(output, .055, .025, span * .19, .07, .035, IcArtworkRole.OutputStage);
                // Compensation plates and a visible isolation gap communicate
                // a capacitor symbol without asserting transistor dimensions.
                Box(gain - span * .055, .165, .035, span * .055, .055, .018, IcArtworkRole.Compensation);
                Box(gain + span * .055, .165, .035, span * .055, .055, .018, IcArtworkRole.Compensation);
                Line(input + span * .085, -.075, gain - span * .09, -.045,
                    .055, IcArtworkRole.Interconnect);
                Line(input + span * .085, .075, gain - span * .09, .045,
                    .055, IcArtworkRole.Interconnect);
                Line(gain + span * .09, 0, output - span * .095, 0,
                    .055, IcArtworkRole.Interconnect);
                Line(output, -.09, output, -.27, .055, IcArtworkRole.Interconnect);
                Line(output, .09, output, .27, .055, IcArtworkRole.Interconnect);
                for(int pad = 0; pad < 3; pad++)
                {
                    double x = centre + (pad - 1) * span * .30;
                    Box(x, -.29, .025, span * .10, .045, .03, IcArtworkRole.BondPad);
                    Box(x, .29, .025, span * .10, .045, .03, IcArtworkRole.BondPad);
                }
            }
            Box(-.29, -.22, .04, .035, .035, .02, IcArtworkRole.Index);
            return new EducationalIcArtwork(length, width, height, channels, boxes, lines);
        }

        private static void RequireDimension(double value, string name)
        {
            if(!double.IsFinite(value) || value < 1e-6 || value > 1)
                throw new ArgumentOutOfRangeException(name, "Artwork dimensions must be finite 1 micrometre..1 metre values.");
        }

        public bool IsContained()
        {
            // Includes stroke thickness, not only line centrelines.
            foreach(var box in Boxes)
            {
                if(Math.Abs(box.X) + box.Length * .5 > Length * .5
                    || Math.Abs(box.Y) + box.Width * .5 > Width * .5
                    || Math.Abs(box.Z) + box.Height * .5 > Height * .5)
                    return false;
            }
            foreach(var line in Lines)
            {
                foreach(var point in new[] {line.Start, line.End})
                {
                    if(Math.Abs(point.X) + line.Radius > Length * .5
                        || Math.Abs(point.Y) + line.Radius > Width * .5
                        || Math.Abs(point.Z) + line.Radius > Height * .5)
                        return false;
                }
            }
            return true;
        }
    }
}
