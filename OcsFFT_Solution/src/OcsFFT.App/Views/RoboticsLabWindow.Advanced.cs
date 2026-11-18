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
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core.Robotics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class RoboticsLabWindow
    {
        private void InitializeRobAdvCharts()
        {
            if (RobAdvTopChart == null) return;
            SetupPlot(RobAdvTopChart, "X / Time", "Y / Angle / Z", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupPlot(RobAdvBotChart, "Step / Time", "Error / Force / 3σ", AxisTickStyle.Plain, AxisTickStyle.Plain);
        }

        private void OnRobAdvParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RunRobAdvModule();
        }

        private void OnRunRobAdvModule(object sender, RoutedEventArgs e)
        {
            RunRobAdvModule();
        }

        private void RunRobAdvModule()
        {
            if (RobAdvModeCombo == null || RobAdvTopChart == null) return;
            int mode = Math.Max(0, RobAdvModeCombo.SelectedIndex);
            double x = RobAdvClamp(RobAdvParse(RobAdvXBox != null ? RobAdvXBox.Text : "0.42", 0.42), -0.85, 0.85);
            double y = RobAdvClamp(RobAdvParse(RobAdvYBox != null ? RobAdvYBox.Text : "0.18", 0.18), -0.85, 0.85);
            double z = RobAdvClamp(RobAdvParse(RobAdvZBox != null ? RobAdvZBox.Text : "0.34", 0.34), 0.05, 0.90);
            double roll = RobAdvParse(RobAdvRollBox != null ? RobAdvRollBox.Text : "0", 0.0);
            double pitch = RobAdvParse(RobAdvPitchBox != null ? RobAdvPitchBox.Text : "90", 90.0);
            double yaw = RobAdvParse(RobAdvYawBox != null ? RobAdvYawBox.Text : "15", 15.0);
            double loadKg = RobAdvClamp(RobAdvParse(RobAdvLoadBox != null ? RobAdvLoadBox.Text : "3.5", 3.5), 0.1, 10.0);
            double stiff = RobAdvClamp(RobAdvParse(RobAdvStiffBox != null ? RobAdvStiffBox.Text : "1200", 1200.0), 100.0, 5000.0);
            double noise = RobAdvClamp(RobAdvParse(RobAdvNoiseBox != null ? RobAdvNoiseBox.Text : "1.0", 1.0), 0.1, 5.0);

            RobAdvTopChart.ClearAll();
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
                RobAdvTopTitle.Text = "6-DOF POSE IK SIDE-VIEW SKELETON (X vs Z Meters)";
                RobAdvTopChart.SetAxisStyle("X (m)", "Z (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RobAdvTopChart.SetParametricData(0, ox, oz);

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
                RobAdvReadoutBox.Text = urdf.Summary + "\r\n" + delta.Summary + "\r\n" + uav.Summary;
            }
            else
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
                for (int i = 0; i < all.Length; i++)
                {
                    double val = 0.5 * (all[i].AcceptanceMin + all[i].AcceptanceMax);
                    LabGradingResult g = LabCurriculumEngine.GradeExperiment(all[i], val);
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "[{0}] {1} -> {2} ({3:F0}%)",
                        all[i].Id, all[i].Title, g.VerdictText, g.ScorePct));
                }
                RobAdvReadoutBox.Text = sb.ToString();
            }

            RobAdvTopChart.ZoomExtents();
            RobAdvBotChart.ZoomExtents();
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
    }
}
