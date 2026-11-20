// =====================================================================
// ENF OcsFFT — App / Views / RoboticsLabWindow.xaml.cs
// ---------------------------------------------------------------------
// Standalone World-Class Robotics 2D / 3D / VR-AR Digital Twin Lab:
//   * Tab 1: 2D Planar Arm + Yoshikawa Manipulability Ellipsoid + S-Curve
//   * Tab 2: 3D 6-DOF D-H Studio Arm (UR5e/KUKA/Desktop) + Parallel
//            Gripper + Pick & Place Cycle + Gravity Torques + Collision
//   * Tab 3: VR Stereo HMD (Side-by-Side IPD) / Eye-in-Hand / Studio AR
//            Digital Twin + 3D Laser LiDAR + Human Operator + ISO/TS 15066
//   * Tab 4: Coulter Pure-Pursuit Mobile Robot + Ziegler-Nichols PID
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Robotics;
using Enf.OcsFFT.Core.Robotics;

namespace Enf.OcsFFT.App.Views
{
    public partial class RoboticsLabWindow : Window
    {
        private bool _eStopActive;
        private bool _suppressSliders;
        private readonly double[] _frozenPoseDeg = { 25.0, -25.0, 65.0, -35.0, 45.0, 0.0 };
        private bool _frozenGripClosed;

        // 2D animation
        private DispatcherTimer _anim2dTimer;
        private JointTrajectory _animJ1;
        private JointTrajectory _animJ2;
        private Stopwatch _anim2dSw;

        // 3D Pick & Place animation + Quintic trajectory + TCP trail
        private DispatcherTimer _pickPlaceTimer;
        private PickPlaceKeyframe[] _pickPlaceFrames;
        private int _pickPlaceIdx;
        private DispatcherTimer _quinticTimer;
        private QuinticTrajectoryFrame[] _quinticFrames;
        private int _quinticIdx;
        private bool _carryingWorkpiece;
        private string _pickPlacePhase = "Manual";
        private readonly List<Point3D> _tcpTrail = new List<Point3D>();

        // 3D Camera Orbit state (Tab 2 & Tab 3)
        private double _cam3dYaw = -38.0, _cam3dPitch = 30.0, _cam3dDist = 1.65;
        private bool _cam3dDrag;
        private Point _cam3dStartPt;
        private double _cam3dStartYaw, _cam3dStartPitch;

        private double _camArYaw = -42.0, _camArPitch = 32.0, _camArDist = 2.15;
        private bool _camArDrag;
        private Point _camArStartPt;
        private double _camArStartYaw, _camArStartPitch;

        private MobilePathResult _lastMobileRes;
        private SpatialLidarSafetyResult _lastSpatialRes;
        private readonly NativeLinePlot RobPidChart = new NativeLinePlot();

        public RoboticsLabWindow()
        {
            InitializeComponent();
            if (RobPidAndSlamHost != null) RobPidAndSlamHost.HostContent = RobPidChart;
            Loaded += delegate
            {
                SetupPlot(Rob2dTrajChart, "Time (s)", "Angle (deg) / Vel", AxisTickStyle.Time, AxisTickStyle.Plain);
                SetupPlot(RobPidChart, "Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                InitializeRobAdvCharts();
                Solve2dArm();
                Render3d6DofArm();
                UpdateSpatialArena();
                RunMobileAndPid();
                RefreshRobCatalogList();
                RunRobAdvModule();
            };
            Closed += delegate { StopAllRoboticsTimers(); };
        }

        private void StopAllRoboticsTimers()
        {
            if (_anim2dTimer != null) _anim2dTimer.Stop();
            if (_pickPlaceTimer != null) _pickPlaceTimer.Stop();
            if (_quinticTimer != null) _quinticTimer.Stop();
            StopRoboticsAdvancedTimers();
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
            else if (idx == 4) { RefreshRobCatalogList(); RunRobAdvModule(); }
        }

        private void SetPoseControlsEnabled(bool enabled)
        {
            if (RobJ1Slider != null) RobJ1Slider.IsEnabled = enabled;
            if (RobJ2Slider != null) RobJ2Slider.IsEnabled = enabled;
            if (RobJ3Slider != null) RobJ3Slider.IsEnabled = enabled;
            if (RobJ4Slider != null) RobJ4Slider.IsEnabled = enabled;
            if (RobJ5Slider != null) RobJ5Slider.IsEnabled = enabled;
            if (RobJ6Slider != null) RobJ6Slider.IsEnabled = enabled;
            if (RobGripClosedCheck != null) RobGripClosedCheck.IsEnabled = enabled;
        }

        private void OnToggleEstop(object sender, RoutedEventArgs e)
        {
            _eStopActive = !_eStopActive;
            if (_eStopActive)
            {
                StopAllRoboticsTimers();
                _frozenPoseDeg[0] = RobJ1Slider != null ? RobJ1Slider.Value : _frozenPoseDeg[0];
                _frozenPoseDeg[1] = RobJ2Slider != null ? RobJ2Slider.Value : _frozenPoseDeg[1];
                _frozenPoseDeg[2] = RobJ3Slider != null ? RobJ3Slider.Value : _frozenPoseDeg[2];
                _frozenPoseDeg[3] = RobJ4Slider != null ? RobJ4Slider.Value : _frozenPoseDeg[3];
                _frozenPoseDeg[4] = RobJ5Slider != null ? RobJ5Slider.Value : _frozenPoseDeg[4];
                _frozenPoseDeg[5] = RobJ6Slider != null ? RobJ6Slider.Value : _frozenPoseDeg[5];
                _frozenGripClosed = RobGripClosedCheck != null && RobGripClosedCheck.IsChecked == true;
            }
            SetPoseControlsEnabled(!_eStopActive);
            if (RobEstopBtn != null)
            {
                RobEstopBtn.Content = _eStopActive ? "SIM STOP ACTIVE (CLICK RESET)" : "SIM PAUSE / STOP";
                RobEstopBtn.Background = new SolidColorBrush(_eStopActive ? Color.FromRgb(220, 38, 38) : Color.FromRgb(185, 28, 28));
            }
            RobFooterText.Text = _eStopActive
                ? "SIMULATION STOP ACTIVE — simulated motion timers & sliders paused (non-safety-rated software pause; not a hardware ISO 10218 E-Stop)."
                : "Simulation stop cleared — simulated motion resumed.";
        }

        private void OnResetAllPose(object sender, RoutedEventArgs e)
        {
            _eStopActive = false;
            SetPoseControlsEnabled(true);
            _carryingWorkpiece = false;
            _pickPlacePhase = "Manual";
            _tcpTrail.Clear();
            StopAllRoboticsTimers();
            if (RobEstopBtn != null) RobEstopBtn.Content = "SIM PAUSE / STOP";
            _suppressSliders = true;
            if (RobJ1Slider != null) RobJ1Slider.Value = 25;
            if (RobJ2Slider != null) RobJ2Slider.Value = -25;
            if (RobJ3Slider != null) RobJ3Slider.Value = 65;
            if (RobJ4Slider != null) RobJ4Slider.Value = -35;
            if (RobJ5Slider != null) RobJ5Slider.Value = 45;
            if (RobJ6Slider != null) RobJ6Slider.Value = 0;
            if (RobGripClosedCheck != null) RobGripClosedCheck.IsChecked = false;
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
            double th1, th2;
            if (ik.Reachable)
            {
                th1 = ik.Solution.Theta1;
                th2 = ik.Solution.Theta2;
            }
            else
            {
                double rTarget = Math.Sqrt(tx * tx + ty * ty);
                double rMin = Math.Abs(l1 - l2);
                if (rTarget < rMin)
                {
                    // Clamp to inner annular workspace boundary |l1 - l2| (folded elbow)
                    th2 = Math.PI;
                    th1 = Math.Atan2(ty, tx) - (l1 >= l2 ? 0.0 : Math.PI);
                }
                else
                {
                    // Clamp to outer circular workspace boundary l1 + l2 (extended elbow)
                    th2 = 0.0;
                    th1 = Math.Atan2(ty, tx);
                }
            }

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
            double tDur1 = tr1.Time.Length > 0 ? tr1.Time[tr1.Time.Length - 1] : 0.0;
            double tDur2 = tr2.Time.Length > 0 ? tr2.Time[tr2.Time.Length - 1] : 0.0;
            double trDur = Math.Max(tDur1, tDur2);
            if (Rob2dReadoutBox != null)
            {
                Rob2dReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "IK Status   : {0}\r\n" +
                    "Joints      : θ1 = {1:F2}° , θ2 = {2:F2}°\r\n" +
                    "FK End-Eff  : ({3:F3}, {4:F3}) m\r\n" +
                    "Yoshikawa w : {5:F4}  ({6})\r\n" +
                    "Ellipsoid   : σ1={7:F3}, σ2={8:F3}, cond={9:F2}\r\n" +
                    "S-Curve Dur : {10:F2} s (J1={11:F2}s, J2={12:F2}s @ 100 Hz)",
                    ik.Reachable ? "REACHABLE" : "CLAMPED (OUT OF WORKSPACE)",
                    th1 * 180.0 / Math.PI, th2 * 180.0 / Math.PI,
                    fk.X, fk.Y,
                    ell.YoshikawaIndex, ell.IsSingular ? "NEAR SINGULARITY!" : "Well-Conditioned",
                    ell.MajorAxis, ell.MinorAxis, ell.ConditionNumber,
                    trDur, tDur1, tDur2);
            }
        }

        private static double SampleTrajectoryAtTime(JointTrajectory tr, double tSec)
        {
            if (tr == null || tr.Time == null || tr.Position == null || tr.Time.Length == 0) return 0.0;
            int n = tr.Time.Length;
            if (tSec <= tr.Time[0]) return tr.Position[0];
            if (tSec >= tr.Time[n - 1]) return tr.Position[n - 1];
            for (int i = 1; i < n; i++)
            {
                if (tr.Time[i] >= tSec)
                {
                    double dt = tr.Time[i] - tr.Time[i - 1];
                    double alpha = dt > 1e-12 ? (tSec - tr.Time[i - 1]) / dt : 1.0;
                    return tr.Position[i - 1] + alpha * (tr.Position[i] - tr.Position[i - 1]);
                }
            }
            return tr.Position[n - 1];
        }

        private void OnAnimate2dArm(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            Solve2dArm();
            if (_animJ1 == null || _animJ2 == null || _animJ1.Time.Length < 2 || _animJ2.Time.Length < 2) return;
            if (_anim2dTimer != null) _anim2dTimer.Stop();
            double totalDur = Math.Max(
                _animJ1.Time[_animJ1.Time.Length - 1],
                _animJ2.Time[_animJ2.Time.Length - 1]);
            _anim2dSw = Stopwatch.StartNew();
            _anim2dTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(22) };
            _anim2dTimer.Tick += delegate
            {
                double tNow = _anim2dSw != null ? _anim2dSw.Elapsed.TotalSeconds : totalDur;
                if (_eStopActive || tNow >= totalDur)
                {
                    _anim2dTimer.Stop();
                    if (!_eStopActive)
                    {
                        double l1F = Math.Max(0.05, ParseD(Rob2dL1Box, 0.34));
                        double l2F = Math.Max(0.05, ParseD(Rob2dL2Box, 0.28));
                        double th1F = SampleTrajectoryAtTime(_animJ1, totalDur) * Math.PI / 180.0;
                        double th2F = SampleTrajectoryAtTime(_animJ2, totalDur) * Math.PI / 180.0;
                        PlanarManipulabilityResult ellF = RoboticsLabWorldEngine.ComputePlanarManipulability(l1F, l2F, th1F, th2F);
                        Draw2dArmScene(l1F, l2F, th1F, th2F, ParseD(Rob2dXBox, 0.36), ParseD(Rob2dYBox, 0.24), true, ellF);
                    }
                    return;
                }
                double l1 = Math.Max(0.05, ParseD(Rob2dL1Box, 0.34));
                double l2 = Math.Max(0.05, ParseD(Rob2dL2Box, 0.28));
                double th1 = SampleTrajectoryAtTime(_animJ1, tNow) * Math.PI / 180.0;
                double th2 = SampleTrajectoryAtTime(_animJ2, tNow) * Math.PI / 180.0;
                PlanarManipulabilityResult ell = RoboticsLabWorldEngine.ComputePlanarManipulability(l1, l2, th1, th2);
                Draw2dArmScene(l1, l2, th1, th2, ParseD(Rob2dXBox, 0.36), ParseD(Rob2dYBox, 0.24), true, ell);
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

            c.Children.Add(new Line { X1 = 0, Y1 = cy, X2 = w, Y2 = cy, Stroke = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)), StrokeThickness = 1 });
            c.Children.Add(new Line { X1 = cx, Y1 = 0, X2 = cx, Y2 = h, Stroke = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)), StrokeThickness = 1 });

            double x1 = l1 * Math.Cos(th1), y1 = l1 * Math.Sin(th1);
            double x2 = x1 + l2 * Math.Cos(th1 + th2), y2 = y1 + l2 * Math.Sin(th1 + th2);
            Point p0 = new Point(cx, cy);
            Point p1 = new Point(cx + x1 * scale, cy - y1 * scale);
            Point p2 = new Point(cx + x2 * scale, cy - y2 * scale);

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

            c.Children.Add(new Line { X1 = p0.X, Y1 = p0.Y, X2 = p1.X, Y2 = p1.Y, Stroke = new SolidColorBrush(Color.FromRgb(255, 148, 48)), StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)), StrokeThickness = 6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });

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
        // TAB 2: 3D 6-DOF STUDIO ARM + PICK & PLACE + TORQUES + COLLISION
        // ==============================================================
        private Robot6DofPreset CurrentPreset
        {
            get
            {
                int idx = RobModelPresetCombo != null ? RobModelPresetCombo.SelectedIndex : 0;
                if (idx == 1) return Robot6DofPreset.KukaKr6;
                if (idx == 2) return Robot6DofPreset.DesktopArm;
                return Robot6DofPreset.Ur5eCobot;
            }
        }

        private void OnRobPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            _tcpTrail.Clear();
            Render3d6DofArm();
        }

        private void OnRobVisualToggle(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) Render3d6DofArm();
        }

        private void OnClearTcpTrail(object sender, RoutedEventArgs e)
        {
            _tcpTrail.Clear();
            Render3d6DofArm();
        }

        private void OnRob6DofSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliders || !IsLoaded) return;
            if (_eStopActive)
            {
                _suppressSliders = true;
                if (RobJ1Slider != null) RobJ1Slider.Value = _frozenPoseDeg[0];
                if (RobJ2Slider != null) RobJ2Slider.Value = _frozenPoseDeg[1];
                if (RobJ3Slider != null) RobJ3Slider.Value = _frozenPoseDeg[2];
                if (RobJ4Slider != null) RobJ4Slider.Value = _frozenPoseDeg[3];
                if (RobJ5Slider != null) RobJ5Slider.Value = _frozenPoseDeg[4];
                if (RobJ6Slider != null) RobJ6Slider.Value = _frozenPoseDeg[5];
                _suppressSliders = false;
                if (RobFooterText != null)
                    RobFooterText.Text = "SIMULATION STOP ACTIVE — clear Sim Stop before moving simulated joints.";
                return;
            }
            _pickPlacePhase = "Manual";
            Render3d6DofArm();
        }

        private void OnSolve6DofIk(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            double x = ParseD(Rob3dIkXBox, 0.45);
            double y = ParseD(Rob3dIkYBox, 0.22);
            double z = ParseD(Rob3dIkZBox, 0.48);
            double payload = Math.Max(0.0, ParseD(Rob3dPayloadBox, 1.5));
            Arm6DofChainResult ik = RoboticsLabWorldEngine.Solve6DofPositionIk(x, y, z, Read6DofSliders(), CurrentPreset, payload);
            if (!ik.IkConverged)
            {
                if (Rob3dReadoutBox != null)
                    Rob3dReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                        "IK FAILED (Target=({0:F3},{1:F3},{2:F3}) m, Residual={3:F4} m >= 0.025 m) — target unreachable or blocked by joint limits; sliders unchanged.",
                        x, y, z, ik.IkErrorMeters);
                if (RobFooterText != null)
                    RobFooterText.Text = string.Format(CultureInfo.InvariantCulture, "6-DOF IK failed to converge (err={0:F4} m).", ik.IkErrorMeters);
                return;
            }
            _suppressSliders = true;
            RobJ1Slider.Value = ik.JointAnglesDeg[0];
            RobJ2Slider.Value = ik.JointAnglesDeg[1];
            RobJ3Slider.Value = ik.JointAnglesDeg[2];
            RobJ4Slider.Value = ik.JointAnglesDeg[3];
            RobJ5Slider.Value = ik.JointAnglesDeg[4];
            RobJ6Slider.Value = ik.JointAnglesDeg[5];
            _suppressSliders = false;
            _pickPlacePhase = "IK Target";
            // Recompute FK from the actual clamped UI slider values so display & telemetry match
            Render3d6DofArm(null);
        }

        private void OnQuinticMoveToTarget(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            double x = ParseD(Rob3dIkXBox, 0.45);
            double y = ParseD(Rob3dIkYBox, 0.22);
            double z = ParseD(Rob3dIkZBox, 0.48);
            double payload = Math.Max(0.0, ParseD(Rob3dPayloadBox, 1.5));
            double[] startQ = Read6DofSliders();
            Arm6DofChainResult ik = RoboticsLabWorldEngine.Solve6DofPositionIk(x, y, z, startQ, CurrentPreset, payload);
            if (!ik.IkConverged)
            {
                if (Rob3dReadoutBox != null)
                    Rob3dReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                        "Quintic Move ABORTED: IK did not converge for ({0:F3},{1:F3},{2:F3}) m (err={3:F4} m).",
                        x, y, z, ik.IkErrorMeters);
                return;
            }
            _quinticFrames = RoboticsLabWorldEngine.PlanQuinticJointTrajectory(startQ, ik.JointAnglesDeg, 1.6, 48, CurrentPreset, payload);
            if (_quinticFrames == null || _quinticFrames.Length == 0) return;
            if (_pickPlaceTimer != null) _pickPlaceTimer.Stop();
            if (_quinticTimer != null) _quinticTimer.Stop();
            _quinticIdx = 0;
            _quinticTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _quinticTimer.Tick += delegate
            {
                if (_eStopActive || _quinticIdx >= _quinticFrames.Length)
                {
                    _quinticTimer.Stop();
                    return;
                }
                QuinticTrajectoryFrame fr = _quinticFrames[_quinticIdx++];
                _pickPlacePhase = string.Format(CultureInfo.InvariantCulture, "Quintic t={0:F2}s (τ_max={1:F1} N·m)", fr.TimeSec, fr.MaxTorqueNm);
                _suppressSliders = true;
                RobJ1Slider.Value = fr.JointsDeg[0];
                RobJ2Slider.Value = fr.JointsDeg[1];
                RobJ3Slider.Value = fr.JointsDeg[2];
                RobJ4Slider.Value = fr.JointsDeg[3];
                RobJ5Slider.Value = fr.JointsDeg[4];
                RobJ6Slider.Value = fr.JointsDeg[5];
                _suppressSliders = false;
                Render3d6DofArm();
            };
            _quinticTimer.Start();
        }

        private void OnPlayPickPlace(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            _tcpTrail.Clear();
            _pickPlaceFrames = RoboticsLabWorldEngine.BuildPickAndPlaceCycle(
                Read6DofSliders(), CurrentPreset,
                new Point3DInfo(0.42, -0.28, 0.16),
                new Point3DInfo(0.38, 0.30, 0.16));
            if (_pickPlaceFrames == null || _pickPlaceFrames.Length == 0) return;
            PickPlaceKeyframe lastKf = _pickPlaceFrames[_pickPlaceFrames.Length - 1];
            if (lastKf.IkFailed)
            {
                if (Rob3dReadoutBox != null)
                    Rob3dReadoutBox.Text = "Pick & Place ABORTED: " + lastKf.FailureReason;
                if (RobFooterText != null)
                    RobFooterText.Text = lastKf.FailureReason;
                return;
            }
            if (_pickPlaceTimer != null) _pickPlaceTimer.Stop();
            _pickPlaceIdx = 0;
            _pickPlaceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _pickPlaceTimer.Tick += delegate
            {
                if (_eStopActive || _pickPlaceIdx >= _pickPlaceFrames.Length)
                {
                    _pickPlaceTimer.Stop();
                    _carryingWorkpiece = false;
                    return;
                }
                PickPlaceKeyframe kf = _pickPlaceFrames[_pickPlaceIdx++];
                _carryingWorkpiece = kf.CarryingWorkpiece;
                _pickPlacePhase = kf.PhaseLabel;
                _suppressSliders = true;
                RobJ1Slider.Value = kf.JointsDeg[0];
                RobJ2Slider.Value = kf.JointsDeg[1];
                RobJ3Slider.Value = kf.JointsDeg[2];
                RobJ4Slider.Value = kf.JointsDeg[3];
                RobJ5Slider.Value = kf.JointsDeg[4];
                RobJ6Slider.Value = kf.JointsDeg[5];
                if (RobGripClosedCheck != null) RobGripClosedCheck.IsChecked = kf.GripperClosed;
                _suppressSliders = false;
                Render3d6DofArm();
            };
            _pickPlaceTimer.Start();
        }

        private double[] Read6DofSliders()
        {
            if (_eStopActive)
                return (double[])_frozenPoseDeg.Clone();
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

        private SpatialObstacle[] GetStudioWorkcellObstacles()
        {
            return new[]
            {
                new SpatialObstacle { Label = "Pick Table", X = 0.42, Y = -0.28, Z = 0.12, Radius = 0.12 },
                new SpatialObstacle { Label = "Assembly Fixture", X = 0.38, Y = 0.30, Z = 0.12, Radius = 0.12 },
                new SpatialObstacle { Label = "Safety Pillar", X = -0.48, Y = 0.45, Z = 0.40, Radius = 0.10 }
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

            double payload = Math.Max(0.0, ParseD(Rob3dPayloadBox, 1.5));
            Arm6DofChainResult fk = precomputed ?? RoboticsLabWorldEngine.Compute6DofFk(q, CurrentPreset, payload);
            SpatialObstacle[] obstacles = GetStudioWorkcellObstacles();
            RoboticsLabWorldEngine.CheckRobotEnvironmentCollision(fk, obstacles);

            if (RobTrailCheck == null || RobTrailCheck.IsChecked == true)
            {
                Point3D tp = new Point3D(fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z);
                if (_tcpTrail.Count == 0 || (tp - _tcpTrail[_tcpTrail.Count - 1]).Length > 0.015)
                {
                    _tcpTrail.Add(tp);
                    if (_tcpTrail.Count > 110) _tcpTrail.RemoveAt(0);
                }
            }

            var grp = new Model3DGroup();
            RoboticsMesh3DBuilder.AddStudioLighting(grp, new Point3D(0.55, -0.45, 1.45));

            // Textured Lab Floor + Origin Axes
            grp.Children.Add(RoboticsMesh3DBuilder.CreateLabFloor(1.15, Color.FromRgb(18, 25, 38), Color.FromRgb(25, 34, 50), Color.FromRgb(48, 68, 96)));
            grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothCylinder(new Point3D(0, 0, 0.004), new Point3D(0.45, 0, 0.004), 0.005, 0.003, 10,
                RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(239, 68, 68), Color.FromRgb(110, 0, 0))));
            grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothCylinder(new Point3D(0, 0, 0.004), new Point3D(0, 0.45, 0.004), 0.005, 0.003, 10,
                RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(34, 197, 94), Color.FromRgb(0, 100, 0))));

            // Workcell Pick Table, Assembly Fixture & Safety Pillar
            Material tableMat = RoboticsMesh3DBuilder.CreateMetallicMaterial(Color.FromRgb(65, 80, 102), 55.0);
            grp.Children.Add(RoboticsMesh3DBuilder.CreateBox(new Point3D(0.42, -0.28, 0.065), 0.22, 0.22, 0.13, tableMat));
            grp.Children.Add(RoboticsMesh3DBuilder.CreateBox(new Point3D(0.38, 0.30, 0.065), 0.22, 0.22, 0.13, tableMat));
            grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothCylinder(new Point3D(-0.48, 0.45, 0.0), new Point3D(-0.48, 0.45, 0.55), 0.045, 0.045, 18,
                RoboticsMesh3DBuilder.CreateMetallicMaterial(Color.FromRgb(217, 119, 6), 65.0)));

            // Static workpiece on Pick Table when not carried
            if (!_carryingWorkpiece)
                grp.Children.Add(RoboticsMesh3DBuilder.CreateBox(new Point3D(0.42, -0.28, 0.15), 0.036, 0.036, 0.036,
                    RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(250, 204, 21), Color.FromRgb(75, 55, 0))));

            // IK Target Marker Sphere
            double ikX = ParseD(Rob3dIkXBox, 0.45), ikY = ParseD(Rob3dIkYBox, 0.22), ikZ = ParseD(Rob3dIkZBox, 0.48);
            grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothSphere(new Point3D(ikX, ikY, ikZ), 0.018, 12, 16,
                RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(74, 222, 128), Color.FromRgb(16, 120, 50))));

            bool gripClosed = RobGripClosedCheck != null && RobGripClosedCheck.IsChecked == true;
            bool showShadow = RobShadowCheck == null || RobShadowCheck.IsChecked == true;
            RoboticsMesh3DBuilder.AddIndustrial6DofRobot(grp, fk, gripClosed, _carryingWorkpiece, true, showShadow);

            if (RobTrailCheck == null || RobTrailCheck.IsChecked == true)
                RoboticsMesh3DBuilder.AddTcpTrail(grp, _tcpTrail, Color.FromRgb(56, 189, 248));

            if (RobEnvelopeCheck != null && RobEnvelopeCheck.IsChecked == true)
            {
                double reach = CurrentPreset == Robot6DofPreset.KukaKr6 ? 0.90
                    : (CurrentPreset == Robot6DofPreset.DesktopArm ? 0.55 : 0.85);
                RoboticsMesh3DBuilder.AddWorkspaceEnvelopeDome(grp, reach, 0.14);
            }

            Rob3dViewport.Children.Clear();
            Rob3dViewport.Children.Add(new ModelVisual3D { Content = grp });
            UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.36);

            Manipulability6DofResult manip = RoboticsLabWorldEngine.Compute6DofManipulability(q, CurrentPreset);

            if (Rob3dReadoutBox != null)
            {
                Rob3dReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "Mode: {0} | Clearance: {1:F3} m {2}\r\n" +
                    "TCP Pos (m)   : ({3:F3}, {4:F3}, {5:F3}) | IK err={6:F4} m\r\n" +
                    "Manipulability: μ={7:F4} | σmin={8:F3} | κ={9:F1} {10}\r\n" +
                    "Gravity Torque: J1={11:F1} J2={12:F1} J3={13:F1} J4={14:F1} J5={15:F1} N·m",
                    _pickPlacePhase, fk.MinCollisionClearanceM,
                    fk.CollidingLinkIndex >= 0 ? "[LINK " + fk.CollidingLinkIndex + " COLLISION!]" : "[CLEAR]",
                    fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z, fk.IkErrorMeters,
                    manip.YoshikawaIndex, manip.SigmaMin, manip.ConditionNumber,
                    manip.IsNearSingular ? "[SINGULAR!]" : "[OK]",
                    fk.JointTorquesNm[0], fk.JointTorquesNm[1], fk.JointTorquesNm[2], fk.JointTorquesNm[3], fk.JointTorquesNm[4]);
            }
        }

        private void OnCam3dIso(object sender, RoutedEventArgs e) { _cam3dYaw = -38; _cam3dPitch = 30; _cam3dDist = 1.65; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.36); }
        private void OnCam3dTop(object sender, RoutedEventArgs e) { _cam3dYaw = 0; _cam3dPitch = 88; _cam3dDist = 1.75; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.36); }
        private void OnCam3dFront(object sender, RoutedEventArgs e) { _cam3dYaw = 0; _cam3dPitch = 6; _cam3dDist = 1.65; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.36); }
        private void OnCam3dSide(object sender, RoutedEventArgs e) { _cam3dYaw = 90; _cam3dPitch = 6; _cam3dDist = 1.65; UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.36); }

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
            _cam3dPitch = Math.Max(-25.0, Math.Min(88.0, _cam3dStartPitch + (p.Y - _cam3dStartPt.Y) * 0.35));
            UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.36);
        }
        private void OnRob3dWheel(object sender, MouseWheelEventArgs e)
        {
            _cam3dDist = Math.Max(0.55, Math.Min(4.5, _cam3dDist * (e.Delta > 0 ? 0.88 : 1.14)));
            UpdateOrbitCamera(Rob3dViewport, _cam3dYaw, _cam3dPitch, _cam3dDist, 0.36);
            e.Handled = true;
        }

        // ==============================================================
        // TAB 3: VR STEREO HMD / AR TWIN + 3D LIDAR + ISO/TS 15066 SAFETY
        // ==============================================================
        private void OnVrModeChanged(object sender, SelectionChangedEventArgs e) { if (IsLoaded) UpdateSpatialArena(); }
        private void OnUpdateSpatialArena(object sender, RoutedEventArgs e) { UpdateSpatialArena(); }
        private void OnLidarCanvasResize(object sender, SizeChangedEventArgs e) { if (IsLoaded) DrawLidar2d(); }
        private void OnArHudToggled(object sender, RoutedEventArgs e)
        {
            if (RobArHudPanel != null)
                RobArHudPanel.Visibility = (RobArHudCheck == null || RobArHudCheck.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
            if (IsLoaded) UpdateSpatialArena();
        }

        private Model3DGroup BuildSpatialArenaModel(
            Arm6DofChainResult fk, double opX, double opY, bool showArAndLidar)
        {
            var grp = new Model3DGroup();
            RoboticsMesh3DBuilder.AddStudioLighting(grp, new Point3D(0.8, -0.6, 1.8));

            // Textured Lab Floor
            grp.Children.Add(RoboticsMesh3DBuilder.CreateLabFloor(1.55, Color.FromRgb(12, 20, 32), Color.FromRgb(18, 28, 44), Color.FromRgb(38, 62, 92)));

            // ISO/TS 15066 Floor Safety Perimeter Rings (Red 0.30m, Yellow 0.65m, Green 1.05m)
            grp.Children.Add(RoboticsMesh3DBuilder.CreateTorusRing(new Point3D(0, 0, 0.005), 0.30, 0.006, 36,
                RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(239, 68, 68), Color.FromRgb(140, 15, 15))));
            grp.Children.Add(RoboticsMesh3DBuilder.CreateTorusRing(new Point3D(0, 0, 0.005), 0.65, 0.006, 44,
                RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(250, 204, 21), Color.FromRgb(110, 90, 0))));
            grp.Children.Add(RoboticsMesh3DBuilder.CreateTorusRing(new Point3D(0, 0, 0.005), 1.05, 0.006, 52,
                RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(34, 197, 94), Color.FromRgb(10, 95, 35))));

            // Industrial Conveyor Belt & Safety Post
            Material convMat = RoboticsMesh3DBuilder.CreateMetallicMaterial(Color.FromRgb(51, 65, 85), 50.0);
            grp.Children.Add(RoboticsMesh3DBuilder.CreateBox(new Point3D(-0.55, 0.42, 0.14), 0.56, 0.24, 0.28, convMat));
            grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothCylinder(new Point3D(0.48, 0.62, 0.0), new Point3D(0.48, 0.62, 0.72), 0.055, 0.055, 18,
                RoboticsMesh3DBuilder.CreateMetallicMaterial(Color.FromRgb(234, 88, 12), 70.0)));

            // High-detail 6-DOF Robot & Human Operator with VR Visor
            RoboticsMesh3DBuilder.AddIndustrial6DofRobot(grp, fk, false, false, true, true);
            RoboticsMesh3DBuilder.AddHumanOperator3D(grp, opX, opY, _lastSpatialRes.SafetyZone);

            // 3D LiDAR Dome Sensor + Real 3D Laser Beams + Glowing AR Fiducials
            if (showArAndLidar)
            {
                grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothSphere(new Point3D(0, 0, 0.10), 0.032, 10, 16,
                    RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(56, 189, 248), Color.FromRgb(14, 100, 160))));

                Material hitBeamMat = RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(248, 113, 113), Color.FromRgb(160, 20, 20));
                Material clearBeamMat = RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(34, 211, 238), Color.FromRgb(0, 70, 95));
                int step = Math.Max(1, _lastSpatialRes.RayAnglesDeg.Length / 36);
                for (int i = 0; i < _lastSpatialRes.RayAnglesDeg.Length; i += step)
                {
                    Point3D pEnd = new Point3D(_lastSpatialRes.HitX[i], _lastSpatialRes.HitY[i], 0.10);
                    bool hit = _lastSpatialRes.HasHit[i];
                    grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothCylinder(
                        new Point3D(0, 0, 0.10), pEnd, hit ? 0.004 : 0.002, hit ? 0.004 : 0.002, 6,
                        hit ? hitBeamMat : clearBeamMat));
                    if (hit)
                        grp.Children.Add(RoboticsMesh3DBuilder.CreateSmoothSphere(pEnd, 0.015, 8, 10, hitBeamMat));
                }

                Material tagMat = RoboticsMesh3DBuilder.CreateNeonMaterial(Color.FromRgb(56, 189, 248), Color.FromRgb(12, 130, 180));
                foreach (ArFiducialTag tag in _lastSpatialRes.ArTags)
                    grp.Children.Add(RoboticsMesh3DBuilder.CreateBox(new Point3D(tag.X, tag.Y, tag.Z), 0.08, 0.08, 0.012, tagMat));
            }
            return grp;
        }

        private void UpdateSpatialArena()
        {
            if (RobArViewport == null) return;
            double payload = Math.Max(0.0, ParseD(RobPayloadBox, 2.0));
            Arm6DofChainResult fk = RoboticsLabWorldEngine.Compute6DofFk(Read6DofSliders(), CurrentPreset, payload);
            double opX = ParseD(RobOpXBox, 0.58), opY = ParseD(RobOpYBox, -0.22);
            double tcpSpd = Math.Max(0.05, ParseD(RobTcpSpeedBox, 0.85));
            int rays = Math.Max(24, Math.Min(180, (int)Math.Round(ParseD(RobLidarRaysBox, 90))));

            var obstacles = new[]
            {
                new SpatialObstacle { Label = "Human Operator", X = opX, Y = opY, Z = 0.45, Radius = 0.16, IsHumanOperator = true },
                new SpatialObstacle { Label = "Conveyor Belt", X = -0.55, Y = 0.42, Z = 0.18, Radius = 0.22 },
                new SpatialObstacle { Label = "Safety Pillar", X = 0.48, Y = 0.62, Z = 0.35, Radius = 0.12 }
            };

            _lastSpatialRes = RoboticsLabWorldEngine.AnalyzeSpatialArena(fk.TcpPos, obstacles, 0.0, 0.0, 1.45, rays, tcpSpd, payload);
            bool showAr = RobArHudCheck == null || RobArHudCheck.IsChecked == true;
            int mode = RobVrViewModeCombo != null ? RobVrViewModeCombo.SelectedIndex : 0;

            if (mode == 1)
            {
                // VR Stereo HMD Side-by-Side (Left + Right Eyes separated by 64mm IPD)
                RobArViewport.Visibility = Visibility.Collapsed;
                if (RobVrStereoGrid != null) RobVrStereoGrid.Visibility = Visibility.Visible;

                if (RobVrLeftViewport != null && RobVrRightViewport != null)
                {
                    RobVrLeftViewport.Children.Clear();
                    RobVrLeftViewport.Children.Add(new ModelVisual3D { Content = BuildSpatialArenaModel(fk, opX, opY, showAr) });
                    RobVrRightViewport.Children.Clear();
                    RobVrRightViewport.Children.Add(new ModelVisual3D { Content = BuildSpatialArenaModel(fk, opX, opY, showAr) });
                    UpdateStereoCameras();
                }
            }
            else
            {
                RobArViewport.Visibility = Visibility.Visible;
                if (RobVrStereoGrid != null) RobVrStereoGrid.Visibility = Visibility.Collapsed;
                RobArViewport.Children.Clear();
                RobArViewport.Children.Add(new ModelVisual3D { Content = BuildSpatialArenaModel(fk, opX, opY, showAr) });

                if (mode == 2)
                {
                    // Eye-in-Hand (Wrist Camera looking along TCP Approach Vector)
                    Point3D camPos = new Point3D(fk.TcpPos.X - fk.TcpAxisZ.X * 0.10, fk.TcpPos.Y - fk.TcpAxisZ.Y * 0.10, fk.TcpPos.Z - fk.TcpAxisZ.Z * 0.10 + 0.06);
                    Vector3D lookDir = new Vector3D(fk.TcpAxisZ.X, fk.TcpAxisZ.Y, fk.TcpAxisZ.Z);
                    if (lookDir.Length < 1e-4) lookDir = new Vector3D(1, 0, -0.5);
                    lookDir.Normalize();
                    RobArViewport.Camera = new PerspectiveCamera(camPos, lookDir, new Vector3D(0, 0, 1), 62.0);
                }
                else
                {
                    UpdateOrbitCamera(RobArViewport, _camArYaw, _camArPitch, _camArDist, 0.35);
                }
            }

            if (RobArHudText != null)
            {
                string modeTag = mode == 1 ? "VR STEREO HMD" : (mode == 2 ? "EYE-IN-HAND CAM" : "AR SPATIAL TWIN");
                RobArHudText.Text = string.Format(CultureInfo.InvariantCulture,
                    "{0} | ISO/TS 15066: {1} | Sep={2:F2}m | F={3:F0}N\n" +
                    "TCP=({4:F2},{5:F2},{6:F2}) | Tag#204={7:F2}m | Tag#308={8:F2}m",
                    modeTag, _lastSpatialRes.SafetyZone, _lastSpatialRes.MinObstacleDistM, _lastSpatialRes.ContactForceN,
                    fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z,
                    _lastSpatialRes.ArTags[1].DistanceToTcp, _lastSpatialRes.ArTags[2].DistanceToTcp);
            }
            if (RobSpatialReadoutBox != null) RobSpatialReadoutBox.Text = _lastSpatialRes.Summary;
            DrawLidar2d();
        }

        private void UpdateStereoCameras()
        {
            if (RobVrLeftViewport == null || RobVrRightViewport == null) return;
            double y = _camArYaw * Math.PI / 180.0;
            double p = _camArPitch * Math.PI / 180.0;
            double cp = Math.Cos(p), sp = Math.Sin(p);
            double cx = _camArDist * cp * Math.Cos(y);
            double cy = _camArDist * cp * Math.Sin(y);
            double cz = 0.35 + _camArDist * sp;
            Vector3D forward = new Vector3D(-cx, -cy, 0.35 - cz);
            forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 0, 1));
            right.Normalize();

            const double halfIpd = 0.032; // 64 mm human IPD
            Point3D posL = new Point3D(cx, cy, cz) - right * halfIpd;
            Point3D posR = new Point3D(cx, cy, cz) + right * halfIpd;
            Point3D target = new Point3D(0, 0, 0.35);

            RobVrLeftViewport.Camera = new PerspectiveCamera(posL, target - posL, new Vector3D(0, 0, 1), 58.0);
            RobVrRightViewport.Camera = new PerspectiveCamera(posR, target - posR, new Vector3D(0, 0, 1), 58.0);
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
            var src = sender as IInputElement;
            _camArDrag = true; _camArStartPt = e.GetPosition(src);
            _camArStartYaw = _camArYaw; _camArStartPitch = _camArPitch;
            Mouse.Capture(src);
        }
        private void OnRobArMouseUp(object sender, MouseButtonEventArgs e)
        {
            _camArDrag = false;
            if (Mouse.Captured != null) Mouse.Capture(null);
        }
        private void OnRobArMouseMove(object sender, MouseEventArgs e)
        {
            if (!_camArDrag) return;
            var src = sender as IInputElement;
            Point p = e.GetPosition(src);
            _camArYaw = _camArStartYaw - (p.X - _camArStartPt.X) * 0.45;
            _camArPitch = Math.Max(-25.0, Math.Min(88.0, _camArStartPitch + (p.Y - _camArStartPt.Y) * 0.35));
            int mode = RobVrViewModeCombo != null ? RobVrViewModeCombo.SelectedIndex : 0;
            if (mode == 1) UpdateStereoCameras();
            else if (mode == 0) UpdateOrbitCamera(RobArViewport, _camArYaw, _camArPitch, _camArDist, 0.35);
        }
        private void OnRobArWheel(object sender, MouseWheelEventArgs e)
        {
            _camArDist = Math.Max(0.75, Math.Min(5.0, _camArDist * (e.Delta > 0 ? 0.88 : 1.14)));
            int mode = RobVrViewModeCombo != null ? RobVrViewModeCombo.SelectedIndex : 0;
            if (mode == 1) UpdateStereoCameras();
            else if (mode == 0) UpdateOrbitCamera(RobArViewport, _camArYaw, _camArPitch, _camArDist, 0.35);
            e.Handled = true;
        }

        // ==============================================================
        // TAB 4: DIFFERENTIAL-DRIVE MOBILE ROBOT + ZIEGLER-NICHOLS PID TUNER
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

        private void OnExportMobileCsv(object sender, RoutedEventArgs e)
        {
            if (_lastMobileRes == null || _lastMobileRes.TimeSec.Length == 0) return;
            var dlg = new SaveFileDialog
            {
                Title = "Export Mobile Robot Pure-Pursuit Trajectory CSV",
                Filter = "CSV (*.csv)|*.csv",
                FileName = "robotics_mobile_path.csv"
            };
            if (dlg.ShowDialog(this) != true) return;
            var sb = new StringBuilder();
            sb.AppendLine("TimeSec,X_m,Y_m,Theta_rad,CrossTrackErr_m");
            for (int i = 0; i < _lastMobileRes.TimeSec.Length; i++)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F3},{1:F4},{2:F4},{3:F4},{4:F4}",
                    _lastMobileRes.TimeSec[i], _lastMobileRes.RobotX[i], _lastMobileRes.RobotY[i],
                    _lastMobileRes.RobotThetaRad[i], _lastMobileRes.CrossTrackErrM[i]));
            }
            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
            RobFooterText.Text = "Exported mobile robot path CSV -> " + System.IO.Path.GetFileName(dlg.FileName);
        }

        private static SpatialObstacle[] GetMobileObstacles()
        {
            return new[]
            {
                new SpatialObstacle { Label = "Crate A", X = 1.25, Y = 0.42, Z = 0.0, Radius = 0.20 },
                new SpatialObstacle { Label = "Pillar B", X = 2.38, Y = 1.32, Z = 0.0, Radius = 0.22 },
                new SpatialObstacle { Label = "Rack C", X = 1.55, Y = 2.38, Z = 0.0, Radius = 0.20 }
            };
        }

        private void RunMobileAndPid()
        {
            double ld = ParseD(RobMobLookBox, 0.35);
            double spd = ParseD(RobMobSpeedBox, 0.75);
            double[] wx = { 0.0, 0.8, 1.8, 2.5, 2.2, 1.0, 0.3 };
            double[] wy = { 0.0, 0.1, 0.8, 1.8, 2.5, 2.3, 1.4 };
            bool useApf = RobMobObsCheck != null && RobMobObsCheck.IsChecked == true;
            _lastMobileRes = useApf
                ? RoboticsLabWorldEngine.SimulateMobileWithObstacles(wx, wy, GetMobileObstacles(), ld, spd, 0.04)
                : RoboticsLabWorldEngine.SimulateDifferentialDrive(wx, wy, ld, spd, 0.04);
            DrawMobilePath();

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
            if (RobMobObsCheck != null && RobMobObsCheck.IsChecked == true)
            {
                SpatialObstacle[] obs = GetMobileObstacles();
                for (int i = 0; i < obs.Length; i++)
                {
                    double rPx = obs[i].Radius * scale;
                    double oxPx = ox + obs[i].X * scale;
                    double oyPx = oy - obs[i].Y * scale;
                    var halo = new Ellipse
                    {
                        Width = 2.0 * (rPx + 0.18 * scale),
                        Height = 2.0 * (rPx + 0.18 * scale),
                        Stroke = new SolidColorBrush(Color.FromArgb(90, 249, 115, 22)),
                        StrokeThickness = 1.0,
                        StrokeDashArray = new DoubleCollection { 3, 3 }
                    };
                    Canvas.SetLeft(halo, oxPx - (rPx + 0.18 * scale));
                    Canvas.SetTop(halo, oyPx - (rPx + 0.18 * scale));
                    c.Children.Add(halo);

                    var disc = new Ellipse
                    {
                        Width = 2.0 * rPx,
                        Height = 2.0 * rPx,
                        Fill = new SolidColorBrush(Color.FromArgb(165, 220, 38, 38)),
                        Stroke = new SolidColorBrush(Color.FromRgb(252, 165, 165)),
                        StrokeThickness = 1.5
                    };
                    Canvas.SetLeft(disc, oxPx - rPx);
                    Canvas.SetTop(disc, oyPx - rPx);
                    c.Children.Add(disc);
                }
            }
            var refPoly = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(148, 163, 184)), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 } };
            for (int i = 0; i < wx.Length; i++) refPoly.Points.Add(new Point(ox + wx[i] * scale, oy - wy[i] * scale));
            c.Children.Add(refPoly);

            var track = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(34, 211, 238)), StrokeThickness = 2.6 };
            for (int i = 0; i < _lastMobileRes.RobotX.Length; i++)
                track.Points.Add(new Point(ox + _lastMobileRes.RobotX[i] * scale, oy - _lastMobileRes.RobotY[i] * scale));
            c.Children.Add(track);

            int last = _lastMobileRes.RobotX.Length - 1;
            if (last >= 0)
            {
                double rx = ox + _lastMobileRes.RobotX[last] * scale;
                double ry = oy - _lastMobileRes.RobotY[last] * scale;
                double th = _lastMobileRes.RobotThetaRad[last];
                DrawJointDot(c, new Point(rx, ry), 9.0, Color.FromRgb(34, 197, 94));
                c.Children.Add(new Line
                {
                    X1 = rx, Y1 = ry, X2 = rx + 18.0 * Math.Cos(th), Y2 = ry - 18.0 * Math.Sin(th),
                    Stroke = Brushes.White, StrokeThickness = 2.5, StrokeEndLineCap = PenLineCap.Triangle
                });
            }
        }

        // ==============================================================
        // CAMERA HELPER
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

        private static double ParseD(TextBox box, double fallback)
        {
            if (box == null) return fallback;
            double v;
            if (!double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return fallback;
            return (double.IsNaN(v) || double.IsInfinity(v)) ? fallback : v;
        }
    }
}
