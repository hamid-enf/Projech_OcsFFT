using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardInventoryTests
    {
        public static void Run()
        {
            EmptyInventory();
            OwnerInventory();
            InternalAndCrossingRoutes();
            InternalAndCrossingJumpers();
            InstrumentContactAttribution();
            ImmutableCollections();
            SnapshotNotLive();
            InvalidIdentity();
            DraftUsesSameInventory();
        }
        private static void EmptyInventory()
        {
            var inventory=BoardAssemblyInventory.Inspect(Empty(),Main);
            Check(inventory.Board==Main,"inventory binds explicitly requested board");
            Check(inventory.Owners.Count==0&&inventory.ActualSeatCount==0,"empty board inventory has no invented contacts");
            Check(inventory.InternalRoutes.Count==0&&inventory.CrossingRoutes.Count==0,"empty board has no routes");
            Check(inventory.InternalJumpers.Count==0&&inventory.CrossingJumpers.Count==0,"empty board has no jumpers");
            Check(inventory.InstrumentContacts.Count==0&&!inventory.HasExternalConnections,"empty board has no external attachments");
            Check(inventory.Describe().Contains("not certified"),"inventory description discloses cable-feasibility limitation");
        }
        private static void OwnerInventory()
        {
            var source=Native();
            var inventory=BoardAssemblyInventory.Inspect(source,Main);
            Check(inventory.Owners.Count==1&&inventory.Owners[0]==Owner,"multiple native leads count as one moving owner");
            Check(inventory.ActualSeatCount==source.BreadboardSeats.Count,"inventory counts actual seats independently from owners");
            var legacy=BoardAssemblyInventory.Inspect(Legacy(),Main);
            Check(legacy.Owners.Count==2&&legacy.ActualSeatCount==0,"legacy mounts count as owners without fabricated seats");
            Check(legacy.Owners.SequenceEqual(legacy.Owners.OrderBy(id=>id.Value,StringComparer.Ordinal)),"owner evidence has deterministic ordinal order");
        }
        private static void InternalAndCrossingRoutes()
        {
            var internalSource=WithRoute(Legacy());
            var inside=BoardAssemblyInventory.Inspect(internalSource,Main);
            Check(inside.InternalRoutes.Count==1&&inside.CrossingRoutes.Count==0,"both owned endpoints classify internal route");
            Check(inside.InternalRoutes[0].Equals(new WireRouteId("board.route")),"internal route evidence keeps stable identity");
            Check(!inside.HasExternalConnections,"internal explicit route is not an external cable warning");
            var crossing=BoardAssemblyInventory.Inspect(WithRoute(Legacy(),false),Main);
            Check(crossing.InternalRoutes.Count==0&&crossing.CrossingRoutes.Count==1,"one fixed endpoint classifies crossing route");
            Check(crossing.HasExternalConnections,"crossing route appears in external connection warning");
            Check(crossing.CrossingRoutes[0].Equals(new WireRouteId("board.route")),"crossing route evidence retains exact route ID");
        }
        private static void InternalAndCrossingJumpers()
        {
            var source=Empty();
            var second=MountMotionFixture.AddBoard(source,"far.board",new Placement(.25,0,0,0));
            var a=WorkbenchCommandFixture.Hole(source,20,0);
            var b=WorkbenchCommandFixture.Hole(source,21,0);
            var remote=new BreadboardContactLocation(second.Id,b.StripId,b.Position,b.Kind);
            source.Breadboards.AddJumper(BreadboardJumper.Estimated("internal.wire",a,b,JumperRole.Signal,"#112233"));
            source.Breadboards.AddJumper(BreadboardJumper.Estimated("crossing.wire",WorkbenchCommandFixture.Hole(source,22,0),remote,JumperRole.Signal,"#445566"));
            var main=BoardAssemblyInventory.Inspect(source,Main);
            Check(main.InternalJumpers.SequenceEqual(new[] {"internal.wire"}),"same-board jumper classified internal");
            Check(main.CrossingJumpers.SequenceEqual(new[] {"crossing.wire"}),"different-board jumper classified crossing");
            var other=BoardAssemblyInventory.Inspect(source,second.Id);
            Check(other.InternalJumpers.Count==0,"other board does not claim unrelated internal jumper");
            Check(other.CrossingJumpers.SequenceEqual(new[] {"crossing.wire"}),"crossing jumper attributed to both participating board inventories");
            Check(main.HasExternalConnections&&other.HasExternalConnections,"both crossing-board inventories disclose external attachment");
        }
        private static void InstrumentContactAttribution()
        {
            var source=Empty();
            var tip=WorkbenchCommandFixture.Hole(source,22,0);
            var ret=WorkbenchCommandFixture.Hole(source,23,0);
            source.Scope.Channel(2).Attach(true,tip);
            source.Scope.Channel(2).Attach(false,ret);
            source.DcSupply.Channel(3).Attach(true,WorkbenchCommandFixture.Hole(source,24,0));
            source.Generator.Channel(4).Attach(false,WorkbenchCommandFixture.Hole(source,25,0));
            var inventory=BoardAssemblyInventory.Inspect(source,Main);
            Check(inventory.InstrumentContacts.Count==4,"inventory counts each attached external terminal independently");
            Check(inventory.InstrumentContacts.Any(c=>c.Instrument=="$scope"&&c.Channel==2&&c.Terminal=="tip"&&c.Location.Equals(tip)),"scope tip evidence includes instrument, channel, terminal and exact aperture");
            Check(inventory.InstrumentContacts.Any(c=>c.Instrument=="$scope"&&c.Channel==2&&c.Terminal=="return"&&c.Location.Equals(ret)),"scope return is not confused with tip");
            Check(inventory.InstrumentContacts.Any(c=>c.Instrument=="$supply"&&c.Channel==3&&c.Terminal=="positive"),"supply polarity retained in evidence");
            Check(inventory.InstrumentContacts.Any(c=>c.Instrument=="$generator"&&c.Channel==4&&c.Terminal=="negative"),"generator return polarity retained in evidence");
            Check(inventory.HasExternalConnections,"instrument tips create explicit external-cable warning");
        }
        private static void ImmutableCollections()
        {
            var inventory=BoardAssemblyInventory.Inspect(WithRoute(Legacy()),Main);
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<ComponentInstanceId>)inventory.Owners).Clear(),"board inventory owners read-only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<WireRouteId>)inventory.InternalRoutes).Clear(),"board inventory routes read-only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<string>)inventory.CrossingJumpers).Add("forged"),"board inventory jumper evidence read-only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>((IList<BoardInstrumentContact>)inventory.InstrumentContacts).Clear(),"board inventory instrument contacts read-only");
            Check(inventory.Owners.Count==2&&inventory.InternalRoutes.Count==1,"failed collection mutations preserve evidence");
        }
        private static void SnapshotNotLive()
        {
            var source=Legacy();
            var inventory=BoardAssemblyInventory.Inspect(source,Main);
            source.Breadboards.Unmount(Other);
            source.Scope.Channel(1).Attach(true,WorkbenchCommandFixture.Hole(source,26,0));
            Check(inventory.Owners.Count==2,"inventory does not alias live mount map");
            Check(inventory.InstrumentContacts.Count==0,"inventory does not alias live instrument channel");
            var newer=BoardAssemblyInventory.Inspect(source,Main);
            Check(newer.Owners.Count==1&&newer.InstrumentContacts.Count==1,"new independent inventory observes newer authored document");
        }
        private static void InvalidIdentity()
        {
            Bad(()=>BoardAssemblyInventory.Inspect(null,Main),"null inventory document refused");
            Bad(()=>BoardAssemblyInventory.Inspect(Empty(),default(BoardId)),"empty inventory board ID refused");
            Bad(()=>BoardAssemblyInventory.Inspect(Empty(),new BoardId("missing")),"missing inventory board refused rather than guessed");
        }
        private static void DraftUsesSameInventory()
        {
            var source=WithRoute(Legacy());
            var inventory=BoardAssemblyInventory.Inspect(source,Main);
            var draft=Draft(source);
            Check(draft.MovingOwners.SequenceEqual(inventory.Owners),"motion and inspection use same moving owner inventory");
            Check(draft.Inventory.InternalRoutes.SequenceEqual(inventory.InternalRoutes),"motion evidence retains internal route scope");
            Check(draft.Inventory.ActualSeatCount==inventory.ActualSeatCount,"motion evidence does not infer extra contacts");
            Same(draft.OriginalDocument(),source,"inventory construction and motion preparation are source read-only");
        }
    }
}
