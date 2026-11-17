// =====================================================================
// ENF OcsFFT — Core / Robotics / PidControlAndTuning.cs
// ---------------------------------------------------------------------
// LX-30.3: Discrete velocity-form PID with filtered derivative and
// anti-windup clamp, Ziegler-Nichols reaction curve tuner, StepResponse
// metrics, and a 2nd-order plant simulator for offline PID lab.
// NOTE: Host-in-the-loop over USB/UDP has ms latency => bw <= ~50 Hz.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Robotics
{
    public sealed class PidController
    {
        public double Kp = 1.0;
        public double Ki;
        public double Kd;
        public double DerivativeFilterN = 15.0;
        public double UMin = -10.0;
        public double UMax = 10.0;

        private double _ePrev1;
        private double _ePrev2;
        private double _yPrev1;
        private double _yPrev2;
        private double _dTerm;
        private double _uPrev;
        private bool _hasPrev;

        public void Reset()
        {
            _ePrev1 = 0.0;
            _ePrev2 = 0.0;
            _yPrev1 = 0.0;
            _yPrev2 = 0.0;
            _dTerm = 0.0;
            _uPrev = 0.0;
            _hasPrev = false;
        }

        /// <summary>Velocity-form discrete PID update with derivative-on-measurement filter and anti-windup.</summary>
        public double Update(double setpoint, double measurement, double dt)
        {
            if (!(dt > 0.0) || double.IsNaN(dt) || double.IsInfinity(dt))
                throw new ArgumentOutOfRangeException("dt");
            if (double.IsNaN(setpoint) || double.IsInfinity(setpoint)
                || double.IsNaN(measurement) || double.IsInfinity(measurement))
                throw new ArgumentException("Setpoint and measurement must be finite.");

            double e = setpoint - measurement;
            double dP;

            if (!_hasPrev)
            {
                dP = Kp * e;
                _ePrev1 = e;
                _ePrev2 = e;
                _yPrev1 = measurement;
                _yPrev2 = measurement;
                _hasPrev = true;
            }
            else
            {
                dP = Kp * (e - _ePrev1);
            }
            double dI = Ki * dt * e;

            // Filtered derivative on measurement (avoids setpoint kick)
            double nTau = DerivativeFilterN > 0.0 ? DerivativeFilterN : 15.0;
            double alpha = 1.0 / (1.0 + nTau * dt);
            double dMeas = -(measurement - _yPrev1) / dt;
            double dNew = alpha * _dTerm + (1.0 - alpha) * Kd * dMeas;
            double dD = dNew - _dTerm;

            // Anti-windup: freeze integral increment when already saturated in same direction
            bool satHigh = _uPrev >= UMax - 1e-12 && dI > 0.0;
            bool satLow = _uPrev <= UMin + 1e-12 && dI < 0.0;
            if (satHigh || satLow) dI = 0.0;

            double u = _uPrev + dP + dI + dD;
            if (u > UMax) u = UMax;
            if (u < UMin) u = UMin;

            _ePrev2 = _ePrev1;
            _ePrev1 = e;
            _yPrev2 = _yPrev1;
            _yPrev1 = measurement;
            _dTerm = dNew;
            _uPrev = u;
            return u;
        }
    }

    public sealed class ZnParams
    {
        public double L;
        public double T;
        public double StaticGainK;
    }

    public sealed class PidGains
    {
        public double Kp;
        public double Ki;
        public double Kd;
        public double Ti;
        public double Td;
    }

    public static class ZieglerNichols
    {
        public static ZnParams FitReactionCurve(double[] y, double dt, double stepAmplitude)
        {
            if (y == null || y.Length < 4 || !(dt > 0.0) || Math.Abs(stepAmplitude) < 1e-12)
                throw new ArgumentException("Invalid reaction curve input.");

            double y0 = y[0];
            double yEnd = y[y.Length - 1];
            double kGain = (yEnd - y0) / stepAmplitude;

            // Find inflection point (maximum slope)
            int idxMax = 1;
            double maxSlope = 0.0;
            for (int i = 1; i < y.Length; i++)
            {
                double slope = (y[i] - y[i - 1]) / dt;
                if (Math.Abs(slope) > Math.Abs(maxSlope))
                {
                    maxSlope = slope;
                    idxMax = i;
                }
            }

            if (Math.Abs(maxSlope) < 1e-12)
                return new ZnParams { L = dt, T = y.Length * dt, StaticGainK = kGain };

            double tInf = idxMax * dt;
            double yInf = y[idxMax];
            // Tangent: y(t) = yInf + maxSlope * (t - tInf)
            double tZero = tInf - (yInf - y0) / maxSlope;
            double tSteady = tInf + (yEnd - yInf) / maxSlope;
            double l = Math.Max(1e-6, tZero);
            double t = Math.Max(1e-6, tSteady - tZero);
            return new ZnParams { L = l, T = t, StaticGainK = kGain };
        }

        public static PidGains PiTuning(double l, double t, double kGain = 1.0)
        {
            double lSafe = Math.Max(1e-6, l);
            double kp = (0.9 * t) / (Math.Max(1e-9, Math.Abs(kGain)) * lSafe);
            double ti = lSafe / 0.3;
            return new PidGains { Kp = kp, Ti = ti, Ki = kp / ti, Td = 0.0, Kd = 0.0 };
        }

        public static PidGains PidTuning(double l, double t, double kGain = 1.0)
        {
            double lSafe = Math.Max(1e-6, l);
            double kp = (1.2 * t) / (Math.Max(1e-9, Math.Abs(kGain)) * lSafe);
            double ti = 2.0 * lSafe;
            double td = 0.5 * lSafe;
            return new PidGains { Kp = kp, Ti = ti, Ki = kp / ti, Td = td, Kd = kp * td };
        }
    }

    public sealed class StepResponse
    {
        public double RiseTime;
        public double OvershootPct;
        public double SettlingTime2Pct;
        public double SteadyStateError;
        public double Iae;
        public double Itae;
    }

    public static class StepMetrics
    {
        public static StepResponse Analyze(double[] y, double dt, double target)
        {
            if (y == null || y.Length < 2 || !(dt > 0.0))
                throw new ArgumentException("Invalid step response array.");

            int n = y.Length;
            double y0 = y[0];
            double ySs = y[n - 1];
            double amp = ySs - y0;

            double t10 = 0.0, t90 = 0.0;
            bool got10 = false, got90 = false;
            double yPeak = y[0];
            double dir = amp >= 0.0 ? 1.0 : -1.0;
            double iae = 0.0, itae = 0.0;

            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                double v = y[i];
                if (dir * v > dir * yPeak) yPeak = v;

                double frac = Math.Abs(amp) > 1e-12 ? (v - y0) / amp : 0.0;
                if (!got10 && frac >= 0.1) { t10 = t; got10 = true; }
                if (!got90 && frac >= 0.9) { t90 = t; got90 = true; }

                double err = Math.Abs(target - v);
                iae += err * dt;
                itae += t * err * dt;
            }

            double band = Math.Max(1e-9, 0.02 * Math.Abs(ySs - y0));
            double settling = 0.0;
            for (int i = n - 1; i >= 0; i--)
            {
                if (Math.Abs(y[i] - ySs) > band)
                {
                    settling = Math.Min((n - 1) * dt, (i + 1) * dt);
                    break;
                }
            }

            double os = Math.Abs(amp) > 1e-12
                ? Math.Max(0.0, dir * (yPeak - ySs) / Math.Abs(amp) * 100.0)
                : 0.0;
            return new StepResponse
            {
                RiseTime = (got10 && got90) ? Math.Max(0.0, t90 - t10) : 0.0,
                OvershootPct = os,
                SettlingTime2Pct = settling,
                SteadyStateError = ySs - target,
                Iae = iae,
                Itae = itae
            };
        }
    }

    /// <summary>Continuous 2nd-order plant H(s) = wn^2 / (s^2 + 2*zeta*wn*s + wn^2) integrated via RK4.</summary>
    public sealed class SecondOrderPlant
    {
        public double NaturalFreqRadS = 10.0;
        public double DampingRatio = 0.7;
        public double Y { get; private set; }
        public double YDot { get; private set; }

        public void Reset(double y0 = 0.0, double yDot0 = 0.0)
        {
            Y = y0;
            YDot = yDot0;
        }

        public double Step(double u, double dt)
        {
            double wn = NaturalFreqRadS;
            double z = DampingRatio;
            double wn2 = wn * wn;

            double k1Y = YDot;
            double k1V = wn2 * u - 2.0 * z * wn * YDot - wn2 * Y;

            double y2 = Y + 0.5 * dt * k1Y;
            double v2 = YDot + 0.5 * dt * k1V;
            double k2Y = v2;
            double k2V = wn2 * u - 2.0 * z * wn * v2 - wn2 * y2;

            double y3 = Y + 0.5 * dt * k2Y;
            double v3 = YDot + 0.5 * dt * k2V;
            double k3Y = v3;
            double k3V = wn2 * u - 2.0 * z * wn * v3 - wn2 * y3;

            double y4 = Y + dt * k3Y;
            double v4 = YDot + dt * k3V;
            double k4Y = v4;
            double k4V = wn2 * u - 2.0 * z * wn * v4 - wn2 * y4;

            Y += (dt / 6.0) * (k1Y + 2.0 * k2Y + 2.0 * k3Y + k4Y);
            YDot += (dt / 6.0) * (k1V + 2.0 * k2V + 2.0 * k3V + k4V);
            return Y;
        }
    }
}
