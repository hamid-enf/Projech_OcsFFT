// =====================================================================
// ENF OcsFFT — Core / Robotics / RobotSafetyAndTelemetry.cs
// ---------------------------------------------------------------------
// LX-30.4, 30.5 & 30.6: Renderer-neutral IRobotSceneRenderer interface,
// mandatory RobotSafetyProfile (soft joint limits + E-Stop), and
// RobotFrame / RobotTelemetryLog JSON & CSV round-trip.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Robotics
{
    public interface IRobotSceneRenderer
    {
        void SetLinkLengths(double[] lengths);
        void UpdateJoints(double[] anglesRad);
        void DrawWorkspace(Point2D[] reachableBoundary);
        void DrawTrajectory(IReadOnlyList<Point2D> path);
        void DrawCartesianTarget(double x, double y, double? z = null);
        void Invalidate();
    }

    public sealed class NullRobotSceneRenderer : IRobotSceneRenderer
    {
        public double[] LastLengths { get; private set; }
        public double[] LastAngles { get; private set; }
        public Point2D[] LastWorkspace { get; private set; }
        public IReadOnlyList<Point2D> LastPath { get; private set; }
        public double LastTargetX { get; private set; }
        public double LastTargetY { get; private set; }
        public int InvalidateCount { get; private set; }

        public void SetLinkLengths(double[] lengths) { LastLengths = lengths; }
        public void UpdateJoints(double[] anglesRad) { LastAngles = anglesRad; }
        public void DrawWorkspace(Point2D[] reachableBoundary) { LastWorkspace = reachableBoundary; }
        public void DrawTrajectory(IReadOnlyList<Point2D> path) { LastPath = path; }
        public void DrawCartesianTarget(double x, double y, double? z = null) { LastTargetX = x; LastTargetY = y; }
        public void Invalidate() { InvalidateCount++; }
    }

    [Flags]
    public enum RobotStatusFlags : byte
    {
        None = 0,
        EStop = 1,
        JointLimit = 2,
        VelocityLimit = 4,
        Fault = 8
    }

    public sealed class SafetyCheckResult
    {
        public bool Allowed;
        public string Reason = "";
        public double[] ClampedCommandDeg = new double[0];
        public RobotStatusFlags StatusFlags;
    }

    public sealed class RobotSafetyProfile
    {
        public double[] JointMinDeg = { -180.0, -155.0 };
        public double[] JointMaxDeg = { 180.0, 155.0 };
        public double[] MaxVelocityDegPerSec = { 180.0, 180.0 };
        public double MaxCurrentA = 0.0; // LOCKED until physical hardware driver exists
        public bool EStopActive;
        public double MaxPwmDutyCycle;
        public double[] LastSafeOutput = new double[0];

        public void TriggerEStop()
        {
            EStopActive = true;
            for (int i = 0; i < LastSafeOutput.Length; i++) LastSafeOutput[i] = 0.0;
        }

        public void ClearEStop()
        {
            EStopActive = false;
        }

        public SafetyCheckResult CheckJointCommand(double[] targetDeg, double[] currentDeg, double dt)
        {
            if (targetDeg == null) throw new ArgumentNullException("targetDeg");
            double[] safeFallback = currentDeg != null && currentDeg.Length == targetDeg.Length
                ? (double[])currentDeg.Clone()
                : new double[targetDeg.Length];
            for (int j = 0; j < safeFallback.Length; j++)
            {
                if (double.IsNaN(safeFallback[j]) || double.IsInfinity(safeFallback[j])) safeFallback[j] = 0.0;
            }

            if (EStopActive)
            {
                LastSafeOutput = new double[targetDeg.Length];
                return new SafetyCheckResult
                {
                    Allowed = false,
                    Reason = "E-Stop active — all outputs forced to zero.",
                    ClampedCommandDeg = safeFallback,
                    StatusFlags = RobotStatusFlags.EStop
                };
            }

            if (double.IsNaN(dt) || double.IsInfinity(dt) || !(dt > 0.0))
            {
                return new SafetyCheckResult
                {
                    Allowed = false,
                    Reason = "Non-positive or non-finite dt is not allowed.",
                    ClampedCommandDeg = safeFallback,
                    StatusFlags = RobotStatusFlags.Fault
                };
            }

            for (int j = 0; j < targetDeg.Length; j++)
            {
                double tgt = targetDeg[j];
                if (double.IsNaN(tgt) || double.IsInfinity(tgt))
                {
                    return new SafetyCheckResult
                    {
                        Allowed = false,
                        Reason = "Joint " + (j + 1) + " target is non-finite.",
                        ClampedCommandDeg = safeFallback,
                        StatusFlags = RobotStatusFlags.Fault
                    };
                }
                if (currentDeg != null && j < currentDeg.Length
                    && (double.IsNaN(currentDeg[j]) || double.IsInfinity(currentDeg[j])))
                {
                    return new SafetyCheckResult
                    {
                        Allowed = false,
                        Reason = "Joint " + (j + 1) + " current position is non-finite.",
                        ClampedCommandDeg = safeFallback,
                        StatusFlags = RobotStatusFlags.Fault
                    };
                }
                if (j < JointMinDeg.Length && j < JointMaxDeg.Length && JointMinDeg[j] > JointMaxDeg[j])
                {
                    return new SafetyCheckResult
                    {
                        Allowed = false,
                        Reason = "Joint " + (j + 1) + " limit range is inverted.",
                        ClampedCommandDeg = safeFallback,
                        StatusFlags = RobotStatusFlags.Fault
                    };
                }
                if (j < JointMinDeg.Length && tgt < JointMinDeg[j])
                {
                    return new SafetyCheckResult
                    {
                        Allowed = false,
                        Reason = "Joint " + (j + 1) + " below minimum limit (" + JointMinDeg[j] + " deg).",
                        ClampedCommandDeg = safeFallback,
                        StatusFlags = RobotStatusFlags.JointLimit
                    };
                }
                if (j < JointMaxDeg.Length && tgt > JointMaxDeg[j])
                {
                    return new SafetyCheckResult
                    {
                        Allowed = false,
                        Reason = "Joint " + (j + 1) + " above maximum limit (" + JointMaxDeg[j] + " deg).",
                        ClampedCommandDeg = safeFallback,
                        StatusFlags = RobotStatusFlags.JointLimit
                    };
                }
                if (currentDeg != null && j < currentDeg.Length && j < MaxVelocityDegPerSec.Length)
                {
                    double maxVel = MaxVelocityDegPerSec[j];
                    if (double.IsNaN(maxVel) || double.IsInfinity(maxVel) || maxVel < 0.0)
                    {
                        return new SafetyCheckResult
                        {
                            Allowed = false,
                            Reason = "Joint " + (j + 1) + " velocity limit is invalid.",
                            ClampedCommandDeg = safeFallback,
                            StatusFlags = RobotStatusFlags.Fault
                        };
                    }
                    // Bounded revolute joints execute unwrapped linear travel, never modular 360 shortcut
                    double diff = Math.Abs(tgt - currentDeg[j]);
                    double vel = diff / dt;
                    if (vel > maxVel + 1e-6)
                    {
                        return new SafetyCheckResult
                        {
                            Allowed = false,
                            Reason = "Joint " + (j + 1) + " velocity " + vel.ToString("0.#", CultureInfo.InvariantCulture)
                                + " deg/s exceeds limit (" + maxVel + " deg/s).",
                            ClampedCommandDeg = safeFallback,
                            StatusFlags = RobotStatusFlags.VelocityLimit
                        };
                    }
                }
            }

            return new SafetyCheckResult
            {
                Allowed = true,
                ClampedCommandDeg = (double[])targetDeg.Clone(),
                StatusFlags = RobotStatusFlags.None
            };
        }
    }

    public sealed class RobotFrame
    {
        public double Timestamp;
        public double[] JointAngles = new double[0];
        public double[] JointVelocities = new double[0];
        public double[] JointCurrents = new double[0];
        public double[] CartesianPos = new double[0];
        public double[] PidError = new double[0];
        public double[] PidOutput = new double[0];
        public RobotStatusFlags StatusFlags;
    }

    public sealed class RobotTelemetryLog
    {
        public List<RobotFrame> Frames = new List<RobotFrame>();

        public string ToJson()
        {
            var list = new List<object>(Frames.Count);
            for (int i = 0; i < Frames.Count; i++)
            {
                RobotFrame f = Frames[i];
                list.Add(new Dictionary<string, object>
                {
                    { "t", f.Timestamp },
                    { "q", f.JointAngles },
                    { "qd", f.JointVelocities },
                    { "i", f.JointCurrents },
                    { "xyz", f.CartesianPos },
                    { "err", f.PidError },
                    { "u", f.PidOutput },
                    { "flags", (int)f.StatusFlags }
                });
            }
            return Json.Write(new Dictionary<string, object> { { "frames", list } });
        }

        public static RobotTelemetryLog FromJson(string jsonText)
        {
            var log = new RobotTelemetryLog();
            if (string.IsNullOrWhiteSpace(jsonText)) return log;
            var root = Json.Read(jsonText) as Dictionary<string, object>;
            object framesObj;
            if (root == null || !root.TryGetValue("frames", out framesObj)) return log;
            var arr = framesObj as object[];
            if (arr == null)
            {
                var listObj = framesObj as System.Collections.ArrayList;
                if (listObj != null) arr = listObj.ToArray();
            }
            if (arr == null) return log;

            for (int i = 0; i < arr.Length; i++)
            {
                var d = arr[i] as Dictionary<string, object>;
                if (d == null) continue;
                log.Frames.Add(new RobotFrame
                {
                    Timestamp = ReadDbl(d, "t", 0.0),
                    JointAngles = ReadDoubleArr(d, "q"),
                    JointVelocities = ReadDoubleArr(d, "qd"),
                    JointCurrents = ReadDoubleArr(d, "i"),
                    CartesianPos = ReadDoubleArr(d, "xyz"),
                    PidError = ReadDoubleArr(d, "err"),
                    PidOutput = ReadDoubleArr(d, "u"),
                    StatusFlags = (RobotStatusFlags)ReadInt(d, "flags", 0)
                });
            }
            return log;
        }

        private static double ReadDbl(Dictionary<string, object> d, string key, double def)
        {
            object o;
            if (d != null && d.TryGetValue(key, out o) && o != null)
            {
                try { return Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        private static int ReadInt(Dictionary<string, object> d, string key, int def)
        {
            object o;
            if (d != null && d.TryGetValue(key, out o) && o != null)
            {
                try { return Convert.ToInt32(o, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        public string ToCsv()
        {
            var sb = new StringBuilder();
            sb.AppendLine("t,q1,q2,x,y,err0,u0,flags");
            for (int i = 0; i < Frames.Count; i++)
            {
                RobotFrame f = Frames[i];
                double q1 = f.JointAngles.Length > 0 ? f.JointAngles[0] : 0.0;
                double q2 = f.JointAngles.Length > 1 ? f.JointAngles[1] : 0.0;
                double x = f.CartesianPos.Length > 0 ? f.CartesianPos[0] : 0.0;
                double y = f.CartesianPos.Length > 1 ? f.CartesianPos[1] : 0.0;
                double e0 = f.PidError.Length > 0 ? f.PidError[0] : 0.0;
                double u0 = f.PidOutput.Length > 0 ? f.PidOutput[0] : 0.0;
                sb.Append(f.Timestamp.ToString("G9", CultureInfo.InvariantCulture)).Append(',')
                  .Append(q1.ToString("G9", CultureInfo.InvariantCulture)).Append(',')
                  .Append(q2.ToString("G9", CultureInfo.InvariantCulture)).Append(',')
                  .Append(x.ToString("G9", CultureInfo.InvariantCulture)).Append(',')
                  .Append(y.ToString("G9", CultureInfo.InvariantCulture)).Append(',')
                  .Append(e0.ToString("G9", CultureInfo.InvariantCulture)).Append(',')
                  .Append(u0.ToString("G9", CultureInfo.InvariantCulture)).Append(',')
                  .AppendLine(((int)f.StatusFlags).ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static double[] ReadDoubleArr(Dictionary<string, object> d, string key)
        {
            object o;
            if (!d.TryGetValue(key, out o) || o == null) return new double[0];
            var list = o as System.Collections.IList;
            if (list == null) return new double[0];
            var res = new double[list.Count];
            for (int i = 0; i < list.Count; i++)
                res[i] = Convert.ToDouble(list[i], CultureInfo.InvariantCulture);
            return res;
        }
    }
}
