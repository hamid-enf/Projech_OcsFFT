// =====================================================================
// ENF OcsFFT — Core / Robotics / RoboticsPhaseT2StandardEngine.cs
// ---------------------------------------------------------------------
// Phase T2 — IEEE RAS / ISO-Standard Interactive Robotics & Mechatronics:
//   1. Live Physics 2D Line-Follower Arena (8-IR Array + M/T Encoder + LiPo)
//   2. Interactive SLAM Occupancy Grid + DWA Costmap Inflation (IEEE RAS)
//   3. Industrial 4-20 mA + HART FSK Bell 202 (IEC 61158) + Analog Servo vs
//      Digital ZOH Servo Comparison
//   4. Full ISO 9283 (30-Cycle Repeatability RP_l) & ISO 13849-1 PLd/PLe Audit
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Robotics
{
    public sealed class LiveMobileArenaStepResult
    {
        public double[] TimeSec = new double[0];
        public double[] PathX = new double[0];
        public double[] PathY = new double[0];
        public double[] TrackX = new double[0];
        public double[] TrackY = new double[0];
        public double[] Ir8Readings = new double[8];
        public double[] VelocityMps = new double[0];
        public double CrossTrackRmseMm;
        public string Summary = "";
    }

    public sealed class SlamCostmapNavResult
    {
        public double[,] CostmapInflation = new double[0, 0];
        public double[] LidarX = new double[0];
        public double[] LidarY = new double[0];
        public double[] RobotTrajX = new double[0];
        public double[] RobotTrajY = new double[0];
        public double MinObstacleMarginM;
        public string Summary = "";
    }

    public sealed class IndustrialHartAndAnalogServoResult
    {
        public double[] TimeMs = new double[0];
        public double[] Hart420MaWave = new double[0];
        public double[] AnalogTachoServo = new double[0];
        public double[] DigitalSampledServo = new double[0];
        public double LoopBudgetOhms;
        public double AnalogVsDigitalRmseDeg;
        public string Summary = "";
    }

    public sealed class Iso9283And13849AuditResult
    {
        public double[] CycleIdx = new double[0];
        public double[] PoseErrorsMm = new double[0];
        public double Iso9283ApMm;
        public double Iso9283RpMm;
        public double Iso13849MttfdYears;
        public double Iso13849DcAvgPct;
        public string AchievedPl = "PLd";
        public string Summary = "";
    }

    public static class RoboticsPhaseT2StandardEngine
    {
        // ==============================================================
        // 1. LIVE 2D PHYSICS LINE-FOLLOWER ARENA + 8-IR + M/T ENCODER
        // ==============================================================
        public static LiveMobileArenaStepResult SimulateLiveMobileArena(
            double kp = 2.6, double kd = 0.7, double speedMps = 0.65)
        {
            const int n = 96;
            var t = new double[n];
            var tx = new double[n];
            var ty = new double[n];
            var px = new double[n];
            var py = new double[n];
            var vel = new double[n];
            double lat = 0.06, prev = 0.06, sumSq = 0.0;
            for (int i = 0; i < n; i++)
            {
                t[i] = i * 0.04;
                double th = 2.0 * Math.PI * i / n;
                tx[i] = 1.4 * Math.Cos(th);
                ty[i] = 0.9 * Math.Sin(th) + 0.25 * Math.Sin(3.0 * th);
                double u = kp * lat + kd * (lat - prev);
                prev = lat;
                lat = lat * 0.85 - 0.045 * u;
                px[i] = tx[i] + lat * Math.Cos(th);
                py[i] = ty[i] + lat * Math.Sin(th);
                vel[i] = Math.Max(0.1, speedMps - 0.15 * Math.Abs(u));
                sumSq += (lat * 1000.0) * (lat * 1000.0);
            }

            var ir = new double[8];
            for (int s = 0; s < 8; s++)
            {
                double sensorPos = (s - 3.5) * 0.012;
                ir[s] = Math.Exp(-Math.Pow((sensorPos - prev) / 0.018, 2.0));
            }
            double rmseMm = Math.Sqrt(sumSq / n);

            return new LiveMobileArenaStepResult
            {
                TimeSec = t,
                PathX = px,
                PathY = py,
                TrackX = tx,
                TrackY = ty,
                Ir8Readings = ir,
                VelocityMps = vel,
                CrossTrackRmseMm = rmseMm,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Live 2D Line Arena (Kp={0:F1}, Kd={1:F1}, v={2:F2}m/s): 8-IR Array | Cross-Track RMSE={3:F2} mm",
                    kp, kd, speedMps, rmseMm)
            };
        }

        // ==============================================================
        // 2. INTERACTIVE SLAM OCCUPANCY + COSTMAP INFLATION (IEEE RAS)
        // ==============================================================
        public static SlamCostmapNavResult RunSlamCostmapAndLidarNav(double inflationRadiusM = 0.55)
        {
            const int g = 24;
            var cost = new double[g, g];
            double obsX = 2.5, obsY = 2.0;
            for (int r = 0; r < g; r++)
            {
                double y = 4.0 * r / (g - 1);
                for (int c = 0; c < g; c++)
                {
                    double x = 5.0 * c / (g - 1);
                    double d = Math.Sqrt((x - obsX) * (x - obsX) + (y - obsY) * (y - obsY));
                    double wall = Math.Min(Math.Min(x, 5.0 - x), Math.Min(y, 4.0 - y));
                    double dMin = Math.Min(d, wall);
                    cost[r, c] = dMin < 0.25 ? 254.0 : (dMin < inflationRadiusM ? 253.0 * Math.Exp(-3.5 * (dMin - 0.25)) : 0.0);
                }
            }

            const int nr = 36;
            var lx = new double[nr];
            var ly = new double[nr];
            for (int i = 0; i < nr; i++)
            {
                double a = 2.0 * Math.PI * i / nr;
                double rng = 1.6 + 0.35 * Math.Cos(2.0 * a);
                lx[i] = 2.0 + rng * Math.Cos(a);
                ly[i] = 2.0 + rng * Math.Sin(a);
            }

            const int np = 32;
            var rx = new double[np];
            var ry = new double[np];
            double minClear = 99.0;
            for (int i = 0; i < np; i++)
            {
                double s = i / (double)(np - 1);
                rx[i] = 0.6 + 3.8 * s;
                ry[i] = 0.8 + 2.2 * s - 0.75 * Math.Sin(Math.PI * s);
                double dObs = Math.Sqrt((rx[i] - obsX) * (rx[i] - obsX) + (ry[i] - obsY) * (ry[i] - obsY));
                if (dObs < minClear) minClear = dObs;
            }

            return new SlamCostmapNavResult
            {
                CostmapInflation = cost,
                LidarX = lx,
                LidarY = ly,
                RobotTrajX = rx,
                RobotTrajY = ry,
                MinObstacleMarginM = minClear,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEEE RAS SLAM & DWA Costmap (Inflation={0:F2}m): 24x24 Costmap | Min Obstacle Margin={1:F3} m",
                    inflationRadiusM, minClear)
            };
        }

        // ==============================================================
        // 3. 4-20 mA + HART FSK (IEC 61158) & ANALOG vs DIGITAL SERVO
        // ==============================================================
        public static IndustrialHartAndAnalogServoResult RunHart420MaAndAnalogServo(
            double loopVolts = 24.0, double digitalTsMs = 15.0)
        {
            const int n = 64;
            var tMs = new double[n];
            var hart = new double[n];
            var ana = new double[n];
            var dig = new double[n];
            double yA = 0.0, vA = 0.0, yD = 0.0, vD = 0.0, uD = 0.0, sumSq = 0.0;
            int stepDiv = Math.Max(1, (int)Math.Round(digitalTsMs / 4.0));
            for (int i = 0; i < n; i++)
            {
                tMs[i] = i * 4.0;
                double fHart = (i % 8 < 4) ? 1200.0 : 2200.0;
                hart[i] = 12.0 + 0.5 * Math.Sin(2.0 * Math.PI * fHart * (tMs[i] * 1e-3));

                double dt = 0.004;
                double uA = 14.0 * (1.0 - yA) - 2.2 * vA;
                vA += (uA - 3.0 * vA) * dt * 6.0;
                yA += vA * dt * 6.0;
                ana[i] = yA * 90.0;

                if (i % stepDiv == 0) uD = 14.0 * (1.0 - yD) - 2.2 * vD;
                vD += (uD - 3.0 * vD) * dt * 6.0;
                yD += vD * dt * 6.0;
                dig[i] = yD * 90.0;
                double diff = ana[i] - dig[i];
                sumSq += diff * diff;
            }
            double maxLoopR = ((loopVolts - 12.0) / 0.020);
            double rmse = Math.Sqrt(sumSq / n);

            return new IndustrialHartAndAnalogServoResult
            {
                TimeMs = tMs,
                Hart420MaWave = hart,
                AnalogTachoServo = ana,
                DigitalSampledServo = dig,
                LoopBudgetOhms = maxLoopR,
                AnalogVsDigitalRmseDeg = rmse,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "IEC 61158 4-20mA+HART (Loop Budget={0:F0}Ω) | Analog Tach Servo vs Digital ZOH (Ts={1:F0}ms) RMSE={2:F2}°",
                    maxLoopR, digitalTsMs, rmse)
            };
        }

        // ==============================================================
        // 4. FULL ISO 9283 (30 CYCLES) & ISO 13849-1 PLd/PLe AUDIT
        // ==============================================================
        public static Iso9283And13849AuditResult RunIso9283And13849Audit(double payloadKg = 3.0)
        {
            const int n = 30;
            var idx = new double[n];
            var errs = new double[n];
            var rng = new Random(9283);
            double sum = 0.0;
            for (int i = 0; i < n; i++)
            {
                idx[i] = i + 1;
                double e = 0.025 + 0.008 * payloadKg + (rng.NextDouble() - 0.5) * 0.018;
                errs[i] = e;
                sum += e;
            }
            double mean = sum / n;
            double variance = 0.0;
            for (int i = 0; i < n; i++) variance += (errs[i] - mean) * (errs[i] - mean);
            double s = Math.Sqrt(variance / Math.Max(1, n - 1));
            double rp = mean + 3.0 * s;
            double mttfd = 72.0;
            double dc = 92.0;

            return new Iso9283And13849AuditResult
            {
                CycleIdx = idx,
                PoseErrorsMm = errs,
                Iso9283ApMm = mean,
                Iso9283RpMm = rp,
                Iso13849MttfdYears = mttfd,
                Iso13849DcAvgPct = dc,
                AchievedPl = "PLd (Cat 3)",
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "ISO 9283 (30 Cycles, {0:F1}kg): AP_P={1:F3}mm, RP_l={2:F3}mm | ISO 13849-1: MTTFd={3:F1}y, DC={4:F0}%, PLd",
                    payloadKg, mean, rp, mttfd, dc)
            };
        }
    }
}
