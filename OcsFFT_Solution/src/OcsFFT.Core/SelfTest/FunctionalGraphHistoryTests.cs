using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.FunctionalEditFixture;

namespace Enf.OcsFFT.Core
{
    internal static class FunctionalGraphHistoryTests
    {
        public static void Run()
        {
            InitialHistory();
            PassiveRoundTrip();
            FailedEditKeepsRedo();
            BranchClearsRedo();
            HistoryBound();
            AdoptPreservesIdentity();
            IndependentSessions();
            MixedEdits();
            InitialConditionRoundTrip();
            InvalidInitialCondition();
        }
        private static void InitialHistory()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            Check(ReferenceEquals(session.Current,initial),"constructor retains exact initial graph");
            Check(session.Revision==0,"constructor starts revision zero");
            Check(!session.CanUndo,"new session has no accepted edit to undo");
            Check(!session.CanRedo,"new session has no abandoned edit to redo");
            Refuse(session,()=>session.Undo(),"undo on empty history");
            Refuse(session,()=>session.Redo(),"redo on empty history");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new FunctionalGraphSession(null),
                "functional session cannot start with absent graph");
        }
        private static void PassiveRoundTrip()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            string initialJson=Bytes(initial);
            session.Passive("resistor",1200,Attribution);
            var changed=session.Current;
            Check(!ReferenceEquals(initial,changed),"passive edit creates a distinct graph snapshot");
            Check(session.Revision==1,"accepted passive edit increments revision once");
            Check(session.CanUndo&&!session.CanRedo,"accepted edit enables only undo");
            Near(Part(changed,"resistor").Value.Typ,1200,0,"edited resistor stored in actual graph");
            Near(Part(initial,"resistor").Value.Typ,1000,0,"old resistor snapshot remains unchanged");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"undo restores exact original snapshot identity");
            Check(Bytes(session.Current)==initialJson,"undo restores all original serialized coefficients");
            Check(session.Revision==2,"undo records a revision without rewriting the restored model");
            Check(!session.CanUndo&&session.CanRedo,"single undo leaves one redo");
            session.Redo();
            Check(ReferenceEquals(session.Current,changed),"redo restores exact accepted edited snapshot");
            Check(session.Revision==3,"redo records one revision");
            Check(session.CanUndo&&!session.CanRedo,"single redo exhausts redo stack");
        }
        private static void FailedEditKeepsRedo()
        {
            var session=new FunctionalGraphSession(Passive());
            session.Passive("resistor",1400,Attribution);
            var accepted=session.Current;
            session.Undo();
            Refuse(session,()=>session.Passive("resistor",-1,Attribution),"negative resistance with pending redo");
            Refuse(session,()=>session.Passive("missing",1400,Attribution),"unknown component with pending redo");
            Refuse(session,()=>session.Adopt(null),"absent replacement with pending redo");
            Refuse(session,()=>session.TimeGrid(double.NaN,.001),"NaN time step with pending redo");
            Refuse(session,()=>session.Initial("missing",1),"unknown initial node with pending redo");
            session.Redo();
            Check(ReferenceEquals(session.Current,accepted),"refused edits never replace the pending redo graph");
            Near(Part(session.Current,"resistor").Value.Typ,1400,0,"redo coefficient survives rejected requests");
        }
        private static void BranchClearsRedo()
        {
            var session=new FunctionalGraphSession(Passive());
            session.Passive("resistor",1500,Attribution);
            var first=session.Current;
            session.Passive("load",2500,Attribution);
            var discarded=session.Current;
            session.Undo();
            Check(ReferenceEquals(session.Current,first),"undo selects branch point");
            session.Passive("capacitor",2e-6,Attribution);
            var branch=session.Current;
            Check(!session.CanRedo,"accepted branch edit clears abandoned redo");
            Check(!ReferenceEquals(branch,discarded),"branch cannot silently reuse abandoned graph");
            Near(Part(branch,"load").Value.Typ,2000,0,"abandoned load edit does not leak into branch");
            Near(Part(branch,"capacitor").Value.Typ,2e-6,0,"new branch contains its own capacitor edit");
            Refuse(session,()=>session.Redo(),"redo after accepted divergent edit");
            session.Undo();
            Check(ReferenceEquals(session.Current,first),"branch undo restores exact branch point");
            session.Redo();
            Check(ReferenceEquals(session.Current,branch),"branch redo restores branch rather than discarded history");
        }
        private static void HistoryBound()
        {
            var session=new FunctionalGraphSession(Passive());
            var snapshots=new System.Collections.Generic.List<PhysicalAssemblyDocument> {session.Current};
            for(int index=1;index<=40;index++)
            {
                session.Passive("resistor",1000+index,Attribution);
                snapshots.Add(session.Current);
            }
            Check(session.Revision==40,"forty accepted coefficient edits create forty revisions");
            for(int index=39;index>=8;index--)
            {
                session.Undo();
                Check(ReferenceEquals(session.Current,snapshots[index]),"bounded history preserves snapshot "+index);
            }
            Check(!session.CanUndo,"history retains exactly thirty-two undo states");
            Check(session.CanRedo,"bounded undo leaves the complete retained redo chain");
            Refuse(session,()=>session.Undo(),"undo beyond retained history bound");
            for(int index=9;index<=40;index++)
            {
                session.Redo();
                Check(ReferenceEquals(session.Current,snapshots[index]),"bounded redo preserves snapshot "+index);
            }
            Check(!session.CanRedo,"all thirty-two retained redo states can be exhausted");
            Check(session.Revision==104,"bounded history revision counts include accepted undo and redo only");
        }
        private static void AdoptPreservesIdentity()
        {
            var initial=Passive();
            var next=PhysicalAssemblyEdits.SetInitial(initial,"output",.5);
            var session=new FunctionalGraphSession(initial);
            session.Adopt(next);
            Check(ReferenceEquals(session.Current,next),"adoption retains caller's independently validated graph identity");
            Check(ReferenceEquals(Part(next,"source"),Part(initial,"source")),"initial-node adoption does not reconstruct source model");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"adopted graph is fully undoable");
            session.Redo();
            Check(ReferenceEquals(session.Current,next),"adopted graph is fully redoable");
            Refuse(session,()=>session.Adopt(null),"invalid adoption after successful redo");
        }
        private static void IndependentSessions()
        {
            var initial=Passive();
            var left=new FunctionalGraphSession(initial);
            var right=new FunctionalGraphSession(initial);
            left.Passive("resistor",1600,Attribution);
            Check(ReferenceEquals(right.Current,initial),"left edit cannot change right session's retained graph");
            Check(right.Revision==0&&!right.CanUndo&&!right.CanRedo,"left edit cannot change right history");
            right.Initial("output",.75);
            Near(left.Current.Nodes.Single(n=>n.Id=="output").InitialVolts,1,0,"right initial edit cannot change left graph");
            Near(Part(right.Current,"resistor").Value.Typ,1000,0,"right graph does not inherit left coefficient");
            left.Undo();
            Check(right.CanUndo&&!right.CanRedo,"left undo does not change right stacks");
            Check(right.Revision==1,"left undo does not increment right revision");
        }
        private static void MixedEdits()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            session.Move("resistor",-.05,.02,0,90);
            var moved=session.Current;
            session.Rewire("resistor","P","0");
            var wired=session.Current;
            session.Passive("resistor",1700,Attribution);
            var valued=session.Current;
            session.Undo();
            Check(ReferenceEquals(session.Current,wired),"value undo preserves preceding wiring snapshot");
            session.Undo();
            Check(ReferenceEquals(session.Current,moved),"wiring undo preserves preceding pose snapshot");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"pose undo restores original graph");
            session.Redo();
            session.Redo();
            session.Redo();
            Check(ReferenceEquals(session.Current,valued),"mixed edit redo restores exact accepted endpoint");
            Check(Part(valued,"resistor").Node("P")=="0","mixed history retains explicit rewiring");
            Near(Part(valued,"resistor").Pose.Degrees,90,0,"mixed history retains independent pose");
        }
        private static void InitialConditionRoundTrip()
        {
            var initial=Passive();
            var session=new FunctionalGraphSession(initial);
            session.Initial("output",-.5);
            var next=session.Current;
            Near(next.Nodes.Single(n=>n.Id=="output").InitialVolts,-.5,0,"explicit signed initial voltage stored");
            Check(initial.Components.SequenceEqual(next.Components),"initial edit never replaces installed components");
            Check(initial.Step==next.Step&&initial.Duration==next.Duration,"initial edit preserves time grid");
            string json=Bytes(next);
            Check(Bytes(PhysicalAssemblyJson.Read(json))==json,"initial voltage survives deterministic graph persistence");
            session.Undo();
            Near(session.Current.Nodes.Single(n=>n.Id=="output").InitialVolts,1,0,"undo restores original assumed initial voltage");
        }
        private static void InvalidInitialCondition()
        {
            var session=new FunctionalGraphSession(Passive());
            Refuse(session,()=>session.Initial("0",1),"nonzero explicit reference potential");
            Refuse(session,()=>session.Initial("output",double.NaN),"NaN initial potential");
            Refuse(session,()=>session.Initial("output",double.PositiveInfinity),"infinite initial potential");
            Refuse(session,()=>session.Initial("output",1000.01),"initial potential outside retained nodal support");
            Refuse(session,()=>session.Initial("output",-1000.01),"negative initial potential outside retained support");
            Refuse(session,()=>session.Initial("OUTPUT",0),"case-sensitive node identity");
        }
    }
}
