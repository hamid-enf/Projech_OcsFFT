// =====================================================================
// ENF OcsFFT — App / Robotics / WpfRobotRenderers.cs
// ---------------------------------------------------------------------
// LX-30.5: Zero-NuGet WPF implementations of IRobotSceneRenderer:
//   1. CanvasRobot2DRenderer (dark theme compatible, inner+outer workspace,
//      reachability/status overlay, consistent +X right / +Y up coordinates)
//   2. Viewport3DRobotRenderer (zero-parallax coplanar target & links at z=0.04,
//      workspace floor grid, adjustable camera yaw)
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Robotics;

namespace Enf.OcsFFT.App.Robotics
{
    public sealed class CanvasRobot2DRenderer : IRobotSceneRenderer
    {
        private readonly Canvas _canvas;
        private double[] _lengths = { 0.30, 0.25 };
        private double[] _angles = { 0.4, -0.5 };
        private Point2D[] _workspace = new Point2D[0];
        private IReadOnlyList<Point2D> _path;
        private double? _targetX;
        private double? _targetY;

        public double PixelsPerMeter { get; set; }
        public bool TargetReachable { get; set; } = true;
        public string StatusBadge { get; set; } = "";

        public CanvasRobot2DRenderer(Canvas canvas, double pixelsPerMeter = 280.0)
        {
            _canvas = canvas ?? throw new ArgumentNullException("canvas");
            PixelsPerMeter = pixelsPerMeter;
        }

        public void SetLinkLengths(double[] lengths)
        {
            if (lengths != null && lengths.Length >= 2)
                _lengths = new[] { lengths[0], lengths[1] };
        }

        public void UpdateJoints(double[] anglesRad)
        {
            if (anglesRad != null && anglesRad.Length >= 2)
                _angles = new[] { anglesRad[0], anglesRad[1] };
        }

        public void DrawWorkspace(Point2D[] reachableBoundary)
        {
            _workspace = reachableBoundary ?? new Point2D[0];
        }

        public void DrawTrajectory(IReadOnlyList<Point2D> path)
        {
            _path = path;
        }

        public void DrawCartesianTarget(double x, double y, double? z = null)
        {
            _targetX = x;
            _targetY = y;
        }

        public void Invalidate()
        {
            _canvas.Children.Clear();
            double w = _canvas.ActualWidth > 20 ? _canvas.ActualWidth : _canvas.Width;
            double h = _canvas.ActualHeight > 20 ? _canvas.ActualHeight : _canvas.Height;
            if (double.IsNaN(w) || w < 20) w = 480;
            if (double.IsNaN(h) || h < 20) h = 380;

            double cx = w * 0.5;
            double cy = h * 0.5;
            double maxReach = Math.Max(0.1, (_lengths.Length >= 2 ? (_lengths[0] + _lengths[1]) : 0.55));
            double scale = Math.Min(PixelsPerMeter, Math.Min(w, h) * 0.40 / maxReach);

            // Axes (+X right, +Y up)
            var axisBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            _canvas.Children.Add(new Line { X1 = 10, Y1 = cy, X2 = w - 10, Y2 = cy, Stroke = axisBrush, StrokeThickness = 1 });
            _canvas.Children.Add(new Line { X1 = cx, Y1 = 10, X2 = cx, Y2 = h - 10, Stroke = axisBrush, StrokeThickness = 1 });
            AddLabel(w - 34, cy + 4, "+X", Color.FromRgb(148, 163, 184));
            AddLabel(cx + 6, 10, "+Y", Color.FromRgb(148, 163, 184));

            // Workspace outer & inner rings (detect inner ring by radius drop rather than assuming >= 48 points)
            if (_workspace.Length >= 12)
            {
                bool hasInner = HasSplitWorkspaceRings(_workspace);
                int half = hasInner ? _workspace.Length / 2 : _workspace.Length;
                AddRing(_workspace, 0, half, cx, cy, scale, Color.FromArgb(160, 56, 189, 248));
                if (hasInner)
                    AddRing(_workspace, half, _workspace.Length - half, cx, cy, scale, Color.FromArgb(140, 245, 158, 11));
            }

            // Trajectory path
            if (_path != null && _path.Count > 1)
            {
                var pl = new Polyline
                {
                    Stroke = new SolidColorBrush(Color.FromRgb(34, 197, 94)),
                    StrokeThickness = 2.2
                };
                for (int i = 0; i < _path.Count; i++)
                    pl.Points.Add(new Point(cx + _path[i].X * scale, cy - _path[i].Y * scale));
                _canvas.Children.Add(pl);
            }

            // 2-link arm
            double l1 = _lengths[0];
            double l2 = _lengths[1];
            double th1 = _angles[0];
            double th2 = _angles[1];

            double x1 = cx + l1 * Math.Cos(th1) * scale;
            double y1 = cy - l1 * Math.Sin(th1) * scale;
            double x2 = x1 + l2 * Math.Cos(th1 + th2) * scale;
            double y2 = y1 - l2 * Math.Sin(th1 + th2) * scale;

            // Target marker (co-located when reachable; orange/red dashed when unreachable)
            if (_targetX.HasValue && _targetY.HasValue)
            {
                double tx = cx + _targetX.Value * scale;
                double ty = cy - _targetY.Value * scale;
                if (!TargetReachable)
                {
                    _canvas.Children.Add(new Line
                    {
                        X1 = x2, Y1 = y2, X2 = tx, Y2 = ty,
                        Stroke = new SolidColorBrush(Color.FromRgb(249, 115, 22)),
                        StrokeThickness = 1.5,
                        StrokeDashArray = new DoubleCollection { 3, 3 }
                    });
                }
                var mk = new Ellipse
                {
                    Width = 14, Height = 14,
                    Stroke = TargetReachable ? Brushes.LimeGreen : Brushes.OrangeRed,
                    StrokeThickness = 2.2,
                    Fill = new SolidColorBrush(TargetReachable ? Color.FromArgb(65, 34, 197, 94) : Color.FromArgb(85, 239, 68, 68))
                };
                Canvas.SetLeft(mk, tx - 7);
                Canvas.SetTop(mk, ty - 7);
                _canvas.Children.Add(mk);
            }

            _canvas.Children.Add(new Line
            {
                X1 = cx, Y1 = cy, X2 = x1, Y2 = y1,
                Stroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
                StrokeThickness = 7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            _canvas.Children.Add(new Line
            {
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                Stroke = new SolidColorBrush(Color.FromRgb(20, 184, 166)),
                StrokeThickness = 5.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });

            AddJointDot(cx, cy, 11, Brushes.SlateGray);
            AddJointDot(x1, y1, 9, Brushes.Orange);
            AddJointDot(x2, y2, 7, Brushes.Crimson);

            if (!string.IsNullOrEmpty(StatusBadge))
            {
                AddLabel(12, 10, StatusBadge, TargetReachable ? Color.FromRgb(134, 239, 172) : Color.FromRgb(252, 165, 165));
            }
        }

        private void AddRing(Point2D[] pts, int offset, int count, double cx, double cy, double scale, Color c)
        {
            var poly = new Polygon
            {
                Stroke = new SolidColorBrush(c),
                StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            };
            for (int i = 0; i < count; i++)
                poly.Points.Add(new Point(cx + pts[offset + i].X * scale, cy - pts[offset + i].Y * scale));
            _canvas.Children.Add(poly);
        }

        private void AddLabel(double x, double y, string text, Color c)
        {
            var tb = new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(c),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11
            };
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            _canvas.Children.Add(tb);
        }

        private static bool HasSplitWorkspaceRings(Point2D[] pts)
        {
            if (pts == null || pts.Length < 24 || (pts.Length & 1) != 0) return false;
            int half = pts.Length / 2;
            double rOuter = Math.Sqrt(pts[0].X * pts[0].X + pts[0].Y * pts[0].Y);
            double rInner = Math.Sqrt(pts[half].X * pts[half].X + pts[half].Y * pts[half].Y);
            return Math.Abs(rOuter - rInner) > 1e-5;
        }

        private void AddJointDot(double x, double y, double size, Brush fill)
        {
            var e = new Ellipse { Width = size, Height = size, Fill = fill, Stroke = Brushes.White, StrokeThickness = 1.5 };
            Canvas.SetLeft(e, x - size * 0.5);
            Canvas.SetTop(e, y - size * 0.5);
            _canvas.Children.Add(e);
        }
    }

    public sealed class Viewport3DRobotRenderer : IRobotSceneRenderer
    {
        private readonly Viewport3D _viewport;
        private readonly Model3DGroup _sceneGroup = new Model3DGroup();
        private double[] _lengths = { 0.30, 0.25 };
        private double[] _angles = { 0.4, -0.5 };
        private Point2D[] _workspace = new Point2D[0];
        private IReadOnlyList<Point2D> _path;
        private double? _targetX;
        private double? _targetY;
        private double _cameraYawDeg = 0.0;
        private string _cameraPreset = "Isometric";

        public bool TargetReachable { get; set; } = true;

        public Viewport3DRobotRenderer(Viewport3D viewport)
        {
            _viewport = viewport ?? throw new ArgumentNullException("viewport");
            UpdateCamera();
            var visual = new ModelVisual3D { Content = _sceneGroup };
            _viewport.Children.Clear();
            _viewport.Children.Add(visual);
        }

        public void SetCameraYawDeg(double yawDeg)
        {
            _cameraYawDeg = yawDeg;
            _cameraPreset = "Isometric";
            UpdateCamera();
        }

        public void SetCameraPreset(string preset)
        {
            _cameraPreset = string.IsNullOrWhiteSpace(preset) ? "Isometric" : preset;
            UpdateCamera();
        }

        private void UpdateCamera()
        {
            if (string.Equals(_cameraPreset, "Top", StringComparison.OrdinalIgnoreCase))
            {
                _viewport.Camera = new PerspectiveCamera(
                    new Point3D(0.0, -0.001, 1.35),
                    new Vector3D(0.0, 0.001, -1.32),
                    new Vector3D(0, 1, 0),
                    45);
                return;
            }
            if (string.Equals(_cameraPreset, "Front", StringComparison.OrdinalIgnoreCase))
            {
                _viewport.Camera = new PerspectiveCamera(
                    new Point3D(0.0, -1.25, 0.22),
                    new Vector3D(0.0, 1.25, -0.18),
                    new Vector3D(0, 0, 1),
                    45);
                return;
            }
            double rad = (_cameraYawDeg - 90.0) * Math.PI / 180.0;
            double dist = 0.95;
            double camZ = 0.85;
            double cx = dist * Math.Cos(rad);
            double cy = dist * Math.Sin(rad);
            _viewport.Camera = new PerspectiveCamera(
                new Point3D(cx, cy, camZ),
                new Vector3D(-cx, -cy, -camZ + 0.03),
                new Vector3D(0, 0, 1),
                45);
        }

        public void SetLinkLengths(double[] lengths)
        {
            if (lengths != null && lengths.Length >= 2)
                _lengths = new[] { lengths[0], lengths[1] };
        }

        public void UpdateJoints(double[] anglesRad)
        {
            if (anglesRad != null && anglesRad.Length >= 2)
                _angles = new[] { anglesRad[0], anglesRad[1] };
        }

        public void DrawWorkspace(Point2D[] reachableBoundary)
        {
            _workspace = reachableBoundary ?? new Point2D[0];
        }

        public void DrawTrajectory(IReadOnlyList<Point2D> path)
        {
            _path = path;
        }

        public void DrawCartesianTarget(double x, double y, double? z = null)
        {
            _targetX = x;
            _targetY = y;
        }

        public void Invalidate()
        {
            _sceneGroup.Children.Clear();
            _sceneGroup.Children.Add(new AmbientLight(Color.FromRgb(130, 130, 130)));
            _sceneGroup.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-0.4, 0.5, -1.0)));

            double rMax = _lengths[0] + _lengths[1];
            // Ground reference slab + X/Y axes
            _sceneGroup.Children.Add(MakeBox(new Point3D(0, 0, -0.008), rMax * 2.1, rMax * 2.1, 0.01, Color.FromRgb(15, 23, 42)));
            _sceneGroup.Children.Add(MakeBox(new Point3D(rMax * 0.5, 0, 0.001), rMax, 0.005, 0.002, Color.FromRgb(239, 68, 68)));
            _sceneGroup.Children.Add(MakeBox(new Point3D(0, rMax * 0.5, 0.001), 0.005, rMax, 0.002, Color.FromRgb(34, 197, 94)));

            // Base pedestal
            _sceneGroup.Children.Add(MakeBox(new Point3D(0, 0, 0.02), 0.09, 0.09, 0.04, Color.FromRgb(71, 85, 105)));

            // Coplanar arm links & joints at exact z = 0.04 so zero perspective parallax occurs vs target!
            const double armZ = 0.04;
            if (_workspace != null && _workspace.Length >= 12)
            {
                bool hasInner = HasSplitWorkspaceRings3D(_workspace);
                int half = hasInner ? _workspace.Length / 2 : _workspace.Length;
                Add3DRing(_workspace, 0, half, 0.004, Color.FromRgb(56, 189, 248));
                if (hasInner)
                    Add3DRing(_workspace, half, _workspace.Length - half, 0.004, Color.FromRgb(245, 158, 11));
            }
            if (_path != null && _path.Count > 1)
            {
                int step = Math.Max(1, _path.Count / 64);
                int lastIdx = 0;
                for (int i = 0; i + step < _path.Count; i += step)
                {
                    _sceneGroup.Children.Add(MakeLinkBox(
                        new Point3D(_path[i].X, _path[i].Y, armZ + 0.004),
                        new Point3D(_path[i + step].X, _path[i + step].Y, armZ + 0.004),
                        0.006, Color.FromRgb(34, 197, 94)));
                    lastIdx = i + step;
                }
                if (lastIdx < _path.Count - 1)
                {
                    _sceneGroup.Children.Add(MakeLinkBox(
                        new Point3D(_path[lastIdx].X, _path[lastIdx].Y, armZ + 0.004),
                        new Point3D(_path[_path.Count - 1].X, _path[_path.Count - 1].Y, armZ + 0.004),
                        0.006, Color.FromRgb(34, 197, 94)));
                }
            }
            double l1 = _lengths[0];
            double l2 = _lengths[1];
            double th1 = _angles[0];
            double th2 = _angles[1];

            double x1 = l1 * Math.Cos(th1);
            double y1 = l1 * Math.Sin(th1);
            double x2 = x1 + l2 * Math.Cos(th1 + th2);
            double y2 = y1 + l2 * Math.Sin(th1 + th2);

            _sceneGroup.Children.Add(MakeLinkBox(new Point3D(0, 0, armZ), new Point3D(x1, y1, armZ), 0.030, Color.FromRgb(59, 130, 246)));
            _sceneGroup.Children.Add(MakeLinkBox(new Point3D(x1, y1, armZ), new Point3D(x2, y2, armZ), 0.024, Color.FromRgb(20, 184, 166)));
            _sceneGroup.Children.Add(MakeBox(new Point3D(x1, y1, armZ), 0.044, 0.044, 0.044, Colors.Orange));
            _sceneGroup.Children.Add(MakeBox(new Point3D(x2, y2, armZ), 0.036, 0.036, 0.036, Colors.Crimson));

            if (_targetX.HasValue && _targetY.HasValue)
            {
                Color tc = TargetReachable ? Colors.LimeGreen : Colors.OrangeRed;
                // Vertical post from floor z=0 to coplanar armZ + target ring at armZ
                _sceneGroup.Children.Add(MakeBox(new Point3D(_targetX.Value, _targetY.Value, armZ * 0.5), 0.012, 0.012, armZ, tc));
                _sceneGroup.Children.Add(MakeBox(new Point3D(_targetX.Value, _targetY.Value, armZ), 0.046, 0.046, 0.014, tc));
            }
        }

        private static GeometryModel3D MakeLinkBox(Point3D a, Point3D b, double thickness, Color color)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len = Math.Max(0.01, Math.Sqrt(dx * dx + dy * dy));
            double angleDeg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            Point3D mid = new Point3D(0.5 * (a.X + b.X), 0.5 * (a.Y + b.Y), a.Z);
            GeometryModel3D box = MakeBox(new Point3D(0, 0, 0), len, thickness, thickness, color);
            var tg = new Transform3DGroup();
            tg.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), angleDeg)));
            tg.Children.Add(new TranslateTransform3D(mid.X, mid.Y, mid.Z));
            box.Transform = tg;
            return box;
        }

        private static readonly Dictionary<Color, Material> MaterialCache = new Dictionary<Color, Material>();

        private static Material GetFrozenMaterial(Color color)
        {
            Material mat;
            if (!MaterialCache.TryGetValue(color, out mat))
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                mat = new DiffuseMaterial(brush);
                mat.Freeze();
                MaterialCache[color] = mat;
            }
            return mat;
        }

        private static bool HasSplitWorkspaceRings3D(Point2D[] pts)
        {
            if (pts == null || pts.Length < 24 || (pts.Length & 1) != 0) return false;
            int half = pts.Length / 2;
            double rOuter = Math.Sqrt(pts[0].X * pts[0].X + pts[0].Y * pts[0].Y);
            double rInner = Math.Sqrt(pts[half].X * pts[half].X + pts[half].Y * pts[half].Y);
            return Math.Abs(rOuter - rInner) > 1e-5;
        }

        private static GeometryModel3D MakeBox(Point3D center, double sx, double sy, double sz, Color color)
        {
            double hx = sx * 0.5, hy = sy * 0.5, hz = sz * 0.5;
            var mesh = new MeshGeometry3D();
            Point3D[] p =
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
            foreach (Point3D pt in p) mesh.Positions.Add(pt);
            int[] tris =
            {
                0,2,1, 0,3,2,
                4,5,6, 4,6,7,
                0,1,5, 0,5,4,
                1,2,6, 1,6,5,
                2,3,7, 2,7,6,
                3,0,4, 3,4,7
            };
            for (int i = 0; i < tris.Length; i++) mesh.TriangleIndices.Add(tris[i]);
            mesh.Freeze();
            return new GeometryModel3D(mesh, GetFrozenMaterial(color));
        }

        private void Add3DRing(Point2D[] pts, int offset, int count, double z, Color c)
        {
            for (int i = 0; i < count; i++)
            {
                Point2D a = pts[offset + i];
                Point2D b = pts[offset + ((i + 1) % count)];
                _sceneGroup.Children.Add(MakeLinkBox(new Point3D(a.X, a.Y, z), new Point3D(b.X, b.Y, z), 0.004, c));
            }
        }
    }
}
