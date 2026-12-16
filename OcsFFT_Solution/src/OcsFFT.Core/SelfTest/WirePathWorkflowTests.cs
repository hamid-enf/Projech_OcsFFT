using System;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathWorkflowTests
    {
        public static void Run()
        {
            RepairAndPublish();
            RefusalThenExplicitReview();
            PrivateUndoDoesNotAlterDocumentHistory();
            CancelAfterDocumentUndo();
            NoOpAfterDocumentUndo();
            StaleFinalRelease();
        }
        private static void RepairAndPublish()
        {
            var source=Poly(P(-.1,0,0),P(0,.1,0),P(0,.1,0));
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var session=Session(source);
            Check(Inspect(Route(session.Preview())).Findings.Count>0,"repair workflow starts with explicit duplicate geometry evidence");
            Check(session.TryEdit(WirePathEdit.Remove(0)),"repair removes duplicate endpoint-like first control explicitly");
            Check(session.TryEdit(WirePathEdit.Remove(1)),"repair removes repeated interior control explicitly");
            Check(session.TryEdit(WirePathEdit.Insert(0,P(-.05,.05,0))),"repair inserts new authored midpoint explicitly");
            Check(session.TryEdit(WirePathEdit.Appearance(0xFF55AA33u,.0006)),"repair applies appearance without changing endpoints");
            Check(Inspect(Route(session.Preview())).Findings.Count==0,"repaired authored polygon no longer has duplicate/outside observations");
            Check(workspace.Publications==0,"multi-step repair remains private before explicit final release");
            var plan=session.Prepare(workspace.Read());
            journal.Apply(plan.Label,workspace.Read(),p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.UndoCount==1&&workspace.Publications==1,"multi-step repair publishes as one reviewed operation");
            Check(Route(workspace.Current).ColorArgb==0xFF55AA33u,"repair publication includes exact reviewed appearance");
            Identity(Route(source),Route(workspace.Current));
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"repair Undo restores even original duplicate evidence without silent cleanup");
        }
        private static void RefusalThenExplicitReview()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Clear());
            Check(!session.TryEdit(WirePathEdit.Replace(0,P())),"workflow refuses replacing endpoint-like index in empty control list");
            Check(!session.CanPrepare,"workflow invalid instruction blocks release");
            Check(!session.Redo(),"workflow absent redo cannot accidentally acknowledge refused instruction");
            session.ReviewCurrent();
            Check(session.CanPrepare,"workflow explicit current-state review restores permission");
            Check(Route(session.Prepare(source).After()).ControlPoints.Count==0,"workflow release freezes explicitly reviewed clear endpoint");
        }
        private static void PrivateUndoDoesNotAlterDocumentHistory()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            var session=Session(source);
            session.TryEdit(WirePathEdit.Clear());
            session.TryEdit(WirePathEdit.Append(P()));
            session.Undo();
            session.Redo();
            Check(journal.UndoCount==0&&journal.RedoCount==0&&journal.Revision==0,"private route Undo/Redo never advances document journal");
            Check(workspace.Publications==0,"private route Undo/Redo invokes no authoritative publication");
            Same(workspace.Current,source,"private route workflow leaves complete authoritative source unchanged");
        }
        private static void CancelAfterDocumentUndo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            long revision=journal.Revision;
            int count=workspace.Publications;
            var session=Session(workspace.Read());
            session.TryEdit(WirePathEdit.Clear());
            session.Cancel();
            Check(journal.RedoCount==1&&journal.Revision==revision,"cancelled path workflow after Undo preserves original redo branch");
            Check(workspace.Publications==count,"cancelled path workflow does not publish a restoration document unnecessarily");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(Route(workspace.Current).ControlPoints.Count==3,"cancelled workflow does not replace original appended redo target");
        }
        private static void NoOpAfterDocumentUndo()
        {
            var source=Source();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            var session=Session(workspace.Read());
            session.TryEdit(WirePathEdit.Append(P()));
            session.Undo();
            var plan=session.Prepare(workspace.Read());
            Check(!plan.ChangesDocument,"all private edits undone produce exact original endpoint");
            int count=workspace.Publications;
            journal.Apply(plan.Label,workspace.Read(),p=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.RedoCount==1,"no-op workflow after document Undo preserves old redo");
            Check(workspace.Publications==count,"no-op workflow after document Undo invokes no publisher");
        }
        private static void StaleFinalRelease()
        {
            var source=Source();
            var session=Session(source);
            session.TryEdit(WirePathEdit.Clear());
            source.Title="newer authoring state";
            Bad(()=>session.Prepare(source),"workflow final release rechecks whole document, not only selected route");
            Check(session.State==WirePathSessionState.Refused,"stale workflow ends in explicit terminal refusal");
            Check(source.Title=="newer authoring state","stale workflow never restores old metadata");
            Check(Route(source).ControlPoints.Count==2,"stale workflow never publishes older private clear");
            Closed(()=>session.TryEdit(WirePathEdit.Append(P())),"stale workflow cannot resume against new workspace");
        }
    }
}
