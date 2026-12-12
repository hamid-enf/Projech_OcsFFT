// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / BreadboardLayout.cs
// ---------------------------------------------------------------------
// Shared 2.54 mm geometry for the 830-hole solderless breadboard. This
// is the one geometric contract used by package snapping, physical seating,
// the 3D scene and self-tests.
//
// TryGetContactLocation returns the strip identity AND the position within
// that copper strip. BreadboardSeatMap persists the actual mechanical
// insertion; BreadboardPhysicalNetworkBuilder turns it into contact and
// distributed copper resistance elements on the authoritative CircuitGraph.
// The older NetId-only mapping remains for legacy schema compatibility.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class BreadboardLayout
    {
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

        /// <summary>
        /// Finds the nearest valid centre for a two-terminal through-hole
        /// package. Both lead centres must fall on real holes. The candidate
        /// search includes the 630 terminal-field holes and all 200 rail holes.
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
                double x = FirstColumnXM + column * PitchM;
                for (int field = -1; field <= 1; field += 2)
                {
                    for (int row = 0; row < RowsPerField; row++)
                    {
                        double y = field * (FirstRowYM + row * PitchM);
                        ConsiderHole(x, y, proposed, firstOffsetX, firstOffsetY,
                            secondOffsetX, secondOffsetY, ref bestDistance,
                            ref bestX, ref bestY, ref found);
                    }
                }
            }

            // Four continuous rails, fifty contacts per rail.
            for (int column = 0; column < RailColumns; column++)
            {
                double x = FirstRailColumnXM + column * PitchM;
                ConsiderHole(x, RailTopPlusYM, proposed, firstOffsetX, firstOffsetY,
                    secondOffsetX, secondOffsetY, ref bestDistance,
                    ref bestX, ref bestY, ref found);
                ConsiderHole(x, RailTopMinusYM, proposed, firstOffsetX, firstOffsetY,
                    secondOffsetX, secondOffsetY, ref bestDistance,
                    ref bestX, ref bestY, ref found);
                ConsiderHole(x, -RailTopPlusYM, proposed, firstOffsetX, firstOffsetY,
                    secondOffsetX, secondOffsetY, ref bestDistance,
                    ref bestX, ref bestY, ref found);
                ConsiderHole(x, -RailTopMinusYM, proposed, firstOffsetX, firstOffsetY,
                    secondOffsetX, secondOffsetY, ref bestDistance,
                    ref bestX, ref bestY, ref found);
            }

            if (!found)
                return false;

            snapped = new Placement(bestX, bestY, proposed.Z, proposed.RotationRadians);
            return true;
        }

        private static void ConsiderHole(double firstHoleX, double firstHoleY,
            Placement proposed, double firstOffsetX, double firstOffsetY,
            double secondOffsetX, double secondOffsetY,
            ref double bestDistance, ref double bestX, ref double bestY,
            ref bool found)
        {
            double centreX = firstHoleX - firstOffsetX;
            double centreY = firstHoleY - firstOffsetY;
            double secondX = centreX + secondOffsetX;
            double secondY = centreY + secondOffsetY;
            if (!IsBoardHole(secondX, secondY))
                return;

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

        public static bool IsBoardHole(double x, double y)
        {
            return IsTerminalHole(x, y) || IsRailHole(x, y);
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

        public static bool IsRailHole(double x, double y)
        {
            if (!IsFinite(x) || !IsFinite(y))
                return false;

            double column = Math.Round((x - FirstRailColumnXM) / PitchM);
            if (column < 0 || column >= RailColumns)
                return false;

            double expectedX = FirstRailColumnXM + column * PitchM;
            if (Math.Abs(x - expectedX) > HoleToleranceM)
                return false;

            return Math.Abs(y - RailTopPlusYM) <= HoleToleranceM
                || Math.Abs(y - RailTopMinusYM) <= HoleToleranceM
                || Math.Abs(y + RailTopPlusYM) <= HoleToleranceM
                || Math.Abs(y + RailTopMinusYM) <= HoleToleranceM;
        }

        /// <summary>
        /// Maps a physical hole to its copper group. Five terminal holes in a
        /// column share one node, while the four fifty-hole power rails each
        /// have an independent root. Rail breaks are not modelled by this
        /// standard continuous-rail profile.
        /// </summary>
        public static bool TryGetContactNetId(double x, double y, out NetId contact)
        {
            contact = default(NetId);
            if (!IsFinite(x) || !IsFinite(y))
                return false;

            double terminalColumn = Math.Round((x - FirstColumnXM) / PitchM);
            if (terminalColumn >= 0 && terminalColumn < TerminalColumns
                && Math.Abs(x - (FirstColumnXM + terminalColumn * PitchM)) <= HoleToleranceM)
            {
                for (int row = 0; row < RowsPerField; row++)
                {
                    double yPositive = FirstRowYM + row * PitchM;
                    if (Math.Abs(y - yPositive) <= HoleToleranceM)
                    {
                        contact = new NetId("bb.tl."
                            + ((int)terminalColumn).ToString("D2", CultureInfo.InvariantCulture));
                        return true;
                    }
                    if (Math.Abs(y + yPositive) <= HoleToleranceM)
                    {
                        contact = new NetId("bb.tr."
                            + ((int)terminalColumn).ToString("D2", CultureInfo.InvariantCulture));
                        return true;
                    }
                }
            }

            double railColumn = Math.Round((x - FirstRailColumnXM) / PitchM);
            if (railColumn < 0 || railColumn >= RailColumns
                || Math.Abs(x - (FirstRailColumnXM + railColumn * PitchM)) > HoleToleranceM)
                return false;

            if (Math.Abs(y - RailTopPlusYM) <= HoleToleranceM)
                contact = new NetId("bb.rail.top.plus");
            else if (Math.Abs(y - RailTopMinusYM) <= HoleToleranceM)
                contact = new NetId("bb.rail.top.minus");
            else if (Math.Abs(y + RailTopPlusYM) <= HoleToleranceM)
                contact = new NetId("bb.rail.bottom.plus");
            else if (Math.Abs(y + RailTopMinusYM) <= HoleToleranceM)
                contact = new NetId("bb.rail.bottom.minus");
            else
                return false;

            return true;
        }

        /// <summary>
        /// Maps a physical hole to both its conductive strip and its position
        /// along that strip. This is the location-level geometry required for
        /// distributed contact and copper resistance; the older NetId-only
        /// mapping intentionally remains available for compatibility.
        /// </summary>
        public static bool TryGetContactLocation(double x, double y,
            out BreadboardContactLocation location)
        {
            return TryGetContactLocation(x, y, BreadboardWorkspace.MainBoardId,
                out location);
        }

        /// <summary>
        /// Maps a board-local physical hole to an identity that includes the
        /// owning board instance. The no-board overload remains the v4/main
        /// board compatibility path.
        /// </summary>
        public static bool TryGetContactLocation(double x, double y, BoardId boardId,
            out BreadboardContactLocation location)
        {
            location = default(BreadboardContactLocation);
            if (boardId.IsEmpty) return false;

            NetId strip;
            if (!TryGetContactNetId(x, y, out strip))
                return false;

            double terminalColumn = Math.Round((x - FirstColumnXM) / PitchM);
            if (terminalColumn >= 0 && terminalColumn < TerminalColumns
                && Math.Abs(x - (FirstColumnXM + terminalColumn * PitchM)) <= HoleToleranceM)
            {
                for (int row = 0; row < RowsPerField; row++)
                {
                    double yPositive = FirstRowYM + row * PitchM;
                    if (Math.Abs(y - yPositive) <= HoleToleranceM
                        || Math.Abs(y + yPositive) <= HoleToleranceM)
                    {
                        location = new BreadboardContactLocation(boardId, strip, row,
                            BreadboardContactKind.TerminalStrip);
                        return true;
                    }
                }
            }

            double railColumn = Math.Round((x - FirstRailColumnXM) / PitchM);
            if (railColumn >= 0 && railColumn < RailColumns
                && Math.Abs(x - (FirstRailColumnXM + railColumn * PitchM)) <= HoleToleranceM
                && (Math.Abs(y - RailTopPlusYM) <= HoleToleranceM
                    || Math.Abs(y - RailTopMinusYM) <= HoleToleranceM
                    || Math.Abs(y + RailTopPlusYM) <= HoleToleranceM
                    || Math.Abs(y + RailTopMinusYM) <= HoleToleranceM))
            {
                location = new BreadboardContactLocation(boardId, strip, (int)railColumn,
                    BreadboardContactKind.PowerRail);
                return true;
            }

            return false;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}