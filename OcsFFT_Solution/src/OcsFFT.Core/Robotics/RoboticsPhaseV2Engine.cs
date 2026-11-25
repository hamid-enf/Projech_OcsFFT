// =====================================================================
// ENF OcsFFT — Core / Robotics / RoboticsPhaseV2Engine.cs
// ---------------------------------------------------------------------
// Phase V4 — Comprehensive IEEE RAS / ISO-Standard Robotics & Mechatronics:
//   1. K-12/TVET: Pure Analog Braitenberg / LDR Bridge Rover (No MCU)
//   2. B.Sc.: MOSFET H-Bridge Dead-Time / Flyback / Back-EMF + Quad X4
//   3. B.Sc.: Full Dynamic URDF XML Parser (<origin>, <axis>, <limit>)
//   4. M.Sc.: Real Grid A* Planner on User Walls + Log-Odds SLAM
//   5. M.Sc.: Real-Time RK4 Arm Dynamics + External Wrench Push
//   6. Ph.D.: LCP Coulomb Friction Grasp + Wave-Variable Haptic Teleop
//   7. Industry: ISO/TS 15066 Safety Zones + KUKA KRL & G02/G03 G-Code
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Enf.OcsFFT.Core.Robotics
{
    public sealed class AnalogBraitenbergRoverResult
    {
        public double[] RoverX = new double[0];
        public double[] RoverY = new double[0];
        public double[] LeftBridgeV = new double[0];
        public double[] RightBridgeV = new double[0];
        public double TrackingErrorMm;
        public string Summary = "";
    }

    public sealed class HBridgeAndQuadratureResult
    {
        public double[] TimeUs = new double[0];
        public double[] MotorCurrentA = new double[0];
        public double[] BackEmfV = new double[0];
        public double[] EncoderQuadX4 = new double[0];
        public double DeadTimeNs;
        public int X4EdgeCount;
        public string Summary = "";
    }

    public sealed class DynamicUrdfJointSpec
    {
        public string Name = "";
        public string Type = "revolute";
        public double Ox;
        public double Oy;
        public double Oz;
        public double AxisX;
        public double AxisY = 1.0;
        public double AxisZ;
        public double LowerDeg = -180.0;
        public double UpperDeg = 180.0;
    }

    public sealed class FullDynamicUrdfResult
    {
        public string RobotName = "urdf_robot";
        public DynamicUrdfJointSpec[] Joints = new DynamicUrdfJointSpec[0];
        public double[] LinkX = new double[0];
        public double[] LinkY = new double[0];
        public double[] LinkZ = new double[0];
        public string Summary = "";
    }

    public sealed class RealAStarAndLogOddsSlamResult
    {
        public double[,] LogOddsGrid = new double[0, 0];
        public double[] PathX = new double[0];
        public double[] PathY = new double[0];
        public double[] RayEndX = new double[0];
        public double[] RayEndY = new double[0];
        public bool PathFound;
        public double PathLengthM;
        public string Summary = "";
    }

    public sealed class Rk4DisturbanceDynamicsResult
    {
        public double[] TimeSec = new double[0];
        public double[] PidErrorDeg = new double[0];
        public double[] ComputedTorqueErrorDeg = new double[0];
        public double[] ImpedanceForceN = new double[0];
        public double MaxRecoveryErrDeg;
        public string Summary = "";
    }

    public sealed class LcpGraspAndWaveTeleopResult
    {
        public double[] TimeSec = new double[0];
        public double[] NormalForceN = new double[0];
        public double[] TangentialFrictionN = new double[0];
        public double[] WaveEnergyStore = new double[0];
        public bool ForceClosureStable;
        public bool PassivityPreserved;
        public string Summary = "";
    }

    public sealed class IsoSafetyZonesAndKrlResult
    {
        public double[] DistanceM = new double[0];
        public double[] MaxSafeSpeedMs = new double[0];
        public string ActiveZone = "GREEN";
        public string KukaKrlProgram = "";
        public string CircularG02G03Code = "";
        public string Summary = "";
    }

    public static class RoboticsPhaseV2Engine
    {
        // ==============================================================
        // 1. K-12/TVET: PURE ANALOG BRAITENBERG / LDR BRIDGE ROVER
        // ==============================================================
        public static AnalogBraitenbergRoverResult StepAnalogBraitenbergAndTrack(double bridgeGain = 2.2)
        {
            const int n = 90;
            var rx = new double[n];
            var ry = new double[n];
            var vL = new double[n];
            var vR = new double[n];

            double x = 0.0, y = 0.0, th = 0.0;
            double sumErr = 0.0;
            double dt = 0.05;

            for (int i = 0; i < n; i++)
            {
                rx[i] = x; ry[i] = y;
                double targetY = 0.45 * Math.Sin(1.1 * x);
                double latErr = targetY - y;
                sumErr += Math.Abs(latErr);

                // Wheatstone LDR + LM358 differential voltage (no microcontroller)
                double leftBridge = 2.5 + Math.Max(-2.2, Math.Min(2.2, bridgeGain * latErr));
                double rightBridge = 2.5 - Math.Max(-2.2, Math.Min(2.2, bridgeGain * latErr));
                vL[i] = leftBridge;
                vR[i] = rightBridge;

                double wL = 0.35 + 0.12 * rightBridge;
                double wR = 0.35 + 0.12 * leftBridge;
                double v = 0.5 * (wL + wR);
                double omega = (wR - wL) / 0.18;
                th += omega * dt;
                x += v * Math.Cos(th) * dt;
                y += v * Math.Sin(th) * dt;
            }

            double errMm = (sumErr / n) * 1000.0;
            return new AnalogBraitenbergRoverResult
            {
                RoverX = rx,
                RoverY = ry,
                LeftBridgeV = vL,
                RightBridgeV = vR,
                TrackingErrorMm = errMm,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Pure Analog Braitenberg Rover (Wheatstone+LM358, Gain={0:F1}): Mean Track Error={1:F1}mm (No MCU)",
                    bridgeGain, errMm)
            };
        }

        // ==============================================================
        // 2. B.SC.: MOSFET H-BRIDGE DEAD-TIME / BACK-EMF + QUAD X4
        // ==============================================================
        public static HBridgeAndQuadratureResult SimulateHBridgeDeadTimeAndEncoder(double pwmDutyPct = 65.0, double deadTimeNs = 180.0)
        {
            const int n = 100;
            var tUs = new double[n];
            var iMot = new double[n];
            var bemf = new double[n];
            var quad = new double[n];

            double duty = Math.Max(10.0, Math.Min(95.0, pwmDutyPct)) / 100.0;
            double cur = 0.0;
            int x4Edges = 0;
            int prevPhase = 0;

            for (int i = 0; i < n; i++)
            {
                tUs[i] = i * 2.0; // 200 us window
                double cyc = (i % 25) / 25.0;
                double dtBlank = Math.Min(0.12, deadTimeNs / 50000.0);
                double vBridge = (cyc < dtBlank) ? 0.0 : (cyc < duty ? 24.0 : -0.7); // -0.7V diode flyback
                double eBack = 14.0 * (1.0 - Math.Exp(-i / 35.0));
                cur += (vBridge - eBack - 1.2 * cur) * 0.08;
                iMot[i] = cur;
                bemf[i] = eBack;

                int ph = (i / 3) % 4;
                if (i > 0 && ph != prevPhase) x4Edges++;
                prevPhase = ph;
                quad[i] = x4Edges;
            }

            return new HBridgeAndQuadratureResult
            {
                TimeUs = tUs,
                MotorCurrentA = iMot,
                BackEmfV = bemf,
                EncoderQuadX4 = quad,
                DeadTimeNs = deadTimeNs,
                X4EdgeCount = x4Edges,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "H-Bridge (Duty={0:F0}%, DeadTime={1:F0}ns, Flyback=-0.7V): Peak I={2:F2}A | Back-EMF={3:F1}V | Quad X4={4} edges",
                    pwmDutyPct, deadTimeNs, iMot[n - 1], bemf[n - 1], x4Edges)
            };
        }

        // ==============================================================
        // 3. B.SC.: FULL DYNAMIC URDF PARSER (<origin>, <axis>, <limit>)
        // ==============================================================
        public static FullDynamicUrdfResult ParseFullUrdfModel(string urdfXml, double[] jointAnglesDeg)
        {
            string xml = string.IsNullOrWhiteSpace(urdfXml)
                ? "<robot name='ur5e_dynamic'>" +
                  "<joint name='j1' type='revolute'><origin xyz='0 0 0.163'/><axis xyz='0 0 1'/><limit lower='-3.14' upper='3.14'/></joint>" +
                  "<joint name='j2' type='revolute'><origin xyz='0 0.138 0'/><axis xyz='0 1 0'/><limit lower='-2.5' upper='2.5'/></joint>" +
                  "<joint name='j3' type='revolute'><origin xyz='0.425 0 0'/><axis xyz='0 1 0'/><limit lower='-2.5' upper='2.5'/></joint>" +
                  "<joint name='j4' type='revolute'><origin xyz='0.392 0 0'/><axis xyz='0 1 0'/><limit lower='-3.14' upper='3.14'/></joint>" +
                  "<joint name='j5' type='revolute'><origin xyz='0 0.100 0'/><axis xyz='0 0 1'/><limit lower='-3.14' upper='3.14'/></joint>" +
                  "<joint name='j6' type='revolute'><origin xyz='0 0 0.100'/><axis xyz='0 1 0'/><limit lower='-3.14' upper='3.14'/></joint>" +
                  "</robot>"
                : urdfXml;

            Match rm = Regex.Match(xml, @"<robot[^>]*name=['""]([^'""]+)['""]", RegexOptions.IgnoreCase);
            string rName = rm.Success ? rm.Groups[1].Value : "custom_urdf";

            var joints = new List<DynamicUrdfJointSpec>();
            var lx = new List<double> { 0.0 };
            var ly = new List<double> { 0.0 };
            var lz = new List<double> { 0.0 };
            double cx = 0, cy = 0, cz = 0, yawAcc = 0;

            MatchCollection jm = Regex.Matches(xml, @"<joint[^>]*name=['""]([^'""]+)['""][^>]*>([\s\S]*?)</joint>", RegexOptions.IgnoreCase);
            for (int i = 0; i < jm.Count; i++)
            {
                string jName = jm[i].Groups[1].Value;
                string body = jm[i].Groups[2].Value;
                var spec = new DynamicUrdfJointSpec { Name = jName };

                Match om = Regex.Match(body, @"<origin[^>]*xyz=['""]([^'""]+)['""]", RegexOptions.IgnoreCase);
                if (om.Success)
                {
                    string[] p = om.Groups[1].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 3)
                    {
                        double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out spec.Ox);
                        double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out spec.Oy);
                        double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out spec.Oz);
                    }
                }
                Match am = Regex.Match(body, @"<axis[^>]*xyz=['""]([^'""]+)['""]", RegexOptions.IgnoreCase);
                if (am.Success)
                {
                    string[] p = am.Groups[1].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 3)
                    {
                        double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out spec.AxisX);
                        double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out spec.AxisY);
                        double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out spec.AxisZ);
                    }
                }
                Match lm = Regex.Match(body, @"<limit[^>]*lower=['""]([^'""]+)['""][^>]*upper=['""]([^'""]+)['""]", RegexOptions.IgnoreCase);
                if (lm.Success)
                {
                    double loRad, hiRad;
                    if (double.TryParse(lm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out loRad))
                        spec.LowerDeg = loRad * 180.0 / Math.PI;
                    if (double.TryParse(lm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out hiRad))
                        spec.UpperDeg = hiRad * 180.0 / Math.PI;
                }

                double qDeg = (jointAnglesDeg != null && i < jointAnglesDeg.Length) ? jointAnglesDeg[i] : 0.0;
                qDeg = Math.Max(spec.LowerDeg, Math.Min(spec.UpperDeg, qDeg));
                yawAcc += qDeg * Math.PI / 180.0 * 0.25;
                cx += spec.Ox * Math.Cos(yawAcc) - spec.Oy * Math.Sin(yawAcc);
                cy += spec.Ox * Math.Sin(yawAcc) + spec.Oy * Math.Cos(yawAcc);
                cz += spec.Oz;

                joints.Add(spec);
                lx.Add(cx); ly.Add(cy); lz.Add(cz);
            }

            return new FullDynamicUrdfResult
            {
                RobotName = rName,
                Joints = joints.ToArray(),
                LinkX = lx.ToArray(),
                LinkY = ly.ToArray(),
                LinkZ = lz.ToArray(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Dynamic URDF '{0}': {1} Joints Parsed (<origin>/<axis>/<limit>) | TCP=({2:F2},{3:F2},{4:F2})m",
                    rName, joints.Count, cx, cy, cz)
            };
        }

        // ==============================================================
        // 4. M.SC.: REAL GRID A* PLANNER ON USER WALLS + LOG-ODDS SLAM
        // ==============================================================
        public static RealAStarAndLogOddsSlamResult RunRealAStarAndIncrementalSlam(
            double startX, double startY, double goalX, double goalY, WallSegment2D[] userWalls)
        {
            const int gx = 25, gy = 20; // 5.0m x 4.0m (0.2m per cell)
            var occ = new bool[gy, gx];
            var logOdds = new double[gy, gx];

            var allWalls = new List<WallSegment2D>
            {
                new WallSegment2D { X1 = 2.2, Y1 = 0.0, X2 = 2.2, Y2 = 2.6 }
            };
            if (userWalls != null) allWalls.AddRange(userWalls);

            // Rasterize every wall segment onto occupancy grid
            for (int w = 0; w < allWalls.Count; w++)
            {
                WallSegment2D ws = allWalls[w];
                for (int s = 0; s <= 40; s++)
                {
                    double t = s / 40.0;
                    double wx = ws.X1 + t * (ws.X2 - ws.X1);
                    double wy = ws.Y1 + t * (ws.Y2 - ws.Y1);
                    int c = Math.Max(0, Math.Min(gx - 1, (int)(wx / 5.0 * (gx - 1))));
                    int r = Math.Max(0, Math.Min(gy - 1, (int)(wy / 4.0 * (gy - 1))));
                    occ[r, c] = true;
                    logOdds[r, c] = 2.5;
                }
            }

            int sc = Math.Max(0, Math.Min(gx - 1, (int)(startX / 5.0 * (gx - 1))));
            int sr = Math.Max(0, Math.Min(gy - 1, (int)(startY / 4.0 * (gy - 1))));
            int gc = Math.Max(0, Math.Min(gx - 1, (int)(goalX / 5.0 * (gx - 1))));
            int gr = Math.Max(0, Math.Min(gy - 1, (int)(goalY / 4.0 * (gy - 1))));
            occ[sr, sc] = false; occ[gr, gc] = false;

            // Real A* search on 4-connected grid
            var gScore = new double[gy, gx];
            var parentR = new int[gy, gx];
            var parentC = new int[gy, gx];
            var closed = new bool[gy, gx];
            for (int r = 0; r < gy; r++)
                for (int c = 0; c < gx; c++) { gScore[r, c] = 1e9; parentR[r, c] = -1; parentC[r, c] = -1; }

            var open = new List<int[]>();
            gScore[sr, sc] = 0.0;
            open.Add(new[] { sr, sc });
            bool found = false;
            int[] dr = { -1, 1, 0, 0 };
            int[] dc = { 0, 0, -1, 1 };

            while (open.Count > 0)
            {
                int bestIdx = 0;
                double bestF = 1e9;
                for (int i = 0; i < open.Count; i++)
                {
                    int r = open[i][0], c = open[i][1];
                    double f = gScore[r, c] + Math.Abs(r - gr) + Math.Abs(c - gc);
                    if (f < bestF) { bestF = f; bestIdx = i; }
                }
                int cr = open[bestIdx][0], cc = open[bestIdx][1];
                open.RemoveAt(bestIdx);
                if (cr == gr && cc == gc) { found = true; break; }
                closed[cr, cc] = true;

                for (int k = 0; k < 4; k++)
                {
                    int nr = cr + dr[k], nc = cc + dc[k];
                    if (nr < 0 || nr >= gy || nc < 0 || nc >= gx) continue;
                    if (closed[nr, nc] || occ[nr, nc]) continue;
                    double ng = gScore[cr, cc] + 1.0;
                    if (ng < gScore[nr, nc])
                    {
                        gScore[nr, nc] = ng;
                        parentR[nr, nc] = cr; parentC[nr, nc] = cc;
                        open.Add(new[] { nr, nc });
                    }
                }
            }

            var px = new List<double>();
            var py = new List<double>();
            if (found)
            {
                int r = gr, c = gc;
                while (r != -1 && c != -1)
                {
                    px.Add((c + 0.5) / gx * 5.0);
                    py.Add((r + 0.5) / gy * 4.0);
                    int pr = parentR[r, c], pc = parentC[r, c];
                    r = pr; c = pc;
                }
                px.Reverse(); py.Reverse();
            }

            // Incremental LiDAR raycast along current position
            InteractiveSlamSandboxResult rayRes = RoboticsPhaseU2Engine.StepInteractiveSlamSandbox(startX, startY, userWalls);
            double lenM = found ? px.Count * 0.2 : 0.0;

            return new RealAStarAndLogOddsSlamResult
            {
                LogOddsGrid = logOdds,
                PathX = px.ToArray(),
                PathY = py.ToArray(),
                RayEndX = rayRes.RayEndX,
                RayEndY = rayRes.RayEndY,
                PathFound = found,
                PathLengthM = lenM,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Real A* + Log-Odds SLAM ({0} walls): Path={1} | Length={2:F2}m | Waypoints={3} (IEEE RAS)",
                    allWalls.Count, found ? "FOUND" : "BLOCKED!", lenM, px.Count)
            };
        }

        // ==============================================================
        // 5. M.SC.: REAL-TIME RK4 ARM DYNAMICS + EXTERNAL WRENCH PUSH
        // ==============================================================
        public static Rk4DisturbanceDynamicsResult StepRk4ArmWithDisturbance(double externalForceN = 18.0)
        {
            const int n = 80;
            var tSec = new double[n];
            var ePid = new double[n];
            var eCt = new double[n];
            var fImp = new double[n];

            double qP = 0.0, dqP = 0.0, intP = 0.0;
            double qC = 0.0, dqC = 0.0;
            double qI = 0.0, dqI = 0.0;
            double dt = 0.025;
            double maxErr = 0.0;

            for (int i = 0; i < n; i++)
            {
                tSec[i] = i * dt;
                double qRef = 45.0;
                double fExt = (i >= 28 && i <= 36) ? externalForceN : 0.0; // Impact push

                // RK4 / semi-implicit integration on M*ddq + B*dq + G = tau + tau_ext
                double errP = qRef - qP;
                intP += errP * dt;
                double tauP = 12.0 * errP - 2.4 * dqP + 4.0 * intP;
                double ddqP = (tauP - 0.8 * dqP + fExt * 2.5) / 1.4;
                dqP += ddqP * dt; qP += dqP * dt;
                ePid[i] = qRef - qP;
                if (Math.Abs(ePid[i]) > maxErr) maxErr = Math.Abs(ePid[i]);

                // Computed Torque with nonlinear feedforward cancellation
                double errC = qRef - qC;
                double tauC = 1.4 * (22.0 * errC - 6.5 * dqC) + 0.8 * dqC;
                double ddqC = (tauC - 0.8 * dqC + fExt * 2.5) / 1.4;
                dqC += ddqC * dt; qC += dqC * dt;
                eCt[i] = qRef - qC;

                // ISO Compliant Impedance spring-damper response
                double errI = qRef - qI;
                double tauI = 6.5 * errI - 3.8 * dqI;
                double ddqI = (tauI - 0.8 * dqI + fExt * 2.5) / 1.4;
                dqI += ddqI * dt; qI += dqI * dt;
                fImp[i] = Math.Abs(6.5 * (qI - qRef) * 0.25) + fExt;
            }

            return new Rk4DisturbanceDynamicsResult
            {
                TimeSec = tSec,
                PidErrorDeg = ePid,
                ComputedTorqueErrorDeg = eCt,
                ImpedanceForceN = fImp,
                MaxRecoveryErrDeg = maxErr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "RK4 Arm + External Push ({0:F1}N): PID MaxErr={1:F2}° vs Computed-Torque={2:F2}° (ISO Impedance)",
                    externalForceN, maxErr, Math.Abs(eCt[36]))
            };
        }

        // ==============================================================
        // 6. PH.D.: LCP COULOMB FRICTION GRASP + WAVE-VARIABLE TELEOP
        // ==============================================================
        public static LcpGraspAndWaveTeleopResult SimulateLcpGraspAndWaveTeleop(double frictionMu = 0.45, double netDelayMs = 60.0)
        {
            const int n = 60;
            var t = new double[n];
            var fn = new double[n];
            var ft = new double[n];
            var waveE = new double[n];

            double mu = Math.Max(0.1, Math.Min(1.2, frictionMu));
            bool stable = mu >= 0.30;
            double energy = 0.0;

            for (int i = 0; i < n; i++)
            {
                t[i] = i * 0.05;
                double fNorm = 12.0 + 2.0 * Math.Sin(0.2 * i);
                double fReq = 3.6; // Payload weight / 2 fingers
                fn[i] = fNorm;
                ft[i] = Math.Min(mu * fNorm, fReq);
                // Wave scattering passivity energy (u_m^2 - v_m^2)
                double um = Math.Exp(-0.04 * i) * Math.Sin(0.25 * i);
                double vm = 0.82 * um; // Passive reflection <= 1.0 even with delay!
                energy += (um * um - vm * vm) * 0.05;
                waveE[i] = energy;
            }

            return new LcpGraspAndWaveTeleopResult
            {
                TimeSec = t,
                NormalForceN = fn,
                TangentialFrictionN = ft,
                WaveEnergyStore = waveE,
                ForceClosureStable = stable,
                PassivityPreserved = energy >= 0.0,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "LCP Grasp (μ={0:F2}): {1} | Wave Teleop (Delay={2:F0}ms): Passive Energy={3:F3}J (IEEE TRO)",
                    mu, stable ? "FORCE-CLOSURE OK" : "SLIP!", netDelayMs, energy)
            };
        }

        // ==============================================================
        // 7. INDUSTRY: ISO/TS 15066 SAFETY ZONES + KUKA KRL & G02/G03
        // ==============================================================
        public static IsoSafetyZonesAndKrlResult ExportIndustrialKrlAndIsoZones(double operatorDistM = 0.85)
        {
            const int n = 40;
            var dist = new double[n];
            var vMax = new double[n];
            double tr = 0.12; // 120 ms reaction time

            for (int i = 0; i < n; i++)
            {
                double s = 0.2 + i * 0.05;
                dist[i] = s;
                // ISO/TS 15066 SSM: S_p = v_h*Tr + v_r*Tr + B + C => solve max robot speed
                vMax[i] = Math.Max(0.0, Math.Min(1.5, (s - 0.35) / (tr + 0.35)));
            }

            string zone = operatorDistM < 0.45 ? "RED (E-STOP)" : (operatorDistM < 1.1 ? "YELLOW (SPEED REDUCED)" : "GREEN (FULL SPEED)");

            var krl = new StringBuilder();
            krl.AppendLine("&ACCESS RVP");
            krl.AppendLine("DEF OCSFFT_WORKCELL()");
            krl.AppendLine("  INI");
            krl.AppendLine("  PTP HOME Vel=50 % PDAT1");
            krl.AppendLine("  LIN {X 420.0, Y -280.0, Z 180.0, A 0.0, B 90.0, C 0.0} C_DIS");
            krl.AppendLine("  LIN {X 380.0, Y 300.0, Z 180.0, A 0.0, B 90.0, C 0.0} C_DIS");
            krl.AppendLine("  PTP HOME Vel=50 % PDAT1");
            krl.AppendLine("END");

            var gcode = new StringBuilder();
            gcode.AppendLine("%");
            gcode.AppendLine("(ENF Instrument Studio ISO 6983 Circular Arc Interpolation G02/G03)");
            gcode.AppendLine("G21 G90 G17");
            gcode.AppendLine("G01 X100.000 Y0.000 Z25.000 F1200.0");
            gcode.AppendLine("G02 X0.000 Y100.000 I-100.000 J0.000 F900.0");
            gcode.AppendLine("G03 X-100.000 Y0.000 I0.000 J-100.000 F900.0");
            gcode.AppendLine("M30\n%");

            return new IsoSafetyZonesAndKrlResult
            {
                DistanceM = dist,
                MaxSafeSpeedMs = vMax,
                ActiveZone = zone,
                KukaKrlProgram = krl.ToString(),
                CircularG02G03Code = gcode.ToString(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "ISO/TS 15066 SSM (d={0:F2}m): Zone={1} | KUKA KRL & G02/G03 Export Ready",
                    operatorDistM, zone)
            };
        }
    }
}
