using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathRecoveryTests
    {
        public static void Run()
        {
            ThrowsBeforeAdoption();
            ThrowsAfterAdoption();
            ReturnsWithoutAdoption();
            WrongRouteReadback();
            WrongMetadataReadback();
            RecoveryFailure();
            RetryAfterRecovery();
            FailedBranchKeepsRedo();
            EarlierUndoSurvives();
        }
        private static void ThrowsBeforeAdoption()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("synthetic route renderer refusal");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"pre-adoption route callback exception recovers complete original");
            Check(receipt.PublicationAttempted&&receipt.RecoveryAttempted,"callback exception records adoption and recovery attempts");
            Same(workspace.Current,source,"pre-adoption route exception preserves exact original document");
            Check(journal.UndoCount==0&&!journal.RequiresReset,"verified route recovery leaves journal usable without accepted entry");
        }
        private static void ThrowsAfterAdoption()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new InvalidOperationException("synthetic failure after new route installed");
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"post-adoption render exception recovers original path");
            Check(workspace.Publications==2,"post-adoption render failure explicitly publishes restoration document");
            Same(workspace.Current,source,"post-adoption render exception leaves no appended trial point");
            Check(journal.Revision==0&&journal.UndoCount==0,"failed route render creates no accepted history");
        }
        private static void ReturnsWithoutAdoption()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>{};
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"callback return alone is not route adoption proof");
            Check(journal.Matches(workspace.Read()),"missing route adoption recovery leaves original history aligned");
            Same(workspace.Current,source,"missing adoption retains original controls");
        }
        private static void WrongRouteReadback()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) workspace.Current.WireRoutes.Set(Route(p).WithControlPoints(new[] {P(.09)}));
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"wrong route controls in readback refuse adoption");
            Same(workspace.Current,source,"wrong route readback recovers complete original control order");
            Check(journal.UndoCount==0&&journal.Revision==0,"wrong route readback cannot consume cursor or revision");
        }
        private static void WrongMetadataReadback()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) workspace.Current.Title="unrequested callback title";
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"correct route with wrong unrelated title is not accepted document endpoint");
            Same(workspace.Current,source,"wrong metadata readback recovers route and unrelated fields together");
            Check(!journal.RequiresReset,"verified unrelated-field recovery leaves route history editable");
        }
        private static void RecoveryFailure()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                workspace.Current.Title="incorrect on every publication";
            };
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.RecoveryFailed,"unverified restoration is explicit recovery failure");
            Check(journal.RequiresReset,"unverified route restoration quarantines document history");
            Check(journal.UndoCount==0,"unverified route restoration cannot create accepted instruction entry");
            Check(!receipt.Accepted&&receipt.RecoveryFailure!=null,"recovery failure retains explicit refusal evidence");
        }
        private static void RetryAfterRecovery()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                if(n==1) throw new InvalidOperationException("first route publication only");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Check(!Apply(journal,workspace).Accepted,"first route publication can fail and recover");
            workspace.OnPublish=null;
            Apply(journal,workspace).RequireAccepted();
            Check(journal.UndoCount==1&&journal.Revision==1,"successful retry after recovery creates exactly one accepted entry");
            Check(Route(workspace.Current).ControlPoints.Count==3,"successful retry appends once, not once per failed attempt");
        }
        private static void FailedBranchKeepsRedo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            long revision=journal.Revision;
            int before=workspace.Publications;
            workspace.OnPublish=(p,n)=>
            {
                if(n==before+1) throw new InvalidOperationException("refuse replacement branch");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Check(!Apply(journal,workspace,WirePathEdit.Clear()).Accepted,"new branch candidate may fail publication");
            Check(journal.RedoCount==1&&journal.Revision==revision,"failed replacement branch preserves old redo and revision");
            workspace.OnPublish=null;
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(Route(workspace.Current).ControlPoints.Count==3,"preserved redo is original append, not refused clear");
        }
        private static void EarlierUndoSurvives()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var accepted=workspace.Read();
            int before=workspace.Publications;
            workspace.OnPublish=(p,n)=>
            {
                if(n==before+1) throw new InvalidOperationException("refuse second operation");
                workspace.Current=ProjectPhysicalEdits.Copy(p);
            };
            Check(!Apply(journal,workspace,WirePathEdit.Clear()).Accepted,"second operation can fail after accepted first");
            Same(workspace.Current,accepted,"second-operation recovery restores accepted intermediate endpoint");
            Check(journal.UndoCount==1,"second-operation failure preserves earlier accepted entry");
            workspace.OnPublish=null;
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"earlier accepted route Undo remains executable after later failure");
        }
    }
}
