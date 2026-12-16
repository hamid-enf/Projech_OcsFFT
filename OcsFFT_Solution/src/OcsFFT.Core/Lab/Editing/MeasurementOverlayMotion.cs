using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Screen/bench pose of the legacy measurement overlay, not a package.</summary>
    public static class MeasurementOverlayMotion
    {
        public const string Definition = "probe.passive.x10";
        public static bool Supports(ComponentInstance component)
        {
            return component != null && component.Definition.Value == Definition
                && component.Pins.Count == 2
                && component.Pins.Any(p => p.Name == "tip" && p.Type == PinElectricalType.Passive)
                && component.Pins.Any(p => p.Name == "ref" && p.Type == PinElectricalType.Passive);
        }
        internal static Placement Require(LabProject project, ComponentInstanceId owner)
        {
            if(project == null) throw new ArgumentNullException(nameof(project));
            var component = project.Graph.Component(owner);
            if(!Supports(component))
                throw new ArgumentException("Only the explicit two-terminal passive measurement overlay uses glyph motion. Unsupported electronic packages are not overlays.");
            if(project.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained construction cannot use measurement overlay motion.");
            if(project.BreadboardSeats.ContainsOwner(owner) || project.Breadboards.TryGetMount(owner, out _))
                throw new ArgumentException("Measurement overlay cannot own actual breadboard contacts or a package mount.");
            if(!project.Placements.TryGet(owner, out var pose))
                throw new ArgumentException("Measurement overlay requires authoritative original glyph placement.");
            PhysicalMountGeometry.RequirePose(pose);
            return pose;
        }
        public static ProjectPublicationPlan MoveTo(LabProject source, ComponentInstanceId owner, Placement proposed)
        {
            PhysicalMountGeometry.RequirePose(proposed);
            Require(source, owner);
            if(Math.Abs(proposed.X) > PhysicalMountGeometry.WorkspaceHalfSize
                || Math.Abs(proposed.Y) > PhysicalMountGeometry.WorkspaceHalfSize
                || Math.Abs(proposed.Z) > PhysicalMountGeometry.WorkspaceHalfSize)
                throw new ArgumentException("Measurement glyph must remain inside the supported finite bench workspace.");
            var original = ProjectPhysicalEdits.Copy(source);
            var pose = Require(original, owner);
            if(NativePoseGeometry.Same(pose, proposed))
                return new ProjectPublicationPlan("Measurement overlay no change", original, original);
            var next = ProjectPhysicalEdits.Copy(original);
            next.Placements.Set(owner, proposed);
            // This changes presentation only. Never unmount, disconnect, retune
            // probe loading or invalidate an unrelated instrument to move ink.
            ProjectDocumentChangeInventory.Inspect(original, next).RequireOnlySections(new[] {"placements"});
            return new ProjectPublicationPlan("Move measurement overlay", original, next);
        }
        public static ProjectPublicationPlan Nudge(LabProject source, ComponentInstanceId owner, double dx, double dy)
        {
            if(!double.IsFinite(dx) || !double.IsFinite(dy))
                throw new ArgumentException("Finite glyph displacement required.");
            var pose = Require(source, owner);
            return MoveTo(source, owner, new Placement(pose.X + dx, pose.Y + dy, pose.Z, pose.RotationRadians));
        }
        public static ProjectPublicationPlan Rotate(LabProject source, ComponentInstanceId owner, double radians)
        {
            var pose = Require(source, owner);
            bool noTurn = NativePoseGeometry.IsWholeTurn(radians);
            return MoveTo(source, owner, noTurn ? pose : new Placement(pose.X, pose.Y, pose.Z,
                NativePoseGeometry.Normalize(pose.RotationRadians + radians)));
        }
    }
}
