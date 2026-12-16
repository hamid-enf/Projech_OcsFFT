using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentPublicationRecoveryTests
    {
        public static void Run()
        {
            PreflightRefused();
            ThrowsBeforeAdoption();
            ThrowsAfterAdoption();
            CallbackDoesNothing();
            WrongLayoutReadback();
            WrongOtherFieldReadback();
            RecoveryCannotVerify();
            ExistingHistorySurvives();
            FailedBranchKeepsRedo();
            RetryAfterRecovery();
        }
        private static void PreflightRefused()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            var receipt=journal.Apply("instrument preflight",source,
                p=>BenchInstrumentMotion.MoveTo(p,Scope,-.145,.4).After(),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("synthetic instrument mesh refusal"));
            Check(receipt.Outcome==ProjectPublicationOutcome.RefusedBeforePublication,"mesh preflight can refuse instrument movement");
            Check(workspace.Publications==0,"mesh refusal publishes no layout");
            Check(!receipt.PublicationAttempted&&!receipt.RecoveryAttempted,"mesh refusal needs no scene rollback");
            Same(workspace.Current,source,"mesh refusal preserves full original document");
            Check(journal.UndoCount==0&&journal.Revision==0,"mesh refusal adds no history");
        }
        private static void ThrowsBeforeAdoption()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,call)=>
            {
                if(call==1) throw new InvalidOperationException("synthetic layout callback failure");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"pre-adoption failure explicitly recovered");
            Check(receipt.RecoveryAttempted,"pre-adoption failure verifies restoration through callback");
            Same(workspace.Current,source,"pre-adoption failure restores exact layout source");
            Check(journal.UndoCount==0&&!journal.RequiresReset,"verified recovery keeps empty journal usable");
            Check(journal.Matches(workspace.Read()),"recovered instrument document agrees with journal");
        }
        private static void ThrowsAfterAdoption()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,call)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(call==1) throw new ArgumentException("synthetic redraw failure after body layout adoption");
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"post-adoption render failure recovered");
            Check(workspace.Publications==2,"render failure adopts candidate then whole original layout");
            Same(workspace.Current,source,"render failure leaves no trial body movement");
            Check(journal.UndoCount==0&&journal.Revision==0,"failed render cannot add instrument Undo entry");
            Check(!journal.RequiresReset,"verified render recovery needs no history reset");
        }
        private static void CallbackDoesNothing()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,call)=>{};
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"callback return alone does not prove layout adoption");
            Check(receipt.RecoveryAttempted,"missing adoption verified against original");
            Same(workspace.Current,source,"no-op publisher cannot create phantom body movement");
            Check(!journal.CanUndo,"no-op publisher cannot create phantom Undo entry");
        }
        private static void WrongLayoutReadback()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,call)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(call==1) Check(workspace.Current.InstrumentLayout.TryPlace(Scope,-.145,.45),"synthetic incorrect body destination valid as document");
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"nearby but unrequested body destination rejected by readback");
            Same(workspace.Current,source,"wrong destination recovered to original layout");
            Check(journal.UndoCount==0,"wrong destination cannot be logged as accepted movement");
            Check(journal.Matches(workspace.Read()),"wrong-destination recovery leaves consistent journal");
        }
        private static void WrongOtherFieldReadback()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,call)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(call==1) workspace.Current.Title="unexpected metadata rewrite";
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"correct layout with wrong metadata is not accepted");
            Same(workspace.Current,source,"layout callback side-effect recovered with whole document");
            Check(journal.UndoCount==0,"side-effecting layout callback cannot enter accepted history");
        }
        private static void RecoveryCannotVerify()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            workspace.OnPublish=(p,call)=>throw new InvalidOperationException("synthetic persistent body renderer failure");
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.RecoveryFailed,"persistent instrument callback failure not called recovered");
            Check(journal.RequiresReset,"unverified body recovery quarantines document journal");
            Check(!journal.CanUndo&&!journal.CanRedo,"quarantine exposes no actionable replay");
            Closed(()=>Apply(journal,workspace),"quarantined journal rejects new body moves");
            Closed(()=>journal.Undo(workspace.Read,workspace.Publish),"quarantined journal rejects Undo");
            Check(journal.UndoCount==0,"failed recovery creates no accepted body move");
        }
        private static void ExistingHistorySurvives()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            var accepted=workspace.Read();
            workspace.OnPublish=(p,call)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(call==2) throw new InvalidOperationException("synthetic second move failure");
            };
            var receipt=Apply(journal,workspace,Scope,.45);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"second instrument move can recover independently");
            Same(workspace.Current,accepted,"second failure preserves previously accepted body move");
            Check(journal.UndoCount==1&&journal.Revision==1,"second failure retains first history entry and revision");
            workspace.OnPublish=null;
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.132,"existing first move remains undoable after later failure");
        }
        private static void FailedBranchKeepsRedo()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            workspace.OnPublish=(p,call)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(call==3) throw new InvalidOperationException("synthetic branch redraw failure");
            };
            var receipt=Apply(journal,workspace,Scope,.45);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"failed new branch recovered");
            Check(journal.RedoCount==1&&journal.UndoCount==0,"failed branch retains previous redo destination");
            workspace.OnPublish=null;
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"preserved redo uses original accepted destination");
        }
        private static void RetryAfterRecovery()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            workspace.OnPublish=(p,call)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(call==1) throw new ArgumentException("synthetic one-time layout failure");
            };
            Check(Apply(journal,workspace).Outcome==ProjectPublicationOutcome.FailedAndRecovered,"one-time failure recovered before retry");
            Apply(journal,workspace).RequireAccepted();
            Check(journal.UndoCount==1&&journal.Revision==1,"successful retry records only one accepted move");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"retry adopts requested body destination");
            Check(!journal.RequiresReset,"successful retry leaves journal healthy");
        }
    }
}
