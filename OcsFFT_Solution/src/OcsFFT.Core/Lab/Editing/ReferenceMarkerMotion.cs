using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ReferenceMarkerMotion
    {
        public static ProjectPublicationPlan MoveTo(LabProject source, ComponentInstanceId owner,
            BreadboardContactLocation destination)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            var next = ProjectPhysicalEdits.Copy(source);
            var component = next.Graph.Component(owner);
            if(!ReferenceMarkerPlacement.IsMarker(component))
                throw new ArgumentException("Selected owner is not a voltage reference marker.");
            var pin = PinId.Of(owner, ReferenceMarkerPlacement.Terminal);
            if(!next.BreadboardSeats.TryGet(pin, out var current))
                throw new ArgumentException("Reference marker requires its existing actual datum contact.");
            var pose = ReferenceMarkerPlacement.AtHole(next.Breadboards, destination);
            if(current.Equals(destination))
                return new ProjectPublicationPlan("Move voltage reference marker", source, source);
            if(next.BreadboardSeats.Seats.Any(s => s.Pin != pin && s.Location.Equals(destination))
                || next.Breadboards.IsJumperHoleOccupied(destination)
                || next.DcSupply.IsOccupied(destination) || next.Generator.IsOccupied(destination)
                || next.Scope.IsOccupied(destination))
                throw new ArgumentException("Destination datum aperture is occupied. Original marker retained.");
            next.BreadboardSeats.RemoveComponent(owner);
            next.BreadboardSeats.Seat(pin, destination);
            next.Placements.Set(owner, pose);
            next.State = null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            next = ProjectPhysicalEdits.Copy(next);
            var changes = ProjectDocumentChangeInventory.Inspect(source, next);
            changes.RequireOnlySections(new[] {"placements", "breadboardSeats", "state", "scope", "dcSupply"});
            return new ProjectPublicationPlan("Move voltage reference marker", source, next);
        }

        public static ProjectPublicationPlan Nudge(LabProject source, ComponentInstanceId owner,
            double dx, double dy)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            var original = ProjectPhysicalEdits.Copy(source);
            if(!ReferenceMarkerPlacement.IsMarker(original.Graph.Component(owner)))
                throw new ArgumentException("Selected owner is not a voltage datum marker.");
            if(!original.BreadboardSeats.TryGet(PinId.Of(owner, ReferenceMarkerPlacement.Terminal), out var current)
                || !original.Breadboards.TryGet(current.BoardId, out var board))
                throw new ArgumentException("Datum nudge requires one existing actual board contact.");
            var step = WorkbenchLatticeStep.FromWorld(dx, dy, board.Definition.PitchM, board.Placement.RotationRadians);
            var pose = ReferenceMarkerPlacement.AtHole(original.Breadboards, current);
            if(!board.TryGetContactLocationFromWorld(pose.X + step.WorldX, pose.Y + step.WorldY, out var target))
                throw new ArgumentException("Datum keyboard destination is not an actual hole. No distant snap was adopted.");
            // The marker's named datum net is deliberately not rebound. Its
            // actual copper interface changes through the physical seat only.
            return MoveTo(original, owner, target);
        }
    }
}
