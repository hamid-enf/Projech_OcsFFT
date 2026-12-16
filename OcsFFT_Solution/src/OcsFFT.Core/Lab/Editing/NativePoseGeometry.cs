using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Rigid package geometry, independent of camera and solver state.</summary>
    public static class NativePoseGeometry
    {
        public const double PositionTolerance = 1e-8;
        public const double AngleTolerance = 1e-8;
        public static double Normalize(double radians)
        {
            if(!double.IsFinite(radians)) throw new ArgumentException("Finite heading required.");
            return Math.Atan2(Math.Sin(radians), Math.Cos(radians));
        }
        public static double TerminalOffset(PartFootprint footprint, int index, int count)
        {
            if(footprint == null) throw new ArgumentNullException(nameof(footprint));
            if(count < 2 || count > 64 || index < 0 || index >= count)
                throw new ArgumentException("A native inline terminal needs an index in its complete 2..64 terminal inventory.");
            return ((double)index / (count - 1) - .5) * footprint.PinPitchM;
        }
        public static ExteriorPoint Terminal(Placement pose, PartFootprint footprint, int index, int count)
        {
            PhysicalMountGeometry.RequirePose(pose);
            double along = TerminalOffset(footprint, index, count);
            return new ExteriorPoint(pose.X + along * Math.Cos(pose.RotationRadians),
                pose.Y + along * Math.Sin(pose.RotationRadians), pose.Z);
        }
        public static Placement RotateAt(Placement original, double radians, ExteriorPoint pivot)
        {
            PhysicalMountGeometry.RequirePose(original);
            if(!double.IsFinite(radians) || Math.Abs(radians) > 2 * Math.PI)
                throw new ArgumentException("One native rotation must be finite and at most one full turn.");
            double c = Math.Cos(radians);
            double s = Math.Sin(radians);
            double x = original.X - pivot.X;
            double y = original.Y - pivot.Y;
            return new Placement(pivot.X + x * c - y * s,
                pivot.Y + x * s + y * c, original.Z, Normalize(original.RotationRadians + radians));
        }
        public static bool Same(Placement first, Placement second)
        {
            PhysicalMountGeometry.RequirePose(first);
            PhysicalMountGeometry.RequirePose(second);
            return Math.Abs(first.X - second.X) <= PositionTolerance
                && Math.Abs(first.Y - second.Y) <= PositionTolerance
                && Math.Abs(first.Z - second.Z) <= PositionTolerance
                && Math.Abs(Normalize(first.RotationRadians - second.RotationRadians)) <= AngleTolerance;
        }
        public static void RequireSame(Placement requested, Placement actual, string operation)
        {
            if(!Same(requested, actual))
                throw new ArgumentException(operation + " requires the exact requested pose. A nearby snapped centre or different terminal order was not adopted.");
        }
        public static bool IsWholeTurn(double radians)
        {
            if(!double.IsFinite(radians) || Math.Abs(radians) > 2 * Math.PI)
                throw new ArgumentException("Finite bounded native turn required.");
            return Math.Abs(Normalize(radians)) < AngleTolerance;
        }
    }
}
