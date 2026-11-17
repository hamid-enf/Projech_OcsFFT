// =====================================================================
// ENF OcsFFT — Core / Robotics / KinematicsEngine.cs
// ---------------------------------------------------------------------
// LX-30.1: Planar 2-link analytical FK/IK + Jacobian + singularity +
// reachability checks, plus general n-link Denavit-Hartenberg FK and
// Damped Least Squares (DLS) numerical IK. Zero NuGet / zero ValueTuple.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Robotics
{
    public struct Point2D
    {
        public double X;
        public double Y;
        public Point2D(double x, double y) { X = x; Y = y; }
    }

    public struct JointPair2Link
    {
        public double Theta1;
        public double Theta2;
        public JointPair2Link(double th1, double th2) { Theta1 = th1; Theta2 = th2; }
    }

    public sealed class IkResult2Link
    {
        public bool Reachable;
        public bool IsSingular;
        public JointPair2Link Solution;
        public string Reason = "";
    }

    public static class KinematicsEngine2Link
    {
        public static Point2D Fk(double l1, double l2, double th1, double th2)
        {
            double x = l1 * Math.Cos(th1) + l2 * Math.Cos(th1 + th2);
            double y = l1 * Math.Sin(th1) + l2 * Math.Sin(th1 + th2);
            return new Point2D(x, y);
        }

        public static bool IsReachable(double l1, double l2, double x, double y)
        {
            if (!IsFinite(l1) || !IsFinite(l2) || !IsFinite(x) || !IsFinite(y) || l1 <= 0.0 || l2 <= 0.0)
                return false;
            double r = Math.Sqrt(x * x + y * y);
            double rMin = Math.Abs(l1 - l2);
            double rMax = l1 + l2;
            return r >= rMin - 1e-12 && r <= rMax + 1e-12;
        }

        public static IkResult2Link TryIk(double l1, double l2, double x, double y, bool elbowUp = true)
        {
            if (!IsFinite(l1) || !IsFinite(l2) || !IsFinite(x) || !IsFinite(y))
            {
                return new IkResult2Link { Reachable = false, Reason = "Link lengths and target coordinates must be finite." };
            }
            if (l1 <= 0.0 || l2 <= 0.0)
            {
                return new IkResult2Link { Reachable = false, Reason = "Link lengths must be positive." };
            }

            double rSq = x * x + y * y;
            double r = Math.Sqrt(rSq);
            double rMin = Math.Abs(l1 - l2);
            double rMax = l1 + l2;

            if (r > rMax + 1e-12)
            {
                return new IkResult2Link
                {
                    Reachable = false,
                    Reason = "Target beyond maximum reach (r=" + r.ToString("0.###") + " > l1+l2=" + rMax.ToString("0.###") + ")."
                };
            }
            if (r < rMin - 1e-12)
            {
                return new IkResult2Link
                {
                    Reachable = false,
                    Reason = "Target inside inner deadzone (r=" + r.ToString("0.###") + " < |l1-l2|=" + rMin.ToString("0.###") + ")."
                };
            }

            double cos2 = (rSq - l1 * l1 - l2 * l2) / (2.0 * l1 * l2);
            if (cos2 > 1.0) cos2 = 1.0;
            if (cos2 < -1.0) cos2 = -1.0;

            double th2 = Math.Acos(cos2);
            if (elbowUp) th2 = -th2;

            double sin2 = Math.Sin(th2);
            double th1 = Math.Atan2(y, x) - Math.Atan2(l2 * sin2, l1 + l2 * cos2);

            double[,] jac = Jacobian(l1, l2, th1, th2);
            // Scale-invariant manipulability check: |sin(theta2)| < 1e-3 (det = l1 * l2 * sin(theta2))
            bool singular = IsSingular(jac, 1e-3 * l1 * l2);

            return new IkResult2Link
            {
                Reachable = true,
                IsSingular = singular,
                Solution = new JointPair2Link(th1, th2),
                Reason = singular ? "Near kinematic singularity (|sin(theta2)| small)." : ""
            };
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static double[,] Jacobian(double l1, double l2, double th1, double th2)
        {
            double s1 = Math.Sin(th1);
            double c1 = Math.Cos(th1);
            double s12 = Math.Sin(th1 + th2);
            double c12 = Math.Cos(th1 + th2);

            return new double[,]
            {
                { -l1 * s1 - l2 * s12, -l2 * s12 },
                {  l1 * c1 + l2 * c12,  l2 * c12 }
            };
        }

        public static double JacobianDet(double l1, double l2, double th2)
        {
            return l1 * l2 * Math.Sin(th2);
        }

        public static bool IsSingular(double[,] jac, double eps = 1e-3)
        {
            if (jac == null || jac.GetLength(0) < 2 || jac.GetLength(1) < 2) return true;
            double det = jac[0, 0] * jac[1, 1] - jac[0, 1] * jac[1, 0];
            if (double.IsNaN(det) || double.IsInfinity(det)) return true;
            return Math.Abs(det) < eps;
        }

        public static Point2D[] SampleWorkspaceBoundary(double l1, double l2, int pointsPerCircle = 72)
        {
            int n = Math.Max(12, pointsPerCircle);
            double rOuter = l1 + l2;
            double rInner = Math.Abs(l1 - l2);
            var pts = new Point2D[rInner > 1e-9 ? n * 2 : n];
            for (int i = 0; i < n; i++)
            {
                double a = 2.0 * Math.PI * i / n;
                pts[i] = new Point2D(rOuter * Math.Cos(a), rOuter * Math.Sin(a));
            }
            if (rInner > 1e-9)
            {
                for (int i = 0; i < n; i++)
                {
                    double a = 2.0 * Math.PI * i / n;
                    pts[n + i] = new Point2D(rInner * Math.Cos(a), rInner * Math.Sin(a));
                }
            }
            return pts;
        }
    }

    public sealed class DhLink
    {
        public double A;
        public double Alpha;
        public double D;
        public double Theta;
    }

    public static class NLinkKinematics
    {
        public static double[,] ForwardKinematics(DhLink[] links)
        {
            var t = Identity4();
            if (links == null) return t;
            for (int i = 0; i < links.Length; i++)
            {
                DhLink l = links[i];
                double ct = Math.Cos(l.Theta), st = Math.Sin(l.Theta);
                double ca = Math.Cos(l.Alpha), sa = Math.Sin(l.Alpha);
                var ti = new double[,]
                {
                    { ct, -st * ca,  st * sa, l.A * ct },
                    { st,  ct * ca, -ct * sa, l.A * st },
                    { 0.0,      sa,       ca, l.D      },
                    { 0.0,     0.0,      0.0, 1.0      }
                };
                t = Mul4(t, ti);
            }
            return t;
        }

        public static double[] EndEffectorPosition(DhLink[] links)
        {
            double[,] t = ForwardKinematics(links);
            return new[] { t[0, 3], t[1, 3], t[2, 3] };
        }

        /// <summary>Damped Least Squares (Levenberg-Marquardt) numerical position IK for n-link DH chain.</summary>
        public static double[] NumericalIk(DhLink[] links, double[] xTarget,
            double lambda = 0.01, int maxIter = 200, double tol = 1e-4)
        {
            if (links == null || links.Length == 0 || xTarget == null || xTarget.Length != 3) return null;
            int n = links.Length;
            var work = new DhLink[n];
            var q = new double[n];
            for (int i = 0; i < n; i++)
            {
                work[i] = new DhLink { A = links[i].A, Alpha = links[i].Alpha, D = links[i].D, Theta = links[i].Theta };
                q[i] = links[i].Theta;
            }

            double hStep = 1e-6;
            for (int iter = 0; iter < maxIter; iter++)
            {
                for (int i = 0; i < n; i++) work[i].Theta = q[i];
                double[] pCur = EndEffectorPosition(work);
                var err = new double[3]
                {
                    xTarget[0] - pCur[0],
                    xTarget[1] - pCur[1],
                    xTarget[2] - pCur[2]
                };
                double normErr = Math.Sqrt(err[0] * err[0] + err[1] * err[1] + err[2] * err[2]);
                if (normErr < tol) return q;

                // Numerical 3 x n Jacobian
                var jac = new double[3, n];
                for (int j = 0; j < n; j++)
                {
                    work[j].Theta = q[j] + hStep;
                    double[] pPlus = EndEffectorPosition(work);
                    work[j].Theta = q[j];
                    jac[0, j] = (pPlus[0] - pCur[0]) / hStep;
                    jac[1, j] = (pPlus[1] - pCur[1]) / hStep;
                    jac[2, j] = (pPlus[2] - pCur[2]) / hStep;
                }

                // A = J * J^T + lambda^2 * I (3x3)
                var a = new double[3, 3];
                double lam2 = lambda * lambda;
                for (int r = 0; r < 3; r++)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        double s = 0.0;
                        for (int j = 0; j < n; j++) s += jac[r, j] * jac[c, j];
                        a[r, c] = s + (r == c ? lam2 : 0.0);
                    }
                }

                double[] y = Solve3x3(a, err);
                if (y == null) return null;
                for (int j = 0; j < n; j++)
                {
                    double dq = jac[0, j] * y[0] + jac[1, j] * y[1] + jac[2, j] * y[2];
                    q[j] += dq;
                }
            }

            // Final tolerance check
            for (int i = 0; i < n; i++) work[i].Theta = q[i];
            double[] pEnd = EndEffectorPosition(work);
            double finalErr = Math.Sqrt(
                (xTarget[0] - pEnd[0]) * (xTarget[0] - pEnd[0])
                + (xTarget[1] - pEnd[1]) * (xTarget[1] - pEnd[1])
                + (xTarget[2] - pEnd[2]) * (xTarget[2] - pEnd[2]));
            return finalErr <= tol * 10.0 ? q : null;
        }

        private static double[,] Identity4()
        {
            return new double[,]
            {
                { 1, 0, 0, 0 },
                { 0, 1, 0, 0 },
                { 0, 0, 1, 0 },
                { 0, 0, 0, 1 }
            };
        }

        private static double[,] Mul4(double[,] a, double[,] b)
        {
            var c = new double[4, 4];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    double s = 0.0;
                    for (int k = 0; k < 4; k++) s += a[i, k] * b[k, j];
                    c[i, j] = s;
                }
            return c;
        }

        private static double[] Solve3x3(double[,] aIn, double[] bIn)
        {
            var a = new double[3, 4];
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++) a[r, c] = aIn[r, c];
                a[r, 3] = bIn[r];
            }
            for (int col = 0; col < 3; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 3; r++)
                    if (Math.Abs(a[r, col]) > Math.Abs(a[piv, col])) piv = r;
                if (Math.Abs(a[piv, col]) < 1e-15) return null;
                if (piv != col)
                {
                    for (int c = col; c <= 3; c++) { double t = a[col, c]; a[col, c] = a[piv, c]; a[piv, c] = t; }
                }
                for (int r = col + 1; r < 3; r++)
                {
                    double f = a[r, col] / a[col, col];
                    for (int c = col; c <= 3; c++) a[r, c] -= f * a[col, c];
                }
            }
            var x = new double[3];
            for (int r = 2; r >= 0; r--)
            {
                double s = a[r, 3];
                for (int c = r + 1; c < 3; c++) s -= a[r, c] * x[c];
                x[r] = s / a[r, r];
            }
            return x;
        }
    }
}
