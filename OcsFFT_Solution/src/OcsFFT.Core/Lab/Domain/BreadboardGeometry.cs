using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Mechanical geometry only. No renderer or electrical state.</summary>
    public static class BreadboardGeometry
    {
        /// <summary>Separating-axis test of the two oriented board outlines.
        /// Touching edges are allowed; overlapping interiors are not.</summary>
        public static bool Overlaps(BreadboardDefinition a, Placement pa,
            BreadboardDefinition b, Placement pb)
        {
            if (a == null || b == null) throw new ArgumentNullException();
            double[] angles = { pa.RotationRadians, pa.RotationRadians + Math.PI / 2,
                pb.RotationRadians, pb.RotationRadians + Math.PI / 2 };
            foreach (double angle in angles)
            {
                double x = Math.Cos(angle), y = Math.Sin(angle);
                double distance = Math.Abs((pb.X - pa.X) * x + (pb.Y - pa.Y) * y);
                double ra = Radius(a, pa, angle);
                double rb = Radius(b, pb, angle);
                if (distance >= ra + rb - 1e-9) return false;
            }
            return true;
        }

        private static double Radius(BreadboardDefinition d, Placement p, double axis)
        {
            double relative = p.RotationRadians - axis;
            return Math.Abs(Math.Cos(relative)) * d.WidthM / 2
                + Math.Abs(Math.Sin(relative)) * d.DepthM / 2;
        }

        /// <summary>Construct a regular custom board. Margins are derived from
        /// the hole lattice, never by stretching an 830-point board texture.</summary>
        public static BreadboardDefinition CreateRegular(string id, string name,
            int columns, int rows, int rails, int railColumns, double pitch,
            double width, double depth, double height)
        {
            double trench = pitch * 3;
            double terminalEdge = trench / 2 + pitch / 2 + (rows - 1) * pitch;
            double firstRail = terminalEdge + pitch * 2;
            return new BreadboardDefinition(id, name, columns, rows, pitch, rails,
                railColumns, width, depth, height, trench,
                Math.Min(0.00055, pitch * 0.22), firstRail, pitch);
        }
    }
}
