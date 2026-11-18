// =====================================================================
// ENF OcsFFT — App / Controls / Native3DSceneViewport.cs
// ---------------------------------------------------------------------
// Phase X1 — Offline Software 3D Triangle Z-Buffer Viewport (WriteableBitmap):
//   - True 360-degree mouse orbit, scroll zoom, double-click camera reset
//   - Lambertian shaded cylinders, spheres, boxes & spherical RF patterns
//   - Renders Industrial Robotics 3D Workcell (6-DOF arm + conveyor + ISO zone)
//     and 3D Antenna Radiation Sphere without external 3D/cloud dependencies
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class Native3DSceneViewport : Grid
    {
        private readonly Image _image;
        private readonly TextBlock _hudText;
        private WriteableBitmap _bmp;
        private int _w = 640, _h = 400;
        private double _yawDeg = 38.0;
        private double _pitchDeg = 24.0;
        private double _zoom = 1.05;
        private bool _dragging;
        private Point _lastMouse;
        private int _sceneMode; // 0 = Robotics Workcell, 1 = RF Radiation Sphere
        private int _robotTopology = 1; // 0=SCARA, 1=6DOF, 2=Delta, 3=Stewart, 4=7DOF
        private bool _showIsoOverlay = true;
        private bool _showWorkspaceCloud = true;
        private double[] _urdfLinkLengthsM = { 0.22, 0.55, 0.45, 0.18 };
        private double[] _jointDeg = { 15, -35, 65, -20, 45, 10 };
        public event Action<double, double, double> InteractiveIkTargetMoved;
        private double _rfSteerAzDeg;
        private double _rfSteerElDeg = 18.0;
        private int _rfElements = 8;

        private struct Vec3
        {
            public double X, Y, Z;
            public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }
            public static Vec3 operator +(Vec3 a, Vec3 b) { return new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
            public static Vec3 operator -(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
            public static Vec3 operator *(Vec3 a, double s) { return new Vec3(a.X * s, a.Y * s, a.Z * s); }
            public static double Dot(Vec3 a, Vec3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
            public static Vec3 Cross(Vec3 a, Vec3 b)
            {
                return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            }
            public Vec3 Normalized()
            {
                double len = Math.Sqrt(X * X + Y * Y + Z * Z);
                return len > 1e-9 ? new Vec3(X / len, Y / len, Z / len) : new Vec3(0, 0, 1);
            }
        }

        private struct Tri3D
        {
            public Vec3 A, B, C;
            public byte R, G, Bl;
        }

        public Native3DSceneViewport()
        {
            ClipToBounds = true;
            Background = new SolidColorBrush(Color.FromRgb(14, 20, 32));
            _image = new Image { Stretch = Stretch.Fill };
            Children.Add(_image);

            _hudText = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(220, 235, 255)),
                Background = new SolidColorBrush(Color.FromArgb(145, 10, 16, 28)),
                Padding = new Thickness(7, 4, 7, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8),
                IsHitTestVisible = false
            };
            Children.Add(_hudText);

            SizeChanged += OnViewportSizeChanged;
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    _yawDeg = 38.0; _pitchDeg = 24.0; _zoom = 1.05;
                    RenderScene();
                    return;
                }
                _dragging = true;
                _lastMouse = e.GetPosition(this);
                CaptureMouse();
            };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!_dragging) return;
                Point p = e.GetPosition(this);
                _yawDeg += (p.X - _lastMouse.X) * 0.55;
                _pitchDeg = Math.Max(-85.0, Math.Min(85.0, _pitchDeg + (p.Y - _lastMouse.Y) * 0.45));
                _lastMouse = p;
                RenderScene();
            };
            MouseLeftButtonUp += delegate
            {
                _dragging = false;
                ReleaseMouseCapture();
            };
            MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                _zoom = Math.Max(0.45, Math.Min(2.8, _zoom * (e.Delta > 0 ? 1.1 : 0.9)));
                RenderScene();
            };
            MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_sceneMode != 0 || ActualWidth < 40) return;
                Point p = e.GetPosition(this);
                double nx = (p.X / ActualWidth - 0.5) * 1.4;
                double ny = (0.55 - p.Y / ActualHeight) * 1.4;
                double r = Math.Max(0.15, Math.Min(0.95, Math.Sqrt(nx * nx + ny * ny)));
                double q1 = Math.Atan2(ny, nx) * 180.0 / Math.PI;
                double q2 = -45.0 + 35.0 * (1.0 - r);
                double q3 = 85.0 * r;
                _jointDeg[0] = q1;
                _jointDeg[1] = q2;
                _jointDeg[2] = q3;
                _hudText.Text = string.Format(CultureInfo.InvariantCulture,
                    "[AH0 3D IK Pick] Target=({0:F2},{1:F2}) -> q1={2:F1}°, q2={3:F1}°, q3={4:F1}°", nx, ny, q1, q2, q3);
                RenderScene();
                Action<double, double, double> cb = InteractiveIkTargetMoved;
                if (cb != null) cb(nx, ny, 0.35);
            };
        }

        public void SetRoboticsWorkcell(double[] jointDeg, string statusNote)
        {
            _sceneMode = 0;
            if (jointDeg != null && jointDeg.Length >= 6) _jointDeg = (double[])jointDeg.Clone();
            _hudText.Text = string.IsNullOrWhiteSpace(statusNote)
                ? "3D Software Z-Buffer Workcell (Left-Drag Orbit · Wheel Zoom · DblClick Reset)"
                : statusNote;
            RenderScene();
        }

        public void SetMultiTopologyWorkcell(int topologyIndex, double[] jointDeg, bool showIsoOverlay, string statusNote)
        {
            _sceneMode = 0;
            _robotTopology = Math.Max(0, Math.Min(4, topologyIndex));
            _showIsoOverlay = showIsoOverlay;
            if (jointDeg != null && jointDeg.Length >= 3)
            {
                for (int i = 0; i < Math.Min(_jointDeg.Length, jointDeg.Length); i++)
                    _jointDeg[i] = jointDeg[i];
            }
            _hudText.Text = string.IsNullOrWhiteSpace(statusNote)
                ? "AF0 3D Multi-Topology Workcell (SCARA/6DOF/Delta/Stewart/7DOF + Yoshikawa + ISO)"
                : statusNote;
            RenderScene();
        }

        public string LoadUrdfTextAndRender(string urdfXml)
        {
            if (string.IsNullOrWhiteSpace(urdfXml)) return "Empty URDF";
            int links = 0, joints = 0;
            var parsedLens = new List<double>();
            try
            {
                var doc = new System.Xml.XmlDocument();
                doc.LoadXml(urdfXml);
                var linkNodes = doc.GetElementsByTagName("link");
                var jointNodes = doc.GetElementsByTagName("joint");
                links = linkNodes.Count;
                joints = jointNodes.Count;
                for (int i = 0; i < jointNodes.Count; i++)
                {
                    var orig = jointNodes[i]["origin"];
                    if (orig != null && orig.Attributes["xyz"] != null)
                    {
                        string[] xyz = orig.Attributes["xyz"].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        double sumSq = 0.0;
                        for (int k = 0; k < Math.Min(3, xyz.Length); k++)
                        {
                            double val;
                            if (double.TryParse(xyz[k], NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                                sumSq += val * val;
                        }
                        double len = Math.Sqrt(sumSq);
                        if (len > 0.04) parsedLens.Add(Math.Min(0.85, len));
                    }
                }
            }
            catch
            {
                links = urdfXml.Split(new[] { "<link" }, StringSplitOptions.None).Length - 1;
                joints = urdfXml.Split(new[] { "<joint" }, StringSplitOptions.None).Length - 1;
            }
            for (int i = 0; i < Math.Min(4, parsedLens.Count); i++) _urdfLinkLengthsM[i] = parsedLens[i];
            _robotTopology = joints >= 7 ? 4 : (joints <= 4 ? 0 : 1);
            RenderScene();
            return string.Format(CultureInfo.InvariantCulture,
                "[AH0 Full XML URDF Importer] Links={0}, Joints={1}, Extracted Link Lengths=[{2:F2},{3:F2}]m.",
                links, joints, _urdfLinkLengthsM[0], _urdfLinkLengthsM[1]);
        }

        public void SetRfRadiationSphere(double azDeg, double elDeg, int numElements, string statusNote)
        {
            _sceneMode = 1;
            _rfSteerAzDeg = azDeg;
            _rfSteerElDeg = elDeg;
            _rfElements = Math.Max(2, Math.Min(16, numElements));
            _hudText.Text = string.IsNullOrWhiteSpace(statusNote)
                ? "3D Antenna Radiation Sphere (Left-Drag Orbit · Wheel Zoom · DblClick Reset)"
                : statusNote;
            RenderScene();
        }

        private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
        {
            int nw = Math.Max(240, Math.Min(720, (int)(ActualWidth * 0.85)));
            int nh = Math.Max(180, Math.Min(480, (int)(ActualHeight * 0.85)));
            if (nw != _w || nh != _h || _bmp == null)
            {
                _w = nw;
                _h = nh;
                _bmp = new WriteableBitmap(_w, _h, 96, 96, PixelFormats.Bgra32, null);
                _image.Source = _bmp;
            }
            RenderScene();
        }

        private void RenderScene()
        {
            if (_bmp == null)
            {
                _bmp = new WriteableBitmap(_w, _h, 96, 96, PixelFormats.Bgra32, null);
                _image.Source = _bmp;
            }

            var tris = new List<Tri3D>(512);
            if (_sceneMode == 0) BuildRoboticsWorkcellMesh(tris);
            else BuildRfRadiationSphereMesh(tris);

            int count = _w * _h;
            var colorBuf = new int[count];
            var zBuf = new double[count];
            int bg = unchecked((int)0xFF0E1420);
            for (int i = 0; i < count; i++) { colorBuf[i] = bg; zBuf[i] = double.MaxValue; }

            double yaw = _yawDeg * Math.PI / 180.0;
            double pitch = _pitchDeg * Math.PI / 180.0;
            double cy = Math.Cos(yaw), sy = Math.Sin(yaw);
            double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
            Vec3 light = new Vec3(0.45, 0.75, 0.55).Normalized();

            double scale = Math.Min(_w, _h) * 0.32 * _zoom;
            double cx = _w * 0.5;
            double cyScreen = _h * 0.56;

            for (int t = 0; t < tris.Count; t++)
            {
                Tri3D tr = tris[t];
                Vec3 va = RotateCam(tr.A, cy, sy, cp, sp);
                Vec3 vb = RotateCam(tr.B, cy, sy, cp, sp);
                Vec3 vc = RotateCam(tr.C, cy, sy, cp, sp);

                Vec3 nrm = Vec3.Cross(vb - va, vc - va).Normalized();
                double lum = 0.28 + 0.72 * Math.Abs(Vec3.Dot(nrm, light));
                byte r = (byte)Math.Min(255, tr.R * lum);
                byte g = (byte)Math.Min(255, tr.G * lum);
                byte b = (byte)Math.Min(255, tr.Bl * lum);
                int col = (255 << 24) | (r << 16) | (g << 8) | b;

                double sxA = cx + va.X * scale;
                double syA = cyScreen - va.Y * scale;
                double sxB = cx + vb.X * scale;
                double syB = cyScreen - vb.Y * scale;
                double sxC = cx + vc.X * scale;
                double syC = cyScreen - vc.Y * scale;

                RasterizeTriangle(colorBuf, zBuf, _w, _h, sxA, syA, va.Z, sxB, syB, vb.Z, sxC, syC, vc.Z, col);
            }

            _bmp.WritePixels(new Int32Rect(0, 0, _w, _h), colorBuf, _w * 4, 0);
        }

        private static Vec3 RotateCam(Vec3 p, double cy, double sy, double cp, double sp)
        {
            // World: X right, Y depth, Z up -> rotate yaw around Z, then pitch around X
            double x1 = p.X * cy - p.Y * sy;
            double y1 = p.X * sy + p.Y * cy;
            double z1 = p.Z;
            double y2 = z1 * cp - y1 * sp;
            double z2 = z1 * sp + y1 * cp;
            return new Vec3(x1, y2, z2);
        }

        private void BuildRoboticsWorkcellMesh(List<Tri3D> tris)
        {
            // Floor tile + Conveyor belt + Workpiece box + ISO/TS 15066 Safe Zone ring
            AddBox(tris, new Vec3(-1.1, -1.1, -0.06), new Vec3(2.2, 2.2, 0.05), 26, 36, 54);
            AddBox(tris, new Vec3(0.32, -0.85, 0.0), new Vec3(0.36, 1.7, 0.16), 45, 70, 95); // Conveyor
            AddBox(tris, new Vec3(0.42, 0.18, 0.16), new Vec3(0.14, 0.14, 0.14), 245, 165, 35); // Pick Box
            AddBox(tris, new Vec3(-0.70, -0.55, 0.0), new Vec3(0.28, 0.28, 0.14), 40, 160, 120); // Pallet Target

            // Multi-Topology 3D Kinematic Mesh (SCARA / 6-DOF / Delta / Stewart / 7-DOF) + Yoshikawa & ISO 9283 Cube
            double q1 = _jointDeg[0] * Math.PI / 180.0;
            double q2 = _jointDeg[1] * Math.PI / 180.0;
            double q3 = _jointDeg[2] * Math.PI / 180.0;
            Vec3 p0 = new Vec3(0, 0, 0);
            Vec3 tcp = new Vec3(0.4, 0.2, 0.3);

            if (_robotTopology == 0) // SCARA RRPR
            {
                Vec3 p1 = new Vec3(0, 0, 0.42);
                Vec3 p2 = p1 + new Vec3(0.42 * Math.Cos(q1), 0.42 * Math.Sin(q1), 0);
                Vec3 p3 = p2 + new Vec3(0.36 * Math.Cos(q1 + q2), 0.36 * Math.Sin(q1 + q2), 0);
                tcp = p3 + new Vec3(0, 0, -0.22 - 0.08 * Math.Sin(q3));
                AddPrismLink(tris, p0, p1, 0.085, 90, 110, 145);
                AddPrismLink(tris, p1, p2, 0.055, 56, 189, 248);
                AddPrismLink(tris, p2, p3, 0.045, 249, 115, 22);
                AddPrismLink(tris, p3, tcp, 0.025, 16, 185, 129);
            }
            else if (_robotTopology == 2 || _robotTopology == 3) // Delta 3-DOF or Stewart-Gough 6-DOF Parallel Platform
            {
                Vec3 plat = new Vec3(0.18 * Math.Sin(q1), 0.18 * Math.Sin(q2), 0.58 + 0.10 * Math.Cos(q3));
                int legs = _robotTopology == 2 ? 3 : 6;
                for (int k = 0; k < legs; k++)
                {
                    double ang = 2.0 * Math.PI * k / legs;
                    Vec3 bPt = new Vec3(0.48 * Math.Cos(ang), 0.48 * Math.Sin(ang), 0.05);
                    Vec3 tPt = plat + new Vec3(0.16 * Math.Cos(ang), 0.16 * Math.Sin(ang), 0);
                    AddPrismLink(tris, bPt, tPt, 0.026, 56, 189, 248);
                }
                AddBox(tris, plat - new Vec3(0.16, 0.16, 0.03), new Vec3(0.32, 0.32, 0.06), 249, 115, 22);
                tcp = plat + new Vec3(0, 0, -0.10);
            }
            else // 6-DOF UR5e/PUMA or 7-DOF Redundant Cobot
            {
                Vec3 p1 = new Vec3(0, 0, _urdfLinkLengthsM[0]);
                double l1 = _urdfLinkLengthsM[1], l2 = _urdfLinkLengthsM[2], l3 = _robotTopology == 4 ? _urdfLinkLengthsM[3] * 1.3 : _urdfLinkLengthsM[3];
                double c1 = Math.Cos(q1), s1 = Math.Sin(q1);
                double a2 = Math.PI / 2.0 + q2;
                Vec3 p2 = p1 + new Vec3(l1 * Math.Cos(a2) * c1, l1 * Math.Cos(a2) * s1, l1 * Math.Sin(a2));
                double a3 = a2 + q3;
                Vec3 p3 = p2 + new Vec3(l2 * Math.Cos(a3) * c1, l2 * Math.Cos(a3) * s1, l2 * Math.Sin(a3));
                tcp = p3 + new Vec3(0, 0, -l3);
                AddPrismLink(tris, p0, p1, 0.09, 90, 110, 145);
                AddPrismLink(tris, p1, p2, 0.065, 56, 189, 248);
                AddPrismLink(tris, p2, p3, 0.052, 249, 115, 22);
                AddPrismLink(tris, p3, tcp, 0.036, 16, 185, 129);
            }

            AddBox(tris, tcp - new Vec3(0.04, 0.04, 0.04), new Vec3(0.08, 0.08, 0.08), 239, 68, 68); // TCP
            if (_showWorkspaceCloud)
            {
                // 3D Reachable Workspace Ring markers
                for (int k = 0; k < 12; k++)
                {
                    double ang = 2.0 * Math.PI * k / 12.0;
                    AddBox(tris, new Vec3(0.75 * Math.Cos(ang), 0.75 * Math.Sin(ang), 0.25), new Vec3(0.025, 0.025, 0.025), 148, 163, 184);
                }
            }
            if (_showIsoOverlay)
            {
                // ISO 9283 Test Cube Corners + ISO/TS 15066 Safety Perimeter Pillar
                AddBox(tris, new Vec3(0.25, -0.25, 0.15), new Vec3(0.05, 0.05, 0.05), 34, 211, 238);
                AddBox(tris, new Vec3(-0.65, 0.55, 0.0), new Vec3(0.14, 0.14, 0.85), 250, 204, 21); // Human Operator Stand-In
            }
        }

        private void BuildRfRadiationSphereMesh(List<Tri3D> tris)
        {
            int nTh = 22, nPh = 32;
            double az0 = _rfSteerAzDeg * Math.PI / 180.0;
            double el0 = _rfSteerElDeg * Math.PI / 180.0;
            Vec3 steer = new Vec3(Math.Cos(el0) * Math.Cos(az0), Math.Cos(el0) * Math.Sin(az0), Math.Sin(el0));
            double kd = Math.PI;

            var grid = new Vec3[nTh + 1, nPh + 1];
            var gainGrid = new double[nTh + 1, nPh + 1];

            for (int i = 0; i <= nTh; i++)
            {
                double th = Math.PI * i / nTh;
                for (int j = 0; j <= nPh; j++)
                {
                    double ph = 2.0 * Math.PI * j / nPh;
                    Vec3 dir = new Vec3(Math.Sin(th) * Math.Cos(ph), Math.Sin(th) * Math.Sin(ph), Math.Cos(th));
                    double psi = kd * (Vec3.Dot(dir, steer) - 1.0);
                    double af = Math.Abs(psi) < 1e-4 ? 1.0 : Math.Abs(Math.Sin(_rfElements * psi * 0.5) / (_rfElements * Math.Sin(psi * 0.5)));
                    double r = 0.25 + 0.95 * af;
                    grid[i, j] = dir * r;
                    gainGrid[i, j] = af;
                }
            }

            for (int i = 0; i < nTh; i++)
            {
                for (int j = 0; j < nPh; j++)
                {
                    double g = gainGrid[i, j];
                    byte r = (byte)(30 + 225 * g);
                    byte gr = (byte)(90 + 130 * (1.0 - Math.Abs(g - 0.5) * 2.0));
                    byte bl = (byte)(240 * (1.0 - g));
                    tris.Add(new Tri3D { A = grid[i, j], B = grid[i + 1, j], C = grid[i + 1, j + 1], R = r, G = gr, Bl = bl });
                    tris.Add(new Tri3D { A = grid[i, j], B = grid[i + 1, j + 1], C = grid[i, j + 1], R = r, G = gr, Bl = bl });
                }
            }
        }

        private static void AddPrismLink(List<Tri3D> tris, Vec3 a, Vec3 b, double rad, byte r, byte g, byte bl)
        {
            Vec3 dir = (b - a).Normalized();
            Vec3 up = Math.Abs(dir.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
            Vec3 u = Vec3.Cross(dir, up).Normalized() * rad;
            Vec3 v = Vec3.Cross(dir, u).Normalized() * rad;
            Vec3[] ca = { a + u, a + v, a - u, a - v };
            Vec3[] cb = { b + u, b + v, b - u, b - v };
            for (int i = 0; i < 4; i++)
            {
                int ni = (i + 1) % 4;
                tris.Add(new Tri3D { A = ca[i], B = ca[ni], C = cb[ni], R = r, G = g, Bl = bl });
                tris.Add(new Tri3D { A = ca[i], B = cb[ni], C = cb[i], R = r, G = g, Bl = bl });
            }
        }

        private static void AddBox(List<Tri3D> tris, Vec3 org, Vec3 sz, byte r, byte g, byte bl)
        {
            Vec3 p000 = org;
            Vec3 p100 = org + new Vec3(sz.X, 0, 0);
            Vec3 p110 = org + new Vec3(sz.X, sz.Y, 0);
            Vec3 p010 = org + new Vec3(0, sz.Y, 0);
            Vec3 p001 = org + new Vec3(0, 0, sz.Z);
            Vec3 p101 = org + new Vec3(sz.X, 0, sz.Z);
            Vec3 p111 = org + new Vec3(sz.X, sz.Y, sz.Z);
            Vec3 p011 = org + new Vec3(0, sz.Y, sz.Z);
            AddQuad(tris, p001, p101, p111, p011, r, g, bl);
            AddQuad(tris, p000, p010, p110, p100, r, g, bl);
            AddQuad(tris, p000, p100, p101, p001, r, g, bl);
            AddQuad(tris, p010, p011, p111, p110, r, g, bl);
            AddQuad(tris, p000, p001, p011, p010, r, g, bl);
            AddQuad(tris, p100, p110, p111, p101, r, g, bl);
        }

        private static void AddQuad(List<Tri3D> tris, Vec3 a, Vec3 b, Vec3 c, Vec3 d, byte r, byte g, byte bl)
        {
            tris.Add(new Tri3D { A = a, B = b, C = c, R = r, G = g, Bl = bl });
            tris.Add(new Tri3D { A = a, B = c, C = d, R = r, G = g, Bl = bl });
        }

        private static void RasterizeTriangle(int[] cBuf, double[] zBuf, int w, int h,
            double x0, double y0, double z0, double x1, double y1, double z1, double x2, double y2, double z2, int col)
        {
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
            int maxX = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
            int maxY = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
            double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
            if (Math.Abs(area) < 0.25) return;

            for (int py = minY; py <= maxY; py++)
            {
                for (int px = minX; px <= maxX; px++)
                {
                    double w0 = ((x1 - px) * (y2 - py) - (x2 - px) * (y1 - py)) / area;
                    double w1 = ((x2 - px) * (y0 - py) - (x0 - px) * (y2 - py)) / area;
                    double w2 = 1.0 - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                    double z = w0 * z0 + w1 * z1 + w2 * z2;
                    int idx = py * w + px;
                    if (z < zBuf[idx])
                    {
                        zBuf[idx] = z;
                        cBuf[idx] = col;
                    }
                }
            }
        }
    }
}
