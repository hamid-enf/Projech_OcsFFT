using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Frozen rigid assembly transform. Actual aperture and mount identities
    /// remain unchanged; this is not a detach/reseat or nearest-fit operation.
    /// The existing low-level planner runs only on privately reopened documents.
    /// </summary>
    public sealed class BoardMotionDraft
    {
        private readonly ProjectPublicationPlan _publication;
        public BoardId Board { get; }
        public Placement Original { get; }
        public Placement Requested { get; }
        public BoardAssemblyInventory Inventory { get; }
        public IReadOnlyList<ComponentInstanceId> MovingOwners=>Inventory.Owners;
        public IReadOnlyList<ComponentInstanceId> UnresolvedBodies { get; }
        public bool BodyCoverageComplete => UnresolvedBodies.Count==0;
        public bool ChangesDocument => _publication.ChangesDocument;
        public string Label => _publication.Label;
        public ProjectDocumentChangeInventory Changes => _publication.InspectChanges();

        private BoardMotionDraft(LabProject source,BoardId boardId,Placement requested)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            PhysicalMountGeometry.RequirePose(requested);
            var original=ProjectPhysicalEdits.Copy(source);
            if(boardId.IsEmpty||!original.Breadboards.TryGet(boardId,out var board))
                throw new ArgumentException("An existing explicitly selected board is required.");
            Board=boardId;
            Original=board.Placement;
            Requested=requested;
            double turn=requested.RotationRadians-Original.RotationRadians;
            if(!double.IsFinite(turn)||Math.Abs(turn)>2*Math.PI+NativePoseGeometry.AngleTolerance)
                throw new ArgumentException("One board operation supports at most one finite complete turn.");
            if(requested.Z!=Original.Z)
                throw new ArgumentException("Planar board movement cannot change support elevation.");
            Inventory=BoardAssemblyInventory.Inspect(original,boardId);
            var unresolved=new List<ComponentInstanceId>();
            foreach(var owner in MovingOwners)
            {
                if(!original.Placements.TryGet(owner,out _))
                    throw new ArgumentException("Mounted or seated assembly owner has no authoritative pose: "+owner);
                if(!original.PhysicalParts.TryGet(owner,out _)
                    && !MeasurementOverlayMotion.Supports(original.Graph.Component(owner))
                    && NativeBodyBounds.Inspect(original,owner).Coverage==NativeBodyCoverage.Unresolved)
                    unresolved.Add(owner);
            }
            UnresolvedBodies=unresolved.AsReadOnly();
            // Whole-turn/no-travel intent remains an exact document no-op. It
            // must not normalize every mounted heading or round route anchors.
            if(NativePoseGeometry.Same(Original,requested))
            {
                _publication=new ProjectPublicationPlan("Move board assembly",original,original);
                return;
            }
            RequireBoardBounds(board.Definition,requested);
            var next=ProjectPhysicalEdits.Copy(original);
            var placements=new Dictionary<ComponentInstanceId,Placement>();
            foreach(var id in next.Placements.Ids)
                if(next.Placements.TryGet(id,out var pose)) placements.Add(id,pose);
            var result=BreadboardAssembly.Move(next.Graph,placements,next.Breadboards,
                next.BreadboardSeats,next.WireRoutes,boardId,requested,next.Values,next.PhysicalParts);
            if(!result.Ok) throw new ArgumentException(result.Detail+" "+result.Remedy);
            foreach(var pair in placements) next.Placements.Set(pair.Key,pair.Value);
            foreach(var owner in MovingOwners)
            {
                var pose=placements[owner];
                if(next.PhysicalParts.TryGet(owner,out var part))
                    PhysicalMountGeometry.RequireWorkspace(part,pose);
                else
                {
                    var native=NativeBodyBounds.Inspect(next,owner,pose);
                    if(native.Coverage!=NativeBodyCoverage.DeclaredFootprint) continue;
                    RequireBodyBounds(native.Bodies);
                }
                var review=MixedBodyClearance.Inspect(next,owner,pose);
                review.RequireKnownClear();
                foreach(var unknown in review.Unresolved)
                    if(!unresolved.Contains(unknown.Owner)) unresolved.Add(unknown.Owner);
            }
            // Strict reopening verifies terminal fits, route references and
            // all unrelated instrument settings before external rendering.
            var candidate=ProjectPhysicalEdits.Copy(next);
            _publication=new ProjectPublicationPlan("Move board assembly",original,candidate);
            Changes.RequireOnlySections(new[] {"breadboards","placements","wireRoutes"});
        }

        private static void RequireBodyBounds(PhysicalBodySet bodies)
        {
            var box=bodies.Envelope;
            double bound=PhysicalMountGeometry.WorkspaceHalfSize;
            if(box.MinX < -bound||box.MaxX > bound||box.MinY < -bound||box.MaxY > bound
                ||box.MinZ < -bound||box.MaxZ > bound)
                throw new ArgumentException("Complete mounted body must remain in the supported workspace.");
        }

        public static void RequireBoardBounds(BreadboardDefinition definition,Placement pose)
        {
            if(definition==null) throw new ArgumentNullException(nameof(definition));
            PhysicalMountGeometry.RequirePose(pose);
            double c=Math.Abs(Math.Cos(pose.RotationRadians));
            double s=Math.Abs(Math.Sin(pose.RotationRadians));
            double hx=(definition.WidthM*c+definition.DepthM*s)*.5;
            double hy=(definition.WidthM*s+definition.DepthM*c)*.5;
            double bound=PhysicalMountGeometry.WorkspaceHalfSize;
            if(Math.Abs(pose.X)+hx>bound||Math.Abs(pose.Y)+hy>bound
                ||pose.Z < -bound||pose.Z+definition.HeightM>bound)
                throw new ArgumentException("Complete board outline must remain in the supported workspace.");
        }

        public static BoardMotionDraft Prepare(LabProject source,BoardId board,Placement requested)
            =>new BoardMotionDraft(source,board,requested);
        public static BoardMotionDraft Nudge(LabProject source,BoardId boardId,double dx,double dy)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(!double.IsFinite(dx)||!double.IsFinite(dy)) throw new ArgumentException("Finite board displacement required.");
            if(!source.Breadboards.TryGet(boardId,out var board)) throw new ArgumentException("Selected board is missing.");
            var pose=board.Placement;
            return Prepare(source,boardId,new Placement(pose.X+dx,pose.Y+dy,pose.Z,pose.RotationRadians));
        }
        public static BoardMotionDraft Rotate(LabProject source,BoardId boardId,double radians)
        {
            NativePoseGeometry.IsWholeTurn(radians);
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(!source.Breadboards.TryGet(boardId,out var board)) throw new ArgumentException("Selected board is missing.");
            var pose=board.Placement;
            return Prepare(source,boardId,new Placement(pose.X,pose.Y,pose.Z,pose.RotationRadians+radians));
        }
        public ProjectPublicationPlan Publication()=>new ProjectPublicationPlan(Label,_publication.Before(),_publication.After());
        public LabProject Candidate()=>_publication.After();
        public LabProject OriginalDocument()=>_publication.Before();
        public bool Matches(LabProject current)
        {
            if(current==null) throw new ArgumentNullException(nameof(current));
            try { return _publication.MatchesBefore(current); }
            catch(ArgumentException) { return false; }
        }
        public ProjectPublicationPlan Authorize(LabProject current)
        {
            if(!Matches(current))
                throw new ArgumentException("Workspace changed after board transform review; no older assembly was authorized.");
            return Publication();
        }
        public void RequireCompleteBodyCoverage()
        {
            if(!BodyCoverageComplete)
                throw new InvalidOperationException("Board transform has unresolved body geometry; known-body clearance is not complete inventory certification.");
        }
    }
}
