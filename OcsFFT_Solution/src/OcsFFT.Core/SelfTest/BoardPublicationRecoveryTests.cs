using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardPublicationRecoveryTests
    {
        public static void Run()
        {
            PreflightRefusal();
            ThrowsBeforeAdoption();
            ThrowsAfterAdoption();
            MissingAdoption();
            WrongChildReadback();
            WrongBoardReadback();
            RecoveryFailure();
            EarlierUndoSurvives();
            FailedBranchKeepsRedo();
            RetryAfterRecovery();
        }
        private static void PreflightRefusal()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var receipt=journal.Apply("board preflight",source,p=>Draft(p).Candidate(),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("synthetic board mesh refusal"));
            Check(receipt.Outcome==ProjectPublicationOutcome.RefusedBeforePublication,"board exterior preflight can refuse publication");
            Check(workspace.Publications==0,"preflight refusal does not install trial board pose");
            Check(!receipt.PublicationAttempted&&!receipt.RecoveryAttempted,"preflight refusal needs no document rollback");
            Same(workspace.Current,source,"preflight refusal preserves original board and seats");
            Check(journal.UndoCount==0&&journal.Revision==0,"preflight refusal creates no assembly history");
        }
        private static void ThrowsBeforeAdoption()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("synthetic board callback refusal");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"pre-adoption callback refusal recovers board source");
            Same(workspace.Current,source,"pre-adoption refusal keeps complete original assembly");
            Check(journal.UndoCount==0&&!journal.RequiresReset,"verified recovery keeps journal usable");
            Check(journal.Matches(workspace.Read()),"pre-adoption recovery leaves journal aligned");
        }
        private static void ThrowsAfterAdoption()
        {
            var source=WithRoute(Legacy());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new InvalidOperationException("synthetic redraw failure after board adoption");
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"post-adoption rendering failure recovers whole assembly");
            Check(workspace.Publications==2&&receipt.RecoveryAttempted,"post-adoption failure performs explicit original-document publication");
            Same(workspace.Current,source,"post-adoption failure leaves no trial route or owner pose");
            Check(journal.Revision==0&&journal.UndoCount==0,"failed redraw cannot create accepted assembly history");
        }
        private static void MissingAdoption()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>{};
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"callback return alone does not prove board adoption");
            Same(workspace.Current,source,"missing adoption cannot create phantom board movement");
            Check(!journal.CanUndo,"missing adoption cannot create phantom Undo entry");
        }
        private static void WrongChildReadback()
        {
            var source=Legacy();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n!=1) return;
                var wrong=Pose(workspace.Current);
                wrong.X+=.001;
                workspace.Current.Placements.Set(Owner,wrong);
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"correct board with wrong child pose fails authoritative readback");
            Same(workspace.Current,source,"wrong child readback restores all original assembly poses");
            Check(journal.UndoCount==0,"partially moved assembly cannot enter accepted history");
        }
        private static void WrongBoardReadback()
        {
            var source=Empty();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) Board(workspace.Current).SetPlacement(new Placement(.11,.08,0,0));
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"nearby but unrequested board frame is not adopted as successful edit");
            Same(workspace.Current,source,"wrong board frame recovers exact original");
            Check(journal.Matches(workspace.Read()),"wrong-frame recovery leaves consistent journal");
        }
        private static void RecoveryFailure()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            workspace.OnPublish=(p,n)=>throw new InvalidOperationException("synthetic persistent board renderer failure");
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.RecoveryFailed,"persistent failure is not called recovered");
            Check(journal.RequiresReset,"unverified assembly recovery quarantines journal");
            Check(!journal.CanUndo&&!journal.CanRedo,"quarantine exposes no actionable assembly replay");
            Closed(()=>Apply(journal,workspace),"quarantined journal refuses further board edits");
            Check(journal.UndoCount==0,"unverified recovery records no accepted board move");
        }
        private static void EarlierUndoSurvives()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            var accepted=workspace.Read();
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==2) throw new InvalidOperationException("synthetic second board redraw failure");
            };
            Check(Apply(journal,workspace,.02,.01).Outcome==ProjectPublicationOutcome.FailedAndRecovered,"later move failure recovers independently");
            Same(workspace.Current,accepted,"later failure retains previously accepted assembly destination");
            Check(journal.UndoCount==1&&journal.Revision==1,"later failure retains original history entry and revision");
            workspace.OnPublish=null;
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,0,"earlier accepted board move remains undoable after failure");
        }
        private static void FailedBranchKeepsRedo()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==3) throw new InvalidOperationException("synthetic branch redraw failure");
            };
            Check(Apply(journal,workspace,.12,.06).Outcome==ProjectPublicationOutcome.FailedAndRecovered,"failed branch restores original workspace");
            Check(journal.RedoCount==1&&journal.UndoCount==0,"failed new branch retains previous assembly redo");
            workspace.OnPublish=null;
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(Board(workspace.Current).Placement.X,.1,"preserved redo uses original destination, not failed branch");
        }
        private static void RetryAfterRecovery()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new ArgumentException("synthetic one-time assembly callback failure");
            };
            Check(Apply(journal,workspace).Outcome==ProjectPublicationOutcome.FailedAndRecovered,"one-time callback failure verified recovered");
            Apply(journal,workspace).RequireAccepted();
            Check(journal.UndoCount==1&&journal.Revision==1,"successful retry logs only accepted board operation");
            Near(Board(workspace.Current).Placement.X,.1,"successful retry reaches requested board destination");
            Check(journal.Matches(workspace.Read()),"successful retry leaves authoritative journal aligned");
        }
    }
}
