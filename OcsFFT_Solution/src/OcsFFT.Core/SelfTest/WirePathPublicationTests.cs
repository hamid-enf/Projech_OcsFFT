using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathPublicationTests
    {
        public static void Run()
        {
            ApplyUndoRedo();
            NoOpPreservesRedo();
            SessionOneEntry();
            PreflightRefusal();
            ChangedCurrentRefusal();
            NewBranch();
            LabelsAndChanges();
        }
        private static void ApplyUndoRedo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            Check(workspace.Publications==1,"one route instruction publishes one complete document");
            Check(journal.UndoCount==1&&journal.Revision==1,"one route instruction creates one document operation");
            var accepted=workspace.Read();
            Check(Route(accepted).ControlPoints.Count==3,"published route contains appended control");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo restores route and complete original document");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,accepted,"Redo restores frozen route candidate without rebuilding instruction");
            Check(journal.Matches(workspace.Read()),"route publication leaves authoritative document aligned with history");
        }
        private static void NoOpPreservesRedo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            long revision=journal.Revision;
            int publications=workspace.Publications;
            Apply(journal,workspace,WirePathEdit.Translate(0,0,0)).RequireAccepted();
            Check(journal.RedoCount==1,"no-op route command after Undo retains redo branch");
            Check(journal.Revision==revision,"no-op route command consumes no revision");
            Check(workspace.Publications==publications,"no-op route command invokes no adoption callback");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(Route(workspace.Current).ControlPoints.Count==3,"original redo remains executable after no-op");
        }
        private static void SessionOneEntry()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Clear());
            session.TryEdit(WirePathEdit.Append(P(-.03)));
            session.TryEdit(WirePathEdit.Append(P(.03)));
            session.TryEdit(WirePathEdit.Replace(0,P(-.04)));
            session.Undo();
            session.Redo();
            var plan=session.Prepare(source);
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.UndoCount==1,"many private commands create one document history entry");
            Check(workspace.Publications==1,"many private commands create one external publication");
            Point(Route(workspace.Current).ControlPoints[0],P(-.04),"session publication adopts final private endpoint");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"one document Undo restores entire private sequence");
        }
        private static void PreflightRefusal()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var plan=Draft(source,WirePathEdit.Clear()).Publication();
            var receipt=journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish,
                p=>throw new ArgumentException("render preflight refusal"));
            Check(receipt.Outcome==ProjectPublicationOutcome.RefusedBeforePublication,"route render preflight refusal classified before adoption");
            Check(workspace.Publications==0,"route render preflight refusal invokes no publisher");
            Check(journal.UndoCount==0&&journal.Revision==0,"route render preflight refusal creates no history");
            Same(workspace.Current,source,"route render preflight refusal preserves exact authoritative source");
        }
        private static void ChangedCurrentRefusal()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.Current.Title="new external title";
            var plan=Draft(source,WirePathEdit.Clear()).Publication();
            var receipt=journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish);
            Check(!receipt.Accepted,"journal refuses stale route authoritative baseline");
            Check(workspace.Publications==0,"journal stale route refusal invokes no adoption");
            Check(workspace.Current.Title=="new external title","journal stale route refusal preserves newer title");
            Check(journal.UndoCount==0,"journal stale route refusal retains cursor");
        }
        private static void NewBranch()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Apply(journal,workspace,WirePathEdit.Clear()).RequireAccepted();
            Check(journal.RedoCount==0&&journal.UndoCount==1,"accepted different route edit replaces undone document branch");
            Check(Route(workspace.Current).ControlPoints.Count==0,"new branch candidate is clear, not original append");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(Route(workspace.Current).ControlPoints.Count==0,"new branch Redo does not resurrect discarded append");
        }
        private static void LabelsAndChanges()
        {
            var source=Source();
            foreach(var edit in new[] {WirePathEdit.Append(P()),WirePathEdit.Clear(),WirePathEdit.Remove(0),WirePathEdit.Mode(Lab.Domain.WireRoutingMode.Polyline)})
            {
                var draft=Draft(source,edit);
                Check(!string.IsNullOrWhiteSpace(draft.Label),"every route command has bounded meaningful history label");
                Check(draft.Label==edit.Describe(),"single command review uses exact instruction label");
                draft.Changes.RequireOnlySections(new[] {"wireRoutes"});
                Check(draft.Describe().Contains("not cable-length"),"review text does not misrepresent geometry as cable certification");
            }
        }
    }
}
