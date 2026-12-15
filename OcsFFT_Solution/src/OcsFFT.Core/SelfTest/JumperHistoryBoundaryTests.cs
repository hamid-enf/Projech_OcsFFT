using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperHistoryBoundaryTests
    {
        public static void Run()
        {
            InitialHistory();
            GeometryCommitUndoRedo();
            DuplicateApplyRefused();
            UndoBeforeApplyRefused();
            ElectricalAcknowledgement();
            FailedAcknowledgementRetainsFuture();
            BranchDropsFutureOnlyOnSuccess();
            CapacityEviction();
            ClearDoesNotUndo();
            StaleRouteRefusesReplay();
            WrongWorkspaceRefusesReplay();
            ChangedBoardRefusesReplay();
            OccupiedOldContactBlocksUndo();
            CapturedCopiesCannotChangeFlags();
            BatchRoundtrip();
            BatchElectricalAcknowledgement();
            BatchHistoryFailureRetainsCursor();
        }
        private static void InitialHistory()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            Check(history.UndoCount==0&&history.RedoCount==0,"initial jumper history empty");
            Check(history.NextUndo==null&&history.NextRedo==null,"empty history exposes no receipts");
            RejectState(()=>history.Undo(f.Context,false),"undo without receipt refused");
            RejectState(()=>history.Redo(f.Context,false),"redo without receipt refused");
            RejectArgument(()=>new JumperEditHistory(0),"zero history capacity refused");
            RejectArgument(()=>new JumperEditHistory(257),"excessive history capacity refused");
        }
        private static void GeometryCommitUndoRedo()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            var history=new JumperEditHistory();
            history.Commit(change,f.Context,false);
            Check(change.Applied,"geometry commit marks receipt applied");
            Check(history.UndoCount==1&&history.RedoCount==0,"geometry commit moves undo cursor once");
            Same(f.Current(),change.After,"geometry commit adopts complete expected after-state");
            Check(ReferenceEquals(history.Undo(f.Context,false),change),"undo returns original receipt");
            Check(!change.Applied,"undo clears applied flag");
            Same(f.Current(),change.Before,"undo restores complete before-state");
            Check(history.UndoCount==0&&history.RedoCount==1,"undo transfers receipt to redo");
            Check(ReferenceEquals(history.Redo(f.Context,false),change),"redo returns original receipt");
            Same(f.Current(),change.After,"redo restores complete after-state");
            Check(history.UndoCount==1&&history.RedoCount==0,"redo transfers receipt back");
        }
        private static void DuplicateApplyRefused()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            var history=new JumperEditHistory();
            history.Commit(change,f.Context,false);
            RejectState(()=>history.Commit(change,f.Context,false),"same applied receipt cannot be committed twice");
            Check(history.UndoCount==1,"duplicate commit cannot duplicate undo receipt");
            Same(f.Current(),change.After,"duplicate refusal does not change committed wire");
        }
        private static void UndoBeforeApplyRefused()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            RejectState(()=>change.Undo(f.Context,false),"unapplied change cannot undo live source");
            Check(!change.Applied,"unapplied undo refusal preserves receipt flag");
            Same(f.Current(),change.Before,"unapplied undo leaves source exact");
        }
        private static JumperEditChange Retarget(JumperLifecycleFixture f)
        {
            var source=f.Current();
            var after=JumperBendOperations.Retarget(f.Workspace,source,source.Start,f.Hole(4),true);
            return new JumperEditChange(f.Context,source,after,"explicit physical contact change");
        }
        private static void ElectricalAcknowledgement()
        {
            var f=new JumperLifecycleFixture();
            var change=Retarget(f);
            Check(change.ChangesElectricalModel&&change.ChangesEndpoints,"retarget is electrical change");
            RejectState(()=>change.Apply(f.Context,false),"retarget requires explicit acknowledgement");
            Same(f.Current(),change.Before,"unacknowledged retarget leaves source exact");
            change.Apply(f.Context,true);
            Check(change.Applied,"acknowledged retarget adopted");
            RejectState(()=>change.Undo(f.Context,false),"undo retarget also requires acknowledgement");
            Same(f.Current(),change.After,"unacknowledged undo leaves after-state exact");
            change.Undo(f.Context,true);
            Same(f.Current(),change.Before,"acknowledged undo restores contacts and model");
        }
        private static void FailedAcknowledgementRetainsFuture()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var original=f.Change();
            history.Commit(original,f.Context,false);
            history.Undo(f.Context,false);
            var contact=Retarget(f);
            RejectState(()=>history.Commit(contact,f.Context,false),"unacknowledged alternative commit refused");
            Check(history.UndoCount==0&&history.RedoCount==1,"refused alternative retains redo stack");
            Check(ReferenceEquals(history.NextRedo,original),"refused alternative retains exact future");
            history.Redo(f.Context,false);
            Same(f.Current(),original.After,"old future remains usable");
        }
        private static void BranchDropsFutureOnlyOnSuccess()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var original=f.Change();
            history.Commit(original,f.Context,false);
            history.Undo(f.Context,false);
            var candidate=JumperBendOperations.SetHeight(f.Current(),.04);
            var branch=new JumperEditChange(f.Context,f.Current(),candidate,"alternative geometry");
            history.Commit(branch,f.Context,false);
            Check(history.RedoCount==0&&history.UndoCount==1,"successful branch discards old future");
            Check(ReferenceEquals(history.NextUndo,branch),"branch receipt becomes authoritative");
            history.Undo(f.Context,false);
            Check(ReferenceEquals(history.NextRedo,branch),"redo targets replacement branch not abandoned candidate");
        }
        private static void CapacityEviction()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory(2);
            for(int i=1;i<=3;i++)
            {
                var candidate=JumperBendOperations.SetHeight(f.Current(),.01*i);
                var change=new JumperEditChange(f.Context,f.Current(),candidate,"height "+i);
                history.Commit(change,f.Context,false);
            }
            Check(history.UndoCount==2,"capacity retains two most recent receipts");
            history.Undo(f.Context,false);
            Near(f.Current().Bends[0].Z,.02,"first undo restores second height");
            history.Undo(f.Context,false);
            Near(f.Current().Bends[0].Z,.01,"oldest retained before-state remains reachable");
            RejectState(()=>history.Undo(f.Context,false),"evicted receipt unavailable");
            Check(history.RedoCount==2,"eviction preserves contiguous replay chain");
        }
        private static void ClearDoesNotUndo()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=f.Change();
            history.Commit(change,f.Context,false);
            history.Clear();
            Check(history.UndoCount==0&&history.RedoCount==0,"clear empties both history directions");
            Same(f.Current(),change.After,"clear does not undo live geometry");
            Check(change.Applied,"clear does not falsify receipt applied-state");
            RejectState(()=>history.Undo(f.Context,false),"cleared history cannot undo forgotten edit");
        }
        private static void StaleRouteRefusesReplay()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=f.Change();
            history.Commit(change,f.Context,false);
            var independent=JumperBendOperations.SetHeight(f.Current(),.04);
            f.Workspace.ReplaceJumper(independent);
            RejectState(()=>history.Undo(f.Context,false),"intervening geometry edit blocks stale undo");
            Check(history.UndoCount==1&&history.RedoCount==0,"stale refusal preserves cursor");
            Same(f.Current(),independent,"stale undo never overwrites intervening edit");
        }
        private static void WrongWorkspaceRefusesReplay()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=f.Change();
            history.Commit(change,f.Context,false);
            var context=new JumperEditContext(f.Workspace.Clone(),f.Seats.Clone());
            RejectState(()=>history.Undo(context,false),"equal clone cannot consume another workspace history");
            Check(history.UndoCount==1,"wrong workspace refusal preserves stack");
            Same(f.Current(),change.After,"live workspace unchanged by wrong-instance replay");
        }
        private static void ChangedBoardRefusesReplay()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=f.Change();
            history.Commit(change,f.Context,false);
            var pose=f.Board.Placement;
            f.Board.SetPlacement(new Placement(pose.X+.01,pose.Y,pose.Z,pose.RotationRadians));
            RejectState(()=>history.Undo(f.Context,false),"board translation invalidates local replay");
            Check(history.UndoCount==1,"frame refusal preserves undo receipt");
            f.Board.SetPlacement(pose);
            history.Undo(f.Context,false);
            Same(f.Current(),change.Before,"restored supporting frame permits exact replay");
        }
        private static void OccupiedOldContactBlocksUndo()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=Retarget(f);
            history.Commit(change,f.Context,true);
            var pin=PinId.Of(new ComponentInstanceId("occupied"),"P");
            f.Seats.Seat(pin,change.Before.End);
            RejectState(()=>history.Undo(f.Context,true),"part inserted into old aperture blocks undo");
            Check(history.UndoCount==1&&change.Applied,"occupancy refusal retains active receipt");
            f.Seats.Unseat(pin);
            history.Undo(f.Context,true);
            Same(f.Current(),change.Before,"explicitly freed contact allows rollback");
        }
        private static void CapturedCopiesCannotChangeFlags()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            var exposed=change.After;
            exposed.Resistance.ValidWithin(0,1);
            Check(!change.Applied,"exposing candidate does not adopt it");
            Check(change.After.Resistance.Validity==null,"exposed copy cannot alter private expected after-state");
            change.Apply(f.Context,false);
            Check(change.Applied,"private intact candidate remains applicable");
        }
        private static JumperBatchChange Batch(JumperLifecycleFixture f)
        {
            f.Peer();
            return new JumperBatchChange(f.Context,new[] {f.Moved(),f.Moved("fixture.peer")},"batch geometry");
        }
        private static void BatchRoundtrip()
        {
            var f=new JumperLifecycleFixture();
            var change=Batch(f);
            var history=new JumperBatchHistory(2);
            Check(change.Count==2&&!change.ChangesElectricalModel,"geometry batch preserves electrical model");
            history.Commit(change,f.Context,false);
            Same(f.Current(),change.After[0],"batch commit adopts first candidate");
            Same(f.Current("fixture.peer"),change.After[1],"batch commit adopts second candidate");
            history.Undo(f.Context,false);
            Same(f.Current(),change.Before[0],"batch undo restores first source");
            Same(f.Current("fixture.peer"),change.Before[1],"batch undo restores second source");
            history.Redo(f.Context,false);
            Check(change.Applied&&history.UndoCount==1,"batch redo adopts single atomic receipt");
        }
        private static void BatchElectricalAcknowledgement()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var a=JumperBendOperations.Retarget(f.Workspace,f.Current(),f.Hole(4),f.Hole(5),true);
            var change=new JumperBatchChange(f.Context,new[] {a,f.Moved("fixture.peer")},"mixed geometry and contacts");
            Check(change.ChangesElectricalModel&&change.ContactChanges==1,"mixed batch reports one contact-changing wire");
            var history=new JumperBatchHistory();
            RejectState(()=>history.Commit(change,f.Context,false),"mixed batch requires acknowledgement");
            Check(history.UndoCount==0&&!change.Applied,"unacknowledged batch not recorded");
            history.Commit(change,f.Context,true);
            RejectState(()=>history.Undo(f.Context,false),"mixed batch undo requires acknowledgement");
            Check(history.UndoCount==1,"unacknowledged batch undo keeps receipt");
            history.Undo(f.Context,true);
            Same(f.Current(),change.Before[0],"acknowledged batch rollback restores original source");
        }
        private static void BatchHistoryFailureRetainsCursor()
        {
            var f=new JumperLifecycleFixture();
            var change=Batch(f);
            var history=new JumperBatchHistory();
            history.Commit(change,f.Context,false);
            f.Workspace.RemoveJumper("fixture.peer");
            RejectState(()=>history.Undo(f.Context,false),"deleted batch peer blocks all replay");
            Check(history.UndoCount==1&&history.RedoCount==0,"deleted peer refusal keeps batch cursor");
            Same(f.Current(),change.After[0],"deleted peer cannot cause partial earlier rollback");
            Check(change.Applied,"failed batch replay retains receipt state");
        }
    }
}
