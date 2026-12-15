using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperWorkspaceTransactionTests
    {
        public static void Run()
        {
            AddInventory();
            AddCollision();
            AddOccupiedStart();
            AddOccupiedEnd();
            AddUnknownBoard();
            AddUnknownHole();
            ReplaceOne();
            ReplaceNull();
            ReplaceMissing();
            ReplaceConflictRollsBack();
            ReplaceUnknownHoleRollsBack();
            BatchChangesFinalState();
            BatchSwapsOccupiedContacts();
            BatchCollisionIsAtomic();
            BatchMissingIsAtomic();
            BatchDuplicateIsAtomic();
            BatchNullIsAtomic();
            BatchInvalidHoleIsAtomic();
            StableOrder();
            Removal();
        }
        private static void AddInventory()
        {
            var f=new JumperLifecycleFixture();
            var peer=f.Peer();
            Check(f.Workspace.Jumpers.Count==2,"adding peer grows inventory once");
            Check(f.Workspace.IsJumperHoleOccupied(peer.Start),"peer start occupancy visible");
            Check(f.Workspace.IsJumperHoleOccupied(peer.End),"peer end occupancy visible");
            Same(f.Current(),f.Workspace.Jumpers.Single(w=>w.Id==Id),"unrelated wire retained");
        }
        private static void AddCollision()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current().Clone();
            var replacement=f.Wire(Id,2,3);
            RejectArgument(()=>f.Workspace.AddJumper(replacement),"duplicate stable id refused");
            Same(f.Current(),original,"duplicate add cannot replace existing wire");
            Check(f.Workspace.Jumpers.Count==1,"duplicate add leaves cardinality unchanged");
            RejectArgument(()=>f.Workspace.AddJumper(null),"null wire refused");
        }
        private static void AddOccupiedStart()
        {
            var f=new JumperLifecycleFixture();
            var peer=f.Wire("peer",0,3);
            RejectArgument(()=>f.Workspace.AddJumper(peer),"occupied start cannot be double-assigned");
            Check(f.Workspace.Jumpers.Count==1,"occupied start refusal leaves inventory exact");
            Check(!f.Workspace.IsJumperHoleOccupied(f.Hole(3)),"refused peer end is not reserved");
        }
        private static void AddOccupiedEnd()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>f.Workspace.AddJumper(f.Wire("peer",2,1)),"occupied end cannot be double-assigned");
            Check(!f.Workspace.IsJumperHoleOccupied(f.Hole(2)),"refused peer start is not reserved");
            Check(f.Current()!=null,"existing wire retained after occupancy conflict");
        }
        private static void AddUnknownBoard()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var missing=new BreadboardContactLocation(new BoardId("missing"),source.Start.StripId,0,source.Start.Kind);
            var peer=new BreadboardJumper("peer",missing,f.Hole(3),source.Role,source.ColorHex,source.Resistance);
            RejectArgument(()=>f.Workspace.AddJumper(peer),"unknown supporting board refused");
            Check(f.Workspace.Jumpers.Count==1,"unknown-board refusal introduces no ghost wire");
        }
        private static void AddUnknownHole()
        {
            var f=new JumperLifecycleFixture();
            var source=f.Current();
            var missing=new BreadboardContactLocation(f.Board.Id,new NetId("missing.strip"),0,BreadboardContactKind.TerminalStrip);
            var peer=new BreadboardJumper("peer",missing,f.Hole(3),source.Role,source.ColorHex,source.Resistance);
            RejectArgument(()=>f.Workspace.AddJumper(peer),"unknown physical aperture refused");
            Check(!f.Workspace.IsJumperHoleOccupied(f.Hole(3)),"invalid source cannot reserve valid destination");
        }
        private static void ReplaceOne()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var peer=f.Current("fixture.peer").Clone();
            var replacement=f.Moved();
            f.Workspace.ReplaceJumper(replacement);
            Same(f.Current(),replacement,"single replacement adopts complete candidate");
            Same(f.Current("fixture.peer"),peer,"single replacement retains unrelated peer");
            Check(f.Workspace.Jumpers.Count==2,"single replacement does not append duplicate id");
        }
        private static void ReplaceNull()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current().Clone();
            RejectArgument(()=>f.Workspace.ReplaceJumper(null),"null replacement has controlled refusal");
            Same(f.Current(),original,"null replacement leaves source exact");
            Check(f.Workspace.Jumpers.Count==1,"null replacement cannot remove source");
        }
        private static void ReplaceMissing()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>f.Workspace.ReplaceJumper(f.Wire("missing",2,3)),"absent stable replacement identity refused");
            Check(f.Current()!=null,"missing replacement cannot remove another wire");
            Check(f.Workspace.Jumpers.Count==1,"missing replacement does not behave like Add");
        }
        private static void ReplaceConflictRollsBack()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var original=f.Current().Clone();
            var peer=f.Current("fixture.peer").Clone();
            RejectArgument(()=>f.Workspace.ReplaceJumper(f.Wire(Id,0,2)),"single replacement refuses peer contact collision");
            Same(f.Current(),original,"failed replacement restores exact removed source");
            Same(f.Current("fixture.peer"),peer,"failed replacement retains peer");
            Check(f.Workspace.Jumpers.Count==2,"failed replacement cannot shrink inventory");
        }
        private static void ReplaceUnknownHoleRollsBack()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current().Clone();
            var bad=new BreadboardContactLocation(f.Board.Id,new NetId("missing"),0,BreadboardContactKind.TerminalStrip);
            var candidate=new BreadboardJumper(Id,original.Start,bad,original.Role,original.ColorHex,original.Resistance);
            RejectArgument(()=>f.Workspace.ReplaceJumper(candidate),"invalid replacement aperture refused");
            Same(f.Current(),original,"invalid-hole replacement restores original complete wire");
            Check(f.Workspace.IsJumperHoleOccupied(original.End),"old endpoint remains occupied after rollback");
        }
        private static void BatchChangesFinalState()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var a=f.Moved();
            var b=f.Moved("fixture.peer");
            f.Workspace.ReplaceJumpersAtomically(new[] {a,b});
            Same(f.Current(),a,"batch adopts first complete replacement");
            Same(f.Current("fixture.peer"),b,"batch adopts second complete replacement");
            Check(f.Workspace.Jumpers.Count==2,"batch does not alter cardinality");
        }
        private static void BatchSwapsOccupiedContacts()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var a=f.Wire(Id,2,3);
            var b=f.Wire("fixture.peer",0,1);
            f.Workspace.ReplaceJumpersAtomically(new[] {a,b});
            Same(f.Current(),a,"final-state swap allows first wire to take peer's former contacts");
            Same(f.Current("fixture.peer"),b,"final-state swap allows peer to take first contacts");
            Check(f.Workspace.IsJumperHoleOccupied(f.Hole(0)),"swapped source aperture remains assigned once");
            Check(f.Workspace.IsJumperHoleOccupied(f.Hole(3)),"swapped destination aperture remains assigned once");
        }
        private static void BatchCollisionIsAtomic()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var a=f.Current().Clone();
            var b=f.Current("fixture.peer").Clone();
            RejectArgument(()=>f.Workspace.ReplaceJumpersAtomically(new[] {f.Wire(Id,4,5),f.Wire("fixture.peer",4,6)}),"batch final state cannot double-assign aperture");
            Same(f.Current(),a,"later batch conflict cannot partially adopt earlier wire");
            Same(f.Current("fixture.peer"),b,"later batch conflict preserves peer");
            Check(!f.Workspace.IsJumperHoleOccupied(f.Hole(5)),"failed final-state candidate reserves no new aperture");
        }
        private static void BatchMissingIsAtomic()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current().Clone();
            RejectArgument(()=>f.Workspace.ReplaceJumpersAtomically(new[] {f.Moved(),f.Wire("missing",4,5)}),"later missing replacement identity refuses batch");
            Same(f.Current(),original,"missing batch member prevents earlier replacement");
            Check(f.Workspace.Jumpers.Count==1,"missing member is not appended");
        }
        private static void BatchDuplicateIsAtomic()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current().Clone();
            RejectArgument(()=>f.Workspace.ReplaceJumpersAtomically(new[] {f.Moved(),f.Moved()}),"duplicate batch stable identity refused");
            Same(f.Current(),original,"duplicate batch cannot last-write-win");
            Check(f.Workspace.Jumpers.Count==1,"duplicate batch retains cardinality");
        }
        private static void BatchNullIsAtomic()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current().Clone();
            RejectArgument(()=>f.Workspace.ReplaceJumpersAtomically(null),"null batch refused");
            RejectArgument(()=>f.Workspace.ReplaceJumpersAtomically(Array.Empty<BreadboardJumper>()),"empty batch refused");
            RejectArgument(()=>f.Workspace.ReplaceJumpersAtomically(new[] {f.Moved(),null}),"null later member refused");
            Same(f.Current(),original,"all malformed batch forms leave source exact");
        }
        private static void BatchInvalidHoleIsAtomic()
        {
            var f=new JumperLifecycleFixture();
            var original=f.Current().Clone();
            var invalid=new BreadboardContactLocation(f.Board.Id,new NetId("missing"),0,BreadboardContactKind.TerminalStrip);
            var candidate=new BreadboardJumper(Id,original.Start,invalid,original.Role,original.ColorHex,original.Resistance);
            RejectArgument(()=>f.Workspace.ReplaceJumpersAtomically(new[] {candidate}),"batch validates physical hole identities before adoption");
            Same(f.Current(),original,"invalid aperture batch preserves source");
        }
        private static void StableOrder()
        {
            var f=new JumperLifecycleFixture();
            f.Workspace.AddJumper(f.Wire("A",2,3));
            f.Workspace.AddJumper(f.Wire("a",4,5));
            Check(f.Workspace.Jumpers.Select(w=>w.Id).SequenceEqual(new[] {"A","a",Id}),"inventory order is ordinal");
            f.Workspace.ReplaceJumper(f.Wire("A",6,7));
            Check(f.Workspace.Jumpers[0].Id=="A","single replacement retains stable order");
            f.Workspace.ReplaceJumpersAtomically(new[] {f.Wire("a",8,9)});
            Check(f.Workspace.Jumpers[1].Id=="a","batch replacement retains stable order");
        }
        private static void Removal()
        {
            var f=new JumperLifecycleFixture();
            Check(!f.Workspace.RemoveJumper("missing"),"absent removal reports false");
            Check(f.Workspace.RemoveJumper(Id),"exact removal reports true");
            Check(!f.Workspace.IsJumperHoleOccupied(f.Hole(0)),"removal frees old start");
            Check(!f.Workspace.IsJumperHoleOccupied(f.Hole(1)),"removal frees old end");
            Check(!f.Workspace.RemoveJumper(Id),"repeated removal reports false");
            Check(f.Workspace.Jumpers.Count==0,"no ghost wire after removal");
        }
    }
}
