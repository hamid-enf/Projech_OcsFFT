using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>Functional cutaway artwork; never used for collision or seating.</summary>
    internal static class EducationalIcArtworkVisual
    {
        internal static Model3DGroup Create(double length, double width,
            double height, int channels)
        {
            var plan = EducationalIcArtwork.Amplifier(length, width, height, channels);
            var group = new Model3DGroup();
            var materials = Materials();
            foreach(var box in plan.Boxes)
            {
                PotentiometerVisual.Add(group, PotentiometerVisual.Box(
                    box.X, box.Y, box.Z, box.Length, box.Width, box.Height), materials[box.Role]);
            }
            foreach(var line in plan.Lines)
            {
                Rod(group, new Point3D(line.Start.X, line.Start.Y, line.Start.Z),
                    new Point3D(line.End.X, line.End.Y, line.End.Z),
                    line.Radius, materials[line.Role]);
            }
            return group;
        }

        private static Dictionary<IcArtworkRole, Material> Materials()
        {
            Material Color(byte r, byte g, byte b)
                => PotentiometerVisual.Material(System.Windows.Media.Color.FromRgb(r, g, b));
            return new Dictionary<IcArtworkRole, Material>
            {
                [IcArtworkRole.Die] = Color(43, 60, 79),
                [IcArtworkRole.Passivation] = Color(62, 88, 114),
                [IcArtworkRole.BondPad] = Color(218, 186, 103),
                [IcArtworkRole.Interconnect] = Color(203, 161, 75),
                [IcArtworkRole.InputStage] = Color(80, 168, 187),
                [IcArtworkRole.GainStage] = Color(104, 144, 201),
                [IcArtworkRole.OutputStage] = Color(193, 120, 85),
                [IcArtworkRole.Compensation] = Color(187, 173, 207),
                [IcArtworkRole.Index] = Color(242, 218, 141),
                [IcArtworkRole.Legend] = Color(213, 220, 228)
            };
        }

        private static void Rod(Model3DGroup group, Point3D start, Point3D end,
            double radius, Material material)
        {
            var direction = end - start;
            double length = direction.Length;
            if(length <= 1e-12) return;
            direction.Normalize();
            var rod = new Model3DGroup();
            PotentiometerVisual.Add(rod, PotentiometerVisual.Cylinder(
                0, 0, 0, radius, length, 10), material);
            var transform = new Transform3DGroup();
            var axis = Vector3D.CrossProduct(new Vector3D(0, 0, 1), direction);
            if(axis.Length > 1e-12)
            {
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(
                    axis, Math.Acos(Math.Clamp(direction.Z, -1, 1)) * 180 / Math.PI)));
            }
            else if(direction.Z < 0)
            {
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(
                    new Vector3D(1, 0, 0), 180)));
            }
            transform.Children.Add(new TranslateTransform3D(
                (start.X + end.X) * .5, (start.Y + end.Y) * .5, (start.Z + end.Z) * .5));
            rod.Transform = transform;
            group.Children.Add(rod);
        }
    }
}
