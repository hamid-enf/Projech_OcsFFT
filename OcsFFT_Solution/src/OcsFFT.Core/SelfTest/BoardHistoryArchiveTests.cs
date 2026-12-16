using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardHistoryArchiveTests
    {
        public static void Run()
        {
            AppliedArchive();
            UndoneArchive();
            RestoredUndo();
            RestoredRedo();
            MultipleTransforms();
            NoOpNotArchived();
            ExportDoesNotPublish();
            ArchiveEndpointsPrivate();
        }
        private static void AppliedArchive()
        {
            var source=WithRoute(Legacy());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Read()).ToJson());
            Check(archive.UndoCount==1&&archive.RedoCount==0,"applied board archive records one undoable operation");
            Check(archive.Entries.Count==1&&archive.Cursor==1,"applied board archive stores complete operation at accepted cursor");
            Same(archive.Current(),workspace.Current,"applied archive current document retains transformed assembly");
            Same(archive.Entries[0].Before(),source,"archive retains exact original board and world route anchors");
            Check(archive.Entries[0].MatchesAfter(workspace.Current),"archive retains exact accepted assembly endpoint");
        }
        private static void UndoneArchive()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Read()).ToJson());
            Check(archive.UndoCount==0&&archive.RedoCount==1,"undone board archive retains original redo branch");
            Same(archive.Current(),source,"undone archive current is original assembly, not transformed candidate");
            Near(Board(archive.Entries[0].After()).Placement.X,.1,"undone archive still retains accepted redo destination");
        }
        private static void RestoredUndo()
        {
            var source=Retained();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Read()).ToJson());
            var restored=ProjectPublicationJournal.FromArchive(archive,workspace.Read());
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"restored history can Undo complete retained board/carrier assembly");
            Check(restored.RedoCount==1,"restored board Undo exposes original redo");
            Contacts(source,workspace.Current);
        }
        private static void RestoredRedo()
        {
            var source=WithRoute(Legacy());
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            var accepted=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Read()).ToJson());
            var restored=ProjectPublicationJournal.FromArchive(archive,workspace.Read());
            restored.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,accepted,"restored history replays frozen route/board candidate without replanning");
            Check(restored.UndoCount==1&&restored.RedoCount==0,"restored Redo advances assembly cursor exactly once");
        }
        private static void MultipleTransforms()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            var first=workspace.Read();
            Apply(journal,workspace,.02,.03,-.2).RequireAccepted();
            var last=workspace.Read();
            var archive=ProjectHistoryArchive.FromJson(journal.ExportArchive(workspace.Read()).ToJson());
            Check(archive.Entries.Count==2,"archive stores successive board transforms as distinct user operations");
            Same(archive.Entries[1].Before(),first,"archive chain preserves exact intermediate board frame");
            var restored=ProjectPublicationJournal.FromArchive(archive,last);
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,first,"restored first Undo returns intermediate board frame");
            restored.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"restored second Undo returns original board frame");
        }
        private static void NoOpNotArchived()
        {
            var source=Native();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,0,0,2*Math.PI).RequireAccepted();
            var archive=journal.ExportArchive(workspace.Read());
            Check(archive.Entries.Count==0&&archive.Revision==0,"whole board turn does not consume archive capacity");
            Same(archive.Current(),source,"empty no-op archive retains exact original document");
        }
        private static void ExportDoesNotPublish()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            int publications=workspace.Publications;
            long revision=journal.Revision;
            var text=journal.ExportArchive(workspace.Read()).ToJson();
            var loaded=ProjectHistoryArchive.FromJson(text);
            Check(workspace.Publications==publications,"archive serialization/reopening publishes no document");
            Check(journal.Revision==revision,"archive serialization/reopening does not advance history revision");
            Check(loaded.MatchesCurrent(workspace.Read()),"reopened archive matches unchanged authoritative assembly");
        }
        private static void ArchiveEndpointsPrivate()
        {
            var workspace=new PublicationFixture.Workspace(Native());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            var archive=journal.ExportArchive(workspace.Read());
            var exported=archive.Current();
            exported.Title="mutated archive export";
            Check(!archive.MatchesCurrent(exported),"archive current export cannot rewrite integrity precondition");
            Check(archive.Current().Title!="mutated archive export","archive current document remains private");
            Check(archive.Entries[0].MatchesAfter(workspace.Read()),"archive endpoint remains exact after current export mutation");
        }
    }
}
