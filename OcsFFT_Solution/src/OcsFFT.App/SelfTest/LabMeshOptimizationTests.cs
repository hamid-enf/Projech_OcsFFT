using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private static void CheckContactRingParity()
        {
            foreach (var point in new[] { new Point3D(), new Point3D(.03,-.02,.004) })
            {
                const double inner=.00072, outer=.00099;
                var actual=ContactRingGeometry(point,inner,outer);
                var expected=new MeshGeometry3D();
                for(int i=0;i<32;i++)
                {
                    double a=2*Math.PI*i/32,b=2*Math.PI*(i+1)/32;
                    Face(expected,
                        new Point3D(point.X+inner*Math.Cos(a),point.Y+inner*Math.Sin(a),point.Z+0.00012),
                        new Point3D(point.X+outer*Math.Cos(a),point.Y+outer*Math.Sin(a),point.Z+0.00012),
                        new Point3D(point.X+outer*Math.Cos(b),point.Y+outer*Math.Sin(b),point.Z+0.00012),
                        new Point3D(point.X+inner*Math.Cos(b),point.Y+inner*Math.Sin(b),point.Z+0.00012));
                }
                bool same=actual.IsFrozen&&actual.Positions.Count==expected.Positions.Count&&actual.TriangleIndices.Count==expected.TriangleIndices.Count;
                for(int i=0;same&&i<actual.Positions.Count;i++) same&=actual.Positions[i]==expected.Positions[i];
                for(int i=0;same&&i<actual.TriangleIndices.Count;i++) same&=actual.TriangleIndices[i]==expected.TriangleIndices[i];
                SelfTestHost.Check(same,"cached contact ring: original coordinates/winding including independently evaluated closing angle retained");
            }
        }
        private static void CheckSupplyReadoutReuse()
        {
            var model = new GeometryModel3D();
            string key = null;
            bool changed = UpdateSupplyReadout(model, ref key, "CH 1\n1.000 V", 0);
            var first = model.Material;
            bool unchanged = !UpdateSupplyReadout(model, ref key, new string("CH 1\n1.000 V".ToCharArray()), 0);
            bool same = changed && unchanged && ReferenceEquals(first, model.Material) && ReferenceEquals(first, model.BackMaterial) && first.IsFrozen;
            changed = UpdateSupplyReadout(model, ref key, "CH 1\nTRIP", 0);
            same &= changed && !ReferenceEquals(first, model.Material) && ReferenceEquals(model.Material, model.BackMaterial);
            var replacement = new GeometryModel3D();
            key = null;
            same &= UpdateSupplyReadout(replacement, ref key, "CH 1\nTRIP", 0) && replacement.Material.IsFrozen;
            SelfTestHost.Check(same, "supply readout: unchanged displayed text skips drawing/material rebuild; changed text and new model refresh both faces");
        }
        private static void CheckBoardApertureParity()
        {
            var actual = new MeshGeometry3D();
            var expected = new MeshGeometry3D();
            foreach (double x in new[] { -.051, 0.0, .051 })
                foreach (double y in new[] { -.021, .021 })
                    foreach (double radius in new[] { .0002, .0006, .001 })
                    {
                        double inner = radius * .68, z = -.00085 * .5;
                        AddHoleBevel(actual, x, y, radius, inner, z);
                        var outer = new[] { new Point3D(x-radius,y-radius,0),new Point3D(x+radius,y-radius,0),
                            new Point3D(x+radius,y+radius,0),new Point3D(x-radius,y+radius,0) };
                        var inside = new[] { new Point3D(x-inner,y-inner,z),new Point3D(x+inner,y-inner,z),
                            new Point3D(x+inner,y+inner,z),new Point3D(x-inner,y+inner,z) };
                        for (int side = 0; side < 4; side++)
                            Face(expected,outer[side],outer[(side+1)%4],inside[(side+1)%4],inside[side]);
                    }
            bool same = actual.Positions.Count == expected.Positions.Count &&
                actual.TriangleIndices.Count == expected.TriangleIndices.Count;
            for (int i = 0; same && i < actual.Positions.Count; i++) same &= actual.Positions[i] == expected.Positions[i];
            for (int i = 0; same && i < actual.TriangleIndices.Count; i++) same &= actual.TriangleIndices[i] == expected.TriangleIndices[i];
            SelfTestHost.Check(same, "board aperture allocation optimization: original bevel coordinates, face order and winding retained exactly");
        }
        // Registered as a Windows App external case; never run by the agent.
        // Direct access through the partial avoids reflection and test-only
        // public primitive APIs. No LabScene3D instance/window is constructed.
        internal static void CheckPrimitiveOptimizationParity()
        {
            SelfTestHost.Check(Math.Sin(FrontWorkbenchYawDegrees*Math.PI/180)<0,
                "default workbench framing: elevated isometric camera stays on negative-Y instrument front side");
            foreach(double aspect in new[]{.046/.029,.047/.022,.196/.008})
            {
                var material=(System.Windows.Media.Media3D.EmissiveMaterial)InstrumentReadoutMaterial("CH 1  ON\n5.000 V\n0.0001 A\nSET 5.00 V\nLIM 0.1 A",System.Windows.Media.Colors.Cyan,16,aspect);
                var brush=(System.Windows.Media.DrawingBrush)material.Brush;
                var bounds=brush.Drawing.Bounds;
                SelfTestHost.Check(material.IsFrozen&&brush.IsFrozen&&Math.Abs(bounds.Width/bounds.Height-aspect)<1e-10,
                    "instrument readout: frozen vector artwork matches physical panel aspect instead of stretching fixed canvas");
            }
            CheckBoardApertureParity();
            CheckSupplyReadoutReuse();
            CheckContactRingParity();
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
