using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalDragSessionTests
    {
        public static void Run()
        {
            InitialState();
            Proposal();
            ProposalIsAbsoluteFromAnchor();
            ProposalInvalidPreservesPrevious();
            VisualLiftOnly();
            PreviewPlacementIsolation();
            PreviewContactIsolation();
            BaselineIsolation();
            SnapshotIsolation();
            MatchingCopy();
            StalePoseRefused();
            StaleOwnerRefused();
            StalePackageRefused();
            Cancellation();
            CancelIdempotent();
            CancelSeated();
            CancelledOperationsRefused();
            CommitFree();
            CommitOnce();
            RefusedCommitOnce();
            MixedCollisionRefused();
            InvalidArguments();
            ReportScope();
        }
        private static void Inactive(Action action,string detail)
        {
            SelfTestHost.CheckThrows<InvalidOperationException>(action,detail);
        }
        private static void InitialState()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            Check(drag.State==PhysicalDragState.Active,"new retained drag active");
            Check(drag.Owner==Owner,"drag captures authoritative owner, not future selection");
            SamePose(drag.Original,Current(source),"drag initial original pose");
            SamePose(drag.Proposed,drag.Original,"drag proposal starts at original");
            Check(drag.Failure==null,"fresh drag no invented failure");
        }
        private static void Proposal()
        {
            var source=Free();
            string before=source.ToJson();
            var drag=new PhysicalDragSession(source,Owner);
            var pose=drag.ProposeOffset(.012,-.007);
            Near(pose.X,drag.Original.X+.012,"drag proposed world x offset");
            Near(pose.Y,drag.Original.Y-.007,"drag proposed world y offset");
            Near(pose.Z,drag.Original.Z,"physical proposal never contains visual lift");
            Near(pose.RotationRadians,drag.Original.RotationRadians,"translation drag preserves angle");
            SameDocument(source,before,"proposal does not mutate live document");
        }
        private static void ProposalIsAbsoluteFromAnchor()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            drag.ProposeOffset(.01,.01);
            var pose=drag.ProposeOffset(.02,-.01);
            Near(pose.X,drag.Original.X+.02,"pointer offset is from original anchor, not accumulated preview");
            Near(pose.Y,drag.Original.Y-.01,"anchor y does not drift after repeated preview");
            SamePose(drag.ProposeOffset(0,0),drag.Original,"pointer returns to original anchor");
        }
        private static void ProposalInvalidPreservesPrevious()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            var valid=drag.ProposeOffset(.005,0);
            Reject(()=>drag.ProposeOffset(double.NaN,0),"nonfinite drag delta");
            SamePose(drag.Proposed,valid,"nonfinite proposal preserves last valid proposal");
            Reject(()=>drag.ProposeOffset(1,0),"out-of-workspace drag delta");
            SamePose(drag.Proposed,valid,"workspace refusal preserves last valid proposal");
            Check(drag.State==PhysicalDragState.Active,"invalid pointer sample does not silently commit or cancel");
        }
        private static void VisualLiftOnly()
        {
            var drag=new PhysicalDragSession(Free(),Owner,.004);
            var proposed=drag.ProposeOffset(.005,.002);
            var render=drag.RenderPose();
            Near(render.X,proposed.X,"render x equals proposal");
            Near(render.Y,proposed.Y,"render y equals proposal");
            Near(render.Z,proposed.Z+.004,"only render z includes lift");
            Near(drag.Proposed.Z,drag.Original.Z,"requesting render pose does not contaminate physical proposal");
        }
        private static void PreviewPlacementIsolation()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            var preview=drag.PreviewPlacements();
            preview[Owner]=new Placement(-.2,-.2,.1,1);
            var fresh=drag.PreviewPlacements();
            SamePose(fresh[Owner],drag.RenderPose(),"returned placement dictionary is detached");
            SamePose(drag.OriginalSnapshot().Placements.TryGet(Owner,out var original)?original:new Placement(),drag.Original,"preview dictionary cannot mutate private baseline");
        }
        private static void PreviewContactIsolation()
        {
            var source=SeatedPrimitive();
            var drag=new PhysicalDragSession(source,Owner);
            int actual=source.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner);
            Check(actual>0,"authored seated drag has actual contacts");
            var preview=drag.PreviewSeats();
            Check(!preview.ContainsOwner(Owner),"preview visually detaches selected contacts");
            Check(source.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner)==actual,"preview does not remove live contacts");
            Check(drag.OriginalSnapshot().BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner)==actual,"preview does not remove baseline contacts");
        }
        private static void BaselineIsolation()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            source.Placements.Set(Owner,new Placement(-.2,-.2,.1,1));
            SamePose(drag.OriginalSnapshot().Placements.TryGet(Owner,out var pose)?pose:new Placement(),drag.Original,"later caller mutation cannot change captured baseline");
            Check(!drag.Matches(source),"caller mutation is visible as stale document");
        }
        private static void SnapshotIsolation()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            var snapshot=drag.OriginalSnapshot();
            snapshot.Graph.RemoveComponent(Owner);
            Check(drag.OriginalSnapshot().Graph.Component(Owner)!=null,"caller deletion on returned snapshot cannot delete private owner");
            Check(drag.Owner==Owner,"private drag owner immutable after snapshot edit");
        }
        private static void MatchingCopy()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            Check(drag.Matches(source),"baseline matches original live document");
            Check(drag.Matches(ProjectPhysicalEdits.Copy(source)),"matching uses full document content, not reference identity");
            drag.ProposeOffset(.003,0);
            Check(drag.Matches(source),"visual proposal does not make baseline stale");
        }
        private static void StalePoseRefused()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            source.Placements.Set(Owner,new Placement(-.1,.1,.03,0));
            string changed=source.ToJson();
            Reject(()=>drag.Commit(source,default(BoardId)),"stale live pose blocks drag commit");
            Check(drag.State==PhysicalDragState.Refused,"stale drag transitions to refused");
            Check(drag.Failure.Contains("changed"),"stale refusal describes document conflict");
            SameDocument(source,changed,"stale commit does not overwrite newer authoritative pose");
        }
        private static void StaleOwnerRefused()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var changed=AddRetained(source,"new.owner",new Placement(-.2,-.2,.03,0));
            Reject(()=>drag.Commit(changed,default(BoardId)),"new obstacle owner makes captured drag stale");
            Check(changed.Graph.Component(new ComponentInstanceId("new.owner"))!=null,"refusal preserves newly added owner");
        }
        private static void StalePackageRefused()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var changed=ProjectPhysicalEdits.Replace(source,Owner,source.PhysicalParts.Require(Owner).WithoutCarrier());
            Reject(()=>drag.Commit(changed,default(BoardId)),"carrier metadata change makes captured drag stale");
            Check(changed.PhysicalParts.Require(Owner).Carrier==null,"refusal does not restore obsolete carrier over newer package edit");
        }
        private static void Cancellation()
        {
            var source=Free();
            string before=source.ToJson();
            var drag=new PhysicalDragSession(source,Owner);
            drag.ProposeOffset(.02,-.01);
            drag.Cancel();
            Check(drag.State==PhysicalDragState.Cancelled,"explicit cancel state");
            SamePose(drag.Proposed,drag.Original,"cancel discards pending physical proposal");
            SameDocument(source,before,"cancel leaves live project byte-for-byte unchanged");
        }
        private static void CancelIdempotent()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            drag.Cancel();
            drag.Cancel();
            Check(drag.State==PhysicalDragState.Cancelled,"duplicate cancellation harmless");
            Check(drag.Failure==null,"normal cancellation is not a fabricated rejection");
        }
        private static void CancelSeated()
        {
            var source=SeatedPrimitive();
            string before=source.ToJson();
            var drag=new PhysicalDragSession(source,Owner);
            drag.ProposeOffset(.001,.001);
            drag.PreviewSeats();
            drag.Cancel();
            SameDocument(source,before,"cancel retains every actual seated contact and board mount");
            CheckFit(source);
        }
        private static void CancelledOperationsRefused()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            drag.Cancel();
            Inactive(()=>drag.ProposeOffset(0,0),"cancelled drag cannot propose");
            Inactive(()=>drag.RenderPose(),"cancelled drag cannot render new proposal");
            Inactive(()=>drag.PreviewSeats(),"cancelled drag cannot issue new contact preview");
            Inactive(()=>drag.Commit(source,default(BoardId)),"cancelled drag cannot commit");
            Inactive(()=>drag.Review(),"cancelled drag cannot masquerade as active review");
        }
        private static void CommitFree()
        {
            var source=Free();
            string before=source.ToJson();
            var drag=new PhysicalDragSession(source,Owner);
            var target=drag.ProposeOffset(.01,0);
            var result=drag.Commit(source,default(BoardId));
            Check(drag.State==PhysicalDragState.Committed,"successful drag committed once");
            SamePose(Current(result.Project),target,"free drag output uses physical unlifted target");
            SameDocument(source,before,"successful drag returns new project, never mutates source");
            SameNets(source,result.Project);
        }
        private static void CommitOnce()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            drag.Commit(source,default(BoardId));
            Inactive(()=>drag.Commit(source,default(BoardId)),"completed drag cannot commit twice");
            Inactive(()=>drag.Cancel(),"completed drag cannot later claim cancellation");
            Inactive(()=>drag.ProposeOffset(.001,0),"completed drag cannot move a future selection");
        }
        private static void RefusedCommitOnce()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            source.Placements.Set(Owner,new Placement(-.2,0,.03,0));
            Reject(()=>drag.Commit(source,default(BoardId)),"first stale commit refused");
            Inactive(()=>drag.Commit(drag.OriginalSnapshot(),default(BoardId)),"refused gesture cannot be replayed after restoring old document");
            Inactive(()=>drag.ProposeOffset(0,0),"refused gesture must be restarted explicitly");
        }
        private static void MixedCollisionRefused()
        {
            var source=AddNative(Free(),Other,new Placement(.25,.1,.03,0));
            string before=source.ToJson();
            var drag=new PhysicalDragSession(source,Owner);
            drag.ProposeOffset(.05,0);
            Check(!drag.Review().Clear,"drag review sees mixed-body obstacle at physical proposal");
            Reject(()=>drag.Commit(source,default(BoardId)),"drop cannot bypass known native obstacle");
            Check(drag.State==PhysicalDragState.Refused,"mixed collision ends gesture as refused");
            SameDocument(source,before,"mixed collision preserves source contacts, nets and pose");
        }
        private static void InvalidArguments()
        {
            Reject(()=>new PhysicalDragSession(Free(),Owner,-.001),"negative visual lift");
            Reject(()=>new PhysicalDragSession(Free(),Owner,.021),"unbounded visual lift");
            Reject(()=>new PhysicalDragSession(Free(),Owner,double.NaN),"nonfinite visual lift");
            Reject(()=>new PhysicalDragSession(Free(),Other),"drag owner must exist as retained construction");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new PhysicalDragSession(null,Owner),"null drag baseline");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new PhysicalDragSession(Free(),Owner).Matches(null),"null current document comparison");
        }
        private static void ReportScope()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            string text=drag.Describe();
            Check(text.Contains(Owner.Value),"drag report owner identity");
            Check(text.Contains("visual only"),"drag report distinguishes render lift");
            Check(text.Contains("No graph contacts"),"drag report excludes implicit electrical changes");
            Check(text.Contains("Active"),"drag report actual lifecycle state");
        }
    }
}
