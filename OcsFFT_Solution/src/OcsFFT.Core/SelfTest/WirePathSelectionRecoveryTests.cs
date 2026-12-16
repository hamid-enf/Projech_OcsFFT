using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;
using static Enf.OcsFFT.Core.WirePathSelectionTests;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathSelectionRecoveryTests
    {
        public static void Run()
        {
            PartialAdoption();
            ThrowsAfterAdoption();
            Preflight();
            ArchiveReplay();
            NoOpPreservesRedo();
            UnselectedStaleChange();
        }
        private static void PartialAdoption()
        {
            var source=Multi();
            var plan=Selected(source,WirePathEdit.Clear()).Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) workspace.Current.WireRoutes.Set(Route(source,Second));
            };
            var receipt=journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"only first selected route adopted is rejected as incomplete document");
            Same(workspace.Current,source,"partial selection adoption restores both original paths");
            Check(journal.UndoCount==0,"partial selection adoption cannot create accepted history");
        }
        private static void ThrowsAfterAdoption()
        {
            var source=Multi();
            var plan=Selected(source,WirePathEdit.Clear()).Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new InvalidOperationException("failure after selected routes installed");
            };
            var receipt=journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"post-adoption selection render failure restores complete source");
            Check(workspace.Publications==2,"post-adoption selection failure explicitly republishes restoration");
            Same(workspace.Current,source,"selection render failure leaves neither selected path cleared");
        }
        private static void Preflight()
        {
            var source=Multi();
            var plan=Selected(source,WirePathEdit.Clear()).Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var receipt=journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("selected-route mesh preflight refusal"));
            Check(receipt.Outcome==ProjectPublicationOutcome.RefusedBeforePublication,"selection preflight can refuse without external mutation");
            Check(workspace.Publications==0&&journal.UndoCount==0,"selection preflight refusal creates no adoption or history");
            Same(workspace.Current,source,"selection preflight refusal preserves original selected paths");
        }
        private static void ArchiveReplay()
        {
            var source=Multi();
            var plan=Selected(source,WirePathEdit.Clear()).Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Read()).ToJson());
            var restored=ProjectPublicationJournal.FromArchive(archive,workspace.Read());
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"archived selection Undo restores all original path members");
            restored.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,plan.After(),"archived selection Redo restores exact frozen multi-route endpoint");
        }
        private static void NoOpPreservesRedo()
        {
            var source=Multi();
            var plan=Selected(source,WirePathEdit.Clear()).Authorize(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var noOp=Selected(workspace.Read(),WirePathEdit.Translate(0,0,0)).Authorize(workspace.Read());
            int count=workspace.Publications;
            journal.Apply(noOp.Label,workspace.Read(),p=>noOp.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.RedoCount==1,"selected no-op preserves earlier multi-route redo branch");
            Check(workspace.Publications==count,"selected no-op invokes no external publisher");
        }
        private static void UnselectedStaleChange()
        {
            var source=Multi();
            var draft=Selected(source,WirePathEdit.Clear());
            source.WireRoutes.Set(Route(source,Third).WithControlPoints(new[] {P(.3)}));
            Bad(()=>draft.Authorize(source),"newer unselected-route edit invalidates full-document selection precondition");
            Point(Route(source,Third).ControlPoints[0],P(.3),"stale selection refusal preserves unselected newer path");
            Check(Route(source).ControlPoints.Count==2,"stale selection refusal never publishes selected clear");
        }
    }
}
