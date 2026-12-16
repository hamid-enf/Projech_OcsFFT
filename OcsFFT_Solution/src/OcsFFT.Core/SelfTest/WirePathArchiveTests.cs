using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathArchiveTests
    {
        public static void Run()
        {
            Applied();
            Undone();
            RestoredUndo();
            RestoredRedo();
            Chain();
            NoOpNotStored();
            ArchiveExportsPrivate();
            SavingDoesNotPublish();
        }
        private static ProjectHistoryArchive Reload(ProjectPublicationJournal journal,PublicationFixture.Workspace workspace)
            =>ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Read()).ToJson());
        private static void Applied()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var archive=Reload(journal,workspace);
            Check(archive.Entries.Count==1&&archive.Cursor==1,"accepted route operation archived at applied cursor");
            Same(archive.Current(),workspace.Current,"archive current retains accepted exact authored route");
            Same(archive.Entries[0].Before(),source,"archive before retains complete original document");
            Check(archive.Entries[0].MatchesAfter(workspace.Current),"archive after matches exact accepted controls");
        }
        private static void Undone()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var archive=Reload(journal,workspace);
            Check(archive.UndoCount==0&&archive.RedoCount==1,"undone route archive retains original redo branch");
            Same(archive.Current(),source,"undone archive current is original, not route candidate");
            Check(Route(archive.Entries[0].After()).ControlPoints.Count==3,"undone archive still retains exact appended redo endpoint");
        }
        private static void RestoredUndo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,WirePathEdit.Clear()).RequireAccepted();
            var restored=ProjectPublicationJournal.FromArchive(Reload(journal,workspace),workspace.Read());
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"restored history Undo restores exact authored controls, mode and appearance");
            Check(restored.RedoCount==1,"restored route Undo exposes clear redo");
        }
        private static void RestoredRedo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var accepted=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var restored=ProjectPublicationJournal.FromArchive(Reload(journal,workspace),workspace.Read());
            restored.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,accepted,"restored route Redo replays frozen endpoint without rerunning parser or projection");
            Check(restored.UndoCount==1&&restored.RedoCount==0,"restored route Redo advances cursor once");
        }
        private static void Chain()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var first=workspace.Read();
            Apply(journal,workspace,WirePathEdit.Appearance(0xFF336699u,.0008)).RequireAccepted();
            var archive=Reload(journal,workspace);
            Check(archive.Entries.Count==2,"separate route commands archive as separate user operations");
            Same(archive.Entries[1].Before(),first,"archive chain retains exact intermediate authored route");
            var restored=ProjectPublicationJournal.FromArchive(archive,workspace.Read());
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,first,"first restored Undo retains appended geometry before appearance edit");
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second restored Undo restores original route");
        }
        private static void NoOpNotStored()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,WirePathEdit.Translate(0,0,0)).RequireAccepted();
            var archive=Reload(journal,workspace);
            Check(archive.Entries.Count==0&&archive.Revision==0,"exact route no-op does not consume archive capacity or revision");
            Same(archive.Current(),source,"empty no-op archive retains original document");
        }
        private static void ArchiveExportsPrivate()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            var archive=Reload(journal,workspace);
            var exported=archive.Current();
            exported.WireRoutes.Remove(Id);
            exported.Title="mutated archive export";
            Check(Route(archive.Current()).ControlPoints.Count==3,"archive current export cannot mutate frozen route inventory");
            Check(archive.Current().Title!="mutated archive export","archive export metadata does not alias retained endpoint");
            Check(archive.Entries[0].MatchesAfter(workspace.Read()),"archive current export mutation cannot change entry integrity");
        }
        private static void SavingDoesNotPublish()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            int count=workspace.Publications;
            long revision=journal.Revision;
            var archive=Reload(journal,workspace);
            Check(workspace.Publications==count,"route archive export/reopening never invokes document publisher");
            Check(journal.Revision==revision,"route archive export/reopening never advances journal revision");
            Check(archive.MatchesCurrent(workspace.Read()),"archive export/reopening leaves current authoring document unchanged");
        }
    }
}
