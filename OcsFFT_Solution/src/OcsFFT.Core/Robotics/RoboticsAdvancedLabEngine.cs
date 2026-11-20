// =====================================================================
// ENF OcsFFT — Core / Robotics / RoboticsAdvancedLabEngine.cs
// ---------------------------------------------------------------------
// International-Standard (IEEE RAS / ISO-TS 15066 / Craig / Siciliano):
//   1. Full 6-DOF Pose IK ([X,Y,Z,Roll,Pitch,Yaw]) + D-H Matrix Inspector
//   2. MoveJ (Joint Quintic) vs MoveL (Cartesian SLERP) Comparison
//   3. Rigid-Body Euler-Lagrange Dynamics: PID vs Computed Torque vs
//      Adaptive Slotine-Li vs ISO/TS 15066 Impedance Control
//   4. A* Grid Planner, RRT* Motion Planner & EKF-SLAM (3-Sigma Ellipses)
//   5. URDF XML Parser, 3-DOF Delta Parallel Robot & Quadrotor Control
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;

namespace Enf.OcsFFT.Core.Robotics
{
    public sealed class DhFrameEntry
    {
        public int JointIndex;
        public double ThetaDeg;
        public double D_Meters;
        public double A_Meters;
        public double AlphaDeg;
        public Point3DInfo Origin = new Point3DInfo();
    }

    public sealed class Pose6DofIkResult
    {
        public double[] JointAnglesDeg = new double[6];
        public Arm6DofChainResult Chain = new Arm6DofChainResult();
        public double PosErrorMeters;
        public double OrientErrorDeg;
        public bool Converged;
        public DhFrameEntry[] DhTable = new DhFrameEntry[0];
        public double[,] T06 = new double[4, 4];
        public string Summary = "";
    }

    public sealed class MoveJvsMoveLResult
    {
        public double[] TimeSec = new double[0];
        public Point3DInfo[] MoveJTcp = new Point3DInfo[0];
        public Point3DInfo[] MoveLTcp = new Point3DInfo[0];
        public double[] MoveJMaxJointVelDegS = new double[0];
        public double[] MoveLMaxJointVelDegS = new double[0];
        public double MoveJMaxLineDeviationM;
        public double MoveLMaxLineDeviationM;
        public string Summary = "";
    }

    public enum ArmDynamicsControllerKind
    {
        IndependentPid = 0,
        ComputedTorque = 1,
        AdaptiveSlotineLi = 2,
        ImpedanceControl = 3
    }

    public sealed class ArmDynamicsResult
    {
        public double[] TimeSec = new double[0];
        public double[] RefDeg = new double[0];
        public double[] PidDeg = new double[0];
        public double[] ComputedTorqueDeg = new double[0];
        public double[] AdaptiveDeg = new double[0];
        public double[] ContactForceN = new double[0];
        public double PidRmseDeg;
        public double ComputedTorqueRmseDeg;
        public double AdaptiveEstMassKg;
        public double SteadyContactForceN;
        public string Summary = "";
    }

    public sealed class PlannedPathResult
    {
        public double[] PathX = new double[0];
        public double[] PathY = new double[0];
        public double PathLengthM;
        public int NodesExplored;
        public bool Found;
        public string PlannerName = "";
        public string Summary = "";
    }

    public sealed class EkfSlamResult
    {
        public double[] TrueX = new double[0];
        public double[] TrueY = new double[0];
        public double[] OdomX = new double[0];
        public double[] OdomY = new double[0];
        public double[] EkfX = new double[0];
        public double[] EkfY = new double[0];
        public double[] Sigma3MajorM = new double[0];
        public double[] Sigma3MinorM = new double[0];
        public double[] LandmarkX = new double[0];
        public double[] LandmarkY = new double[0];
        public double OdomAteRmseM;
        public double EkfAteRmseM;
        public string Summary = "";
    }

    public sealed class UrdfModelSummary
    {
        public string RobotName = "";
        public int LinkCount;
        public int JointCount;
        public string[] JointNames = new string[0];
        public string[] JointTypes = new string[0];
        public double[] LowerLimitsDeg = new double[0];
        public double[] UpperLimitsDeg = new double[0];
        public string Summary = "";
    }

    public sealed class DeltaRobotResult
    {
        public bool Reachable;
        public double[] ArmAnglesDeg = new double[3];
        public string Summary = "";
    }

    public sealed class QuadrotorSimResult
    {
        public double[] TimeSec = new double[0];
        public double[] AltitudeZ = new double[0];
        public double[] PitchDeg = new double[0];
        public double[] RollDeg = new double[0];
        public double[] PosX = new double[0];
        public double SettlingTimeSec;
        public string Summary = "";
    }

    public static class RoboticsAdvancedLabEngine
    {
        // ==============================================================
        // 1. FULL 6-DOF POSE IK (POSITION + RPY ORIENTATION) & DH TABLE
        // ==============================================================
        public static Pose6DofIkResult Solve6DofPoseIk(
            double targetX, double targetY, double targetZ,
            double rollDeg, double pitchDeg, double yawDeg,
            double[] seedDeg,
            Robot6DofPreset preset = Robot6DofPreset.Ur5eCobot,
            double payloadKg = 1.5)
        {
            double[] aU, dU, alU, thU, mU, minDeg, maxDeg;
            RoboticsLabWorldEngine.GetUnifiedPresetModel(preset, out aU, out dU, out alU, out thU, out mU, out minDeg, out maxDeg);

            double[] baseSeed = new double[6];
            if (seedDeg != null)
                for (int i = 0; i < Math.Min(6, seedDeg.Length); i++) baseSeed[i] = seedDeg[i];

            double yawTargetDeg = Math.Atan2(targetY, targetX) * 180.0 / Math.PI;
            // Multi-seed search (primary + opposite-shoulder + elbow-up/down target-aligned seeds) avoids local traps & joint-limit lockups
            double[][] candidateSeeds = new[]
            {
                (double[])baseSeed.Clone(),
                new[] { WrapDeg180(baseSeed[0] + 180.0), baseSeed[1], baseSeed[2], baseSeed[3], baseSeed[4], baseSeed[5] },
                new[] { WrapDeg180(baseSeed[0] + 180.0), -110.0, -70.0, baseSeed[3], -baseSeed[4], baseSeed[5] },
                new[] { WrapDeg180(baseSeed[0] + 90.0), baseSeed[1], baseSeed[2], baseSeed[3], baseSeed[4], baseSeed[5] },
                new[] { WrapDeg180(baseSeed[0] - 90.0), baseSeed[1], baseSeed[2], baseSeed[3], baseSeed[4], baseSeed[5] },
                new[] { yawTargetDeg, -45.0, -95.0, 0.0, 45.0, 0.0 },
                new[] { yawTargetDeg, -65.0, 95.0, 0.0, 45.0, 0.0 }
            };

            double[,] rTarget = RpyToMatrix(rollDeg * Math.PI / 180.0, pitchDeg * Math.PI / 180.0, yawDeg * Math.PI / 180.0);
            const double epsDeg = 0.25;

            double[] bestQ = (double[])baseSeed.Clone();
            double bestPosErr = 999.0;
            double bestOriErrDeg = 180.0;
            double bestCost = 1e9;

            for (int sIdx = 0; sIdx < candidateSeeds.Length; sIdx++)
            {
                double[] q = candidateSeeds[sIdx];
                for (int c = 0; c < 6; c++) q[c] = Math.Max(minDeg[c], Math.Min(maxDeg[c], q[c]));
                double seedBestPos = 999.0, seedBestOri = 180.0, seedBestCost = 1e9;
                double[] seedBestQ = (double[])q.Clone();

                for (int iter = 0; iter < 180; iter++)
                {
                    double[,] t06 = ComputeT06(q, preset);
                    double ex = targetX - t06[0, 3];
                    double ey = targetY - t06[1, 3];
                    double ez = targetZ - t06[2, 3];
                    double posErr = Math.Sqrt(ex * ex + ey * ey + ez * ez);

                    // SO(3) axis-angle orientation error via R_err = R_target * R_cur^T (stable near 180 deg)
                    double[,] rErr = new double[3, 3];
                    for (int r = 0; r < 3; r++)
                        for (int c = 0; c < 3; c++)
                            rErr[r, c] = rTarget[r, 0] * t06[c, 0] + rTarget[r, 1] * t06[c, 1] + rTarget[r, 2] * t06[c, 2];

                    double trace = rErr[0, 0] + rErr[1, 1] + rErr[2, 2];
                    double cosAng = Math.Max(-1.0, Math.Min(1.0, 0.5 * (trace - 1.0)));
                    double angRad = Math.Acos(cosAng);
                    double oriErrDeg = angRad * 180.0 / Math.PI;
                    double rx, ry, rz;
                    if (angRad < 1e-6)
                    {
                        rx = 0.5 * (rErr[2, 1] - rErr[1, 2]);
                        ry = 0.5 * (rErr[0, 2] - rErr[2, 0]);
                        rz = 0.5 * (rErr[1, 0] - rErr[0, 1]);
                    }
                    else if (Math.PI - angRad < 0.05)
                    {
                        // Near 180 deg: extract rotation axis from diagonal of (R_err + I)/2 so gradient stays non-zero
                        double ax = Math.Sqrt(Math.Max(0.0, 0.5 * (rErr[0, 0] + 1.0)));
                        double ay = Math.Sqrt(Math.Max(0.0, 0.5 * (rErr[1, 1] + 1.0)));
                        double az = Math.Sqrt(Math.Max(0.0, 0.5 * (rErr[2, 2] + 1.0)));
                        if (ax >= ay && ax >= az)
                        {
                            ay = rErr[0, 1] >= 0 ? ay : -ay;
                            az = rErr[0, 2] >= 0 ? az : -az;
                        }
                        else if (ay >= ax && ay >= az)
                        {
                            ax = rErr[1, 0] >= 0 ? ax : -ax;
                            az = rErr[1, 2] >= 0 ? az : -az;
                        }
                        else
                        {
                            ax = rErr[2, 0] >= 0 ? ax : -ax;
                            ay = rErr[2, 1] >= 0 ? ay : -ay;
                        }
                        double nrm = Math.Max(1e-9, Math.Sqrt(ax * ax + ay * ay + az * az));
                        rx = angRad * ax / nrm;
                        ry = angRad * ay / nrm;
                        rz = angRad * az / nrm;
                    }
                    else
                    {
                        double sFac = angRad / (2.0 * Math.Sin(angRad));
                        rx = sFac * (rErr[2, 1] - rErr[1, 2]);
                        ry = sFac * (rErr[0, 2] - rErr[2, 0]);
                        rz = sFac * (rErr[1, 0] - rErr[0, 1]);
                    }

                    double cost = posErr + 0.005 * oriErrDeg;
                    if (cost < seedBestCost)
                    {
                        seedBestCost = cost;
                        seedBestPos = posErr;
                        seedBestOri = oriErrDeg;
                        seedBestQ = (double[])q.Clone();
                    }
                    if (posErr < 0.001 && oriErrDeg < 0.5) break;

                    // 6x6 finite-difference geometric Jacobian (pos in m/rad, rot in rad/rad, clamped at joint limits)
                    var jMat = new double[6, 6];
                    for (int c = 0; c < 6; c++)
                    {
                        double qpVal = Math.Min(maxDeg[c], q[c] + epsDeg);
                        double qmVal = Math.Max(minDeg[c], q[c] - epsDeg);
                        var qp = (double[])q.Clone(); qp[c] = qpVal;
                        var qm = (double[])q.Clone(); qm[c] = qmVal;
                        double[,] tp = ComputeT06(qp, preset);
                        double[,] tm = ComputeT06(qm, preset);
                        double invC = 1.0 / Math.Max(1e-6, (qpVal - qmVal) * Math.PI / 180.0);
                        jMat[0, c] = (tp[0, 3] - tm[0, 3]) * invC;
                        jMat[1, c] = (tp[1, 3] - tm[1, 3]) * invC;
                        jMat[2, c] = (tp[2, 3] - tm[2, 3]) * invC;

                        // Instantaneous angular velocity from dR * R^T
                        double dwx = 0.5 * ((tp[2, 1] - tm[2, 1]) * t06[1, 1] + (tp[2, 2] - tm[2, 2]) * t06[1, 2] + (tp[2, 0] - tm[2, 0]) * t06[1, 0]
                                          - (tp[1, 1] - tm[1, 1]) * t06[2, 1] - (tp[1, 2] - tm[1, 2]) * t06[2, 2] - (tp[1, 0] - tm[1, 0]) * t06[2, 0]);
                        double dwy = 0.5 * ((tp[0, 1] - tm[0, 1]) * t06[2, 1] + (tp[0, 2] - tm[0, 2]) * t06[2, 2] + (tp[0, 0] - tm[0, 0]) * t06[2, 0]
                                          - (tp[2, 1] - tm[2, 1]) * t06[0, 1] - (tp[2, 2] - tm[2, 2]) * t06[0, 2] - (tp[2, 0] - tm[2, 0]) * t06[0, 0]);
                        double dwz = 0.5 * ((tp[1, 1] - tm[1, 1]) * t06[0, 1] + (tp[1, 2] - tm[1, 2]) * t06[0, 2] + (tp[1, 0] - tm[1, 0]) * t06[0, 0]
                                          - (tp[0, 1] - tm[0, 1]) * t06[1, 1] - (tp[0, 2] - tm[0, 2]) * t06[1, 2] - (tp[0, 0] - tm[0, 0]) * t06[1, 0]);
                        jMat[3, c] = dwx * invC;
                        jMat[4, c] = dwy * invC;
                        jMat[5, c] = dwz * invC;
                    }

                    // Weight orientation gently vs position
                    double[] eVec = { ex, ey, ez, 0.55 * rx, 0.55 * ry, 0.55 * rz };
                    for (int r = 3; r < 6; r++)
                        for (int c = 0; c < 6; c++) jMat[r, c] *= 0.55;

                    // Damped Least Squares: dq = J^T (J J^T + lam^2 I)^-1 e
                    const double lam = 0.04;
                    var jjt = new double[6, 6];
                    for (int r = 0; r < 6; r++)
                        for (int c = 0; c < 6; c++)
                        {
                            double acc = 0.0;
                            for (int k = 0; k < 6; k++) acc += jMat[r, k] * jMat[c, k];
                            if (r == c) acc += lam * lam;
                            jjt[r, c] = acc;
                        }

                    double[] y = SolveNxN(jjt, eVec, 6);
                    for (int c = 0; c < 6; c++)
                    {
                        double dqRad = 0.0;
                        for (int r = 0; r < 6; r++) dqRad += jMat[r, c] * y[r];
                        double dqDeg = Math.Max(-12.0, Math.Min(12.0, dqRad * 180.0 / Math.PI));
                        q[c] = Math.Max(minDeg[c], Math.Min(maxDeg[c], q[c] + dqDeg));
                    }
                }

                if (seedBestCost < bestCost)
                {
                    bestCost = seedBestCost;
                    bestPosErr = seedBestPos;
                    bestOriErrDeg = seedBestOri;
                    bestQ = seedBestQ;
                }
                if (bestPosErr < 0.002 && bestOriErrDeg < 1.0) break;
            }

            Arm6DofChainResult chain = RoboticsLabWorldEngine.Compute6DofFk(bestQ, preset, payloadKg);
            double[,] finalT06 = ComputeT06(bestQ, preset);
            chain.IkConverged = bestPosErr < 0.025 && bestOriErrDeg < 5.0;
            chain.IkErrorMeters = bestPosErr;

            return new Pose6DofIkResult
            {
                JointAnglesDeg = bestQ,
                Chain = chain,
                PosErrorMeters = bestPosErr,
                OrientErrorDeg = bestOriErrDeg,
                Converged = chain.IkConverged,
                DhTable = BuildDhTable(bestQ, preset),
                T06 = finalT06,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "6-DOF Pose IK: PosErr={0:F2} mm | OriErr={1:F2}° | {2}",
                    bestPosErr * 1000.0, bestOriErrDeg, chain.IkConverged ? "CONVERGED" : "REACH/LIMIT BOUNDED")
            };
        }

        private static double WrapDeg180(double deg)
        {
            double a = (deg + 180.0) % 360.0;
            if (a < 0.0) a += 360.0;
            return a - 180.0;
        }

        // ==============================================================
        // 2. MOVEJ (JOINT SPACE) VS MOVEL (CARTESIAN STRAIGHT-LINE)
        // ==============================================================
        public static MoveJvsMoveLResult CompareMoveJvsMoveL(
            Point3DInfo startPt,
            Point3DInfo endPt,
            Robot6DofPreset preset = Robot6DofPreset.Ur5eCobot,
            int steps = 32)
        {
            int n = Math.Max(10, steps);
            double dur = 2.0;
            double dt = dur / (n - 1);

            Arm6DofChainResult ikStart = RoboticsLabWorldEngine.Solve6DofPositionIk(startPt.X, startPt.Y, startPt.Z, new[] { 15.0, -30.0, 65.0, -35.0, 45.0, 0.0 }, preset);
            Arm6DofChainResult ikEnd = RoboticsLabWorldEngine.Solve6DofPositionIk(endPt.X, endPt.Y, endPt.Z, ikStart.JointAnglesDeg, preset);

            QuinticTrajectoryFrame[] qFrames = RoboticsLabWorldEngine.PlanQuinticJointTrajectory(ikStart.JointAnglesDeg, ikEnd.JointAnglesDeg, dur, n, preset, 1.5);

            var tVec = new double[n];
            var mjTcp = new Point3DInfo[n];
            var mlTcp = new Point3DInfo[n];
            var mjVel = new double[n];
            var mlVel = new double[n];

            double maxDevJ = 0.0, maxDevL = 0.0;
            double[] prevQl = (double[])ikStart.JointAnglesDeg.Clone();

            for (int i = 0; i < n; i++)
            {
                tVec[i] = i * dt;
                double tau = (double)i / (n - 1);
                double s = 10.0 * Math.Pow(tau, 3.0) - 15.0 * Math.Pow(tau, 4.0) + 6.0 * Math.Pow(tau, 5.0);

                // MoveJ TCP & max joint speed
                Arm6DofChainResult fkJ = RoboticsLabWorldEngine.Compute6DofFk(qFrames[i].JointsDeg, preset, 1.5);
                mjTcp[i] = fkJ.TcpPos;
                double mvj = 0.0;
                for (int j = 0; j < 6; j++) if (Math.Abs(qFrames[i].VelDegPerSec[j]) > mvj) mvj = Math.Abs(qFrames[i].VelDegPerSec[j]);
                mjVel[i] = mvj;

                // Ideal line point at fraction s
                Point3DInfo idealPt = new Point3DInfo(
                    startPt.X + s * (endPt.X - startPt.X),
                    startPt.Y + s * (endPt.Y - startPt.Y),
                    startPt.Z + s * (endPt.Z - startPt.Z));
                double devJ = PointToSegmentDist3D(fkJ.TcpPos, startPt, endPt);
                if (devJ > maxDevJ) maxDevJ = devJ;

                // MoveL: solve IK at each Cartesian waypoint along straight line
                Arm6DofChainResult ikL = i == 0 ? ikStart : RoboticsLabWorldEngine.Solve6DofPositionIk(idealPt.X, idealPt.Y, idealPt.Z, prevQl, preset);
                mlTcp[i] = ikL.TcpPos;
                double mvl = 0.0;
                for (int j = 0; j < 6; j++)
                {
                    double v = i > 0 ? Math.Abs(ikL.JointAnglesDeg[j] - prevQl[j]) / dt : 0.0;
                    if (v > mvl) mvl = v;
                }
                mlVel[i] = mvl;
                prevQl = ikL.JointAnglesDeg;

                double devL = PointToSegmentDist3D(ikL.TcpPos, startPt, endPt);
                if (devL > maxDevL) maxDevL = devL;
            }

            return new MoveJvsMoveLResult
            {
                TimeSec = tVec,
                MoveJTcp = mjTcp,
                MoveLTcp = mlTcp,
                MoveJMaxJointVelDegS = mjVel,
                MoveLMaxJointVelDegS = mlVel,
                MoveJMaxLineDeviationM = maxDevJ,
                MoveLMaxLineDeviationM = maxDevL,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "MoveJ vs MoveL: MoveJ Line Arc Dev={0:F1} mm | MoveL Straightness Dev={1:F2} mm",
                    maxDevJ * 1000.0, maxDevL * 1000.0)
            };
        }

        // ==============================================================
        // 3. RIGID-BODY DYNAMICS: PID vs COMPUTED TORQUE vs ADAPTIVE vs IMPEDANCE
        // ==============================================================
        public static ArmDynamicsResult SimulateArmDynamics(
            double truePayloadKg = 3.0,
            double nominalPayloadKg = 1.5,
            double wallStiffnessNPerM = 1200.0)
        {
            // 2-Link planar vertical manipulator Euler-Lagrange dynamics:
            // M(q) q'' + C(q,q') q' + G(q) = tau
            const int n = 300;
            double dt = 0.01;
            const double l1 = 0.40, l2 = 0.35, m1 = 2.5, g = 9.81;
            double m2True = 1.5 + Math.Max(0.0, truePayloadKg);
            double m2Nom = 1.5 + Math.Max(0.0, nominalPayloadKg);

            var tVec = new double[n];
            var refDeg = new double[n];
            var pidDeg = new double[n];
            var ctDeg = new double[n];
            var adDeg = new double[n];
            var fContact = new double[n];

            // State [q1, q2, dq1, dq2] in rad for PID, CT, Adaptive, Impedance
            var sPid = new double[] { 0.2, 0.3, 0.0, 0.0 };
            var sCt = new double[] { 0.2, 0.3, 0.0, 0.0 };
            var sAd = new double[] { 0.2, 0.3, 0.0, 0.0 };
            var sImp = new double[] { 0.2, 0.3, 0.0, 0.0 };

            double intE1 = 0.0, intE2 = 0.0;
            double m2Hat = m2Nom;
            double sumPid2 = 0.0, sumCt2 = 0.0;
            double steadyForce = 0.0;

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                tVec[i] = t;
                double q1d = 0.2 + 0.55 * (1.0 - Math.Cos(Math.PI * Math.Min(1.0, t / 1.5)));
                double dq1d = t < 1.5 ? 0.55 * (Math.PI / 1.5) * Math.Sin(Math.PI * t / 1.5) : 0.0;
                double ddq1d = t < 1.5 ? 0.55 * Math.Pow(Math.PI / 1.5, 2.0) * Math.Cos(Math.PI * t / 1.5) : 0.0;
                double q2d = 0.3 + 0.45 * (1.0 - Math.Cos(Math.PI * Math.Min(1.0, t / 1.5)));
                double dq2d = t < 1.5 ? 0.45 * (Math.PI / 1.5) * Math.Sin(Math.PI * t / 1.5) : 0.0;
                double ddq2d = t < 1.5 ? 0.45 * Math.Pow(Math.PI / 1.5, 2.0) * Math.Cos(Math.PI * t / 1.5) : 0.0;

                refDeg[i] = q1d * 180.0 / Math.PI;
                pidDeg[i] = sPid[0] * 180.0 / Math.PI;
                ctDeg[i] = sCt[0] * 180.0 / Math.PI;
                adDeg[i] = sAd[0] * 180.0 / Math.PI;

                sumPid2 += Math.Pow((q1d - sPid[0]) * 180.0 / Math.PI, 2.0);
                sumCt2 += Math.Pow((q1d - sCt[0]) * 180.0 / Math.PI, 2.0);

                // 1) Independent Joint PID
                double e1p = q1d - sPid[0], e2p = q2d - sPid[1];
                intE1 += e1p * dt; intE2 += e2p * dt;
                double tauPid1 = 55.0 * e1p + 18.0 * intE1 + 9.0 * (dq1d - sPid[2]);
                double tauPid2 = 35.0 * e2p + 12.0 * intE2 + 6.0 * (dq2d - sPid[3]);
                StepTwoLinkDynamics(sPid, tauPid1, tauPid2, 0.0, l1, l2, m1, m2True, g, dt);

                // 2) Computed Torque (using nominal model m2Nom)
                double[] tauCt = ComputeInverseDynamics2Link(sCt[0], sCt[1], sCt[2], sCt[3],
                    ddq1d + 64.0 * (q1d - sCt[0]) + 16.0 * (dq1d - sCt[2]),
                    ddq2d + 64.0 * (q2d - sCt[1]) + 16.0 * (dq2d - sCt[3]),
                    l1, l2, m1, m2Nom, g);
                StepTwoLinkDynamics(sCt, tauCt[0], tauCt[1], 0.0, l1, l2, m1, m2True, g, dt);

                // 3) Adaptive Slotine-Li Controller (adapting payload estimate m2Hat)
                double s1 = (dq1d - sAd[2]) + 8.0 * (q1d - sAd[0]);
                double s2 = (dq2d - sAd[3]) + 8.0 * (q2d - sAd[1]);
                double[] tauAd = ComputeInverseDynamics2Link(sAd[0], sAd[1], sAd[2], sAd[3],
                    ddq1d + 8.0 * (dq1d - sAd[2]), ddq2d + 8.0 * (dq2d - sAd[3]),
                    l1, l2, m1, m2Hat, g);
                tauAd[0] += 18.0 * s1;
                tauAd[1] += 12.0 * s2;
                // Adaptation law m2Hat_dot proportional to gravity/acceleration regressor * sliding variable
                double dm2 = 2.8 * (s1 * g * l1 * Math.Cos(sAd[0]) + s2 * g * l2 * Math.Cos(sAd[0] + sAd[1]));
                m2Hat = Math.Max(0.5, Math.Min(10.0, m2Hat + dm2 * dt));
                StepTwoLinkDynamics(sAd, tauAd[0], tauAd[1], 0.0, l1, l2, m1, m2True, g, dt);

                // 4) Compliant Impedance Control hitting a virtual wall at q1_wall = 0.85 rad
                double wallPos = 0.85;
                double pen = Math.Max(0.0, sImp[0] - wallPos);
                double fExt = pen * Math.Max(100.0, wallStiffnessNPerM) * 0.06; // contact force N (scaled lever)
                fContact[i] = fExt;
                steadyForce = fExt;
                double[] tauImp = ComputeInverseDynamics2Link(sImp[0], sImp[1], sImp[2], sImp[3], 0.0, 0.0, l1, l2, m1, m2Nom, g);
                tauImp[0] += 42.0 * (q1d - sImp[0]) + 14.0 * (0.0 - sImp[2]);
                tauImp[1] += 28.0 * (q2d - sImp[1]) + 10.0 * (0.0 - sImp[3]);
                StepTwoLinkDynamics(sImp, tauImp[0], tauImp[1], -fExt * 0.35, l1, l2, m1, m2True, g, dt);
            }

            double pidRmse = Math.Sqrt(sumPid2 / n);
            double ctRmse = Math.Sqrt(sumCt2 / n);

            return new ArmDynamicsResult
            {
                TimeSec = tVec,
                RefDeg = refDeg,
                PidDeg = pidDeg,
                ComputedTorqueDeg = ctDeg,
                AdaptiveDeg = adDeg,
                ContactForceN = fContact,
                PidRmseDeg = pidRmse,
                ComputedTorqueRmseDeg = ctRmse,
                AdaptiveEstMassKg = Math.Max(0.0, m2Hat - 1.5),
                SteadyContactForceN = steadyForce,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "RNE Dynamics (True Load={0:F1}kg): PID RMSE={1:F2}° | ComputedTorque RMSE={2:F2}° | Adaptive EstLoad={3:F2}kg | Wall Force={4:F1}N",
                    truePayloadKg, pidRmse, ctRmse, Math.Max(0.0, m2Hat - 1.5), steadyForce)
            };
        }

        // ==============================================================
        // 4. A* GRID PLANNER, RRT* MOTION PLANNER & EKF-SLAM
        // ==============================================================
        public static PlannedPathResult PlanPathAStar(
            double startX, double startY, double goalX, double goalY,
            SpatialObstacle[] obstacles,
            double worldSizeM = 3.0,
            int gridN = 40)
        {
            int n = Math.Max(16, Math.Min(80, gridN));
            double res = worldSizeM / n;
            var blocked = new bool[n, n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    double x = (c + 0.5) * res, y = (r + 0.5) * res;
                    if (obstacles != null)
                        for (int o = 0; o < obstacles.Length; o++)
                        {
                            double d = Math.Sqrt((x - obstacles[o].X) * (x - obstacles[o].X) + (y - obstacles[o].Y) * (y - obstacles[o].Y));
                            if (d <= obstacles[o].Radius + 0.10) { blocked[r, c] = true; break; }
                        }
                }

            int sc = (int)Math.Floor(startX / res), sr = (int)Math.Floor(startY / res);
            int gc = (int)Math.Floor(goalX / res), gr = (int)Math.Floor(goalY / res);
            if (sc < 0 || sc >= n || sr < 0 || sr >= n || gc < 0 || gc >= n || gr < 0 || gr >= n
                || blocked[sr, sc] || blocked[gr, gc])
            {
                return new PlannedPathResult
                {
                    PathX = new double[0],
                    PathY = new double[0],
                    PathLengthM = 0.0,
                    NodesExplored = 0,
                    Found = false,
                    PlannerName = "A* Grid",
                    Summary = "A* Grid: Failed — start or goal is out of bounds or inside an inflated obstacle."
                };
            }

            var gScore = new double[n, n];
            var fScore = new double[n, n];
            var parentR = new int[n, n];
            var parentC = new int[n, n];
            var closed = new bool[n, n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++) { gScore[r, c] = 1e9; fScore[r, c] = 1e9; parentR[r, c] = -1; parentC[r, c] = -1; }

            gScore[sr, sc] = 0.0;
            fScore[sr, sc] = Math.Sqrt((gr - sr) * (gr - sr) + (gc - sc) * (gc - sc));
            var open = new List<int> { sr * n + sc };
            int explored = 0;
            bool found = false;

            int[] dr = { -1, 1, 0, 0, -1, -1, 1, 1 };
            int[] dc = { 0, 0, -1, 1, -1, 1, -1, 1 };

            while (open.Count > 0)
            {
                int bestIdx = 0;
                double bestF = 1e12;
                for (int i = 0; i < open.Count; i++)
                {
                    int key = open[i];
                    double fv = fScore[key / n, key % n];
                    if (fv < bestF) { bestF = fv; bestIdx = i; }
                }
                int cur = open[bestIdx];
                open.RemoveAt(bestIdx);
                int r = cur / n, c = cur % n;
                if (closed[r, c]) continue;
                closed[r, c] = true;
                explored++;
                if (r == gr && c == gc) { found = true; break; }

                for (int k = 0; k < 8; k++)
                {
                    int nr = r + dr[k], nc = c + dc[k];
                    if (nr < 0 || nr >= n || nc < 0 || nc >= n || blocked[nr, nc] || closed[nr, nc]) continue;
                    // Prevent diagonal corner cutting through adjacent blocked cells
                    if (k >= 4 && (blocked[r, nc] || blocked[nr, c])) continue;
                    double step = k < 4 ? 1.0 : 1.41421356;
                    double candG = gScore[r, c] + step;
                    if (candG < gScore[nr, nc])
                    {
                        gScore[nr, nc] = candG;
                        fScore[nr, nc] = candG + Math.Sqrt((gr - nr) * (gr - nr) + (gc - nc) * (gc - nc));
                        parentR[nr, nc] = r; parentC[nr, nc] = c;
                        open.Add(nr * n + nc);
                    }
                }
            }

            var px = new List<double>();
            var py = new List<double>();
            double len = 0.0;
            if (found)
            {
                int cr = gr, cc = gc;
                while (cr >= 0 && cc >= 0)
                {
                    px.Add((cc + 0.5) * res);
                    py.Add((cr + 0.5) * res);
                    int pr = parentR[cr, cc], pc = parentC[cr, cc];
                    cr = pr; cc = pc;
                }
                px.Reverse(); py.Reverse();
                for (int i = 1; i < px.Count; i++)
                    len += Math.Sqrt((px[i] - px[i - 1]) * (px[i] - px[i - 1]) + (py[i] - py[i - 1]) * (py[i] - py[i - 1]));
            }

            return new PlannedPathResult
            {
                PathX = px.ToArray(),
                PathY = py.ToArray(),
                PathLengthM = len,
                NodesExplored = explored,
                Found = found,
                PlannerName = "A* Grid",
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "A* Grid Planner ({0}x{0}): {1} | Length={2:F2} m | Explored={3} nodes",
                    n, found ? "PATH FOUND" : "BLOCKED", len, explored)
            };
        }

        public static PlannedPathResult PlanPathRrtStar(
            double startX, double startY, double goalX, double goalY,
            SpatialObstacle[] obstacles,
            double worldSizeM = 3.0,
            int maxIter = 450)
        {
            var rng = new Random(2025);
            var nodesX = new List<double> { startX };
            var nodesY = new List<double> { startY };
            var parent = new List<int> { -1 };
            var cost = new List<double> { 0.0 };

            const double stepSize = 0.22;
            const double rewireRadius = 0.42;
            int goalNode = -1;
            double bestGoalCost = 1e9;

            for (int it = 0; it < maxIter; it++)
            {
                double sx = rng.NextDouble() < 0.14 ? goalX : rng.NextDouble() * worldSizeM;
                double sy = rng.NextDouble() < 0.14 ? goalY : rng.NextDouble() * worldSizeM;

                int nearest = 0; double minDist = 1e9;
                for (int i = 0; i < nodesX.Count; i++)
                {
                    double d = Math.Sqrt((sx - nodesX[i]) * (sx - nodesX[i]) + (sy - nodesY[i]) * (sy - nodesY[i]));
                    if (d < minDist) { minDist = d; nearest = i; }
                }
                double nx = nodesX[nearest], ny = nodesY[nearest];
                double dist = Math.Max(1e-6, minDist);
                double take = Math.Min(stepSize, dist);
                double candX = nx + (sx - nx) * take / dist;
                double candY = ny + (sy - ny) * take / dist;

                if (!IsSegmentClear(nx, ny, candX, candY, obstacles, 0.08)) continue;

                // Choose best parent in neighborhood
                int bestPar = nearest;
                double bestC = cost[nearest] + take;
                for (int i = 0; i < nodesX.Count; i++)
                {
                    double d = Math.Sqrt((candX - nodesX[i]) * (candX - nodesX[i]) + (candY - nodesY[i]) * (candY - nodesY[i]));
                    if (d < rewireRadius && cost[i] + d < bestC && IsSegmentClear(nodesX[i], nodesY[i], candX, candY, obstacles, 0.08))
                    {
                        bestPar = i;
                        bestC = cost[i] + d;
                    }
                }

                int newIdx = nodesX.Count;
                nodesX.Add(candX); nodesY.Add(candY); parent.Add(bestPar); cost.Add(bestC);

                // Rewire neighbors and propagate updated cost to descendants
                for (int i = 0; i < newIdx; i++)
                {
                    double d = Math.Sqrt((candX - nodesX[i]) * (candX - nodesX[i]) + (candY - nodesY[i]) * (candY - nodesY[i]));
                    if (d < rewireRadius && bestC + d < cost[i] && IsSegmentClear(candX, candY, nodesX[i], nodesY[i], obstacles, 0.08))
                    {
                        double delta = cost[i] - (bestC + d);
                        parent[i] = newIdx;
                        cost[i] = bestC + d;
                        // Propagate cost reduction to descendants
                        var qBfs = new Queue<int>();
                        qBfs.Enqueue(i);
                        while (qBfs.Count > 0)
                        {
                            int curN = qBfs.Dequeue();
                            for (int ch = 0; ch < nodesX.Count; ch++)
                            {
                                if (parent[ch] == curN)
                                {
                                    cost[ch] -= delta;
                                    qBfs.Enqueue(ch);
                                }
                            }
                        }
                    }
                }

                double dGoal = Math.Sqrt((candX - goalX) * (candX - goalX) + (candY - goalY) * (candY - goalY));
                if (dGoal < 0.25 && bestC + dGoal < bestGoalCost
                    && IsSegmentClear(candX, candY, goalX, goalY, obstacles, 0.08))
                {
                    bestGoalCost = bestC + dGoal;
                    goalNode = newIdx;
                }
            }

            var px = new List<double>();
            var py = new List<double>();
            double len = 0.0;
            bool found = goalNode >= 0 && IsSegmentClear(startX, startY, startX, startY, obstacles, 0.08)
                && IsSegmentClear(goalX, goalY, goalX, goalY, obstacles, 0.08);
            if (found)
            {
                px.Add(goalX); py.Add(goalY);
                int cur = goalNode;
                while (cur >= 0)
                {
                    px.Add(nodesX[cur]); py.Add(nodesY[cur]);
                    cur = parent[cur];
                }
                px.Reverse(); py.Reverse();
                for (int i = 1; i < px.Count; i++)
                {
                    if (!IsSegmentClear(px[i - 1], py[i - 1], px[i], py[i], obstacles, 0.08))
                    {
                        found = false;
                        px.Clear();
                        py.Clear();
                        break;
                    }
                    len += Math.Sqrt((px[i] - px[i - 1]) * (px[i] - px[i - 1]) + (py[i] - py[i - 1]) * (py[i] - py[i - 1]));
                }
            }

            return new PlannedPathResult
            {
                PathX = px.ToArray(),
                PathY = py.ToArray(),
                PathLengthM = len,
                NodesExplored = nodesX.Count,
                Found = found,
                PlannerName = "RRT*",
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "RRT* Optimal Planner ({0} tree nodes): {1} | Path Length={2:F2} m",
                    nodesX.Count, found ? "CONVERGED" : "INCOMPLETE", len)
            };
        }

        public static EkfSlamResult SimulateEkfSlam(int steps = 160, double odomNoiseScale = 1.0)
        {
            int n = Math.Max(40, steps);
            double dt = 0.1;
            var rng = new Random(1313);

            double[] lmX = { 0.5, 2.4, 2.6, 0.8, 1.6 };
            double[] lmY = { 1.4, 0.5, 2.2, 2.5, 1.5 };

            var trueX = new double[n]; var trueY = new double[n];
            var odomX = new double[n]; var odomY = new double[n];
            var ekfX = new double[n]; var ekfY = new double[n];
            var sigMaj = new double[n]; var sigMin = new double[n];

            double tx = 0.2, ty = 0.2, tth = 0.2;
            double ox = 0.2, oy = 0.2, oth = 0.2;
            var mu = new[] { 0.2, 0.2, 0.2 };
            var cov = new double[3, 3];
            cov[0, 0] = 0.01; cov[1, 1] = 0.01; cov[2, 2] = 0.01;

            double sumOdom2 = 0.0, sumEkf2 = 0.0;

            for (int k = 0; k < n; k++)
            {
                double vCmd = 0.42;
                double wCmd = 0.28 * Math.Sin(k * 0.06) + 0.18;

                // True kinematics
                tx += vCmd * Math.Cos(tth) * dt;
                ty += vCmd * Math.Sin(tth) * dt;
                tth += wCmd * dt;

                // Noisy dead-reckoning odometry (systematic bias + random noise)
                double vMeas = vCmd + 0.03 * odomNoiseScale + 0.02 * odomNoiseScale * NextGaussian(rng);
                double wMeas = wCmd + 0.04 * odomNoiseScale + 0.025 * odomNoiseScale * NextGaussian(rng);
                ox += vMeas * Math.Cos(oth) * dt;
                oy += vMeas * Math.Sin(oth) * dt;
                oth += wMeas * dt;

                // EKF Prediction Step
                double thPrev = mu[2];
                mu[0] += vMeas * Math.Cos(thPrev) * dt;
                mu[1] += vMeas * Math.Sin(thPrev) * dt;
                mu[2] += wMeas * dt;

                var fMat = new double[,]
                {
                    { 1.0, 0.0, -vMeas * Math.Sin(thPrev) * dt },
                    { 0.0, 1.0,  vMeas * Math.Cos(thPrev) * dt },
                    { 0.0, 0.0,  1.0 }
                };
                double qPos = 0.0025 * odomNoiseScale * odomNoiseScale;
                double qTh = 0.004 * odomNoiseScale * odomNoiseScale;
                cov = MatMul3(MatMul3(fMat, cov), Transpose3(fMat));
                cov[0, 0] += qPos; cov[1, 1] += qPos; cov[2, 2] += qTh;

                // EKF Landmark Range-Bearing Measurement Update (known landmark map / SLAM loop)
                if (k % 2 == 0)
                {
                    for (int m = 0; m < lmX.Length; m++)
                    {
                        double dxT = lmX[m] - tx, dyT = lmY[m] - ty;
                        double rTrue = Math.Sqrt(dxT * dxT + dyT * dyT);
                        if (rTrue > 1.85) continue; // sensor range limit

                        double rMeas = rTrue + 0.025 * NextGaussian(rng);
                        double bMeas = Math.Atan2(dyT, dxT) - tth + 0.02 * NextGaussian(rng);

                        double dxE = lmX[m] - mu[0], dyE = lmY[m] - mu[1];
                        double qDist = Math.Max(1e-4, dxE * dxE + dyE * dyE);
                        double rHat = Math.Sqrt(qDist);
                        double bHat = Math.Atan2(dyE, dxE) - mu[2];

                        double innovR = rMeas - rHat;
                        double innovB = WrapAngle(bMeas - bHat);

                        // 2x3 Jacobian H
                        var h = new double[2, 3]
                        {
                            { -dxE / rHat, -dyE / rHat, 0.0 },
                            {  dyE / qDist, -dxE / qDist, -1.0 }
                        };
                        var rMeasCov = new double[,] { { 0.001, 0.0 }, { 0.0, 0.0008 } };

                        // S = H P H^T + R (2x2)
                        var hp = new double[2, 3];
                        for (int r = 0; r < 2; r++)
                            for (int c = 0; c < 3; c++)
                                for (int j = 0; j < 3; j++) hp[r, c] += h[r, j] * cov[j, c];

                        var sMat = new double[2, 2];
                        for (int r = 0; r < 2; r++)
                            for (int c = 0; c < 2; c++)
                            {
                                double acc = rMeasCov[r, c];
                                for (int j = 0; j < 3; j++) acc += hp[r, j] * h[c, j];
                                sMat[r, c] = acc;
                            }
                        double detS = Math.Max(1e-12, sMat[0, 0] * sMat[1, 1] - sMat[0, 1] * sMat[1, 0]);
                        var sInv = new double[,]
                        {
                            {  sMat[1, 1] / detS, -sMat[0, 1] / detS },
                            { -sMat[1, 0] / detS,  sMat[0, 0] / detS }
                        };

                        // K = P H^T S^-1 (3x2)
                        var kGain = new double[3, 2];
                        for (int r = 0; r < 3; r++)
                            for (int c = 0; c < 2; c++)
                                for (int j = 0; j < 2; j++)
                                {
                                    double pht = 0.0;
                                    for (int l = 0; l < 3; l++) pht += cov[r, l] * h[j, l];
                                    kGain[r, c] += pht * sInv[j, c];
                                }

                        mu[0] += kGain[0, 0] * innovR + kGain[0, 1] * innovB;
                        mu[1] += kGain[1, 0] * innovR + kGain[1, 1] * innovB;
                        mu[2] = WrapAngle(mu[2] + kGain[2, 0] * innovR + kGain[2, 1] * innovB);

                        // P = (I - K H) P
                        var kh = new double[3, 3];
                        for (int r = 0; r < 3; r++)
                            for (int c = 0; c < 3; c++)
                                kh[r, c] = (r == c ? 1.0 : 0.0) - (kGain[r, 0] * h[0, c] + kGain[r, 1] * h[1, c]);
                        cov = MatMul3(kh, cov);
                    }
                }

                trueX[k] = tx; trueY[k] = ty;
                odomX[k] = ox; odomY[k] = oy;
                ekfX[k] = mu[0]; ekfY[k] = mu[1];

                double tr2 = cov[0, 0] + cov[1, 1];
                double d2 = Math.Sqrt(Math.Max(0.0, (cov[0, 0] - cov[1, 1]) * (cov[0, 0] - cov[1, 1]) + 4.0 * cov[0, 1] * cov[0, 1]));
                sigMaj[k] = 3.0 * Math.Sqrt(Math.Max(1e-6, 0.5 * (tr2 + d2)));
                sigMin[k] = 3.0 * Math.Sqrt(Math.Max(1e-6, 0.5 * (tr2 - d2)));

                sumOdom2 += (ox - tx) * (ox - tx) + (oy - ty) * (oy - ty);
                sumEkf2 += (mu[0] - tx) * (mu[0] - tx) + (mu[1] - ty) * (mu[1] - ty);
            }

            double odomRmse = Math.Sqrt(sumOdom2 / n);
            double ekfRmse = Math.Sqrt(sumEkf2 / n);

            return new EkfSlamResult
            {
                TrueX = trueX,
                TrueY = trueY,
                OdomX = odomX,
                OdomY = odomY,
                EkfX = ekfX,
                EkfY = ekfY,
                Sigma3MajorM = sigMaj,
                Sigma3MinorM = sigMin,
                LandmarkX = lmX,
                LandmarkY = lmY,
                OdomAteRmseM = odomRmse,
                EkfAteRmseM = ekfRmse,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "EKF Localization (Known Landmarks, {0} steps, {1} landmarks): Odom Drift ATE={2:F3} m -> EKF ATE={3:F3} m (3σ={4:F3} m)",
                    n, lmX.Length, odomRmse, ekfRmse, sigMaj[n - 1])
            };
        }

        // ==============================================================
        // 5. URDF XML PARSER, DELTA PARALLEL ROBOT & QUADROTOR CONTROL
        // ==============================================================
        public static UrdfModelSummary ParseUrdfXml(string urdfXml)
        {
            if (string.IsNullOrWhiteSpace(urdfXml)) throw new ArgumentException("URDF XML cannot be empty.", "urdfXml");
            var doc = new XmlDocument();
            doc.LoadXml(urdfXml);

            XmlNode robotNode = doc.SelectSingleNode("/robot");
            string robotName = robotNode != null && robotNode.Attributes != null && robotNode.Attributes["name"] != null
                ? robotNode.Attributes["name"].Value : "urdf_robot";

            XmlNodeList links = doc.SelectNodes("/robot/link");
            XmlNodeList joints = doc.SelectNodes("/robot/joint");

            var jNames = new List<string>();
            var jTypes = new List<string>();
            var loDeg = new List<double>();
            var hiDeg = new List<double>();

            if (joints != null)
            {
                for (int i = 0; i < joints.Count; i++)
                {
                    XmlNode jn = joints[i];
                    string nm = jn.Attributes != null && jn.Attributes["name"] != null ? jn.Attributes["name"].Value : ("joint_" + i);
                    string tp = jn.Attributes != null && jn.Attributes["type"] != null ? jn.Attributes["type"].Value : "revolute";
                    double lo = -180.0, hi = 180.0;
                    XmlNode lim = jn.SelectSingleNode("limit");
                    if (lim != null && lim.Attributes != null)
                    {
                        double v;
                        if (lim.Attributes["lower"] != null && double.TryParse(lim.Attributes["lower"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                            lo = v * 180.0 / Math.PI;
                        if (lim.Attributes["upper"] != null && double.TryParse(lim.Attributes["upper"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                            hi = v * 180.0 / Math.PI;
                    }
                    jNames.Add(nm); jTypes.Add(tp); loDeg.Add(lo); hiDeg.Add(hi);
                }
            }

            return new UrdfModelSummary
            {
                RobotName = robotName,
                LinkCount = links != null ? links.Count : 0,
                JointCount = jNames.Count,
                JointNames = jNames.ToArray(),
                JointTypes = jTypes.ToArray(),
                LowerLimitsDeg = loDeg.ToArray(),
                UpperLimitsDeg = hiDeg.ToArray(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "URDF '{0}': {1} links, {2} joints parsed (ROS 2 / MoveIt compatible)",
                    robotName, links != null ? links.Count : 0, jNames.Count)
            };
        }

        public static DeltaRobotResult SolveDeltaParallelIk(
            double x, double y, double z,
            double rBase = 0.20, double rEnd = 0.06, double lBicep = 0.25, double lForearm = 0.55)
        {
            double[] angles = new double[3];
            bool ok = true;
            for (int arm = 0; arm < 3; arm++)
            {
                double phi = arm * 2.0 * Math.PI / 3.0;
                double c = Math.Cos(phi), s = Math.Sin(phi);
                double xr = x * c + y * s;
                double yr = -x * s + y * c;
                double x0 = xr + rEnd - rBase;
                double effL2 = lForearm * lForearm - yr * yr;
                if (effL2 <= 0.0) { ok = false; break; }

                double d = x0 * x0 + z * z + lBicep * lBicep - effL2;
                double aCoeff = 2.0 * lBicep * x0;
                double bCoeff = 2.0 * lBicep * z;
                double rMag = Math.Sqrt(aCoeff * aCoeff + bCoeff * bCoeff);
                if (Math.Abs(d) > rMag) { ok = false; break; }
                // Cosine law angle in arm plane (elbow-out branch)
                double th = Math.Atan2(bCoeff, aCoeff) - Math.Acos(Math.Max(-1.0, Math.Min(1.0, d / Math.Max(1e-9, rMag))));
                angles[arm] = th * 180.0 / Math.PI;
            }

            return new DeltaRobotResult
            {
                Reachable = ok,
                ArmAnglesDeg = angles,
                Summary = ok
                    ? string.Format(CultureInfo.InvariantCulture,
                        "3-DOF Delta Parallel IK ({0:F2},{1:F2},{2:F2})m: θ=[{3:F1}°, {4:F1}°, {5:F1}°]",
                        x, y, z, angles[0], angles[1], angles[2])
                    : "3-DOF Delta Parallel IK: TARGET OUT OF WORKSPACE"
            };
        }

        public static QuadrotorSimResult SimulateQuadrotorHover(double targetZ = 1.5, double targetX = 1.0, double windGustN = 0.6)
        {
            const int n = 300;
            double dt = 0.015;
            const double mass = 1.2, g = 9.81, iyy = 0.014;
            var tVec = new double[n];
            var zArr = new double[n];
            var pitchArr = new double[n];
            var rollArr = new double[n];
            var xArr = new double[n];

            double z = 0.0, vz = 0.0, x = 0.0, vx = 0.0, th = 0.0, q = 0.0;
            double intZ = 0.0;
            double settleT = n * dt;

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                tVec[i] = t;
                zArr[i] = z; xArr[i] = x; pitchArr[i] = th * 180.0 / Math.PI; rollArr[i] = 0.0;

                // Outer position loop -> desired pitch theta_d
                double ex = targetX - x;
                double thDes = Math.Max(-0.35, Math.Min(0.35, 0.35 * ex - 0.32 * vx));
                // Inner attitude PD
                double tauPitch = 0.65 * (thDes - th) - 0.14 * q;
                // Altitude PID
                double ez = targetZ - z;
                intZ += ez * dt;
                double thrust = Math.Max(2.0, Math.Min(26.0, mass * g + 14.0 * ez + 4.5 * intZ - 6.5 * vz));

                double gust = (t >= 2.0 && t <= 2.6) ? windGustN : 0.0;
                double ax = (thrust * Math.Sin(th) + gust) / mass;
                double az = (thrust * Math.Cos(th) - mass * g) / mass;
                double alpha = tauPitch / iyy;

                vx += ax * dt; x += vx * dt;
                vz += az * dt; z = Math.Max(0.0, z + vz * dt);
                q += alpha * dt; th += q * dt;
            }

            for (int i = n - 1; i >= 0; i--)
                if (Math.Abs(targetZ - zArr[i]) > 0.05) { settleT = tVec[Math.Min(n - 1, i + 1)]; break; }

            return new QuadrotorSimResult
            {
                TimeSec = tVec,
                AltitudeZ = zArr,
                PitchDeg = pitchArr,
                RollDeg = rollArr,
                PosX = xArr,
                SettlingTimeSec = settleT,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "6-DOF Quadrotor Cascade Control (Target Z={0:F1}m, X={1:F1}m, Gust={2:F1}N): Settle={3:F2}s | Final=({4:F2},{5:F2})m",
                    targetZ, targetX, windGustN, settleT, xArr[n - 1], zArr[n - 1])
            };
        }

        // ---- Shared Kinematics Helpers (unified with RoboticsLabWorldEngine) ----
        public static double[,] ComputeT06(double[] qDeg, Robot6DofPreset preset)
        {
            DhFrameEntry[] dh = BuildDhTable(qDeg, preset);
            double[,] t = Identity4();
            for (int i = 0; i < dh.Length; i++)
                t = Mul4(t, DhMatrix(dh[i].ThetaDeg * Math.PI / 180.0, dh[i].D_Meters, dh[i].A_Meters, dh[i].AlphaDeg * Math.PI / 180.0));
            return t;
        }

        public static DhFrameEntry[] BuildDhTable(double[] qDeg, Robot6DofPreset preset)
        {
            double[] a, d, alphaRad, thetaOffRad, massKg, minDeg, maxDeg;
            RoboticsLabWorldEngine.GetUnifiedPresetModel(
                preset, out a, out d, out alphaRad, out thetaOffRad, out massKg, out minDeg, out maxDeg);

            var entries = new DhFrameEntry[6];
            double[,] t = Identity4();
            for (int i = 0; i < 6; i++)
            {
                double qRaw = (qDeg != null && i < qDeg.Length && !double.IsNaN(qDeg[i]) && !double.IsInfinity(qDeg[i])) ? qDeg[i] : 0.0;
                double qClamped = Math.Max(minDeg[i], Math.Min(maxDeg[i], qRaw));
                double thTotalDeg = qClamped + thetaOffRad[i] * 180.0 / Math.PI;
                double alphaDeg = alphaRad[i] * 180.0 / Math.PI;
                t = Mul4(t, DhMatrix(thTotalDeg * Math.PI / 180.0, d[i], a[i], alphaRad[i]));
                entries[i] = new DhFrameEntry
                {
                    JointIndex = i + 1,
                    ThetaDeg = thTotalDeg,
                    D_Meters = d[i],
                    A_Meters = a[i],
                    AlphaDeg = alphaDeg,
                    Origin = new Point3DInfo(t[0, 3], t[1, 3], t[2, 3])
                };
            }
            return entries;
        }

        private static double[,] RpyToMatrix(double roll, double pitch, double yaw)
        {
            double cr = Math.Cos(roll), sr = Math.Sin(roll);
            double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
            double cy = Math.Cos(yaw), sy = Math.Sin(yaw);
            return new double[,]
            {
                { cy * cp, cy * sp * sr - sy * cr, cy * sp * cr + sy * sr },
                { sy * cp, sy * sp * sr + cy * cr, sy * sp * cr - cy * sr },
                { -sp,     cp * sr,                cp * cr }
            };
        }

        private static double[] ComputeInverseDynamics2Link(
            double q1, double q2, double dq1, double dq2, double ddq1, double ddq2,
            double l1, double l2, double m1, double m2, double g)
        {
            double c2 = Math.Cos(q2), s2 = Math.Sin(q2);
            double m11 = (m1 + m2) * l1 * l1 + m2 * l2 * l2 + 2.0 * m2 * l1 * l2 * c2;
            double m12 = m2 * l2 * l2 + m2 * l1 * l2 * c2;
            double m22 = m2 * l2 * l2;
            double h = -m2 * l1 * l2 * s2;
            double c1Val = h * (2.0 * dq1 * dq2 + dq2 * dq2);
            double c2Val = -h * dq1 * dq1;
            double g1 = (m1 + m2) * g * l1 * Math.Cos(q1) + m2 * g * l2 * Math.Cos(q1 + q2);
            double g2 = m2 * g * l2 * Math.Cos(q1 + q2);
            return new[]
            {
                m11 * ddq1 + m12 * ddq2 + c1Val + g1,
                m12 * ddq1 + m22 * ddq2 + c2Val + g2
            };
        }

        private static void StepTwoLinkDynamics(
            double[] s, double tau1, double tau2, double extTau1,
            double l1, double l2, double m1, double m2, double g, double dt)
        {
            double q1 = s[0], q2 = s[1], dq1 = s[2], dq2 = s[3];
            double c2 = Math.Cos(q2), s2 = Math.Sin(q2);
            double m11 = (m1 + m2) * l1 * l1 + m2 * l2 * l2 + 2.0 * m2 * l1 * l2 * c2;
            double m12 = m2 * l2 * l2 + m2 * l1 * l2 * c2;
            double m22 = m2 * l2 * l2;
            double h = -m2 * l1 * l2 * s2;
            double c1Val = h * (2.0 * dq1 * dq2 + dq2 * dq2);
            double c2Val = -h * dq1 * dq1;
            double g1 = (m1 + m2) * g * l1 * Math.Cos(q1) + m2 * g * l2 * Math.Cos(q1 + q2);
            double g2 = m2 * g * l2 * Math.Cos(q1 + q2);

            double rhs1 = tau1 + extTau1 - c1Val - g1;
            double rhs2 = tau2 - c2Val - g2;
            double det = Math.Max(1e-6, m11 * m22 - m12 * m12);
            double ddq1 = (m22 * rhs1 - m12 * rhs2) / det;
            double ddq2 = (-m12 * rhs1 + m11 * rhs2) / det;

            s[2] += ddq1 * dt;
            s[3] += ddq2 * dt;
            s[0] += s[2] * dt;
            s[1] += s[3] * dt;
        }

        private static double PointToSegmentDist3D(Point3DInfo p, Point3DInfo a, Point3DInfo b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
            double len2 = dx * dx + dy * dy + dz * dz;
            if (len2 < 1e-12) return Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y) + (p.Z - a.Z) * (p.Z - a.Z));
            double t = Math.Max(0.0, Math.Min(1.0, ((p.X - a.X) * dx + (p.Y - a.Y) * dy + (p.Z - a.Z) * dz) / len2));
            double nx = a.X + t * dx, ny = a.Y + t * dy, nz = a.Z + t * dz;
            return Math.Sqrt((p.X - nx) * (p.X - nx) + (p.Y - ny) * (p.Y - ny) + (p.Z - nz) * (p.Z - nz));
        }

        private static bool IsSegmentClear(double x1, double y1, double x2, double y2, SpatialObstacle[] obs, double margin)
        {
            if (obs == null) return true;
            double dx = x2 - x1, dy = y2 - y1;
            double len2 = dx * dx + dy * dy;
            for (int o = 0; o < obs.Length; o++)
            {
                double t = len2 > 1e-12 ? Math.Max(0.0, Math.Min(1.0, ((obs[o].X - x1) * dx + (obs[o].Y - y1) * dy) / len2)) : 0.0;
                double cx = x1 + t * dx, cy = y1 + t * dy;
                double d = Math.Sqrt((obs[o].X - cx) * (obs[o].X - cx) + (obs[o].Y - cy) * (obs[o].Y - cy));
                if (d <= obs[o].Radius + margin) return false;
            }
            return true;
        }

        private static int ClampIdx(int idx, int n) { return idx < 0 ? 0 : (idx >= n ? n - 1 : idx); }

        private static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= 2.0 * Math.PI;
            while (a < -Math.PI) a += 2.0 * Math.PI;
            return a;
        }

        private static double[,] Identity4()
        {
            var m = new double[4, 4];
            for (int i = 0; i < 4; i++) m[i, i] = 1.0;
            return m;
        }

        private static double[,] DhMatrix(double theta, double d, double a, double alpha)
        {
            double ct = Math.Cos(theta), st = Math.Sin(theta);
            double ca = Math.Cos(alpha), sa = Math.Sin(alpha);
            return new double[,]
            {
                { ct, -st * ca,  st * sa, a * ct },
                { st,  ct * ca, -ct * sa, a * st },
                { 0.0, sa,       ca,      d      },
                { 0.0, 0.0,      0.0,     1.0    }
            };
        }

        private static double[,] Mul4(double[,] a, double[,] b)
        {
            var c = new double[4, 4];
            for (int r = 0; r < 4; r++)
                for (int k = 0; k < 4; k++)
                    for (int col = 0; col < 4; col++) c[r, col] += a[r, k] * b[k, col];
            return c;
        }

        private static double[] SolveNxN(double[,] a, double[] b, int n)
        {
            var m = new double[n, n + 1];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++) m[r, c] = a[r, c];
                m[r, n] = b[r];
            }
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                for (int r = col + 1; r < n; r++)
                    if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col])) piv = r;
                for (int c = col; c <= n; c++) { double t = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = t; }
                double diag = Math.Abs(m[col, col]) < 1e-12 ? 1e-12 : m[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    double f = m[r, col] / diag;
                    for (int c = col; c <= n; c++) m[r, c] -= f * m[col, c];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double s = m[r, n];
                for (int c = r + 1; c < n; c++) s -= m[r, c] * x[c];
                x[r] = s / (Math.Abs(m[r, r]) < 1e-12 ? 1e-12 : m[r, r]);
            }
            return x;
        }

        private static double[,] MatMul3(double[,] a, double[,] b)
        {
            var c = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int k = 0; k < 3; k++)
                    for (int col = 0; col < 3; col++) c[r, col] += a[r, k] * b[k, col];
            return c;
        }

        private static double[,] Transpose3(double[,] a)
        {
            var t = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++) t[c, r] = a[r, c];
            return t;
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
