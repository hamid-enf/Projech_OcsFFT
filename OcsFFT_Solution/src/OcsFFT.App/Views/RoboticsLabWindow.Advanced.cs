// =====================================================================
// ENF OcsFFT — App / Views / RoboticsLabWindow.Advanced.cs
// ---------------------------------------------------------------------
// Partial extension of RoboticsLabWindow for Tab 5:
//   1. Full 6-DOF Pose IK (X,Y,Z + RPY) & D-H Transformation Matrix T0^6
//   2. MoveJ (Joint Quintic) vs MoveL (Cartesian Straight-Line SLERP)
//   3. Rigid-Body RNE Dynamics: PID vs Computed Torque vs Adaptive vs
//      ISO/TS 15066 Compliant Impedance Control
//   4. A* Grid vs RRT* Path Planning & EKF-SLAM (3-Sigma Ellipses)
//   5. URDF XML Parser, 3-DOF Delta Parallel IK & 6-DOF Quadrotor
//   6. Robotics Monte Carlo Tolerance & Guided Auto-Grader
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Pipeline;
using Enf.OcsFFT.Core.Robotics;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    public partial class RoboticsLabWindow
    {
        private Action<Canvas, double, double> _robSpatialRenderer;
        private bool _robTheoryFarsi;
        private DispatcherTimer _robArenaTimer;
        private int _robArenaStep;
        private int _robOfflineCycle;
        private double[] _animPathX = new double[0];
        private double[] _animPathY = new double[0];
        private double[] _animTrackX = new double[0];
        private double[] _animTrackY = new double[0];
        private readonly List<WallSegment2D> _customSlamWalls = new List<WallSegment2D>();
        private Point? _slamWallAnchor;
        private string _loadedUrdfXml;
        private double[] _lastRobX = { 0.0, 1.0 };
        private double[] _lastRobY = { 0.0, 0.0 };

        private void OnExportKrlRob(object sender, RoutedEventArgs e)
        {
            double opDist = Math.Max(0.2, RobAdvClamp(RobAdvParse(RobAdvXBox != null ? RobAdvXBox.Text : "0.85", 0.85), 0.2, 2.5));
            IsoSafetyZonesAndKrlResult res = RoboticsPhaseV2Engine.ExportIndustrialKrlAndIsoZones(opDist);
            var dlg = new SaveFileDialog { Filter = "KUKA KRL Source (*.src)|*.src|G-Code (*.gcode)|*.gcode", FileName = "OcsFFT_Workcell.src" };
            if (dlg.ShowDialog() == true)
            {
                bool isGcode = System.IO.Path.GetExtension(dlg.FileName).Equals(".gcode", StringComparison.OrdinalIgnoreCase);
                File.WriteAllText(dlg.FileName, isGcode ? res.CircularG02G03Code : res.KukaKrlProgram, Encoding.ASCII);
            }
            if (RobAdvReadoutBox != null) RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.KukaKrlProgram + "\r\n" + res.CircularG02G03Code;
        }

        private void OnExportHtmlReportRob(object sender, RoutedEventArgs e)
        {
            string html = PhaseV1OfflineAndSpiceEngine.BuildSelfContainedHtmlSvgReport(
                "ENF Instrument Studio Robotics & Mechatronics Report", "IEEE RAS / ISO 9283 / ISO/TS 15066 / ISO 13849-1",
                RobAdvReadoutBox != null ? RobAdvReadoutBox.Text : "", _lastRobX, _lastRobY, "Time / X / Dist", "Pose / Force / Speed");
            var dlg = new SaveFileDialog { Filter = "Self-Contained HTML Report (*.html)|*.html", FileName = "OcsFFT_Robotics_Report.html" };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, html, Encoding.UTF8);
            if (RobAdvReadoutBox != null) RobAdvReadoutBox.Text = "Self-Contained Robotics HTML+SVG Offline Report Exported (" + html.Length + " bytes).";
        }

        private void SyncRob3dViewportFromAngles(double[] qDeg, string phaseLabel)
        {
            if (qDeg == null || qDeg.Length < 6 || RobJ1Slider == null) return;
            _suppressSliders = true;
            RobJ1Slider.Value = Math.Max(-180.0, Math.Min(180.0, qDeg[0]));
            RobJ2Slider.Value = Math.Max(-180.0, Math.Min(180.0, qDeg[1]));
            RobJ3Slider.Value = Math.Max(-180.0, Math.Min(180.0, qDeg[2]));
            RobJ4Slider.Value = Math.Max(-180.0, Math.Min(180.0, qDeg[3]));
            RobJ5Slider.Value = Math.Max(-180.0, Math.Min(180.0, qDeg[4]));
            RobJ6Slider.Value = Math.Max(-180.0, Math.Min(180.0, qDeg[5]));
            _suppressSliders = false;
            _pickPlacePhase = phaseLabel ?? "Adv Sync";
            Render3d6DofArm(null);
        }

        private void OnOpenUrdfRob(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "URDF / XML Robot (*.urdf;*.xml)|*.urdf;*.xml|All files (*.*)|*.*" };
            if (dlg.ShowDialog() != true) return;
            _loadedUrdfXml = File.ReadAllText(dlg.FileName, Encoding.UTF8);
            if (RobAdvModeCombo != null) RobAdvModeCombo.SelectedIndex = 39;
            RunRobAdvModule();
        }

        private void OnExportInoRob(object sender, RoutedEventArgs e)
        {
            LineArenaAndImuResult res = RoboticsPhaseS2Engine.RunLineArenaAndImuAllan(2.4, 0.8);
            var dlg = new SaveFileDialog { Filter = "Arduino Sketch (*.ino)|*.ino", FileName = "OcsFFT_LineFollower.ino" };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, res.ArduinoInoCode, Encoding.UTF8);
            if (RobAdvReadoutBox != null) RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.ArduinoInoCode;
        }

        private void OnExportGcodeRob(object sender, RoutedEventArgs e)
        {
            MoveJvsMoveLResult ml = RoboticsAdvancedLabEngine.CompareMoveJvsMoveL(
                new Point3DInfo(0.30, -0.20, 0.28), new Point3DInfo(0.45, 0.25, 0.34), Robot6DofPreset.Ur5eCobot, 24);
            var xMm = new double[ml.MoveLTcp.Length];
            var yMm = new double[ml.MoveLTcp.Length];
            var zMm = new double[ml.MoveLTcp.Length];
            for (int i = 0; i < ml.MoveLTcp.Length; i++)
            {
                xMm[i] = ml.MoveLTcp[i].X * 1000.0;
                yMm[i] = ml.MoveLTcp[i].Y * 1000.0;
                zMm[i] = ml.MoveLTcp[i].Z * 1000.0;
            }
            string gcode = OfflineDiskAndFormatsEngine.ExportTrajectoryGCode(xMm, yMm, zMm, 1200.0);
            var dlg = new SaveFileDialog { Filter = "ISO 6983 G-Code (*.gcode;*.nc)|*.gcode;*.nc", FileName = "OcsFFT_Trajectory.gcode" };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, gcode, Encoding.ASCII);
            if (RobAdvReadoutBox != null) RobAdvReadoutBox.Text = "ISO 6983 G-Code Exported:\r\n" + gcode;
        }

        private void OnClearWallsRob(object sender, RoutedEventArgs e)
        {
            _customSlamWalls.Clear();
            _slamWallAnchor = null;
            if (RobAdvModeCombo != null) RobAdvModeCombo.SelectedIndex = 40;
            RunRobAdvModule();
        }

        private void OnRobAdvSpatialMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (RobAdvSpatialCanvas == null) return;
            double w = RobAdvSpatialCanvas.ActualWidth;
            double h = RobAdvSpatialCanvas.ActualHeight;
            if (w < 20 || h < 20) return;
            Point pt = e.GetPosition(RobAdvSpatialCanvas);
            double wx = Math.Max(0.1, Math.Min(4.9, pt.X / w * 5.0));
            double wy = Math.Max(0.1, Math.Min(3.9, (h - pt.Y) / h * 4.0));
            if (_slamWallAnchor == null)
            {
                _slamWallAnchor = new Point(wx, wy);
            }
            else
            {
                _customSlamWalls.Add(new WallSegment2D
                {
                    X1 = _slamWallAnchor.Value.X,
                    Y1 = _slamWallAnchor.Value.Y,
                    X2 = wx,
                    Y2 = wy
                });
                _slamWallAnchor = new Point(wx, wy);
            }
            if (RobAdvModeCombo != null && RobAdvModeCombo.SelectedIndex != 40 && RobAdvModeCombo.SelectedIndex != 45)
                RobAdvModeCombo.SelectedIndex = 45;
            else
                RunRobAdvModule();
        }

        public void SelectLabTabByQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query) || RobMainTabs == null) return;
            for (int i = 0; i < RobMainTabs.Items.Count; i++)
            {
                var ti = RobMainTabs.Items[i] as TabItem;
                if (ti != null && Convert.ToString(ti.Header, CultureInfo.InvariantCulture).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    RobMainTabs.SelectedIndex = i;
                    return;
                }
            }
            if (RobAdvModeCombo != null)
            {
                for (int m = 0; m < RobAdvModeCombo.Items.Count; m++)
                {
                    var ci = RobAdvModeCombo.Items[m] as ComboBoxItem;
                    if (ci != null && Convert.ToString(ci.Content, CultureInfo.InvariantCulture).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        RobMainTabs.SelectedIndex = RobMainTabs.Items.Count - 1;
                        RobAdvModeCombo.SelectedIndex = m;
                        return;
                    }
                }
            }
        }

        private void OnRobTierChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || RobTierCombo == null || RobAdvModeCombo == null) return;
            int idx = RobTierCombo.SelectedIndex;
            if (idx == 1) RobAdvModeCombo.SelectedIndex = 25; // K-12 Line follower
            else if (idx == 2) RobAdvModeCombo.SelectedIndex = 27; // BSc H-bridge
            else if (idx == 3) RobAdvModeCombo.SelectedIndex = 29; // MSc Force control
            else if (idx == 4) RobAdvModeCombo.SelectedIndex = 30; // ISO 15066/9283
        }

        private void OnToggleRobTheoryDrawer(object sender, RoutedEventArgs e)
        {
            if (RobTheoryDrawer == null || RobTheoryDrawerBtn == null) return;
            RobTheoryDrawer.Visibility = RobTheoryDrawerBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            UpdateRobTheoryDrawer();
        }

        private void OnCloseRobTheoryDrawer(object sender, RoutedEventArgs e)
        {
            if (RobTheoryDrawer != null) RobTheoryDrawer.Visibility = Visibility.Collapsed;
            if (RobTheoryDrawerBtn != null) RobTheoryDrawerBtn.IsChecked = false;
        }

        private void OnToggleRobTheoryLang(object sender, RoutedEventArgs e)
        {
            _robTheoryFarsi = !_robTheoryFarsi;
            UpdateRobTheoryDrawer();
        }

        private void UpdateRobTheoryDrawer()
        {
            if (RobTheoryText == null) return;
            if (_robTheoryFarsi)
            {
                RobTheoryText.FlowDirection = FlowDirection.RightToLeft;
                RobTheoryText.Text = "تئوری رباتیک (ISO/TS 15066 و ISO 9283): "
                    + "کنترل ترکیبی موقعیت/نیرو (رایبرت-کریگ) بردار گشتاور را بین محور مماسی و عمود تقسیم می‌کند؛ "
                    + "در استاندارد ISO/TS 15066 جرم مؤثر ربات m_R=(m_L+M/2) و انرژی برخورد E=0.5·μ·v_rel² برای ایمنی PFL محاسبه می‌شود.";
            }
            else
            {
                RobTheoryText.FlowDirection = FlowDirection.LeftToRight;
                RobTheoryText.Text = "ISO/IEEE Robotics Theory: Hybrid Position/Force Control (Raibert-Craig S-matrix), Ackermann/Mecanum Kinematics + Quaternion SLERP, "
                    + "H-Bridge Brownout & ISO/TS 15066 Effective Mass m_R + ISO 9283 Pose Repeatability RP_l.";
            }
        }

        private void OnPinRobAdvRef(object sender, RoutedEventArgs e)
        {
            if (RobAdvTopChart != null) RobAdvTopChart.PinReferenceTrace(0, "Pinned");
            if (RobAdvBotChart != null) RobAdvBotChart.PinReferenceTrace(0, "Pinned");
        }

        private void OnClearRobAdvRef(object sender, RoutedEventArgs e)
        {
            if (RobAdvTopChart != null) RobAdvTopChart.ClearReferenceTrace();
            if (RobAdvBotChart != null) RobAdvBotChart.ClearReferenceTrace();
        }

        private void OnPullLiveHwTapRob(object sender, RoutedEventArgs e)
        {
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr == null || hdr.SampleRateHz <= 0.0 || hdr.RunId <= 0 || ScopeTapHub.Channels.Length == 0)
            {
                RobAdvReadoutBox.Text = "No live ScopeTapHub board running — start Oscilloscope acquisition to feed live encoder/current telemetry!";
                return;
            }
            var buf = new double[1024];
            long endWritten, ver, ep = 0;
            object winId;
            int n;
            double fs = hdr.SampleRateHz;
            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo pInfo;
                if (!ScopeTapHub.TrySnapshotLatestPlanarFft(hdr, 0, buf, out pInfo))
                {
                    RobAdvReadoutBox.Text = "Planar ScopeTapHub waiting for sufficient samples — start or continue Oscilloscope capture.";
                    return;
                }
                n = pInfo.Copied;
                ep = pInfo.EpochToken;
                if (pInfo.SampleRateHz > 0.0) fs = pInfo.SampleRateHz;
            }
            else
            {
                n = ScopeTapHub.Channels[0].SnapshotLatestForMeasurement(buf, hdr, out endWritten, out winId, out ver, out ep);
            }
            if (n < 16)
            {
                RobAdvReadoutBox.Text = "ScopeTapHub epoch mismatch or insufficient samples — waiting for fresh oscilloscope capture.";
                return;
            }
            var xs = new double[n];
            var ys = new double[n];
            for (int i = 0; i < n; i++) { xs[i] = i / fs; ys[i] = buf[i]; }
            if (RobAdv3dScene != null) RobAdv3dScene.Visibility = Visibility.Collapsed;
            RobAdvTopChart.Visibility = Visibility.Visible;
            RobAdvTopChart.ClearAll();
            RobAdvTopChart.SetParametricData(0, xs, ys);
            RobAdvTopChart.ZoomExtents();
            RobAdvReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                "Live ScopeTapHub Servo/Current Capture: {0} samples @ {1:F0} Hz (Run={2}, Epoch={3})", n, fs, hdr.RunId, ep);
        }

        private void OnPullLiveEnfDeviceRob(object sender, RoutedEventArgs e)
        {
            EnfDevice dev = BoardSession.UsableDevice;
            if (dev == null || !BoardSession.IsOpen)
            {
                RobAdvReadoutBox.Text = "EnfDevice not attached in BoardSession — connect STM32/DAQ board or use Live HW Tap / ROSBridge v2.";
                return;
            }
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            double sr = hdr != null && hdr.SampleRateHz > 0.0 ? hdr.SampleRateHz : 10000.0;
            RobAdvReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                "EnfDevice Attached: BoardSession Open | SampleRate={0:F0} Hz | Channels={1}",
                sr, ScopeTapHub.Channels.Length);
        }

        private void OnConnectRosBridgeRob(object sender, RoutedEventArgs e)
        {
            int port = OnlineLabGatewayEngine.StartPersistentGateway(18760);
            string rosPub = OnlineLabSessionPlatform.BuildRosBridgePublishFrame(
                "/joint_states", "sensor_msgs/JointState", new[] { 0.44, -0.61, 1.22, -0.61, 0.78, 0.0 });
            string rosSub = OnlineLabSessionPlatform.BuildRosBridgeSubscribeFrame("/cmd_vel", "geometry_msgs/Twist");
            RobAdvReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                "ROSBridge v2.0 + IEEE 1876 Persistent Daemon LIVE on ws://127.0.0.1:{0}/ws\nPublish: {1}\nSubscribe: {2}",
                port, rosPub, rosSub);
            if (RobAdvKpiBar != null)
                RobAdvKpiBar.SetCard(3, "ROSBRIDGE", "PORT " + port, KpiStatusKind.Pass);
        }

        private void OnLoadOfflineDatasetRob(object sender, RoutedEventArgs e)
        {
            OfflineDatasetPayload ds = OfflineFirstLabPlatform.GetOfflineDataset(
                (_robOfflineCycle % 2 == 0) ? OfflineDatasetKind.UrdfArm6DofUr5e : OfflineDatasetKind.SlamOccupancyAndImuLog);
            _robOfflineCycle++;
            if (RobAdv3dScene != null) RobAdv3dScene.Visibility = Visibility.Collapsed;
            RobAdvTopChart.Visibility = Visibility.Visible;
            RobAdvTopChart.ClearAll();
            RobAdvTopChart.SetParametricData(0, ds.AxisX, ds.ValuesY);
            RobAdvTopChart.ZoomExtents();
            RobAdvReadoutBox.Text = ds.Title + " [" + ds.StandardRef + "]\r\n" + ds.Summary + "\r\n" + ds.TextPayload;
        }

        private void OnPullCrossLabBusRob(object sender, RoutedEventArgs e)
        {
            CrossLabBusSnapshot bus = CrossLabSignalBus.RunUnified3DomainPipeline(20.0);
            var xs = new double[bus.RoboticsTorqueNm.Length];
            for (int i = 0; i < xs.Length; i++) xs[i] = i;
            if (RobAdv3dScene != null) RobAdv3dScene.Visibility = Visibility.Collapsed;
            RobAdvTopChart.Visibility = Visibility.Visible;
            RobAdvTopChart.ClearAll();
            RobAdvTopChart.SetParametricData(0, xs, bus.RfDemodSamples);
            RobAdvBotChart.ClearAll();
            RobAdvBotChart.SetParametricData(1, xs, bus.RoboticsTorqueNm);
            RobAdvTopChart.ZoomExtents();
            RobAdvBotChart.ZoomExtents();
            RobAdvReadoutBox.Text = bus.UnifiedReport;
            if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(3, "BUS SYNC", "OK", KpiStatusKind.Pass);
        }

        public void StopRoboticsAdvancedTimers()
        {
            if (_robArenaTimer != null) _robArenaTimer.Stop();
            if (_slamAnimTimerAh3 != null) _slamAnimTimerAh3.Stop();
            if (RobAdvPlayBtn != null) RobAdvPlayBtn.Content = "▶ Play Arena";
        }

        private void OnToggleRobArenaAnim(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            if (_robArenaTimer == null)
            {
                _robArenaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
                _robArenaTimer.Tick += delegate
                {
                    if (_eStopActive) { _robArenaTimer.Stop(); return; }
                    if (_animPathX.Length < 2) return;
                    _robArenaStep = (_robArenaStep + 1) % _animPathX.Length;
                    _robSpatialRenderer = DrawAnimatedArenaFrame;
                    RedrawRobAdvSpatialCanvas();
                };
            }
            if (_robArenaTimer.IsEnabled)
            {
                _robArenaTimer.Stop();
                if (RobAdvPlayBtn != null) RobAdvPlayBtn.Content = "▶ Play Arena";
            }
            else
            {
                if (_animPathX.Length < 2)
                {
                    LiveMobileArenaStepResult sim = RoboticsPhaseT2StandardEngine.SimulateLiveMobileArena(2.6, 0.7, 0.65);
                    _animPathX = sim.PathX; _animPathY = sim.PathY;
                    _animTrackX = sim.TrackX; _animTrackY = sim.TrackY;
                }
                _robArenaTimer.Start();
                if (RobAdvPlayBtn != null) RobAdvPlayBtn.Content = "⏸ Pause Arena";
            }
        }

        private void DrawAnimatedArenaFrame(Canvas cv, double w, double h)
        {
            DrawLabelBanner(cv, w, h, "Live Physics Robotics Arena (Step " + _robArenaStep + ")");
            if (_animPathX.Length < 2 || _animTrackX.Length < 2) return;
            double cx = w * 0.5, cy = h * 0.52, scale = Math.Min(w, h) * 0.28;
            var trackPoly = new Polyline { Stroke = Brushes.DimGray, StrokeThickness = 2.0, StrokeDashArray = new DoubleCollection { 4, 3 } };
            var pathPoly = new Polyline { Stroke = Brushes.DeepSkyBlue, StrokeThickness = 2.2 };
            for (int i = 0; i < _animTrackX.Length; i++)
                trackPoly.Points.Add(new Point(cx + _animTrackX[i] * scale, cy - _animTrackY[i] * scale));
            for (int i = 0; i <= Math.Min(_robArenaStep, _animPathX.Length - 1); i++)
                pathPoly.Points.Add(new Point(cx + _animPathX[i] * scale, cy - _animPathY[i] * scale));
            cv.Children.Add(trackPoly);
            cv.Children.Add(pathPoly);
            int idx = Math.Min(_robArenaStep, _animPathX.Length - 1);
            var bot = new Ellipse { Width = 11, Height = 11, Fill = Brushes.LimeGreen, Stroke = Brushes.White, StrokeThickness = 1.5 };
            Canvas.SetLeft(bot, cx + _animPathX[idx] * scale - 5.5);
            Canvas.SetTop(bot, cy - _animPathY[idx] * scale - 5.5);
            cv.Children.Add(bot);
        }

        private void OnRobAdvTierChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RobAdvTierCombo == null || RobAdvModeCombo == null) return;
            int t = Math.Max(0, RobAdvTierCombo.SelectedIndex);
            string tag = t == 1 ? "K-12" : (t == 2 ? "B.Sc." : (t == 3 ? "M.Sc." : (t == 4 ? "Ph.D." : "")));
            for (int i = 0; i < RobAdvModeCombo.Items.Count; i++)
            {
                var ci = RobAdvModeCombo.Items[i] as ComboBoxItem;
                if (ci == null) continue;
                string txt = Convert.ToString(ci.Content, CultureInfo.InvariantCulture) ?? "";
                bool show = tag.Length == 0 || txt.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0
                    || (t == 1 && txt.IndexOf("Assoc", StringComparison.OrdinalIgnoreCase) >= 0)
                    || (t == 4 && (txt.IndexOf("ISO", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("Industry", StringComparison.OrdinalIgnoreCase) >= 0));
                ci.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            }
            RefreshRobCatalogList();
        }

        private void OnShowBilingualGuideRob(object sender, RoutedEventArgs e)
        {
            BilingualLabGuide g = PhaseW1OfflineAndBatchEngine.GetBilingualGuide("ROBOTICS");
            if (RobAdvReadoutBox != null)
                RobAdvReadoutBox.Text = g.StandardRef + "\r\n\r\n[EN] " + g.EnglishText + "\r\n\r\n[FA] " + g.PersianText;
        }

        private void OnOfflineBatchGradeRob(object sender, RoutedEventArgs e)
        {
            string s1 = PhaseW1OfflineAndBatchEngine.BuildSignedOcslabSubmission("demo_rob_01", "ROB-W4", "ISO 9283", "SO-1", 96.0, "offline-secret");
            string s2 = PhaseW1OfflineAndBatchEngine.BuildSignedOcslabSubmission("demo_rob_02", "ROB-W4", "ISO/TS 15066", "SO-6", 88.5, "offline-secret");
            OfflineBatchGradeReport rep = PhaseW1OfflineAndBatchEngine.GradeOcslabPayloads(
                new[] { "demo_rob_01.ocslab", "demo_rob_02.ocslab" }, new[] { s1, s2 }, "offline-secret");
            if (RobAdvReadoutBox != null)
                RobAdvReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "[DEMO / SYNTHETIC PAYLOADS — NOT LIVE STUDENT SUBMISSIONS]\r\nOffline Robotics Batch Grader: Total={0}, Mean={1:F1}%, Pass={2:F1}%\r\n{3}\r\n{4}",
                    rep.TotalSubmissions, rep.MeanScorePct, rep.PassRatePct, rep.AbetSummary, rep.CsvExport);
            if (RobAdvKpiBar != null)
                RobAdvKpiBar.SetCard(2, "DEMO BATCH", rep.MeanScorePct.ToString("F1", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Neutral);
        }

        private void OnRobAdvSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (RobAdvSearchBox == null || RobAdvModeCombo == null) return;
            string q = (RobAdvSearchBox.Text ?? "").Trim();
            for (int i = 0; i < RobAdvModeCombo.Items.Count; i++)
            {
                var ci = RobAdvModeCombo.Items[i] as ComboBoxItem;
                if (ci == null) continue;
                string txt = Convert.ToString(ci.Content, CultureInfo.InvariantCulture) ?? "";
                bool match = q.Length == 0 || txt.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                ci.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            }
            if (q.Length > 0)
            {
                for (int i = 0; i < RobAdvModeCombo.Items.Count; i++)
                {
                    var ci = RobAdvModeCombo.Items[i] as ComboBoxItem;
                    if (ci != null && ci.Visibility == Visibility.Visible)
                    {
                        RobAdvModeCombo.SelectedIndex = i;
                        break;
                    }
                }
            }
            RefreshRobCatalogList();
        }

        private bool _syncingRobCatalog;

        private void RefreshRobCatalogList()
        {
            if (RobAdvCatalogList == null || RobAdvModeCombo == null) return;
            _syncingRobCatalog = true;
            try
            {
                RobAdvCatalogList.Items.Clear();
                int activeMode = RobAdvModeCombo.SelectedIndex;
                for (int i = 0; i < RobAdvModeCombo.Items.Count; i++)
                {
                    var ci = RobAdvModeCombo.Items[i] as ComboBoxItem;
                    if (ci == null || ci.Visibility != Visibility.Visible) continue;
                    string txt = Convert.ToString(ci.Content, CultureInfo.InvariantCulture) ?? "";
                    var item = new ListBoxItem { Content = txt, Tag = i, Padding = new Thickness(4, 2, 4, 2) };
                    RobAdvCatalogList.Items.Add(item);
                    if (i == activeMode) RobAdvCatalogList.SelectedItem = item;
                }
            }
            finally { _syncingRobCatalog = false; }
        }

        private void OnRobAdvCatalogSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingRobCatalog || RobAdvCatalogList == null || RobAdvModeCombo == null) return;
            var li = RobAdvCatalogList.SelectedItem as ListBoxItem;
            if (li == null || !(li.Tag is int)) return;
            int idx = (int)li.Tag;
            _syncingRobCatalog = true;
            try
            {
                RobAdvModeCombo.SelectedIndex = idx;
            }
            finally { _syncingRobCatalog = false; }
            RunRobAdvModule();
        }

        private void JumpToRobAdvModule(int modeIdx)
        {
            if (RobMainTabs != null && RobMainTabs.Items.Count > 4)
            {
                RobMainTabs.SelectedIndex = 4;
            }
            if (RobAdvModeCombo != null && modeIdx >= 0 && modeIdx < RobAdvModeCombo.Items.Count)
            {
                RobAdvModeCombo.SelectedIndex = modeIdx;
            }
            RefreshRobCatalogList();
            RunRobAdvModule();
        }

        private void OnQuickRne3dRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(49); }
        private void OnQuickDrawSlamRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(40); }
        private void OnQuickDStarRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(51); }
        private void OnQuickVisionRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(52); }
        private void OnQuickLinkageRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(50); }
        private void OnQuickLineArenaRob(object sender, RoutedEventArgs e)
        {
            JumpToRobAdvModule(35);
            if (_robArenaTimer == null || !_robArenaTimer.IsEnabled)
                OnToggleRobArenaAnim(sender, e);
        }
        private void OnQuickSafetyTcpRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(53); }
        private void OnQuick8IkRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(54); }
        private void OnQuickWorkcell3dRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(58); }
        private void OnQuickCSpaceRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(56); }
        private void OnQuickSwarmSensorRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(57); }
        private void OnQuickAnalogServoRob(object sender, RoutedEventArgs e) { JumpToRobAdvModule(59); }

        private bool _robGlobalFarsi;

        private void OnToggleGlobalLangRob(object sender, RoutedEventArgs e)
        {
            _robGlobalFarsi = !_robGlobalFarsi;
            var tr = Enf.OcsFFT.Core.Signals.PhaseX1OfflineVaultAndNotebookEngine.GetGlobalUiTranslations(_robGlobalFarsi);
            Title = tr["ROB_TITLE"];
            if (RobAdvReadoutBox != null)
            {
                RobAdvReadoutBox.FlowDirection = _robGlobalFarsi ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                RobAdvReadoutBox.Text = tr["ROB_TITLE"] + "\r\n" + tr["OFFLINE_READY"];
            }
        }
        private void OnQuickAllModulesRob(object sender, RoutedEventArgs e)
        {
            int cur = RobAdvModeCombo != null && RobAdvModeCombo.SelectedIndex >= 0 ? RobAdvModeCombo.SelectedIndex : 49;
            JumpToRobAdvModule(cur);
        }

        private void UpdateRobAdvContextLabels(int mode)
        {
            if (RobAdvParam1Label == null) return;
            if (mode == 31)
            {
                RobAdvParam1Label.Text = "Line Kp / Kd / Max:";
                RobAdvParam2Label.Text = "Track Scale / IMU:";
                RobAdvParam3Label.Text = "Payload / Bias:";
                RobAdvParam4Label.Text = "Sensor Noise:";
            }
            else if (mode == 32)
            {
                RobAdvParam1Label.Text = "Target X / Y / Z (m):";
                RobAdvParam2Label.Text = "DLS λ / Microstep:";
                RobAdvParam3Label.Text = "Load (kg) / Stiff:";
                RobAdvParam4Label.Text = "Obstacle Margin:";
            }
            else if (mode == 33)
            {
                RobAdvParam1Label.Text = "Room Pose X / Y / Z:";
                RobAdvParam2Label.Text = "LiDAR Rays / FoV:";
                RobAdvParam3Label.Text = "Particles / Loops:";
                RobAdvParam4Label.Text = "Odometry Noise:";
            }
            else if (mode == 34)
            {
                RobAdvParam1Label.Text = "Quad X / Y / Z (m):";
                RobAdvParam2Label.Text = "Attitude R / P / Y:";
                RobAdvParam3Label.Text = "Load (kg) / K_stiff:";
                RobAdvParam4Label.Text = "Teleop Delay (ms):";
            }
            else if (mode == 49)
            {
                RobAdvParam1Label.Text = "Pose X / Y / Z (m):";
                RobAdvParam2Label.Text = "Ext Wrench Fz (N):";
                RobAdvParam3Label.Text = "Payload (kg) / Stiff:";
                RobAdvParam4Label.Text = "Damping:";
            }
            else if (mode == 50)
            {
                RobAdvParam1Label.Text = "Crank L2 (mm):";
                RobAdvParam2Label.Text = "Target Δq (°):";
                RobAdvParam3Label.Text = "Duration / Stiff:";
                RobAdvParam4Label.Text = "Jerk Scale:";
            }
            else if (mode == 51)
            {
                RobAdvParam1Label.Text = "Pop Obs X / Y (m):";
                RobAdvParam2Label.Text = "Goal R / P / Y:";
                RobAdvParam3Label.Text = "Agents / Gain:";
                RobAdvParam4Label.Text = "Repulse Gain:";
            }
            else if (mode == 52)
            {
                RobAdvParam1Label.Text = "Focal fx (px) / Y:";
                RobAdvParam2Label.Text = "Baseline (mm):";
                RobAdvParam3Label.Text = "Depth Z (m):";
                RobAdvParam4Label.Text = "Pixel Noise:";
            }
            else if (mode == 53)
            {
                RobAdvParam1Label.Text = "TCP Speed (m/s):";
                RobAdvParam2Label.Text = "Fault (>0=CrossFault):";
                RobAdvParam3Label.Text = "Payload (kg):";
                RobAdvParam4Label.Text = "Cycle Count:";
            }
            else
            {
                RobAdvParam1Label.Text = "Pose X / Y / Z (m):";
                RobAdvParam2Label.Text = "Roll / Pitch / Yaw (°):";
                RobAdvParam3Label.Text = "True Load (kg) / Stiff:";
                RobAdvParam4Label.Text = "Odom Noise / Gust (N):";
            }
        }

        private void InitializeRobAdvCharts()
        {
            if (RobAdvTopChart == null) return;
            SetupPlot(RobAdvTopChart, "X / Time", "Y / Angle / Z", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupPlot(RobAdvBotChart, "Step / Time", "Error / Force / 3σ", AxisTickStyle.Plain, AxisTickStyle.Plain);
        }

        private void OnRobAdvSpatialSizeChanged(object sender, SizeChangedEventArgs e)
        {
            RedrawRobAdvSpatialCanvas();
        }

        private void RedrawRobAdvSpatialCanvas()
        {
            if (RobAdvSpatialCanvas == null) return;
            RobAdvSpatialCanvas.Children.Clear();
            double w = RobAdvSpatialCanvas.ActualWidth;
            double h = RobAdvSpatialCanvas.ActualHeight;
            if (w < 20 || h < 20 || _robSpatialRenderer == null) return;
            _robSpatialRenderer(RobAdvSpatialCanvas, w, h);
        }

        private void OnRobAdvParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingRobCatalog) return;
            if (IsLoaded)
            {
                RefreshRobCatalogList();
                RunRobAdvModule();
            }
        }

        private void OnRunRobAdvModule(object sender, RoutedEventArgs e)
        {
            RunRobAdvModule();
        }

        private void RunRobAdvModule()
        {
            if (RobAdvModeCombo == null || RobAdvTopChart == null) return;
            int mode = Math.Max(0, RobAdvModeCombo.SelectedIndex);
            UpdateRobAdvContextLabels(mode);
            double x = RobAdvClamp(RobAdvParse(RobAdvXBox != null ? RobAdvXBox.Text : "0.42", 0.42), -0.85, 0.85);
            double y = RobAdvClamp(RobAdvParse(RobAdvYBox != null ? RobAdvYBox.Text : "0.18", 0.18), -0.85, 0.85);
            double z = RobAdvClamp(RobAdvParse(RobAdvZBox != null ? RobAdvZBox.Text : "0.34", 0.34), 0.05, 0.90);
            double roll = RobAdvParse(RobAdvRollBox != null ? RobAdvRollBox.Text : "0", 0.0);
            double pitch = RobAdvParse(RobAdvPitchBox != null ? RobAdvPitchBox.Text : "90", 90.0);
            double yaw = RobAdvParse(RobAdvYawBox != null ? RobAdvYawBox.Text : "15", 15.0);
            double loadKg = RobAdvClamp(RobAdvParse(RobAdvLoadBox != null ? RobAdvLoadBox.Text : "3.5", 3.5), 0.1, 10.0);
            double stiff = RobAdvClamp(RobAdvParse(RobAdvStiffBox != null ? RobAdvStiffBox.Text : "1200", 1200.0), 100.0, 5000.0);
            double noise = RobAdvClamp(RobAdvParse(RobAdvNoiseBox != null ? RobAdvNoiseBox.Text : "1.0", 1.0), 0.1, 5.0);

            RobAdvTopChart.Visibility = Visibility.Visible;
            if (RobAdv3dScene != null) RobAdv3dScene.Visibility = Visibility.Collapsed;
            RobAdvTopChart.ClearAll();
            RobAdvBotChart.ClearAll();
            if (RobAdvKpiBar != null)
            {
                RobAdvKpiBar.SetCard(0, "ROBOTICS MODE", "#" + (mode + 1), KpiStatusKind.Neutral);
                RobAdvKpiBar.SetCard(1, "TARGET POSE", string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", x, y, z), KpiStatusKind.Neutral);
                RobAdvKpiBar.SetCard(2, "PAYLOAD", loadKg.ToString("F1", CultureInfo.InvariantCulture) + " kg", KpiStatusKind.Neutral);
                RobAdvKpiBar.SetCard(3, "SAFETY STD", "ISO/TS 15066", KpiStatusKind.Pass);
            }
            RobAdvBotChart.ClearAll();

            if (mode == 0)
            {
                Pose6DofIkResult res = RoboticsAdvancedLabEngine.Solve6DofPoseIk(
                    x, y, z, roll, pitch, yaw,
                    new[] { 15.0, -35.0, 70.0, -35.0, 45.0, 0.0 },
                    Robot6DofPreset.Ur5eCobot, loadKg);

                var jIdx = new double[6];
                var ox = new double[7]; var oz = new double[7];
                ox[0] = 0.0; oz[0] = 0.0;
                for (int i = 0; i < 6; i++)
                {
                    jIdx[i] = i + 1;
                    ox[i + 1] = res.DhTable[i].Origin.X;
                    oz[i + 1] = res.DhTable[i].Origin.Z;
                }
                SyncRob3dViewportFromAngles(res.JointAnglesDeg, "6-DOF Pose IK");
                RobAdvTopTitle.Text = "6-DOF POSE IK SIDE-VIEW SKELETON (X vs Z Meters)";
                RobAdvTopChart.SetAxisStyle("X (m)", "Z (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, ox, oz);
                var chainPts = new Point3DInfo[res.DhTable.Length + 1];
                chainPts[0] = new Point3DInfo(0, 0, 0);
                for (int i = 0; i < res.DhTable.Length; i++) chainPts[i + 1] = res.DhTable[i].Origin;
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawIsometric3DChain(cv, w, h, chainPts, "3D 6-DOF IK Arm Chain"); };

                RobAdvBotTitle.Text = "CONVERGED JOINT ANGLES θ1..θ6 (deg)";
                RobAdvBotChart.SetAxisStyle("Joint i", "Angle (deg)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, jIdx, res.JointAnglesDeg);

                var sb = new StringBuilder();
                sb.AppendLine(res.Summary);
                sb.AppendLine();
                sb.AppendLine("D-H TABLE (θ°, d m, a m, α°):");
                for (int i = 0; i < res.DhTable.Length; i++)
                {
                    DhFrameEntry d = res.DhTable[i];
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "J{0}: θ={1,6:F1}°  d={2:F3}  a={3:F3}  α={4,5:F1}° -> ({5:F3},{6:F3},{7:F3})",
                        d.JointIndex, d.ThetaDeg, d.D_Meters, d.A_Meters, d.AlphaDeg, d.Origin.X, d.Origin.Y, d.Origin.Z));
                }
                RobAdvReadoutBox.Text = sb.ToString();
            }
            else if (mode == 1)
            {
                MoveJvsMoveLResult res = RoboticsAdvancedLabEngine.CompareMoveJvsMoveL(
                    new Point3DInfo(0.32, -0.22, 0.30),
                    new Point3DInfo(x, y, z),
                    Robot6DofPreset.Ur5eCobot, 36);

                var mjX = new double[res.MoveJTcp.Length]; var mjY = new double[res.MoveJTcp.Length];
                var mlX = new double[res.MoveLTcp.Length]; var mlY = new double[res.MoveLTcp.Length];
                for (int i = 0; i < res.MoveJTcp.Length; i++)
                {
                    mjX[i] = res.MoveJTcp[i].X; mjY[i] = res.MoveJTcp[i].Y;
                    mlX[i] = res.MoveLTcp[i].X; mlY[i] = res.MoveLTcp[i].Y;
                }
                RobAdvTopTitle.Text = "TCP XY PATH: ■ MoveJ (Curved Joint Arc)  ■ MoveL (Straight Cartesian SLERP)";
                RobAdvTopChart.SetAxisStyle("TCP X (m)", "TCP Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(1, mjX, mjY);
                RobAdvTopChart.SetParametricData(2, mlX, mlY);

                RobAdvBotTitle.Text = "PEAK JOINT VELOCITY (°/s): ■ MoveJ  ■ MoveL";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Max |q̇| (°/s)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.TimeSec, res.MoveJMaxJointVelDegS);
                RobAdvBotChart.SetParametricData(3, res.TimeSec, res.MoveLMaxJointVelDegS);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawIsometric3DChain(cv, w, h, res.MoveLTcp, "3D MoveL Cartesian Path"); };
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 2)
            {
                ArmDynamicsResult res = RoboticsAdvancedLabEngine.SimulateArmDynamics(loadKg, 1.0, stiff);
                RobAdvTopTitle.Text = "EULER-LAGRANGE TRACKING: ■ Reference  ■ PID  ■ Computed Torque  ■ Adaptive Slotine-Li";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Joint q1 (deg)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(4, res.TimeSec, res.RefDeg);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.PidDeg);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.ComputedTorqueDeg);
                RobAdvTopChart.SetParametricData(2, res.TimeSec, res.AdaptiveDeg);

                RobAdvBotTitle.Text = "ISO/TS 15066 IMPEDANCE VIRTUAL-WALL CONTACT FORCE (N, Limit=140 N)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Force (N)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(3, res.TimeSec, res.ContactForceN);
                RobAdvBotChart.SetHorizontalGuides(new[] { 140.0 }, new[] { "ISO/TS 15066 140N" }, new[] { true });
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawLabelBanner(cv, w, h, "RNE Dynamics & ISO/TS 15066 Wall"); };
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 3)
            {
                var obstacles = new[]
                {
                    new SpatialObstacle { X = 1.2, Y = 1.0, Radius = 0.35, Label = "PillarA" },
                    new SpatialObstacle { X = 1.9, Y = 1.9, Radius = 0.40, Label = "PillarB" }
                };
                PlannedPathResult astar = RoboticsAdvancedLabEngine.PlanPathAStar(0.25, 0.25, 2.65, 2.65, obstacles, 3.0, 40);
                PlannedPathResult rrt = RoboticsAdvancedLabEngine.PlanPathRrtStar(0.25, 0.25, 2.65, 2.65, obstacles, 3.0, 450);
                EkfSlamResult slam = RoboticsAdvancedLabEngine.SimulateEkfSlam(160, noise);

                RobAdvTopTitle.Text = "NAVIGATION & EKF-SLAM: ■ True Path  ■ Odometry Drift  ■ EKF SLAM  ■ A*  ■ RRT*";
                RobAdvTopChart.SetAxisStyle("World X (m)", "World Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(4, slam.TrueX, slam.TrueY);
                RobAdvTopChart.SetParametricData(1, slam.OdomX, slam.OdomY);
                RobAdvTopChart.SetParametricData(2, slam.EkfX, slam.EkfY);
                if (astar.Found) RobAdvTopChart.SetParametricData(0, astar.PathX, astar.PathY);
                if (rrt.Found) RobAdvTopChart.SetParametricData(3, rrt.PathX, rrt.PathY);

                var stepIdx = new double[slam.Sigma3MajorM.Length];
                for (int i = 0; i < stepIdx.Length; i++) stepIdx[i] = i;
                RobAdvBotTitle.Text = "EKF-SLAM 3σ COVARIANCE UNCERTAINTY ELLIPSE RADII (m)";
                RobAdvBotChart.SetAxisStyle("Step k", "3σ Radius (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, stepIdx, slam.Sigma3MajorM);
                RobAdvBotChart.SetParametricData(2, stepIdx, slam.Sigma3MinorM);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawSlamAndObstacles(cv, w, h, slam, obstacles); };
                RobAdvReadoutBox.Text = astar.Summary + "\r\n" + rrt.Summary + "\r\n" + slam.Summary;
            }
            else if (mode == 4)
            {
                const string sampleUrdf =
                    "<robot name=\"enf_ur5e_twin\">" +
                    "<link name=\"base_link\"/><link name=\"shoulder_link\"/><link name=\"upper_arm_link\"/><link name=\"forearm_link\"/>" +
                    "<joint name=\"shoulder_pan\" type=\"revolute\"><limit lower=\"-3.14159\" upper=\"3.14159\"/></joint>" +
                    "<joint name=\"shoulder_lift\" type=\"revolute\"><limit lower=\"-3.14159\" upper=\"3.14159\"/></joint>" +
                    "<joint name=\"elbow\" type=\"revolute\"><limit lower=\"-2.79\" upper=\"2.79\"/></joint>" +
                    "</robot>";
                UrdfModelSummary urdf = RoboticsAdvancedLabEngine.ParseUrdfXml(sampleUrdf);
                DeltaRobotResult delta = RoboticsAdvancedLabEngine.SolveDeltaParallelIk(0.08, -0.05, -0.45);
                QuadrotorSimResult uav = RoboticsAdvancedLabEngine.SimulateQuadrotorHover(1.5, 1.0, noise);

                RobAdvTopTitle.Text = "6-DOF QUADROTOR CASCADE CONTROL: ■ Altitude Z (m)  ■ Horizontal X (m)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Position (m)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, uav.TimeSec, uav.AltitudeZ);
                RobAdvTopChart.SetParametricData(2, uav.TimeSec, uav.PosX);

                RobAdvBotTitle.Text = "QUADROTOR INNER ATTITUDE PITCH θ(t) RESPONSE TO WIND GUST";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Pitch (deg)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, uav.TimeSec, uav.PitchDeg);
                var flightTrail = new Point3DInfo[Math.Max(2, uav.TimeSec.Length / 10)];
                for (int i = 0; i < flightTrail.Length; i++)
                {
                    int idx = Math.Min(uav.TimeSec.Length - 1, i * 10);
                    flightTrail[i] = new Point3DInfo(uav.PosX[idx] * 0.3, 0.1 * Math.Sin(i * 0.3), uav.AltitudeZ[idx] * 0.4);
                }
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawIsometric3DChain(cv, w, h, flightTrail, "Quadrotor 3D Flight & Delta Twin"); };
                RobAdvReadoutBox.Text = urdf.Summary + "\r\n" + delta.Summary + "\r\n" + uav.Summary;
            }
            else if (mode == 5)
            {
                const int nPts = 60;
                var tArr = new double[nPts];
                for (int i = 0; i < nPts; i++) tArr[i] = i * 0.05;
                Func<double, double[]> evalStep = delegate(double loadScale)
                {
                    var yOut = new double[nPts];
                    double wn = 4.2 / Math.Sqrt(Math.Max(0.3, loadScale));
                    double zeta = 0.48 * Math.Sqrt(Math.Max(0.3, loadScale));
                    for (int i = 0; i < nPts; i++)
                    {
                        double wd = wn * Math.Sqrt(Math.Max(0.05, 1.0 - zeta * zeta));
                        yOut[i] = 1.0 - Math.Exp(-zeta * wn * tArr[i]) * (Math.Cos(wd * tArr[i]) + (zeta * wn / wd) * Math.Sin(wd * tArr[i]));
                    }
                    return yOut;
                };
                double[] nom = evalStep(1.0);
                MonteCarloEnvelopeResult mc = LabCurriculumEngine.RunToleranceMonteCarlo(
                    tArr, nom, 50, 0.90, 1.10,
                    delegate(Random rng) { return evalStep(1.0 + 0.12 * LabCurriculumEngine.NextGaussian(rng)); },
                    delegate(double[] c) { return c[c.Length - 1]; });
                RobAdvTopTitle.Text = "ROBOTICS MONTE CARLO PAYLOAD TOLERANCE ENVELOPE (50 RUNS)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Step Response", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, mc.XAxis, mc.NominalY);
                RobAdvTopChart.SetParametricData(1, mc.XAxis, mc.P05EnvelopeY);
                RobAdvTopChart.SetParametricData(2, mc.XAxis, mc.P95EnvelopeY);

                RobAdvBotTitle.Text = "MONTE CARLO MEAN TRAJECTORY";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Mean", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(3, mc.XAxis, mc.MeanY);

                GuidedLabExperiment[] all = LabCurriculumEngine.GetStandardExperiments(LabDomainKind.RoboticsAndMechatronics);
                var sb = new StringBuilder();
                sb.AppendLine(mc.Summary);
                sb.AppendLine();
                sb.AppendLine("[RUBRIC ACCEPTANCE WINDOWS — SYNTHETIC MIDPOINT CHECK (NOT STUDENT MEASUREMENT)]");
                for (int i = 0; i < all.Length; i++)
                {
                    double val = 0.5 * (all[i].AcceptanceMin + all[i].AcceptanceMax);
                    LabGradingResult g = LabCurriculumEngine.GradeExperiment(all[i], val);
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "[{0}] {1} -> Sample Midpoint {2:F2} in [{3:F2},{4:F2}] ({5})",
                        all[i].Id, all[i].Title, val, all[i].AcceptanceMin, all[i].AcceptanceMax, g.VerdictText));
                }
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawLabelBanner(cv, w, h, "Robotics Monte Carlo & Rubric Reference (Demo)"); };
                RobAdvReadoutBox.Text = sb.ToString();
            }
            else if (mode == 6)
            {
                const string fullUrdf =
                    "<robot name=\"ur5e_se3_twin\">" +
                    "<joint name=\"shoulder_pan\" type=\"revolute\"><origin xyz=\"0 0 0.163\" rpy=\"0 0 0\"/><axis xyz=\"0 0 1\"/></joint>" +
                    "<joint name=\"shoulder_lift\" type=\"revolute\"><origin xyz=\"0 0.138 0\" rpy=\"0 1.5708 0\"/><axis xyz=\"0 1 0\"/></joint>" +
                    "<joint name=\"elbow\" type=\"revolute\"><origin xyz=\"0 0 0.425\" rpy=\"0 0 0\"/><axis xyz=\"0 1 0\"/></joint>" +
                    "<joint name=\"wrist_1\" type=\"revolute\"><origin xyz=\"0 0 0.392\" rpy=\"0 1.5708 0\"/><axis xyz=\"0 1 0\"/></joint>" +
                    "<joint name=\"wrist_2\" type=\"revolute\"><origin xyz=\"0 0.133 0\" rpy=\"0 0 0\"/><axis xyz=\"0 0 1\"/></joint>" +
                    "<joint name=\"wrist_3\" type=\"revolute\"><origin xyz=\"0 0 0.100\" rpy=\"0 0 0\"/><axis xyz=\"0 1 0\"/></joint>" +
                    "</robot>";
                UrdfKinematicChainResult urdf = RoboticsGapClosureEngine.BuildUrdfKinematicChain(
                    fullUrdf, new[] { yaw, pitch - 90.0, 45.0, -30.0, roll, 15.0 });
                var jX = new double[urdf.LinkOrigins.Length];
                var jZ = new double[urdf.LinkOrigins.Length];
                var jY = new double[urdf.LinkOrigins.Length];
                for (int i = 0; i < urdf.LinkOrigins.Length; i++)
                {
                    jX[i] = urdf.LinkOrigins[i].X;
                    jY[i] = urdf.LinkOrigins[i].Y;
                    jZ[i] = urdf.LinkOrigins[i].Z;
                }
                RobAdvTopTitle.Text = "URDF 3D SE(3) KINEMATIC CHAIN (X vs Z Meters)";
                RobAdvTopChart.SetAxisStyle("X (m)", "Z (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, jX, jZ);

                RobAdvBotTitle.Text = "URDF TOP-DOWN PROJECTION (X vs Y Meters)";
                RobAdvBotChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, jX, jY);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawIsometric3DChain(cv, w, h, urdf.LinkOrigins, "URDF SE(3) 3D Arm Twin"); };
                RobAdvReadoutBox.Text = urdf.Summary + "\r\n\r\n--- GENERATED URSCRIPT EXPORT ---\r\n" + urdf.UrScriptExport;
            }
            else if (mode == 7)
            {
                MclLocalizationResult mcl = RoboticsGapClosureEngine.SimulateMclParticleFilter(100, 180);
                PoseGraphSlamResult pg = RoboticsGapClosureEngine.SimulatePoseGraphSlam(40);
                RobAdvTopTitle.Text = "POSE-GRAPH LOOP-CLOSURE SLAM: ■ True Loop  ■ Odometry Drift  ■ Gauss-Newton Optimized";
                RobAdvTopChart.SetAxisStyle("World X (m)", "World Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(4, pg.TrueX, pg.TrueY);
                RobAdvTopChart.SetParametricData(1, pg.OdomX, pg.OdomY);
                RobAdvTopChart.SetParametricData(2, pg.OptimizedX, pg.OptimizedY);

                RobAdvBotTitle.Text = "AMCL PARTICLE FILTER GLOBAL LOCALIZATION ERROR (m)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Error (m)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, mcl.TimeSec, mcl.ErrorMeters);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawMclParticles(cv, w, h, mcl); };
                RobAdvReadoutBox.Text = mcl.Summary + "\r\n" + pg.Summary;
            }
            else if (mode == 8)
            {
                DwaMovingResult dwa = RoboticsGapClosureEngine.SimulateDwaMovingObstacles(110);
                IlqrSwingUpResult ilqr = RoboticsGapClosureEngine.SolveNonlinearIlqr(120);
                RobAdvTopTitle.Text = "DWA MOVING-OBSTACLE PLANNER: ■ Robot Path  ■ Moving Obs 1  ■ Moving Obs 2";
                RobAdvTopChart.SetAxisStyle("World X (m)", "World Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, dwa.RobotX, dwa.RobotY);
                RobAdvTopChart.SetParametricData(1, dwa.Obs1X, dwa.Obs1Y);
                RobAdvTopChart.SetParametricData(3, dwa.Obs2X, dwa.Obs2Y);

                RobAdvBotTitle.Text = "NONLINEAR PENDULUM OPTIMAL SWING-UP (■ Angle θ°  ■ Control Torque Nm)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Deg / Nm", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, ilqr.TimeSec, ilqr.ThetaDeg);
                RobAdvBotChart.SetParametricData(1, ilqr.TimeSec, ilqr.TorqueNm);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawDwaArena(cv, w, h, dwa); };
                RobAdvReadoutBox.Text = dwa.Summary + "\r\n" + ilqr.Summary;
            }
            else if (mode == 9)
            {
                IbvsServoResult ibvs = RoboticsGapClosureEngine.SimulateIbvsVisualServo(70);
                MysteryFaultChallenge mf = OnlineLabPlatformEngine.GenerateMysteryFault(LabDomainKind.RoboticsAndMechatronics, 77);
                RobAdvTopTitle.Text = "EYE-IN-HAND IBVS IMAGE-PLANE TRAJECTORY (■ Corner 0 Path  ■ Target Corners)";
                RobAdvTopChart.SetAxisStyle("Normalized u", "Normalized v", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, ibvs.FeatureU0, ibvs.FeatureV0);
                RobAdvTopChart.SetScatterMode(2, true);
                RobAdvTopChart.SetParametricData(2, ibvs.TargetU, ibvs.TargetV);

                RobAdvBotTitle.Text = "IBVS EXPONENTIAL FEATURE ERROR CONVERGENCE (Pixels RMS)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "RMS Error (px)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, ibvs.TimeSec, ibvs.PixelErrorRms);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawIbvsCameraView(cv, w, h, ibvs); };
                RobAdvReadoutBox.Text = ibvs.Summary + "\r\n\r\n" + mf.SymptomSummary;
            }
            else if (mode == 10)
            {
                double[] q = { yaw, pitch - 90.0, 45.0, -30.0, roll, 15.0 };
                JacobianSingularityResult js = RoboticsFrontierEngine.AnalyzeJacobianStaticsAndSingularity(q, -25.0);
                var jIdx = new[] { 1.0, 2.0, 3.0, 4.0, 5.0, 6.0 };
                RobAdvTopTitle.Text = "6-DOF GEOMETRIC JACOBIAN STATIC TORQUES τ = J^T F (Nm)";
                RobAdvTopChart.SetAxisStyle("Joint i", "Torque τ_i (Nm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, jIdx, js.StaticJointTorquesNm);

                RobAdvBotTitle.Text = "YOSHIKAWA MANIPULABILITY & SELF-COLLISION CLEARANCE";
                RobAdvBotChart.SetAxisStyle("Metric (0:w*100  1:σ_min  2:Clear m)", "Value", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, new[] { 0.0, 1.0, 2.0 },
                    new[] { js.ManipulabilityYoshikawa * 100.0, js.MinSingularValue, js.SelfCollisionClearanceM });
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawLabelBanner(cv, w, h, "Jacobian Statics & Singularity"); };
                RobAdvReadoutBox.Text = js.Summary;
            }
            else if (mode == 11)
            {
                NmpcAvoidanceResult nmpc = RoboticsFrontierEngine.SolveFullStateNmpc(90);
                RobAdvTopTitle.Text = "FULL-STATE NMPC RECEDING-HORIZON OBSTACLE AVOIDANCE (X vs Y m)";
                RobAdvTopChart.SetAxisStyle("World X (m)", "World Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, nmpc.PathX, nmpc.PathY);

                RobAdvBotTitle.Text = "NMPC OPTIMAL INPUTS (■ Linear v m/s  ■ Angular ω rad/s)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Control Effort", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, nmpc.TimeSec, nmpc.ControlV);
                RobAdvBotChart.SetParametricData(1, nmpc.TimeSec, nmpc.ControlW);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h)
                {
                    DrawLabelBanner(cv, w, h, "NMPC Obstacle Avoidance");
                    double sc = Math.Min(w, h) / 3.0, ox = 14, oy = h - 14;
                    double rPx = nmpc.ObsRadiusM * sc;
                    var obsEl = new Ellipse { Width = 2 * rPx, Height = 2 * rPx, Fill = Brushes.OrangeRed, Opacity = 0.6 };
                    Canvas.SetLeft(obsEl, ox + nmpc.ObsCenterX * sc - rPx); Canvas.SetTop(obsEl, oy - nmpc.ObsCenterY * sc - rPx);
                    cv.Children.Add(obsEl);
                    for (int k = 0; k < nmpc.PathX.Length; k += 4)
                    {
                        var dot = new Ellipse { Width = 4, Height = 4, Fill = Brushes.Cyan };
                        Canvas.SetLeft(dot, ox + nmpc.PathX[k] * sc - 2); Canvas.SetTop(dot, oy - nmpc.PathY[k] * sc - 2);
                        cv.Children.Add(dot);
                    }
                };
                RobAdvReadoutBox.Text = nmpc.Summary;
            }
            else if (mode == 12)
            {
                ZmpLipmWalkerResult zmp = RoboticsFrontierEngine.SimulateZmpLipmWalker(0.80, 0.60);
                RobAdvTopTitle.Text = "IEEE RAS BIPEDAL LIPM WALKING: ■ CoM Lateral y(t)  ■ ZMP Actual  ■ ZMP Ref";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Lateral Y (m)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, zmp.TimeSec, zmp.ComY);
                RobAdvTopChart.SetParametricData(2, zmp.TimeSec, zmp.ZmpActualY);
                RobAdvTopChart.SetParametricData(4, zmp.TimeSec, zmp.ZmpRefY);

                RobAdvBotTitle.Text = "BIPEDAL FORWARD PROGRESSION CoM X(t) vs Y(t)";
                RobAdvBotChart.SetAxisStyle("CoM X (m)", "CoM Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(3, zmp.ComX, zmp.ComY);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawLabelBanner(cv, w, h, "LIPM Bipedal ZMP Foot Polygon"); };
                RobAdvReadoutBox.Text = zmp.Summary;
            }
            else if (mode == 13)
            {
                IcpAndVioResult icp = RoboticsFrontierEngine.RunIcpPointCloudAndVio();
                RobAdvTopTitle.Text = "3D POINT-CLOUD ARUN-HORN SVD ICP: ■ Misaligned Src  ■ Aligned  ■ Target";
                RobAdvTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetScatterMode(1, true);
                RobAdvTopChart.SetScatterMode(2, true);
                RobAdvTopChart.SetScatterMode(4, true);
                RobAdvTopChart.SetParametricData(1, icp.SrcX, icp.SrcY);
                RobAdvTopChart.SetParametricData(2, icp.AlignedX, icp.AlignedY);
                RobAdvTopChart.SetParametricData(4, icp.TargetX, icp.TargetY);

                RobAdvBotTitle.Text = "VIO vs IMU-ONLY DRIFT COMPARISON (RMSE m)";
                RobAdvBotChart.SetAxisStyle("Method (0:ICP Init 1:ICP Final 2:IMU 3:VIO)", "RMSE (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, new[] { 0.0, 1.0, 2.0, 3.0 },
                    new[] { icp.IcpInitialRmseM, icp.IcpFinalRmseM, icp.ImuOnlyDriftM, icp.VioFusedRmseM });
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawLabelBanner(cv, w, h, "ICP Point-Cloud & VIO Fusion"); };
                RobAdvReadoutBox.Text = icp.Summary;
            }
            else if (mode == 14) // ROS 2 rosbridge JSON + KUKA/ABB/FANUC + ISO/TS 15066
            {
                double[] q = { yaw, pitch - 90.0, 45.0, -30.0, roll, 15.0 };
                Ros2AndVendorExportResult exp = RoboticsFrontierEngine.BuildRos2BridgeAndVendorCode(q, loadKg * 18.0, 1.2);
                RobAdvTopTitle.Text = "COBOT CONTACT FORCE & ISO/TS 15066 REGIONAL THRESHOLDS (N)";
                RobAdvTopChart.SetAxisStyle("Region (0:Applied 1:Skull 2:Chest 3:Hand)", "Force Limit (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, new[] { 0.0, 1.0, 2.0, 3.0 }, new[] { loadKg * 18.0, 130.0, 140.0, 140.0 });

                RobAdvBotTitle.Text = "JOINT ANGLES EXPORTED TO ROS 2 / KUKA / ABB / FANUC (deg)";
                RobAdvBotChart.SetAxisStyle("Joint i", "Angle (deg)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, new[] { 1.0, 2.0, 3.0, 4.0, 5.0, 6.0 }, q);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawLabelBanner(cv, w, h, "ROS 2 + Multi-Vendor + ISO 15066"); };
                RobAdvReadoutBox.Text = exp.Summary + "\r\n\r\n" + exp.Iso15066SafetyReport
                    + "\r\n--- ROS 2 /joint_states ---\r\n" + exp.Ros2JointStateJson
                    + "\r\n\r\n--- KUKA KRL ---\r\n" + exp.KukaKrlCode
                    + "\r\n\r\n--- ABB RAPID ---\r\n" + exp.AbbRapidCode
                    + "\r\n\r\n--- FANUC TP ---\r\n" + exp.FanucTpCode;
            }
            else if (mode == 15) // Coupled BLDC-FOC + SVPWM + Thermal Tj
            {
                MotorSvpwmThermalResult res = RoboticsAnalogEquivalentsEngine.SimulateMotorDriveAndSvpwm(1500.0, 0.85, 24.0);
                RobAdvTopTitle.Text = "BLDC-FOC SPEED & q-AXIS CURRENT: ■ Speed (RPM/100)  ■ Iq (A)";
                var rpmScaled = new double[res.SpeedRpm.Length];
                for (int i = 0; i < rpmScaled.Length; i++) rpmScaled[i] = res.SpeedRpm[i] / 100.0;
                RobAdvTopChart.SetAxisStyle("Time (s)", "RPM/100 & Iq (A)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, rpmScaled);
                RobAdvTopChart.SetParametricData(2, res.TimeSec, res.CurrentQAmps);

                RobAdvBotTitle.Text = "INVERTER REGEN DC BUS (V) & MOSFET JUNCTION TEMP Tj (°C)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Vbus (V) / Tj (°C)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(3, res.TimeSec, res.DcBusVolts);
                RobAdvBotChart.SetParametricData(1, res.TimeSec, res.MosfetTempC);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 16) // Analog Servo Sensors (LVDT, Resolver R/D, Load-Cell)
            {
                AnalogRoboticsSensorsResult res = RoboticsAnalogEquivalentsEngine.SimulateAnalogRoboticsSensors();
                RobAdvTopTitle.Text = "RESOLVER TYPE-II R/D TRACKING: ■ True Angle (deg)  ■ Tracked (deg)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Angle (deg)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.TrueAngleDeg);
                RobAdvTopChart.SetParametricData(2, res.TimeSec, res.ResolverTrackedDeg);

                RobAdvBotTitle.Text = "LVDT SYNCHRONOUS DEMOD (V) & 50Hz BESSEL FORCE FILTER (N)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "LVDT (V) / Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(3, res.TimeSec, res.LvdtDemodVolts);
                RobAdvBotChart.SetParametricData(1, res.TimeSec, res.FilteredForceN);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 17) // Electro-Hydraulic Servo-Valve + Soft Pneumatic PCC Arm
            {
                HydraulicAndSoftRobotResult res = RoboticsAnalogEquivalentsEngine.SimulateHydraulicAndSoftRobot(140.0);
                RobAdvTopTitle.Text = "ELECTRO-HYDRAULIC SERVO-VALVE: ■ Piston Position (m)  ■ Pressure (bar/100)";
                var pScaled = new double[res.ChamberPressureBar.Length];
                for (int i = 0; i < pScaled.Length; i++) pScaled[i] = res.ChamberPressureBar[i] / 100.0;
                RobAdvTopChart.SetAxisStyle("Time (s)", "Pos (m) / P (100 bar)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.PistonPosM);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, pScaled);

                RobAdvBotTitle.Text = "SOFT PNEUMATIC CONTINUUM (PCC) BACKBONE ARC (X vs Z m)";
                RobAdvBotChart.SetAxisStyle("Arc X (m)", "Arc Z (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.SoftArmX, res.SoftArmZ);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 18) // LuGre Stribeck Friction + Diploma IR Line-Follower
            {
                LuGreAndLineFollowerResult res = RoboticsAnalogEquivalentsEngine.SimulateLuGreAndLineFollower();
                RobAdvTopTitle.Text = "LUGRE DYNAMIC STRIBECK FRICTION CURVE (N vs Velocity m/s)";
                RobAdvTopChart.SetAxisStyle("Velocity (m/s)", "Friction Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(1, res.VelocityMps, res.LuGreFrictionN);

                RobAdvBotTitle.Text = "K-12/DIPLOMA PID IR LINE-FOLLOWER TRAJECTORY (X vs Y m)";
                RobAdvBotChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.RoverPathX, res.RoverPathY);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 19) // Sim-to-Real Domain-Randomized RL + Live rosbridge JSON
            {
                SimToRealRlResult res = RoboticsAnalogEquivalentsEngine.RunSimToRealRlAndRosBridge(60);
                RobAdvTopTitle.Text = "SIM-TO-REAL RL REWARD: ■ Nominal Policy  ■ Domain-Randomized Policy";
                RobAdvTopChart.SetAxisStyle("Episode", "Return", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(1, res.Episode, res.NominalReward);
                RobAdvTopChart.SetParametricData(2, res.Episode, res.DomainRandReward);

                var delta = new double[res.Episode.Length];
                for (int i = 0; i < delta.Length; i++) delta[i] = res.DomainRandReward[i] - res.NominalReward[i];
                RobAdvBotTitle.Text = "DOMAIN RANDOMIZATION GENERALIZATION ADVANTAGE";
                RobAdvBotChart.SetAxisStyle("Episode", "Reward Gain", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.Episode, delta);
                RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n--- Live rosbridge Frame ---\r\n" + res.RosBridgePublishFrame;
            }
            else if (mode == 20) // Hardware Analog Op-Amp PID (±12V Anti-Windup)
            {
                OpAmpHardwarePidResult res = RoboticsDeepFrontierAndAnalogEngine.SimulateOpAmpHardwarePid(3.2, 4.5, 0.25);
                RobAdvTopTitle.Text = "ANALOG OP-AMP PID (±12V): ■ Ideal  ■ Saturated No-AW  ■ Zener Anti-Windup";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Plant Position", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.PlantIdealPid);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.PlantSaturatedNoAw);
                RobAdvTopChart.SetParametricData(2, res.TimeSec, res.PlantZenerAntiWindup);

                var diffAw = new double[res.TimeSec.Length];
                for (int i = 0; i < diffAw.Length; i++) diffAw[i] = res.PlantSaturatedNoAw[i] - res.PlantZenerAntiWindup[i];
                RobAdvBotTitle.Text = "WINDUP OVERSHOOT PENALTY (No-AW minus Zener-AW)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Error Δy", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(3, res.TimeSec, diffAw);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "NO-AW OVERSHOOT", res.OvershootNoAwPct.ToString("F1", CultureInfo.InvariantCulture) + " %", KpiStatusKind.Warning);
                    RobAdvKpiBar.SetCard(1, "ZENER AW OVERSHOOT", res.OvershootAntiWindupPct.ToString("F1", CultureInfo.InvariantCulture) + " %", KpiStatusKind.Pass);
                }
            }
            else if (mode == 21) // Hand-Eye Calibration (AX=XB) + EtherCAT CiA 402 Jitter
            {
                HandEyeAndFieldbusResult res = RoboticsDeepFrontierAndAnalogEngine.RunHandEyeCalibrationAndFieldbus(80);
                RobAdvTopTitle.Text = "IEC 61800 FIELDBUS CYCLIC JITTER: ■ EtherCAT DC (<1μs)  ■ CANopen (~33μs)";
                RobAdvTopChart.SetAxisStyle("PDO Cycle #", "Jitter (μs)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(2, res.CycleIndex, res.EtherCatJitterUs);
                RobAdvTopChart.SetParametricData(1, res.CycleIndex, res.CanOpenJitterUs);

                var ratio = new double[res.CycleIndex.Length];
                for (int i = 0; i < ratio.Length; i++) ratio[i] = res.CanOpenJitterUs[i] / Math.Max(0.1, res.EtherCatJitterUs[i]);
                RobAdvBotTitle.Text = "ETHERCAT DETERMINISM ADVANTAGE RATIO";
                RobAdvBotChart.SetAxisStyle("PDO Cycle #", "CANopen / EtherCAT Jitter", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.CycleIndex, ratio);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "HAND-EYE ROT ERR", res.HandEyeRotErrorDeg.ToString("F2", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(1, "HAND-EYE TRANS", res.HandEyeTransErrorMm.ToString("F2", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
                }
            }
            else if (mode == 22) // LCP Rigid-Body Grasp Force-Closure & 6-DOF Stewart IK
            {
                GraspAndStewartResult res = RoboticsDeepFrontierAndAnalogEngine.SimulateRigidBodyGraspAndStewart(loadKg);
                RobAdvTopTitle.Text = "LCP RIGID-BODY GRASP FORCE CLOSURE QUALITY ε(μ)";
                RobAdvTopChart.SetAxisStyle("Friction Coeff μ", "Grasp Quality ε", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(2, res.FrictionCoeffMu, res.GraspQualityEpsilon);

                RobAdvBotTitle.Text = "6-DOF STEWART-GOUGH PARALLEL PLATFORM IK: ■ Leg 1 (mm)  ■ Leg 4 (mm)";
                RobAdvBotChart.SetAxisStyle("Platform Heave ΔZ (mm)", "Actuator Length (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.PlatformHeaveMm, res.Leg1LengthMm);
                RobAdvBotChart.SetParametricData(3, res.PlatformHeaveMm, res.Leg4LengthMm);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "FORCE CLOSURE", res.ForceClosureValid ? "VALID" : "SLIP", res.ForceClosureValid ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                }
            }
            else if (mode == 23) // RGB-D Depth Cloud + AprilTag SE(3) Pose RMSE
            {
                RgbdAprilTagResult res = RoboticsDeepFrontierAndAnalogEngine.SimulateRgbdPointCloudAndAprilTag(1.25);
                RobAdvTopTitle.Text = "SYNTHETIC RGB-D DEPTH SCAN PROFILE Z(u)";
                RobAdvTopChart.SetAxisStyle("Image Pixel u", "Depth Z (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(2, res.PixelU, res.DepthMeters);

                RobAdvBotTitle.Text = "APRILTAG 36h11 SE(3) PnP CONVERGENCE RMSE (mm)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Pose RMSE (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.PoseTimeSec, res.PoseErrMm);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "APRILTAG RMSE", res.FinalPoseErrMm.ToString("F2", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
                }
            }
            else if (mode == 24) // ISO/TS 15066 SSM Dynamic Separation & Workcell Energy
            {
                WorkcellIsoSsmResult res = RoboticsDeepFrontierAndAnalogEngine.EvaluateWorkcellIsoSsmAndCycleTime(1.6);
                RobAdvTopTitle.Text = "ISO/TS 15066 SSM: ■ Human Separation d(t) (m)  ■ Protective Limit Sp (m)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Distance (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(2, res.TimeSec, res.HumanDistanceM);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.ProtectiveSepSpM);

                RobAdvBotTitle.Text = "COBOT DYNAMIC SPEED DERATING (%) UNDER SSM";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Speed Limit (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.TimeSec, res.CobotSpeedLimitPct);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "PROTECTIVE Sp", res.ProtectiveSepSpM[0].ToString("F2", CultureInfo.InvariantCulture) + " m", KpiStatusKind.Warning);
                    RobAdvKpiBar.SetCard(1, "CYCLE ENERGY", res.CycleEnergyJoules.ToString("F1", CultureInfo.InvariantCulture) + " J", KpiStatusKind.Pass);
                }
            }
            else if (mode == 25) // K-12 8-IR Line-Follower PID
            {
                LineFollowerArenaResult res = RoboticsStandardClosureEngine.SimulateLineFollowerArena(1.8, 0.25);
                RobAdvTopTitle.Text = "K-12 LINE FOLLOWER ARENA: ■ Track Centerline (m)  ■ Rover Path (m)";
                RobAdvTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(1, res.TrackX, res.TrackY);
                RobAdvTopChart.SetParametricData(0, res.RoverX, res.RoverY);
                RobAdvBotTitle.Text = "8-CHANNEL IR SENSOR REFLECTANCE BAR";
                RobAdvBotChart.SetAxisStyle("IR Sensor #", "Reflectance", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, new[] { 0.0, 1, 2, 3, 4, 5, 6, 7 }, res.IrSensorBar);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "RMS CTE", res.CrossTrackRmseMm.ToString("F1", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
            }
            else if (mode == 26) // Ackermann vs Mecanum + Quaternion SLERP
            {
                AckermannMecanumQuatResult res = RoboticsStandardClosureEngine.SimulateAckermannAndMecanum(22.0);
                RobAdvTopTitle.Text = "MOBILE DRIVE COMPARISON: ■ Ackermann (m)  ■ Mecanum Holonomic (m)";
                RobAdvTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.AckermannX, res.AckermannY);
                RobAdvTopChart.SetParametricData(1, res.MecanumX, res.MecanumY);
                RobAdvBotTitle.Text = "UNIT QUATERNION SLERP INTERPOLATION (w(t))";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Quaternion w", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.TimeSec, res.SlerpW);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "QUAT SLERP", "SLERP OK", KpiStatusKind.Pass);
            }
            else if (mode == 27 || mode == 28) // H-Bridge Battery Sag + Industrial Sensors
            {
                HBridgeBatteryAndAnalogSensResult res = RoboticsStandardClosureEngine.SimulateHBridgeBatterySagAndSensors(0.35);
                RobAdvTopTitle.Text = "H-BRIDGE BATTERY SAG: ■ No Bulk Cap (V)  ■ With 4700uF Cap (V)";
                RobAdvTopChart.SetAxisStyle("Time (ms)", "Bus Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeMs, res.VbusNoBulkCap);
                RobAdvTopChart.SetParametricData(1, res.TimeMs, res.VbusWithBulkCap);
                RobAdvBotTitle.Text = "MOSFET TEMP (°C) & HALL CURRENT (A)";
                RobAdvBotChart.SetAxisStyle("Time (ms)", "°C / Amps", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.TimeMs, res.ThermocoupleC);
                RobAdvBotChart.SetParametricData(3, res.TimeMs, res.HallAmps);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "BROWNOUT", res.BrownoutOccurred ? "TRIPPED" : "OK", res.BrownoutOccurred ? KpiStatusKind.Violation : KpiStatusKind.Pass);
                }
            }
            else if (mode == 29) // Hybrid Position/Force Compliance Control
            {
                HybridForcePositionResult res = RoboticsStandardClosureEngine.SimulateHybridForcePositionControl(25.0);
                RobAdvTopTitle.Text = "HYBRID CONTROL: ■ Normal Force F_n (N) vs Target 25 N";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.NormalForceN);
                RobAdvBotTitle.Text = "TANGENTIAL POSITION TRACKING (mm)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Position x (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, res.TimeSec, res.TangentialPosMm);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "FORCE RMSE", res.ForceRmseN.ToString("F2", CultureInfo.InvariantCulture) + " N", KpiStatusKind.Pass);
            }
            else if (mode == 30) // ISO/TS 15066 Effective Mass & ISO 9283 Repeatability
            {
                Iso9283AndEffectiveMassResult res = RoboticsStandardClosureEngine.EvaluateIso15066EffectiveMassAndIso9283(loadKg);
                RobAdvTopTitle.Text = "ISO/TS 15066 EFFECTIVE MASS m_R (kg) vs JOINT ANGLE";
                RobAdvTopChart.SetAxisStyle("Joint θ (deg)", "Effective Mass (kg)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.JointThetaDeg, res.EffectiveMassKg);
                RobAdvBotTitle.Text = "ISO/TS 15066 MAX SAFE PFL SPEED (m/s)";
                RobAdvBotChart.SetAxisStyle("Joint θ (deg)", "v_max (m/s)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, res.JointThetaDeg, res.Iso15066MaxSpeedMps);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "ISO 9283 AP", res.Iso9283AccuracyApMm.ToString("F3", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Neutral);
                    RobAdvKpiBar.SetCard(1, "ISO 9283 RP", res.Iso9283RepeatabilityRpMm.ToString("F3", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
                }
            }
            else if (mode == 31) // S2 K-12 Line Arena + Arduino .ino & IMU Allan/Madgwick
            {
                LineArenaAndImuResult res = RoboticsPhaseS2Engine.RunLineArenaAndImuAllan(2.4, 0.8 * noise);
                RobAdvTopTitle.Text = "S2 LINE-FOLLOWER TRACK (■ Track  ■ Robot Path)";
                RobAdvTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TrackX, res.TrackY);
                RobAdvTopChart.SetParametricData(1, res.RobotX, res.RobotY);
                RobAdvBotTitle.Text = "IMU ALLAN DEVIATION σ(τ) (°/√h)";
                RobAdvBotChart.SetAxisStyle("Cluster τ (s)", "Allan σ", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.AllanTauSec, res.AllanSigmaDegHr);
                RobAdvReadoutBox.Text = res.Summary + "\n\n" + res.ArduinoInoCode;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "MADGWICK DRIFT", res.MadgwickDriftDeg.ToString("F2", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Pass);
            }
            else if (mode == 32) // S2 B.Sc. Stepper Microstepping & 7-DOF DLS IK
            {
                StepperMicrostepAnd7DofIkResult res = RoboticsPhaseS2Engine.RunStepperAnd7DofDlsIk(0.05 * noise);
                RobAdvTopTitle.Text = "STEPPER MICROSTEPPING TORQUE RIPPLE (%)";
                RobAdvTopChart.SetAxisStyle("Microstep 1/N", "Ripple (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.MicrostepDiv, res.RippleTorquePct);
                RobAdvBotTitle.Text = "7-DOF DLS IK CONVERGENCE ERROR (mm)";
                RobAdvBotChart.SetAxisStyle("Iteration", "Error (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                var it = new double[res.IkIterErrorMm.Length];
                for (int i = 0; i < it.Length; i++) it[i] = i;
                RobAdvBotChart.SetParametricData(1, it, res.IkIterErrorMm);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "CLEARANCE", res.MinObstacleClearanceM.ToString("F3", CultureInfo.InvariantCulture) + " m", KpiStatusKind.Pass);
            }
            else if (mode == 33) // S2 M.Sc. AMCL LiDAR Raycast & Pose-Graph SLAM
            {
                AmclLidarAndPoseGraphResult res = RoboticsPhaseS2Engine.RunAmclLidarAndPoseGraphSlam(72);
                RobAdvTopTitle.Text = "AMCL 360° LIDAR RAYCAST RANGE (m)";
                RobAdvTopChart.SetAxisStyle("Angle (deg)", "Range (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.LidarAngleDeg, res.LidarRangeM);
                RobAdvBotTitle.Text = "POSE-GRAPH SLAM ATE DRIFT: ■ Odometry  ■ Loop Closure";
                RobAdvBotChart.SetAxisStyle("Keyframe", "ATE (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                var kf = new double[res.PoseErrBeforeM.Length];
                for (int i = 0; i < kf.Length; i++) kf[i] = i;
                RobAdvBotChart.SetParametricData(1, kf, res.PoseErrBeforeM);
                RobAdvBotChart.SetParametricData(2, kf, res.PoseErrAfterLoopClosureM);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "AMCL ESS", res.AmclEssParticles.ToString("F0", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
            }
            else if (mode == 34) // S2 Ph.D./ISO Quad SE(3) + ISO 13849-1 + Wave Teleoperation
            {
                QuadSe3SafetyAndAnalogTeleopResult res = RoboticsPhaseS2Engine.RunQuadSe3IsoSafetyAndTeleop(45.0 * noise);
                RobAdvTopTitle.Text = "QUADROTOR SE(3) ATTITUDE TRACKING ERROR (deg)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Error (deg)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.QuadAttitudeErrDeg);
                RobAdvBotTitle.Text = "BILATERAL WAVE TELEOPERATION: ■ Master F (N)  ■ Slave F (N)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, res.TimeSec, res.TeleopForceMasterN);
                RobAdvBotChart.SetParametricData(2, res.TimeSec, res.TeleopForceSlaveN);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "ISO 13849", res.PerformanceLevel, KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(1, "MTTFd", res.Iso13849MttfdYears.ToString("F1", CultureInfo.InvariantCulture) + " y", KpiStatusKind.Pass);
                }
            }
            else if (mode == 35) // T2 Live Animated Line Arena + 8-IR + M/T Velocity
            {
                LiveMobileArenaStepResult res = RoboticsPhaseT2StandardEngine.SimulateLiveMobileArena(2.6, 0.7 * noise, 0.65);
                _animPathX = res.PathX; _animPathY = res.PathY;
                _animTrackX = res.TrackX; _animTrackY = res.TrackY;
                _robArenaStep = res.PathX.Length - 1;
                _robSpatialRenderer = DrawAnimatedArenaFrame;
                RobAdvTopTitle.Text = "LIVE 2D LINE ARENA: ■ Track  ■ Rover Trajectory";
                RobAdvTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TrackX, res.TrackY);
                RobAdvTopChart.SetParametricData(1, res.PathX, res.PathY);
                RobAdvBotTitle.Text = "8-IR SENSOR ARRAY ACTIVATION (1..8) & M/T SPEED";
                RobAdvBotChart.SetAxisStyle("IR Sensor / Time", "Normalized / m/s", AxisTickStyle.Plain, AxisTickStyle.Plain);
                var irIdx = new double[8];
                for (int i = 0; i < 8; i++) irIdx[i] = i + 1;
                RobAdvBotChart.SetParametricData(2, irIdx, res.Ir8Readings);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "TRACK RMSE", res.CrossTrackRmseMm.ToString("F2", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
            }
            else if (mode == 36) // T2 IEEE RAS SLAM Costmap Inflation + LiDAR Navigation
            {
                SlamCostmapNavResult res = RoboticsPhaseT2StandardEngine.RunSlamCostmapAndLidarNav(0.55 * noise);
                _animPathX = res.RobotTrajX; _animPathY = res.RobotTrajY;
                _animTrackX = res.LidarX; _animTrackY = res.LidarY;
                _robArenaStep = res.RobotTrajX.Length - 1;
                _robSpatialRenderer = DrawAnimatedArenaFrame;
                RobAdvTopTitle.Text = "IEEE RAS LIDAR BOUNDARY & COLLISION-FREE ROBOT PATH (m)";
                RobAdvTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.LidarX, res.LidarY);
                RobAdvTopChart.SetParametricData(1, res.RobotTrajX, res.RobotTrajY);
                var stepIdx = new double[res.RobotTrajX.Length];
                for (int i = 0; i < stepIdx.Length; i++) stepIdx[i] = i;
                RobAdvBotTitle.Text = "TRAJECTORY Y-PROGRESS ALONG INFLATED COSTMAP";
                RobAdvBotChart.SetAxisStyle("Waypoint", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, stepIdx, res.RobotTrajY);
                if (RobAdvMesh3d != null) RobAdvMesh3d.SetSurfaceData(res.CostmapInflation, 0.0, 254.0, "Cost");
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "CLEARANCE", res.MinObstacleMarginM.ToString("F3", CultureInfo.InvariantCulture) + " m", KpiStatusKind.Pass);
            }
            else if (mode == 37) // T2 IEC 61158 4-20mA HART FSK + Analog Tach vs Digital Servo
            {
                IndustrialHartAndAnalogServoResult res = RoboticsPhaseT2StandardEngine.RunHart420MaAndAnalogServo(24.0, 15.0 * noise);
                RobAdvTopTitle.Text = "IEC 61158 INDUSTRIAL 4-20 mA + BELL 202 HART FSK (mA)";
                RobAdvTopChart.SetAxisStyle("Time (ms)", "Loop Current (mA)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeMs, res.Hart420MaWave);
                RobAdvBotTitle.Text = "ANALOG TACHOMETER SERVO vs DIGITAL ZOH SERVO (deg)";
                RobAdvBotChart.SetAxisStyle("Time (ms)", "Angle (deg)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, res.TimeMs, res.AnalogTachoServo);
                RobAdvBotChart.SetParametricData(2, res.TimeMs, res.DigitalSampledServo);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(0, "LOOP BUDGET", res.LoopBudgetOhms.ToString("F0", CultureInfo.InvariantCulture) + " Ω", KpiStatusKind.Pass);
            }
            else if (mode == 38) // T2 ISO 9283 30-Cycle Repeatability & ISO 13849-1 Safety PLd Audit
            {
                Iso9283And13849AuditResult res = RoboticsPhaseT2StandardEngine.RunIso9283And13849Audit(loadKg);
                RobAdvTopTitle.Text = "ISO 9283 30-CYCLE POSE ERROR PROFILE (mm)";
                RobAdvTopChart.SetAxisStyle("Cycle #", "Pose Error (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.CycleIdx, res.PoseErrorsMm);
                RobAdvBotTitle.Text = "ISO 9283 CUMULATIVE DRIFT & REPEATABILITY BAND";
                RobAdvBotChart.SetAxisStyle("Cycle #", "Error (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, res.CycleIdx, res.PoseErrorsMm);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(0, "ISO 9283 RP", res.Iso9283RpMm.ToString("F3", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(1, "ISO 13849", res.AchievedPl, KpiStatusKind.Pass);
                }
            }
            else if (mode == 39) // U2 Parsed URDF XML Chain + 3D FK Sync
            {
                ParsedUrdfChainResult res = RoboticsPhaseU2Engine.ParseUrdfKinematicsXml(_loadedUrdfXml);
                var jPts = new Point3DInfo[res.JointX.Length];
                for (int i = 0; i < res.JointX.Length; i++)
                    jPts[i] = new Point3DInfo(res.JointX[i], res.JointY[i], res.JointZ[i]);
                SyncRob3dViewportFromAngles(new[] { yaw, pitch - 90.0, 45.0, -30.0, roll, 15.0 }, "URDF: " + res.RobotName);
                RobAdvTopTitle.Text = "PARSED URDF XML 3D KINEMATIC CHAIN (X vs Z Meters): " + res.RobotName;
                RobAdvTopChart.SetAxisStyle("X (m)", "Z (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.JointX, res.JointZ);
                RobAdvBotTitle.Text = "URDF TOP-DOWN LINK ORIGINS (X vs Y Meters)";
                RobAdvBotChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.JointX, res.JointY);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawIsometric3DChain(cv, w, h, jPts, "URDF: " + res.RobotName); };
                RobAdvReadoutBox.Text = res.Summary + "\r\nJoints: " + string.Join(", ", res.JointNames);
            }
            else if (mode == 40) // U2 Interactive Draw-Walls SLAM + LiDAR Raycast Sandbox
            {
                double rx = Math.Max(0.4, Math.Min(4.5, 1.0 + x));
                double ry = Math.Max(0.4, Math.Min(3.5, 2.0 + y));
                InteractiveSlamSandboxResult res = RoboticsPhaseU2Engine.StepInteractiveSlamSandbox(rx, ry, _customSlamWalls.ToArray());
                RobAdvTopTitle.Text = "INTERACTIVE SLAM (Click Right Canvas to Draw Walls!): LiDAR Scan + A* Path";
                RobAdvTopChart.SetAxisStyle("World X (m)", "World Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.RayEndX, res.RayEndY);
                RobAdvTopChart.SetParametricData(2, res.AStarPathX, res.AStarPathY);
                RobAdvBotTitle.Text = "AMCL CONVERGED PARTICLE CLOUD (40 Particles)";
                RobAdvBotChart.SetAxisStyle("World X (m)", "World Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, res.ParticleX, res.ParticleY);
                if (RobAdvMesh3d != null) RobAdvMesh3d.SetSurfaceData(res.OccupancyGrid, 0.0, 100.0, "Occ%");
                _robSpatialRenderer = delegate(Canvas cv, double w, double h)
                {
                    DrawLabelBanner(cv, w, h, "Click to Draw SLAM Walls (" + _customSlamWalls.Count + ")");
                    for (int i = 0; i < res.RayEndX.Length; i += 2)
                    {
                        cv.Children.Add(new Line
                        {
                            X1 = rx / 5.0 * w, Y1 = h - ry / 4.0 * h,
                            X2 = res.RayEndX[i] / 5.0 * w, Y2 = h - res.RayEndY[i] / 4.0 * h,
                            Stroke = Brushes.Cyan, StrokeThickness = 0.7, Opacity = 0.45
                        });
                    }
                    for (int k = 0; k < _customSlamWalls.Count; k++)
                    {
                        WallSegment2D ws = _customSlamWalls[k];
                        cv.Children.Add(new Line
                        {
                            X1 = ws.X1 / 5.0 * w, Y1 = h - ws.Y1 / 4.0 * h,
                            X2 = ws.X2 / 5.0 * w, Y2 = h - ws.Y2 / 4.0 * h,
                            Stroke = Brushes.OrangeRed, StrokeThickness = 3.0
                        });
                    }
                    var rob = new Ellipse { Width = 10, Height = 10, Fill = Brushes.LimeGreen, Stroke = Brushes.White, StrokeThickness = 1 };
                    Canvas.SetLeft(rob, rx / 5.0 * w - 5); Canvas.SetTop(rob, h - ry / 4.0 * h - 5);
                    cv.Children.Add(rob);
                };
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 41) // U2 Full Analog Lead-Lag + Class AB + Tach Servo vs Digital ZOH
            {
                FullAnalogTachInaServoResult res = RoboticsPhaseU2Engine.SimulateFullAnalogServoVsDigital(Math.Max(5.0, 20.0 * noise));
                _lastRobX = res.TimeMs; _lastRobY = res.AnalogLeadLagClassAbDeg;
                RobAdvTopTitle.Text = "FULL ANALOG SERVO (Lead-Lag + Class AB + Tach) vs DIGITAL ZOH (deg)";
                RobAdvTopChart.SetAxisStyle("Time (ms)", "Angle (deg)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeMs, res.AnalogLeadLagClassAbDeg);
                RobAdvTopChart.SetParametricData(1, res.TimeMs, res.DigitalZohServoDeg);
                RobAdvBotTitle.Text = "INA128 6-AXIS STRAIN BRIDGE + 2ND-ORDER BESSEL AAF FORCE (N)";
                RobAdvBotChart.SetAxisStyle("Time (ms)", "Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.TimeMs, res.BesselStrainForceN);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 42) // V4 K-12: Pure Analog Braitenberg / LDR Bridge Rover (No MCU)
            {
                AnalogBraitenbergRoverResult res = RoboticsPhaseV2Engine.StepAnalogBraitenbergAndTrack(Math.Max(0.5, loadKg));
                _lastRobX = res.RoverX; _lastRobY = res.RoverY;
                RobAdvTopTitle.Text = "PURE ANALOG BRAITENBERG ROVER (Wheatstone LDR + LM358, No MCU)";
                RobAdvTopChart.SetAxisStyle("Arena X (m)", "Arena Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.RoverX, res.RoverY);
                var sIdx = new double[res.LeftBridgeV.Length];
                for (int i = 0; i < sIdx.Length; i++) sIdx[i] = i;
                RobAdvBotTitle.Text = "DIFFERENTIAL WHEATSTONE BRIDGE VOLTAGES (V_L vs V_R)";
                RobAdvBotChart.SetAxisStyle("Step #", "Bridge (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, sIdx, res.LeftBridgeV);
                RobAdvBotChart.SetParametricData(2, sIdx, res.RightBridgeV);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 43) // V4 B.Sc.: MOSFET H-Bridge Dead-Time / Flyback + Quad X4
            {
                HBridgeAndQuadratureResult res = RoboticsPhaseV2Engine.SimulateHBridgeDeadTimeAndEncoder(Math.Max(15.0, Math.Min(90.0, pitch)), Math.Max(40.0, noise * 150.0));
                _lastRobX = res.TimeUs; _lastRobY = res.MotorCurrentA;
                RobAdvTopTitle.Text = "H-BRIDGE MOSFET DEAD-TIME, FLYBACK & MOTOR CURRENT (A)";
                RobAdvTopChart.SetAxisStyle("Time (us)", "Current (A) / Bemf (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeUs, res.MotorCurrentA);
                RobAdvTopChart.SetParametricData(1, res.TimeUs, res.BackEmfV);
                RobAdvBotTitle.Text = "QUADRATURE X4 OPTICAL ENCODER EDGE ACCUMULATION";
                RobAdvBotChart.SetAxisStyle("Time (us)", "X4 Counts", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.TimeUs, res.EncoderQuadX4);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 44) // V4 B.Sc.: Full Dynamic URDF Parser (<origin>/<axis>/<limit>) + 3D Sync
            {
                double[] qArr = { yaw, pitch - 90.0, 45.0, -30.0, roll, 15.0 };
                FullDynamicUrdfResult res = RoboticsPhaseV2Engine.ParseFullUrdfModel(_loadedUrdfXml, qArr);
                _lastRobX = res.LinkX; _lastRobY = res.LinkZ;
                var jPts = new Point3DInfo[res.LinkX.Length];
                for (int i = 0; i < res.LinkX.Length; i++) jPts[i] = new Point3DInfo(res.LinkX[i], res.LinkY[i], res.LinkZ[i]);
                SyncRob3dViewportFromAngles(qArr, "Dyn URDF: " + res.RobotName);
                RobAdvTopTitle.Text = "DYNAMIC URDF 3D KINEMATIC CHAIN (<origin>/<axis>/<limit>): " + res.RobotName;
                RobAdvTopChart.SetAxisStyle("X (m)", "Z (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.LinkX, res.LinkZ);
                RobAdvBotTitle.Text = "DYNAMIC URDF TOP-DOWN PROJECTION (X vs Y Meters)";
                RobAdvBotChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.LinkX, res.LinkY);
                _robSpatialRenderer = delegate(Canvas cv, double w, double h) { DrawIsometric3DChain(cv, w, h, jPts, res.RobotName); };
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 45) // V4 M.Sc.: Real Grid A* on User Walls + Incremental Log-Odds SLAM
            {
                double rx = Math.Max(0.4, Math.Min(4.5, 0.8 + x));
                double ry = Math.Max(0.4, Math.Min(3.5, 1.0 + y));
                RealAStarAndLogOddsSlamResult res = RoboticsPhaseV2Engine.RunRealAStarAndIncrementalSlam(rx, ry, 4.3, 3.2, _customSlamWalls.ToArray());
                _lastRobX = res.PathX; _lastRobY = res.PathY;
                RobAdvTopTitle.Text = "REAL GRID A* ON USER WALLS (Click Right Canvas to Draw/Block!)";
                RobAdvTopChart.SetAxisStyle("World X (m)", "World Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.RayEndX, res.RayEndY);
                if (res.PathX.Length > 0) RobAdvTopChart.SetParametricData(2, res.PathX, res.PathY);
                RobAdvBotTitle.Text = "REAL-TIME A* WAYPOINTS & LOG-ODDS MAP PROGRESS";
                RobAdvBotChart.SetAxisStyle("Path X (m)", "Path Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                if (res.PathX.Length > 0) RobAdvBotChart.SetParametricData(1, res.PathX, res.PathY);
                if (RobAdvMesh3d != null) RobAdvMesh3d.SetSurfaceData(res.LogOddsGrid, 0.0, 2.5, "LogOdds");
                _robSpatialRenderer = delegate(Canvas cv, double w, double h)
                {
                    DrawLabelBanner(cv, w, h, "Click to Draw Walls -> Real A* (" + (res.PathFound ? "PATH OK" : "BLOCKED!") + ")");
                    for (int k = 0; k < _customSlamWalls.Count; k++)
                    {
                        WallSegment2D ws = _customSlamWalls[k];
                        cv.Children.Add(new Line
                        {
                            X1 = ws.X1 / 5.0 * w, Y1 = h - ws.Y1 / 4.0 * h,
                            X2 = ws.X2 / 5.0 * w, Y2 = h - ws.Y2 / 4.0 * h,
                            Stroke = Brushes.OrangeRed, StrokeThickness = 3.0
                        });
                    }
                    for (int i = 0; i < res.PathX.Length - 1; i++)
                    {
                        cv.Children.Add(new Line
                        {
                            X1 = res.PathX[i] / 5.0 * w, Y1 = h - res.PathY[i] / 4.0 * h,
                            X2 = res.PathX[i + 1] / 5.0 * w, Y2 = h - res.PathY[i + 1] / 4.0 * h,
                            Stroke = Brushes.LimeGreen, StrokeThickness = 2.5
                        });
                    }
                };
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 46) // V4 M.Sc.: Real-Time RK4 Arm Dynamics + External Wrench Push
            {
                Rk4DisturbanceDynamicsResult res = RoboticsPhaseV2Engine.StepRk4ArmWithDisturbance(Math.Max(2.0, loadKg * 5.0));
                _lastRobX = res.TimeSec; _lastRobY = res.PidErrorDeg;
                RobAdvTopTitle.Text = "RK4 ARM + EXTERNAL IMPACT PUSH: ■ PID Err  ■ Computed-Torque Err";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Tracking Error (°)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.PidErrorDeg);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.ComputedTorqueErrorDeg);
                RobAdvBotTitle.Text = "ISO COMPLIANT IMPEDANCE CONTACT FORCE (N)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.TimeSec, res.ImpedanceForceN);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 47) // V4 Ph.D.: LCP Coulomb Friction Grasp + Wave-Variable Teleop
            {
                LcpGraspAndWaveTeleopResult res = RoboticsPhaseV2Engine.SimulateLcpGraspAndWaveTeleop(Math.Max(0.15, Math.Min(1.0, noise * 0.45)), Math.Max(10.0, pitch));
                _lastRobX = res.TimeSec; _lastRobY = res.TangentialFrictionN;
                RobAdvTopTitle.Text = "LCP COULOMB FRICTION CONE: ■ Normal Force (N)  ■ Tangential Friction (N)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.NormalForceN);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.TangentialFrictionN);
                RobAdvBotTitle.Text = "WAVE-VARIABLE PASSIVITY ENERGY STORE (J >= 0)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Stored Energy (J)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.TimeSec, res.WaveEnergyStore);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 48) // V4 Industry: ISO/TS 15066 Dynamic Safety Zones + KUKA KRL & G02/G03
            {
                IsoSafetyZonesAndKrlResult res = RoboticsPhaseV2Engine.ExportIndustrialKrlAndIsoZones(Math.Max(0.25, Math.Abs(x) + 0.45));
                _lastRobX = res.DistanceM; _lastRobY = res.MaxSafeSpeedMs;
                RobAdvTopTitle.Text = "ISO/TS 15066 DYNAMIC SSM SAFE ROBOT SPEED vs OPERATOR DISTANCE";
                RobAdvTopChart.SetAxisStyle("Separation Distance (m)", "Max Safe Speed (m/s)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.DistanceM, res.MaxSafeSpeedMs);
                RobAdvBotTitle.Text = "SPEED ENVELOPE ZONE AUDIT";
                RobAdvBotChart.SetAxisStyle("Distance (m)", "Speed (m/s)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(1, res.DistanceM, res.MaxSafeSpeedMs);
                RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.KukaKrlProgram + "\r\n" + res.CircularG02G03Code;
                if (RobAdvKpiBar != null) RobAdvKpiBar.SetCard(1, "ISO 15066", res.ActiveZone, res.ActiveZone.StartsWith("RED") ? KpiStatusKind.Warning : KpiStatusKind.Pass);
            }
            else if (mode == 49) // W4 M.Sc.: Full 3D 6-DOF RNE Dynamics & Computed Torque
            {
                Full6DofRneResult res = RoboticsPhaseW4Engine.RunFull6DofRneAndComputedTorque(loadKg, pitch != 90.0 ? pitch : 25.0);
                _lastRobX = res.TimeS; _lastRobY = res.ComputedTorqueJ2Nm;
                RobAdvTopTitle.Text = "6-DOF RNE COMPUTED TORQUE TRACKING ERROR: ■ J1 (°)  ■ J2 (°)  ■ J3 (°)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Joint Error (°)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeS, res.Joint1ErrDeg);
                RobAdvTopChart.SetParametricData(1, res.TimeS, res.Joint2ErrDeg);
                RobAdvTopChart.SetParametricData(2, res.TimeS, res.Joint3ErrDeg);
                RobAdvBotTitle.Text = "JOINT 2 TORQUE (Nm): ■ Computed Torque (M*qdd+C+G)  ■ Uncompensated PID";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Torque (Nm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.TimeS, res.ComputedTorqueJ2Nm);
                RobAdvBotChart.SetParametricData(1, res.TimeS, res.PidBaselineTorqueJ2Nm);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "6-DOF RMSE", res.RmseDeg.ToString("F3", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(2, "PEAK τ_J2", res.PeakTorqueNm.ToString("F1", CultureInfo.InvariantCulture) + " Nm", KpiStatusKind.Pass);
                }
            }
            else if (mode == 50) // W4 B.Sc.: 4-Bar Grashof Mechanism + 6-Joint S-Curve / LSPB
            {
                double crankMm = Math.Max(30.0, Math.Min(85.0, Math.Abs(x) * 100.0 > 10.0 ? Math.Abs(x) * 100.0 : 45.0));
                double tgtDeg = Math.Max(20.0, Math.Min(180.0, Math.Abs(pitch)));
                MechanismAndSCurveResult res = RoboticsPhaseW4Engine.SimulateMechanismsAndSCurveLspb(crankMm, tgtDeg);
                _lastRobX = res.TimeS; _lastRobY = res.SCurveVelDegS;
                RobAdvTopTitle.Text = "7-SEGMENT JERK-LIMITED S-CURVE vs LSPB VELOCITY (°/s): ■ S-Curve  ■ LSPB";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Velocity (°/s)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeS, res.SCurveVelDegS);
                RobAdvTopChart.SetParametricData(1, res.TimeS, res.LspbVelDegS);
                RobAdvBotTitle.Text = "4-BAR MECHANISM COUPLER CURVE (X vs Y mm)";
                RobAdvBotChart.SetAxisStyle("Coupler X (mm)", "Coupler Y (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.CouplerX, res.CouplerY);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "GRASHOF", res.GrashofClass.StartsWith("Grashof") ? "CRANK-ROCKER" : "NON-GRASHOF", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(2, "PEAK JERK", res.PeakJerkDegS3.ToString("F1", CultureInfo.InvariantCulture) + " °/s³", KpiStatusKind.Pass);
                }
            }
            else if (mode == 51) // W4 M.Sc./Ph.D.: Dynamic D* Lite Obstacle Replan + Multi-Robot Consensus
            {
                double ox = Math.Max(1.0, Math.Min(4.0, Math.Abs(x) > 0.8 ? Math.Abs(x) * 2.5 : 2.3));
                double oy = Math.Max(1.0, Math.Min(3.5, Math.Abs(y) > 0.5 ? Math.Abs(y) * 2.5 : 1.9));
                DynamicDStarMultiRobotResult res = RoboticsPhaseW4Engine.RunDynamicNavigationAndDStarLite(ox, oy);
                _lastRobX = res.ReplannedPathX; _lastRobY = res.ReplannedPathY;
                RobAdvTopTitle.Text = "DYNAMIC D* LITE & 3-ROBOT CONSENSUS PATHS: ■ Initial  ■ D* Replan  ■ R1..R3";
                RobAdvTopChart.SetAxisStyle("Arena X (m)", "Arena Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.InitialPathX, res.InitialPathY);
                RobAdvTopChart.SetParametricData(1, res.ReplannedPathX, res.ReplannedPathY);
                RobAdvTopChart.SetParametricData(2, res.Robot1X, res.Robot1Y);
                RobAdvTopChart.SetParametricData(3, res.Robot2X, res.Robot2Y);
                RobAdvBotTitle.Text = "MULTI-ROBOT FORMATION CONSENSUS ERROR (m vs Time)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Formation Err (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.TimeS, res.FormationErrorM);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "D* LITE", res.ReplanSucceeded ? "REPLAN OK" : "BLOCKED", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(2, "FORM ERR", res.FinalFormationErrM.ToString("F3", CultureInfo.InvariantCulture) + " m", KpiStatusKind.Pass);
                }
            }
            else if (mode == 52) // W4 M.Sc.: Robot Vision Lab (Zhang Calib + Stereo + PBVS vs IBVS)
            {
                double fPx = Math.Max(400.0, Math.Min(1500.0, Math.Abs(x) * 1000.0 > 350.0 ? Math.Abs(x) * 1000.0 : 800.0));
                double bMm = Math.Max(50.0, Math.Min(250.0, Math.Abs(pitch) > 20.0 ? Math.Abs(pitch) : 120.0));
                RobotVisionLabResult res = RoboticsPhaseW4Engine.RunRobotVisionZhangStereoAndPbvs(fPx, bMm);
                _lastRobX = res.StepIdx; _lastRobY = res.IbvsPixelErrPx;
                RobAdvTopTitle.Text = "ROBOT VISUAL SERVOING CONVERGENCE: ■ IBVS Error (px)  ■ PBVS Pose Error (mm)";
                RobAdvTopChart.SetAxisStyle("Control Step", "Error (px / mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.StepIdx, res.IbvsPixelErrPx);
                RobAdvTopChart.SetParametricData(1, res.StepIdx, res.PbvsPoseErrMm);
                RobAdvBotTitle.Text = "CAMERA IMAGE PLANE FEATURE TRAJECTORY (u vs v px)";
                RobAdvBotChart.SetAxisStyle("u (px)", "v (px)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.FeatureTrajU, res.FeatureTrajV);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "ZHANG RMSE", res.ReprojectionRmsePx.ToString("F2", CultureInfo.InvariantCulture) + " px", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(2, "STEREO ΔZ", res.StereoDepthErrMm.ToString("F2", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
                }
            }
            else if (mode == 53) // W4 Industry: 4-Point TCP + ISO 13849-1 Cat.3 PLd + Multi-Waypoint Workcell Audit
            {
                double spd = Math.Max(0.15, Math.Min(1.8, Math.Abs(x) > 0.1 ? Math.Abs(x) : 0.45));
                bool fault = roll > 0.5;
                IndustrialTcpWorkcellResult res = RoboticsPhaseW4Engine.RunIndustrialTcpCalibAndWorkcellAudit(spd, fault);
                _lastRobX = res.WaypointIdx; _lastRobY = res.ContactForceN;
                RobAdvTopTitle.Text = "MULTI-WAYPOINT ISO/TS 15066 PFL AUDIT: ■ Contact Force (N)  ■ 140 N Limit";
                RobAdvTopChart.SetAxisStyle("Waypoint #", "Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.WaypointIdx, res.ContactForceN);
                RobAdvTopChart.SetParametricData(1, res.WaypointIdx, res.IsoLimitN);
                RobAdvBotTitle.Text = "CONTACT FORCE SAFETY MARGIN PER WAYPOINT";
                RobAdvBotChart.SetAxisStyle("Waypoint #", "Force (N)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.WaypointIdx, res.ContactForceN);
                RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.GCodeAndKrlProgram;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "TCP RMSE", res.TcpResidualMm.ToString("F3", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
                    ComplianceBadgeResult isoBadge = PhaseW1OfflineAndBatchEngine.EvaluateComplianceBadge("ISO 13849 PLd", res.PldMttfdYears, 30.0, 15.0, true, "yr");
                    RobAdvKpiBar.SetCard(2, "SAFETY PLd", isoBadge.BadgeText, res.WorkcellIsoPass ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                }
            }
            else if (mode == 54) // X4 IEEE RAS: All 8-Branch 6R IK + Singularity & Condition Number
            {
                EightBranchIkResult res = RoboticsPhaseX4Engine.SolveAll8IkBranchesAndSingularity(x, y, z, pitch);
                var br = new double[8];
                var q1s = new double[8];
                var q2s = new double[8];
                var q3s = new double[8];
                for (int b = 0; b < 8; b++)
                {
                    br[b] = b + 1;
                    q1s[b] = res.BranchJointsDeg[b, 0];
                    q2s[b] = res.BranchJointsDeg[b, 1];
                    q3s[b] = res.BranchJointsDeg[b, 2];
                }
                _lastRobX = br; _lastRobY = q2s;
                RobAdvTopTitle.Text = "8 ANALYTICAL 6R IK BRANCHES: ■ θ1 (°)  ■ θ2 (°)  ■ θ3 (°)";
                RobAdvTopChart.SetAxisStyle("IK Branch #1..8", "Joint Angle (°)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, br, q1s);
                RobAdvTopChart.SetParametricData(1, br, q2s);
                RobAdvTopChart.SetParametricData(2, br, q3s);
                RobAdvBotTitle.Text = "JACOBIAN CONDITION NUMBER κ(J) & SINGULARITY STATUS";
                RobAdvBotChart.SetParametricData(0, new[] { 1.0, 2.0 }, new[] { res.JacobianDet, Math.Min(100.0, res.ConditionNumber) });
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "COND κ(J)", res.ConditionNumber.ToString("F1", CultureInfo.InvariantCulture), res.ConditionNumber < 50.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                    RobAdvKpiBar.SetCard(2, "SINGULARITY", res.SingularityStatus.StartsWith("WELL") ? "CLEAR" : "NEAR SING", res.SingularityStatus.StartsWith("WELL") ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                }
            }
            else if (mode == 55) // X4 AGMA: Slider-Crank, 3-4-5 Cam-Follower & Harmonic Drive Hysteresis
            {
                MechanismsAndHarmonicResult res = RoboticsPhaseX4Engine.RunMechanismsAndHarmonicDrive(120.0, Math.Max(0.5, noise));
                _lastRobX = res.CrankDeg; _lastRobY = res.CamFollowerLiftMm;
                RobAdvTopTitle.Text = "MECHANISMS: ■ Slider-Crank Pos (mm)  ■ 3-4-5 Polynomial Cam Lift (mm)";
                RobAdvTopChart.SetAxisStyle("Crank Angle (°)", "Position / Lift (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.CrankDeg, res.SliderPosMm);
                RobAdvTopChart.SetParametricData(1, res.CrankDeg, res.CamFollowerLiftMm);
                RobAdvBotTitle.Text = "HARMONIC DRIVE HYSTERESIS LOOP (Torque Nm vs Twist °)";
                RobAdvBotChart.SetAxisStyle("Torsional Twist (°)", "Torque (Nm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.HarmonicTwistDeg, res.HarmonicTorqueNm);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 56) // X4 M.Sc.: Interactive TCP Compliance Drag, C-Space RRT* & Cart-Pole Impulse
            {
                ComplianceAndCSpaceResult res = RoboticsPhaseX4Engine.RunComplianceDragAndCSpacePlanner(stiff, Math.Max(1.0, loadKg));
                _lastRobX = res.TimeSec; _lastRobY = res.TcpDisplacementMm;
                RobAdvTopTitle.Text = "TCP IMPEDANCE & CART-POLE IMPULSE: ■ TCP Disp (mm)  ■ Pole Angle (°)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Disp (mm) / Angle (°)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.TcpDisplacementMm);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.CartPoleAngleDeg);
                RobAdvBotTitle.Text = "2-DOF CONFIGURATION SPACE (C-SPACE) COLLISION-FREE RRT* PATH";
                RobAdvBotChart.SetAxisStyle("q1 (°)", "q2 (°)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.CSpacePathQ1, res.CSpacePathQ2);
                RobAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 57) // X4 TVET/Swarm: ORCA Multi-Robot + HC-SR04 Ultrasonic Cone / Stepper / 4X Enc
            {
                SwarmAndBeginnerSensorsResult res = RoboticsPhaseX4Engine.RunSwarmOrCaAndBeginnerSensors(120.0, Math.Max(120.0, Math.Abs(pitch) * 6.0));
                _lastRobX = res.Robot1X; _lastRobY = res.Robot1Y;
                RobAdvTopTitle.Text = "MULTI-ROBOT ORCA RECIPROCAL COLLISION AVOIDANCE: ■ Bot 1  ■ Bot 2";
                RobAdvTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.Robot1X, res.Robot1Y);
                RobAdvTopChart.SetParametricData(1, res.Robot2X, res.Robot2Y);
                RobAdvBotTitle.Text = "HC-SR04 ULTRASONIC BEAM CONE (±15° Specular Cutoff)";
                RobAdvBotChart.SetAxisStyle("Wall Incidence (°)", "Measured Distance (cm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, res.AngleDeg, res.UltrasonicMeasuredCm);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "ORCA MIN SEP", res.MinInterRobotDistM.ToString("F2", CultureInfo.InvariantCulture) + " m", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(2, "4X ENC CPR", res.Quadrature4XCounts.ToString(CultureInfo.InvariantCulture), KpiStatusKind.Pass);
                }
            }
            else if (mode == 58) // X4 ISO 9283: 3D Software Workcell + 30-Cycle Repeatability + Multi-Vendor Code
            {
                double spdPct = Math.Max(20.0, Math.Min(100.0, Math.Abs(pitch) > 10.0 ? Math.Abs(pitch) : 75.0));
                WorkcellAndIso9283Result res = RoboticsPhaseX4Engine.RunIndustrialWorkcellAndIso9283Audit(spdPct, 800.0);
                _lastRobX = new double[res.IsoCycleErrMm.Length];
                for (int i = 0; i < _lastRobX.Length; i++) _lastRobX[i] = i + 1;
                _lastRobY = res.IsoCycleErrMm;
                RobAdvTopTitle.Text = "3D SOFTWARE Z-BUFFER WORKCELL (CONVEYOR + PICK BOX + 6-DOF ARM — DRAG TO ORBIT)";
                RobAdvTopChart.Visibility = Visibility.Collapsed;
                if (RobAdv3dScene != null)
                {
                    RobAdv3dScene.Visibility = Visibility.Visible;
                    RobAdv3dScene.SetRoboticsWorkcell(new[] { yaw, -35.0, 72.0, -25.0, pitch, roll },
                        string.Format(CultureInfo.InvariantCulture,
                            "ISO 9283 RP_l={0:F4}mm | Cycle={1:F2}s | SSM={2:F0}mm (Orbit 360°)",
                            res.Iso9283RepeatabilityMm, res.CycleTimeSec, res.Iso15066MinSepMm));
                }
                RobAdvBotTitle.Text = "ISO 9283 30-CYCLE POSITIONING ERROR (mm per Cycle)";
                RobAdvBotChart.SetAxisStyle("Cycle # (1..30)", "Error (mm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(0, _lastRobX, res.IsoCycleErrMm);
                RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.MultiVendorProgram;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "ISO 9283 RP", res.Iso9283RepeatabilityMm.ToString("F4", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(2, "CYCLE TIME", res.CycleTimeSec.ToString("F2", CultureInfo.InvariantCulture) + " s", KpiStatusKind.Pass);
                }
            }
            else // mode == 59: X4 Analog Twin (All-Analog Op-Amp/Tach Servo vs Digital ZOH/PWM + Resolver/LVDT)
            {
                RoboticsAnalogTwinX4Result res = RoboticsPhaseX4Engine.RunRoboticsAnalogTwinX4(18.0, 50.0);
                _lastRobX = res.TimeSec; _lastRobY = res.AnalogServoPos;
                RobAdvTopTitle.Text = "SERVO STEP COMPARISON: ■ All-Analog Op-Amp/Tach (±12V)  ■ Digital ZOH (50Hz/10-bit)";
                RobAdvTopChart.SetAxisStyle("Time (s)", "Normalized Position", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.AnalogServoPos);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.DigitalServoPos);
                RobAdvBotTitle.Text = "RESOLVER TYPE-II RDC TRACKING ERROR (arcminutes)";
                RobAdvBotChart.SetAxisStyle("Time (s)", "Error (arcmin)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvBotChart.SetParametricData(2, res.TimeSec, res.ResolverErrArcMin);
                RobAdvReadoutBox.Text = res.Summary;
                if (RobAdvKpiBar != null)
                {
                    RobAdvKpiBar.SetCard(1, "LVDT SENS", res.LvdtDemodMvPerMm.ToString("F0", CultureInfo.InvariantCulture) + " mV/mm", KpiStatusKind.Pass);
                    RobAdvKpiBar.SetCard(2, "ANALOG TWIN", "[PASS] RDC+TACH", KpiStatusKind.Pass);
                }
            }

            PhaseV1OfflineAndSpiceEngine.SaveUnifiedAutosave(new LabWorkspaceSnapshot
            {
                ProjectName = "OcsFFT_Unified_Session",
                Domain = "DSP+RF+Robotics",
                RoboticsPayloadKg = loadKg,
                ActiveStandardRef = "IEEE RAS / ISO 9283 / ISO/TS 15066"
            });

            // Update 3D Shaded Surface (Workspace Potential / Collision Energy Field) unless SLAM Costmap already set it
            if (RobAdvMesh3d != null && mode != 36 && mode != 40 && mode != 45)
            {
                const int mN = 20;
                var surf = new double[mN, mN];
                double mn = double.MaxValue, mx = double.MinValue;
                for (int r = 0; r < mN; r++)
                {
                    double rx = -0.8 + 1.6 * r / (mN - 1);
                    for (int c = 0; c < mN; c++)
                    {
                        double ry = -0.8 + 1.6 * c / (mN - 1);
                        double dTgt = Math.Sqrt((rx - x) * (rx - x) + (ry - y) * (ry - y));
                        double dObs = Math.Sqrt((rx + 0.25) * (rx + 0.25) + (ry - 0.15) * (ry - 0.15)) + 0.18;
                        double v = loadKg * dTgt + (0.45 / dObs);
                        surf[r, c] = v;
                        if (v < mn) mn = v;
                        if (v > mx) mx = v;
                    }
                }
                RobAdvMesh3d.SetSurfaceData(surf, mn, mx, "J");
            }

            RobAdvTopChart.ZoomExtents();
            RobAdvBotChart.ZoomExtents();
            RedrawRobAdvSpatialCanvas();
        }

        private static void DrawIsometric3DChain(Canvas cv, double w, double h, Point3DInfo[] pts, string title)
        {
            DrawLabelBanner(cv, w, h, title);
            if (pts == null || pts.Length < 2) return;
            double cx = w * 0.5, cy = h * 0.72, scale = Math.Min(w, h) * 0.42;
            Func<Point3DInfo, Point> proj = delegate(Point3DInfo p)
            {
                double isoX = (p.X - p.Y) * 0.866;
                double isoY = (p.X + p.Y) * 0.40 - p.Z;
                return new Point(cx + isoX * scale, cy + isoY * scale);
            };
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Point p1 = proj(pts[i]), p2 = proj(pts[i + 1]);
                cv.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = Brushes.SteelBlue, StrokeThickness = 6.0, Opacity = 0.45, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                cv.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = Brushes.DeepSkyBlue, StrokeThickness = 2.6 });
                var joint = new Ellipse { Width = 7, Height = 7, Fill = i == pts.Length - 2 ? Brushes.LimeGreen : Brushes.Gold };
                Canvas.SetLeft(joint, p2.X - 3.5); Canvas.SetTop(joint, p2.Y - 3.5);
                cv.Children.Add(joint);
                // Local RGB Triad (X=Red, Y=LimeGreen, Z=DodgerBlue) per joint frame
                cv.Children.Add(new Line { X1 = p2.X, Y1 = p2.Y, X2 = p2.X + 10.0, Y2 = p2.Y + 4.0, Stroke = Brushes.OrangeRed, StrokeThickness = 1.4 });
                cv.Children.Add(new Line { X1 = p2.X, Y1 = p2.Y, X2 = p2.X - 9.0, Y2 = p2.Y + 4.0, Stroke = Brushes.LimeGreen, StrokeThickness = 1.4 });
                cv.Children.Add(new Line { X1 = p2.X, Y1 = p2.Y, X2 = p2.X, Y2 = p2.Y - 11.0, Stroke = Brushes.DodgerBlue, StrokeThickness = 1.4 });
            }
        }

        private static void DrawSlamAndObstacles(Canvas cv, double w, double h, EkfSlamResult slam, SpatialObstacle[] obs)
        {
            DrawLabelBanner(cv, w, h, "EKF-SLAM 3σ Ellipses & Obstacles");
            double scale = Math.Min(w, h) / 3.2, ox = 14, oy = h - 14;
            for (int i = 0; i < obs.Length; i++)
            {
                double rPx = obs[i].Radius * scale;
                var o = new Ellipse { Width = 2 * rPx, Height = 2 * rPx, Fill = new SolidColorBrush(Color.FromArgb(90, 255, 90, 90)), Stroke = Brushes.Salmon, StrokeThickness = 1 };
                Canvas.SetLeft(o, ox + obs[i].X * scale - rPx); Canvas.SetTop(o, oy - obs[i].Y * scale - rPx);
                cv.Children.Add(o);
            }
            for (int k = 0; k < slam.EkfX.Length; k += 12)
            {
                double rx = Math.Max(3.0, slam.Sigma3MajorM[k] * scale);
                double ry = Math.Max(3.0, slam.Sigma3MinorM[k] * scale);
                var el = new Ellipse { Width = 2 * rx, Height = 2 * ry, Stroke = Brushes.Cyan, StrokeThickness = 1, Opacity = 0.65 };
                Canvas.SetLeft(el, ox + slam.EkfX[k] * scale - rx); Canvas.SetTop(el, oy - slam.EkfY[k] * scale - ry);
                cv.Children.Add(el);
            }
        }

        private static void DrawMclParticles(Canvas cv, double w, double h, MclLocalizationResult mcl)
        {
            DrawLabelBanner(cv, w, h, "AMCL Particle Cloud & Pose");
            double scale = Math.Min(w, h) / 3.2, ox = 14, oy = h - 14;
            for (int i = 0; i < mcl.ParticleX.Length; i++)
            {
                var dot = new Ellipse { Width = 3.5, Height = 3.5, Fill = Brushes.Cyan, Opacity = 0.65 };
                Canvas.SetLeft(dot, ox + mcl.ParticleX[i] * scale - 1.75); Canvas.SetTop(dot, oy - mcl.ParticleY[i] * scale - 1.75);
                cv.Children.Add(dot);
            }
            if (mcl.TrueX.Length > 0)
            {
                int last = mcl.TrueX.Length - 1;
                var rob = new Ellipse { Width = 9, Height = 9, Fill = Brushes.LimeGreen, Stroke = Brushes.White, StrokeThickness = 1 };
                Canvas.SetLeft(rob, ox + mcl.TrueX[last] * scale - 4.5); Canvas.SetTop(rob, oy - mcl.TrueY[last] * scale - 4.5);
                cv.Children.Add(rob);
            }
        }

        private static void DrawDwaArena(Canvas cv, double w, double h, DwaMovingResult dwa)
        {
            DrawLabelBanner(cv, w, h, "DWA Moving Obstacles & Robot");
            double scale = Math.Min(w, h) / 3.1, ox = 14, oy = h - 14;
            for (int k = 0; k < dwa.RobotX.Length; k += 5)
            {
                var rp = new Ellipse { Width = 4, Height = 4, Fill = Brushes.DeepSkyBlue };
                Canvas.SetLeft(rp, ox + dwa.RobotX[k] * scale - 2); Canvas.SetTop(rp, oy - dwa.RobotY[k] * scale - 2);
                cv.Children.Add(rp);
            }
            if (dwa.Obs1X.Length > 0)
            {
                int mid = dwa.Obs1X.Length / 2;
                double rPx = 0.22 * scale;
                var o1 = new Ellipse { Width = 2 * rPx, Height = 2 * rPx, Fill = Brushes.OrangeRed, Opacity = 0.65 };
                Canvas.SetLeft(o1, ox + dwa.Obs1X[mid] * scale - rPx); Canvas.SetTop(o1, oy - dwa.Obs1Y[mid] * scale - rPx);
                cv.Children.Add(o1);
                var o2 = new Ellipse { Width = 2 * rPx, Height = 2 * rPx, Fill = Brushes.Orange, Opacity = 0.65 };
                Canvas.SetLeft(o2, ox + dwa.Obs2X[mid] * scale - rPx); Canvas.SetTop(o2, oy - dwa.Obs2Y[mid] * scale - rPx);
                cv.Children.Add(o2);
            }
        }

        private static void DrawIbvsCameraView(Canvas cv, double w, double h, IbvsServoResult ibvs)
        {
            DrawLabelBanner(cv, w, h, "IBVS Camera Target Square");
            double cx = w * 0.5, cy = h * 0.5, scale = Math.Min(w, h) * 0.7;
            var poly = new Polygon { Stroke = Brushes.LimeGreen, StrokeThickness = 1.8 };
            for (int i = 0; i < ibvs.TargetU.Length; i++)
                poly.Points.Add(new Point(cx + ibvs.TargetU[i] * scale, cy - ibvs.TargetV[i] * scale));
            cv.Children.Add(poly);
            for (int i = 0; i < ibvs.FeatureU0.Length; i += 3)
            {
                var pt = new Ellipse { Width = 3.5, Height = 3.5, Fill = Brushes.OrangeRed };
                Canvas.SetLeft(pt, cx + ibvs.FeatureU0[i] * scale - 1.75); Canvas.SetTop(pt, cy - ibvs.FeatureV0[i] * scale - 1.75);
                cv.Children.Add(pt);
            }
        }

        private static void DrawLabelBanner(Canvas cv, double w, double h, string text)
        {
            Brush fg = (Application.Current != null ? Application.Current.TryFindResource("Brush.Text") as Brush : null) ?? Brushes.SlateGray;
            var lbl = new TextBlock { Text = text, Foreground = fg, FontSize = 10.5, FontFamily = new FontFamily("Consolas") };
            Canvas.SetLeft(lbl, 6); Canvas.SetTop(lbl, 4);
            cv.Children.Add(lbl);
        }

        private static double RobAdvParse(string text, double fallback)
        {
            double v;
            return double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v)
                ? v : fallback;
        }

        private static double RobAdvClamp(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        // -------------------------------------------------------------
        // Phase AD3 Layer-3 Comprehensive Robotics & Mechatronics Handlers
        // -------------------------------------------------------------
        private void OnRunRobTab1Ad3MechDrive(object sender, RoutedEventArgs e)
        {
            MechanismsParallelAndDriveAd3Result res = RoboticsPhaseAD3DeepEngine.RunMechanismsParallel7DofAndLcpGraspAd3(55.0, 6.0, 8.5);
            if (Rob2dTrajChart != null)
            {
                Rob2dTrajChart.ClearAll();
                Rob2dTrajChart.SetParametricData(0, res.ThetaDeg, res.FourBarOutputDeg);
                Rob2dTrajChart.SetParametricData(1, res.ThetaDeg, res.PmsmTorqueNm);
                Rob2dTrajChart.SetParametricData(2, res.ThetaDeg, res.GearBacklashErrDeg);
                Rob2dTrajChart.ZoomExtents();
            }
            if (RobDriveCircuitCanvas != null)
                RobDriveCircuitCanvas.LoadStandardCircuitPreset("HBridgeDrive");
            if (Rob2dReadoutBox != null) Rob2dReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab3Ad3VisionSafety(object sender, RoutedEventArgs e)
        {
            SensorsVisionEskfSafetyAd3Result res = RoboticsPhaseAD3DeepEngine.RunSensorsZhangVisionIbvsEskfSafetyAd3(0.8, 0.85, 250.0);
            if (RobDriveCircuitCanvas != null)
                RobDriveCircuitCanvas.LoadStandardCircuitPreset("SafetyEStopPlD");
            if (RobArenaCanvas != null)
                RobArenaCanvas.UpdateArenaState(null, null, res.IbvsPixelErrorPx[0] * 0.12, 0.75);
            if (RobArHudText != null)
                RobArHudText.Text = string.Format(CultureInfo.InvariantCulture, "Zhang fx={0:F1}px · AX=XB={1:F2}mm · {2}",
                    res.ZhangFocalPx, res.HandEyeResidualMm, res.SafetyPerformanceLevel);
            if (RobSpatialReadoutBox != null) RobSpatialReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab4Ad3NavSwarm(object sender, RoutedEventArgs e)
        {
            NavSlamQuadAndSwarmAd3Result res = RoboticsPhaseAD3DeepEngine.RunHybridAStarMppiGraphSlamQuadSwarmAd3(4.5, 0.75);
            if (RobPidChart != null)
            {
                RobPidChart.ClearAll();
                RobPidChart.SetParametricData(0, res.StepAxis, res.GraphSlamAteM);
                RobPidChart.SetParametricData(1, res.StepAxis, res.AmclAteM);
                RobPidChart.SetParametricData(2, res.StepAxis, res.QuadAltitudeM);
                RobPidChart.ZoomExtents();
            }
            if (RobArenaCanvas != null)
                RobArenaCanvas.UpdateArenaState(res.PathX, res.PathY, 9.2, res.CbfMinInterRobotDistM);
            if (RobMobReadoutBox != null) RobMobReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab5Ad3IsoCodegen(object sender, RoutedEventArgs e)
        {
            AdaptiveImpedanceIso9283AndCodegenAd3Result res = RoboticsPhaseAD3DeepEngine.RunSlotineLiImpedanceIso9283AndCodegenAd3(4.2, 0.35, 380.0);
            if (RobAdv3dScene != null) RobAdv3dScene.Visibility = Visibility.Collapsed;
            if (RobAdvTopChart != null)
            {
                RobAdvTopChart.Visibility = Visibility.Visible;
                RobAdvTopChart.ClearAll();
                RobAdvTopChart.SetParametricData(0, res.TimeSec, res.ComputedTorqueErrDeg);
                RobAdvTopChart.SetParametricData(1, res.TimeSec, res.SlotineLiAdaptiveErrDeg);
                RobAdvTopChart.ZoomExtents();
            }
            if (RobAdvBotChart != null)
            {
                RobAdvBotChart.ClearAll();
                RobAdvBotChart.SetParametricData(0, res.TimeSec, res.ImpedanceForceN);
                RobAdvBotChart.ZoomExtents();
            }
            if (RobAdvReadoutBox != null)
                RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.IndustrialCodePack;
        }

        private void OnRunRobTab1Ae3Topo(object sender, RoutedEventArgs e)
        {
            int topo = (RobTopoCombo != null) ? RobTopoCombo.SelectedIndex : 1;
            MultiRobotTopologyAe3Result res = RoboticsPhaseAE3OpenLabEngine.RunMultiRobotTopology3dAe3(topo, 30.0, 42.0, -18.0);
            if (Rob2dReadoutBox != null)
                Rob2dReadoutBox.Text = res.Summary + "\r\n" + res.DhTableText;
        }

        private void OnRunRobTab3Ae3ZhangIbvs(object sender, RoutedEventArgs e)
        {
            ZhangCalibAndIbvsLiveAe3Result res = RoboticsPhaseAE3OpenLabEngine.RunZhangCalibAndLiveIbvsAe3(0.95, 110.0);
            if (RobArenaCanvas != null)
                RobArenaCanvas.UpdateArenaState(null, null, res.PixelErrPx[res.PixelErrPx.Length - 1], 0.85);
            if (RobArHudText != null)
                RobArHudText.Text = string.Format(CultureInfo.InvariantCulture, "Zhang fx={0:F1}px · k1={1:F3} · Live IBVS={2:F2}px",
                    res.EstimatedFxPx, res.RadialK1, res.PixelErrPx[res.PixelErrPx.Length - 1]);
            if (RobSpatialReadoutBox != null) RobSpatialReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab5Ae3IsoRos2(object sender, RoutedEventArgs e)
        {
            Iso9283Cube30AndRos2PackAe3Result res = RoboticsPhaseAE3OpenLabEngine.RunFull30CycleIso9283AndRos2PackAe3(0.24, 0.12, 3.5);
            if (RobAdv3dScene != null) RobAdv3dScene.Visibility = Visibility.Collapsed;
            if (RobAdvTopChart != null)
            {
                RobAdvTopChart.Visibility = Visibility.Visible;
                RobAdvTopChart.ClearAll();
                RobAdvTopChart.SetParametricData(0, res.CycleAxis, res.PoseErrMm);
                RobAdvTopChart.ZoomExtents();
            }
            if (RobAdvReadoutBox != null)
                RobAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.Ros2PackageManifest + "\r\n" + res.Ros2UrdfAndCpp;
        }

        private static double ParseRobDouble(string s, double defVal)
        {
            double v;
            return (!string.IsNullOrWhiteSpace(s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) ? v : defVal;
        }

        private static double[] ParseRobCsv(string s, double[] fallback)
        {
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            string[] parts = s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var list = new List<double>();
            for (int i = 0; i < parts.Length; i++)
            {
                double v;
                if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) list.Add(v);
            }
            return list.Count > 0 ? list.ToArray() : fallback;
        }

        private void OnRunRobTab1CustomDhAf3(object sender, RoutedEventArgs e)
        {
            double[] aLinks = ParseRobCsv(RobTab1DhABox != null ? RobTab1DhABox.Text : null, new[] { 0.42, 0.38, 0.18 });
            double[] thDeg = ParseRobCsv(RobTab1DhThetaBox != null ? RobTab1DhThetaBox.Text : null, new[] { 35.0, 48.0, -25.0 });
            double payload = ParseRobDouble(RobTab1PayloadBox != null ? RobTab1PayloadBox.Text : null, 5.5);
            CustomDhAndMotorThermalAf3Result res = RoboticsPhaseAF3MasterLabEngine.RunCustomDhPayloadAndAnalogServoAf3(
                aLinks, thDeg, payload, 0.14);
            if (Rob2dTrajChart != null)
            {
                Rob2dTrajChart.ClearAll();
                Rob2dTrajChart.SetParametricData(0, res.TimeSec, res.JointTorqueNm);
                Rob2dTrajChart.SetParametricData(1, res.TimeSec, res.MotorTorqueLimitNm);
                Rob2dTrajChart.ZoomExtents();
            }
            if (Rob2dReadoutBox != null) Rob2dReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab1ArbitraryDhAg3(object sender, RoutedEventArgs e)
        {
            double[] aLinks = ParseRobCsv(RobTab1DhABox != null ? RobTab1DhABox.Text : null, new[] { 0.42, 0.38, 0.18 });
            double[] alphaDeg = ParseRobCsv(RobTab1DhAlphaBox != null ? RobTab1DhAlphaBox.Text : null, new[] { 90.0, 0.0, 0.0 });
            double[] dLinks = ParseRobCsv(RobTab1DhDBox != null ? RobTab1DhDBox.Text : null, new[] { 0.22, 0.0, 0.0 });
            double[] thDeg = ParseRobCsv(RobTab1DhThetaBox != null ? RobTab1DhThetaBox.Text : null, new[] { 35.0, 48.0, -25.0 });
            double payload = ParseRobDouble(RobTab1PayloadBox != null ? RobTab1PayloadBox.Text : null, 5.5);
            ArbitraryDhTableAg3Result res = RoboticsPhaseAG3ParametricEngine.SolveArbitraryDhTableAg3(aLinks, alphaDeg, dLinks, thDeg, payload);
            if (Rob2dReadoutBox != null) Rob2dReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab1RneAh3(object sender, RoutedEventArgs e)
        {
            double[] aLinks = ParseRobCsv(RobTab1DhABox != null ? RobTab1DhABox.Text : null, new[] { 0.42, 0.38, 0.18 });
            double[] alphaDeg = ParseRobCsv(RobTab1DhAlphaBox != null ? RobTab1DhAlphaBox.Text : null, new[] { 90.0, 0.0, 0.0 });
            double[] dLinks = ParseRobCsv(RobTab1DhDBox != null ? RobTab1DhDBox.Text : null, new[] { 0.22, 0.0, 0.0 });
            double[] thDeg = ParseRobCsv(RobTab1DhThetaBox != null ? RobTab1DhThetaBox.Text : null, new[] { 35.0, 48.0, -25.0 });
            double payload = ParseRobDouble(RobTab1PayloadBox != null ? RobTab1PayloadBox.Text : null, 5.5);
            GeneralNLinkRneAh3Result rne = RoboticsPhaseAH3ZeroGapEngine.RunGeneralNLinkRneDynamicsAh3(aLinks, alphaDeg, dLinks, thDeg, payload);
            if (Rob2dTrajChart != null)
            {
                Rob2dTrajChart.ClearAll();
                Rob2dTrajChart.SetParametricData(0, rne.JointIndex, rne.RneTorqueNm);
                Rob2dTrajChart.SetParametricData(1, rne.JointIndex, rne.GravityComponentNm);
                Rob2dTrajChart.ZoomExtents();
            }
            if (Rob2dReadoutBox != null) Rob2dReadoutBox.Text = rne.Summary;
        }

        private void OnRunRobTab2MultiTopo3dAf0(object sender, RoutedEventArgs e)
        {
            int topo = (RobTopoCombo != null) ? RobTopoCombo.SelectedIndex : 1;
            double[] thDeg = ParseRobCsv(RobTab1DhThetaBox != null ? RobTab1DhThetaBox.Text : null, new[] { 25.0, -30.0, 55.0, 0.0, 35.0, 0.0 });
            double[] aLinks = ParseRobCsv(RobTab1DhABox != null ? RobTab1DhABox.Text : null, new[] { 0.42, 0.38 });
            OfflineRos2AndUrdfAf3Result pack = RoboticsPhaseAF3MasterLabEngine.BuildCompleteOfflineRos2AndIndustrialPackAf3(
                "ocsfft_topo_arm", aLinks.Length > 0 ? aLinks[0] : 0.42, aLinks.Length > 1 ? aLinks[1] : 0.38);
            if (RobAdv3dScene != null)
            {
                RobAdv3dScene.Visibility = Visibility.Visible;
                RobAdv3dScene.SetMultiTopologyWorkcell(topo, thDeg, true,
                    "AF0 Multi-Topology 3D + Yoshikawa + ISO 9283 Overlay");
                string urdfMsg = RobAdv3dScene.LoadUrdfTextAndRender(pack.GeneratedUrdfXml);
                if (Rob3dReadoutBox != null) Rob3dReadoutBox.Text = pack.Summary + "\r\n" + urdfMsg;
            }
        }

        private void OnRunRobTab2ImportUrdfAg0(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "URDF Robot XML (*.urdf;*.xml)|*.urdf;*.xml|All (*.*)|*.*" };
            if (dlg.ShowDialog() == true && RobAdv3dScene != null)
            {
                string xml = File.ReadAllText(dlg.FileName);
                RobAdv3dScene.Visibility = Visibility.Visible;
                string msg = RobAdv3dScene.LoadUrdfTextAndRender(xml);
                if (Rob3dReadoutBox != null) Rob3dReadoutBox.Text = "[AG0 File: " + System.IO.Path.GetFileName(dlg.FileName) + "]\r\n" + msg;
            }
        }

        private void OnRunRobTab3WristIsoAf3(object sender, RoutedEventArgs e)
        {
            int bodyIdx = RobTab3BodyCombo != null ? RobTab3BodyCombo.SelectedIndex : 1;
            double speed = ParseRobDouble(RobTab3SpeedBox != null ? RobTab3SpeedBox.Text : null, 0.45);
            double expMs = ParseRobDouble(RobTab3ExpMsBox != null ? RobTab3ExpMsBox.Text : null, 8.0);
            WristIbvsOpticalAndIso15066Af3Result res = RoboticsPhaseAF3MasterLabEngine.RunWristIbvsOpticalAndIso15066Af3(bodyIdx, speed, expMs);
            if (RobArenaCanvas != null)
                RobArenaCanvas.UpdateArenaState(null, null, res.Corner1ErrPx[res.Corner1ErrPx.Length - 1], 0.85);
            if (RobArHudText != null)
                RobArHudText.Text = string.Format(CultureInfo.InvariantCulture, "Wrist IBVS={0:F2}px · Blur={1:F1}px · F={2:F1}N ({3})",
                    res.Corner1ErrPx[res.Corner1ErrPx.Length - 1], res.MotionBlurPx, res.EstimatedContactForceN, res.IsHumanSafe ? "SAFE" : "LIMIT");
            if (RobSpatialReadoutBox != null) RobSpatialReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab4SlamStepAf0(object sender, RoutedEventArgs e)
        {
            if (RobArenaCanvas != null)
            {
                string slamMsg = RobArenaCanvas.StepSlamDiscovery(0.42, 0.48);
                if (RobMobReadoutBox != null) RobMobReadoutBox.Text = slamMsg;
            }
        }

        private void OnRunRobTab4LiveSlamSwarmAg3(object sender, RoutedEventArgs e)
        {
            LiveSlamAndSwarmAg3Result res = RoboticsPhaseAG3ParametricEngine.RunLiveSlamAndSwarmCbfAg3(40, 0.35, 4.5, 0.85);
            if (RobArenaCanvas != null)
            {
                for (int s = 0; s < 6; s++)
                    RobArenaCanvas.StepSlamDiscovery(0.20 + 0.10 * s, 0.35 + 0.05 * s);
            }
            if (RobPidChart != null)
            {
                RobPidChart.ClearAll();
                RobPidChart.SetParametricData(0, res.StepAxis, res.TrajectoryAteM);
                RobPidChart.SetParametricData(1, res.StepAxis, res.SwarmMinSepM);
                RobPidChart.SetParametricData(2, res.StepAxis, res.QuadAltM);
                RobPidChart.ZoomExtents();
            }
            if (RobMobReadoutBox != null) RobMobReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab5Ros2CertAf3(object sender, RoutedEventArgs e)
        {
            double[] aLinks = ParseRobCsv(RobTab1DhABox != null ? RobTab1DhABox.Text : null, new[] { 0.425, 0.392 });
            double payload = ParseRobDouble(RobTab1PayloadBox != null ? RobTab1PayloadBox.Text : null, 3.5);
            OfflineRos2AndUrdfAf3Result res = RoboticsPhaseAF3MasterLabEngine.BuildCompleteOfflineRos2AndIndustrialPackAf3(
                "ocsfft_6dof_arm", aLinks.Length > 0 ? aLinks[0] : 0.425, aLinks.Length > 1 ? aLinks[1] : 0.392);
            Iso9283Cube30AndRos2PackAe3Result iso = RoboticsPhaseAE3OpenLabEngine.RunFull30CycleIso9283AndRos2PackAe3(0.24, 0.12, payload);
            string certHtml = Enf.OcsFFT.Core.Education.LabCertificateAf4Engine.BuildOfflineCertificateHtml(
                "Layer-3 Robotics ISO 9283", "Robotics Engineer", "ISO 9283 / JCGM 100 GUM", iso.MeanAccuracyApMm, 0.50, "mm", iso.MeanAccuracyApMm <= 0.50);
            if (RobAdvReadoutBox != null)
                RobAdvReadoutBox.Text = res.Summary + "\r\n[AF4 Certificate HTML Len=" + certHtml.Length + "]\r\n\r\n" +
                    res.GeneratedUrdfXml + "\r\n" + res.KukaKrlSrc + "\r\n" + res.Iec61131St;
        }

        private void OnRunRobTab5ExportRos2FolderAg3(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "ROS 2 Package Manifest (package.xml)|package.xml", FileName = "package.xml" };
            if (dlg.ShowDialog() == true)
            {
                string dir = System.IO.Path.GetDirectoryName(dlg.FileName);
                double[] aLinks = ParseRobCsv(RobTab1DhABox != null ? RobTab1DhABox.Text : null, new[] { 0.425, 0.392 });
                string msg = RoboticsPhaseAG3ParametricEngine.ExportCompleteRos2WorkspaceToFolderAg3(dir, "ocsfft_robot_ws", aLinks, null);
                if (RobAdvReadoutBox != null) RobAdvReadoutBox.Text = msg;
            }
        }

        private void OnRunRobTab5SaveCertAg0(object sender, RoutedEventArgs e)
        {
            double payload = ParseRobDouble(RobTab1PayloadBox != null ? RobTab1PayloadBox.Text : null, 3.5);
            Iso9283Cube30AndRos2PackAe3Result iso = RoboticsPhaseAE3OpenLabEngine.RunFull30CycleIso9283AndRos2PackAe3(0.24, 0.12, payload);
            string html = Enf.OcsFFT.Core.Education.LabCertificateAf4Engine.BuildOfflineCertificateHtml(
                "Layer-3 Robotics ISO 9283", "Robotics Engineer", "ISO 9283 / JCGM 100 GUM", iso.MeanAccuracyApMm, 0.50, "mm", iso.MeanAccuracyApMm <= 0.50);
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "HTML Certificate (*.html)|*.html", FileName = "Robotics_ISO9283_Cert.html" };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, html, Encoding.UTF8);
                if (RobAdvReadoutBox != null) RobAdvReadoutBox.Text = "[AG0 Robotics Cert Saved] -> " + dlg.FileName;
            }
        }

        private DispatcherTimer _slamAnimTimerAh3;
        private int _slamTickAh3;

        private void OnRunRobTab3ZhangSvdAh3(object sender, RoutedEventArgs e)
        {
            ZhangCalibSvdAh3Result res = RoboticsPhaseAH3ZeroGapEngine.RunRealZhangSvdCalibrationAh3(8, 0.25);
            if (RobArHudText != null)
                RobArHudText.Text = string.Format(CultureInfo.InvariantCulture, "Zhang K: fx={0:F1}, fy={1:F1}, Reproj={2:F3}px",
                    res.FxPx, res.FyPx, res.MeanReprojErrPx);
            if (RobSpatialReadoutBox != null) RobSpatialReadoutBox.Text = res.Summary;
        }

        private void OnRunRobTab4PlaySlamAckermannAh3(object sender, RoutedEventArgs e)
        {
            if (_eStopActive) return;
            AckermannNav2Ah3Result ack = RoboticsPhaseAH3ZeroGapEngine.RunAckermannMpcAndNav2InflationAh3(null, 28.0, 4.2);
            if (RobPidChart != null)
            {
                RobPidChart.ClearAll();
                RobPidChart.SetParametricData(0, ack.AckermannX, ack.AckermannY);
                RobPidChart.SetParametricData(1, ack.StepAxis, ack.SteerAngleDeg);
                RobPidChart.ZoomExtents();
            }
            if (_slamAnimTimerAh3 != null) _slamAnimTimerAh3.Stop();
            _slamTickAh3 = 0;
            _slamAnimTimerAh3 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _slamAnimTimerAh3.Tick += delegate
            {
                if (_eStopActive) { _slamAnimTimerAh3.Stop(); return; }
                _slamTickAh3++;
                if (RobArenaCanvas != null)
                {
                    double rx = 0.18 + 0.07 * (_slamTickAh3 % 10);
                    double ry = 0.25 + 0.05 * (_slamTickAh3 % 10);
                    string msg = RobArenaCanvas.StepSlamDiscovery(rx, ry);
                    if (RobMobReadoutBox != null) RobMobReadoutBox.Text = ack.Summary + "\r\n" + msg;
                }
                if (_slamTickAh3 >= 10) _slamAnimTimerAh3.Stop();
            };
            _slamAnimTimerAh3.Start();
            if (RobMobReadoutBox != null) RobMobReadoutBox.Text = ack.Summary;
        }
    }
}
