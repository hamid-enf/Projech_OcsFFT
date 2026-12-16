using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ReferenceMarkerMotion
    {
        /// <summary>Rotate ink about its single actual datum contact; no copper movement.</summary>
        public static ProjectPublicationPlan Rotate(LabProject source,ComponentInstanceId owner,double degrees)
        {
            PackageRotation.RequireStep(degrees);
            if(source==null) throw new ArgumentNullException(nameof(source));
            var original=ProjectPhysicalEdits.Copy(source);
            var component=original.Graph.Component(owner);
            if(!ReferenceMarkerPlacement.IsMarker(component)||component.Pins.Count!=1
                ||component.Pins[0].Name!=ReferenceMarkerPlacement.Terminal)
                throw new ArgumentException("Datum rotation requires the actual single ref terminal marker.");
            var pin=PinId.Of(owner,ReferenceMarkerPlacement.Terminal);
            if(!original.BreadboardSeats.TryGet(pin,out _))
                throw new ArgumentException("Datum rotation requires its original real contact.");
            var seat=original.BreadboardSeats.Seats.Single(s=>s.Pin==pin);
            string failure=ReferenceMarkerPlacement.Failure(component,original.Placements,original.Breadboards,seat);
            if(failure!=null) throw new ArgumentException(failure);
            if(!original.Placements.TryGet(owner,out var pose))
                throw new ArgumentException("Datum rotation requires authoritative glyph placement.");
            if(NativePoseGeometry.IsWholeTurn(degrees*Math.PI/180))
                return new ProjectPublicationPlan("Rotate voltage reference glyph",original,original);
            var next=ProjectPhysicalEdits.Copy(original);
            next.Placements.Set(owner,new Placement(pose.X,pose.Y,pose.Z,
                NativePoseGeometry.Normalize(pose.RotationRadians+degrees*Math.PI/180)));
            // A glyph heading is presentation-only. Do not invalidate an
            // accepted solver record or alter the reference-domain topology.
            ProjectDocumentChangeInventory.Inspect(original,next).RequireOnlySections(new[]{"placements"});
            return new ProjectPublicationPlan("Rotate voltage reference glyph",original,next);
        }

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
            if(!next.Placements.TryGet(owner,out var previous)
                ||!next.Breadboards.TryGet(current.BoardId,out var originalBoard))
                throw new ArgumentException("Datum movement requires its original glyph and owning board.");
            // Preserve the user's heading relative to its board when moving
            // within or between boards. AtHole supplies a default heading only
            // for initial creation, not permission to erase a later rotation.
            pose.RotationRadians=NativePoseGeometry.Normalize(pose.RotationRadians
                +NativePoseGeometry.Normalize(previous.RotationRadians-originalBoard.Placement.RotationRadians));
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
