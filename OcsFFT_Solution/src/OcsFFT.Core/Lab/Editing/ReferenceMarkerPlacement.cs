using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>One datum contact, not a two-lead electronic package.</summary>
    public static class ReferenceMarkerPlacement
    {
        public const string Definition = "reference.voltage";
        public const string Terminal = "ref";
        public const double GlyphHeight = .004;
        public const double PositionTolerance = 1e-8;

        public static bool IsMarker(ComponentInstance component)
        {
            return component != null && component.Definition.Value == Definition;
        }

        public static Placement AtHole(BreadboardWorkspace workspace, BreadboardContactLocation hole)
        {
            if(workspace == null) throw new ArgumentNullException(nameof(workspace));
            if(!workspace.TryGet(hole.BoardId, out var board)
                || !board.Definition.TryGetHolePosition(hole, out var x, out var y))
                throw new ArgumentException("Datum requires an actual aperture on an existing board.");
            board.LocalToWorld(x, y, GlyphHeight, out var wx, out var wy, out var wz);
            return new Placement(wx, wy, wz, board.Placement.RotationRadians);
        }

        public static string Failure(ComponentInstance component, PlacementMap placements,
            BreadboardWorkspace workspace, BreadboardSeat seat)
        {
            if(!IsMarker(component)) return "Owner is not an explicit voltage datum marker.";
            if(component.Pins.Count != 1 || component.Pins[0].Name != Terminal
                || seat.Pin != PinId.Of(component.Id, Terminal))
                return "A voltage datum must have exactly its single ref terminal; arbitrary packages are not marker contacts.";
            if(placements == null || workspace == null)
                return "Datum requires saved placement and board maps.";
            if(!workspace.TryGet(seat.Location.BoardId, out var board)
                || !board.Definition.TryGetHolePosition(seat.Location, out var x, out var y))
                return "Datum contact does not identify an actual board aperture.";
            if(!placements.TryGet(component.Id, out var pose))
                return "Datum contact has no saved glyph placement.";
            if(!double.IsFinite(pose.X) || !double.IsFinite(pose.Y)
                || !double.IsFinite(pose.Z) || !double.IsFinite(pose.RotationRadians))
                return "Datum glyph placement is nonfinite.";
            board.LocalToWorld(x, y, GlyphHeight, out var wx, out var wy, out var wz);
            if(Math.Abs(pose.X - wx) > PositionTolerance
                || Math.Abs(pose.Y - wy) > PositionTolerance
                || Math.Abs(pose.Z - wz) > PositionTolerance)
                return "Datum glyph is not above its saved actual aperture at the declared marker height.";
            return null;
        }
    }
}
