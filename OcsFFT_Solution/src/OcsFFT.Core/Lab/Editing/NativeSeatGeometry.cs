using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Read-only mechanical coordinate helpers, not contact creation.</summary>
    public static class NativeSeatGeometry
    {
        /// <summary>
        /// Physical air gap between a through-hole package underside and the
        /// breadboard top. Taller cans receive a larger standoff so their real
        /// leads remain visually legible instead of disappearing into the body.
        /// This is a package mounting dimension, not an electrical parameter.
        /// </summary>
        public static double BodyStandOff(PartFootprint footprint)
        {
            if(footprint==null) throw new ArgumentNullException(nameof(footprint));
            return Math.Clamp(footprint.BodyHeightM*.25,.0015,.0030);
        }

        public static double BodyHeight(PartFootprint footprint, int terminalCount)
        {
            if(footprint == null) throw new ArgumentNullException(nameof(footprint));
            if(terminalCount < 2 || terminalCount > 64)
                throw new ArgumentException("Complete supported native terminal count required.");
            return footprint.AxialLeads && terminalCount == 2
                ? Math.Max(.002, footprint.BodyHeightM / 2 + .0007)
                : footprint.BodyHeightM / 2 + BodyStandOff(footprint);
        }
        /// <summary>
        /// Previous saved projects used a fixed 1.2 mm radial-package stand-off.
        /// Keep that exact insertion plane readable while new insertions use the
        /// package-proportional stand-off above. This is a persistence-compatibility
        /// allowance, not a second preferred placement height.
        /// </summary>
        public static double LegacyBodyHeight(PartFootprint footprint,int terminalCount)
        {
            if(footprint==null) throw new ArgumentNullException(nameof(footprint));
            if(terminalCount<2||terminalCount>64)
                throw new ArgumentException("Complete supported native terminal count required.");
            return footprint.AxialLeads&&terminalCount==2
                ?Math.Max(.002,footprint.BodyHeightM/2+.0007)
                :footprint.BodyHeightM/2+.0012;
        }

        public static bool TryExactHole(BreadboardInstance board, ExteriorPoint point,
            out BreadboardContactLocation hole)
        {
            if(board == null) throw new ArgumentNullException(nameof(board));
            if(!board.TryGetContactLocationFromWorld(point.X, point.Y, out hole)) return false;
            var centre = HoleCentre(board, hole);
            return Math.Abs(centre.X - point.X) <= NativePoseGeometry.PositionTolerance
                && Math.Abs(centre.Y - point.Y) <= NativePoseGeometry.PositionTolerance;
        }
        public static ExteriorPoint HoleCentre(BreadboardInstance board, BreadboardContactLocation hole)
        {
            if(board == null) throw new ArgumentNullException(nameof(board));
            if(hole.BoardId != board.Id || !board.Definition.TryGetHolePosition(hole, out var x, out var y))
                throw new ArgumentException("Aperture must belong to this explicit board instance.");
            board.LocalToWorld(x, y, 0, out var wx, out var wy, out var wz);
            return new ExteriorPoint(wx, wy, wz);
        }
        public static Placement AtTerminal(BreadboardInstance board, PartFootprint footprint,
            int terminalCount, int terminalIndex, BreadboardContactLocation hole, double heading)
        {
            if(!double.IsFinite(heading)) throw new ArgumentException("Finite absolute heading required.");
            var centre = HoleCentre(board, hole);
            double along = NativePoseGeometry.TerminalOffset(footprint, terminalIndex, terminalCount);
            return new Placement(centre.X - along * Math.Cos(heading),
                centre.Y - along * Math.Sin(heading), centre.Z + BodyHeight(footprint, terminalCount),
                NativePoseGeometry.Normalize(heading));
        }
        public static bool SameAperture(BreadboardWorkspace boards, BreadboardContactLocation first,
            BreadboardContactLocation second)
        {
            if(boards == null) throw new ArgumentNullException(nameof(boards));
            if(!first.Equals(second)) return false;
            return boards.TryGet(first.BoardId, out var board)
                && board.Definition.TryGetHolePosition(first, out _, out _);
        }
        public static bool IsAtInsertionHeight(BreadboardInstance board, PartFootprint footprint,
            int terminalCount, Placement pose)
        {
            if(board == null) throw new ArgumentNullException(nameof(board));
            PhysicalMountGeometry.RequirePose(pose);
            double relative=pose.Z-board.Placement.Z;
            return Math.Abs(relative-BodyHeight(footprint,terminalCount))
                    <=NativePoseGeometry.PositionTolerance
                ||Math.Abs(relative-LegacyBodyHeight(footprint,terminalCount))
                    <=NativePoseGeometry.PositionTolerance;
        }
    }
}
