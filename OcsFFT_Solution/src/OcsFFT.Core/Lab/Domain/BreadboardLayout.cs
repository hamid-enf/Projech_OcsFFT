// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / BreadboardLayout.cs
// ---------------------------------------------------------------------
// Compatibility facade for the standard 830-point board plus the dynamic
// geometry operations shared by placement, physical seating, routing and UI.
// All custom geometry is resolved through BreadboardDefinition.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class BreadboardLayout
    {
        // Legacy constants remain as the exact standard 830-point profile.
        public const double PitchM = 2.54e-3;
        public const int TerminalColumns = 63;
        public const int RowsPerField = 5;
        public const int RailColumns = 50;
        public const double FirstColumnXM = -(TerminalColumns - 1) * PitchM / 2.0;
        public const double FirstRowYM = 5.08e-3;
        public const double FirstRailColumnXM = -(RailColumns - 1) * PitchM / 2.0;
        public const double RailTopPlusYM = 20.32e-3;
        public const double RailTopMinusYM = 22.86e-3;
        public const double HoleToleranceM = 35.0e-6;

        public static BreadboardDefinition StandardDefinition
        {
            get { return BreadboardDefinition.CreateStandard830(); }
        }

        public static bool TrySnapPlacement(Placement proposed,
            PartFootprint footprint, out Placement snapped)
        {
            return TrySnapPlacement(proposed, footprint, StandardDefinition, out snapped);
        }

        /// <summary>
        /// Snaps a supported two-terminal footprint to the nearest pair of
        /// physical holes described by this board definition. Every candidate
        /// is checked against the same strip data used by the physical solver.
        /// </summary>
        public static bool TrySnapPlacement(Placement proposed, PartFootprint footprint,
            BreadboardDefinition definition, out Placement snapped)
        {
            snapped = proposed;
            if (definition == null || footprint == null || !(footprint.PinPitchM > 0.0))
                return false;

            double halfPitch = footprint.PinPitchM * 0.5;
            double c = Math.Cos(proposed.RotationRadians);
            double s = Math.Sin(proposed.RotationRadians);
            double firstOffsetX = -halfPitch * c;
            double firstOffsetY = -halfPitch * s;
            double secondOffsetX = halfPitch * c;
            double secondOffsetY = halfPitch * s;

            double bestDistance = double.PositiveInfinity;
            double bestX = proposed.X;
            double bestY = proposed.Y;
            bool found = false;
            foreach (WireRoutePoint point in definition.EnumerateHolePoints(0.0))
            {
                double centreX = point.X - firstOffsetX;
                double centreY = point.Y - firstOffsetY;
                double secondX = centreX + secondOffsetX;
                double secondY = centreY + secondOffsetY;
                if (!definition.TryGetContactLocation(secondX, secondY,
                    BreadboardWorkspace.MainBoardId, out BreadboardContactLocation ignored))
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

            if (!found) return false;
            snapped = new Placement(bestX, bestY, proposed.Z, proposed.RotationRadians);
            return true;
        }

        public static bool IsBoardHole(double x, double y)
        {
            return IsBoardHole(x, y, StandardDefinition);
        }

        public static bool IsBoardHole(double x, double y, BreadboardDefinition definition)
        {
            return definition != null && definition.TryGetContactLocation(
                x, y, BreadboardWorkspace.MainBoardId, out BreadboardContactLocation ignored);
        }

        public static bool IsTerminalHole(double x, double y)
        {
            return IsTerminalHole(x, y, StandardDefinition);
        }

        public static bool IsTerminalHole(double x, double y, BreadboardDefinition definition)
        {
            return definition != null
                && definition.TryGetContactLocation(x, y, BreadboardWorkspace.MainBoardId,
                    out BreadboardContactLocation location)
                && location.Kind == BreadboardContactKind.TerminalStrip;
        }

        public static bool IsRailHole(double x, double y)
        {
            return IsRailHole(x, y, StandardDefinition);
        }

        public static bool IsRailHole(double x, double y, BreadboardDefinition definition)
        {
            return definition != null
                && definition.TryGetContactLocation(x, y, BreadboardWorkspace.MainBoardId,
                    out BreadboardContactLocation location)
                && location.Kind == BreadboardContactKind.PowerRail;
        }

        /// <summary>Legacy standard-board strip id mapping.</summary>
        public static bool TryGetContactNetId(double x, double y, out NetId contact)
        {
            return TryGetContactNetId(x, y, StandardDefinition, out contact);
        }

        public static bool TryGetContactNetId(double x, double y,
            BreadboardDefinition definition, out NetId contact)
        {
            contact = default(NetId);
            if (definition == null || !definition.TryGetContactLocation(
                x, y, BreadboardWorkspace.MainBoardId, out BreadboardContactLocation location))
                return false;
            contact = location.StripId;
            return true;
        }

        public static bool TryGetContactLocation(double x, double y,
            out BreadboardContactLocation location)
        {
            return TryGetContactLocation(x, y, BreadboardWorkspace.MainBoardId, out location);
        }

        public static bool TryGetContactLocation(double x, double y, BoardId boardId,
            out BreadboardContactLocation location)
        {
            return TryGetContactLocation(x, y, boardId, StandardDefinition, out location);
        }

        public static bool TryGetContactLocation(double x, double y, BoardId boardId,
            BreadboardDefinition definition, out BreadboardContactLocation location)
        {
            if (definition == null)
            {
                location = default(BreadboardContactLocation);
                return false;
            }
            return definition.TryGetContactLocation(x, y, boardId, out location);
        }
    }
}
