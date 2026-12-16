using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Explicit native unseating and rigid bench movement; no fake holes.</summary>
    public static class NativeBenchMotion
    {
        public static bool IsOverBoard(LabProject project, Placement proposed)
        {
            if(project == null) throw new ArgumentNullException(nameof(project));
            PhysicalMountGeometry.RequirePose(proposed);
            foreach(var board in project.Breadboards.Boards)
                if(PhysicalMountGeometry.ContainsCentre(board, proposed)) return true;
            return false;
        }

        public static LabProject Prepare(LabProject project, ComponentInstanceId owner,
            Placement proposed)
        {
            if(project == null) throw new ArgumentNullException(nameof(project));
            PhysicalMountGeometry.RequirePose(proposed);
            if(project.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained construction must use its original-package bench motion path.");
            var component = project.Graph.Component(owner)
                ?? throw new ArgumentException("Native movement owner no longer exists.");
            if(PartLibrary.Resolve(component, project.Values)?.Footprint == null)
                throw new ArgumentException("Native bench movement requires explicit package geometry.");
            if(IsOverBoard(project, proposed))
                throw new ArgumentException("A drop over a board must pass exact native insertion, not bypass it as free bench movement.");
            var reserve = NativeBodyBounds.Inspect(project, owner, proposed);
            if(reserve.Bodies == null)
                throw new ArgumentException("Native bench motion has no supported construction reserve: " + reserve.Reason);
            var envelope = reserve.Bodies.Envelope;
            if(envelope.MinX < -PhysicalMountGeometry.WorkspaceHalfSize
                || envelope.MaxX > PhysicalMountGeometry.WorkspaceHalfSize
                || envelope.MinY < -PhysicalMountGeometry.WorkspaceHalfSize
                || envelope.MaxY > PhysicalMountGeometry.WorkspaceHalfSize
                || envelope.MinZ < -PhysicalMountGeometry.WorkspaceHalfSize
                || envelope.MaxZ > PhysicalMountGeometry.WorkspaceHalfSize)
                throw new ArgumentException("Complete native body reserve must remain in the supported bench workspace.");
            MixedBodyClearance.Inspect(project, owner, proposed).RequireKnownClear();
            var next = ProjectPhysicalEdits.Copy(project);
            next.BreadboardSeats.RemoveComponent(owner);
            next.Breadboards.Unmount(owner);
            next.Placements.Set(owner, proposed);
            next.State = null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            var candidate = ProjectPhysicalEdits.Copy(next);
            var changes = ProjectDocumentChangeInventory.Inspect(project, candidate);
            // Removing actual seats removes copper contact paths, not explicit
            // named wiring nets. Solver acceptance is deliberately invalidated.
            changes.RequireOnlySections(new[]
            {
                "placements", "boardMounts", "breadboardSeats", "state", "scope", "dcSupply"
            });
            return candidate;
        }
    }
}
