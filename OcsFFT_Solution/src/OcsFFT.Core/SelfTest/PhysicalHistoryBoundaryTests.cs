using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalHistoryBoundaryTests
    {
        public static void Run()
        {
            InitialHistory();
            SnapshotIsolation();
            SuccessfulReceipt();
            UndoRedoReceipts();
            BranchAfterUndo();
            NoOpPreservesRedo();
            RefusalPreservesRedo();
            NullResultPreservesHistory();
            InvalidDocumentPreservesHistory();
            RetainedDelegateResultIsIsolated();
            LabelBoundaries();
            ReceiptCountEviction();
            RecursiveApplyRefused();
            RecursiveUndoRefused();
            RecursiveRedoRefused();
            CaughtReentrancyCanCompleteOuterEdit();
            ReentrancyGuardResetsAfterFailure();
            SnapshotDuringEditShowsCommittedState();
            DelegateInvokedOnce();
            ReplacementDocumentIsIsolated();
            DiscardedWorkingCopyIsNotAdopted();
            UndoResultIsIsolated();
            RedoResultIsIsolated();
            InvalidResultPreservesRedo();
            NoOpReleasesGuard();
            NestedFailurePreservesExistingFuture();
        }
        private static ProjectPhysicalEditSession Session()
        {
            return new ProjectPhysicalEditSession(PhysicalPersistenceFixture.Project());
        }
        private static bool Title(ProjectPhysicalEditSession session,string label,string title)
        {
            return session.Apply(label,p=> { p.Title=title; return p; });
        }
        private static void DelegateInvokedOnce()
        {
            var session=Session();
            int calls=0;
            session.Apply("counted",p=> {calls++;p.Title="changed";return p;});
            SelfTestHost.Check(calls==1,"history callback: validation does not re-invoke caller edit");
            session.Undo();
            session.Redo();
            SelfTestHost.Check(calls==1,"history callback: undo/redo restore receipts without replaying side-effecting delegate");
            SelfTestHost.Check(session.Snapshot().Title=="changed","history callback: navigation restores persisted after-state");
        }
        private static void ReplacementDocumentIsIsolated()
        {
            var session=Session();
            string original=session.Snapshot().ToJson();
            var replacement=new LabProject {Title="replacement document"};
            SelfTestHost.Check(session.Apply("replace document",p=>replacement),"history replacement: complete alternative document can be explicitly adopted");
            string adopted=session.Snapshot().ToJson();
            replacement.Title="later caller mutation";
            SelfTestHost.Check(session.Snapshot().ToJson()==adopted,"history replacement: caller retains no mutable alias to adopted document");
            SelfTestHost.Check(session.Undo().ToJson()==original,"history replacement: full prior document remains in receipt");
            SelfTestHost.Check(session.Redo().ToJson()==adopted,"history replacement: redo uses isolated replacement bytes");
        }
        private static void DiscardedWorkingCopyIsNotAdopted()
        {
            var session=Session();
            string saved=session.Snapshot().ToJson();
            bool adopted=session.Apply("discard pending mutations",p=> {
                p.Title="discarded";
                p.Graph.AddNet(new NetId("discarded.net"),false);
                return session.Snapshot();
            });
            SelfTestHost.Check(!adopted,"history callback authority: returned complete document is authoritative, not mutated argument");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history callback authority: discarded working-copy mutations cannot leak");
            SelfTestHost.Check(session.Revision==0&&!session.CanUndo,"history callback authority: discarded changes produce no receipt");
        }
        private static void UndoResultIsIsolated()
        {
            var session=Session();
            string original=session.Snapshot().ToJson();
            Title(session,"future","future");
            var result=session.Undo();
            result.Title="mutated undo result";
            result.Graph.AddNet(new NetId("undo.result.only"),false);
            SelfTestHost.Check(session.Snapshot().ToJson()==original,"history undo result: caller cannot mutate current state through navigation return value");
            SelfTestHost.Check(session.Redo().Title=="future","history undo result: pending future remains independent of mutated return value");
            SelfTestHost.Check(session.Undo().ToJson()==original,"history undo result: repeated navigation still restores original receipt bytes");
        }
        private static void RedoResultIsIsolated()
        {
            var session=Session();
            Title(session,"future","future");
            string adopted=session.Snapshot().ToJson();
            session.Undo();
            var result=session.Redo();
            result.Title="mutated redo result";
            result.Graph.AddNet(new NetId("redo.result.only"),false);
            SelfTestHost.Check(session.Snapshot().ToJson()==adopted,"history redo result: caller cannot mutate restored after-state through return value");
            session.Undo();
            SelfTestHost.Check(session.Redo().ToJson()==adopted,"history redo result: stored receipt remains exact after returned project mutation");
        }
        private static void InvalidResultPreservesRedo()
        {
            var session=Session();
            Title(session,"future","future");
            session.Undo();
            string saved=session.Snapshot().ToJson();
            int revision=session.Revision;
            SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply("invalid fork",p=> {p.PhysicalParts=new ProjectPhysicalPartMap();return p;}),"history invalid fork: strict model validation refuses alternative future");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved&&session.Revision==revision,"history invalid fork: failed validation does not mutate current state or revision");
            SelfTestHost.Check(session.RedoLabel=="future"&&session.Redo().Title=="future","history invalid fork: validation cannot discard previous redo future");
        }
        private static void NoOpReleasesGuard()
        {
            var session=Session();
            SelfTestHost.Check(!session.Apply("identity",p=>p),"history identity guard: no-op returns without receipt");
            SelfTestHost.Check(Title(session,"after identity","changed"),"history identity guard: early no-op return releases mutation guard");
            SelfTestHost.Check(session.UndoLabel=="after identity"&&session.Revision==1,"history identity guard: only subsequent real edit is recorded");
            SelfTestHost.Check(session.Undo().Title!="changed","history identity guard: subsequent undo remains available");
        }
        private static void NestedFailurePreservesExistingFuture()
        {
            var session=Session();
            Title(session,"future","future");
            session.Undo();
            string saved=session.Snapshot().ToJson();
            int revision=session.Revision;
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Apply("outer fork",p=> {session.Apply("inner fork",q=>q);return p;}),"history nested fork: inner attempt is refused even when redo exists");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved&&session.Revision==revision,"history nested fork: neither callback can alter committed cursor");
            SelfTestHost.Check(session.RedoLabel=="future"&&session.Redo().Title=="future","history nested fork: original future survives recursive mutation refusal");
        }
        private static void InitialHistory()
        {
            var source=PhysicalPersistenceFixture.Project();
            var session=new ProjectPhysicalEditSession(source);
            SelfTestHost.Check(session.Revision==0,"history initial: revision starts at zero");
            SelfTestHost.Check(!session.CanUndo&&!session.CanRedo,"history initial: neither direction is available");
            SelfTestHost.Check(session.UndoLabel==""&&session.RedoLabel=="","history initial: empty labels do not invent receipts");
            SelfTestHost.Check(session.Snapshot().ToJson()==source.ToJson(),"history initial: snapshot matches supplied document");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Undo(),"history initial: undo without receipt refused");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Redo(),"history initial: redo without receipt refused");
            SelfTestHost.Check(session.Revision==0,"history initial: refused navigation does not advance revision");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new ProjectPhysicalEditSession(null),"history initial: null source refused");
        }
        private static void SnapshotIsolation()
        {
            var source=PhysicalPersistenceFixture.Project();
            string saved=source.ToJson();
            var session=new ProjectPhysicalEditSession(source);
            source.Title="mutated caller";
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history isolation: constructor does not retain caller's mutable project");
            var first=session.Snapshot();
            first.Title="mutated snapshot";
            first.Graph.AddNet(new NetId("snapshot.only"),false);
            var second=session.Snapshot();
            SelfTestHost.Check(second.ToJson()==saved,"history isolation: snapshots do not mutate committed state");
            SelfTestHost.Check(second.Graph.Net(new NetId("snapshot.only"))==null,"history isolation: graph mutation cannot cross snapshot boundary");
            SelfTestHost.Check(!ReferenceEquals(first,second),"history isolation: snapshots are independent instances");
            SelfTestHost.Check(session.Revision==0&&!session.CanUndo,"history isolation: reads do not create receipts");
        }
        private static void SuccessfulReceipt()
        {
            var session=Session();
            var before=session.Snapshot();
            bool applied=Title(session,"Set title","first title");
            SelfTestHost.Check(applied,"history receipt: actual edit is adopted");
            SelfTestHost.Check(session.Revision==1,"history receipt: one successful edit advances once");
            SelfTestHost.Check(session.CanUndo&&!session.CanRedo,"history receipt: only undo available after new edit");
            SelfTestHost.Check(session.UndoLabel=="Set title"&&session.RedoLabel=="","history receipt: exact label belongs to receipt");
            SelfTestHost.Check(session.Snapshot().Title=="first title","history receipt: adopted snapshot has proposed title");
            SelfTestHost.Check(before.Title!="first title","history receipt: previously returned snapshot remains unchanged");
            SelfTestHost.Check(session.Snapshot().Graph.Components.Count==before.Graph.Components.Count,"history receipt: title edit preserves component inventory");
        }
        private static void UndoRedoReceipts()
        {
            var session=Session();
            string original=session.Snapshot().ToJson();
            Title(session,"One","one");
            string first=session.Snapshot().ToJson();
            Title(session,"Two","two");
            string second=session.Snapshot().ToJson();
            SelfTestHost.Check(session.Undo().ToJson()==first,"history navigation: first undo restores exact previous document");
            SelfTestHost.Check(session.Revision==3,"history navigation: undo advances revision rather than rolling it back");
            SelfTestHost.Check(session.UndoLabel=="One"&&session.RedoLabel=="Two","history navigation: labels straddle cursor correctly");
            SelfTestHost.Check(session.Undo().ToJson()==original,"history navigation: second undo restores initial document");
            SelfTestHost.Check(!session.CanUndo&&session.CanRedo,"history navigation: initial cursor can only redo");
            SelfTestHost.Check(session.Redo().ToJson()==first,"history navigation: redo restores exact first receipt");
            SelfTestHost.Check(session.Redo().ToJson()==second,"history navigation: second redo restores latest receipt");
            SelfTestHost.Check(session.Revision==6,"history navigation: two edits and four navigations advance six times");
            SelfTestHost.Check(session.CanUndo&&!session.CanRedo,"history navigation: latest cursor can only undo");
        }
        private static void BranchAfterUndo()
        {
            var session=Session();
            Title(session,"A","a");
            string first=session.Snapshot().ToJson();
            Title(session,"B","b");
            session.Undo();
            SelfTestHost.Check(Title(session,"C","c"),"history branch: replacement edit is adopted");
            SelfTestHost.Check(!session.CanRedo&&session.UndoLabel=="C","history branch: abandoned future is removed");
            SelfTestHost.Check(session.Undo().ToJson()==first,"history branch: replacement receipt starts at cursor document");
            SelfTestHost.Check(session.RedoLabel=="C","history branch: redo points to replacement rather than abandoned receipt");
            SelfTestHost.Check(session.Redo().Title=="c","history branch: redo reaches replacement document");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Redo(),"history branch: abandoned future cannot reappear");
        }
        private static void NoOpPreservesRedo()
        {
            var session=Session();
            Title(session,"A","a");
            Title(session,"B","b");
            session.Undo();
            int revision=session.Revision;
            string saved=session.Snapshot().ToJson();
            bool applied=session.Apply("identity",p=>p);
            SelfTestHost.Check(!applied,"history no-op: identity delegate is not a new receipt");
            SelfTestHost.Check(session.Revision==revision,"history no-op: revision stays unchanged");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history no-op: current document stays exact");
            SelfTestHost.Check(session.CanRedo&&session.RedoLabel=="B","history no-op: redo future survives");
            SelfTestHost.Check(session.UndoLabel=="A","history no-op: prior undo label survives");
            SelfTestHost.Check(session.Redo().Title=="b","history no-op: preserved redo remains usable");
        }
        private static void RefusalPreservesRedo()
        {
            var session=Session();
            Title(session,"A","a");
            Title(session,"B","b");
            session.Undo();
            int revision=session.Revision;
            string saved=session.Snapshot().ToJson();
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Apply("failing",p=> {
                p.Title="uncommitted";
                p.Graph.AddNet(new NetId("uncommitted.net"),false);
                throw new InvalidOperationException("authored refusal");
            }),"history failure: delegate exception propagates");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history failure: mutated isolated document is discarded");
            SelfTestHost.Check(session.Revision==revision,"history failure: refused transaction does not advance revision");
            SelfTestHost.Check(session.CanRedo&&session.RedoLabel=="B","history failure: redo branch survives delegate exception");
            SelfTestHost.Check(session.UndoLabel=="A","history failure: undo branch survives delegate exception");
            SelfTestHost.Check(session.Redo().Title=="b","history failure: redo still navigates to exact future");
        }
        private static void NullResultPreservesHistory()
        {
            var session=Session();
            Title(session,"prior","prior");
            int revision=session.Revision;
            string saved=session.Snapshot().ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply("null result",p=> {p.Title="lost";return null;}),"history null: incomplete result refused");
            SelfTestHost.Check(session.Revision==revision,"history null: revision remains committed revision");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history null: source mutation does not leak");
            SelfTestHost.Check(session.UndoLabel=="prior"&&!session.CanRedo,"history null: cursor and labels remain committed");
            SelfTestHost.Check(Title(session,"after refusal","usable"),"history null: session remains usable after exception");
        }
        private static void InvalidDocumentPreservesHistory()
        {
            var session=Session();
            string saved=session.Snapshot().ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply("missing retained laws",p=> {
                p.PhysicalParts=new ProjectPhysicalPartMap();
                return p;
            }),"history invalid: incomplete physical inventory refused by encode");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history invalid: invalid result cannot become current document");
            SelfTestHost.Check(session.Revision==0&&!session.CanUndo,"history invalid: no receipt is retained for invalid result");
            SelfTestHost.Check(Title(session,"valid after invalid","accepted"),"history invalid: validation exception releases mutation guard");
        }
        private static void RetainedDelegateResultIsIsolated()
        {
            var session=Session();
            LabProject captured=null;
            session.Apply("capture",p=> {captured=p;p.Title="committed";return p;});
            string saved=session.Snapshot().ToJson();
            captured.Title="changed after commit";
            captured.Graph.AddNet(new NetId("late.net"),false);
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history capture: post-return edits cannot alter serialized receipt");
            session.Undo();
            SelfTestHost.Check(session.Redo().ToJson()==saved,"history capture: redo is independent of retained delegate result");
            SelfTestHost.Check(session.Snapshot().Graph.Net(new NetId("late.net"))==null,"history capture: late graph insertion never enters receipt");
        }
        private static void LabelBoundaries()
        {
            var session=Session();
            foreach(string label in new[] {null,""," ",new string('x',301)})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply(label,p=>p),"history labels: missing or oversized label refused");
                SelfTestHost.Check(session.Revision==0&&!session.CanUndo,"history labels: invalid label does not create history");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply("valid",null),"history labels: null edit delegate refused");
            SelfTestHost.Check(Title(session,new string('x',300),"boundary"),"history labels: exact 300-character label accepted");
            SelfTestHost.Check(session.UndoLabel.Length==300,"history labels: accepted label is not truncated");
        }
        private static void ReceiptCountEviction()
        {
            var session=new ProjectPhysicalEditSession(new LabProject {Title="initial"});
            for(int i=1;i<=52;i++) Title(session,"receipt "+i,"title "+i);
            SelfTestHost.Check(session.Revision==52,"history bound: all accepted edits advance revision despite eviction");
            for(int i=52;i>=5;i--)
            {
                SelfTestHost.Check(session.UndoLabel=="receipt "+i,"history bound: retained receipt labels remain ordered");
                var prior=session.Undo();
                SelfTestHost.Check(prior.Title=="title "+(i-1),"history bound: eviction preserves contiguous before/after chain");
            }
            SelfTestHost.Check(!session.CanUndo&&session.CanRedo,"history bound: exactly 48 latest receipts remain");
            SelfTestHost.Check(session.Snapshot().Title=="title 4","history bound: oldest retained before-state is still reachable");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Undo(),"history bound: evicted receipts cannot be undone");
            for(int i=5;i<=52;i++)
            {
                SelfTestHost.Check(session.RedoLabel=="receipt "+i,"history bound: redo labels retain order after full rewind");
                SelfTestHost.Check(session.Redo().Title=="title "+i,"history bound: redo reaches each retained after-state");
            }
            SelfTestHost.Check(!session.CanRedo,"history bound: full replay stops at latest state");
        }
        private static void RecursiveApplyRefused()
        {
            var session=Session();
            string saved=session.Snapshot().ToJson();
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Apply("outer",p=> {
                Title(session,"inner","inner");
                p.Title="outer";
                return p;
            }),"history reentrancy: nested Apply is refused");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history reentrancy: nested refusal leaves current document unchanged");
            SelfTestHost.Check(session.Revision==0&&!session.CanUndo&&!session.CanRedo,"history reentrancy: neither inner nor outer receipt is committed");
        }
        private static void RecursiveUndoRefused()
        {
            var session=Session();
            Title(session,"prior","prior");
            string saved=session.Snapshot().ToJson();
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Apply("outer",p=> {
                session.Undo();
                return p;
            }),"history reentrancy: Undo cannot move cursor during Apply");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history reentrancy: nested Undo cannot replace current state");
            SelfTestHost.Check(session.Revision==1&&session.UndoLabel=="prior","history reentrancy: nested Undo preserves revision and receipt");
            SelfTestHost.Check(!session.CanRedo,"history reentrancy: refused Undo cannot manufacture redo");
        }
        private static void RecursiveRedoRefused()
        {
            var session=Session();
            Title(session,"future","future");
            session.Undo();
            string saved=session.Snapshot().ToJson();
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Apply("outer",p=> {
                session.Redo();
                return p;
            }),"history reentrancy: Redo cannot move cursor during Apply");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history reentrancy: nested Redo cannot replace current state");
            SelfTestHost.Check(session.Revision==2&&session.RedoLabel=="future","history reentrancy: nested Redo preserves revision and future");
            SelfTestHost.Check(!session.CanUndo,"history reentrancy: refused Redo cannot manufacture undo");
        }
        private static void CaughtReentrancyCanCompleteOuterEdit()
        {
            var session=Session();
            bool result=session.Apply("outer",p=> {
                SelfTestHost.CheckThrows<InvalidOperationException>(()=>Title(session,"inner","inner"),"history reentrancy: caught nested mutation remains refused");
                p.Title="outer only";
                return p;
            });
            SelfTestHost.Check(result&&session.Revision==1,"history reentrancy: caught refusal permits one outer receipt");
            SelfTestHost.Check(session.Snapshot().Title=="outer only"&&session.UndoLabel=="outer","history reentrancy: outer result and label are authoritative");
            session.Undo();
            SelfTestHost.Check(!session.CanUndo&&session.RedoLabel=="outer","history reentrancy: no hidden inner receipt exists");
        }
        private static void ReentrancyGuardResetsAfterFailure()
        {
            var session=Session();
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>session.Apply("outer",p=> {
                session.Apply("inner",q=>q);
                return p;
            }),"history guard: failed recursion unwinds");
            SelfTestHost.Check(Title(session,"recovered","recovered"),"history guard: subsequent ordinary Apply succeeds");
            SelfTestHost.Check(session.Undo().Title!="recovered","history guard: subsequent Undo succeeds");
            SelfTestHost.Check(session.Redo().Title=="recovered","history guard: subsequent Redo succeeds");
            SelfTestHost.Check(session.Revision==3,"history guard: only successful edit and navigations count");
        }
        private static void SnapshotDuringEditShowsCommittedState()
        {
            var session=Session();
            string saved=session.Snapshot().ToJson();
            session.Apply("outer",p=> {
                p.Title="pending";
                var observed=session.Snapshot();
                SelfTestHost.Check(observed.ToJson()==saved,"history snapshot: reads during delegate see committed document");
                observed.Title="side snapshot";
                SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history snapshot: nested snapshot mutation remains isolated");
                return p;
            });
            SelfTestHost.Check(session.Snapshot().Title=="pending","history snapshot: eventual adoption uses delegate result only");
            SelfTestHost.Check(session.Revision==1,"history snapshot: reads during transaction do not count as edits");
        }
    }
}
