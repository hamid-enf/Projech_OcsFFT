using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public readonly struct WorkbenchCameraPoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public WorkbenchCameraPoint(double x, double y, double z)
        {
            if(!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                throw new ArgumentOutOfRangeException(nameof(x), "Finite camera coordinates required.");
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>Viewport-only camera state; never serialized as circuit state.</summary>
    public sealed class WorkbenchCameraPose
    {
        public const double MinimumDistance = .055;
        public const double MaximumDistance = 100;
        public const double MinimumPitch = 5;
        public const double MaximumPitch = 88.5;
        public WorkbenchCameraPoint Target { get; }
        public WorkbenchCameraPoint Eye { get; }
        public WorkbenchCameraPoint Look { get; }
        public WorkbenchCameraPoint Up { get; }
        public double Distance { get; }
        public double YawDegrees { get; }
        public double PitchDegrees { get; }

        public WorkbenchCameraPose(WorkbenchCameraPoint target, double distance,
            double yawDegrees, double pitchDegrees)
        {
            RequireFinite(target.X, nameof(target));
            RequireFinite(target.Y, nameof(target));
            RequireFinite(target.Z, nameof(target));
            RequireFinite(distance, nameof(distance));
            RequireFinite(yawDegrees, nameof(yawDegrees));
            RequireFinite(pitchDegrees, nameof(pitchDegrees));
            Target = target;
            Distance = Math.Clamp(distance, MinimumDistance, MaximumDistance);
            // Reduce before converting to radians, avoiding overflow for large
            // finite represented angles and preserving navigation equivalence.
            YawDegrees = yawDegrees % 360;
            PitchDegrees = Math.Clamp(pitchDegrees, MinimumPitch, MaximumPitch);
            double yaw = YawDegrees * Math.PI / 180;
            double pitch = PitchDegrees * Math.PI / 180;
            double horizontal = Distance * Math.Cos(pitch);
            double x = horizontal * Math.Cos(yaw);
            double y = horizontal * Math.Sin(yaw);
            double z = Distance * Math.Sin(pitch);
            Eye = new WorkbenchCameraPoint(Target.X + x, Target.Y + y, Target.Z + z);
            Look = new WorkbenchCameraPoint(-x, -y, -z);
            // Project world-up continuously into the camera plane. The
            // previous hard switch at 84 degrees changed roll by nearly 90°
            // in one mouse increment. This basis stays unit length and
            // perpendicular to Look all the way to MaximumPitch.
            Up = new WorkbenchCameraPoint(
                -Math.Sin(pitch) * Math.Cos(yaw),
                -Math.Sin(pitch) * Math.Sin(yaw),
                Math.Cos(pitch));
        }

        private static void RequireFinite(double value, string name)
        {
            if(!double.IsFinite(value)) throw new ArgumentOutOfRangeException(name);
        }

        public WorkbenchCameraPose Retarget(WorkbenchCameraPoint target)
        {
            return new WorkbenchCameraPose(target, Distance, YawDegrees, PitchDegrees);
        }

        public WorkbenchCameraPose Zoom(double factor)
        {
            if(!double.IsFinite(factor) || factor <= 0)
                throw new ArgumentOutOfRangeException(nameof(factor));
            double distance = factor > MaximumDistance / Distance
                ? MaximumDistance : Distance * factor;
            return new WorkbenchCameraPose(Target, distance, YawDegrees, PitchDegrees);
        }

        public WorkbenchCameraPose Orbit(double yawDelta, double pitchDelta)
        {
            RequireFinite(yawDelta, nameof(yawDelta));
            RequireFinite(pitchDelta, nameof(pitchDelta));
            double yaw = YawDegrees + yawDelta % 360;
            double pitch;
            if(pitchDelta > MaximumPitch - PitchDegrees) pitch = MaximumPitch;
            else if(pitchDelta < MinimumPitch - PitchDegrees) pitch = MinimumPitch;
            else pitch = PitchDegrees + pitchDelta;
            return new WorkbenchCameraPose(Target, Distance, yaw, pitch);
        }
    }
}
