// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / BreadboardLayout.cs
// ---------------------------------------------------------------------
// Shared 2.54 mm geometry for the 830-point solderless breadboard.
// The workbench renderer, package placement and tests must agree on this
// grid. This class answers only where package leads can physically land;
// it does not create electrical nets or infer connectivity from pixels.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class BreadboardLayout
    {
        public const double PitchM = 2.54e-3;
        public const int TerminalColumns = 63;
        public const int RowsPerField = 5;
        public const double FirstColumnXM = -(TerminalColumns - 1) * PitchM / 2.0;
        public const double FirstRowYM = 5.08e-3;
        public const double HoleToleranceM = 35.0e-6;

        /// <summary>
        /// Finds the nearest valid placement for a two-pin through-hole
        /// footprint. Both lead centres must fall on real holes. A 90-degree
        /// rotation is supported when the package pitch fits the row spacing;
        /// arbitrary angles are refused instead of drawing leads between holes.
        /// </summary>
        public static bool TrySnapPlacement(Placement proposed, PartFootprint footprint,
            out Placement snapped)
        {
            snapped = proposed;
            if (footprint == null || !(footprint.PinPitchM > 0.0))
                return false;

            double halfPitch = footprint.PinPitchM * 0.5;
            double c = Math.Cos(proposed.RotationRadians);
            double s = Math.Sin(proposed.RotationRadians);

            // The first terminal is the package's negative-X lead. Rotate its
            // local offset into the board plane before searching contact holes.
            double firstOffsetX = -halfPitch * c;
            double firstOffsetY = -halfPitch * s;
            double secondOffsetX = halfPitch * c;
            double secondOffsetY = halfPitch * s;

            double bestDistance = double.PositiveInfinity;
            double bestX = proposed.X;
            double bestY = proposed.Y;
            bool found = false;

            for (int column = 0; column < TerminalColumns; column++)
            {
                double holeX = FirstColumnXM + column * PitchM;
                for (int field = -1; field <= 1; field += 2)
                {
                    for (int row = 0; row < RowsPerField; row++)
                    {
                        double holeY = field * (FirstRowYM + row * PitchM);
                        double centreX = holeX - firstOffsetX;
                        double centreY = holeY - firstOffsetY;

                        double secondX = centreX + secondOffsetX;
                        double secondY = centreY + secondOffsetY;
                        if (!IsTerminalHole(secondX, secondY))
                            continue;

                        double dx = centreX - proposed.X;
                        double dy = centreY - proposed.Y;
                        double distance = dx * dx + dy * dy;
                        if (distance < bestDistance)
                        {
                            bestDistance = distance;
                            bestX = centreX;
                            bestY = centreY;
                            found = true;
                        }
                    }
                }
            }

            if (!found)
                return false;

            snapped = new Placement(bestX, bestY, proposed.Z, proposed.RotationRadians);
            return true;
        }

        public static bool IsTerminalHole(double x, double y)
        {
            if (!IsFinite(x) || !IsFinite(y))
                return false;

            double column = Math.Round((x - FirstColumnXM) / PitchM);
            if (column < 0 || column >= TerminalColumns)
                return false;

            double expectedX = FirstColumnXM + column * PitchM;
            if (Math.Abs(x - expectedX) > HoleToleranceM)
                return false;

            for (int field = -1; field <= 1; field += 2)
            {
                for (int row = 0; row < RowsPerField; row++)
                {
                    double expectedY = field * (FirstRowYM + row * PitchM);
                    if (Math.Abs(y - expectedY) <= HoleToleranceM)
                        return true;
                }
            }

            return false;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}