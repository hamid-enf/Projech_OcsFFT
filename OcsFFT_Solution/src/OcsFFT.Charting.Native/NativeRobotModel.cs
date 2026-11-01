// Offline synthetic four-joint schematic; no device, telemetry or commands.
using System;
using System.Globalization;

namespace Enf.OcsFFT.Charting.Native
{
    public struct NativeRobotPoint
    {
        public double X { get; private set; }
        public double Y { get; private set; }
        public double Z { get; private set; }
        public NativeRobotPoint(double x, double y, double z) { X = x; Y = y; Z = z; }
    }

    /// <summary>Four simulated revolute angles in radians. These artificial
    /// bounds prevent pathological demo inputs; they are NOT robot limits or
    /// safety validation. Positive pitch raises a horizontal radial link.</summary>
    public sealed class NativeRobotPose
    {
        public double Yaw { get; private set; }
        public double Shoulder { get; private set; }
        public double Elbow { get; private set; }
        public double Wrist { get; private set; }
        public NativeRobotPose(double yaw, double shoulder, double elbow, double wrist)
        {
            if (!Valid(yaw) || !Valid(shoulder) || !Valid(elbow) || !Valid(wrist))
                throw new ArgumentOutOfRangeException("angles", "Synthetic angles must be finite radians in [-π, π].");
            Yaw = yaw; Shoulder = shoulder; Elbow = elbow; Wrist = wrist;
        }
        /// <summary>Step one simulated joint by 15 degrees in radians.
        /// Out-of-demo-range values are refused, never wrapped or clamped.</summary>
        public bool TryStep(int joint, int direction, out NativeRobotPose next)
        {
            next = this;
            if (joint < 0 || joint > 3 || (direction != -1 && direction != 1)) return false;
            double yaw = Yaw, shoulder = Shoulder, elbow = Elbow, wrist = Wrist;
            double step = direction * (Math.PI / 12.0);
            if (joint == 0) yaw += step; else if (joint == 1) shoulder += step;
            else if (joint == 2) elbow += step; else wrist += step;
            if (!Valid(yaw) || !Valid(shoulder) || !Valid(elbow) || !Valid(wrist)) return false;
            next = new NativeRobotPose(yaw, shoulder, elbow, wrist); return true;
        }
        /// <summary>Parse four synthetic degree values using invariant decimal
        /// point notation, all-or-nothing. ±180 degrees is a demo numeric
        /// bound, not a physical joint limit or an authorization to move.</summary>
        public static bool TryParseDegrees(string yawText, string shoulderText, string elbowText, string wristText,
            out NativeRobotPose pose)
        {
            pose = null;
            double yaw, shoulder, elbow, wrist;
            if (!TryDegrees(yawText, out yaw) || !TryDegrees(shoulderText, out shoulder)
                || !TryDegrees(elbowText, out elbow) || !TryDegrees(wristText, out wrist)) return false;
            pose = new NativeRobotPose(yaw, shoulder, elbow, wrist); return true;
        }
        private static bool TryDegrees(string text, out double radians)
        {
            radians = double.NaN;
            double degrees;
            if (text == null || text.Length > 64
                || !double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out degrees)
                || !NativeTrace.IsFinite(degrees) || degrees < -180.0 || degrees > 180.0) return false;
            radians = (degrees / 180.0) * Math.PI;
            return true;
        }
        private static bool Valid(double v) { return NativeTrace.IsFinite(v) && v >= -Math.PI && v <= Math.PI; }
        public static NativeRobotPose DemoA { get { return new NativeRobotPose(.5, .9, -1.25, .4); } }
        public static NativeRobotPose DemoB { get { return new NativeRobotPose(-.65, 1.15, -.55, -.8); } }
    }

    /// <summary>Right-handed world = base; +Z is up, +X/+Y span the floor.
    /// Yaw rotates around +Z. Positive pitch is around the negative local
    /// tangential axis (raising +radial toward +Z). Link lengths and TCP are
    /// arbitrary scene units, not a manufacturer model or measured pose.</summary>
    public sealed class NativeRobotScene
    {
        public const double BaseHeight = .26, UpperLength = .58, ForearmLength = .44, ToolLength = .20;
        private readonly NativeRobotPoint[] _points;
        public NativeRobotPose Pose { get; private set; }
        public int PointCount { get { return _points.Length; } }
        public NativeRobotPoint PointAt(int index) { return _points[index]; }
        public NativeRobotPoint Tcp { get { return _points[4]; } }

        public NativeRobotScene(NativeRobotPose pose)
        {
            if (pose == null) throw new ArgumentNullException("pose");
            Pose = pose; _points = new NativeRobotPoint[5];
            _points[0] = new NativeRobotPoint(0, 0, 0);
            _points[1] = new NativeRobotPoint(0, 0, BaseHeight);
            double yawX = Math.Cos(pose.Yaw), yawY = Math.Sin(pose.Yaw);
            double first = pose.Shoulder, second = first + pose.Elbow, third = second + pose.Wrist;
            _points[2] = Advance(_points[1], UpperLength, first, yawX, yawY);
            _points[3] = Advance(_points[2], ForearmLength, second, yawX, yawY);
            _points[4] = Advance(_points[3], ToolLength, third, yawX, yawY);
        }
        private static NativeRobotPoint Advance(NativeRobotPoint p, double length, double angle, double yawX, double yawY)
        {
            double radial = length * Math.Cos(angle);
            return new NativeRobotPoint(p.X + radial * yawX, p.Y + radial * yawY, p.Z + length * Math.Sin(angle));
        }
    }
}
