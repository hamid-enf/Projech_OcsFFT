using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentPublicationTests
    {
        public static void Run()
        {
            PublishOnce();
            UndoAndRedo();
            DraftIsNotPublication();
            NoOpKeepsRedo();
            NewMoveBranchesHistory();
            RotationSharesHistory();
            CancelAddsNoHistory();
            ChainedBodyMoves();
            StaleAuthoritativeSource();
        }
        private static void PublishOnce()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            var receipt=Apply(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.Applied,"instrument move published through verified readback");
            Check(receipt.Accepted&&receipt.PublicationAttempted,"instrument move receipt records publication");
            Check(!receipt.RecoveryAttempted,"successful instrument move needs no recovery");
            Check(workspace.Publications==1,"one whole layout publication, not a separate command per coordinate");
            Check(journal.UndoCount==1&&journal.RedoCount==0,"one instrument drag adds one Undo entry");
            Check(journal.Revision==1,"one publication advances revision once");
            Check(journal.UndoLabel=="Move instrument body","instrument history keeps meaningful action label");
            Check(journal.Matches(workspace.Read()),"journal agrees with adopted instrument document");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"authoritative readback has requested body destination");
            Near(source.InstrumentLayout.Y(Scope),.132,"external original copy remains unchanged");
        }
        private static void UndoAndRedo()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(original);
            Apply(journal,workspace).RequireAccepted();
            var moved=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,original,"Undo restores exact original body layout and unrelated saved document");
            Check(journal.UndoCount==0&&journal.RedoCount==1,"Undo exposes exactly one redo body move");
            Check(journal.RedoLabel=="Move instrument body","Redo retains instrument move label");
            Check(journal.Revision==2,"Undo advances authoritative history revision");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,moved,"Redo restores exact accepted instrument destination");
            Check(journal.UndoCount==1&&journal.RedoCount==0,"Redo consumes single instrument redo");
            Check(journal.Revision==3,"Redo advances authoritative history revision");
            Check(journal.Matches(workspace.Read()),"instrument replay leaves journal aligned");
        }
        private static void DraftIsNotPublication()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            var drag=Drag(source);
            MoveClear(drag,source);
            var plan=drag.Prepare(source);
            Check(plan.ChangesDocument,"instrument preparation contains real layout change");
            Check(workspace.Publications==0,"instrument drag preparation invokes no external publisher");
            Check(journal.UndoCount==0&&journal.Revision==0,"preview and preparation create no history");
            Same(workspace.Current,source,"unpublished prepared instrument candidate is not live");
            Check(!plan.MatchesAfter(workspace.Read()),"prepared after fingerprint differs from live before fingerprint");
        }
        private static void NoOpKeepsRedo()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            long revision=journal.Revision;
            int publications=workspace.Publications;
            var receipt=journal.Apply("No-op instrument turn",workspace.Read(),
                p=>BenchInstrumentMotion.Rotate(p,Scope,360).After(),workspace.Read,workspace.Publish);
            Check(receipt.Outcome==ProjectPublicationOutcome.NoChange,"whole turn is a journal no-op");
            Check(journal.Revision==revision,"no-op instrument turn does not advance history revision");
            Check(workspace.Publications==publications,"no-op instrument turn does not adopt a new scene");
            Check(journal.CanRedo&&journal.RedoCount==1,"no-op turn does not discard undone body move");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"original redo remains executable after no-op turn");
        }
        private static void NewMoveBranchesHistory()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            Apply(journal,workspace).RequireAccepted();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Apply(journal,workspace,Scope,.45).RequireAccepted();
            Check(journal.UndoCount==1&&!journal.CanRedo,"new accepted body destination replaces redo branch");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.45,"new branch adopts new destination");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.132,"Undo new branch restores original body position");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.45,"Redo uses new branch, not discarded old destination");
        }
        private static void RotationSharesHistory()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            journal.Apply("Rotate instrument body",workspace.Read(),
                p=>BenchInstrumentMotion.Rotate(p,Scope,90).After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(journal.UndoCount==2,"body movement and rotation are separate reversible commands");
            Near(workspace.Current.InstrumentLayout.Angle(Scope),90,"rotation published after body move");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Angle(Scope),0,"first Undo reverses rotation only");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"first Undo retains previous body move");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"second Undo restores pre-movement complete source");
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Angle(Scope),90,"sequential Redo restores body rotation");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"sequential Redo restores body movement");
        }
        private static void CancelAddsNoHistory()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var source=workspace.Read();
            var journal=new ProjectPublicationJournal(source);
            var drag=Drag(source);
            MoveClear(drag,source);
            drag.Cancel();
            Check(workspace.Publications==0,"cancelled instrument preview never publishes");
            Check(journal.UndoCount==0&&journal.Revision==0,"cancelled instrument preview adds no Undo step");
            Same(workspace.Current,source,"cancelled preview preserves exact authoritative source");
        }
        private static void ChainedBodyMoves()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(original);
            Apply(journal,workspace,Scope,.4).RequireAccepted();
            var first=workspace.Read();
            Apply(journal,workspace,Supply,.4).RequireAccepted();
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"moving supply retains earlier scope move");
            Near(workspace.Current.InstrumentLayout.Y(Supply),.4,"supply move reaches its own destination");
            Check(journal.UndoCount==2,"different instrument moves share one document history");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,first,"Undo supply restores exact intermediate scope-only layout");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,original,"Undo scope restores original three-body layout");
        }
        private static void StaleAuthoritativeSource()
        {
            var workspace=new PublicationFixture.Workspace(Source());
            var journal=new ProjectPublicationJournal(workspace.Read());
            var stale=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Bad(()=>journal.Apply("Stale body move",stale,
                p=>BenchInstrumentMotion.MoveTo(p,Scope,-.145,.45).After(),workspace.Read,workspace.Publish),"stale document cannot create instrument history entry");
            Check(journal.UndoCount==1,"stale edit leaves existing instrument Undo intact");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"stale body move cannot overwrite accepted destination");
        }
    }
}
