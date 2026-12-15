using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperPreparationCallbackTests
    {
        public static void Run()
        {
            SingleSourceChangedDuringPreparation();
            SingleSourceDeletedDuringPreparation();
            SingleBoardMovedDuringPreparation();
            SingleCoefficientChangedDuringPreparation();
            SingleCandidateMutationCannotLeak();
            BatchSourceChangedDuringPreparation();
            BatchSourceDeletedDuringPreparation();
            BatchBoardMovedDuringPreparation();
            BatchCandidateMutationCannotLeak();
            EarlierSeatChangedByLaterQuery();
            EarlierPeerAddedByLaterQuery();
            BatchEarlierSeatChangedByLaterQuery();
            BatchEarlierPeerAddedByLaterQuery();
            HistorySeatConflictKeepsFuture();
            UndoSeatConflictKeepsCursor();
            BatchUndoSeatConflictKeepsCursor();
        }
        private static JumperEditContext Once(JumperLifecycleFixture f,Action mutation)
        {
            bool done=false;
            return new JumperEditContext(f.Workspace,f.Seats,hole=>
            {
                if(!done)
                {
                    done=true;
                    mutation();
                }
                return false;
            });
        }
        private static void SingleSourceChangedDuringPreparation()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var candidate=f.Moved();
            var independent=JumperBendOperations.SetHeight(source,.05);
            var context=Once(f,()=>f.Workspace.ReplaceJumper(independent));
            RejectState(()=>new JumperEditChange(context,source,candidate,"prepare conflict"),"preparation rechecks live source after provider callback");
            Same(f.Current(),independent,"preparation cannot erase independent callback geometry");
            Check(candidate.Bends[0].X==-.02,"refused preparation does not mutate caller candidate");
        }
        private static void SingleSourceDeletedDuringPreparation()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var candidate=f.Moved();
            var context=Once(f,()=>f.Workspace.RemoveJumper(Id));
            RejectState(()=>new JumperEditChange(context,source,candidate,"prepare deletion"),"preparation detects callback source deletion");
            Check(f.Workspace.Jumpers.Count==0,"preparation cannot resurrect callback-deleted source");
            Check(source.Id==Id,"deleted caller source remains a value, not a live inventory entry");
        }
        private static void SingleBoardMovedDuringPreparation()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var candidate=f.Moved();
            var pose=new Placement(.03,-.02,.01,.5);
            var context=Once(f,()=>f.Board.SetPlacement(pose));
            RejectState(()=>new JumperEditChange(context,source,candidate,"prepare frame"),"preparation captures frame before external query");
            Same(f.Current(),source,"frame-conflicted preparation cannot adopt local controls");
            Check(f.Board.Placement.Equals(pose),"provider frame edit not silently rolled back");
        }
        private static void SingleCoefficientChangedDuringPreparation()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var candidate=f.Moved();
            var context=Once(f,()=>source.Conductor.Length.ValidWithin(.01,1));
            RejectState(()=>new JumperEditChange(context,source,candidate,"prepare coefficient"),"preparation snapshots coefficient metadata before callback");
            Check(f.Current().Conductor.Length.Validity.Max==1,"independent source coefficient support retained");
            Check(candidate.Conductor.Length.Validity==null,"candidate source records isolated before preparation");
        }
        private static void SingleCandidateMutationCannotLeak()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var candidate=f.Moved();
            var context=Once(f,()=>candidate.Resistance.ValidWithin(0,1));
            var change=new JumperEditChange(context,source,candidate,"private candidate snapshot");
            Check(candidate.Resistance.Validity!=null,"callback actually changes caller candidate");
            Check(change.After.Resistance.Validity==null,"private candidate captured before callback mutation");
            Check(!change.ChangesElectricalModel,"caller mutation cannot change receipt acknowledgement flags");
            change.Apply(f.Context,false);
            Check(f.Current().Resistance.Validity==null,"adopted candidate is exactly the captured value");
        }
        private static void BatchSourceChangedDuringPreparation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var replacements=new[] {f.Moved(),f.Moved("fixture.peer")};
            var independent=JumperBendOperations.SetHeight(f.Current("fixture.peer"),.05);
            var original=f.Current().Clone();
            var context=Once(f,()=>f.Workspace.ReplaceJumper(independent));
            RejectState(()=>new JumperBatchChange(context,replacements,"prepare batch conflict"),"batch preparation captures all sources before callbacks");
            Same(f.Current(),original,"batch preparation conflict cannot partially replace first source");
            Same(f.Current("fixture.peer"),independent,"batch preparation retains callback's later source edit");
        }
        private static void BatchSourceDeletedDuringPreparation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var replacements=new[] {f.Moved(),f.Moved("fixture.peer")};
            var original=f.Current().Clone();
            var context=Once(f,()=>f.Workspace.RemoveJumper("fixture.peer"));
            RejectState(()=>new JumperBatchChange(context,replacements,"prepare batch deletion"),"batch preparation refuses source deleted by query");
            Same(f.Current(),original,"deletion during preparation leaves surviving first source exact");
            Check(f.Current("fixture.peer")==null,"deleted batch source cannot be recreated during preparation");
            Check(f.Workspace.Jumpers.Count==1,"preparation deletion creates no ghost entries");
        }
        private static void BatchBoardMovedDuringPreparation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var replacements=new[] {f.Moved(),f.Moved("fixture.peer")};
            var original=f.Current().Clone();
            var context=Once(f,()=>f.Board.SetPlacement(new Placement(0,.02,0,.3)));
            RejectState(()=>new JumperBatchChange(context,replacements,"prepare batch frame"),"batch frame guard predates provider invocation");
            Same(f.Current(),original,"batch frame conflict leaves controls unchanged");
            Check(f.Board.Placement.Y==.02,"batch frame conflict preserves provider movement");
        }
        private static void BatchCandidateMutationCannotLeak()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var replacements=new[] {f.Moved(),f.Moved("fixture.peer")};
            var context=Once(f,()=>
            {
                replacements[1].Conductor.Inductance.ValidWithin(0,1);
                replacements[0]=f.Wire(Id,4,5);
            });
            var change=new JumperBatchChange(context,replacements,"captured batch inputs");
            Check(!change.ChangesElectricalModel,"caller replacement array mutation cannot change prepared flags");
            Check(change.After[1].Conductor.Inductance.Validity==null,"later private candidate metadata captured before first callback");
            Check(change.After[0].Start.Equals(f.Hole(0)),"caller array replacement cannot retarget private first candidate");
            change.Apply(f.Context,false);
            Check(f.Current().Start.Equals(f.Hole(0)),"batch applies captured candidate not mutated caller array");
        }
        private static PinId Pin(string name) => PinId.Of(new ComponentInstanceId(name),"P");
        private static JumperEditContext OnEnd(JumperLifecycleFixture f,BreadboardContactLocation end,Action action)
        {
            bool done=false;
            return new JumperEditContext(f.Workspace,f.Seats,hole=>
            {
                if(!done&&hole.Equals(end))
                {
                    done=true;
                    action();
                }
                return false;
            });
        }
        private static void EarlierSeatChangedByLaterQuery()
        {
            var f=new JumperLifecycleFixture();
            var change=f.Change();
            var original=f.Current().Clone();
            var pin=Pin("inserted");
            var context=OnEnd(f,f.Hole(1),()=>f.Seats.Seat(pin,f.Hole(0)));
            RejectState(()=>change.Apply(context,false),"later endpoint provider cannot seat part into already-checked start");
            Same(f.Current(),original,"late seat conflict prevents candidate adoption");
            Check(f.Seats.IsOccupied(f.Hole(0)),"late inserted part is retained");
            Check(!change.Applied,"late seat conflict leaves receipt pending");
        }
        private static void EarlierPeerAddedByLaterQuery()
        {
            var f=new JumperLifecycleFixture();
            var target=JumperBendOperations.Retarget(f.Workspace,f.Current(),f.Hole(4),f.Hole(5),true);
            var change=new JumperEditChange(f.Context,f.Current(),target,"retarget final inventory");
            var original=f.Current().Clone();
            var peer=f.Wire("late.peer",4,6);
            var context=OnEnd(f,f.Hole(5),()=>f.Workspace.AddJumper(peer));
            RejectState(()=>change.Apply(context,true),"late peer added to earlier-checked target refused before replacement");
            Same(f.Current(),original,"late peer conflict cannot remove old source");
            Same(f.Current("late.peer"),peer,"late independently added peer retained");
            Check(!change.Applied,"late inventory conflict leaves change unapplied");
        }
        private static JumperBatchChange Batch(JumperLifecycleFixture f)
        {
            f.Peer();
            return new JumperBatchChange(f.Context,new[] {f.Moved(),f.Moved("fixture.peer")},"batch final occupancy");
        }
        private static void BatchEarlierSeatChangedByLaterQuery()
        {
            var f=new JumperLifecycleFixture();
            var change=Batch(f);
            var original=f.Current().Clone();
            var peer=f.Current("fixture.peer").Clone();
            var context=OnEnd(f,f.Hole(3),()=>f.Seats.Seat(Pin("inserted"),f.Hole(0)));
            RejectState(()=>change.Apply(context,false),"later batch member cannot seat part in earlier member target");
            Same(f.Current(),original,"late batch seat conflict leaves earlier wire exact");
            Same(f.Current("fixture.peer"),peer,"late batch seat conflict leaves later wire exact");
            Check(!change.Applied,"late seat conflict cannot partially apply batch");
        }
        private static void BatchEarlierPeerAddedByLaterQuery()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var change=new JumperBatchChange(f.Context,new[] {f.Wire(Id,4,5),f.Wire("fixture.peer",6,7)},"batch final peer occupancy");
            var original=f.Current().Clone();
            var context=OnEnd(f,f.Hole(7),()=>f.Workspace.AddJumper(f.Wire("late.peer",4,8)));
            RejectState(()=>change.Apply(context,true),"batch refreshes peer contact inventory after callbacks");
            Same(f.Current(),original,"late peer conflict cannot partially adopt first retarget");
            Check(f.Current("fixture.peer").Start.Equals(f.Hole(2)),"late peer conflict retains second source contacts");
            Check(f.Current("late.peer")!=null,"late peer creation preserved");
        }
        private static void HistorySeatConflictKeepsFuture()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var old=f.Change();
            history.Commit(old,f.Context,false);
            history.Undo(f.Context,false);
            var alternative=f.Change("alternative");
            var context=OnEnd(f,f.Hole(1),()=>f.Seats.Seat(Pin("late.part"),f.Hole(0)));
            RejectState(()=>history.Commit(alternative,context,false),"late seat conflict cannot consume prior redo future");
            Check(history.UndoCount==0&&history.RedoCount==1,"late seat commit refusal preserves both cursor counts");
            Check(ReferenceEquals(history.NextRedo,old),"late seat commit refusal preserves exact old future");
            Check(!alternative.Applied,"refused alternative remains unapplied");
        }
        private static void UndoSeatConflictKeepsCursor()
        {
            var f=new JumperLifecycleFixture();
            var history=new JumperEditHistory();
            var change=f.Change();
            history.Commit(change,f.Context,false);
            var context=OnEnd(f,f.Hole(1),()=>f.Seats.Seat(Pin("late.part"),f.Hole(0)));
            RejectState(()=>history.Undo(context,false),"late seat conflict detected on undo");
            Check(history.UndoCount==1&&history.RedoCount==0,"late seat undo refusal preserves stack cursor");
            Check(change.Applied,"late seat undo refusal preserves receipt applied flag");
            Same(f.Current(),change.After,"late seat undo refusal preserves complete committed wire");
        }
        private static void BatchUndoSeatConflictKeepsCursor()
        {
            var f=new JumperLifecycleFixture();
            var change=Batch(f);
            var history=new JumperBatchHistory();
            history.Commit(change,f.Context,false);
            var context=OnEnd(f,f.Hole(3),()=>f.Seats.Seat(Pin("late.part"),f.Hole(0)));
            RejectState(()=>history.Undo(context,false),"late seat conflict detected on batch undo");
            Check(history.UndoCount==1&&history.RedoCount==0,"late seat batch undo preserves cursor");
            Same(f.Current(),change.After[0],"late seat batch undo cannot partially rewind earlier member");
            Same(f.Current("fixture.peer"),change.After[1],"late seat batch undo retains later member");
            Check(change.Applied,"late seat batch undo preserves receipt flag");
        }
    }
}
