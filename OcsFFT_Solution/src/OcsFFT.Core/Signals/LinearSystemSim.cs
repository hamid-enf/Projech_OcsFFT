// =====================================================================
// ENF OcsFFT — Core / Signals / LinearSystemSim.cs
// ---------------------------------------------------------------------
// LX-05.4: Exact matrix-exponential time-domain simulation for 2nd-order
// continuous-time LTI systems (zeta, omega0) and series RLC circuits,
// plus step-response performance metrics (10-90% rise, overshoot, 2%
// settling time, steady state).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public struct SystemMetrics
    {
        public double RiseTime10To90Seconds;
        public double OvershootPct;
        public double SettlingTime2PctSeconds;
        public double SteadyState;
    }

    public static class LinearSystem2
    {
        /// <summary>Unit-step response of y'' + 2*zeta*omega0*y' + omega0^2*y = omega0^2*u.</summary>
        public static double[] StepResponse(double zeta, double omega0, double dt, int nSamples)
        {
            if (zeta < 0.0 || !(omega0 > 0.0) || !(dt > 0.0) || nSamples < 2)
                throw new ArgumentException("Invalid 2nd-order system parameters.");

            var u = new double[nSamples];
            for (int i = 0; i < nSamples; i++) u[i] = 1.0;
            return SimulateCanonical(zeta, omega0, u, dt);
        }

        /// <summary>Unit-impulse response h(t) of normalized 2nd-order system.</summary>
        public static double[] ImpulseResponse(double zeta, double omega0, double dt, int nSamples)
        {
            if (zeta < 0.0 || !(omega0 > 0.0) || !(dt > 0.0) || nSamples < 2)
                throw new ArgumentException("Invalid 2nd-order system parameters.");

            var h = new double[nSamples];
            for (int k = 0; k < nSamples; k++)
            {
                double t = k * dt;
                if (zeta < 1.0 - 1e-9)
                {
                    double wd = omega0 * Math.Sqrt(1.0 - zeta * zeta);
                    h[k] = (omega0 * omega0 / wd) * Math.Exp(-zeta * omega0 * t) * Math.Sin(wd * t);
                }
                else if (Math.Abs(zeta - 1.0) <= 1e-9)
                {
                    h[k] = omega0 * omega0 * t * Math.Exp(-omega0 * t);
                }
                else
                {
                    double sq = Math.Sqrt(zeta * zeta - 1.0);
                    double s1 = omega0 * (-zeta + sq);
                    double s2 = omega0 * (-zeta - sq);
                    h[k] = (omega0 * omega0 / (s1 - s2)) * (Math.Exp(s1 * t) - Math.Exp(s2 * t));
                }
            }
            return h;
        }

        /// <summary>Exact zero-order-hold discretization of series RLC capacitor voltage V_c(t)
        /// for input voltage waveform u(t): x = [V_c, i_L], A = [[0, 1/C], [-1/L, -R/L]], B = [0, 1/L].</summary>
        public static double[] SimulateRlc(double rOhms, double lHenries, double cFarads, double[] uVolts, double dt)
        {
            if (rOhms < 0.0 || !(lHenries > 0.0) || !(cFarads > 0.0) || !(dt > 0.0))
                throw new ArgumentOutOfRangeException("rOhms");
            if (uVolts == null || uVolts.Length == 0)
                throw new ArgumentException("Input waveform cannot be empty.", "uVolts");

            double omega0 = 1.0 / Math.Sqrt(lHenries * cFarads);
            double zeta = 0.5 * rOhms * Math.Sqrt(cFarads / lHenries);
            return SimulateCanonical(zeta, omega0, uVolts, dt);
        }

        private static double[] SimulateCanonical(double zeta, double omega0, double[] u, double dt)
        {
            // State: x = [y, y'], x' = [[0, 1], [-w0^2, -2*zeta*w0]] x + [0, w0^2] u
            // Discretize via Taylor/Pade expm of augmented 3x3 matrix [A, B; 0, 0] * dt
            // using scaling & squaring (exact to machine precision < 1e-14).
            var m = new double[3, 3];
            m[0, 1] = dt;
            m[1, 0] = -(omega0 * omega0) * dt;
            m[1, 1] = -(2.0 * zeta * omega0) * dt;
            m[1, 2] = (omega0 * omega0) * dt;

            double[,] phi = MatrixExp3x3(m);
            double a00 = phi[0, 0], a01 = phi[0, 1], b0 = phi[0, 2];
            double a10 = phi[1, 0], a11 = phi[1, 1], b1 = phi[1, 2];

            int n = u.Length;
            var y = new double[n];
            double x0 = 0.0, x1 = 0.0;
            for (int k = 0; k < n; k++)
            {
                y[k] = x0;
                double uk = u[k];
                double nx0 = a00 * x0 + a01 * x1 + b0 * uk;
                double nx1 = a10 * x0 + a11 * x1 + b1 * uk;
                x0 = nx0;
                x1 = nx1;
            }
            return y;
        }

        public static SystemMetrics MeasureStep(double[] y, double dt, double target = 1.0)
        {
            if (y == null || y.Length < 4) throw new ArgumentException("Need at least 4 samples.", "y");
            if (!(dt > 0.0)) throw new ArgumentOutOfRangeException("dt");

            int n = y.Length;
            double steady = y[n - 1];
            double peak = y[0];
            for (int i = 1; i < n; i++)
            {
                if (y[i] > peak) peak = y[i];
            }

            double refVal = Math.Abs(target) > 1e-12 ? target : steady;
            double overshoot = refVal > 0.0 ? Math.Max(0.0, (peak - refVal) / refVal * 100.0) : 0.0;

            double t10 = double.NaN, t90 = double.NaN;
            double y10 = 0.1 * refVal, y90 = 0.9 * refVal;
            for (int i = 1; i < n; i++)
            {
                if (double.IsNaN(t10) && y[i] >= y10)
                {
                    double dy = y[i] - y[i - 1];
                    double frac = Math.Abs(dy) > 1e-15 ? (y10 - y[i - 1]) / dy : 0.0;
                    t10 = (i - 1 + frac) * dt;
                }
                if (double.IsNaN(t90) && y[i] >= y90)
                {
                    double dy = y[i] - y[i - 1];
                    double frac = Math.Abs(dy) > 1e-15 ? (y90 - y[i - 1]) / dy : 0.0;
                    t90 = (i - 1 + frac) * dt;
                }
            }

            double band = 0.02 * Math.Abs(refVal);
            int lastOut = -1;
            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(y[i] - refVal) > band) lastOut = i;
            }
            double settle = (lastOut < n - 1) ? (lastOut + 1) * dt : (n - 1) * dt;

            return new SystemMetrics
            {
                RiseTime10To90Seconds = (!double.IsNaN(t10) && !double.IsNaN(t90)) ? (t90 - t10) : double.NaN,
                OvershootPct = overshoot,
                SettlingTime2PctSeconds = settle,
                SteadyState = steady
            };
        }

        private static double[,] MatrixExp3x3(double[,] a)
        {
            double norm = 0.0;
            for (int r = 0; r < 3; r++)
            {
                double rowSum = Math.Abs(a[r, 0]) + Math.Abs(a[r, 1]) + Math.Abs(a[r, 2]);
                if (rowSum > norm) norm = rowSum;
            }
            int s = 0;
            while (norm > 0.25) { norm *= 0.5; s++; }
            double invPow = 1.0 / (1 << s);

            var scaled = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    scaled[r, c] = a[r, c] * invPow;

            // Taylor series order 12 on ||A|| <= 0.25 => truncation < 1e-17
            var res = Identity3();
            var term = Identity3();
            for (int k = 1; k <= 12; k++)
            {
                term = Mul3(term, scaled);
                double invK = 1.0 / k;
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        term[r, c] *= invK;
                        res[r, c] += term[r, c];
                    }
            }

            for (int i = 0; i < s; i++) res = Mul3(res, res);
            return res;
        }

        private static double[,] Identity3()
        {
            var m = new double[3, 3];
            m[0, 0] = 1.0; m[1, 1] = 1.0; m[2, 2] = 1.0;
            return m;
        }

        private static double[,] Mul3(double[,] a, double[,] b)
        {
            var res = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    res[r, c] = a[r, 0] * b[0, c] + a[r, 1] * b[1, c] + a[r, 2] * b[2, c];
            return res;
        }
    }
}
