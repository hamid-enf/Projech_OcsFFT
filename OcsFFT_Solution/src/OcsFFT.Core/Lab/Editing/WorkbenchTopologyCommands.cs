using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Whole-document authoring operations, with no ambient UI selection.</summary>
    public static class WorkbenchTopologyCommands
    {
        private static LabProject Finish(LabProject candidate)
        {
            candidate.State = null;
            candidate.Scope.Invalidate();
            candidate.DcSupply.InvalidateReadbacks();
            candidate.PhysicalSettings = candidate.PhysicalSettings.Prune(candidate.Graph);
            return ProjectPhysicalEdits.Copy(candidate);
        }

        public static ProjectPublicationPlan PlaceReference(LabProject source,
            ComponentInstanceId owner, string reference, BreadboardContactLocation hole)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            var next = ProjectPhysicalEdits.Copy(source);
            if(owner.IsEmpty || string.IsNullOrWhiteSpace(reference) || reference.Length > 160)
                throw new ArgumentException("Explicit bounded reference marker identity and label required.");
            if(next.Graph.Component(owner) != null)
                throw new ArgumentException("Reference owner already exists.");
            var net = new NetId("reference." + owner.Value);
            if(next.Graph.Net(net) != null)
                throw new ArgumentException("Reference marker net identity already exists; no existing net is repurposed.");
            if(!next.Breadboards.TryGet(hole.BoardId, out var board)
                || !board.Definition.TryGetHolePosition(hole, out double x, out double y))
                throw new ArgumentException("Reference marker must name an actual hole on an existing board.");
            if(next.BreadboardSeats.IsOccupied(hole) || next.Breadboards.IsJumperHoleOccupied(hole)
                || next.DcSupply.IsOccupied(hole) || next.Generator.IsOccupied(hole)
                || next.Scope.IsOccupied(hole))
                throw new ArgumentException("Reference hole is occupied. Choose another free aperture on the intended return strip.");
            next.Graph.AddComponent(owner, new ComponentDefinitionId("reference.voltage"), reference);
            next.Graph.SetPins(owner, new[] {new PinDefinition("ref", PinElectricalType.Passive, 1)});
            // Match existing semantics: only the first explicit datum becomes
            // the logical ground root. Additional domains are not bonded here.
            next.Graph.AddNet(net, next.Graph.Ground == null);
            next.Graph.Connect(PinId.Of(owner, "ref"), net);
            board.LocalToWorld(x, y, .004, out double wx, out double wy, out double wz);
            next.Placements.Set(owner, new Placement(wx, wy, wz, board.Placement.RotationRadians));
            next.BreadboardSeats.Seat(PinId.Of(owner, "ref"), hole);
            return new ProjectPublicationPlan("Place voltage reference marker", source, Finish(next));
        }

        public static ProjectPublicationPlan RemoveComponent(LabProject source,
            ComponentInstanceId owner, ComponentInstanceId protectedOwner = default(ComponentInstanceId))
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(!protectedOwner.IsEmpty && protectedOwner == owner)
                throw new ArgumentException("The protected measurement-system component cannot be removed through native authoring.");
            var next = ProjectPhysicalEdits.Copy(source);
            var component = next.Graph.Component(owner)
                ?? throw new ArgumentException("Selected deletion owner no longer exists.");
            var datum = component.Definition.Value == "reference.voltage"
                ? next.Graph.NetOf(PinId.Of(owner, "ref")) : default(NetId);
            // Confirmation belongs to the caller; this complete candidate
            // deliberately removes actual contacts along with the owner.
            next.BreadboardSeats.RemoveComponent(owner);
            next.Breadboards.Unmount(owner);
            foreach(var route in next.WireRoutes.Routes.Where(r =>
                r.StartPin.Owner == owner || r.EndPin.Owner == owner).ToArray())
                next.WireRoutes.Remove(route.Id);
            next.Graph.RemoveComponent(owner);
            next.Values.Remove(owner);
            next.Placements.Remove(owner);
            next.PhysicalParts.Remove(owner);
            if(!datum.IsEmpty)
            {
                var oldDatum = next.Graph.Net(datum);
                if(oldDatum != null && oldDatum.Pins.Count == 0) oldDatum.IsGround = false;
            }
            foreach(var net in next.Graph.Nets.Where(n => n.Pins.Count == 0
                && n.Id.Value.StartsWith("bb.", StringComparison.Ordinal)).ToArray())
            {
                net.IsGround = false;
                next.Graph.RemoveEmptyNet(net.Id);
            }
            // Retain other named nets, including isolated authored ground
            // roots. Removing one part is not permission to erase user wiring.
            return new ProjectPublicationPlan("Delete circuit component", source, Finish(next));
        }
    }
}
