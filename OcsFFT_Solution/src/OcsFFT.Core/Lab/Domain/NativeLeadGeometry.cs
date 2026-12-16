using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum NativeLeadContactDisplay { Free, ActualSeat, InvalidSavedSeat, LegacyIdeal }

    /// <summary>Exterior lead routing only. It never seats or connects a pin.</summary>
    public sealed class NativeLeadGeometry
    {
        public PinId Pin { get; }
        public int Index { get; }
        public ExteriorPoint BodyExit { get; }
        public ExteriorPoint Tip { get; }
        public IReadOnlyList<ExteriorPoint> Path { get; }
        public double Radius { get; }
        public NativeLeadContactDisplay Contact { get; }
        public BreadboardContactLocation? Seat { get; }
        public string Notice { get; }
        public double Length { get; }
        public const double SeatedTipHeight = .00017;
        public const double MinimumFreeLeg = .0015;
        private NativeLeadGeometry(ComponentInstance component, PartFootprint footprint,
            Placement pose, int index, BreadboardSeatMap seats, BreadboardWorkspace boards,
            NetId assignedNet, bool allowLegacyIdeal)
        {
            if(component == null) throw new ArgumentNullException(nameof(component));
            if(footprint == null) throw new ArgumentNullException(nameof(footprint));
            PhysicalMountGeometry.RequirePose(pose);
            double along = NativePoseGeometry.TerminalOffset(footprint, index, component.Pins.Count);
            Index = index;
            Pin = PinId.Of(component.Id, component.Pins[index].Name);
            Radius = footprint.LeadDiameterM * .5;
            double exitX = footprint.AxialLeads ? Math.Sign(along) * footprint.BodyLengthM * .5 : along;
            double exitZ = footprint.AxialLeads ? 0 : -footprint.BodyHeightM * .5;
            if(!footprint.AxialLeads)
                exitX = Math.Clamp(along, -footprint.BodyLengthM * .38, footprint.BodyLengthM * .38);
            if(footprint.Style == FootprintStyle.RadialDisc)
            {
                double normalized = Math.Clamp(exitX / (footprint.BodyLengthM * .5), -1, 1);
                exitZ = -footprint.BodyHeightM * .5 * Math.Sqrt(Math.Max(0, 1 - normalized * normalized));
            }
            BodyExit = new ExteriorPoint(exitX, 0, exitZ).World(pose);
            var bend = new ExteriorPoint(along, 0, exitZ).World(pose);
            double freeLeg = Math.Max(MinimumFreeLeg, footprint.LeadDiameterM * 4);
            double tipZ = bend.Z - freeLeg;
            bool saved = seats != null && seats.TryGet(Pin, out _);
            Contact = saved ? NativeLeadContactDisplay.InvalidSavedSeat : NativeLeadContactDisplay.Free;
            Notice = saved ? "Saved seat does not align with this displayed pose; a seated lead is not claimed."
                : "Free exterior lead relative to its package, not a wire reaching the world floor.";
            if(saved)
            {
                seats.TryGet(Pin, out var location);
                if(Aligned(boards, location, bend, footprint, pose, out var board))
                {
                    Contact = NativeLeadContactDisplay.ActualSeat;
                    Seat = location;
                    tipZ = board.Placement.Z + SeatedTipHeight;
                    Notice = "Lead tip follows its exact saved actual aperture on the owning board.";
                }
            }
            else if(allowLegacyIdeal && !assignedNet.IsEmpty
                && assignedNet.Value.StartsWith("bb.", StringComparison.Ordinal)
                && boards != null && boards.TryGet(BreadboardWorkspace.MainBoardId, out var legacy)
                && legacy.TryGetContactLocationFromWorld(bend.X, bend.Y, out _))
            {
                Contact = NativeLeadContactDisplay.LegacyIdeal;
                tipZ = legacy.Placement.Z + SeatedTipHeight;
                Notice = "Legacy ideal bb.* visual only; no actual physical seat is created or certified.";
            }
            Tip = new ExteriorPoint(bend.X, bend.Y, tipZ);
            var path = new List<ExteriorPoint>();
            Add(BodyExit);
            Add(bend);
            Add(Tip);
            Path = new ReadOnlyCollection<ExteriorPoint>(path.ToArray());
            double length = 0;
            for(int i = 1; i < path.Count; i++) length += Distance(path[i - 1], path[i]);
            Length = length;
            void Add(ExteriorPoint point)
            {
                if(path.Count == 0 || Distance(path[path.Count - 1], point) > 1e-12) path.Add(point);
            }
        }
        private static double Distance(ExteriorPoint a, ExteriorPoint b)
        {
            double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
            return Math.Sqrt(x * x + y * y + z * z);
        }
        private static bool Aligned(BreadboardWorkspace boards, BreadboardContactLocation location,
            ExteriorPoint bend, PartFootprint footprint, Placement pose, out BreadboardInstance board)
        {
            board = null;
            if(boards == null || !boards.TryGet(location.BoardId, out board)
                || !board.Definition.TryGetHolePosition(location, out var x, out var y)) return false;
            board.LocalToWorld(x, y, 0, out var wx, out var wy, out _);
            return Math.Abs(wx - bend.X) <= NativePoseGeometry.PositionTolerance
                && Math.Abs(wy - bend.Y) <= NativePoseGeometry.PositionTolerance
                && Math.Abs(pose.Z - board.Placement.Z - (footprint.AxialLeads
                    ? Math.Max(.002, footprint.BodyHeightM / 2 + .0007)
                    : footprint.BodyHeightM / 2 + .0012)) <= NativePoseGeometry.PositionTolerance;
        }
        public static NativeLeadGeometry Create(ComponentInstance component, PartFootprint footprint,
            Placement pose, int index, BreadboardSeatMap seats = null, BreadboardWorkspace boards = null,
            NetId assignedNet = default(NetId), bool allowLegacyIdeal = false)
        {
            return new NativeLeadGeometry(component, footprint, pose, index, seats, boards, assignedNet, allowLegacyIdeal);
        }
    }
}
