using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathMixedHistoryTests
    {
        public static void Run()
        {
            BoardThenPath();
            PathThenBoard();
            InstrumentThenPath();
            PathThenInstrument();
            MetadataThenPath();
            ConsecutivePathCommands();
        }
        private static void BoardThenPath()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            BoardMotionFixture.Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            var boardMoved=workspace.Read();
            Apply(journal,workspace,WirePathEdit.Clear()).RequireAccepted();
            BoardMotionFixture.SamePose(BoardMotionFixture.Board(workspace.Current).Placement,BoardMotionFixture.Board(boardMoved).Placement,"route clear preserves earlier board frame");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,boardMoved,"Undo route restores board-transformed source route anchors");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo restores original board, children and routes together");
        }
        private static void PathThenBoard()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var pathEdited=workspace.Read();
            BoardMotionFixture.Apply(journal,workspace,.08,-.04,.63).RequireAccepted();
            Check(Route(workspace.Current).ControlPoints.Count==3,"board transform retains earlier appended control inventory");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,pathEdited,"Undo board restores earlier exact authored route");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second mixed Undo restores original authored controls");
            Check(journal.RedoCount==2,"mixed route/board Undo exposes two distinct reversible operations");
        }
        private static void InstrumentThenPath()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            InstrumentMotionFixture.Apply(journal,workspace).RequireAccepted();
            var instrumentMoved=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y("$scope"),.4,"route append retains earlier scope exterior pose");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,instrumentMoved,"route Undo retains earlier moved scope pose");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second mixed Undo restores original instrument layout");
        }
        private static void PathThenInstrument()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace,WirePathEdit.Clear()).RequireAccepted();
            var cleared=workspace.Read();
            InstrumentMotionFixture.Apply(journal,workspace).RequireAccepted();
            Check(Route(workspace.Current).ControlPoints.Count==0,"instrument edit retains earlier explicit route clear");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,cleared,"instrument Undo retains earlier path edit");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo restores original path and layout");
        }
        private static void MetadataThenPath()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply("rename project",source,p=>
            {
                var next=ProjectPhysicalEdits.Copy(p);
                next.Title="authored bench";
                return next;
            },workspace.Read,workspace.Publish).RequireAccepted();
            Apply(journal,workspace).RequireAccepted();
            Check(workspace.Current.Title=="authored bench","path candidate retains accepted earlier project title");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.Title=="authored bench","path Undo retains earlier project title");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo restores title and original route");
        }
        private static void ConsecutivePathCommands()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var first=workspace.Read();
            Apply(journal,workspace,WirePathEdit.Replace(0,P(-.04))).RequireAccepted();
            var second=workspace.Read();
            Check(journal.UndoCount==2,"separate completed path commands create separate document operations");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,first,"Undo second path edit restores exact intermediate route");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo first path edit restores original");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,second,"two route Redo operations restore exact frozen endpoint chain");
        }
    }
}
