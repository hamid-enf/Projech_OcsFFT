using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDocumentHistoryTests
    {
        public static void Run()
        {
            SeatEntersHistory();
            UndoRemovesAllNewContacts();
            UndoRemovesOnlyCreatedNets();
            RedoRestoresAllContacts();
            FailedSceneLeavesNoEntry();
            FailedUndoKeepsSeats();
            FailedRedoKeepsUnseatedDocument();
            ExplicitShortRefusal();
            ExplicitShortHistory();
            StrictInsertionContract();
            CrossBoardUndo();
            CurrentDocumentReset();
            UnknownObstacleRemainsVisible();
            NoAliasBetweenHistoryAndSource();
        }
        private static void SeatEntersHistory()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Is(Seat(journal,workspace),ProjectPublicationOutcome.Applied,"native seat history commit");
            Check(journal.UndoCount==1&&journal.UndoLabel=="Seat native package","native insertion named history entry");
            Check(workspace.Current.BreadboardSeats.Count==2,"accepted native insertion seats full terminal inventory");
            Check(journal.Matches(workspace.Current),"accepted native document matches history");
        }
        private static void UndoRemovesAllNewContacts()
        {
            var workspace=new Workspace(NativeSource());
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(original);
            Seat(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,original,"native undo restores complete original document");
            Check(workspace.Current.BreadboardSeats.Count==0,"native undo removes both actual new contacts");
            Check(!workspace.Current.Breadboards.TryGetMount(Owner,out _),"native undo removes insertion-created mechanical parent");
        }
        private static void UndoRemovesOnlyCreatedNets()
        {
            var source=NativeSource();
            var net=new NetId("existing.terminal");
            source.Graph.AddNet(net,false);
            source.Graph.Connect(PinId.Of(Owner,"1"),net);
            var workspace=new Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Seat(journal,workspace);
            Check(workspace.Current.Graph.Nets.Count==2,"insertion adds only missing terminal net");
            journal.Undo(workspace.Read,workspace.Publish);
            Check(workspace.Current.Graph.Nets.Count==1,"undo removes only insertion-created terminal net");
            Check(workspace.Current.Graph.NetOf(PinId.Of(Owner,"1"))==net,"pre-existing named logical connection survives undo");
            Check(workspace.Current.Graph.NetOf(PinId.Of(Owner,"2")).IsEmpty,"originally unconnected second terminal restored");
        }
        private static void RedoRestoresAllContacts()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Seat(journal,workspace);
            var seated=workspace.Read();
            journal.Undo(workspace.Read,workspace.Publish);
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Equal(workspace.Current,seated,"native redo exact complete accepted document, not re-snapped approximation");
            Check(workspace.Current.BreadboardSeats.Count==2&&journal.Revision==3,"native redo full seats and single acknowledged revision");
        }
        private static void FailedSceneLeavesNoEntry()
        {
            var workspace=new Workspace(NativeSource());
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(original);
            workspace.OnPublish=(p,n)=>
            {
                workspace.Current=ProjectPhysicalEdits.Copy(p);
                if(n==1) throw new InvalidOperationException("native scene failure");
            };
            Is(Seat(journal,workspace),ProjectPublicationOutcome.FailedAndRecovered,"native scene recovery");
            Equal(workspace.Current,original,"failed native publication restores nets, seats, instrument state and placements");
            Check(journal.UndoCount==0&&journal.Revision==0,"failed native publication cannot become undoable accepted edit");
        }
        private static void FailedUndoKeepsSeats()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Seat(journal,workspace);
            var receipt=journal.Undo(workspace.Read,workspace.Publish,p=>throw new ArgumentException("undo mesh refusal"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"native undo preflight failure");
            Check(workspace.Current.BreadboardSeats.Count==2&&journal.UndoCount==1,"failed native undo keeps complete accepted contacts and history cursor");
        }
        private static void FailedRedoKeepsUnseatedDocument()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Seat(journal,workspace);
            journal.Undo(workspace.Read,workspace.Publish);
            var receipt=journal.Redo(workspace.Read,workspace.Publish,p=>throw new ArgumentException("redo mesh refusal"));
            Is(receipt,ProjectPublicationOutcome.RefusedBeforePublication,"native redo preflight failure");
            Check(workspace.Current.BreadboardSeats.Count==0&&journal.RedoCount==1,"failed native redo does not partially seat one terminal");
        }
        private static void ExplicitShortRefusal()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Invalid(()=>journal.Apply("unconfirmed short",workspace.Read(),p=>
                NativeProjectInsertion.Prepare(p,Owner,new Placement(0,.00889,.003,Math.PI*.5)).Candidate(),
                workspace.Read,workspace.Publish),"unconfirmed shunt cannot create accepted history entry");
            Check(journal.UndoCount==0&&workspace.Publications==0,"short refusal does not reach live publisher");
        }
        private static void ExplicitShortHistory()
        {
            var workspace=new Workspace(NativeSource());
            var original=workspace.Read();
            var journal=new ProjectPublicationJournal(original);
            var receipt=journal.Apply("confirmed short",original,p=>
                NativeProjectInsertion.Prepare(p,Owner,new Placement(0,.00889,.003,Math.PI*.5),true).Candidate(),
                workspace.Read,workspace.Publish);
            Is(receipt,ProjectPublicationOutcome.Applied,"confirmed short publication");
            journal.Undo(workspace.Read,workspace.Publish);
            Equal(workspace.Current,original,"undo deliberate short restores original contact inventory exactly");
        }
        private static void StrictInsertionContract()
        {
            var prepared=NativePrepared(NativeSource());
            Check(prepared.Changes!=null&&prepared.Changes.HasChanges,"native preparation owns section-change evidence");
            prepared.Changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats"});
            Check(!prepared.Changes.ChangedOwnerRecords.Any(),"native insertion does not change owner definition or named pin inventory");
        }
        private static void CrossBoardUndo()
        {
            var source=NativeSource();
            var board=MountMotionFixture.AddBoard(source,"second.board",new Placement(.3,-.12,0,.7));
            var workspace=new Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Seat(journal,workspace);
            var onMain=workspace.Read();
            board.LocalToWorld(.00127,.00508,.003,out double x,out double y,out double z);
            var moved=journal.Apply("other board",workspace.Read(),p=>NativeProjectInsertion.Prepare(p,Owner,
                new Placement(x,y,z,.7)).Candidate(),workspace.Read,workspace.Publish);
            Is(moved,ProjectPublicationOutcome.Applied,"native insertion on independently rotated destination");
            Check(workspace.Current.Breadboards.TryGetMount(Owner,out var parent)&&parent==board.Id,"new destination becomes actual mechanical parent");
            journal.Undo(workspace.Read,workspace.Publish);
            Equal(workspace.Current,onMain,"cross-board undo restores original board contacts, exact pose and parent together");
        }
        private static void CurrentDocumentReset()
        {
            var workspace=new Workspace(NativeSource());
            var journal=new ProjectPublicationJournal(workspace.Current);
            Seat(journal,workspace);
            var seated=workspace.Read();
            journal.Reset(seated);
            Check(!journal.CanUndo&&workspace.Current.BreadboardSeats.Count==2,"starting a new history never undoes current actual seating");
            Equal(journal.Snapshot(),seated,"new baseline is complete seated document");
        }
        private static void UnknownObstacleRemainsVisible()
        {
            var source=MixedBodyFixture.Unknown(NativeSource());
            source=MixedBodyFixture.AddRetained(source,"retained.far",new Placement(-.2,-.2,.03,0));
            var prepared=NativePrepared(source);
            Check(prepared.Ready&&prepared.BodyReview!=null&&!prepared.BodyReview.Complete,"known-clear native insertion does not hide unsupported obstacle coverage");
            Check(prepared.Candidate().Graph.Component(new ComponentInstanceId("native.unknown"))!=null,"candidate retains unresolved owner rather than deleting it to pass review");
        }
        private static void NoAliasBetweenHistoryAndSource()
        {
            var source=NativeSource();
            var workspace=new Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            Seat(journal,workspace);
            source.Graph.Component(Owner).Reference="external input mutation";
            Check(journal.Matches(workspace.Current),"old caller-owned document cannot mutate accepted native publication timeline");
        }
    }
}
