using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperOccupancyCallbackTests
    {
        public static void Run()
        {
            ApplyCannotOverwriteCallbackEdit();
            UndoCannotOverwriteCallbackEdit();
            ApplyCannotUseMovedBoard();
            UndoCannotUseMovedBoard();
            CallbackDeletionSurvives();
            CallbackParameterMutationSurvives();
            CallbackExceptionDoesNotAdoptCandidate();
            FailedCommitRetainsHistoryFuture();
            FailedUndoRetainsHistoryCursor();
            FailedRedoRetainsHistoryCursor();
            BatchCannotOverwriteCallbackEdit();
            BatchCannotUseMovedBoard();
            BatchUndoCannotOverwriteCallbackEdit();
            BatchDeletionDoesNotPartiallyReplay();
            ReadOnlyCallbackStillWorks();
        }
        private static JumperEditContext Context(JumperLifecycleFixture f,Action mutation)
        {
            bool called=false;
            return new JumperEditContext(f.Workspace,f.Seats,hole=> {
                if(!called)
                {
                    called=true;
                    mutation();
                }
                return false;
            });
        }
        private static void ApplyCannotOverwriteCallbackEdit()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            var newer=JumperBendOperations.SetHeight(f.Current(),.04);
            var context=Context(f,()=>f.Workspace.ReplaceJumper(newer));
            RejectState(()=>change.Apply(context,false),"apply refuses source changed by occupancy callback");
            Same(f.Current(),newer,"callback's independent source edit is not overwritten by stale candidate");
            Check(!change.Applied,"refused callback-conflicted apply remains unapplied");
            Check(change.After.Bends[0].Z!=newer.Bends[0].Z,"candidate and independent change remain distinguishable");
        }
        private static void UndoCannotOverwriteCallbackEdit()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            change.Apply(f.Context,false);
            var newer=JumperBendOperations.SetHeight(f.Current(),.04);
            RejectState(()=>change.Undo(Context(f,()=>f.Workspace.ReplaceJumper(newer)),false),"undo refuses source changed during occupancy callback");
            Same(f.Current(),newer,"undo cannot erase callback's independent latest geometry");
            Check(change.Applied,"failed undo retains applied-state receipt flag");
        }
        private static void ApplyCannotUseMovedBoard()
        {
            var f=new JumperLifecycleFixture();
            var before=f.Current().Clone();
            var change=f.Change();
            var moved=new Placement(.1,.02,.01,.4);
            RejectState(()=>change.Apply(Context(f,()=>f.Board.SetPlacement(moved)),false),"apply refuses board moved during occupancy query");
            Same(f.Current(),before,"board callback cannot permit stale local geometry replacement");
            Check(f.Board.Placement.Equals(moved),"external board movement is not silently rolled back");
            Check(!change.Applied,"board-conflicted candidate not adopted");
        }
        private static void UndoCannotUseMovedBoard()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            change.Apply(f.Context,false);
            var committed=f.Current().Clone();
            RejectState(()=>change.Undo(Context(f,()=>f.Board.SetPlacement(new Placement(.1,0,0,0))),false),"undo rechecks supporting frame after callback");
            Same(f.Current(),committed,"stale-frame undo cannot replace committed local path");
            Check(change.Applied,"frame-refused undo does not consume receipt state");
        }
        private static void CallbackDeletionSurvives()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            RejectState(()=>change.Apply(Context(f,()=>f.Workspace.RemoveJumper(Id)),false),"apply refuses wire deleted during occupancy callback");
            Check(f.Current()==null,"deleted source cannot be resurrected by stale apply");
            Check(f.Workspace.Jumpers.Count==0,"no hidden candidate appended after deletion");
            Check(!change.Applied,"deleted-source refusal leaves change pending");
        }
        private static void CallbackParameterMutationSurvives()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            RejectState(()=>change.Apply(Context(f,()=>f.Current().Resistance.ValidWithin(0,1)),false),"apply rechecks complete coefficient metadata after callback");
            Check(f.Current().Resistance.Validity.Max==1,"independent callback validity change is retained rather than overwritten");
            Check(f.Current().Bends[0].X==-.01,"stale candidate geometry is not partially adopted");
            Check(change.Before.Resistance.Validity==null,"private expected receipt remains isolated from callback mutation");
        }
        private static void CallbackExceptionDoesNotAdoptCandidate()
        {
            var f=new JumperLifecycleFixture();
            var before=f.Current().Clone();
            var change=f.Change();
            var context=new JumperEditContext(f.Workspace,f.Seats,hole=>throw new InvalidOperationException("authored occupancy refusal"));
            RejectState(()=>change.Apply(context,false),"provider exception propagates before replacement");
            Same(f.Current(),before,"provider exception leaves existing wire exact");
            Check(!change.Applied,"provider exception leaves change unapplied");
            change.Apply(f.Context,false);
            Check(change.Applied,"same candidate can be adopted after provider issue is resolved");
        }
        private static void FailedCommitRetainsHistoryFuture()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var first=f.Change();
            history.Commit(first,f.Context,false);
            history.Undo(f.Context,false);
            var alternative=f.Change("alternative");
            var newer=JumperBendOperations.SetHeight(f.Current(),.04);
            RejectState(()=>history.Commit(alternative,Context(f,()=>f.Workspace.ReplaceJumper(newer)),false),"callback conflict does not adopt alternative history branch");
            Check(history.UndoCount==0&&history.RedoCount==1,"failed branch commit retains old cursor and future");
            Check(ReferenceEquals(history.NextRedo,first),"failed branch cannot discard existing redo receipt");
            Same(f.Current(),newer,"failed history commit does not overwrite independent callback edit");
        }
        private static void FailedUndoRetainsHistoryCursor()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=f.Change();
            history.Commit(change,f.Context,false);
            var newer=JumperBendOperations.SetHeight(f.Current(),.04);
            RejectState(()=>history.Undo(Context(f,()=>f.Workspace.ReplaceJumper(newer)),false),"history undo refuses callback conflict");
            Check(history.UndoCount==1&&history.RedoCount==0,"failed undo does not move history cursor");
            Check(ReferenceEquals(history.NextUndo,change)&&change.Applied,"failed undo retains exact active receipt");
            Same(f.Current(),newer,"failed undo retains independent latest source");
        }
        private static void FailedRedoRetainsHistoryCursor()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=f.Change();
            history.Commit(change,f.Context,false);
            history.Undo(f.Context,false);
            var newer=JumperBendOperations.SetHeight(f.Current(),.04);
            RejectState(()=>history.Redo(Context(f,()=>f.Workspace.ReplaceJumper(newer)),false),"history redo refuses callback conflict");
            Check(history.UndoCount==0&&history.RedoCount==1,"failed redo does not move history cursor");
            Check(ReferenceEquals(history.NextRedo,change)&&!change.Applied,"failed redo retains pending receipt");
            Same(f.Current(),newer,"failed redo retains callback's latest path");
        }
        private static JumperBatchChange Batch(JumperLifecycleFixture f)
        {
            f.Peer();
            return new JumperBatchChange(f.Context,new[] {f.Moved(),f.Moved("fixture.peer")},"authored two-wire bend batch");
        }
        private static void BatchCannotOverwriteCallbackEdit()
        {
            var f=new JumperLifecycleFixture();
            var batch=Batch(f);
            var first=f.Current().Clone();
            var newer=JumperBendOperations.SetHeight(f.Current("fixture.peer"),.04);
            RejectState(()=>batch.Apply(Context(f,()=>f.Workspace.ReplaceJumper(newer)),false),"batch rechecks every expected source after callbacks");
            Same(f.Current(),first,"batch conflict does not partially replace earlier wire");
            Same(f.Current("fixture.peer"),newer,"batch conflict does not erase changed later wire");
            Check(!batch.Applied,"conflicted batch remains pending");
        }
        private static void BatchCannotUseMovedBoard()
        {
            var f=new JumperLifecycleFixture();
            var batch=Batch(f);
            var first=f.Current().Clone();
            var peer=f.Current("fixture.peer").Clone();
            RejectState(()=>batch.Apply(Context(f,()=>f.Board.SetPlacement(new Placement(.1,.1,0,0))),false),"batch rechecks frames after occupancy callbacks");
            Same(f.Current(),first,"frame-conflicted batch leaves first wire exact");
            Same(f.Current("fixture.peer"),peer,"frame-conflicted batch leaves second wire exact");
            Check(!batch.Applied,"frame-conflicted batch remains unapplied");
        }
        private static void BatchUndoCannotOverwriteCallbackEdit()
        {
            var f=new JumperLifecycleFixture();
            var batch=Batch(f);
            batch.Apply(f.Context,false);
            var first=f.Current().Clone();
            var newer=JumperBendOperations.SetHeight(f.Current("fixture.peer"),.04);
            RejectState(()=>batch.Undo(Context(f,()=>f.Workspace.ReplaceJumper(newer)),false),"batch undo rechecks expected after-state following callback");
            Same(f.Current(),first,"batch undo conflict does not partially rewind earlier wire");
            Same(f.Current("fixture.peer"),newer,"batch undo conflict preserves later independent path");
            Check(batch.Applied,"failed batch undo retains applied-state flag");
        }
        private static void BatchDeletionDoesNotPartiallyReplay()
        {
            var f=new JumperLifecycleFixture();
            var batch=Batch(f);
            var first=f.Current().Clone();
            RejectState(()=>batch.Apply(Context(f,()=>f.Workspace.RemoveJumper("fixture.peer")),false),"batch refuses source deleted during occupancy callback");
            Same(f.Current(),first,"batch deletion conflict preserves surviving earlier wire");
            Check(f.Current("fixture.peer")==null,"batch cannot resurrect callback-deleted source");
            Check(f.Workspace.Jumpers.Count==1&&!batch.Applied,"batch deletion conflict introduces no partial replacement");
        }
        private static void ReadOnlyCallbackStillWorks()
        {
            var f=new JumperLifecycleFixture();
            int calls=0;
            var context=new JumperEditContext(f.Workspace,f.Seats,hole=> {calls++;return false;});
            var change=f.Change();
            change.Apply(context,false);
            Check(calls==2,"pure occupancy provider queried once for each endpoint");
            Same(f.Current(),change.After,"read-only callback does not prevent valid edit");
            change.Undo(context,false);
            Check(calls==4,"undo also checks both endpoint occupancies");
            Same(f.Current(),change.Before,"pure callback allows exact rollback");
        }
    }
}
