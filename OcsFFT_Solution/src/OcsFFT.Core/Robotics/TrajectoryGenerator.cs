// =====================================================================
// ENF OcsFFT — Core / Robotics / TrajectoryGenerator.cs
// ---------------------------------------------------------------------
// LX-30.2: Joint-space Trapezoidal (with triangular fallback), 7-segment
// jerk-limited S-curve, and planar 2-link Cartesian waypoint trajectory
// generator. Complements Motion/MotorPlanner (hardware timer/pin allocator).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Robotics
{
    public sealed class JointTrajectory
    {
        public double[] Time = new double[0];
        public double[] Position = new double[0];
        public double[] Velocity = new double[0];
        public double[] Acceleration = new double[0];

        public bool ViolatesLimits(double qMin, double qMax, double vMax, double aMax, double eps = 1e-6)
        {
            for (int i = 0; i < Position.Length; i++)
            {
                if (Position[i] < qMin - eps || Position[i] > qMax + eps) return true;
                if (Math.Abs(Velocity[i]) > vMax + eps) return true;
                if (Math.Abs(Acceleration[i]) > aMax + eps) return true;
            }
            return false;
        }
    }

    public static class TrapezoidalProfile
    {
        public static JointTrajectory Generate(double q0, double q1, double vMax, double aMax, double dt)
        {
            if (!(vMax > 0.0) || !(aMax > 0.0) || !(dt > 0.0))
                throw new ArgumentOutOfRangeException("vMax, aMax, dt must be positive.");

            double dq = q1 - q0;
            double dist = Math.Abs(dq);
            double dir = dq >= 0.0 ? 1.0 : -1.0;

            if (dist < 1e-12)
            {
                return new JointTrajectory
                {
                    Time = new[] { 0.0 },
                    Position = new[] { q0 },
                    Velocity = new[] { 0.0 },
                    Acceleration = new[] { 0.0 }
                };
            }

            double ta = vMax / aMax;
            double distAccel = 0.5 * aMax * ta * ta;
            double tc;
            double vPeak;

            if (2.0 * distAccel > dist)
            {
                // Triangular profile
                ta = Math.Sqrt(dist / aMax);
                tc = 0.0;
                vPeak = aMax * ta;
            }
            else
            {
                vPeak = vMax;
                tc = (dist - 2.0 * distAccel) / vMax;
            }

            double tTotal = 2.0 * ta + tc;
            int n = Math.Max(2, (int)Math.Ceiling(tTotal / dt) + 1);
            var tArr = new double[n];
            var pArr = new double[n];
            var vArr = new double[n];
            var aArr = new double[n];

            for (int i = 0; i < n; i++)
            {
                double t = Math.Min(i * dt, tTotal);
                tArr[i] = t;
                double s, v, a;
                if (t <= ta)
                {
                    a = aMax;
                    v = aMax * t;
                    s = 0.5 * aMax * t * t;
                }
                else if (t <= ta + tc)
                {
                    double dtc = t - ta;
                    a = 0.0;
                    v = vPeak;
                    s = 0.5 * aMax * ta * ta + vPeak * dtc;
                }
                else
                {
                    double rem = Math.Max(0.0, tTotal - t);
                    a = -aMax;
                    v = aMax * rem;
                    s = dist - 0.5 * aMax * rem * rem;
                }
                pArr[i] = q0 + dir * s;
                vArr[i] = dir * v;
                aArr[i] = dir * a;
            }
            pArr[n - 1] = q1;
            vArr[n - 1] = 0.0;
            aArr[n - 1] = 0.0;

            return new JointTrajectory { Time = tArr, Position = pArr, Velocity = vArr, Acceleration = aArr };
        }
    }

    public static class SCurveProfile
    {
        public static JointTrajectory Generate(double q0, double q1, double vMax, double aMax, double jMax, double dt)
        {
            if (!(vMax > 0.0) || !(aMax > 0.0) || !(jMax > 0.0) || !(dt > 0.0))
                throw new ArgumentOutOfRangeException("vMax, aMax, jMax, dt must be positive.");

            double dq = q1 - q0;
            double dist = Math.Abs(dq);
            double dir = dq >= 0.0 ? 1.0 : -1.0;

            if (dist < 1e-12)
            {
                return new JointTrajectory
                {
                    Time = new[] { 0.0 },
                    Position = new[] { q0 },
                    Velocity = new[] { 0.0 },
                    Acceleration = new[] { 0.0 }
                };
            }

            // Compute jerk-limited symmetric 7-segment durations (Tj, Ta, Tv)
            double tj = aMax / jMax;
            double aPeak = aMax;
            double vPeak = vMax;

            // Check if aPeak is reached before vPeak
            if (vMax < aMax * tj)
            {
                tj = Math.Sqrt(vMax / jMax);
                aPeak = jMax * tj;
            }
            double ta = (vPeak / aPeak) - tj;
            if (ta < 0.0) ta = 0.0;

            double tHalf = 2.0 * tj + ta;
            double distNoCruise = vPeak * tHalf;
            double tv = 0.0;

            if (dist >= distNoCruise)
            {
                tv = (dist - distNoCruise) / vPeak;
            }
            else
            {
                // Binary search vPeak <= vMax so that distNoCruise(vPeak) == dist
                double lo = 0.0, hi = vMax;
                for (int it = 0; it < 40; it++)
                {
                    double mid = 0.5 * (lo + hi);
                    double tjM = Math.Min(aMax / jMax, Math.Sqrt(mid / jMax));
                    double aM = jMax * tjM;
                    double taM = Math.Max(0.0, (mid / aM) - tjM);
                    double dM = mid * (2.0 * tjM + taM);
                    if (dM < dist) lo = mid;
                    else hi = mid;
                }
                vPeak = 0.5 * (lo + hi);
                tj = Math.Min(aMax / jMax, Math.Sqrt(vPeak / jMax));
                aPeak = jMax * tj;
                ta = Math.Max(0.0, (vPeak / aPeak) - tj);
                tHalf = 2.0 * tj + ta;
                tv = 0.0;
            }

            // Integrate piecewise-constant jerk accurately on fine sub-steps for exact continuity
            double tTotal = 2.0 * tHalf + tv;
            double[] segDur = { tj, ta, tj, tv, tj, ta, tj };
            double[] segJerk = { jMax, 0.0, -jMax, 0.0, -jMax, 0.0, jMax };

            int n = Math.Max(2, (int)Math.Ceiling(tTotal / dt) + 1);
            var tArr = new double[n];
            var pArr = new double[n];
            var vArr = new double[n];
            var aArr = new double[n];

            // Precompute segment boundary states (s, v, a) analytically
            var tB = new double[8];
            var aB = new double[8];
            var vB = new double[8];
            var sB = new double[8];
            for (int seg = 0; seg < 7; seg++)
            {
                double h = segDur[seg];
                double j = segJerk[seg];
                tB[seg + 1] = tB[seg] + h;
                aB[seg + 1] = aB[seg] + j * h;
                vB[seg + 1] = vB[seg] + aB[seg] * h + 0.5 * j * h * h;
                sB[seg + 1] = sB[seg] + vB[seg] * h + 0.5 * aB[seg] * h * h + (1.0 / 6.0) * j * h * h * h;
            }

            for (int i = 0; i < n; i++)
            {
                double t = Math.Min(i * dt, tTotal);
                tArr[i] = t;
                int seg = 6;
                for (int k = 0; k < 7; k++)
                {
                    if (t <= tB[k + 1] + 1e-12) { seg = k; break; }
                }
                double tau = Math.Max(0.0, t - tB[seg]);
                double j = segJerk[seg];
                double a = aB[seg] + j * tau;
                double v = vB[seg] + aB[seg] * tau + 0.5 * j * tau * tau;
                double s = sB[seg] + vB[seg] * tau + 0.5 * aB[seg] * tau * tau + (1.0 / 6.0) * j * tau * tau * tau;

                pArr[i] = q0 + dir * Math.Min(dist, Math.Max(0.0, s));
                vArr[i] = dir * Math.Max(0.0, v);
                aArr[i] = dir * a;
            }
            pArr[n - 1] = q1;
            vArr[n - 1] = 0.0;
            aArr[n - 1] = 0.0;

            return new JointTrajectory { Time = tArr, Position = pArr, Velocity = vArr, Acceleration = aArr };
        }
    }

    public static class CartesianTrajectory
    {
        /// <summary>Generate joint trajectories (J1, J2) along straight Cartesian line segments between waypoints.</summary>
        public static JointTrajectory[] Generate2Link(
            double l1, double l2, Point2D[] waypoints, double vCartMax, double dt, bool elbowUp = true)
        {
            if (waypoints == null || waypoints.Length < 2)
                throw new ArgumentException("At least 2 Cartesian waypoints are required.");
            if (!(vCartMax > 0.0) || !(dt > 0.0))
                throw new ArgumentOutOfRangeException("vCartMax and dt must be positive.");

            var tList = new List<double>();
            var q1List = new List<double>();
            var q2List = new List<double>();
            double tCursor = 0.0;

            for (int seg = 0; seg < waypoints.Length - 1; seg++)
            {
                Point2D a = waypoints[seg];
                Point2D b = waypoints[seg + 1];
                double len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                int steps = Math.Max(1, (int)Math.Ceiling(len / (vCartMax * dt)));
                int startStep = (seg == 0) ? 0 : 1;
                for (int k = startStep; k <= steps; k++)
                {
                    double u = (double)k / steps;
                    double x = a.X + (b.X - a.X) * u;
                    double y = a.Y + (b.Y - a.Y) * u;
                    IkResult2Link ik = KinematicsEngine2Link.TryIk(l1, l2, x, y, elbowUp);
                    if (!ik.Reachable)
                        throw new InvalidOperationException("Waypoint (" + x + "," + y + ") unreachable: " + ik.Reason);
                    double th1 = ik.Solution.Theta1;
                    double th2 = ik.Solution.Theta2;
                    if (q1List.Count > 0)
                    {
                        th1 = UnwrapAngle(q1List[q1List.Count - 1], th1);
                        th2 = UnwrapAngle(q2List[q2List.Count - 1], th2);
                    }
                    tList.Add(tCursor);
                    q1List.Add(th1);
                    q2List.Add(th2);
                    tCursor += dt;
                }
            }

            return new[]
            {
                BuildJointTraj(tList, q1List, dt),
                BuildJointTraj(tList, q2List, dt)
            };
        }

        private static double UnwrapAngle(double prev, double next)
        {
            double d = next - prev;
            while (d > Math.PI) d -= 2.0 * Math.PI;
            while (d < -Math.PI) d += 2.0 * Math.PI;
            return prev + d;
        }

        private static JointTrajectory BuildJointTraj(List<double> t, List<double> q, double dt)
        {
            int n = q.Count;
            var v = new double[n];
            var a = new double[n];
            for (int i = 1; i < n; i++) v[i] = (q[i] - q[i - 1]) / dt;
            for (int i = 1; i < n; i++) a[i] = (v[i] - v[i - 1]) / dt;
            return new JointTrajectory
            {
                Time = t.ToArray(),
                Position = q.ToArray(),
                Velocity = v,
                Acceleration = a
            };
        }
    }
}
