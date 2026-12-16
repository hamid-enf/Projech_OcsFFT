using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardOwnershipTests
    {
        public static void Run()
        {
            SeatsWithoutMount();
            ExplicitMountWithoutSeats();
            MountAndSeatsNotDoubleCounted();
            UnmountedNeighbourStaysPut();
            OtherBoardParentStaysPut();
            UnknownParentCoverage();
            UnknownObstacleCoverage();
            MissingSelectedIdentity();
            NoOpPreservesInventory();
            OwnerListIsImmutable();
        }
        private static void SeatsWithoutMount()
        {
            var source=Native();
            source.Breadboards.Unmount(Owner);
            var old=Pose(source);
            var draft=Draft(source);
            Check(draft.MovingOwners.Count==1&&draft.MovingOwners[0]==Owner,"actual seats determine assembly membership even without mechanical mount");
            Near(Pose(draft.Candidate()).X,old.X+.1,"seat-owned body follows board without mount inference");
            Check(!draft.Candidate().Breadboards.TryGetMount(Owner,out _),"motion does not silently manufacture missing mount record");
            Contacts(source,draft.Candidate());
        }
        private static void ExplicitMountWithoutSeats()
        {
            var source=Legacy();
            var draft=Draft(source);
            Check(draft.MovingOwners.SequenceEqual(new[] {Owner,Other}.OrderBy(id=>id.Value,StringComparer.Ordinal)),"moving owner inventory is stable ordinal order");
            Check(source.BreadboardSeats.Count==0&&draft.Candidate().BreadboardSeats.Count==0,"mechanical parents are never treated as copper contacts");
            Check(draft.Candidate().Breadboards.TryGetMount(Owner,out var mount)&&mount==Main,"explicit original mount identity retained");
            Check(draft.Candidate().Breadboards.TryGetMount(Other,out mount)&&mount==Main,"second explicit mount identity retained");
        }
        private static void MountAndSeatsNotDoubleCounted()
        {
            var source=Native();
            source.Breadboards.Mount(Owner,Main);
            var draft=Draft(source);
            Check(draft.MovingOwners.Count==1,"mount plus multiple actual seats moves original owner once");
            Near(Pose(draft.Candidate()).X,Pose(source).X+.1,"owner is translated once rather than once per terminal");
            Near(Pose(draft.Candidate()).Y,Pose(source).Y+.08,"multiple contacts do not multiply Y displacement");
            Contacts(source,draft.Candidate());
        }
        private static void UnmountedNeighbourStaysPut()
        {
            var source=Legacy();
            source.Breadboards.Unmount(Other);
            var old=Pose(source,Other);
            var draft=Draft(source);
            Check(draft.MovingOwners.Count==1&&!draft.MovingOwners.Contains(Other),"nearby owner without mechanical/contact parent is not guessed into assembly");
            SamePose(Pose(draft.Candidate(),Other),old,"unmounted neighbouring component remains in world frame");
            Near(Pose(draft.Candidate()).X,Pose(source).X+.1,"selected mounted owner still follows board");
            SameSection(source,draft.Candidate(),"nets");
        }
        private static void OtherBoardParentStaysPut()
        {
            var source=Legacy();
            var second=MountMotionFixture.AddBoard(source,"independent",new Placement(-.25,0,0,.3));
            source.Breadboards.Mount(Other,second.Id);
            var old=Pose(source,Other);
            var draft=Draft(source);
            Check(!draft.MovingOwners.Contains(Other),"other-board mechanical owner not included in selected assembly");
            SamePose(Pose(draft.Candidate(),Other),old,"other-board component remains fixed");
            SamePose(Board(draft.Candidate(),second.Id).Placement,second.Placement,"other-board frame remains fixed");
            Contacts(source,draft.Candidate());
        }
        private static void UnknownParentCoverage()
        {
            var source=MixedBodyFixture.Unknown(Empty());
            var unknown=new ComponentInstanceId("native.unknown");
            source.Breadboards.Mount(unknown,Main);
            var draft=Draft(source,.03,0);
            Check(draft.MovingOwners.Contains(unknown),"unsupported mounted construction retains mechanical ownership");
            Check(!draft.BodyCoverageComplete&&draft.UnresolvedBodies.Contains(unknown),"unsupported moving body remains explicit incomplete coverage");
            Near(Pose(draft.Candidate(),unknown).X,.33,"unknown construction follows authored parent without substitute geometry");
            Check(draft.Candidate().Graph.Component(unknown).Definition.Value=="unresolved.custom","unknown construction is not replaced by native stand-in");
        }
        private static void UnknownObstacleCoverage()
        {
            var source=MixedBodyFixture.Unknown(Native());
            var unknown=new ComponentInstanceId("native.unknown");
            var draft=Draft(source);
            Check(!draft.BodyCoverageComplete,"unknown fixed obstacle prevents complete body-clearance claim");
            Check(draft.UnresolvedBodies.Contains(unknown),"unknown fixed obstacle identity retained in evidence");
            Check(!draft.MovingOwners.Contains(unknown),"unknown fixed obstacle does not become mechanical child");
            SamePose(Pose(draft.Candidate(),unknown),Pose(source,unknown),"unknown fixed obstacle remains at original pose");
        }
        private static void MissingSelectedIdentity()
        {
            var source=Legacy();
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>BoardMotionDraft.Prepare(source,new BoardId("deleted.board"),new Placement(.1,0,0,0)),"missing original board is never replaced by active or nearest board");
            Same(source,saved,"missing identity refusal leaves original selected-parent records intact");
            Check(source.Breadboards.TryGetMount(Owner,out var mount)&&mount==Main,"missing identity refusal preserves original mount");
        }
        private static void NoOpPreservesInventory()
        {
            var source=Legacy();
            var noOp=Draft(source,0,0);
            Check(noOp.MovingOwners.Count==2,"no-op retains complete ownership evidence");
            Check(!noOp.ChangesDocument,"ownership evidence does not force a document change");
            Check(noOp.Changes.AddedOwners.Count==0&&noOp.Changes.RemovedOwners.Count==0,"no-op adds or removes no component identities");
            Contacts(source,noOp.Candidate());
        }
        private static void OwnerListIsImmutable()
        {
            var draft=Draft(Legacy());
            var owners=(System.Collections.Generic.IList<ComponentInstanceId>)draft.MovingOwners;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>owners.Clear(),"board moving-owner inventory is read-only");
            var unknown=(System.Collections.Generic.IList<ComponentInstanceId>)draft.UnresolvedBodies;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>unknown.Add(Owner),"board unresolved-body inventory is read-only");
            Check(draft.MovingOwners.Count==2,"failed list mutation cannot erase moving ownership evidence");
            Check(draft.BodyCoverageComplete,"failed unresolved-list mutation cannot forge incomplete coverage");
        }
    }
}
