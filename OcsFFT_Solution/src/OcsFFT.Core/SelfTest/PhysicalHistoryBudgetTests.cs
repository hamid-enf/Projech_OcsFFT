using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalHistoryBudgetTests
    {
        private const int DocumentBudget=4194304;
        public static void Run()
        {
            ConstructorRejectsOversizedDocument();
            OversizedEditIsAtomic();
            OversizedEditPreservesRedo();
            OversizedEditReleasesGuard();
            DocumentExactBoundary();
            ReceiptExactBoundary();
            ReceiptBudgetEvictsOldest();
            EvictionDoesNotReuseRevision();
            NoOpAtBudgetPreservesHistory();
        }
        private static LabProject Source(string title="initial")
        {
            return new LabProject {Title=title};
        }
        private static int TitleCapacity()
        {
            return DocumentBudget-Source("").ToJson().Length;
        }
        private static void ConstructorRejectsOversizedDocument()
        {
            var source=Source(new string('a',DocumentBudget));
            SelfTestHost.Check(source.ToJson().Length>DocumentBudget,"history document budget fixture: explicit source exceeds character budget after envelope");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEditSession(source),"history document budget: oversized initial document refused before staging");
            SelfTestHost.Check(source.Title.Length==DocumentBudget,"history document budget: rejected constructor does not truncate caller document");
        }
        private static void OversizedEditIsAtomic()
        {
            var session=new ProjectPhysicalEditSession(Source());
            string saved=session.Snapshot().ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply("oversized",p=> {
                p.Title=new string('a',DocumentBudget);
                p.Graph.AddNet(new NetId("tentative"),false);
                return p;
            }),"history oversized edit: excessive proposed document refused as whole transaction");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history oversized edit: tentative title and net never become current");
            SelfTestHost.Check(session.Revision==0&&!session.CanUndo&&!session.CanRedo,"history oversized edit: no partial receipt or cursor movement");
            SelfTestHost.Check(session.Snapshot().Graph.Net(new NetId("tentative"))==null,"history oversized edit: proposed graph creation discarded");
        }
        private static void OversizedEditPreservesRedo()
        {
            var session=new ProjectPhysicalEditSession(Source());
            session.Apply("future",p=> {p.Title="future";return p;});
            session.Undo();
            string saved=session.Snapshot().ToJson();
            int revision=session.Revision;
            SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply("oversized fork",p=> {p.Title=new string('a',DocumentBudget);return p;}),"history oversized fork: validation precedes abandoning redo branch");
            SelfTestHost.Check(session.Snapshot().ToJson()==saved,"history oversized fork: current before-state remains unchanged");
            SelfTestHost.Check(session.Revision==revision&&session.RedoLabel=="future","history oversized fork: redo label and revision survive refusal");
            SelfTestHost.Check(session.Redo().Title=="future","history oversized fork: preserved future remains navigable");
        }
        private static void OversizedEditReleasesGuard()
        {
            var session=new ProjectPhysicalEditSession(Source());
            SelfTestHost.CheckThrows<ArgumentException>(()=>session.Apply("oversized",p=> {p.Title=new string('a',DocumentBudget);return p;}),"history size guard: encoding refusal unwinds transaction");
            bool adopted=session.Apply("small",p=> {p.Title="accepted";return p;});
            SelfTestHost.Check(adopted&&session.Snapshot().Title=="accepted","history size guard: subsequent ordinary transaction is usable");
            SelfTestHost.Check(session.Undo().Title=="initial","history size guard: subsequent undo is usable");
            SelfTestHost.Check(session.Redo().Title=="accepted","history size guard: subsequent redo is usable");
            SelfTestHost.Check(session.Revision==3,"history size guard: refused oversized proposal never counted as revision");
        }
        private static void DocumentExactBoundary()
        {
            int capacity=TitleCapacity();
            var exact=Source(new string('a',capacity));
            SelfTestHost.Check(exact.ToJson().Length==DocumentBudget,"history exact document fixture: plain ASCII title fills exact character budget");
            var session=new ProjectPhysicalEditSession(exact);
            SelfTestHost.Check(session.Snapshot().Title.Length==capacity,"history exact document: exact maximum document accepted without truncation");
            SelfTestHost.Check(session.Revision==0&&!session.CanUndo,"history exact document: staging does not invent initial receipt");
            var excess=Source(new string('a',capacity+1));
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEditSession(excess),"history exact document: one additional character is refused");
        }
        private static void ReceiptExactBoundary()
        {
            int capacity=TitleCapacity();
            var session=new ProjectPhysicalEditSession(Source(new string('a',capacity)));
            bool adopted=session.Apply("exact receipt",p=> {p.Title=new string('b',capacity);return p;});
            SelfTestHost.Check(adopted&&session.Revision==1,"history exact receipt: two four-megacharacter states fit exact eight-megacharacter receipt budget");
            SelfTestHost.Check(session.Snapshot().Title[0]=='b',"history exact receipt: full after-state retained");
            SelfTestHost.Check(session.Undo().Title[0]=='a',"history exact receipt: full before-state remains available");
            SelfTestHost.Check(session.Redo().Title[0]=='b',"history exact receipt: full after-state remains available on redo");
            SelfTestHost.Check(!session.CanRedo&&session.CanUndo,"history exact receipt: normal cursor semantics preserved at byte-independent character limit");
        }
        private static void ReceiptBudgetEvictsOldest()
        {
            var session=new ProjectPhysicalEditSession(Source());
            const int titleLength=1100000;
            for(int i=1;i<=5;i++)
            {
                int capture=i;
                session.Apply("large "+i,p=> {p.Title=new string((char)('a'+capture),titleLength);return p;});
            }
            SelfTestHost.Check(session.Revision==5&&session.UndoLabel=="large 5","history aggregate budget: all large accepted edits advance revision before eviction");
            SelfTestHost.Check(session.Snapshot().Title[0]=='f',"history aggregate budget: latest large state is authoritative");
            SelfTestHost.Check(session.Undo().Title[0]=='e',"history aggregate budget: newest retained receipt remains reversible");
            SelfTestHost.Check(session.Undo().Title[0]=='d',"history aggregate budget: contiguous prior receipt remains reversible");
            SelfTestHost.Check(session.Undo().Title[0]=='c',"history aggregate budget: oldest retained before-state remains reachable");
            SelfTestHost.Check(!session.CanUndo&&session.CanRedo,"history aggregate budget: memory budget evicts old receipts before count limit");
            SelfTestHost.Check(session.RedoLabel=="large 3","history aggregate budget: retained redo begins at oldest surviving receipt");
            SelfTestHost.Check(session.Redo().Title[0]=='d',"history aggregate budget: redo replays retained chain");
        }
        private static void EvictionDoesNotReuseRevision()
        {
            var session=new ProjectPhysicalEditSession(Source());
            for(int i=0;i<50;i++)
            {
                int capture=i;
                session.Apply("title "+i,p=> {p.Title="state "+capture;return p;});
            }
            SelfTestHost.Check(session.Revision==50,"history revision eviction: bounded history does not reset global revision");
            session.Undo();
            SelfTestHost.Check(session.Revision==51,"history revision eviction: undo advances after count eviction");
            session.Apply("fork",p=> {p.Title="fork";return p;});
            SelfTestHost.Check(session.Revision==52&&!session.CanRedo,"history revision eviction: replacement branch advances and discards old future");
            SelfTestHost.Check(session.UndoLabel=="fork","history revision eviction: newest branch label remains authoritative");
        }
        private static void NoOpAtBudgetPreservesHistory()
        {
            int capacity=TitleCapacity();
            var session=new ProjectPhysicalEditSession(Source(new string('a',capacity)));
            session.Apply("full",p=> {p.Title=new string('b',capacity);return p;});
            session.Undo();
            int revision=session.Revision;
            bool adopted=session.Apply("identity at budget",p=>p);
            SelfTestHost.Check(!adopted,"history budget no-op: identity does not consume a new maximum-sized receipt");
            SelfTestHost.Check(session.Revision==revision&&session.RedoLabel=="full","history budget no-op: no history eviction or revision for unchanged proposal");
            SelfTestHost.Check(session.Redo().Title[0]=='b',"history budget no-op: existing maximum-sized future survives");
        }
    }
}
