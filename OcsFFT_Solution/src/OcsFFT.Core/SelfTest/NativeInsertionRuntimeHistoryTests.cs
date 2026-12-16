using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeInsertionRuntimeHistoryTests
    {
        private static readonly StateVariableId Saved=new StateVariableId("c1.v");
        private static LabProject SourceWithState()
        {
            var source=PublicationFixture.NativeSource();
            source.State=new StateSnapshot();
            source.State.Set(Saved,.75);
            source.State.ModelVersions["resistor.metal-film"]=1;
            return ProjectPhysicalEdits.Copy(source);
        }
        public static void Run()
        {
            InsertionInvalidatesPrivateCandidate();
            StateIsInChangeInventory();
            UndoRestoresOriginalSnapshot();
            RedoDropsObsoleteSnapshot();
            RendererFailureRestoresSnapshot();
            InstrumentMoveThenInsertion();
            InsertionThenInstrumentMove();
            FrozenInsertionDoesNotAdoptNewerState();
        }
        private static void InsertionInvalidatesPrivateCandidate()
        {
            var source=SourceWithState();
            var saved=ProjectPhysicalEdits.Copy(source);
            var prepared=PublicationFixture.NativePrepared(source);
            Check(prepared.Ready,"saved-state native insertion is geometrically prepared");
            Check(prepared.Candidate().State==null,"insertion candidate has no stale topology snapshot");
            Check(source.State.TryGet(Saved,out var value)&&value==.75,"source snapshot remains intact while preparing insertion");
            Check(source.State.ModelVersions["resistor.metal-film"]==1,"source saved model compatibility remains intact");
            Same(source,saved,"insertion preparation never clears authoritative saved state");
            Check(prepared.Publication().MatchesBefore(source),"invalidation publication freezes complete original saved state");
            Check(prepared.Publication().MatchesAfter(prepared.Candidate()),"invalidation publication freezes cleared candidate");
        }
        private static void StateIsInChangeInventory()
        {
            var source=SourceWithState();
            var prepared=PublicationFixture.NativePrepared(source);
            bool found=false;
            foreach(var section in prepared.Changes.Sections)
                if(section.Name=="state")
                {
                    found=true;
                    Check(section.Kind==ProjectDocumentSectionKind.SavedRuntimeState,"insertion state invalidation has explicit runtime-state classification");
                    Check(section.BeforeDigest!=section.AfterDigest,"state invalidation evidence records changed canonical digest");
                }
            Check(found,"state invalidation appears in accepted insertion inventory");
            prepared.Changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats","state","modelVersions","scope","dcSupply"});
            Check(!prepared.Changes.HasUnknownSectionChange,"saved-state invalidation needs no unknown-section escape hatch");
        }
        private static void UndoRestoresOriginalSnapshot()
        {
            var source=SourceWithState();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            PublicationFixture.Seat(journal,workspace).RequireAccepted();
            Check(workspace.Current.State==null,"published insertion has no obsolete snapshot");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo insertion restores exact source snapshot with original contacts and placement");
            Check(workspace.Current.State.TryGet(Saved,out var value)&&value==.75,"Undo restores exact saved state value");
            Check(workspace.Current.State.ModelVersions["resistor.metal-film"]==1,"Undo restores snapshot model versions");
            Check(!workspace.Current.BreadboardSeats.ContainsOwner(CarrierBoundaryFixture.Owner),"Undo insertion restores original unseated contacts");
        }
        private static void RedoDropsObsoleteSnapshot()
        {
            var source=SourceWithState();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            PublicationFixture.Seat(journal,workspace).RequireAccepted();
            var seated=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(workspace.Current.State==null,"Redo insertion invalidates restored old snapshot again");
            Same(workspace.Current,seated,"Redo restores exact accepted topology and invalidated-state document");
            Check(workspace.Current.BreadboardSeats.ContainsOwner(CarrierBoundaryFixture.Owner),"Redo restores actual insertion contacts");
            Check(journal.UndoCount==1&&journal.RedoCount==0,"Redo snapshot invalidation belongs to same single insertion command");
        }
        private static void RendererFailureRestoresSnapshot()
        {
            var source=SourceWithState();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            workspace.OnPublish=(p,call)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(call==1) throw new InvalidOperationException("synthetic native insertion renderer failure");
            };
            var receipt=PublicationFixture.Seat(journal,workspace);
            Check(receipt.Outcome==ProjectPublicationOutcome.FailedAndRecovered,"failed insertion rendering recovers whole saved-state document");
            Same(workspace.Current,source,"failed insertion restores original snapshot, original seats and original placement");
            Check(workspace.Current.State.TryGet(Saved,out var value)&&value==.75,"failed rendering never leaves authoritative saved state cleared");
            Check(journal.UndoCount==0&&!journal.RequiresReset,"verified rendering rollback adds no insertion history");
        }
        private static void InstrumentMoveThenInsertion()
        {
            var source=SourceWithState();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Apply(journal,workspace).RequireAccepted();
            var layoutMoved=workspace.Read();
            Check(layoutMoved.State!=null,"instrument movement retains snapshot before topology edit");
            PublicationFixture.Seat(journal,workspace).RequireAccepted();
            Check(workspace.Current.State==null,"later native insertion invalidates old snapshot");
            Near(workspace.Current.InstrumentLayout.Y(Scope),.4,"native insertion preserves earlier instrument layout");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,layoutMoved,"Undo insertion restores earlier layout and saved state together");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo instrument movement restores original full source");
        }
        private static void InsertionThenInstrumentMove()
        {
            var source=SourceWithState();
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            PublicationFixture.Seat(journal,workspace).RequireAccepted();
            var seated=workspace.Read();
            Apply(journal,workspace).RequireAccepted();
            Check(workspace.Current.State==null,"instrument layout move cannot resurrect pre-insertion snapshot");
            Check(workspace.Current.BreadboardSeats.ContainsOwner(CarrierBoundaryFixture.Owner),"instrument movement leaves newly seated native contacts intact");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,seated,"Undo instrument layout retains inserted topology without stale snapshot");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Same(workspace.Current,source,"Undo insertion after layout Undo restores original saved snapshot");
        }
        private static void FrozenInsertionDoesNotAdoptNewerState()
        {
            var source=SourceWithState();
            var prepared=PublicationFixture.NativePrepared(source);
            var plan=prepared.Publication();
            source.State.Set(Saved,1.5);
            Check(!plan.MatchesBefore(source),"new saved state invalidates frozen insertion publication precondition");
            Check(prepared.Candidate().State==null,"new source state cannot rewrite private invalidated insertion candidate");
            Check(source.State.TryGet(Saved,out var value)&&value==1.5,"precondition mismatch leaves newer saved state intact");
            Check(plan.Before().State.TryGet(Saved,out var old)&&old==.75,"frozen Undo endpoint retains exact original snapshot rather than newer alias");
        }
    }
}
