// =====================================================================
// ENF OcsFFT — App / Views / RoboticsLabWindow.xaml.cs
// ---------------------------------------------------------------------
// Standalone World-Class Robotics 2D / 3D / AR-VR Spatial Twin Lab:
//   * Tab 1: 2D Planar Arm + Yoshikawa Manipulability Ellipsoid + S-Curve
//   * Tab 2: 3D 6-DOF D-H Arm + Numerical IK + Mouse Orbit Viewport3D
//   * Tab 3: AR / VR Spatial Arena + 360-deg LiDAR + ISO/TS 15066 Safety
//   * Tab 4: Differential-Drive Pure-Pursuit + Ziegler-Nichols PID Tuner
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core.Robotics;

namespace Enf.OcsFFT.App.Views
{
    public partial class RoboticsLabWindow : Window
    {
        private bool _eStopActive;
        private bool _suppressSliders;

        // 2D animation
        private DispatcherTimer _anim2dTimer;
        private JointTrajectory _animJ1;
        private JointTrajectory _animJ2;
        private int _animIdx;

        // 3D Camera Orbit state (Tab 2 & Tab 3)
        private double _cam3dYaw = -35.0, _cam3dPitch = 32.0, _cam3dDist = 1.65;
        private bool _cam3dDrag;
        private Point _cam3dStartPt;
        private double _cam3dStartYaw, _cam3dStartPitch;

        private double _camArYaw = -40.0, _camArPitch = 36.0, _camArDist = 2.05;
        private bool _camArDrag;
        private Point _camArStartPt;
        private double _camArStartYaw, _camArStartPitch;

        private MobilePathResult _lastMobileRes;
        private SpatialLidarSafetyResult _lastSpatialRes;

        public RoboticsLabWindow()
        {
            InitializeComponent();
            Loaded += delegate
            {
                SetupPlot(Rob2dTrajChart, "Time (s)", "Angle (deg) / Vel", AxisTickStyle.Time, AxisTickStyle.Plain);
                SetupPlot(RobPidChart, "Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                Solve2dArm();
                Render3d6DofArm();
                UpdateSpatialArena();
                RunMobileAndPid();
            };
        }

        private static void SetupPlot(NativeLinePlot plot, string xt, string yt, AxisTickStyle xs, AxisTickStyle ys)
        {
            if (plot == null) return;
            plot.SetAxisStyle(xt, yt, xs, ys);
            plot.AutoStickyZoom = true;
            plot.EnableMouseDragPan = true;
        }

        private void OnRobTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            int idx = RobMainTabs != null ? RobMainTabs.SelectedIndex : 0;
            if (idx == 0) Solve2dArm();
            else if (idx == 1) Render3d6DofArm();
            else if (idx == 2) UpdateSpatialArena();
            else if (idx == 3) RunMobileAndPid();
        }

        private void OnToggleEstop(object sender, RoutedEventArgs e)
        {
            _eStopActive = !_eStopActive;
            if (_anim2dTimer != null && _eStopActive) _anim2dTimer.Stop();
            if (RobEstopBtn != null)
            {
                RobEstopBtn.Content = _eStopActive ? "E-STOP LATCHED (CLICK RESET)" : "E-STOP";
                RobEstopBtn.Background = new SolidColorBrush(_eStopActive ? Color.FromRgb(220, 38, 38) : Color.FromRgb(185, 28, 28));
            }
            RobFooterText.Text = _eStopActive
                ? "E-STOP ACTIVE — all joint motion halted (ISO 10218 Category 0 Stop)."
                : "E-STOP cleared — servo drives re-enabled.";
        }

        private void OnResetAllPose(object sender, RoutedEventArgs e)
        {
            _eStopActive = false;
            if (RobEstopBtn != null) RobEstopBtn.Content = "E-STOP";
            _suppressSliders = true;
            if (RobJ1Slider != null) RobJ1Slider.Value = 25;
            if (RobJ2Slider != null) RobJ2Slider.Value = -25;
            if (RobJ3Slider != null) RobJ3Slider.Value = 65;
            if (RobJ4Slider != null) RobJ4Slider.Value = -35;
            if (RobJ5Slider != null) RobJ5Slider.Value = 45;
            if (RobJ6Slider != null) RobJ6Slider.Value = 0;
            _suppressSliders = false;
            Solve2dArm();
            Render3d6DofArm();
            UpdateSpatialArena();
            RunMobileAndPid();
        }

        // ==============================================================
        // TAB 1: 2D PLANAR ARM + YOSHIKAWA ELLIPSOID + S-CURVE
        // ==============================================================
        private void OnSolve2dArm(object sender, RoutedEventArgs e) { Solve2dArm(); }
        private void OnRob2dCanvasResize(object sender, SizeChangedEventArgs e) { if (IsLoaded) Solve2dArm(); }

        private void OnRob2dCanvasClick(object sender, MouseButtonEventArgs e)
        {
            if (Rob2dCanvas == null) return;
            double l1 = ParseD(Rob2dL1Box, 0.34), l2 = ParseD(Rob2dL2Box, 0.28);
            double rMax = Math.Max(0.2, l1 + l2);
            double w = Rob2dCanvas.ActualWidth, h = Rob2dCanvas.ActualHeight;
            if (w < 40 || h < 40) return;
            double scale = Math.Min(w, h) * 0.42 / rMax;
            Point p = e.GetPosition(Rob2dCanvas);
            double x = (p.X - w * 0.5) / scale;
            double y = (h * 0.5 - p.Y) / scale;
            Rob2dXBox.Text = x.ToString("F3", CultureInfo.InvariantCulture);
            Rob2dYBox.Text = y.ToString("F3", CultureInfo.InvariantCulture);
            Solve2dArm();
        }

        private void Solve2dArm()
        {
            if (Rob2dCanvas == null) return;
            double l1 = Math.Max(0.05, ParseD(Rob2dL1Box, 0.34));
            double l2 = Math.Max(0.05, ParseD(Rob2dL2Box, 0.28));
            double tx = ParseD(Rob2dXBox, 0.36);
            double ty = ParseD(Rob2dYBox, 0.24);
            bool elbowUp = Rob2dElbowUpCheck == null || Rob2dElbowUpCheck.IsChecked == true;

            IkResult2Link ik = KinematicsEngine2Link.TryIk(l1, l2, tx, ty, elbowUp);
            double th1 = ik.Reachable ? ik.Solution.Theta1 : Math.Atan2(ty, tx);
            double th2 = ik.Reachable ? ik.Solution.Theta2 : 0.0;

            PlanarManipulabilityResult ell = RoboticsLabWorldEngine.ComputePlanarManipulability(l1, l2, th1, th2);
            Draw2dArmScene(l1, l2, th1, th2, tx, ty, ik.Reachable, ell);

            double vMax = Math.Max(0.2, ParseD(Rob2dVmaxBox, 2.4));
            double aMax = Math.Max(0.5, ParseD(Rob2dAmaxBox, 8.0));
            JointTrajectory tr1 = SCurveProfile.Generate(0.0, th1 * 180.0 / Math.PI, vMax * 60.0, aMax * 60.0, aMax * 250.0, 0.01);
            JointTrajectory tr2 = SCurveProfile.Generate(0.0, th2 * 180.0 / Math.PI, vMax * 60.0, aMax * 60.0, aMax * 250.0, 0.01);
            _animJ1 = tr1;
            _animJ2 = tr2;

            if (Rob2dTrajChart != null)
            {
                Rob2dTrajChart.ClearAll();
                Rob2dTrajChart.SetParametricData(2, tr1.Time, tr1.Position);
                Rob2dTrajChart.SetParametricData(1, tr2.Time, tr2.Position);
                Rob2dTrajChart.SetParametricData(0, tr1.Time, tr1.Velocity);
                Rob2dTrajChart.ZoomExtents();
            }

            Point2D fk = KinematicsEngine2Link.Fk(l1, l2, th1, th2);
            double trDur = tr1.Time.Length > 0 ? tr1.Time[tr1.Time.Length - 1] : 0.0;
            if (Rob2dReadoutBox != null)
            {
                Rob2dReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "IK Status   : {0}\r\n" +
                    "Joints      : θ1 = {1:F2}° , θ2 = {2:F2}°\r\n" +
                    "FK End-Eff  : ({3:F3}, {4:F3}) m\r\n" +
                    "Yoshikawa w : {5:F4}  ({6})\r\n" +
                    "Ellipsoid   : σ1={7:F3}, σ2={8:F3}, cond={9:F2}\r\n" +
                    "S-Curve Dur : {10:F2} s ({11} pts @ 100 Hz)",
                    ik.Reachable ? "REACHABLE" : "CLAMPED (OUT OF WORKSPACE)",
                    th1 * 180.0 / Math.PI, th2 * 180.0 / Math.PI,
                    fk.X, fk.Y,
                    ell.YoshikawaIndex, ell.IsSingular ? "NEAR SINGULARITY!" : "Well-Conditioned",
                    ell.MajorAxis, ell.MinorAxis, ell.ConditionNumber,
                    trDur, tr1.Time.Length);
            }
        }

        private void OnAnimate2dArm(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            Solve2dArm();
            if (_animJ1 == null || _animJ1.Position.Length < 2) return;
            if (_anim2dTimer != null) _anim2dTimer.Stop();
            _animIdx = 0;
            _anim2dTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(22) };
            _anim2dTimer.Tick += delegate
            {
                if (_eStopActive || _animIdx >= _animJ1.Position.Length)
                {
                    _anim2dTimer.Stop();
                    return;
                }
                double l1 = ParseD(Rob2dL1Box, 0.34), l2 = ParseD(Rob2dL2Box, 0.28);
                double th1 = _animJ1.Position[_animIdx] * Math.PI / 180.0;
                double th2 = _animIdx < _animJ2.Position.Length ? _animJ2.Position[_animIdx] * Math.PI / 180.0 : 0.0;
                PlanarManipulabilityResult ell = RoboticsLabWorldEngine.ComputePlanarManipulability(l1, l2, th1, th2);
                Draw2dArmScene(l1, l2, th1, th2, ParseD(Rob2dXBox, 0.36), ParseD(Rob2dYBox, 0.24), true, ell);
                _animIdx += 2;
            };
            _anim2dTimer.Start();
        }

        private void Draw2dArmScene(double l1, double l2, double th1, double th2, double tx, double ty, bool reachable, PlanarManipulabilityResult ell)
        {
            Canvas c = Rob2dCanvas;
            c.Children.Clear();
            double w = c.ActualWidth, h = c.ActualHeight;
            if (w < 40 || h < 40) return;

            double rMax = Math.Max(0.2, l1 + l2);
            double rMin = Math.Abs(l1 - l2);
            double scale = Math.Min(w, h) * 0.42 / rMax;
            double cx = w * 0.5, cy = h * 0.5;

            // Workspace rings
            var outer = new Ellipse
            {
                Width = 2 * rMax * scale, Height = 2 * rMax * scale,
                Stroke = new SolidColorBrush(Color.FromArgb(80, 56, 189, 248)), StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            };
            Canvas.SetLeft(outer, cx - rMax * scale); Canvas.SetTop(outer, cy - rMax * scale);
            c.Children.Add(outer);

            if (rMin > 0.01)
            {
                var inner = new Ellipse
                {
                    Width = 2 * rMin * scale, Height = 2 * rMin * scale,
                    Stroke = new SolidColorBrush(Color.FromArgb(65, 248, 113, 113)), StrokeThickness = 1.0,
                    StrokeDashArray = new DoubleCollection { 3, 3 }
                };
                Canvas.SetLeft(inner, cx - rMin * scale); Canvas.SetTop(inner, cy - rMin * scale);
                c.Children.Add(inner);
            }

            // Grid axes
            c.Children.Add(new Line { X1 = 0, Y1 = cy, X2 = w, Y2 = cy, Stroke = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)), StrokeThickness = 1 });
            c.Children.Add(new Line { X1 = cx, Y1 = 0, X2 = cx, Y2 = h, Stroke = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)), StrokeThickness = 1 });

            double x1 = l1 * Math.Cos(th1), y1 = l1 * Math.Sin(th1);
            double x2 = x1 + l2 * Math.Cos(th1 + th2), y2 = y1 + l2 * Math.Sin(th1 + th2);
            Point p0 = new Point(cx, cy);
            Point p1 = new Point(cx + x1 * scale, cy - y1 * scale);
            Point p2 = new Point(cx + x2 * scale, cy - y2 * scale);

            // Yoshikawa Manipulability Ellipsoid around end-effector
            var poly = new Polygon
            {
                Fill = new SolidColorBrush(Color.FromArgb(50, 34, 211, 238)),
                Stroke = new SolidColorBrush(Color.FromRgb(34, 211, 238)),
                StrokeThickness = 1.4
            };
            double ellScale = scale * 0.35;
            double ca = Math.Cos(ell.MajorAngleRad), sa = Math.Sin(ell.MajorAngleRad);
            for (int k = 0; k < 36; k++)
            {
                double ang = 2.0 * Math.PI * k / 36.0;
                double ex = ell.MajorAxis * Math.Cos(ang);
                double ey = ell.MinorAxis * Math.Sin(ang);
                double rx = ex * ca - ey * sa;
                double ry = ex * sa + ey * ca;
                poly.Points.Add(new Point(p2.X + rx * ellScale, p2.Y - ry * ellScale));
            }
            c.Children.Add(poly);

            // Links
            c.Children.Add(new Line { X1 = p0.X, Y1 = p0.Y, X2 = p1.X, Y2 = p1.Y, Stroke = new SolidColorBrush(Color.FromRgb(255, 148, 48)), StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)), StrokeThickness = 6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });

            // Target marker
            Point pt = new Point(cx + tx * scale, cy - ty * scale);
            var tgt = new Ellipse { Width = 12, Height = 12, Stroke = new SolidColorBrush(reachable ? Color.FromRgb(74, 222, 128) : Color.FromRgb(248, 113, 113)), StrokeThickness = 2 };
            Canvas.SetLeft(tgt, pt.X - 6); Canvas.SetTop(tgt, pt.Y - 6);
            c.Children.Add(tgt);

            DrawJointDot(c, p0, 8, Color.FromRgb(226, 232, 240));
            DrawJointDot(c, p1, 7, Color.FromRgb(250, 204, 21));
            DrawJointDot(c, p2, 6, Color.FromRgb(74, 222, 128));
        }

        private static void DrawJointDot(Canvas c, Point p, double r, Color col)
        {
            var e = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = new SolidColorBrush(col), Stroke = Brushes.Black, StrokeThickness = 1 };
            Canvas.SetLeft(e, p.X - r); Canvas.SetTop(e, p.Y - r);
            c.Children.Add(e);
        }

        // ==============================================================
        // TAB 2: 3D 6-DOF D-H ARM + NUMERICAL IK + INTERACTIVE ORBIT 3D
        // ==============================================================
        private void OnRob6DofSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliders || !IsLoaded) return;
            Render3d6DofArm();
        }

        private void OnSolve6DofIk(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            double x = ParseD(Rob3dIkXBox, 0.45);
            double y = ParseD(Rob3dIkYBox, 0.22);
            double z = ParseD(Rob3dIkZBox, 0.48);
            double[] seed = Read6DofSliders();
            Arm6DofChainResult ik = RoboticsLabWorldEngine.Solve6DofPositionIk(x, y, z, seed);
            _suppressSliders = true;
            RobJ1Slider.Value = ik.JointAnglesDeg[0];
            RobJ2Slider.Value = ik.JointAnglesDeg[1];
            RobJ3Slider.Value = ik.JointAnglesDeg[2];
            RobJ4Slider.Value = ik.JointAnglesDeg[3];
            RobJ5Slider.Value = ik.JointAnglesDeg[4];
            RobJ6Slider.Value = ik.JointAnglesDeg[5];
            _suppressSliders = false;
            Render3d6DofArm(ik);
        }

        private double[] Read6DofSliders()
        {
            return new[]
            {
                RobJ1Slider != null ? RobJ1Slider.Value : 25.0,
                RobJ2Slider != null ? RobJ2Slider.Value : -25.0,
                RobJ3Slider != null ? RobJ3Slider.Value : 65.0,
                RobJ4Slider != null ? RobJ4Slider.Value : -35.0,
                RobJ5Slider != null ? RobJ5Slider.Value : 45.0,
                RobJ6Slider != null ? RobJ6Slider.Value : 0.0
            };
        }

        private void Render3d6DofArm()
        {
            Render3d6DofArm(null);
        }

        private void Render3d6DofArm(Arm6DofChainResult precomputed)
        {
            if (Rob3dViewport == null) return;
            double[] q = Read6DofSliders();
            if (RobJ1Val != null) RobJ1Val.Text = q[0].ToString("F0", CultureInfo.InvariantCulture) + "°";
            if (RobJ2Val != null) RobJ2Val.Text = q[1].ToString("F0", CultureInfo.InvariantCulture) + "°";
            if (RobJ3Val != null) RobJ3Val.Text = q[2].ToString("F0", CultureInfo.InvariantCulture) + "°";
            if (RobJ4Val != null) RobJ4Val.Text = q[3].ToString("F0", CultureInfo.InvariantCulture) + "°";
            if (RobJ5Val != null) RobJ5Val.Text = q[4].ToString("F0", CultureInfo.InvariantCulture) + "°";
            if (RobJ6Val != null) RobJ6Val.Text = q[5].ToString("F0", CultureInfo.InvariantCulture) + "°";

            Arm6DofChainResult fk = precomputed ?? RoboticsLabWorldEngine.Compute6DofFk(q);

            var grp = new Model3DGroup();
            grp.Children.Add(new AmbientLight(Color.FromRgb(120, 120, 130)));
            grp.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-0.4, 0.5, -1.0)));

            // Ground slab & calibration grid axes
            grp.Children.Add(MakeBox3D(new Point3D(0, 0, -0.015), 1.8, 1.8, 0.02, Color.FromRgb(20, 28, 42)));
            grp.Children.Add(MakeSegment3D(new Point3D(0, 0, 0.002), new Point3D(0.75, 0, 0.002), 0.008, Color.FromRgb(239, 68, 68)));
            grp.Children.Add(MakeSegment3D(new Point3D(0, 0, 0.002), new Point3D(0, 0.75, 0.002), 0.008, Color.FromRgb(34, 197, 94)));
            grp.Children.Add(MakeBox3D(new Point3D(0, 0, 0.025), 0.14, 0.14, 0.05, Color.FromRgb(71, 85, 105)));

            Color[] linkCols =
            {
                Color.FromRgb(249, 115, 22),
                Color.FromRgb(56, 189, 248),
                Color.FromRgb(168, 85, 247),
                Color.FromRgb(234, 179, 8),
                Color.FromRgb(20, 184, 166),
                Color.FromRgb(244, 63, 94)
            };
            double[] radii = { 0.048, 0.040, 0.034, 0.028, 0.024, 0.020 };

            for (int i = 0; i < 6; i++)
            {
                Point3D a = ToPt3(fk.JointPositions[i]);
                Point3D b = ToPt3(fk.JointPositions[i + 1]);
                grp.Children.Add(MakeSegment3D(a, b, radii[i], linkCols[i]));
                grp.Children.Add(MakeBox3D(b, radii[i] * 2.2, radii[i] * 2.2, radii[i] * 2.2, Color.FromRgb(226, 232, 240)));
            }

            // TCP Local Frame triad (Red=X, Green=Y, Blue=Z)
            Point3D tcp = ToPt3(fk.TcpPos);
            grp.Children.Add(MakeSegment3D(tcp, new Point3D(tcp.X + fk.TcpAxisX.X * 0.14, tcp.Y + fk.TcpAxisX.Y * 0.14, tcp.Z + fk.TcpAxisX.Z * 0.14), 0.008, Colors.Red));
            grp.Children.Add(MakeSegment3D(tcp, new Point3D(tcp.X + fk.TcpAxisY.X * 0.14, tcp.Y + fk.TcpAxisY.Y * 0.14, tcp.Z + fk.TcpAxisY.Z * 0.14), 0.008, Colors.LimeGreen));
            grp.Children.Add(MakeSegment3D(tcp, new Point3D(tcp.X + fk.TcpAxisZ.X * 0.14, tcp.Y + fk.TcpAxisZ.Y * 0.14, tcp.Z + fk.TcpAxisZ.Z * 0.14), 0.008, Colors.DeepSkyBlue));

            Rob3dViewport.Children.Clear();
            Rob3dViewport.Children.Add(new ModelVisual3D { Content = grp });
            UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.35);

            if (Rob3dReadoutBox != null)
            {
                Rob3dReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "6-DOF TCP Position : ({0:F3}, {1:F3}, {2:F3}) m\r\n" +
                    "TCP Z-Approach Vec : ({3:F2}, {4:F2}, {5:F2})\r\n" +
                    "IK Status          : {6} (err={7:F4} m)\r\n" +
                    "Joints (deg)       : [{8:F1}, {9:F1}, {10:F1}, {11:F1}, {12:F1}, {13:F1}]",
                    fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z,
                    fk.TcpAxisZ.X, fk.TcpAxisZ.Y, fk.TcpAxisZ.Z,
                    fk.IkConverged ? "CONVERGED" : "REACH LIMIT", fk.IkErrorMeters,
                    q[0], q[1], q[2], q[3], q[4], q[5]);
            }
        }

        // Camera Presets & Mouse Orbit for Tab 2
        private void OnCam3dIso(object sender, RoutedEventArgs e) { _cam3dYaw = -35; _cam3dPitch = 32; _cam3dDist = 1.65; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.35); }
        private void OnCam3dTop(object sender, RoutedEventArgs e) { _cam3dYaw = 0; _cam3dPitch = 88; _cam3dDist = 1.75; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.35); }
        private void OnCam3dFront(object sender, RoutedEventArgs e) { _cam3dYaw = 0; _cam3dPitch = 4; _cam3dDist = 1.65; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.35); }
        private void OnCam3dSide(object sender, RoutedEventArgs e) { _cam3dYaw = 90; _cam3dPitch = 4; _cam3dDist = 1.65; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.35); }

        private void OnRob3dMouseDown(object sender, MouseButtonEventArgs e)
        {
            _cam3dDrag = true; _cam3dStartPt = e.GetPosition(Rob3dViewport);
            _cam3dStartYaw = _cam3dYaw; _cam3dStartPitch = _cam3dPitch;
            Rob3dViewport.CaptureMouse();
        }
        private void OnRob3dMouseUp(object sender, MouseButtonEventArgs e) { _cam3dDrag = false; if (Rob3dViewport.IsMouseCaptured) Rob3dViewport.ReleaseMouseCapture(); }
        private void OnRob3dMouseMove(object sender, MouseEventArgs e)
        {
            if (!_cam3dDrag) return;
            Point p = e.GetPosition(Rob3dViewport);
            _cam3dYaw = _cam3dStartYaw - (p.X - _cam3dStartPt.X) * 0.45;
            _cam3dPitch = Math.Max(-45.0, Math.Min(88.0, _cam3dStartPitch + (p.Y - _cam3dStartPt.Y) * 0.35));
            UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.35);
        }
        private void OnRob3dWheel(object sender, MouseWheelEventArgs e)
        {
            _cam3dDist = Math.Max(0.55, Math.Min(4.5, _cam3dDist * (e.Delta > 0 ? 0.88 : 1.14)));
            UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.35);
            e.Handled = true;
        }

        // ==============================================================
        // TAB 3: AR / VR SPATIAL TWIN + 360-DEG LIDAR + ISO/TS 15066
        // ==============================================================
        private void OnUpdateSpatialArena(object sender, RoutedEventArgs e) { UpdateSpatialArena(); }
        private void OnLidarCanvasResize(object sender, SizeChangedEventArgs e) { if (IsLoaded) DrawLidar2d(); }
        private void OnArHudToggled(object sender, RoutedEventArgs e)
        {
            if (RobArHudPanel != null)
                RobArHudPanel.Visibility = (RobArHudCheck == null || RobArHudCheck.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateSpatialArena()
        {
            if (RobArViewport == null) return;
            Arm6DofChainResult fk = RoboticsLabWorldEngine.Compute6DofFk(Read6DofSliders());
            double opX = ParseD(RobOpXBox, 0.58), opY = ParseD(RobOpYBox, -0.22);
            double tcpSpd = Math.Max(0.05, ParseD(RobTcpSpeedBox, 0.85));
            double payload = Math.Max(0.0, ParseD(RobPayloadBox, 2.0));
            int rays = Math.Max(24, Math.Min(180, (int)Math.Round(ParseD(RobLidarRaysBox, 90))));

            var obstacles = new[]
            {
                new SpatialObstacle { Label = "Human Operator", X = opX, Y = opY, Z = 0.45, Radius = 0.16, IsHumanOperator = true },
                new SpatialObstacle { Label = "Conveyor Bin", X = -0.55, Y = 0.42, Z = 0.18, Radius = 0.18 },
                new SpatialObstacle { Label = "Safety Pillar", X = 0.48, Y = 0.62, Z = 0.35, Radius = 0.12 }
            };

            _lastSpatialRes = RoboticsLabWorldEngine.AnalyzeSpatialArena(fk.TcpPos, obstacles, 0.0, 0.0, 1.45, rays, tcpSpd, payload);

            // Render 3D Spatial AR/VR Scene
            var grp = new Model3DGroup();
            grp.Children.Add(new AmbientLight(Color.FromRgb(115, 130, 150)));
            grp.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-0.3, 0.6, -1.0)));

            // VR Horizon Floor Grid
            grp.Children.Add(MakeBox3D(new Point3D(0, 0, -0.02), 2.8, 2.8, 0.02, Color.FromRgb(12, 19, 32)));
            for (int g = -3; g <= 3; g++)
            {
                grp.Children.Add(MakeBox3D(new Point3D(g * 0.4, 0, -0.008), 0.006, 2.4, 0.004, Color.FromRgb(30, 58, 95)));
                grp.Children.Add(MakeBox3D(new Point3D(0, g * 0.4, -0.008), 2.4, 0.006, 0.004, Color.FromRgb(30, 58, 95)));
            }

            // Robot Arm in AR Twin
            for (int i = 0; i < 6; i++)
                grp.Children.Add(MakeSegment3D(ToPt3(fk.JointPositions[i]), ToPt3(fk.JointPositions[i + 1]), 0.026, Color.FromRgb(56, 189, 248)));

            // Obstacles & Operator color-coded by ISO safety zone
            Color opCol = _lastSpatialRes.SafetyZone == IsoSafetyZoneKind.EmergencyStopRed ? Color.FromRgb(239, 68, 68)
                : (_lastSpatialRes.SafetyZone == IsoSafetyZoneKind.ReducedSpeedYellow ? Color.FromRgb(250, 204, 21) : Color.FromRgb(34, 197, 94));
            foreach (SpatialObstacle ob in obstacles)
            {
                Color c = ob.IsHumanOperator ? opCol : Color.FromRgb(148, 163, 184);
                grp.Children.Add(MakeBox3D(new Point3D(ob.X, ob.Y, ob.Z * 0.5), ob.Radius * 1.8, ob.Radius * 1.8, ob.Z, c));
            }

            // AR Fiducial Tags in 3D space
            foreach (ArFiducialTag tag in _lastSpatialRes.ArTags)
                grp.Children.Add(MakeBox3D(new Point3D(tag.X, tag.Y, tag.Z), 0.07, 0.07, 0.012, Color.FromRgb(34, 211, 238)));

            RobArViewport.Children.Clear();
            RobArViewport.Children.Add(new ModelVisual3D { Content = grp });
            UpdateOrbitCamera(RobArViewport, _camArYaw, _camArPitch, _camArDist, 0.30);

            if (RobArHudText != null)
            {
                RobArHudText.Text = string.Format(CultureInfo.InvariantCulture,
                    "AR/VR DIGITAL TWIN HUD | ISO/TS 15066: {0} | Sep={1:F2}m | F_impact={2:F0}N\n" +
                    "TCP=({3:F2},{4:F2},{5:F2}) | Tag#204 Dist={6:F2}m | Tag#308 Dist={7:F2}m",
                    _lastSpatialRes.SafetyZone, _lastSpatialRes.MinObstacleDistM, _lastSpatialRes.ContactForceN,
                    fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z,
                    _lastSpatialRes.ArTags[1].DistanceToTcp, _lastSpatialRes.ArTags[2].DistanceToTcp);
            }
            if (RobSpatialReadoutBox != null) RobSpatialReadoutBox.Text = _lastSpatialRes.Summary;
            DrawLidar2d();
        }

        private void DrawLidar2d()
        {
            if (RobLidarCanvas == null || _lastSpatialRes == null) return;
            Canvas c = RobLidarCanvas;
            c.Children.Clear();
            double w = c.ActualWidth, h = c.ActualHeight;
            if (w < 40 || h < 40) return;

            double cx = w * 0.5, cy = h * 0.5;
            double scale = Math.Min(w, h) * 0.42 / 1.45;

            // Safety rings: 0.30m (Red E-Stop), 0.65m (Yellow Slowdown), 1.05m (Green Safe)
            DrawRing(c, cx, cy, 1.05 * scale, Color.FromArgb(110, 34, 197, 94));
            DrawRing(c, cx, cy, 0.65 * scale, Color.FromArgb(140, 250, 204, 21));
            DrawRing(c, cx, cy, 0.30 * scale, Color.FromArgb(170, 239, 68, 68));

            for (int i = 0; i < _lastSpatialRes.RayAnglesDeg.Length; i++)
            {
                Point pHit = new Point(cx + _lastSpatialRes.HitX[i] * scale, cy - _lastSpatialRes.HitY[i] * scale);
                bool hit = _lastSpatialRes.HasHit[i];
                c.Children.Add(new Line
                {
                    X1 = cx, Y1 = cy, X2 = pHit.X, Y2 = pHit.Y,
                    Stroke = new SolidColorBrush(hit ? Color.FromArgb(130, 248, 113, 113) : Color.FromArgb(40, 56, 189, 248)),
                    StrokeThickness = hit ? 1.3 : 0.8
                });
                if (hit) DrawJointDot(c, pHit, 3.0, Color.FromRgb(248, 113, 113));
            }
            DrawJointDot(c, new Point(cx, cy), 5.0, Color.FromRgb(56, 189, 248));
        }

        private static void DrawRing(Canvas c, double cx, double cy, double r, Color col)
        {
            var el = new Ellipse { Width = 2 * r, Height = 2 * r, Stroke = new SolidColorBrush(col), StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 4, 3 } };
            Canvas.SetLeft(el, cx - r); Canvas.SetTop(el, cy - r);
            c.Children.Add(el);
        }

        private void OnRobArMouseDown(object sender, MouseButtonEventArgs e)
        {
            _camArDrag = true; _camArStartPt = e.GetPosition(RobArViewport);
            _camArStartYaw = _camArYaw; _camArStartPitch = _camArPitch;
            RobArViewport.CaptureMouse();
        }
        private void OnRobArMouseUp(object sender, MouseButtonEventArgs e) { _camArDrag = false; if (RobArViewport.IsMouseCaptured) RobArViewport.ReleaseMouseCapture(); }
        private void OnRobArMouseMove(object sender, MouseEventArgs e)
        {
            if (!_camArDrag) return;
            Point p = e.GetPosition(RobArViewport);
            _camArYaw = _camArStartYaw - (p.X - _camArStartPt.X) * 0.45;
            _camArPitch = Math.Max(-45.0, Math.Min(88.0, _camArStartPitch + (p.Y - _camArStartPt.Y) * 0.35));
            UpdateOrbitCamera(RobArViewport, _camArYaw, _camArPitch, _camArDist, 0.30);
        }
        private void OnRobArWheel(object sender, MouseWheelEventArgs e)
        {
            _camArDist = Math.Max(0.75, Math.Min(5.0, _camArDist * (e.Delta > 0 ? 0.88 : 1.14)));
            UpdateOrbitCamera(RobArViewport, _camArYaw, _camArPitch, _camArDist, 0.30);
            e.Handled = true;
        }

        // ==============================================================
        // TAB 4: MOBILE ROBOT (PURE-PURSUIT) & ZIEGLER-NICHOLS PID TUNER
        // ==============================================================
        private void OnAutoTunePid(object sender, RoutedEventArgs e)
        {
            double wn = Math.Max(0.5, ParseD(RobPlantWnBox, 6.0));
            double zeta = Math.Max(0.1, ParseD(RobPlantZetaBox, 0.55));
            var plant = new SecondOrderPlant { NaturalFreqRadS = wn, DampingRatio = zeta };
            double dt = 0.01;
            var openResp = new double[250];
            for (int i = 0; i < openResp.Length; i++) openResp[i] = plant.Step(1.0, dt);
            ZnParams zn = ZieglerNichols.FitReactionCurve(openResp, dt, 1.0);
            PidGains tuned = ZieglerNichols.PidTuning(zn.L, zn.T, zn.StaticGainK);
            RobPidKpBox.Text = tuned.Kp.ToString("F2", CultureInfo.InvariantCulture);
            RobPidKiBox.Text = tuned.Ki.ToString("F2", CultureInfo.InvariantCulture);
            RobPidKdBox.Text = tuned.Kd.ToString("F2", CultureInfo.InvariantCulture);
            RunMobileAndPid();
        }

        private void OnRunMobileAndPid(object sender, RoutedEventArgs e) { RunMobileAndPid(); }
        private void OnMobCanvasResize(object sender, SizeChangedEventArgs e) { if (IsLoaded) DrawMobilePath(); }

        private void RunMobileAndPid()
        {
            double ld = ParseD(RobMobLookBox, 0.35);
            double spd = ParseD(RobMobSpeedBox, 0.75);
            double[] wx = { 0.0, 0.8, 1.8, 2.5, 2.2, 1.0, 0.3 };
            double[] wy = { 0.0, 0.1, 0.8, 1.8, 2.5, 2.3, 1.4 };
            _lastMobileRes = RoboticsLabWorldEngine.SimulateDifferentialDrive(wx, wy, ld, spd, 0.04);
            DrawMobilePath();

            // Closed-loop PID Step Response
            double kp = ParseD(RobPidKpBox, 18.0), ki = ParseD(RobPidKiBox, 24.0), kd = ParseD(RobPidKdBox, 2.8);
            double wn = Math.Max(0.5, ParseD(RobPlantWnBox, 6.0)), zeta = Math.Max(0.1, ParseD(RobPlantZetaBox, 0.55));
            var plant = new SecondOrderPlant { NaturalFreqRadS = wn, DampingRatio = zeta };
            var pid = new PidController { Kp = kp, Ki = ki, Kd = kd, UMin = -25.0, UMax = 25.0 };
            int n = 260;
            double dt = 0.01;
            var tArr = new double[n];
            var yArr = new double[n];
            var rArr = new double[n];
            double y = 0.0;
            for (int i = 0; i < n; i++)
            {
                tArr[i] = i * dt;
                rArr[i] = 1.0;
                double u = pid.Update(1.0, y, dt);
                y = plant.Step(u, dt);
                yArr[i] = y;
            }
            StepResponse sr = StepMetrics.Analyze(yArr, dt, 1.0);

            if (RobPidChart != null)
            {
                RobPidChart.ClearAll();
                RobPidChart.SetParametricData(2, tArr, yArr);
                RobPidChart.SetParametricData(4, tArr, rArr);
                RobPidChart.ZoomExtents();
            }

            if (RobMobReadoutBox != null)
            {
                RobMobReadoutBox.Text = _lastMobileRes.Summary + "\r\n\r\n" + string.Format(CultureInfo.InvariantCulture,
                    "Servo PID (Kp={0:F2}, Ki={1:F2}, Kd={2:F2})\r\n" +
                    "Rise Time={3:F3} s | Overshoot={4:F2}% | Settling={5:F3} s | SSE={6:F4}",
                    kp, ki, kd, sr.RiseTime, sr.OvershootPct, sr.SettlingTime2Pct, sr.SteadyStateError);
            }
        }

        private void DrawMobilePath()
        {
            if (RobMobCanvas == null || _lastMobileRes == null) return;
            Canvas c = RobMobCanvas;
            c.Children.Clear();
            double w = c.ActualWidth, h = c.ActualHeight;
            if (w < 40 || h < 40) return;

            double scale = Math.Min(w / 3.2, h / 3.0);
            double ox = w * 0.14, oy = h * 0.88;

            double[] wx = { 0.0, 0.8, 1.8, 2.5, 2.2, 1.0, 0.3 };
            double[] wy = { 0.0, 0.1, 0.8, 1.8, 2.5, 2.3, 1.4 };
            var refPoly = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(148, 163, 184)), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 } };
            for (int i = 0; i < wx.Length; i++) refPoly.Points.Add(new Point(ox + wx[i] * scale, oy - wy[i] * scale));
            c.Children.Add(refPoly);

            var track = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(34, 211, 238)), StrokeThickness = 2.4 };
            for (int i = 0; i < _lastMobileRes.RobotX.Length; i++)
                track.Points.Add(new Point(ox + _lastMobileRes.RobotX[i] * scale, oy - _lastMobileRes.RobotY[i] * scale));
            c.Children.Add(track);

            int last = _lastMobileRes.RobotX.Length - 1;
            if (last >= 0)
                DrawJointDot(c, new Point(ox + _lastMobileRes.RobotX[last] * scale, oy - _lastMobileRes.RobotY[last] * scale), 6.5, Color.FromRgb(74, 222, 128));
        }

        // ==============================================================
        // 3D GEOMETRY & CAMERA HELPERS
        // ==============================================================
        private static void UpdateOrbitCamera(Viewport3D vp, double yawDeg, double pitchDeg, double dist, double targetZ)
        {
            double y = yawDeg * Math.PI / 180.0;
            double p = pitchDeg * Math.PI / 180.0;
            double cp = Math.Cos(p), sp = Math.Sin(p);
            double cx = dist * cp * Math.Cos(y);
            double cy = dist * cp * Math.Sin(y);
            double cz = targetZ + dist * sp;
            vp.Camera = new PerspectiveCamera(
                new Point3D(cx, cy, cz),
                new Vector3D(-cx, -cy, targetZ - cz),
                new Vector3D(0, 0, 1),
                45.0);
        }

        private static Point3D ToPt3(Point3DInfo p) { return new Point3D(p.X, p.Y, p.Z); }

        private static GeometryModel3D MakeBox3D(Point3D center, double sx, double sy, double sz, Color col)
        {
            var mesh = new MeshGeometry3D();
            double hx = sx * 0.5, hy = sy * 0.5, hz = sz * 0.5;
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
            int[] tris = { 0,2,1, 0,3,2, 4,5,6, 4,6,7, 0,1,5, 0,5,4, 1,2,6, 1,6,5, 2,3,7, 2,7,6, 3,0,4, 3,4,7 };
            foreach (int t in tris) mesh.TriangleIndices.Add(t);
            return new GeometryModel3D(mesh, new DiffuseMaterial(new SolidColorBrush(col)));
        }

        private static GeometryModel3D MakeSegment3D(Point3D a, Point3D b, double radius, Color col)
        {
            Vector3D d = b - a;
            double len = d.Length;
            if (len < 1e-6) return MakeBox3D(a, radius, radius, radius, col);
            d.Normalize();
            Vector3D up = Math.Abs(d.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            Vector3D u = Vector3D.CrossProduct(d, up); u.Normalize();
            Vector3D v = Vector3D.CrossProduct(u, d); v.Normalize();
            u *= radius; v *= radius;

            var mesh = new MeshGeometry3D();
            Point3D[] ringA = { a - u - v, a + u - v, a + u + v, a - u + v };
            Point3D[] ringB = { b - u - v, b + u - v, b + u + v, b - u + v };
            foreach (Point3D pt in ringA) mesh.Positions.Add(pt);
            foreach (Point3D pt in ringB) mesh.Positions.Add(pt);
            int[] tris = { 0,1,5, 0,5,4, 1,2,6, 1,6,5, 2,3,7, 2,7,6, 3,0,4, 3,4,7, 4,5,6, 4,6,7, 0,2,1, 0,3,2 };
            foreach (int t in tris) mesh.TriangleIndices.Add(t);
            return new GeometryModel3D(mesh, new DiffuseMaterial(new SolidColorBrush(col)));
        }

        private static double ParseD(TextBox box, double fallback)
        {
            if (box == null) return fallback;
            double v;
            return double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
