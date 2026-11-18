// =====================================================================
// ENF OcsFFT — App / Robotics / RoboticsMesh3DBuilder.cs
// ---------------------------------------------------------------------
// High-Fidelity Procedural 3D Mesh, PBR-Style Material, Studio Lighting,
// Floor Projection Shadow, Parallel Gripper & Human Operator Builder for
// WPF Viewport3D (Zero external NuGet, C# 7.3 / net472 + net10.0).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Robotics;

namespace Enf.OcsFFT.App.Robotics
{
    internal static class RoboticsMesh3DBuilder
    {
        public static void AddStudioLighting(Model3DGroup grp, Point3D workLightPos)
        {
            grp.Children.Add(new AmbientLight(Color.FromRgb(64, 74, 92)));
            grp.Children.Add(new DirectionalLight(Color.FromRgb(255, 248, 238), new Vector3D(-0.45, 0.55, -1.0)));
            grp.Children.Add(new DirectionalLight(Color.FromRgb(110, 155, 220), new Vector3D(0.75, -0.45, -0.45)));
            grp.Children.Add(new PointLight(Color.FromRgb(185, 220, 255), workLightPos)
            {
                Range = 4.5,
                ConstantAttenuation = 0.7,
                LinearAttenuation = 0.35
            });
        }

        public static Material CreateMetallicMaterial(Color baseColor, double specPower = 85.0, byte specAlpha = 210)
        {
            var mg = new MaterialGroup();
            mg.Children.Add(new DiffuseMaterial(new SolidColorBrush(baseColor)));
            mg.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(specAlpha, 255, 255, 255)), specPower));
            return mg;
        }

        public static Material CreateNeonMaterial(Color coreColor, Color glowColor)
        {
            var mg = new MaterialGroup();
            mg.Children.Add(new DiffuseMaterial(new SolidColorBrush(coreColor)));
            mg.Children.Add(new EmissiveMaterial(new SolidColorBrush(glowColor)));
            mg.Children.Add(new SpecularMaterial(Brushes.White, 60.0));
            return mg;
        }

        public static GeometryModel3D CreateLabFloor(double halfSize, Color c1, Color c2, Color gridCol)
        {
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(new SolidColorBrush(c1), null, new RectangleGeometry(new Rect(0, 0, 2, 2))));
            var altBrush = new SolidColorBrush(c2);
            dg.Children.Add(new GeometryDrawing(altBrush, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
            dg.Children.Add(new GeometryDrawing(altBrush, null, new RectangleGeometry(new Rect(1, 1, 1, 1))));
            var linePen = new Pen(new SolidColorBrush(gridCol), 0.025);
            dg.Children.Add(new GeometryDrawing(null, linePen, new LineGeometry(new Point(0, 0), new Point(2, 0))));
            dg.Children.Add(new GeometryDrawing(null, linePen, new LineGeometry(new Point(0, 0), new Point(0, 2))));

            var db = new DrawingBrush(dg)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 1.0 / 8.0, 1.0 / 8.0),
                ViewportUnits = BrushMappingMode.RelativeToBoundingBox
            };

            var mesh = new MeshGeometry3D();
            mesh.Positions.Add(new Point3D(-halfSize, -halfSize, 0.0));
            mesh.Positions.Add(new Point3D(halfSize, -halfSize, 0.0));
            mesh.Positions.Add(new Point3D(halfSize, halfSize, 0.0));
            mesh.Positions.Add(new Point3D(-halfSize, halfSize, 0.0));
            for (int i = 0; i < 4; i++) mesh.Normals.Add(new Vector3D(0, 0, 1));
            mesh.TextureCoordinates.Add(new Point(0, 0));
            mesh.TextureCoordinates.Add(new Point(1, 0));
            mesh.TextureCoordinates.Add(new Point(1, 1));
            mesh.TextureCoordinates.Add(new Point(0, 1));
            mesh.TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 };

            var mg = new MaterialGroup();
            mg.Children.Add(new DiffuseMaterial(db));
            mg.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(45, 190, 220, 255)), 24.0));
            return new GeometryModel3D(mesh, mg);
        }

        public static GeometryModel3D CreateBox(Point3D center, double sx, double sy, double sz, Material mat)
        {
            var mesh = new MeshGeometry3D();
            double hx = sx * 0.5, hy = sy * 0.5, hz = sz * 0.5;
            Point3D[] c =
            {
                new Point3D(center.X - hx, center.Y - hy, center.Z - hz),
                new Point3D(center.X + hx, center.Y - hy, center.Z - hz),
                new Point3D(center.X + hx, center.Y + hy, center.Z - hz),
                new Point3D(center.X - hx, center.Y + hy, center.Z - hz),
                new Point3D(center.X - hx, center.Y - hy, center.Z + hz),
                new Point3D(center.X + hx, center.Y - hy, center.Z + hz),
                new Point3D(center.X + hx, center.Y + hy, center.Z + hz),
                new Point3D(center.X - hx, center.Y + hy, center.Z + hz)
            };
            int[,] faces =
            {
                {0,3,2,1}, {4,5,6,7}, {0,1,5,4}, {1,2,6,5}, {2,3,7,6}, {3,0,4,7}
            };
            Vector3D[] normals =
            {
                new Vector3D(0,0,-1), new Vector3D(0,0,1), new Vector3D(0,-1,0),
                new Vector3D(1,0,0), new Vector3D(0,1,0), new Vector3D(-1,0,0)
            };
            for (int f = 0; f < 6; f++)
            {
                int baseIdx = mesh.Positions.Count;
                for (int k = 0; k < 4; k++)
                {
                    mesh.Positions.Add(c[faces[f, k]]);
                    mesh.Normals.Add(normals[f]);
                }
                mesh.TriangleIndices.Add(baseIdx);
                mesh.TriangleIndices.Add(baseIdx + 1);
                mesh.TriangleIndices.Add(baseIdx + 2);
                mesh.TriangleIndices.Add(baseIdx);
                mesh.TriangleIndices.Add(baseIdx + 2);
                mesh.TriangleIndices.Add(baseIdx + 3);
            }
            return new GeometryModel3D(mesh, mat);
        }

        public static GeometryModel3D CreateSmoothCylinder(Point3D a, Point3D b, double rA, double rB, int slices, Material mat)
        {
            Vector3D axis = b - a;
            double len = axis.Length;
            if (len < 1e-6) return CreateSmoothSphere(a, Math.Max(rA, rB), 10, 14, mat);
            axis.Normalize();
            Vector3D up = Math.Abs(axis.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            Vector3D u = Vector3D.CrossProduct(axis, up); u.Normalize();
            Vector3D v = Vector3D.CrossProduct(u, axis); v.Normalize();

            var mesh = new MeshGeometry3D();
            // Side vertices with smooth radial normals
            for (int i = 0; i <= slices; i++)
            {
                double ang = 2.0 * Math.PI * i / slices;
                double ca = Math.Cos(ang), sa = Math.Sin(ang);
                Vector3D n = u * ca + v * sa;
                mesh.Positions.Add(a + n * rA);
                mesh.Normals.Add(n);
                mesh.Positions.Add(b + n * rB);
                mesh.Normals.Add(n);
            }
            for (int i = 0; i < slices; i++)
            {
                int i0 = i * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                mesh.TriangleIndices.Add(i0); mesh.TriangleIndices.Add(i2); mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i1); mesh.TriangleIndices.Add(i2); mesh.TriangleIndices.Add(i3);
            }

            // End caps
            int capA = mesh.Positions.Count;
            mesh.Positions.Add(a); mesh.Normals.Add(-axis);
            for (int i = 0; i <= slices; i++)
            {
                double ang = 2.0 * Math.PI * i / slices;
                Vector3D n = u * Math.Cos(ang) + v * Math.Sin(ang);
                mesh.Positions.Add(a + n * rA); mesh.Normals.Add(-axis);
            }
            for (int i = 0; i < slices; i++)
            {
                mesh.TriangleIndices.Add(capA);
                mesh.TriangleIndices.Add(capA + 1 + i + 1);
                mesh.TriangleIndices.Add(capA + 1 + i);
            }

            int capB = mesh.Positions.Count;
            mesh.Positions.Add(b); mesh.Normals.Add(axis);
            for (int i = 0; i <= slices; i++)
            {
                double ang = 2.0 * Math.PI * i / slices;
                Vector3D n = u * Math.Cos(ang) + v * Math.Sin(ang);
                mesh.Positions.Add(b + n * rB); mesh.Normals.Add(axis);
            }
            for (int i = 0; i < slices; i++)
            {
                mesh.TriangleIndices.Add(capB);
                mesh.TriangleIndices.Add(capB + 1 + i);
                mesh.TriangleIndices.Add(capB + 1 + i + 1);
            }
            return new GeometryModel3D(mesh, mat);
        }

        public static GeometryModel3D CreateSmoothSphere(Point3D center, double radius, int stacks, int slices, Material mat)
        {
            var mesh = new MeshGeometry3D();
            for (int st = 0; st <= stacks; st++)
            {
                double phi = Math.PI * st / stacks;
                double sp = Math.Sin(phi), cp = Math.Cos(phi);
                for (int sl = 0; sl <= slices; sl++)
                {
                    double th = 2.0 * Math.PI * sl / slices;
                    Vector3D n = new Vector3D(sp * Math.Cos(th), sp * Math.Sin(th), cp);
                    mesh.Positions.Add(center + n * radius);
                    mesh.Normals.Add(n);
                }
            }
            int stride = slices + 1;
            for (int st = 0; st < stacks; st++)
            {
                for (int sl = 0; sl < slices; sl++)
                {
                    int a = st * stride + sl;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(b);
                    mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(d);
                }
            }
            return new GeometryModel3D(mesh, mat);
        }

        public static GeometryModel3D CreateTorusRing(Point3D center, double majorR, double minorR, int majSegs, Material mat)
        {
            const int minSegs = 10;
            var mesh = new MeshGeometry3D();
            for (int i = 0; i <= majSegs; i++)
            {
                double u = 2.0 * Math.PI * i / majSegs;
                double cu = Math.Cos(u), su = Math.Sin(u);
                for (int j = 0; j <= minSegs; j++)
                {
                    double v = 2.0 * Math.PI * j / minSegs;
                    double cv = Math.Cos(v), sv = Math.Sin(v);
                    Vector3D n = new Vector3D(cu * cv, su * cv, sv);
                    Point3D p = new Point3D(
                        center.X + (majorR + minorR * cv) * cu,
                        center.Y + (majorR + minorR * cv) * su,
                        center.Z + minorR * sv);
                    mesh.Positions.Add(p);
                    mesh.Normals.Add(n);
                }
            }
            int stride = minSegs + 1;
            for (int i = 0; i < majSegs; i++)
            {
                for (int j = 0; j < minSegs; j++)
                {
                    int a = i * stride + j;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(c);
                    mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(d); mesh.TriangleIndices.Add(c);
                }
            }
            return new GeometryModel3D(mesh, mat);
        }

        public static void AddIndustrial6DofRobot(
            Model3DGroup grp,
            Arm6DofChainResult fk,
            bool gripperClosed,
            bool carryingWorkpiece,
            bool showTcpAxes,
            bool showFloorShadow)
        {
            Material baseSteel = CreateMetallicMaterial(Color.FromRgb(48, 56, 70), 95.0);
            Material chromeTrim = CreateMetallicMaterial(Color.FromRgb(205, 214, 226), 120.0);
            Material servoHousing = CreateMetallicMaterial(Color.FromRgb(30, 36, 46), 70.0);
            Material cobaltBlue = CreateMetallicMaterial(Color.FromRgb(36, 128, 214), 90.0);
            Material safetyOrange = CreateMetallicMaterial(Color.FromRgb(234, 110, 28), 85.0);
            Material collisionRed = CreateNeonMaterial(Color.FromRgb(239, 68, 68), Color.FromRgb(140, 15, 15));
            Material shadowMat = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(115, 4, 8, 16)));

            // Pedestal Mount + Status Ring
            grp.Children.Add(CreateSmoothCylinder(new Point3D(0, 0, 0.0), new Point3D(0, 0, 0.045), 0.14, 0.125, 24, baseSteel));
            grp.Children.Add(CreateTorusRing(new Point3D(0, 0, 0.046), 0.122, 0.006, 28,
                fk.CollidingLinkIndex >= 0 ? collisionRed : CreateNeonMaterial(Color.FromRgb(34, 211, 238), Color.FromRgb(12, 110, 140))));

            double[] linkR = { 0.055, 0.046, 0.038, 0.030, 0.026, 0.022 };
            double[] jointR = { 0.062, 0.056, 0.048, 0.038, 0.032, 0.028 };

            for (int i = 0; i < 6; i++)
            {
                Point3D a = ToPt3(fk.JointPositions[i]);
                Point3D b = ToPt3(fk.JointPositions[i + 1]);
                Material linkMat = fk.CollidingLinkIndex == i ? collisionRed : (i % 2 == 0 ? cobaltBlue : safetyOrange);

                // Tapered machined arm shell
                grp.Children.Add(CreateSmoothCylinder(a, b, linkR[i], linkR[i] * 0.84, 24, linkMat));

                // Servo actuator drum + chrome collar at joint
                grp.Children.Add(CreateSmoothSphere(b, jointR[i], 14, 20, servoHousing));
                grp.Children.Add(CreateTorusRing(b, jointR[i] * 0.96, 0.005, 20, chromeTrim));

                // Projected floor shadow from directional key light (-0.45, 0.55, -1.0)
                if (showFloorShadow)
                {
                    Point3D sa = ProjectShadow(a);
                    Point3D sb = ProjectShadow(b);
                    grp.Children.Add(CreateSmoothCylinder(sa, sb, linkR[i] * 0.9, linkR[i] * 0.78, 12, shadowMat));
                }
            }

            // Parallel Two-Finger Gripper aligned to TCP Frame
            Point3D tcp = ToPt3(fk.TcpPos);
            Vector3D axX = ToVec3(fk.TcpAxisX);
            Vector3D axY = ToVec3(fk.TcpAxisY);
            Vector3D axZ = ToVec3(fk.TcpAxisZ);

            Point3D palmEnd = tcp + axZ * 0.038;
            grp.Children.Add(CreateSmoothCylinder(tcp, palmEnd, 0.030, 0.030, 20, chromeTrim));
            Point3D railL = palmEnd - axX * 0.046;
            Point3D railR = palmEnd + axX * 0.046;
            grp.Children.Add(CreateSmoothCylinder(railL, railR, 0.012, 0.012, 16, servoHousing));

            double jawSpread = gripperClosed ? 0.017 : 0.038;
            Point3D jawBaseL = palmEnd - axX * jawSpread;
            Point3D jawBaseR = palmEnd + axX * jawSpread;
            Point3D jawTipL = jawBaseL + axZ * 0.068;
            Point3D jawTipR = jawBaseR + axZ * 0.068;
            Material jawMat = CreateMetallicMaterial(Color.FromRgb(220, 226, 235), 110.0);
            grp.Children.Add(CreateSmoothCylinder(jawBaseL, jawTipL, 0.008, 0.006, 14, jawMat));
            grp.Children.Add(CreateSmoothCylinder(jawBaseR, jawTipR, 0.008, 0.006, 14, jawMat));

            if (carryingWorkpiece)
            {
                Point3D partCenter = palmEnd + axZ * 0.052;
                grp.Children.Add(CreateBox(partCenter, 0.034, 0.034, 0.034,
                    CreateNeonMaterial(Color.FromRgb(250, 204, 21), Color.FromRgb(80, 60, 0))));
            }

            if (showTcpAxes)
            {
                grp.Children.Add(CreateSmoothCylinder(tcp, tcp + axX * 0.13, 0.005, 0.003, 10,
                    CreateNeonMaterial(Colors.Red, Color.FromRgb(120, 0, 0))));
                grp.Children.Add(CreateSmoothCylinder(tcp, tcp + axY * 0.13, 0.005, 0.003, 10,
                    CreateNeonMaterial(Colors.LimeGreen, Color.FromRgb(0, 110, 0))));
                grp.Children.Add(CreateSmoothCylinder(tcp, tcp + axZ * 0.13, 0.005, 0.003, 10,
                    CreateNeonMaterial(Colors.DeepSkyBlue, Color.FromRgb(0, 60, 140))));
            }
        }

        public static void AddHumanOperator3D(Model3DGroup grp, double x, double y, IsoSafetyZoneKind zone)
        {
            Color vestCol = zone == IsoSafetyZoneKind.EmergencyStopRed ? Color.FromRgb(239, 68, 68)
                : (zone == IsoSafetyZoneKind.ReducedSpeedYellow ? Color.FromRgb(250, 204, 21) : Color.FromRgb(34, 197, 94));
            Material vestMat = CreateMetallicMaterial(vestCol, 45.0);
            Material suitMat = CreateMetallicMaterial(Color.FromRgb(51, 65, 85), 35.0);
            Material visorMat = CreateNeonMaterial(Color.FromRgb(56, 189, 248), Color.FromRgb(14, 90, 130));
            Material skinMat = CreateMetallicMaterial(Color.FromRgb(226, 186, 152), 25.0);

            // Legs
            grp.Children.Add(CreateSmoothCylinder(new Point3D(x - 0.06, y, 0.0), new Point3D(x - 0.05, y, 0.44), 0.042, 0.046, 14, suitMat));
            grp.Children.Add(CreateSmoothCylinder(new Point3D(x + 0.06, y, 0.0), new Point3D(x + 0.05, y, 0.44), 0.042, 0.046, 14, suitMat));
            // Torso safety vest
            grp.Children.Add(CreateSmoothCylinder(new Point3D(x, y, 0.44), new Point3D(x, y, 0.84), 0.11, 0.13, 18, vestMat));
            // Arms
            grp.Children.Add(CreateSmoothCylinder(new Point3D(x - 0.14, y, 0.80), new Point3D(x - 0.16, y + 0.06, 0.50), 0.034, 0.028, 12, suitMat));
            grp.Children.Add(CreateSmoothCylinder(new Point3D(x + 0.14, y, 0.80), new Point3D(x + 0.16, y + 0.06, 0.50), 0.034, 0.028, 12, suitMat));
            // Head + VR/AR Safety Visor
            grp.Children.Add(CreateSmoothSphere(new Point3D(x, y, 0.96), 0.085, 14, 18, skinMat));
            grp.Children.Add(CreateBox(new Point3D(x, y - 0.06, 0.97), 0.11, 0.05, 0.042, visorMat));
            // Operator floor safety halo
            grp.Children.Add(CreateTorusRing(new Point3D(x, y, 0.008), 0.22, 0.008, 28,
                CreateNeonMaterial(vestCol, vestCol)));
        }

        public static void AddTcpTrail(Model3DGroup grp, IList<Point3D> trail, Color col)
        {
            if (trail == null || trail.Count < 2) return;
            Material mat = CreateNeonMaterial(col, col);
            for (int i = 1; i < trail.Count; i++)
                grp.Children.Add(CreateSmoothCylinder(trail[i - 1], trail[i], 0.0045, 0.0045, 8, mat));
        }

        public static void AddWorkspaceEnvelopeDome(Model3DGroup grp, double reachRadius, double baseHeightZ)
        {
            Material ringMat = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(95, 56, 189, 248)));
            // Floor reach boundary + 2 elevation latitude rings
            grp.Children.Add(CreateTorusRing(new Point3D(0, 0, 0.012), reachRadius, 0.0045, 48, ringMat));
            grp.Children.Add(CreateTorusRing(new Point3D(0, 0, baseHeightZ + reachRadius * 0.45), reachRadius * 0.89, 0.0035, 44, ringMat));
            grp.Children.Add(CreateTorusRing(new Point3D(0, 0, baseHeightZ + reachRadius * 0.80), reachRadius * 0.60, 0.0035, 36, ringMat));
        }

        private static Point3D ProjectShadow(Point3D p)
        {
            // Light dir ~ (-0.45, 0.55, -1.0) -> shadow offset per meter height
            return new Point3D(p.X - 0.35 * p.Z, p.Y + 0.40 * p.Z, 0.003);
        }

        private static Point3D ToPt3(Point3DInfo p) { return new Point3D(p.X, p.Y, p.Z); }
        private static Vector3D ToVec3(Point3DInfo p) { return new Vector3D(p.X, p.Y, p.Z); }
    }
}
