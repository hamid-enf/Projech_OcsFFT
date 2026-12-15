using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountUndoTransactionTests
    {
        public static void Run()
        {
            InitialSnapshot();
            StepReceipt();
            UndoStep();
            RedoStep();
            UndoRotation();
            RedoRotation();
            UndoDetach();
            FailedEditNoReceipt();
            FailedEditKeepsRedo();
            NewEditClearsRedo();
            NoOpNoReceipt();
            SnapshotIsolation();
            SourceIsolation();
            ReceiptLabels();
            MultiStepUndo();
            RevisionAdvance();
            FailedMutationIsolated();
            UndoEmpty();
            RedoEmpty();
        }
        private static void InitialSnapshot()
        {
            var source=SeatedPrimitive();
            var session=new ProjectPhysicalEditSession(source);
            Check(session.Snapshot().ToJson()==source.ToJson(),"motion undo starts with complete actual document");
            Check(!session.CanUndo&&!session.CanRedo,"new motion session has no fabricated history");
        }
        private static void StepReceipt()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            Check(session.Apply("Move one column",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0)),"successful exact motion produces one undoable receipt");
            Check(session.CanUndo&&!session.CanRedo,"motion receipt positioned at end of current history");
        }
        private static void UndoStep()
        {
            var source=SeatedPrimitive();
            var session=new ProjectPhysicalEditSession(source);
            session.Apply("Move",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            Check(session.Undo().ToJson()==source.ToJson(),"undo restores original contacts, carrier and pose together");
        }
        private static void RedoStep()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            session.Apply("Move",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            string moved=session.Snapshot().ToJson();
            session.Undo();
            Check(session.Redo().ToJson()==moved,"redo restores exact accepted moved snapshot");
        }
        private static void UndoRotation()
        {
            var source=SeatedIc();
            var session=new ProjectPhysicalEditSession(source);
            session.Apply("Half turn",p=>PhysicalRetainedMotion.Rotate(p,Owner,Math.PI));
            Check(session.Undo().ToJson()==source.ToJson(),"undo seated rotation restores exact named-hole assignment");
        }
        private static void RedoRotation()
        {
            var session=new ProjectPhysicalEditSession(SeatedIc());
            session.Apply("Half turn",p=>PhysicalRetainedMotion.Rotate(p,Owner,Math.PI));
            string rotated=session.Snapshot().ToJson();
            session.Undo();
            Check(session.Redo().ToJson()==rotated,"redo retains explicit half-turn pin mapping");
        }
        private static void UndoDetach()
        {
            var source=SeatedPrimitive();
            var session=new ProjectPhysicalEditSession(source);
            session.Apply("Detach to bench",p=>PhysicalRetainedMotion.DetachTo(p,Owner,new Placement(.3,.2,.04,0)));
            Check(!session.Snapshot().BreadboardSeats.ContainsOwner(Owner),"bench edit actually removes physical seats");
            Check(session.Undo().ToJson()==source.ToJson(),"undo bench detach restores complete original physical mount");
        }
        private static void FailedEditNoReceipt()
        {
            var source=SeatedPrimitive();
            var session=new ProjectPhysicalEditSession(source);
            Reject(()=>session.Apply("Bad angle",p=>PhysicalRetainedMotion.Rotate(p,Owner,.1)),"invalid seated angle cannot enter undo history");
            Check(!session.CanUndo&&session.Revision==0,"refusal does not advance motion history revision");
            Check(session.Snapshot().ToJson()==source.ToJson(),"failed edit retains current staged document");
        }
        private static void FailedEditKeepsRedo()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            session.Apply("Move",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            session.Undo();
            Reject(()=>session.Apply("Bad",p=>PhysicalRetainedMotion.Rotate(p,Owner,.1)),"failure after undo");
            Check(session.CanRedo,"failed attempted motion cannot erase redo branch");
        }
        private static void NewEditClearsRedo()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            session.Apply("Right",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            session.Undo();
            session.Apply("Left",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,-1,0));
            Check(!session.CanRedo,"successful alternative exact motion replaces stale redo branch");
        }
        private static void NoOpNoReceipt()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            Check(!session.Apply("Zero",p=>PhysicalRetainedMotion.Rotate(p,Owner,0)),"zero-angle motion not counted as a completed edit");
            Check(!session.CanUndo&&session.Revision==0,"no-op does not inflate undo history");
        }
        private static void SnapshotIsolation()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            var copy=session.Snapshot();
            string before=session.Snapshot().ToJson();
            copy.BreadboardSeats.RemoveComponent(Owner);
            Check(session.Snapshot().ToJson()==before,"editing retrieved snapshot cannot detach staged session contacts");
        }
        private static void SourceIsolation()
        {
            var source=SeatedPrimitive();
            string before=source.ToJson();
            var session=new ProjectPhysicalEditSession(source);
            session.Apply("Move",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            CheckNoSourceMutation(source,before,"motion edit session");
        }
        private static void ReceiptLabels()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            session.Apply("Exact one-column motion",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            Check(session.UndoLabel=="Exact one-column motion","motion receipt preserves explicit operation label");
            session.Undo();
            Check(session.RedoLabel=="Exact one-column motion","redo label identifies same complete transaction");
        }
        private static void MultiStepUndo()
        {
            var source=SeatedPrimitive();
            var session=new ProjectPhysicalEditSession(source);
            session.Apply("Move",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            session.Apply("Rotate",p=>PhysicalRetainedMotion.Rotate(p,Owner,Math.PI));
            session.Undo();
            Check(session.Undo().ToJson()==source.ToJson(),"multiple complete motion edits unwind in reverse transaction order");
        }
        private static void RevisionAdvance()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            session.Apply("Move",p=>PhysicalRetainedMotion.StepOnBoard(p,Owner,1,0));
            session.Undo();
            session.Redo();
            Check(session.Revision==3,"apply, undo and redo have distinct staged revisions");
        }
        private static void FailedMutationIsolated()
        {
            var session=new ProjectPhysicalEditSession(SeatedPrimitive());
            string before=session.Snapshot().ToJson();
            Reject(()=>session.Apply("Partial attempt",p=> {
                p.BreadboardSeats.RemoveComponent(Owner);
                throw new ArgumentException("Authored rejection after isolated transient edit");
            }),"callback failure after transient detachment");
            Check(session.Snapshot().ToJson()==before,"session never adopts half-detached callback state");
        }
        private static void UndoEmpty()
        {
            var session=new ProjectPhysicalEditSession(Free());
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Undo(),"motion undo refuses empty history");
        }
        private static void RedoEmpty()
        {
            var session=new ProjectPhysicalEditSession(Free());
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Redo(),"motion redo refuses absent redo receipt");
        }
    }
}
