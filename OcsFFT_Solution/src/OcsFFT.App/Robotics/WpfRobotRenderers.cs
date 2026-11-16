// =====================================================================
// ENF OcsFFT — App / Robotics / WpfRobotRenderers.cs
// ---------------------------------------------------------------------
// LX-30.5: Zero-NuGet WPF implementations of IRobotSceneRenderer:
//   1. CanvasRobot2DRenderer (Canvas + Line/Ellipse/Polyline)
//   2. Viewport3DRobotRenderer (Viewport3D + MeshGeometry3D cylinders/boxes)
// Both share the exact same renderer-neutral Core interface so the owner's
// proprietary engine can later plug in via IRobotSceneRenderer.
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

        public CanvasRobot2DRenderer(Canvas canvas, double pixelsPerMeter = 240.0)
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
            if (double.IsNaN(w) || w < 20) w = 420;
            if (double.IsNaN(h) || h < 20) h = 340;

            double cx = w * 0.5;
            double cy = h * 0.55;
            double maxReach = Math.Max(0.1, (_lengths.Length >= 2 ? (_lengths[0] + _lengths[1]) : 0.55));
            double scale = Math.Min(PixelsPerMeter, Math.Min(w, h) * 0.40 / maxReach);

            // Axes
            _canvas.Children.Add(new Line
            {
                X1 = 8, Y1 = cy, X2 = w - 8, Y2 = cy,
                Stroke = new SolidColorBrush(Color.FromRgb(210, 218, 226)), StrokeThickness = 1
            });
            _canvas.Children.Add(new Line
            {
                X1 = cx, Y1 = 8, X2 = cx, Y2 = h - 8,
                Stroke = new SolidColorBrush(Color.FromRgb(210, 218, 226)), StrokeThickness = 1
            });

            // Workspace outer & inner rings
            if (_workspace.Length > 0)
            {
                var poly = new Polygon
                {
                    Stroke = new SolidColorBrush(Color.FromArgb(140, 52, 120, 190)),
                    StrokeThickness = 1.2,
                    StrokeDashArray = new DoubleCollection { 4, 3 }
                };
                int half = _workspace.Length >= 24 ? _workspace.Length / 2 : _workspace.Length;
                for (int i = 0; i < half; i++)
                    poly.Points.Add(new Point(cx + _workspace[i].X * scale, cy - _workspace[i].Y * scale));
                _canvas.Children.Add(poly);
            }

            // Trajectory path
            if (_path != null && _path.Count > 1)
            {
                var pl = new Polyline
                {
                    Stroke = new SolidColorBrush(Color.FromRgb(22, 163, 74)),
                    StrokeThickness = 2.0
                };
                for (int i = 0; i < _path.Count; i++)
                    pl.Points.Add(new Point(cx + _path[i].X * scale, cy - _path[i].Y * scale));
                _canvas.Children.Add(pl);
            }

            // Target marker
            if (_targetX.HasValue && _targetY.HasValue)
            {
                double tx = cx + _targetX.Value * scale;
                double ty = cy - _targetY.Value * scale;
                var mk = new Ellipse
                {
                    Width = 10, Height = 10,
                    Stroke = Brushes.Crimson, StrokeThickness = 2,
                    Fill = new SolidColorBrush(Color.FromArgb(80, 220, 38, 38))
                };
                Canvas.SetLeft(mk, tx - 5);
                Canvas.SetTop(mk, ty - 5);
                _canvas.Children.Add(mk);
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

            _canvas.Children.Add(new Line
            {
                X1 = cx, Y1 = cy, X2 = x1, Y2 = y1,
                Stroke = new SolidColorBrush(Color.FromRgb(30, 64, 175)),
                StrokeThickness = 6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            _canvas.Children.Add(new Line
            {
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                Stroke = new SolidColorBrush(Color.FromRgb(14, 116, 144)),
                StrokeThickness = 5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });

            AddJointDot(cx, cy, 10, Brushes.DarkSlateGray);
            AddJointDot(x1, y1, 8, Brushes.Orange);
            AddJointDot(x2, y2, 7, Brushes.Crimson);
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
        private double? _targetX;
        private double? _targetY;

        public Viewport3DRobotRenderer(Viewport3D viewport)
        {
            _viewport = viewport ?? throw new ArgumentNullException("viewport");
            _viewport.Camera = new PerspectiveCamera(new Point3D(0.0, -0.95, 0.75), new Vector3D(0, 0.95, -0.65), new Vector3D(0, 0, 1), 45);
            var visual = new ModelVisual3D { Content = _sceneGroup };
            _viewport.Children.Clear();
            _viewport.Children.Add(visual);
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

        public void DrawWorkspace(Point2D[] reachableBoundary) { }
        public void DrawTrajectory(IReadOnlyList<Point2D> path) { }

        public void DrawCartesianTarget(double x, double y, double? z = null)
        {
            _targetX = x;
            _targetY = y;
        }

        public void Invalidate()
        {
            _sceneGroup.Children.Clear();
            _sceneGroup.Children.Add(new AmbientLight(Color.FromRgb(120, 120, 120)));
            _sceneGroup.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-0.4, 0.6, -1.0)));

            // Base plate
            _sceneGroup.Children.Add(MakeBox(new Point3D(0, 0, -0.02), 0.14, 0.14, 0.04, Color.FromRgb(71, 85, 105)));

            double l1 = _lengths[0];
            double l2 = _lengths[1];
            double th1 = _angles[0];
            double th2 = _angles[1];

            double x1 = l1 * Math.Cos(th1);
            double y1 = l1 * Math.Sin(th1);
            double x2 = x1 + l2 * Math.Cos(th1 + th2);
            double y2 = y1 + l2 * Math.Sin(th1 + th2);

            _sceneGroup.Children.Add(MakeLinkBox(new Point3D(0, 0, 0.02), new Point3D(x1, y1, 0.02), 0.032, Color.FromRgb(37, 99, 235)));
            _sceneGroup.Children.Add(MakeLinkBox(new Point3D(x1, y1, 0.05), new Point3D(x2, y2, 0.05), 0.026, Color.FromRgb(13, 148, 136)));
            _sceneGroup.Children.Add(MakeBox(new Point3D(x1, y1, 0.035), 0.05, 0.05, 0.05, Colors.Orange));
            _sceneGroup.Children.Add(MakeBox(new Point3D(x2, y2, 0.05), 0.04, 0.04, 0.04, Colors.Crimson));

            if (_targetX.HasValue && _targetY.HasValue)
                _sceneGroup.Children.Add(MakeBox(new Point3D(_targetX.Value, _targetY.Value, 0.01), 0.035, 0.035, 0.02, Colors.LimeGreen));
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
                0,2,1, 0,3,2, // bottom
                4,5,6, 4,6,7, // top
                0,1,5, 0,5,4, // front
                1,2,6, 1,6,5, // right
                2,3,7, 2,7,6, // back
                3,0,4, 3,4,7  // left
            };
            for (int i = 0; i < tris.Length; i++) mesh.TriangleIndices.Add(tris[i]);
            return new GeometryModel3D(mesh, new DiffuseMaterial(new SolidColorBrush(color)));
        }
    }
}
