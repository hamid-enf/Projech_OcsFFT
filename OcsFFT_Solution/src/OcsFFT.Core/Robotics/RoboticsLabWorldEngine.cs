// =====================================================================
// ENF OcsFFT — Core / Robotics / RoboticsLabWorldEngine.cs
// ---------------------------------------------------------------------
// World-Class IEEE RAS & ISO 10218 / ISO TS 15066 Robotics Simulation:
//   1. 2D Planar Yoshikawa Manipulability Ellipsoid & Singularity Metrics
//   2. 3D 6-DOF Articulated Manipulator (UR5e / KUKA KR6 / Desktop Cobot
//      Standard D-H Parameters + Radian-Scaled DLS Numerical IK)
//   3. Gravity Joint Torques (N·m) & Link-Environment Collision Clearance
//   4. 3D Pick-and-Place Waypoint Cycle Generator (Gripper + TCP Trail)
//   5. AR/VR Spatial Digital Twin: 360-deg LiDAR Raycaster, AR Fiducials
//      & ISO/TS 15066 Speed/Separation Safety Monitoring
//   6. Differential-Drive Mobile Robot & Coulter Pure-Pursuit Path Tracker
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Robotics
{
    public enum Robot6DofPreset
    {
        Ur5eCobot = 0,
        KukaKr6 = 1,
        DesktopArm = 2
    }

    public sealed class Point3DInfo
    {
        public double X;
        public double Y;
        public double Z;
        public Point3DInfo() { }
        public Point3DInfo(double x, double y, double z) { X = x; Y = y; Z = z; }
    }

    public sealed class PlanarManipulabilityResult
    {
        public double YoshikawaIndex;
        public double MajorAxis;
        public double MinorAxis;
        public double MajorAngleRad;
        public double ConditionNumber;
        public bool IsSingular;
    }

    public sealed class Arm6DofChainResult
    {
        public Point3DInfo[] JointPositions = new Point3DInfo[7];
        public double[] JointAnglesDeg = new double[6];
        public double[] JointTorquesNm = new double[6];
        public Point3DInfo TcpPos = new Point3DInfo();
        public Point3DInfo TcpAxisX = new Point3DInfo(1, 0, 0);
        public Point3DInfo TcpAxisY = new Point3DInfo(0, 1, 0);
        public Point3DInfo TcpAxisZ = new Point3DInfo(0, 0, 1);
        public bool IkConverged;
        public double IkErrorMeters;
        public double MinCollisionClearanceM = 9.99;
        public int CollidingLinkIndex = -1;
    }

    public sealed class SpatialObstacle
    {
        public string Label = "Obstacle";
        public double X;
        public double Y;
        public double Z;
        public double Radius = 0.14;
        public bool IsHumanOperator;
    }

    public sealed class ArFiducialTag
    {
        public int Id;
        public string Label = "";
        public double X;
        public double Y;
        public double Z;
        public double DistanceToTcp;
    }

    public enum IsoSafetyZoneKind
    {
        SafeGreen = 0,
        ReducedSpeedYellow = 1,
        EmergencyStopRed = 2
    }

    public sealed class SpatialLidarSafetyResult
    {
        public double[] RayAnglesDeg = new double[0];
        public double[] RangesM = new double[0];
        public double[] HitX = new double[0];
        public double[] HitY = new double[0];
        public bool[] HasHit = new bool[0];
        public double MinObstacleDistM;
        public double ContactForceN;
        public double KineticEnergyJ;
        public IsoSafetyZoneKind SafetyZone;
        public ArFiducialTag[] ArTags = new ArFiducialTag[0];
        public string Summary = "";
    }

    public sealed class PickPlaceKeyframe
    {
        public double[] JointsDeg = new double[6];
        public bool GripperClosed;
        public bool CarryingWorkpiece;
        public bool IkFailed;
        public string FailureReason = "";
        public string PhaseLabel = "";
    }

    public sealed class MobilePathResult
    {
        public double[] TimeSec = new double[0];
        public double[] RobotX = new double[0];
        public double[] RobotY = new double[0];
        public double[] RobotThetaRad = new double[0];
        public double[] CrossTrackErrM = new double[0];
        public double MeanCrossTrackErrM;
        public double FinalGoalDistM;
        public double MinObstacleClearanceM = 9.99;
        public string Summary = "";
    }

    public sealed class Manipulability6DofResult
    {
        public double YoshikawaIndex;
        public double SigmaMin;
        public double SigmaMax;
        public double ConditionNumber;
        public bool IsNearSingular;
    }

    public sealed class QuinticTrajectoryFrame
    {
        public double TimeSec;
        public double[] JointsDeg = new double[6];
        public double[] VelDegPerSec = new double[6];
        public double[] AccDegPerSec2 = new double[6];
        public double MaxTorqueNm;
    }

    public static class RoboticsLabWorldEngine
    {
        // ==============================================================
        // 1. 2D PLANAR YOSHIKAWA MANIPULABILITY ELLIPSOID
        // ==============================================================
        public static PlanarManipulabilityResult ComputePlanarManipulability(double l1, double l2, double th1, double th2)
        {
            double[,] j = KinematicsEngine2Link.Jacobian(l1, l2, th1, th2);
            double a00 = j[0, 0] * j[0, 0] + j[0, 1] * j[0, 1];
            double a01 = j[0, 0] * j[1, 0] + j[0, 1] * j[1, 1];
            double a11 = j[1, 0] * j[1, 0] + j[1, 1] * j[1, 1];

            double trace = a00 + a11;
            double diff = a00 - a11;
            double disc = Math.Sqrt(Math.Max(0.0, diff * diff + 4.0 * a01 * a01));
            double lam1 = Math.Max(0.0, 0.5 * (trace + disc));
            double lam2 = Math.Max(0.0, 0.5 * (trace - disc));
            double s1 = Math.Sqrt(lam1);
            double s2 = Math.Sqrt(lam2);
            double angle = 0.5 * Math.Atan2(2.0 * a01, diff);
            double yosh = Math.Abs(KinematicsEngine2Link.JacobianDet(l1, l2, th2));
            double scaleEps = 1e-3 * Math.Max(1e-6, Math.Abs(l1 * l2));

            return new PlanarManipulabilityResult
            {
                YoshikawaIndex = yosh,
                MajorAxis = s1,
                MinorAxis = s2,
                MajorAngleRad = angle,
                ConditionNumber = s2 > 1e-6 ? s1 / s2 : 999.0,
                IsSingular = KinematicsEngine2Link.IsSingular(j, scaleEps)
            };
        }

        // ==============================================================
        // 2. 3D 6-DOF ARTICULATED MANIPULATOR (UNIFIED STANDARD D-H + DLS IK)
        // ==============================================================
        public static void GetUnifiedPresetModel(
            Robot6DofPreset preset,
            out double[] aLen,
            out double[] dOff,
            out double[] alphaRad,
            out double[] thetaOffsetRad,
            out double[] linkMassKg,
            out double[] minJointDeg,
            out double[] maxJointDeg)
        {
            alphaRad = new[] { Math.PI * 0.5, 0.0, 0.0, Math.PI * 0.5, -Math.PI * 0.5, 0.0 };
            thetaOffsetRad = new[] { 0.0, Math.PI * 0.5, 0.0, -Math.PI * 0.5, 0.0, 0.0 };
            minJointDeg = new[] { -170.0, -120.0, -140.0, -170.0, -170.0, -170.0 };
            maxJointDeg = new[] { 170.0, 120.0, 140.0, 170.0, 170.0, 170.0 };

            if (preset == Robot6DofPreset.KukaKr6)
            {
                aLen = new[] { 0.025, 0.455, 0.420, 0.0, 0.0, 0.0 };
                dOff = new[] { 0.400, 0.0,   0.0,   0.14, 0.11, 0.095 };
                linkMassKg = new[] { 6.5, 5.5, 4.2, 2.0, 1.4, 0.8 };
            }
            else if (preset == Robot6DofPreset.DesktopArm)
            {
                aLen = new[] { 0.0, 0.28, 0.24, 0.0, 0.0, 0.0 };
                dOff = new[] { 0.18, 0.0, 0.0, 0.09, 0.075, 0.065 };
                linkMassKg = new[] { 2.0, 1.8, 1.4, 0.7, 0.5, 0.3 };
            }
            else
            {
                // UR5e Collaborative Robot (meters, kg)
                aLen = new[] { 0.0, 0.425, 0.392, 0.0, 0.0, 0.0 };
                dOff = new[] { 0.240, 0.0, 0.0, 0.133, 0.100, 0.095 };
                linkMassKg = new[] { 3.7, 8.4, 2.3, 1.2, 1.2, 0.5 };
            }
        }

        public static Arm6DofChainResult Compute6DofFk(double[] jointsDeg, Robot6DofPreset preset = Robot6DofPreset.Ur5eCobot, double payloadKg = 1.5)
        {
            double[] aLen, dOff, alpha, thetaOffset, linkMassKg, minDeg, maxDeg;
            GetUnifiedPresetModel(preset, out aLen, out dOff, out alpha, out thetaOffset, out linkMassKg, out minDeg, out maxDeg);

            var q = new double[6];
            if (jointsDeg != null)
            {
                for (int i = 0; i < Math.Min(6, jointsDeg.Length); i++)
                {
                    double v = double.IsNaN(jointsDeg[i]) || double.IsInfinity(jointsDeg[i]) ? 0.0 : jointsDeg[i];
                    q[i] = Math.Max(minDeg[i], Math.Min(maxDeg[i], v));
                }
            }

            double[,] t = Identity4();
            var res = new Arm6DofChainResult();
            Array.Copy(q, res.JointAnglesDeg, 6);
            res.JointPositions[0] = new Point3DInfo(0.0, 0.0, 0.0);

            var jointAxesZ = new Point3DInfo[6];
            for (int i = 0; i < 6; i++)
            {
                jointAxesZ[i] = new Point3DInfo(t[0, 2], t[1, 2], t[2, 2]);
                double th = q[i] * Math.PI / 180.0 + thetaOffset[i];
                double[,] ti = DhMatrix(th, dOff[i], aLen[i], alpha[i]);
                t = Mul4(t, ti);
                res.JointPositions[i + 1] = new Point3DInfo(t[0, 3], t[1, 3], t[2, 3]);
            }

            res.TcpPos = res.JointPositions[6];
            res.TcpAxisX = new Point3DInfo(t[0, 0], t[1, 0], t[2, 0]);
            res.TcpAxisY = new Point3DInfo(t[0, 1], t[1, 1], t[2, 1]);
            res.TcpAxisZ = new Point3DInfo(t[0, 2], t[1, 2], t[2, 2]);
            res.IkConverged = true;
            res.IkErrorMeters = 0.0;

            // Static gravity compensation torque: tau_i = sum_{k>=i} (r_{i->k} x F_g,k) . z_i
            const double g = 9.81;
            for (int i = 0; i < 6; i++)
            {
                double tau = 0.0;
                Point3DInfo pi = res.JointPositions[i];
                Point3DInfo zi = jointAxesZ[i];
                for (int k = i; k < 6; k++)
                {
                    double mk = linkMassKg[k] + (k == 5 ? Math.Max(0.0, payloadKg) : 0.0);
                    Point3DInfo com = new Point3DInfo(
                        0.5 * (res.JointPositions[k].X + res.JointPositions[k + 1].X),
                        0.5 * (res.JointPositions[k].Y + res.JointPositions[k + 1].Y),
                        0.5 * (res.JointPositions[k].Z + res.JointPositions[k + 1].Z));
                    double rx = com.X - pi.X;
                    double ry = com.Y - pi.Y;
                    double fz = -mk * g;
                    // r x (0, 0, fz) = (ry * fz, -rx * fz, 0)
                    double mx = ry * fz;
                    double my = -rx * fz;
                    tau += mx * zi.X + my * zi.Y;
                }
                res.JointTorquesNm[i] = Math.Abs(tau);
            }
            return res;
        }

        public static Arm6DofChainResult Solve6DofPositionIk(
            double targetX, double targetY, double targetZ, double[] seedDeg,
            Robot6DofPreset preset = Robot6DofPreset.Ur5eCobot, double payloadKg = 1.5)
        {
            Arm6DofChainResult best = Solve6DofPositionIkSingle(targetX, targetY, targetZ, seedDeg, preset, payloadKg);
            if (best.IkErrorMeters < 0.020) return best;

            double yawDeg = Math.Atan2(targetY, targetX) * 180.0 / Math.PI;
            double oppYawDeg = yawDeg <= 0.0 ? yawDeg + 180.0 : yawDeg - 180.0;
            double[][] altSeeds =
            {
                new[] { yawDeg, -45.0, -95.0, 0.0, 45.0, 0.0 },
                new[] { yawDeg, -65.0, 95.0, 0.0, 45.0, 0.0 },
                new[] { oppYawDeg, 45.0, 95.0, 0.0, 45.0, 0.0 }
            };
            for (int i = 0; i < altSeeds.Length; i++)
            {
                Arm6DofChainResult cand = Solve6DofPositionIkSingle(targetX, targetY, targetZ, altSeeds[i], preset, payloadKg);
                if (cand.IkErrorMeters < best.IkErrorMeters)
                {
                    best = cand;
                    if (best.IkErrorMeters < 0.005) break;
                }
            }
            return best;
        }

        private static Arm6DofChainResult Solve6DofPositionIkSingle(
            double targetX, double targetY, double targetZ, double[] seedDeg,
            Robot6DofPreset preset, double payloadKg)
        {
            double[] aLenU, dOffU, alphaU, thetaOffU, massU, minDeg, maxDeg;
            GetUnifiedPresetModel(preset, out aLenU, out dOffU, out alphaU, out thetaOffU, out massU, out minDeg, out maxDeg);

            var q = new double[6];
            if (seedDeg != null)
            {
                for (int i = 0; i < Math.Min(6, seedDeg.Length); i++)
                {
                    double vSeed = double.IsNaN(seedDeg[i]) || double.IsInfinity(seedDeg[i]) ? 0.0 : seedDeg[i];
                    q[i] = Math.Max(minDeg[i], Math.Min(maxDeg[i], vSeed));
                }
            }

            const double epsDeg = 0.25;
            const double damping = 0.03;

            for (int iter = 0; iter < 85; iter++)
            {
                Arm6DofChainResult cur = Compute6DofFk(q, preset, payloadKg);
                double ex = targetX - cur.TcpPos.X;
                double ey = targetY - cur.TcpPos.Y;
                double ez = targetZ - cur.TcpPos.Z;
                double err = Math.Sqrt(ex * ex + ey * ey + ez * ez);
                if (err < 0.002)
                {
                    cur.IkConverged = true;
                    cur.IkErrorMeters = err;
                    return cur;
                }

                // 3x6 positional Jacobian in meters/radian (clamped at joint limits)
                var jac = new double[3, 6];
                for (int j = 0; j < 6; j++)
                {
                    double orig = q[j];
                    double qpVal = Math.Min(maxDeg[j], orig + epsDeg);
                    double qmVal = Math.Max(minDeg[j], orig - epsDeg);
                    q[j] = qpVal;
                    Point3DInfo pPlus = Compute6DofFk(q, preset, payloadKg).TcpPos;
                    q[j] = qmVal;
                    Point3DInfo pMinus = Compute6DofFk(q, preset, payloadKg).TcpPos;
                    q[j] = orig;
                    double dRad = Math.Max(1e-6, (qpVal - qmVal) * Math.PI / 180.0);
                    double inv = 1.0 / dRad;
                    jac[0, j] = (pPlus.X - pMinus.X) * inv;
                    jac[1, j] = (pPlus.Y - pMinus.Y) * inv;
                    jac[2, j] = (pPlus.Z - pMinus.Z) * inv;
                }

                var jjt = new double[3, 3];
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        double acc = 0.0;
                        for (int k = 0; k < 6; k++) acc += jac[r, k] * jac[c, k];
                        jjt[r, c] = acc + (r == c ? damping * damping : 0.0);
                    }
                double[] v = Solve3x3(jjt, new[] { ex, ey, ez });
                for (int j = 0; j < 6; j++)
                {
                    double dqRad = jac[0, j] * v[0] + jac[1, j] * v[1] + jac[2, j] * v[2];
                    double dqDeg = Math.Max(-18.0, Math.Min(18.0, dqRad * 180.0 / Math.PI));
                    q[j] = Math.Max(minDeg[j], Math.Min(maxDeg[j], q[j] + dqDeg * 0.85));
                }
            }

            Arm6DofChainResult finalRes = Compute6DofFk(q, preset, payloadKg);
            double fx = targetX - finalRes.TcpPos.X;
            double fy = targetY - finalRes.TcpPos.Y;
            double fz = targetZ - finalRes.TcpPos.Z;
            finalRes.IkErrorMeters = Math.Sqrt(fx * fx + fy * fy + fz * fz);
            finalRes.IkConverged = finalRes.IkErrorMeters < 0.025;
            return finalRes;
        }

        public static void CheckRobotEnvironmentCollision(Arm6DofChainResult chain, SpatialObstacle[] obstacles, double linkRadiusM = 0.045)
        {
            if (chain == null) return;
            double minClearance = 9.99;
            int hitLink = -1;

            if (obstacles != null)
            {
                // Check all 6 links (base->J1 .. J5->TCP) against obstacle vertical cylinder extents [0, max(0.05, ob.Z)]
                for (int l = 0; l < 6; l++)
                {
                    Point3DInfo a = chain.JointPositions[l];
                    Point3DInfo b = chain.JointPositions[l + 1];
                    for (int o = 0; o < obstacles.Length; o++)
                    {
                        SpatialObstacle ob = obstacles[o];
                        double d = SegmentToVerticalCylinderDist3D(a, b, ob.X, ob.Y, 0.0, Math.Max(0.08, ob.Z), ob.Radius) - linkRadiusM;
                        if (d < minClearance)
                        {
                            minClearance = d;
                            if (d < 0.02) hitLink = l;
                        }
                    }
                }
            }
            // Self-collision check between non-adjacent links (|i - j| >= 2)
            for (int i = 0; i < 6; i++)
            {
                for (int j = i + 2; j < 6; j++)
                {
                    double ds = SegToSegDist3D(chain.JointPositions[i], chain.JointPositions[i + 1],
                                               chain.JointPositions[j], chain.JointPositions[j + 1]) - 2.0 * linkRadiusM;
                    if (ds < minClearance)
                    {
                        minClearance = ds;
                        if (ds < 0.01) hitLink = j;
                    }
                }
            }
            chain.MinCollisionClearanceM = minClearance;
            chain.CollidingLinkIndex = hitLink;
        }

        public static PickPlaceKeyframe[] BuildPickAndPlaceCycle(
            double[] startJointsDeg, Robot6DofPreset preset,
            Point3DInfo pickPos, Point3DInfo placePos)
        {
            var list = new List<PickPlaceKeyframe>();
            Point3DInfo[] waypoints =
            {
                new Point3DInfo(pickPos.X, pickPos.Y, pickPos.Z + 0.22),
                pickPos,
                pickPos,
                new Point3DInfo(pickPos.X, pickPos.Y, pickPos.Z + 0.26),
                new Point3DInfo(0.5 * (pickPos.X + placePos.X), 0.5 * (pickPos.Y + placePos.Y), Math.Max(pickPos.Z, placePos.Z) + 0.34),
                new Point3DInfo(placePos.X, placePos.Y, placePos.Z + 0.24),
                placePos,
                placePos,
                new Point3DInfo(placePos.X, placePos.Y, placePos.Z + 0.22)
            };
            bool[] gripState = { false, false, true, true, true, true, true, false, false };
            bool[] carryState = { false, false, true, true, true, true, true, false, false };
            string[] labels =
            {
                "Approach Pick", "Descend Pick", "Grasp Part", "Lift Part",
                "Transit Arc", "Approach Place", "Descend Place", "Release Part", "Retract"
            };

            double[] curQ = new double[6];
            if (startJointsDeg != null) Array.Copy(startJointsDeg, curQ, Math.Min(6, startJointsDeg.Length));

            for (int w = 0; w < waypoints.Length; w++)
            {
                Arm6DofChainResult sol = Solve6DofPositionIk(waypoints[w].X, waypoints[w].Y, waypoints[w].Z, curQ, preset);
                if (!sol.IkConverged || sol.IkErrorMeters >= 0.025)
                {
                    list.Add(new PickPlaceKeyframe
                    {
                        JointsDeg = (double[])curQ.Clone(),
                        GripperClosed = false,
                        CarryingWorkpiece = false,
                        IkFailed = true,
                        FailureReason = string.Format(CultureInfo.InvariantCulture,
                            "Halted at waypoint '{0}' (#{1}): IK failed (err={2:F3} m).", labels[w], w + 1, sol.IkErrorMeters),
                        PhaseLabel = "IK FAILED: " + labels[w]
                    });
                    return list.ToArray();
                }
                int subSteps = 6;
                for (int s = 1; s <= subSteps; s++)
                {
                    double alpha = (double)s / subSteps;
                    var qInterp = new double[6];
                    for (int j = 0; j < 6; j++)
                        qInterp[j] = curQ[j] + alpha * (sol.JointAnglesDeg[j] - curQ[j]);
                    list.Add(new PickPlaceKeyframe
                    {
                        JointsDeg = qInterp,
                        GripperClosed = gripState[w],
                        CarryingWorkpiece = carryState[w],
                        PhaseLabel = labels[w]
                    });
                }
                curQ = sol.JointAnglesDeg;
            }
            return list.ToArray();
        }

        // ==============================================================
        // 3. AR / VR SPATIAL TWIN, 360-DEG LIDAR & ISO/TS 15066 SAFETY
        // ==============================================================
        public static SpatialLidarSafetyResult AnalyzeSpatialArena(
            Point3DInfo tcpPos,
            SpatialObstacle[] obstacles,
            double sensorOriginX,
            double sensorOriginY,
            double maxRangeM,
            int rayCount,
            double tcpSpeedMps,
            double payloadKg)
        {
            if (rayCount < 16) rayCount = 72;
            if (maxRangeM < 0.5) maxRangeM = 2.5;
            if (obstacles == null) obstacles = new SpatialObstacle[0];

            var angles = new double[rayCount];
            var ranges = new double[rayCount];
            var hitX = new double[rayCount];
            var hitY = new double[rayCount];
            var hasHit = new bool[rayCount];

            for (int r = 0; r < rayCount; r++)
            {
                double deg = 360.0 * r / rayCount;
                angles[r] = deg;
                double rad = deg * Math.PI / 180.0;
                double dx = Math.Cos(rad), dy = Math.Sin(rad);
                double bestT = maxRangeM;
                bool hit = false;

                for (int o = 0; o < obstacles.Length; o++)
                {
                    SpatialObstacle ob = obstacles[o];
                    double ocx = sensorOriginX - ob.X;
                    double ocy = sensorOriginY - ob.Y;
                    double b = ocx * dx + ocy * dy;
                    double c = ocx * ocx + ocy * ocy - ob.Radius * ob.Radius;
                    double disc = b * b - c;
                    if (disc >= 0.0)
                    {
                        double t = -b - Math.Sqrt(disc);
                        if (t > 0.02 && t < bestT)
                        {
                            bestT = t;
                            hit = true;
                        }
                    }
                }
                ranges[r] = bestT;
                hitX[r] = sensorOriginX + bestT * dx;
                hitY[r] = sensorOriginY + bestT * dy;
                hasHit[r] = hit;
            }

            double minDist = 9.99;
            for (int o = 0; o < obstacles.Length; o++)
            {
                SpatialObstacle ob = obstacles[o];
                double ddx = tcpPos.X - ob.X;
                double ddy = tcpPos.Y - ob.Y;
                double ddz = tcpPos.Z - ob.Z;
                double dist = Math.Max(0.0, Math.Sqrt(ddx * ddx + ddy * ddy + ddz * ddz) - ob.Radius);
                if (dist < minDist) minDist = dist;
            }

            // Illustrative SSM/PFL educational model: incorporate stopping distance margin s_stop = v*t_react + v^2/(2*a_max)
            double vSafe = Math.Max(0.0, tcpSpeedMps);
            double stopDistM = vSafe * 0.12 + (vSafe * vSafe) / (2.0 * 4.0) + 0.08;
            double redThresh = 0.22 + stopDistM;
            double yellowThresh = redThresh + 0.35;

            IsoSafetyZoneKind zone = minDist < redThresh
                ? IsoSafetyZoneKind.EmergencyStopRed
                : (minDist < yellowThresh ? IsoSafetyZoneKind.ReducedSpeedYellow : IsoSafetyZoneKind.SafeGreen);

            double effMassKg = 2.5 + Math.Max(0.0, payloadKg);
            double vEff = zone == IsoSafetyZoneKind.EmergencyStopRed ? 0.0
                : (zone == IsoSafetyZoneKind.ReducedSpeedYellow ? vSafe * 0.35 : vSafe);
            double kineticJ = 0.5 * effMassKg * vEff * vEff;
            double contactForceN = vEff * Math.Sqrt(effMassKg * 35000.0);

            var tags = new[]
            {
                new ArFiducialTag { Id = 101, Label = "Tag#101 Base Frame", X = 0.0, Y = 0.0, Z = 0.02 },
                new ArFiducialTag { Id = 204, Label = "Tag#204 Conveyor Pick", X = 0.45, Y = -0.32, Z = 0.16 },
                new ArFiducialTag { Id = 308, Label = "Tag#308 Assembly Place", X = 0.42, Y = 0.32, Z = 0.16 }
            };
            for (int i = 0; i < tags.Length; i++)
            {
                double tx = tcpPos.X - tags[i].X;
                double ty = tcpPos.Y - tags[i].Y;
                double tz = tcpPos.Z - tags[i].Z;
                tags[i].DistanceToTcp = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            }

            string summary = string.Format(CultureInfo.InvariantCulture,
                "[Illustrative / Non-Safety-Rated] Zone: {0} | Min Sep={1:F3} m (StopThresh={2:F2} m)\r\n" +
                "Eff. Speed={3:F2} m/s | KE={4:F2} J | Illustrative Contact Force={5:F1} N\r\n" +
                "2D Planar LiDAR (rendered in 3D): {6} rays ({7} obstacle hits) | AR Tags: {8}",
                zone, minDist, redThresh, vEff, kineticJ, contactForceN,
                rayCount, CountTrue(hasHit), tags.Length);

            return new SpatialLidarSafetyResult
            {
                RayAnglesDeg = angles,
                RangesM = ranges,
                HitX = hitX,
                HitY = hitY,
                HasHit = hasHit,
                MinObstacleDistM = minDist,
                ContactForceN = contactForceN,
                KineticEnergyJ = kineticJ,
                SafetyZone = zone,
                ArTags = tags,
                Summary = summary
            };
        }

        // ==============================================================
        // 4. DIFFERENTIAL-DRIVE MOBILE ROBOT & COULTER PURE-PURSUIT
        // ==============================================================
        public static MobilePathResult SimulateDifferentialDrive(
            double[] wx, double[] wy, double lookaheadM, double speedMps, double dt)
        {
            if (wx == null || wy == null || wx.Length < 2 || wx.Length != wy.Length)
                throw new ArgumentException("Need >=2 matching waypoints.");
            if (double.IsNaN(lookaheadM) || double.IsInfinity(lookaheadM) || lookaheadM <= 0.0)
                throw new ArgumentOutOfRangeException("lookaheadM", "Lookahead must be finite and > 0.");
            if (double.IsNaN(speedMps) || double.IsInfinity(speedMps) || speedMps <= 0.0)
                throw new ArgumentOutOfRangeException("speedMps", "Speed must be finite and > 0.");
            if (double.IsNaN(dt) || double.IsInfinity(dt) || dt <= 0.0)
                throw new ArgumentOutOfRangeException("dt", "Time step dt must be finite and > 0.");

            double rx = wx[0], ry = wy[0];
            double th = Math.Atan2(wy[1] - wy[0], wx[1] - wx[0]);
            int maxSteps = 500;
            int segIdx = 0;

            var tList = new List<double>();
            var xList = new List<double>();
            var yList = new List<double>();
            var thList = new List<double>();
            var cteList = new List<double>();

            double gx = wx[wx.Length - 1], gy = wy[wy.Length - 1];
            double sumErr = 0.0;
            bool reachedGoal = false;

            for (int step = 0; step < maxSteps; step++)
            {
                tList.Add(step * dt);
                xList.Add(rx);
                yList.Add(ry);
                thList.Add(th);

                double minSegDist = double.PositiveInfinity;
                for (int s = 0; s < wx.Length - 1; s++)
                {
                    double d = PointToSegDist(rx, ry, wx[s], wy[s], wx[s + 1], wy[s + 1]);
                    if (d < minSegDist) minSegDist = d;
                }
                cteList.Add(minSegDist);
                sumErr += minSegDist;

                double goalDist = Math.Sqrt((gx - rx) * (gx - rx) + (gy - ry) * (gy - ry));
                if (goalDist < 0.08 && step > 10) { reachedGoal = true; break; }

                while (segIdx < wx.Length - 2)
                {
                    double dNext = Math.Sqrt((wx[segIdx + 1] - rx) * (wx[segIdx + 1] - rx) + (wy[segIdx + 1] - ry) * (wy[segIdx + 1] - ry));
                    if (dNext < lookaheadM * 0.85) segIdx++;
                    else break;
                }

                // Circle-line intersection along active segments
                double tx = gx, ty = gy;
                bool found = false;
                if (goalDist <= lookaheadM)
                {
                    tx = gx; ty = gy; found = true;
                }
                else
                {
                    for (int s = segIdx; s < wx.Length - 1; s++)
                    {
                        double dx = wx[s + 1] - wx[s], dy = wy[s + 1] - wy[s];
                        double fx = wx[s] - rx, fy = wy[s] - ry;
                        double a = dx * dx + dy * dy;
                        double b = 2.0 * (fx * dx + fy * dy);
                        double c = fx * fx + fy * fy - lookaheadM * lookaheadM;
                        double disc = b * b - 4.0 * a * c;
                        if (disc >= 0.0 && a > 1e-12)
                        {
                            double sd = Math.Sqrt(disc);
                            double t2 = (-b + sd) / (2.0 * a);
                            double t1 = (-b - sd) / (2.0 * a);
                            if (t2 >= 0.0 && t2 <= 1.0)
                            {
                                tx = wx[s] + t2 * dx; ty = wy[s] + t2 * dy;
                                found = true; break;
                            }
                            if (t1 >= 0.0 && t1 <= 1.0)
                            {
                                tx = wx[s] + t1 * dx; ty = wy[s] + t1 * dy;
                                found = true; break;
                            }
                        }
                    }
                    if (!found)
                    {
                        int nextIdx = Math.Min(segIdx + 1, wx.Length - 1);
                        tx = wx[nextIdx]; ty = wy[nextIdx];
                    }
                }

                double distToTarget = Math.Max(0.05, Math.Sqrt((tx - rx) * (tx - rx) + (ty - ry) * (ty - ry)));
                double alpha = WrapAngle(Math.Atan2(ty - ry, tx - rx) - th);
                double curvature = (2.0 * Math.Sin(alpha)) / distToTarget;
                double vStep = goalDist < lookaheadM ? speedMps * Math.Max(0.25, goalDist / lookaheadM) : speedMps;
                double omega = Math.Max(-3.5, Math.Min(3.5, vStep * curvature));

                rx += vStep * Math.Cos(th) * dt;
                ry += vStep * Math.Sin(th) * dt;
                th = WrapAngle(th + omega * dt);
            }

            double finalDist = Math.Sqrt((gx - rx) * (gx - rx) + (gy - ry) * (gy - ry));
            double meanCte = sumErr / Math.Max(1, cteList.Count);
            string summary = string.Format(CultureInfo.InvariantCulture,
                "Differential Drive Pure-Pursuit (v={0:F2} m/s, Ld={1:F2} m, {2} steps, {3})\r\n" +
                "Mean Cross-Track Error = {4:F3} m | Final Goal Error = {5:F3} m",
                speedMps, lookaheadM, tList.Count, reachedGoal ? "GOAL REACHED" : "NOT REACHED", meanCte, finalDist);

            return new MobilePathResult
            {
                TimeSec = tList.ToArray(),
                RobotX = xList.ToArray(),
                RobotY = yList.ToArray(),
                RobotThetaRad = thList.ToArray(),
                CrossTrackErrM = cteList.ToArray(),
                MeanCrossTrackErrM = meanCte,
                FinalGoalDistM = finalDist,
                Summary = summary
            };
        }

        /// <summary>6-DOF translational Jacobian Yoshikawa manipulability &amp; singularity proximity.</summary>
        public static Manipulability6DofResult Compute6DofManipulability(
            double[] jointAnglesDeg,
            Robot6DofPreset preset = Robot6DofPreset.Ur5eCobot)
        {
            double[] q = new double[6];
            if (jointAnglesDeg != null)
                for (int i = 0; i < Math.Min(6, jointAnglesDeg.Length); i++) q[i] = jointAnglesDeg[i];

            const double epsDeg = 0.25;
            const double epsRad = epsDeg * Math.PI / 180.0;
            double inv = 1.0 / (2.0 * epsRad);
            var jMat = new double[3, 6];

            for (int c = 0; c < 6; c++)
            {
                var qp = (double[])q.Clone(); qp[c] += epsDeg;
                var qm = (double[])q.Clone(); qm[c] -= epsDeg;
                Arm6DofChainResult fp = Compute6DofFk(qp, preset, 0.0);
                Arm6DofChainResult fm = Compute6DofFk(qm, preset, 0.0);
                jMat[0, c] = (fp.TcpPos.X - fm.TcpPos.X) * inv;
                jMat[1, c] = (fp.TcpPos.Y - fm.TcpPos.Y) * inv;
                jMat[2, c] = (fp.TcpPos.Z - fm.TcpPos.Z) * inv;
            }

            // A = J * J^T (3x3 symmetric PSD)
            var a = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    double acc = 0.0;
                    for (int k = 0; k < 6; k++) acc += jMat[r, k] * jMat[c, k];
                    a[r, c] = acc;
                }

            // 3x3 symmetric Jacobi eigenvalues
            for (int it = 0; it < 20; it++)
            {
                int p = 0, qIdx = 1;
                double maxOff = Math.Abs(a[0, 1]);
                if (Math.Abs(a[0, 2]) > maxOff) { maxOff = Math.Abs(a[0, 2]); p = 0; qIdx = 2; }
                if (Math.Abs(a[1, 2]) > maxOff) { maxOff = Math.Abs(a[1, 2]); p = 1; qIdx = 2; }
                if (maxOff < 1e-14) break;
                double diff = a[qIdx, qIdx] - a[p, p];
                double phi = Math.Abs(diff) < 1e-14 ? (Math.PI * 0.25) : 0.5 * Math.Atan2(2.0 * a[p, qIdx], diff);
                double cs = Math.Cos(phi), sn = Math.Sin(phi);
                double app = a[p, p], aqq = a[qIdx, qIdx], apq = a[p, qIdx];
                a[p, p] = cs * cs * app - 2.0 * sn * cs * apq + sn * sn * aqq;
                a[qIdx, qIdx] = sn * sn * app + 2.0 * sn * cs * apq + cs * cs * aqq;
                a[p, qIdx] = 0.0; a[qIdx, p] = 0.0;
                for (int r = 0; r < 3; r++)
                {
                    if (r == p || r == qIdx) continue;
                    double arp = a[r, p], arq = a[r, qIdx];
                    a[r, p] = cs * arp - sn * arq; a[p, r] = a[r, p];
                    a[r, qIdx] = sn * arp + cs * arq; a[qIdx, r] = a[r, qIdx];
                }
            }

            double e0 = Math.Max(0.0, a[0, 0]);
            double e1 = Math.Max(0.0, a[1, 1]);
            double e2 = Math.Max(0.0, a[2, 2]);
            double s0 = Math.Sqrt(e0), s1 = Math.Sqrt(e1), s2 = Math.Sqrt(e2);
            double sMin = Math.Min(s0, Math.Min(s1, s2));
            double sMax = Math.Max(s0, Math.Max(s1, s2));
            double yoshikawa = Math.Sqrt(Math.Max(0.0, e0 * e1 * e2));
            double cond = sMin > 1e-6 ? (sMax / sMin) : 999.0;

            return new Manipulability6DofResult
            {
                YoshikawaIndex = yoshikawa,
                SigmaMin = sMin,
                SigmaMax = sMax,
                ConditionNumber = cond,
                IsNearSingular = sMin < 0.06 || cond > 25.0
            };
        }

        /// <summary>5th-order Quintic polynomial (minimum-jerk) 6-DOF joint-space trajectory planner.</summary>
        public static QuinticTrajectoryFrame[] PlanQuinticJointTrajectory(
            double[] startDeg,
            double[] targetDeg,
            double durationSec = 2.0,
            int steps = 60,
            Robot6DofPreset preset = Robot6DofPreset.Ur5eCobot,
            double payloadKg = 1.5)
        {
            int n = Math.Max(8, steps);
            double dur = Math.Max(0.2, durationSec);
            var q0 = new double[6];
            var q1 = new double[6];
            for (int j = 0; j < 6; j++)
            {
                q0[j] = (startDeg != null && j < startDeg.Length) ? startDeg[j] : 0.0;
                q1[j] = (targetDeg != null && j < targetDeg.Length) ? targetDeg[j] : 0.0;
            }

            var frames = new QuinticTrajectoryFrame[n];
            for (int i = 0; i < n; i++)
            {
                double tau = (double)i / (n - 1);
                double t = tau * dur;
                // Quintic s(tau) = 10*tau^3 - 15*tau^4 + 6*tau^5
                double tau2 = tau * tau;
                double tau3 = tau2 * tau;
                double s = 10.0 * tau3 - 15.0 * tau3 * tau + 6.0 * tau3 * tau2;
                double ds = (30.0 * tau2 - 60.0 * tau3 + 30.0 * tau3 * tau) / dur;
                double dds = (60.0 * tau - 180.0 * tau2 + 120.0 * tau3) / (dur * dur);

                var q = new double[6];
                var dq = new double[6];
                var ddq = new double[6];
                for (int j = 0; j < 6; j++)
                {
                    double delta = q1[j] - q0[j];
                    q[j] = q0[j] + s * delta;
                    dq[j] = ds * delta;
                    ddq[j] = dds * delta;
                }
                Arm6DofChainResult fk = Compute6DofFk(q, preset, payloadKg);
                double maxTau = 0.0;
                for (int j = 0; j < 6; j++)
                {
                    // Combine gravity torque with rigid-link inertial estimate (~0.35 kg*m^2 * alpha)
                    double dynTau = Math.Abs(fk.JointTorquesNm[j]) + 0.35 * Math.Abs(ddq[j] * Math.PI / 180.0);
                    if (dynTau > maxTau) maxTau = dynTau;
                }
                frames[i] = new QuinticTrajectoryFrame
                {
                    TimeSec = t,
                    JointsDeg = q,
                    VelDegPerSec = dq,
                    AccDegPerSec2 = ddq,
                    MaxTorqueNm = maxTau
                };
            }
            return frames;
        }

        /// <summary>APF reactive obstacle-avoidance steering guided toward Pure-Pursuit lookahead target.</summary>
        public static MobilePathResult SimulateMobileWithObstacles(
            double[] wpX,
            double[] wpY,
            SpatialObstacle[] obstacles,
            double lookaheadM = 0.35,
            double speedMps = 0.75,
            double dt = 0.05,
            int maxSteps = 550)
        {
            if (wpX == null || wpY == null || wpX.Length < 2 || wpY.Length != wpX.Length)
                throw new ArgumentException("Need >=2 matching waypoints.");
            if (double.IsNaN(lookaheadM) || double.IsInfinity(lookaheadM) || lookaheadM <= 0.0)
                throw new ArgumentOutOfRangeException("lookaheadM", "Lookahead must be finite and > 0.");
            if (double.IsNaN(speedMps) || double.IsInfinity(speedMps) || speedMps <= 0.0)
                throw new ArgumentOutOfRangeException("speedMps", "Speed must be finite and > 0.");
            if (double.IsNaN(dt) || double.IsInfinity(dt) || dt <= 0.0)
                throw new ArgumentOutOfRangeException("dt", "Time step dt must be finite and > 0.");
            if (obstacles == null || obstacles.Length == 0)
                return SimulateDifferentialDrive(wpX, wpY, lookaheadM, speedMps, dt);

            double rx = wpX[0], ry = wpY[0];
            double th = Math.Atan2(wpY[1] - wpY[0], wpX[1] - wpX[0]);
            double gx = wpX[wpX.Length - 1], gy = wpY[wpY.Length - 1];

            var tList = new List<double>(maxSteps);
            var xList = new List<double>(maxSteps);
            var yList = new List<double>(maxSteps);
            var thList = new List<double>(maxSteps);
            var cteList = new List<double>(maxSteps);
            double sumErr = 0.0;
            double minClearance = 9.99;
            int segIdx = 0;

            for (int step = 0; step < maxSteps; step++)
            {
                tList.Add(step * dt);
                xList.Add(rx); yList.Add(ry); thList.Add(th);

                double minD = double.PositiveInfinity;
                for (int s = 0; s < wpX.Length - 1; s++)
                {
                    double d = PointToSegDist(rx, ry, wpX[s], wpY[s], wpX[s + 1], wpY[s + 1]);
                    if (d < minD) minD = d;
                }
                cteList.Add(minD);
                sumErr += minD;

                for (int o = 0; o < obstacles.Length; o++)
                {
                    double clr = Math.Sqrt((rx - obstacles[o].X) * (rx - obstacles[o].X) + (ry - obstacles[o].Y) * (ry - obstacles[o].Y)) - obstacles[o].Radius;
                    if (clr < minClearance) minClearance = clr;
                }

                double goalDist = Math.Sqrt((gx - rx) * (gx - rx) + (gy - ry) * (gy - ry));
                if (goalDist < 0.08 && step > 10) break;

                while (segIdx < wpX.Length - 2)
                {
                    double wx0 = wpX[segIdx], wy0 = wpY[segIdx];
                    double wx1 = wpX[segIdx + 1], wy1 = wpY[segIdx + 1];
                    double dEnd = Math.Sqrt((wx1 - rx) * (wx1 - rx) + (wy1 - ry) * (wy1 - ry));
                    double segDx = wx1 - wx0, segDy = wy1 - wy0;
                    bool passed = ((rx - wx1) * segDx + (ry - wy1) * segDy) > -0.25 * Math.Sqrt(segDx * segDx + segDy * segDy);
                    if (dEnd < lookaheadM * 1.5 || passed) segIdx++;
                    else break;
                }

                double tx = gx, ty = gy;
                bool found = false;
                if (goalDist <= lookaheadM * 1.15)
                {
                    tx = gx; ty = gy; found = true;
                }
                else
                {
                    for (int s = segIdx; s < wpX.Length - 1; s++)
                    {
                        double dx = wpX[s + 1] - wpX[s], dy = wpY[s + 1] - wpY[s];
                        double fx = wpX[s] - rx, fy = wpY[s] - ry;
                        double a = dx * dx + dy * dy;
                        if (a < 1e-12) continue;
                        double b = 2.0 * (fx * dx + fy * dy);
                        double c = fx * fx + fy * fy - lookaheadM * lookaheadM;
                        double disc = b * b - 4.0 * a * c;
                        if (disc >= 0.0)
                        {
                            double sq = Math.Sqrt(disc);
                            double t2 = (-b + sq) / (2.0 * a);
                            double t1 = (-b - sq) / (2.0 * a);
                            if (t2 >= 0.0 && t2 <= 1.0) { tx = wpX[s] + t2 * dx; ty = wpY[s] + t2 * dy; found = true; break; }
                            if (t1 >= 0.0 && t1 <= 1.0) { tx = wpX[s] + t1 * dx; ty = wpY[s] + t1 * dy; found = true; break; }
                        }
                    }
                    if (!found)
                    {
                        int nextIdx = Math.Min(segIdx + 1, wpX.Length - 1);
                        tx = wpX[nextIdx]; ty = wpY[nextIdx];
                    }
                }

                // Attractive unit vector toward Pure-Pursuit target + APF repulsive + tangential swirl around obstacles
                double attX = tx - rx, attY = ty - ry;
                double attLen = Math.Max(1e-6, Math.Sqrt(attX * attX + attY * attY));
                double cmdX = attX / attLen, cmdY = attY / attLen;
                for (int o = 0; o < obstacles.Length; o++)
                {
                    double dx = rx - obstacles[o].X;
                    double dy = ry - obstacles[o].Y;
                    double dist = Math.Max(1e-4, Math.Sqrt(dx * dx + dy * dy));
                    double infl = obstacles[o].Radius + 0.36;
                    if (dist < infl)
                    {
                        double clr = Math.Max(0.02, dist - obstacles[o].Radius);
                        double gain = 0.65 * (1.0 / clr - 1.0 / 0.36);
                        double nx = dx / dist, ny = dy / dist;
                        // Tangential direction chosen to preserve forward progress along attractive vector
                        double cross = (-ny) * cmdX + nx * cmdY;
                        double swirlSign = cross >= 0.0 ? 1.0 : -1.0;
                        cmdX += gain * (nx + 0.55 * swirlSign * (-ny));
                        cmdY += gain * (ny + 0.55 * swirlSign * nx);
                    }
                }

                double desiredAngle = Math.Atan2(cmdY, cmdX);
                double alpha = WrapAngle(desiredAngle - th);
                double omega = Math.Max(-4.2, Math.Min(4.2, 3.2 * alpha));
                double stepSpeed = speedMps * Math.Max(0.35, Math.Cos(Math.Min(Math.PI * 0.45, Math.Abs(alpha))));

                rx += stepSpeed * Math.Cos(th) * dt;
                ry += stepSpeed * Math.Sin(th) * dt;
                th = WrapAngle(th + omega * dt);
            }

            double finalDist = Math.Sqrt((gx - rx) * (gx - rx) + (gy - ry) * (gy - ry));
            double meanCte = sumErr / Math.Max(1, cteList.Count);
            bool reachedApf = finalDist < 0.12;
            string summary = string.Format(CultureInfo.InvariantCulture,
                "APF Reactive Steering + Pure-Pursuit Target (v={0:F2} m/s, Ld={1:F2} m, {2} steps, {3})\r\n" +
                "Mean CTE = {4:F3} m | Final Goal Err = {5:F3} m | Min Obs Clear = {6:F3} m",
                speedMps, lookaheadM, tList.Count, reachedApf ? "GOAL REACHED" : "NOT REACHED", meanCte, finalDist, minClearance);

            return new MobilePathResult
            {
                TimeSec = tList.ToArray(),
                RobotX = xList.ToArray(),
                RobotY = yList.ToArray(),
                RobotThetaRad = thList.ToArray(),
                CrossTrackErrM = cteList.ToArray(),
                MeanCrossTrackErrM = meanCte,
                FinalGoalDistM = finalDist,
                MinObstacleClearanceM = minClearance,
                Summary = summary
            };
        }

        // ---- Matrix & Geometry helpers ----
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
                    for (int col = 0; col < 4; col++)
                        c[r, col] += a[r, k] * b[k, col];
            return c;
        }

        private static double[] Solve3x3(double[,] a, double[] b)
        {
            var m = new double[3, 4];
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++) m[r, c] = a[r, c];
                m[r, 3] = b[r];
            }
            for (int col = 0; col < 3; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 3; r++)
                    if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col])) piv = r;
                if (piv != col)
                    for (int c = col; c <= 3; c++) { double t = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = t; }
                double diag = Math.Abs(m[col, col]) < 1e-12 ? 1e-12 : m[col, col];
                for (int r = col + 1; r < 3; r++)
                {
                    double f = m[r, col] / diag;
                    for (int c = col; c <= 3; c++) m[r, c] -= f * m[col, c];
                }
            }
            var x = new double[3];
            for (int r = 2; r >= 0; r--)
            {
                double s = m[r, 3];
                for (int c = r + 1; c < 3; c++) s -= m[r, c] * x[c];
                x[r] = s / (Math.Abs(m[r, r]) < 1e-12 ? 1e-12 : m[r, r]);
            }
            return x;
        }

        private static double PointToSegDist(double px, double py, double x1, double y1, double x2, double y2)
        {
            double dx = x2 - x1, dy = y2 - y1;
            double len2 = dx * dx + dy * dy;
            if (len2 < 1e-12) return Math.Sqrt((px - x1) * (px - x1) + (py - y1) * (py - y1));
            double t = Math.Max(0.0, Math.Min(1.0, ((px - x1) * dx + (py - y1) * dy) / len2));
            double nx = x1 + t * dx, ny = y1 + t * dy;
            return Math.Sqrt((px - nx) * (px - nx) + (py - ny) * (py - ny));
        }

        private static double PointToSegDist3D(double px, double py, double pz, Point3DInfo a, Point3DInfo b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
            double len2 = dx * dx + dy * dy + dz * dz;
            if (len2 < 1e-12) return Math.Sqrt((px - a.X) * (px - a.X) + (py - a.Y) * (py - a.Y) + (pz - a.Z) * (pz - a.Z));
            double t = Math.Max(0.0, Math.Min(1.0, ((px - a.X) * dx + (py - a.Y) * dy + (pz - a.Z) * dz) / len2));
            double nx = a.X + t * dx, ny = a.Y + t * dy, nz = a.Z + t * dz;
            return Math.Sqrt((px - nx) * (px - nx) + (py - ny) * (py - ny) + (pz - nz) * (pz - nz));
        }

        private static double SegmentToVerticalCylinderDist3D(
            Point3DInfo a, Point3DInfo b, double cx, double cy, double zMin, double zMax, double radius)
        {
            double minD = double.PositiveInfinity;
            const int samples = 9;
            for (int s = 0; s <= samples; s++)
            {
                double t = (double)s / samples;
                double px = a.X + t * (b.X - a.X);
                double py = a.Y + t * (b.Y - a.Y);
                double pz = a.Z + t * (b.Z - a.Z);
                double dx = px - cx, dy = py - cy;
                double dRad = Math.Max(0.0, Math.Sqrt(dx * dx + dy * dy) - radius);
                double dZ = pz < zMin ? (zMin - pz) : (pz > zMax ? (pz - zMax) : 0.0);
                double d = Math.Sqrt(dRad * dRad + dZ * dZ);
                if (d < minD) minD = d;
            }
            return minD;
        }

        private static double SegToSegDist3D(Point3DInfo a1, Point3DInfo b1, Point3DInfo a2, Point3DInfo b2)
        {
            double minD = double.PositiveInfinity;
            const int samples = 7;
            for (int s = 0; s <= samples; s++)
            {
                double t = (double)s / samples;
                double px = a1.X + t * (b1.X - a1.X);
                double py = a1.Y + t * (b1.Y - a1.Y);
                double pz = a1.Z + t * (b1.Z - a1.Z);
                double d = PointToSegDist3D(px, py, pz, a2, b2);
                if (d < minD) minD = d;
            }
            return minD;
        }

        private static double WrapAngle(double a)
        {
            return Math.IEEERemainder(a, 2.0 * Math.PI);
        }

        private static int CountTrue(bool[] flags)
        {
            int c = 0;
            for (int i = 0; i < flags.Length; i++) if (flags[i]) c++;
            return c;
        }
    }
}
