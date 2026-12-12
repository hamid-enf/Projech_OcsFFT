using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        // Registered as a Windows App external case; never run by the agent.
        // Direct access through the partial avoids reflection and test-only
        // public primitive APIs. No LabScene3D instance/window is constructed.
        internal static void CheckPrimitiveOptimizationParity()
        {
            var centre = new Point3D(.12, -.07, .003);
            foreach (int rings in new[] { 3, 10, 18, 32 })
            {
                const double radius = .004;
                var mesh = Sphere(radius, rings, centre);
                bool same = mesh.IsFrozen && mesh.Positions.Count == (rings + 1) * rings * 2 &&
                    mesh.TriangleIndices.Count == rings * rings * 12;
                int index = 0;
                for (int i = 0; i <= rings; i++)
                {
                    double phi = Math.PI * i / rings;
                    for (int j = 0; j < rings * 2; j++)
                    {
                        double theta = Math.PI * j / rings;
                        var expected = new Point3D(centre.X + radius * Math.Sin(phi) * Math.Cos(theta),
                            centre.Y + radius * Math.Sin(phi) * Math.Sin(theta), centre.Z + radius * Math.Cos(phi));
                        same &= mesh.Positions[index++] == expected;
                    }
                }
                int stride = rings * 2, triangle = 0;
                for (int i = 0; i < rings; i++)
                    for (int j = 0; j < stride; j++)
                    {
                        int a = i * stride + j, b = i * stride + (j + 1) % stride;
                        int c = a + stride, d = b + stride;
                        foreach (int expected in new[] { a, c, b, b, c, d })
                            same &= mesh.TriangleIndices[triangle++] == expected;
                    }
                SelfTestHost.Check(same, "mesh optimization: cached sphere preserves every original coordinate, triangle and frozen state");
            }
            foreach (int segments in new[] { 6, 12, 32, 129 })
            {
                const double radius = .003, length = .02, rotation = .73;
                var axial = Cylinder(radius, length, segments, centre, rotation);
                var vertical = CylinderZ(radius, length, segments, centre);
                bool same = axial.IsFrozen && vertical.IsFrozen && axial.Positions.Count == 2 * segments + 2 &&
                    vertical.Positions.Count == 2 * segments + 2 && axial.TriangleIndices.Count == 12 * segments &&
                    vertical.TriangleIndices.Count == 12 * segments;
                double cos = Math.Cos(rotation), sin = Math.Sin(rotation), half = length / 2;
                for (int i = 0; i < segments; i++)
                {
                    double angle = 2.0 * Math.PI * i / segments;
                    double y = radius * Math.Cos(angle), z = radius * Math.Sin(angle);
                    same &= axial.Positions[2 * i] == new Point3D(centre.X - half * cos - y * sin,
                        centre.Y - half * sin + y * cos, centre.Z + z);
                    same &= axial.Positions[2 * i + 1] == new Point3D(centre.X + half * cos - y * sin,
                        centre.Y + half * sin + y * cos, centre.Z + z);
                    same &= vertical.Positions[2 * i] == new Point3D(centre.X + y, centre.Y + z, centre.Z - half);
                    same &= vertical.Positions[2 * i + 1] == new Point3D(centre.X + y, centre.Y + z, centre.Z + half);
                }
                SelfTestHost.Check(same, "mesh optimization: cached/uncached cylinder coordinates retain radius, pose, caps and topology size");
            }
            bool shellTopology = InstrumentShellTriangleIndices.IsFrozen && InstrumentShellTriangleIndices.Count == 84;
            int shellIndex = 0;
            for (int i = 1; i < 7; i++)
                foreach (int expected in new[] { 0, i + 1, i, 8, 8 + i, 8 + i + 1 })
                    shellTopology &= InstrumentShellTriangleIndices[shellIndex++] == expected;
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                foreach (int expected in new[] { i, j, 8 + j, i, 8 + j, 8 + i })
                    shellTopology &= InstrumentShellTriangleIndices[shellIndex++] == expected;
            }
            SelfTestHost.Check(shellTopology, "mesh optimization: shared instrument shell indices retain every original face and winding");
            var box = Box(centre, .01, .02, .03);
            var other = Box(new Point3D(), .02, .04, .06);
            SelfTestHost.Check(box.IsFrozen && other.IsFrozen && box.Positions.Count == 8 && box.TriangleIndices.Count == 36 &&
                ReferenceEquals(box.TriangleIndices, other.TriangleIndices) && box.TriangleIndices.IsFrozen,
                "mesh optimization: boxes share immutable triangle indices, not position-dependent geometry");
            var profile = new double[,] { { -.5, .5 }, { 0, 1 }, { .5, .5 } };
            var pose = new Enf.OcsFFT.Core.Lab.Domain.Placement(.1, -.2, .004, .73);
            foreach (bool axial in new[] { true, false })
            {
                var mesh = ProfileBody(pose, .02, .003, axial, profile);
                bool same = mesh.Positions.Count == 98 && mesh.TriangleIndices.Count == 576;
                for (int ring = 0; ring < 3; ring++)
                    for (int k = 0; k < 32; k++)
                    {
                        double angle = 2 * Math.PI * k / 32, along = profile[ring, 0] * .02;
                        double u = profile[ring, 1] * .003 * Math.Cos(angle), v = profile[ring, 1] * .003 * Math.Sin(angle);
                        double c = Math.Cos(pose.RotationRadians), s = Math.Sin(pose.RotationRadians);
                        var expected = axial ? new Point3D(pose.X + along * c - u * s, pose.Y + along * s + u * c, pose.Z + v) :
                            new Point3D(pose.X + u * c - v * s, pose.Y + u * s + v * c, pose.Z + along);
                        same &= mesh.Positions[ring * 32 + k] == expected;
                    }
                SelfTestHost.Check(same, "mesh optimization: hoisted body profile retains every axial/radial vertex and topology size");
            }
        }
    }
}
