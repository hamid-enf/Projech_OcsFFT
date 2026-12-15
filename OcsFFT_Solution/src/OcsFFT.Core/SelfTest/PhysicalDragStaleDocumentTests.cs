using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalDragStaleDocumentTests
    {
        public static void Run()
        {
            DeletedOwner();
            AddedUnknownOwner();
            AddedMarker();
            RenamedOwner();
            MovedBoard();
            RotatedBoard();
            RemovedCarrier();
            ChangedAngle();
            ChangedHeight();
            DetachWhileDragging();
            IdenticalRoundTrip();
            CancelBeforeDocumentChange();
            NullCommitRefused();
            IndependentGestures();
            CopyAfterRefusal();
            FailureReport();
            CancelledStateStable();
            PreviewCollectionsIndependent();
        }
        private static void RefuseChanged(LabProject source,PhysicalDragSession drag,string detail)
        {
            string before=source.ToJson();
            Check(!drag.Matches(source),detail+" changes captured full-document fingerprint");
            Reject(()=>drag.Commit(source,default(BoardId)),detail+" refuses stale commit");
            Check(drag.State==PhysicalDragState.Refused,detail+" ends gesture as refused");
            SameDocument(source,before,detail+" preserves newer authoritative document");
        }
        private static void DeletedOwner()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var changed=ProjectPhysicalEdits.Remove(source,Owner);
            RefuseChanged(changed,drag,"deleted selected owner");
            Check(changed.Graph.Component(Owner)==null,"stale drag cannot resurrect deleted graph owner");
        }
        private static void AddedUnknownOwner()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            RefuseChanged(Unknown(source),drag,"new unresolved owner");
        }
        private static void AddedMarker()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            source.Graph.AddComponent(Other,new ComponentDefinitionId("reference.voltage"),"GND");
            RefuseChanged(source,drag,"new explicit datum marker");
        }
        private static void RenamedOwner()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            source.Graph.Component(Owner).Reference="R-renamed";
            RefuseChanged(source,drag,"changed reference designator");
            Check(source.Graph.Component(Owner).Reference=="R-renamed","stale commit cannot revert owner reference");
        }
        private static void MovedBoard()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            Board(source).SetPlacement(new Placement(.01,.02,0,0));
            RefuseChanged(source,drag,"moved board");
        }
        private static void RotatedBoard()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            Board(source).SetPlacement(new Placement(0,0,0,Math.PI*.5));
            RefuseChanged(source,drag,"rotated board");
        }
        private static void RemovedCarrier()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var changed=PhysicalCarrierPlacement.Remove(source,Owner);
            RefuseChanged(changed,drag,"removed physical carrier");
            Check(changed.PhysicalParts.Require(Owner).Carrier==null,"new carrier removal not overwritten by old gesture baseline");
        }
        private static void ChangedAngle()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var pose=Current(source);
            pose.RotationRadians=.7;
            source.Placements.Set(Owner,pose);
            RefuseChanged(source,drag,"changed owner angle");
        }
        private static void ChangedHeight()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var pose=Current(source);
            pose.Z+=.005;
            source.Placements.Set(Owner,pose);
            RefuseChanged(source,drag,"changed owner height");
        }
        private static void DetachWhileDragging()
        {
            var source=SeatedPrimitive();
            var drag=new PhysicalDragSession(source,Owner);
            var changed=ProjectPhysicalSeating.Detach(source,Owner);
            RefuseChanged(changed,drag,"changed actual contact inventory");
            Check(!changed.BreadboardSeats.ContainsOwner(Owner),"stale gesture cannot restore intentionally detached contacts");
        }
        private static void IdenticalRoundTrip()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var copy=ProjectPhysicalEdits.Copy(source);
            Check(drag.Matches(copy),"unchanged serialization round trip does not falsely invalidate drag");
            drag.Cancel();
            Check(drag.Matches(copy),"cancellation does not change original comparison baseline");
        }
        private static void CancelBeforeDocumentChange()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            drag.Cancel();
            source.Placements.Set(Owner,new Placement(-.2,.1,.03,0));
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>drag.Commit(source,default(BoardId)),"cancelled gesture cannot later overwrite changed document");
            Check(drag.State==PhysicalDragState.Cancelled,"attempted replay preserves cancelled state");
        }
        private static void NullCommitRefused()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>drag.Commit(null,default(BoardId)),"null live document rejected at commit");
            Check(drag.State==PhysicalDragState.Refused,"null commit cannot leave replayable active gesture");
            Check(!string.IsNullOrEmpty(drag.Failure),"null commit records refusal for diagnostics");
        }
        private static void IndependentGestures()
        {
            var source=Free();
            var first=new PhysicalDragSession(source,Owner);
            var second=new PhysicalDragSession(source,Owner);
            first.ProposeOffset(.01,0);
            second.ProposeOffset(-.01,0);
            var committed=first.Commit(source,default(BoardId));
            Reject(()=>second.Commit(committed.Project,default(BoardId)),"second gesture cannot overwrite first committed document");
            Near(Current(committed.Project).X,.21,"first committed movement preserved after stale competing gesture");
        }
        private static void CopyAfterRefusal()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            var newer=AddNative(source,Other,new Placement(-.2,-.2,.03,0));
            Reject(()=>drag.Commit(newer,default(BoardId)),"stale new-owner commit refused");
            var snapshot=drag.OriginalSnapshot();
            Check(snapshot.Graph.Component(Other)==null,"diagnostic original snapshot still original, not newer document");
            Check(snapshot.PhysicalParts.Require(Owner).Carrier!=null,"original package and separate carrier retained in diagnostic snapshot");
        }
        private static void FailureReport()
        {
            var source=Free();
            var drag=new PhysicalDragSession(source,Owner);
            source.Placements.Set(Owner,new Placement(-.2,.1,.03,0));
            Reject(()=>drag.Commit(source,default(BoardId)),"stale failure report authored");
            string text=drag.Describe();
            Check(text.Contains("Refused")&&text.Contains("Refusal:"),"report includes actual terminal failure state and reason");
            Check(text.Contains("changed during drag"),"report does not replace stale failure with unsupported collision claim");
        }
        private static void CancelledStateStable()
        {
            var drag=new PhysicalDragSession(Free(),Owner);
            drag.ProposeOffset(.01,0);
            drag.Cancel();
            for(int attempt=0;attempt<3;attempt++) drag.Cancel();
            Check(drag.State==PhysicalDragState.Cancelled&&drag.Failure==null,"repeated input-release cancellation remains a normal cancellation");
            SamePose(drag.Proposed,drag.Original,"repeated cancellation never accumulates preview lift");
        }
        private static void PreviewCollectionsIndependent()
        {
            var source=SeatedPrimitive();
            var drag=new PhysicalDragSession(source,Owner);
            var first=drag.PreviewPlacements();
            var second=drag.PreviewPlacements();
            first.Clear();
            Check(second.ContainsKey(Owner),"separate preview placement snapshots do not alias");
            var seats=drag.PreviewSeats();
            Check(!seats.Seats.Any(s=>s.Pin.Owner==Owner),"returned visual contact preview contains no seated owner contacts");
            Check(drag.OriginalSnapshot().BreadboardSeats.ContainsOwner(Owner),"baseline retains actual seats despite every preview removal");
        }
    }
}
