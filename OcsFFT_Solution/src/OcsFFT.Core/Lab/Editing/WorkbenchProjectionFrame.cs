using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Frozen horizontal-FOV perspective basis. It is shared by workbench
    /// picking tools so a failed or non-finite ray never becomes a saved pose.
    /// Vectors are represented by ExteriorPoint values but carry no units until
    /// combined with the camera position. No WPF or camera mutation is involved.
    /// </summary>
    public sealed class WorkbenchProjectionFrame
    {
        private readonly ExteriorPoint _forward;
        private readonly ExteriorPoint _right;
        private readonly ExteriorPoint _screenUp;
        private readonly double _tangent;
        private readonly double _aspect;
        public ExteriorPoint Position { get; }
        public ExteriorPoint LookDirection { get; }
        public ExteriorPoint UpDirection { get; }
        public double FieldOfViewDegrees { get; }
        public double Width { get; }
        public double Height { get; }
        public const double ParallelTolerance = 1e-10;

        private WorkbenchProjectionFrame(ExteriorPoint position, ExteriorPoint look,
            ExteriorPoint up, double fov, double width, double height,
            ExteriorPoint forward, ExteriorPoint right, ExteriorPoint screenUp)
        {
            Position = position;
            LookDirection = look;
            UpDirection = up;
            FieldOfViewDegrees = fov;
            Width = width;
            Height = height;
            _forward = forward;
            _right = right;
            _screenUp = screenUp;
            _tangent = Math.Tan(fov * Math.PI / 360);
            _aspect = width / height;
        }

        private static bool Normalize(double x, double y, double z, out ExteriorPoint vector)
        {
            vector = default(ExteriorPoint);
            double scale = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
            if(!double.IsFinite(scale) || scale == 0) return false;
            // Scaling first avoids overflow for long camera target vectors and
            // underflow for very short but otherwise well-defined directions.
            x /= scale;
            y /= scale;
            z /= scale;
            double length = Math.Sqrt(x * x + y * y + z * z);
            if(!double.IsFinite(length) || length == 0) return false;
            vector = new ExteriorPoint(x / length, y / length, z / length);
            return true;
        }

        private static bool CrossNormalized(ExteriorPoint a, ExteriorPoint b, out ExteriorPoint vector)
        {
            return Normalize(a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X, out vector);
        }

        public static bool TryCreate(ExteriorPoint position, ExteriorPoint look, ExteriorPoint up,
            double fieldOfViewDegrees, double width, double height, out WorkbenchProjectionFrame frame)
        {
            frame = null;
            if(!double.IsFinite(width) || !double.IsFinite(height)
                || width <= 1 || height <= 1
                || width > WorkbenchDragInput.MaximumViewportExtent
                || height > WorkbenchDragInput.MaximumViewportExtent
                || !double.IsFinite(fieldOfViewDegrees)
                || fieldOfViewDegrees <= 0 || fieldOfViewDegrees >= 180)
                return false;
            if(!Normalize(look.X, look.Y, look.Z, out var forward)) return false;
            // The lab camera is upright in world Z. At the vertical pole its
            // actual UpDirection supplies the otherwise undefined azimuth.
            var vertical = new ExteriorPoint(0, 0, 1);
            ExteriorPoint right;
            double horizontal = Math.Sqrt(forward.X * forward.X + forward.Y * forward.Y);
            if(horizontal < 1e-9)
            {
                if(!Normalize(up.X, up.Y, up.Z, out var normalizedUp)
                    || !CrossNormalized(forward, normalizedUp, out right)) return false;
            }
            else if(!CrossNormalized(forward, vertical, out right)) return false;
            if(!CrossNormalized(right, forward, out var screenUp)) return false;
            frame = new WorkbenchProjectionFrame(position, look, up, fieldOfViewDegrees,
                width, height, forward, right, screenUp);
            return true;
        }

        public bool Matches(WorkbenchProjectionFrame other)
        {
            return other != null && Equal(Position, other.Position)
                && Equal(LookDirection, other.LookDirection)
                && Equal(UpDirection, other.UpDirection)
                && FieldOfViewDegrees == other.FieldOfViewDegrees
                && Width == other.Width && Height == other.Height;
        }

        private static bool Equal(ExteriorPoint first, ExteriorPoint second)
        {
            return first.X == second.X && first.Y == second.Y && first.Z == second.Z;
        }

        public bool TryProject(double pointerX, double pointerY, double planeZ, out ExteriorPoint world)
        {
            world = default(ExteriorPoint);
            if(!double.IsFinite(pointerX) || !double.IsFinite(pointerY) || !double.IsFinite(planeZ))
                return false;
            double nx = pointerX / Width * 2 - 1;
            double ny = 1 - pointerY / Height * 2;
            double horizontal = nx * _tangent;
            double vertical = ny * _tangent / _aspect;
            if(!Normalize(_forward.X + _right.X * horizontal + _screenUp.X * vertical,
                _forward.Y + _right.Y * horizontal + _screenUp.Y * vertical,
                _forward.Z + _right.Z * horizontal + _screenUp.Z * vertical, out var direction))
                return false;
            if(Math.Abs(direction.Z) < ParallelTolerance) return false;
            double distance = (planeZ - Position.Z) / direction.Z;
            if(!double.IsFinite(distance) || distance <= 0) return false;
            double x = Position.X + direction.X * distance;
            double y = Position.Y + direction.Y * distance;
            if(!double.IsFinite(x) || !double.IsFinite(y)) return false;
            // Exact plane Z avoids accumulated projection error masquerading as
            // a different drag plane in the frozen pointer-input state machine.
            world = new ExteriorPoint(x, y, planeZ);
            return true;
        }
    }
}
