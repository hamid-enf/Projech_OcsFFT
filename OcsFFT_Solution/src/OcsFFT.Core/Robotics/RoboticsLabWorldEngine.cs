// =====================================================================
// ENF OcsFFT — Core / Robotics / RoboticsLabWorldEngine.cs
// ---------------------------------------------------------------------
// World-Class IEEE RAS & ISO 10218 / ISO TS 15066 Robotics Simulation:
//   1. 2D Planar Yoshikawa Manipulability Ellipsoid & Singularity Metrics
//   2. 3D 6-DOF Articulated Manipulator (Standard Denavit-Hartenberg +
//      Damped Least-Squares Numerical Inverse Kinematics)
//   3. AR/VR Spatial Digital Twin: 360-deg LiDAR Raycaster, AprilTag/AR
//      Fiducials & ISO/TS 15066 Speed/Separation Safety Monitoring
//   4. Differential-Drive Mobile Robot & Pure-Pursuit Path Tracker
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Robotics
{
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
        public Point3DInfo TcpPos = new Point3DInfo();
        public Point3DInfo TcpAxisX = new Point3DInfo(1, 0, 0);
        public Point3DInfo TcpAxisY = new Point3DInfo(0, 1, 0);
        public Point3DInfo TcpAxisZ = new Point3DInfo(0, 0, 1);
        public bool IkConverged;
        public double IkErrorMeters;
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

    public sealed class MobilePathResult
    {
        public double[] TimeSec = new double[0];
        public double[] RobotX = new double[0];
        public double[] RobotY = new double[0];
        public double[] RobotThetaRad = new double[0];
        public double[] CrossTrackErrM = new double[0];
        public double MeanCrossTrackErrM;
        public double FinalGoalDistM;
        public string Summary = "";
    }

    public static class RoboticsLabWorldEngine
    {
        // ==============================================================
        // 1. 2D PLANAR YOSHIKAWA MANIPULABILITY ELLIPSOID
        // ==============================================================
        public static PlanarManipulabilityResult ComputePlanarManipulability(double l1, double l2, double th1, double th2)
        {
            double[,] j = KinematicsEngine2Link.Jacobian(l1, l2, th1, th2);
            // A = J * J^T (2x2 symmetric)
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

            return new PlanarManipulabilityResult
            {
                YoshikawaIndex = yosh,
                MajorAxis = s1,
                MinorAxis = s2,
                MajorAngleRad = angle,
                ConditionNumber = s2 > 1e-6 ? s1 / s2 : 999.0,
                IsSingular = KinematicsEngine2Link.IsSingular(j, 1e-3)
            };
        }

        // ==============================================================
        // 2. 3D 6-DOF ARTICULATED MANIPULATOR (STANDARD D-H + DLS IK)
        // ==============================================================
        public static Arm6DofChainResult Compute6DofFk(double[] jointsDeg)
        {
            var q = new double[6];
            if (jointsDeg != null)
                for (int i = 0; i < Math.Min(6, jointsDeg.Length); i++) q[i] = jointsDeg[i];

            // UR5 / Industrial 6-DOF anthropomorphic geometry (meters)
            double d1 = 0.24;
            double a2 = 0.42;
            double a3 = 0.36;
            double d4 = 0.12;
            double d5 = 0.10;
            double d6 = 0.09;

            double[] alpha = { Math.PI * 0.5, 0.0, 0.0, Math.PI * 0.5, -Math.PI * 0.5, 0.0 };
            double[] aLen = { 0.0, a2, a3, 0.0, 0.0, 0.0 };
            double[] dOff = { d1, 0.0, 0.0, d4, d5, d6 };
            double[] thetaOffset = { 0.0, Math.PI * 0.5, 0.0, -Math.PI * 0.5, 0.0, 0.0 };

            double[,] t = Identity4();
            var res = new Arm6DofChainResult();
            Array.Copy(q, res.JointAnglesDeg, 6);
            res.JointPositions[0] = new Point3DInfo(0.0, 0.0, 0.0);

            for (int i = 0; i < 6; i++)
            {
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
            return res;
        }

        public static Arm6DofChainResult Solve6DofPositionIk(double targetX, double targetY, double targetZ, double[] seedDeg)
        {
            var q = new double[6];
            if (seedDeg != null)
                for (int i = 0; i < Math.Min(6, seedDeg.Length); i++) q[i] = seedDeg[i];

            const double epsDeg = 0.25;
            const double damping = 0.035;
            double bestErr = double.PositiveInfinity;

            for (int iter = 0; iter < 60; iter++)
            {
                Arm6DofChainResult cur = Compute6DofFk(q);
                double ex = targetX - cur.TcpPos.X;
                double ey = targetY - cur.TcpPos.Y;
                double ez = targetZ - cur.TcpPos.Z;
                double err = Math.Sqrt(ex * ex + ey * ey + ez * ez);
                bestErr = err;
                if (err < 0.004)
                {
                    cur.IkConverged = true;
                    cur.IkErrorMeters = err;
                    return cur;
                }

                // 3x6 positional Jacobian by central finite difference
                var jac = new double[3, 6];
                for (int j = 0; j < 6; j++)
                {
                    double orig = q[j];
                    q[j] = orig + epsDeg;
                    Point3DInfo pPlus = Compute6DofFk(q).TcpPos;
                    q[j] = orig - epsDeg;
                    Point3DInfo pMinus = Compute6DofFk(q).TcpPos;
                    q[j] = orig;
                    double inv = 1.0 / (2.0 * epsDeg);
                    jac[0, j] = (pPlus.X - pMinus.X) * inv;
                    jac[1, j] = (pPlus.Y - pMinus.Y) * inv;
                    jac[2, j] = (pPlus.Z - pMinus.Z) * inv;
                }

                // Damped Least Squares: dq = J^T * (J * J^T + lambda^2 I)^-1 * e
                var jjt = new double[3, 3];
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        double acc = 0.0;
                        for (int k = 0; k < 6; k++) acc += jac[r, k] * jac[c, k];
                        jjt[r, c] = acc + (r == c ? damping * damping : 0.0);
                    }
                var rhs = new[] { ex, ey, ez };
                double[] v = Solve3x3(jjt, rhs);
                for (int j = 0; j < 6; j++)
                {
                    double dq = jac[0, j] * v[0] + jac[1, j] * v[1] + jac[2, j] * v[2];
                    dq = Math.Max(-12.0, Math.Min(12.0, dq));
                    q[j] = Math.Max(-175.0, Math.Min(175.0, q[j] + dq * 0.75));
                }
            }

            Arm6DofChainResult finalRes = Compute6DofFk(q);
            double fx = targetX - finalRes.TcpPos.X;
            double fy = targetY - finalRes.TcpPos.Y;
            double fz = targetZ - finalRes.TcpPos.Z;
            finalRes.IkErrorMeters = Math.Sqrt(fx * fx + fy * fy + fz * fz);
            finalRes.IkConverged = finalRes.IkErrorMeters < 0.03;
            return finalRes;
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

            // ISO/TS 15066 Speed & Separation + Power & Force Limiting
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

            IsoSafetyZoneKind zone = minDist < 0.30
                ? IsoSafetyZoneKind.EmergencyStopRed
                : (minDist < 0.65 ? IsoSafetyZoneKind.ReducedSpeedYellow : IsoSafetyZoneKind.SafeGreen);

            double effMassKg = 2.5 + Math.Max(0.0, payloadKg);
            double vEff = zone == IsoSafetyZoneKind.EmergencyStopRed ? 0.0
                : (zone == IsoSafetyZoneKind.ReducedSpeedYellow ? tcpSpeedMps * 0.35 : tcpSpeedMps);
            double kineticJ = 0.5 * effMassKg * vEff * vEff;
            // ISO/TS 15066 quasi-static spring stiffness k_human ≈ 75 N/mm -> F = v * sqrt(mu * k)
            double contactForceN = vEff * Math.Sqrt(effMassKg * 35000.0);

            var tags = new[]
            {
                new ArFiducialTag { Id = 101, Label = "Tag#101 Base Frame", X = 0.0, Y = 0.0, Z = 0.02 },
                new ArFiducialTag { Id = 204, Label = "Tag#204 Workcell Pick", X = 0.52, Y = -0.25, Z = 0.15 },
                new ArFiducialTag { Id = 308, Label = "Tag#308 AR Calib Target", X = 0.48, Y = 0.35, Z = 0.25 }
            };
            for (int i = 0; i < tags.Length; i++)
            {
                double tx = tcpPos.X - tags[i].X;
                double ty = tcpPos.Y - tags[i].Y;
                double tz = tcpPos.Z - tags[i].Z;
                tags[i].DistanceToTcp = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            }

            string summary = string.Format(CultureInfo.InvariantCulture,
                "ISO/TS 15066 Zone: {0} | Min Separation={1:F3} m\r\n" +
                "Effective Speed={2:F2} m/s | Kinetic Energy={3:F2} J | Est. Contact Force={4:F1} N (Limit 140 N)\r\n" +
                "360° LiDAR: {5} rays ({6} obstacle hits) | AR Tags Tracked: {7}",
                zone, minDist, vEff, kineticJ, contactForceN,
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
        // 4. DIFFERENTIAL-DRIVE MOBILE ROBOT & PURE-PURSUIT PATH TRACKER
        // ==============================================================
        public static MobilePathResult SimulateDifferentialDrive(
            double[] wx, double[] wy, double lookaheadM, double speedMps, double dt)
        {
            if (wx == null || wy == null || wx.Length < 2)
            {
                wx = new[] { 0.0, 1.0, 2.0, 2.5, 1.5, 0.5 };
                wy = new[] { 0.0, 0.2, 1.2, 2.2, 2.6, 1.8 };
            }
            if (lookaheadM < 0.08) lookaheadM = 0.35;
            if (speedMps < 0.05) speedMps = 0.6;
            if (dt <= 0.002) dt = 0.04;

            double rx = wx[0], ry = wy[0];
            double th = Math.Atan2(wy[1] - wy[0], wx[1] - wx[0]);
            int maxSteps = 500;

            var tList = new List<double>();
            var xList = new List<double>();
            var yList = new List<double>();
            var thList = new List<double>();
            var cteList = new List<double>();

            double gx = wx[wx.Length - 1], gy = wy[wy.Length - 1];
            double sumErr = 0.0;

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
                if (goalDist < 0.08) break;

                // Pure-Pursuit lookahead point along polyline
                double tx = gx, ty = gy;
                for (int s = 0; s < wx.Length - 1; s++)
                {
                    double dEnd = Math.Sqrt((wx[s + 1] - rx) * (wx[s + 1] - rx) + (wy[s + 1] - ry) * (wy[s + 1] - ry));
                    if (dEnd >= lookaheadM)
                    {
                        tx = wx[s + 1];
                        ty = wy[s + 1];
                        break;
                    }
                }
                double alpha = WrapAngle(Math.Atan2(ty - ry, tx - rx) - th);
                double curvature = (2.0 * Math.Sin(alpha)) / Math.Max(0.1, lookaheadM);
                double omega = Math.Max(-3.5, Math.Min(3.5, speedMps * curvature));

                rx += speedMps * Math.Cos(th) * dt;
                ry += speedMps * Math.Sin(th) * dt;
                th = WrapAngle(th + omega * dt);
            }

            double finalDist = Math.Sqrt((gx - rx) * (gx - rx) + (gy - ry) * (gy - ry));
            double meanCte = sumErr / Math.Max(1, cteList.Count);
            string summary = string.Format(CultureInfo.InvariantCulture,
                "Differential Drive Pure-Pursuit (v={0:F2} m/s, Ld={1:F2} m, {2} steps)\r\n" +
                "Mean Cross-Track Error = {3:F3} m | Final Goal Error = {4:F3} m",
                speedMps, lookaheadM, tList.Count, meanCte, finalDist);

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

        // ---- Matrix & Math helpers ----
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

        private static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= 2.0 * Math.PI;
            while (a < -Math.PI) a += 2.0 * Math.PI;
            return a;
        }

        private static int CountTrue(bool[] flags)
        {
            int c = 0;
            for (int i = 0; i < flags.Length; i++) if (flags[i]) c++;
            return c;
        }
    }
}
