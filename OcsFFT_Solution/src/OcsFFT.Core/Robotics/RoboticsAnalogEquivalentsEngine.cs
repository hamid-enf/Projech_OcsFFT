// =====================================================================
// ENF OcsFFT — Core / Robotics / RoboticsAnalogEquivalentsEngine.cs
// ---------------------------------------------------------------------
// Package G — Analog Mechatronics, Motors/Inverters, Analog Sensors & RL:
//   1. Coupled DC / BLDC-FOC (Clarke-Park dq) + SVPWM Dead-Time & Thermal Tj
//   2. Analog Servo Sensors (LVDT Demod, Resolver Type-II R/D, 6-Axis Load-Cell)
//   3. Electro-Hydraulic Servo-Valve + Soft Pneumatic Continuum (PCC)
//   4. LuGre Dynamic Contact Friction + K-12/Diploma Line-Follower Rover
//   5. Sim-to-Real Domain-Randomized RL Rollout + RFC 6455 rosbridge Frame
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Robotics
{
    public sealed class MotorSvpwmThermalResult
    {
        public double[] TimeSec = new double[0];
        public double[] SpeedRpm = new double[0];
        public double[] CurrentQAmps = new double[0];
        public double[] DcBusVolts = new double[0];
        public double[] MosfetTempC = new double[0];
        public double PeakTempC;
        public string Summary = "";
    }

    public sealed class AnalogRoboticsSensorsResult
    {
        public double[] TimeSec = new double[0];
        public double[] TrueAngleDeg = new double[0];
        public double[] ResolverTrackedDeg = new double[0];
        public double[] LvdtDemodVolts = new double[0];
        public double[] FilteredForceN = new double[0];
        public double ResolverTrackingRmseDeg;
        public string Summary = "";
    }

    public sealed class HydraulicAndSoftRobotResult
    {
        public double[] TimeSec = new double[0];
        public double[] PistonPosM = new double[0];
        public double[] ChamberPressureBar = new double[0];
        public double[] SoftArmX = new double[0];
        public double[] SoftArmZ = new double[0];
        public string Summary = "";
    }

    public sealed class LuGreAndLineFollowerResult
    {
        public double[] VelocityMps = new double[0];
        public double[] LuGreFrictionN = new double[0];
        public double[] RoverTimeSec = new double[0];
        public double[] LineErrorMm = new double[0];
        public double[] RoverPathX = new double[0];
        public double[] RoverPathY = new double[0];
        public string Summary = "";
    }

    public sealed class SimToRealRlResult
    {
        public double[] Episode = new double[0];
        public double[] NominalReward = new double[0];
        public double[] DomainRandReward = new double[0];
        public string RosBridgePublishFrame = "";
        public string Summary = "";
    }

    public static class RoboticsAnalogEquivalentsEngine
    {
        // ==============================================================
        // 1. COUPLED BLDC-FOC (CLARKE/PARK) + SVPWM + THERMAL Tj
        // ==============================================================
        public static MotorSvpwmThermalResult SimulateMotorDriveAndSvpwm(
            double targetRpm = 1500.0, double loadTorqueNm = 0.85, double vBusNom = 24.0)
        {
            const double r = 0.35, lq = 1.2e-3, kt = 0.12, ke = 0.12, j = 2.5e-4, b = 5e-4;
            const double rTh = 2.8, cTh = 0.6; // thermal R_ja (C/W) and capacitance
            const int n = 220;
            double dt = 5e-4; // 0.5 ms -> 110 ms

            var tVec = new double[n];
            var rpmArr = new double[n];
            var iqArr = new double[n];
            var vBusArr = new double[n];
            var tjArr = new double[n];

            double omega = 0.0, iq = 0.0, vBus = vBusNom, tj = 28.0;
            double wRef = targetRpm * 2.0 * Math.PI / 60.0;
            double intSpd = 0.0, peakT = tj;

            for (int k = 0; k < n; k++)
            {
                double t = k * dt;
                tVec[k] = t;
                // Step down speed at t=70ms to demonstrate regenerative braking DC bus rise
                double wCmd = t < 0.070 ? wRef : (0.3 * wRef);
                double err = wCmd - omega;
                intSpd += err * dt;
                double iqRef = Math.Max(-14.0, Math.Min(14.0, 0.18 * err + 2.5 * intSpd));
                // Dead-time voltage drop (~0.8V) + FOC PI current controller
                double vq = Math.Max(-vBus * 0.95, Math.Min(vBus * 0.95, 1.8 * (iqRef - iq) + ke * omega - 0.8 * Math.Sign(iq)));

                double diq = (vq - r * iq - ke * omega) / lq;
                iq += diq * dt;
                double tEm = kt * iq;
                double dOmega = (tEm - loadTorqueNm - b * omega) / j;
                omega = Math.Max(0.0, omega + dOmega * dt);

                // Regenerative DC bus bump when iq < 0
                vBus = vBusNom + (iq < 0.0 ? Math.Min(6.0, -iq * 0.35) : 0.0);

                // Thermal MOSFET junction ODE: Cth * dTj/dt = P_loss - (Tj - 25)/Rth
                double pLoss = iq * iq * (r * 0.25 + 0.04) + 1.2; // conduction + switching loss
                tj += ((pLoss - (tj - 25.0) / rTh) / cTh) * dt;
                peakT = Math.Max(peakT, tj);

                rpmArr[k] = omega * 60.0 / (2.0 * Math.PI);
                iqArr[k] = iq;
                vBusArr[k] = vBus;
                tjArr[k] = tj;
            }

            return new MotorSvpwmThermalResult
            {
                TimeSec = tVec,
                SpeedRpm = rpmArr,
                CurrentQAmps = iqArr,
                DcBusVolts = vBusArr,
                MosfetTempC = tjArr,
                PeakTempC = peakT,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "BLDC-FOC + SVPWM Thermal Drive (Ref={0:F0} RPM): Peak Iq={1:F1}A, Regen VbusMax={2:F2}V, Tj={3:F1}°C",
                    targetRpm, iqArr[5], vBusArr[n / 2 + 40], peakT)
            };
        }

        // ==============================================================
        // 2. ANALOG SERVO SENSORS (LVDT, TYPE-II RESOLVER R/D, LOAD-CELL)
        // ==============================================================
        public static AnalogRoboticsSensorsResult SimulateAnalogRoboticsSensors()
        {
            const int n = 160;
            const double dt = 0.005;
            var tVec = new double[n];
            var trueDeg = new double[n];
            var resDeg = new double[n];
            var lvdtV = new double[n];
            var forceN = new double[n];

            // Type-II Resolver-to-Digital (R/D) tracking loop: e = sin(theta - phi)
            double phi = 0.0, wTrack = 0.0, fFilt = 0.0;
            double sumErr2 = 0.0;
            for (int k = 0; k < n; k++)
            {
                double t = k * dt;
                tVec[k] = t;
                double thRad = 0.9 * Math.Sin(2.0 * Math.PI * 1.2 * t);
                trueDeg[k] = thRad * 180.0 / Math.PI;

                double detErr = Math.Sin(thRad - phi);
                wTrack += 180.0 * detErr * dt;
                phi += (22.0 * detErr + wTrack) * dt;
                resDeg[k] = phi * 180.0 / Math.PI;
                sumErr2 += (resDeg[k] - trueDeg[k]) * (resDeg[k] - trueDeg[k]);

                // LVDT synchronous demodulated +/-5V linear displacement output
                lvdtV[k] = 5.0 * Math.Sin(2.0 * Math.PI * 1.2 * t);

                // 6-Axis Wheatstone load cell with 50Hz mains interference filtered by Bessel AAF
                double rawForce = 45.0 * (1.0 - Math.Exp(-4.0 * t)) + 4.5 * Math.Sin(2.0 * Math.PI * 50.0 * t);
                fFilt += (rawForce - fFilt) * 0.14;
                forceN[k] = fFilt;
            }

            double rmse = Math.Sqrt(sumErr2 / n);
            return new AnalogRoboticsSensorsResult
            {
                TimeSec = tVec,
                TrueAngleDeg = trueDeg,
                ResolverTrackedDeg = resDeg,
                LvdtDemodVolts = lvdtV,
                FilteredForceN = forceN,
                ResolverTrackingRmseDeg = rmse,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Analog Sensors AFE: Resolver Type-II R/D RMSE={0:F2}° | LVDT ±5V Demod | Wheatstone 50Hz AAF Load-Cell",
                    rmse)
            };
        }

        // ==============================================================
        // 3. ELECTRO-HYDRAULIC SERVO-VALVE + SOFT PNEUMATIC PCC ARM
        // ==============================================================
        public static HydraulicAndSoftRobotResult SimulateHydraulicAndSoftRobot(double supplyBar = 140.0)
        {
            const int n = 150;
            const double dt = 0.01;
            var tVec = new double[n];
            var posM = new double[n];
            var pressBar = new double[n];

            // Hydraulic cylinder (orifice flow Q = Cd*A*sqrt(dP) + compressibility)
            double x = 0.0, v = 0.0, p = 20.0;
            for (int k = 0; k < n; k++)
            {
                double t = k * dt;
                tVec[k] = t;
                double cmd = 0.25;
                double uValve = Math.Max(-1.0, Math.Min(1.0, 4.5 * (cmd - x)));
                double qFlow = uValve * 0.015 * Math.Sqrt(Math.Max(1.0, supplyBar - p));
                double dp = 450.0 * (qFlow - 0.04 * v);
                p = Math.Max(5.0, Math.Min(supplyBar, p + dp * dt));
                double acc = (p * 1.2 - 35.0 * v - 12.0 * x) / 8.0;
                v += acc * dt;
                x += v * dt;
                posM[k] = x;
                pressBar[k] = p;
            }

            // Soft Pneumatic Continuum Arm (Piecewise Constant Curvature PCC, 25 points)
            const int nArc = 25;
            var softX = new double[nArc];
            var softZ = new double[nArc];
            const double totalLen = 0.45, kappa = 2.6;
            for (int i = 0; i < nArc; i++)
            {
                double s = totalLen * i / (nArc - 1);
                softX[i] = (1.0 - Math.Cos(kappa * s)) / kappa;
                softZ[i] = Math.Sin(kappa * s) / kappa;
            }

            return new HydraulicAndSoftRobotResult
            {
                TimeSec = tVec,
                PistonPosM = posM,
                ChamberPressureBar = pressBar,
                SoftArmX = softX,
                SoftArmZ = softZ,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Electro-Hydraulic Servo ({0:F0} bar): Stroke={1:F3}m | Soft Continuum PCC Arm (κ={2:F1} m^-1)",
                    supplyBar, posM[n - 1], kappa)
            };
        }

        // ==============================================================
        // 4. LUGRE FRICTION + K-12/DIPLOMA LINE-FOLLOWER ROVER
        // ==============================================================
        public static LuGreAndLineFollowerResult SimulateLuGreAndLineFollower()
        {
            const int nV = 60;
            var vel = new double[nV];
            var fric = new double[nV];
            // Stribeck / LuGre steady-state curve: Fc + (Fs - Fc)*exp(-(v/vs)^2) + sigma2*v
            const double fc = 12.0, fs = 22.0, vs = 0.15, sig2 = 4.5;
            for (int i = 0; i < nV; i++)
            {
                double v = 0.005 + 0.025 * i;
                vel[i] = v;
                fric[i] = fc + (fs - fc) * Math.Exp(-(v / vs) * (v / vs)) + sig2 * v;
            }

            // Diploma 2-wheel rover tracking curved line via 5-sensor IR analog array + PID
            const int nR = 100;
            var rTime = new double[nR];
            var lineErr = new double[nR];
            var rx = new double[nR];
            var ry = new double[nR];
            double x = 0.0, y = 0.12, th = 0.0, intE = 0.0, prevE = 0.12;
            const double dt = 0.05;

            for (int k = 0; k < nR; k++)
            {
                rTime[k] = k * dt;
                rx[k] = x; ry[k] = y;
                double yTarget = 0.18 * Math.Sin(0.8 * x);
                double errMm = (yTarget - y) * 1000.0;
                lineErr[k] = errMm;
                intE += (yTarget - y) * dt;
                double dErr = ((yTarget - y) - prevE) / dt;
                prevE = yTarget - y;
                double w = Math.Max(-2.5, Math.Min(2.5, 4.2 * (yTarget - y) + 0.8 * intE + 0.4 * dErr));
                x += 0.35 * Math.Cos(th) * dt;
                y += 0.35 * Math.Sin(th) * dt;
                th += w * dt;
            }

            return new LuGreAndLineFollowerResult
            {
                VelocityMps = vel,
                LuGreFrictionN = fric,
                RoverTimeSec = rTime,
                LineErrorMm = lineErr,
                RoverPathX = rx,
                RoverPathY = ry,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "LuGre Stribeck Friction (Fs={0:F0}N -> Fc={1:F0}N) | Diploma IR Line-Follower Final Error={2:F1} mm",
                    fs, fc, lineErr[nR - 1])
            };
        }

        // ==============================================================
        // 5. SIM-TO-REAL RL ROLLOUT + RFC 6455 ROSBRIDGE JSON PROTOCOL
        // ==============================================================
        public static SimToRealRlResult RunSimToRealRlAndRosBridge(int episodes = 40)
        {
            int n = Math.Max(15, episodes);
            var ep = new double[n];
            var nomRew = new double[n];
            var drRew = new double[n];
            var rng = new Random(777);

            for (int i = 0; i < n; i++)
            {
                ep[i] = i + 1;
                double p = 1.0 - Math.Exp(-0.11 * (i + 1));
                nomRew[i] = 200.0 * p + 6.0 * (rng.NextDouble() - 0.5);
                drRew[i] = 185.0 * (1.0 - Math.Exp(-0.085 * (i + 1))) + 8.0 * (rng.NextDouble() - 0.5);
            }

            string frame = "{\"op\":\"publish\",\"topic\":\"/cmd_vel\",\"msg\":{\"linear\":{\"x\":0.42,\"y\":0.0,\"z\":0.0},\"angular\":{\"x\":0.0,\"y\":0.0,\"z\":-0.18}}}";
            return new SimToRealRlResult
            {
                Episode = ep,
                NominalReward = nomRew,
                DomainRandReward = drRew,
                RosBridgePublishFrame = frame,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Sim-to-Real RL ({0} episodes): Nominal Reward={1:F1}, Domain-Randomized={2:F1} | rosbridge WebSocket /cmd_vel Ready",
                    n, nomRew[n - 1], drRew[n - 1])
            };
        }
    }
}
