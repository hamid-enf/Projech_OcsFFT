using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardBodyClearanceTests
    {
        public static void Run()
        {
            FixedNativeObstacle();
            FixedRetainedObstacle();
            RetainedAgainstNative();
            CollisionDoesNotMoveObstacle();
            RigidGroupNoFalseSelfCollision();
            OwnerCanLeaveOldPose();
            NativeExtentBoundary();
            UnknownCoverageNotGuessed();
            NoOpDoesNotCertifyExistingCollision();
        }
        private static void FixedNativeObstacle()
        {
            var source=Native();
            var target=Pose(source);
            target.X+=.10;
            target.Y+=.08;
            source=MixedBodyFixture.AddNative(source,Other,target,
                PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film")));
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>Draft(source),"board-carried native body cannot pass through fixed native package");
            Same(source,saved,"native obstacle refusal preserves complete authoritative scene");
            Check(!source.Breadboards.TryGetMount(Other,out _),"obstacle is not mounted to resolve collision");
        }
        private static void FixedRetainedObstacle()
        {
            var source=Native();
            var target=Pose(source);
            target.X+=.10;
            target.Y+=.08;
            source=MixedBodyFixture.AddRetained(source,"fixed.retained",target);
            var obstacle=new ComponentInstanceId("fixed.retained");
            var nativeBox=NativeBodyBounds.Inspect(source,Owner,target).Bodies.Boxes[0];
            var retainedBox=PhysicalBodySet.Retained(source.PhysicalParts.Require(obstacle),target).Boxes[0];
            target.X+=nativeBox.X-retainedBox.X;
            target.Y+=nativeBox.Y-retainedBox.Y;
            target.Z+=nativeBox.Z-retainedBox.Z;
            source.Placements.Set(obstacle,target);
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>Draft(source),"board-carried native body respects retained original-package obstacle");
            Same(source,saved,"retained obstacle refusal changes no construction or owner pose");
            SameSection(source,saved,"physicalNetwork");
        }
        private static void RetainedAgainstNative()
        {
            var source=Retained();
            var target=Pose(source);
            target.X+=.10;
            target.Y+=.08;
            source=MixedBodyFixture.AddNative(source,Other,target,
                PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film")));
            var retainedBox=PhysicalBodySet.Retained(source.PhysicalParts.Require(Owner),target).Boxes[0];
            var nativeBox=NativeBodyBounds.Inspect(source,Other,target).Bodies.Boxes[0];
            target.X+=retainedBox.X-nativeBox.X;
            target.Y+=retainedBox.Y-nativeBox.Y;
            target.Z+=retainedBox.Z-nativeBox.Z;
            source.Placements.Set(Other,target);
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>Draft(source),"moving retained package/carrier respects native obstacle");
            Same(source,saved,"retained collision refusal preserves original carrier and seated headers");
            Contacts(source,saved);
        }
        private static void CollisionDoesNotMoveObstacle()
        {
            var source=Legacy();
            source.Breadboards.Unmount(Other);
            var moving=Pose(source);
            var fixedPose=Pose(source,Other);
            double dx=fixedPose.X-moving.X;
            double dy=fixedPose.Y-moving.Y;
            Bad(()=>Draft(source,dx,dy),"board move cannot silently include unmounted obstacle to make space");
            SamePose(Pose(source),moving,"collision keeps moving owner's original pose");
            SamePose(Pose(source,Other),fixedPose,"collision never pushes obstacle away");
            Near(Board(source).Placement.X,0,"collision keeps original board frame");
        }
        private static void RigidGroupNoFalseSelfCollision()
        {
            var source=Legacy();
            var next=Draft(source,.10,.08,.63).Candidate();
            Check(next.Breadboards.TryGetMount(Owner,out var first)&&first==Main,"first rigid child retains parent");
            Check(next.Breadboards.TryGetMount(Other,out var second)&&second==Main,"second rigid child retains parent");
            var review=MixedBodyClearance.Inspect(next,Owner,Pose(next));
            Check(review.Clear,"all moving owners are reviewed at candidate poses, not against each other's old positions");
            Near(PhysicalMountGeometry.PlanarDistance(Pose(next),Pose(next,Other)),.05,"rigid group separation remains unchanged");
        }
        private static void OwnerCanLeaveOldPose()
        {
            var source=Native();
            var next=Draft(source,.001,0).Candidate();
            Near(Pose(next).X,Pose(source).X+.001,"small board move does not collide with moving owner's own old body");
            Contacts(source,next);
            Check(MixedBodyClearance.Inspect(next,Owner,Pose(next)).Clear,"candidate self exclusion follows stable owner identity");
        }
        private static void NativeExtentBoundary()
        {
            var source=Legacy();
            var old=Pose(source);
            source.Placements.Set(Owner,new Placement(.49,old.Y,old.Z,old.RotationRadians));
            var saved=ProjectPhysicalEdits.Copy(source);
            // Board itself remains comfortably inside the workspace; the
            // authored child offset, not board outline, crosses the boundary.
            Bad(()=>Draft(source,.02,0),"complete mounted native envelope must remain inside supported workspace");
            Same(source,saved,"body-envelope refusal does not clamp child back onto board");
            Near(Pose(source).X,.49,"body-envelope refusal preserves authored original child offset");
        }
        private static void UnknownCoverageNotGuessed()
        {
            var source=MixedBodyFixture.Unknown(Native());
            var unknown=new ComponentInstanceId("native.unknown");
            var draft=Draft(source,.05,.04);
            Check(!draft.BodyCoverageComplete,"unknown body geometry cannot produce complete clearance claim");
            Check(draft.UnresolvedBodies.Contains(unknown),"unknown geometry attributed to actual owner");
            Check(draft.Candidate().Graph.Component(unknown).Definition.Value=="unresolved.custom","unknown component is not replaced with a convenience cube");
            SamePose(Pose(draft.Candidate(),unknown),Pose(source,unknown),"unknown unmounted owner remains fixed");
        }
        private static void NoOpDoesNotCertifyExistingCollision()
        {
            var source=Legacy();
            source.Placements.Set(Other,Pose(source));
            var saved=ProjectPhysicalEdits.Copy(source);
            var noop=Draft(source,0,0);
            Check(!noop.ChangesDocument,"no-op preserves original document without silently repairing coincident bodies");
            Same(noop.Candidate(),saved,"no-op endpoint is exact original despite existing mechanical conflict");
            Bad(()=>Draft(source,.01,0),"real rigid movement does not ignore conflicting mounted bodies");
            Same(source,saved,"collision refusal leaves preexisting scene inspectable");
        }
    }
}
