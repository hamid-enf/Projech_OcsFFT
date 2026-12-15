using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PublicationReplayFailureTests
    {
        public static void Run()
        {
            UndoRecovers();
            RedoRecovers();
            UndoRecoveryFailure();
            RedoRecoveryFailure();
            StaleUndo();
            StaleRedo();
            SnapshotPreservedOnRecovery();
            FailedBranchDoesNotEvictHistory();
            RecoveryReadbackCanPoison();
            ResetCannotRunInsidePublisher();
            UndoCannotRunInsidePublisher();
            RedoCannotRunInsidePublisher();
            ReadbackCannotReenter();
            NullEdit();
            NullCandidate();
            NullReset();
            ResetInputIsolation();
            ReceiptScope();
        }
        private static void FailOnce(Workspace workspace)
        {
            int call=0;
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(++call==1) throw new InvalidOperationException("failed after document assignment");
            };
        }
        private static void UndoRecovers()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            var accepted=workspace.Read();
            FailOnce(workspace);
            Is(journal.Undo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.FailedAndRecovered,"undo publication recovered");
            Equal(workspace.Current,accepted,"failed undo restores document before undo attempt");
            Check(journal.UndoCount==1&&journal.RedoCount==0&&journal.Revision==1,"failed undo recovery retains original accepted cursor");
            Check(!journal.RequiresReset,"verified undo recovery does not poison aligned history");
        }
        private static void RedoRecovers()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            var original=workspace.Read();
            FailOnce(workspace);
            Is(journal.Redo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.FailedAndRecovered,"redo publication recovered");
            Equal(workspace.Current,original,"failed redo restores pre-redo original");
            Check(journal.UndoCount==0&&journal.RedoCount==1&&journal.Revision==2,"failed redo recovery leaves redo available");
        }
        private static void UndoRecoveryFailure()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("undo and recovery unavailable");
            Is(journal.Undo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.RecoveryFailed,"undo recovery failure");
            Check(journal.RequiresReset&&!journal.CanUndo&&!journal.CanRedo,"failed undo recovery disables both replay directions");
            Check(journal.UndoCount==1&&journal.Revision==1,"failed recovery does not pretend accepted undo");
        }
        private static void RedoRecoveryFailure()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("redo and recovery unavailable");
            Is(journal.Redo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.RecoveryFailed,"redo recovery failure");
            Check(journal.RequiresReset&&journal.RedoCount==1&&journal.Revision==2,"failed redo recovery cannot advance timeline");
        }
        private static void StaleUndo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            workspace.Current=Moved(workspace.Current,.02);
            var newer=workspace.Read();
            Is(journal.Undo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.RefusedBeforePublication,"stale undo");
            Equal(workspace.Current,newer,"stale undo never restores over unrelated newer document");
            Check(journal.RequiresReset,"stale external replacement requires explicit new history baseline");
        }
        private static void StaleRedo()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            workspace.Current=Moved(workspace.Current,-.02);
            var newer=workspace.Read();
            Is(journal.Redo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.RefusedBeforePublication,"stale redo");
            Equal(workspace.Current,newer,"stale redo preserves unrelated newer authoritative state");
            Check(journal.RequiresReset,"stale redo cannot be retried without explicit reset");
        }
        private static void SnapshotPreservedOnRecovery()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var original=journal.Snapshot();
            FailOnce(workspace);
            var receipt=PublicationFixture.Apply(journal,workspace);
            Is(receipt,ProjectPublicationOutcome.FailedAndRecovered,"apply with recovery");
            Equal(journal.Snapshot(),original,"failed apply retains journal original snapshot");
            Equal(workspace.Current,original,"failed apply recovery verifies same original workspace");
            Check(journal.UndoCount==0&&journal.RedoCount==0&&journal.Revision==0,"recovered failed apply creates no history entry");
        }
        private static void FailedBranchDoesNotEvictHistory()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace,"old accepted");
            journal.Undo(workspace.Read,workspace.Publish);
            long retained=journal.RetainedCharacters;
            FailOnce(workspace);
            Is(PublicationFixture.Apply(journal,workspace,"failed branch"),ProjectPublicationOutcome.FailedAndRecovered,"branch failure");
            Check(journal.RetainedCharacters==retained&&journal.RedoLabel=="old accepted","failed branch cannot evict retained redo records");
        }
        private static void RecoveryReadbackCanPoison()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) { workspace.Current=ProjectPhysicalEdits.Copy(p); throw new InvalidOperationException("scene"); }
            };
            Is(PublicationFixture.Apply(journal,workspace),ProjectPublicationOutcome.RecoveryFailed,"false recovery readback");
            Check(journal.RequiresReset,"callback returning is not enough to keep history healthy");
        }
        private static void ResetCannotRunInsidePublisher()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            workspace.OnPublish=(p,n)=>
            {
                Invalid(()=>journal.Reset(p),"publisher cannot reset own journal during acknowledgement");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Is(PublicationFixture.Apply(journal,workspace),ProjectPublicationOutcome.Applied,"outer apply after reset reentry refusal");
        }
        private static void UndoCannotRunInsidePublisher()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            workspace.OnPublish=(p,n)=>
            {
                Invalid(()=>journal.Undo(workspace.Read,workspace.Publish),"recursive undo inside apply refused");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Is(PublicationFixture.Apply(journal,workspace),ProjectPublicationOutcome.Applied,"outer publication after undo reentry refusal");
            Check(journal.UndoCount==2,"recursive refusal creates no extra history revision");
        }
        private static void RedoCannotRunInsidePublisher()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            workspace.OnPublish=(p,n)=>
            {
                Invalid(()=>journal.Redo(workspace.Read,workspace.Publish),"recursive redo inside redo refused");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Is(journal.Redo(workspace.Read,workspace.Publish),ProjectPublicationOutcome.Applied,"outer redo after recursive refusal");
            Check(journal.UndoCount==1&&journal.Revision==3,"only outer redo acknowledged");
        }
        private static void ReadbackCannotReenter()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var authoritative=workspace.Read();
            workspace.OnRead=n=>
            {
                Invalid(()=>journal.Reset(workspace.Current),"readback callback cannot reset in-flight journal");
                return ProjectPhysicalEdits.Copy(workspace.Current);
            };
            Is(journal.Apply("move",authoritative,p=>Moved(p),workspace.Read,workspace.Publish),ProjectPublicationOutcome.Applied,"outer apply after readback reentry refusal");
        }
        private static void NullEdit()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>journal.Apply("missing",workspace.Current,null,workspace.Read,workspace.Publish),"null staged edit callback");
            Check(journal.Revision==0&&workspace.Publications==0,"null edit validation creates no publication effects");
        }
        private static void NullCandidate()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            Reject(()=>journal.Apply("missing result",workspace.Current,p=>null,workspace.Read,workspace.Publish),"null staged candidate refused");
            Check(journal.Revision==0&&workspace.Publications==0,"null result cannot enter history");
        }
        private static void NullReset()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>journal.Reset(null),"null authoritative reset refused");
            Check(journal.UndoCount==1&&journal.Revision==1,"failed reset preserves accepted history");
        }
        private static void ResetInputIsolation()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            var reset=Moved(workspace.Current);
            journal.Reset(reset);
            var expected=ProjectPhysicalEdits.Copy(reset);
            reset.Graph.Component(Owner).Reference="mutated caller reset object";
            Equal(journal.Snapshot(),expected,"reset owns serialized authoritative copy, not caller mutable project");
        }
        private static void ReceiptScope()
        {
            var workspace=new Workspace();
            var journal=new ProjectPublicationJournal(workspace.Current);
            PublicationFixture.Apply(journal,workspace);
            Check(journal.LastReceipt.Accepted,"journal records actual accepted receipt");
            Check(journal.Describe().Contains("selection, viewport"),"journal does not claim ownership of GUI interaction state");
            Check(journal.Describe().Contains("separate owners"),"journal does not imply accepted solver trajectory restored by document undo");
        }
    }
}
