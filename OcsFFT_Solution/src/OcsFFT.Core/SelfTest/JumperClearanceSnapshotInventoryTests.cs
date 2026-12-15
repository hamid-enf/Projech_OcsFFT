using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperClearanceSnapshotInventoryTests
    {
        public static void Run()
        {
            AddedJumper();
            RemovedJumper();
            SameCountJumperReplacement();
            PeerGeometryMutation();
            PeerContactMutation();
            PeerResistanceSupportMutation();
            PeerConductorSupportMutation();
            AddedSeat();
            RemovedSeat();
            SameCountSeatMoved();
            SameCountSeatIdentityChanged();
            EqualSeatMapAccepted();
            NullContexts();
            DefinitionReplacement();
            AddedBoard();
            BoardNameIsNotGeometry();
            SnapshotRetainsMounts();
            SnapshotRetainsAllSeatsSeparately();
            SnapshotBoardIsolation();
            SnapshotWireInventoryIsolation();
            CaptureDoesNotMutate();
            DifferentSeatMapAcceptedIfEqual();
            CaptureAtNonzeroRevision();
            RestoredValueAccepted();
        }
        private static PinId Pin(string name) => PinId.Of(new ComponentInstanceId(name),"P");
        private static void AddedJumper()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Peer();
            RejectState(()=>guard.Validate(f.Context,0),"adding peer invalidates checked scene");
            Check(f.Workspace.Jumpers.Count==2,"guard does not delete added peer");
            Check(f.Current("fixture.peer")!=null,"guard refusal retains independent peer identity");
        }
        private static void RemovedJumper()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Workspace.RemoveJumper(Id);
            RejectState(()=>guard.Validate(f.Context,0),"removing source invalidates checked scene");
            Check(f.Workspace.Jumpers.Count==0,"guard cannot resurrect removed source");
            Check(f.Current()==null,"guard refusal retains source deletion");
        }
        private static void SameCountJumperReplacement()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Workspace.RemoveJumper(Id);
            f.Workspace.AddJumper(f.Wire("replacement",0,1));
            RejectState(()=>guard.Validate(f.Context,0),"equal inventory cardinality cannot hide stable identity replacement");
            Check(f.Workspace.Jumpers.Count==1,"guard does not repair inventory by appending old wire");
            Check(f.Current()==null&&f.Current("replacement")!=null,"guard retains replacement identity");
        }
        private static void PeerGeometryMutation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var guard=new JumperClearanceGuard(f.Context,0);
            var peer=f.Moved("fixture.peer");
            f.Workspace.ReplaceJumper(peer);
            RejectState(()=>guard.Validate(f.Context,0),"peer geometry mutation invalidates captured clearance");
            Same(f.Current("fixture.peer"),peer,"guard cannot undo independent peer geometry");
            Check(f.Current().Bends[0].X==-.01,"guard refusal leaves untouched source geometry exact");
        }
        private static void PeerContactMutation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var guard=new JumperClearanceGuard(f.Context,0);
            var peer=f.Wire("fixture.peer",4,5);
            f.Workspace.ReplaceJumper(peer);
            RejectState(()=>guard.Validate(f.Context,0),"peer contact reassignment invalidates captured clearance");
            Check(f.Current("fixture.peer").Start.Equals(f.Hole(4)),"guard retains new peer start");
            Check(!f.Workspace.IsJumperHoleOccupied(f.Hole(2)),"guard cannot reoccupy released old peer aperture");
        }
        private static void PeerResistanceSupportMutation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Current("fixture.peer").Resistance.ValidWithinFrequency(1,1000);
            RejectState(()=>guard.Validate(f.Context,0),"peer resistance metadata mutation detected without reference replacement");
            Check(f.Current("fixture.peer").Resistance.FrequencyValidity.Max==1000,"guard does not erase independent support edit");
            Check(f.Current().Resistance.FrequencyValidity==null,"peer support edit does not change source parameter");
        }
        private static void PeerConductorSupportMutation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Current("fixture.peer").Conductor.Diameter.ValidWithin(1e-6,.001);
            RejectState(()=>guard.Validate(f.Context,0),"peer cut-geometry support mutation detected");
            Check(f.Current("fixture.peer").Conductor.Diameter.Validity.Max==.001,"guard preserves peer support mutation");
            Check(f.Current().Conductor.Diameter.Validity==null,"peer cut-geometry mutation cannot affect source model");
        }
        private static void AddedSeat()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Seats.Seat(Pin("new.part"),f.Hole(4));
            RejectState(()=>guard.Validate(f.Context,0),"new part seating invalidates captured clearance");
            Check(f.Seats.Count==1,"guard cannot remove newly seated part");
            Check(f.Seats.IsOccupied(f.Hole(4)),"guard refusal preserves new aperture assignment");
        }
        private static void RemovedSeat()
        {
            var f=new JumperLifecycleFixture();
            var pin=Pin("part");
            f.Seats.Seat(pin,f.Hole(4));
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Seats.Unseat(pin);
            RejectState(()=>guard.Validate(f.Context,0),"removed part seating invalidates captured clearance");
            Check(f.Seats.Count==0,"guard cannot reseat removed part");
            Check(!f.Seats.IsOccupied(f.Hole(4)),"removed aperture remains free");
        }
        private static void SameCountSeatMoved()
        {
            var f=new JumperLifecycleFixture();
            var pin=Pin("part");
            f.Seats.Seat(pin,f.Hole(4));
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Seats.Seat(pin,f.Hole(5));
            RejectState(()=>guard.Validate(f.Context,0),"same-count part movement invalidates captured clearance");
            Check(f.Seats.Count==1,"moved part retains exactly one seat");
            Check(f.Seats.IsOccupied(f.Hole(5)),"guard cannot restore old seating over independent movement");
        }
        private static void SameCountSeatIdentityChanged()
        {
            var f=new JumperLifecycleFixture();
            var old=Pin("old.part");
            f.Seats.Seat(old,f.Hole(4));
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Seats.Unseat(old);
            f.Seats.Seat(Pin("new.part"),f.Hole(4));
            RejectState(()=>guard.Validate(f.Context,0),"same-count same-hole part identity replacement invalidates capture");
            Check(f.Seats.Count==1,"guard cannot duplicate replaced seat");
            Check(f.Seats.IsOccupied(f.Hole(4)),"replacement part remains seated");
        }
        private static void EqualSeatMapAccepted()
        {
            var f=new JumperLifecycleFixture();
            f.Seats.Seat(Pin("part"),f.Hole(4));
            var guard=new JumperClearanceGuard(f.Context,0);
            guard.Validate(new JumperEditContext(f.Workspace,f.Seats.Clone()),0);
            Check(f.Seats.Count==1,"equal independent seating snapshot is accepted by value");
            Check(f.Current()!=null,"equal seating comparison cannot change source inventory");
        }
        private static void NullContexts()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>new JumperClearanceGuard(null,0),"capture needs live context");
            RejectArgument(()=>JumperClearanceGuard.Snapshot(null),"snapshot needs explicit workspace");
            var guard=new JumperClearanceGuard(f.Context,0);
            RejectState(()=>guard.Validate(null,0),"captured guard cannot validate missing context");
            Check(f.Workspace.Jumpers.Count==1,"null argument refusals cannot remove live source");
        }
        private static void DefinitionReplacement()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Board.SetDefinition(BreadboardDefinition.CreateStandard830());
            RejectState(()=>guard.Validate(f.Context,0),"equal-label but replaced definition invalidates capture");
            Check(f.Current().Start.Equals(f.Hole(0)),"definition refusal does not rewrite stable physical contact");
        }
        private static void AddedBoard()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            var extra=new BreadboardInstance(new BoardId("extra"),"extra",f.Board.Definition,new Placement(.3,0,0,0),f.Board.ElectricalProfile.Clone());
            f.Workspace.Add(extra);
            RejectState(()=>guard.Validate(f.Context,0),"new board inventory invalidates captured scene");
            Check(f.Workspace.Count==2,"guard cannot remove independently added board");
            Check(f.Current().Id==Id,"board inventory conflict cannot alter source wire");
        }
        private static void BoardNameIsNotGeometry()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            f.Board.Rename("renamed for diagnostics");
            guard.Validate(f.Context,0);
            Check(f.Board.Name=="renamed for diagnostics","display-only name change need not invalidate geometry clearance");
            Check(f.Current().Bends.Count==2,"rename acceptance does not rewrite controls");
        }
        private static void SnapshotRetainsMounts()
        {
            var f=new JumperLifecycleFixture();
            var owner=new ComponentInstanceId("mounted.part");
            f.Workspace.Mount(owner,f.Board.Id);
            var copy=JumperClearanceGuard.Snapshot(f.Workspace);
            Check(copy.Mounts[owner]==f.Board.Id,"clearance snapshot retains explicit board mount");
            copy.Unmount(owner);
            Check(f.Workspace.Mounts.ContainsKey(owner),"snapshot unmount cannot detach live part");
            Check(!copy.Mounts.ContainsKey(owner),"snapshot mount inventory independently mutable");
        }
        private static void SnapshotRetainsAllSeatsSeparately()
        {
            var f=new JumperLifecycleFixture();
            f.Seats.Seat(Pin("part"),f.Hole(4));
            var guard=new JumperClearanceGuard(f.Context,0);
            var seats=f.Seats.Clone();
            seats.Seat(Pin("other"),f.Hole(5));
            guard.Validate(f.Context,0);
            Check(f.Seats.Count==1,"changing unrelated cloned seat inventory cannot invalidate live capture");
            RejectState(()=>guard.Validate(new JumperEditContext(f.Workspace,seats),0),"changed clone passed as live authority is correctly refused");
        }
        private static void SnapshotBoardIsolation()
        {
            var f=new JumperLifecycleFixture();
            var copy=JumperClearanceGuard.Snapshot(f.Workspace);
            copy.Boards[0].SetPlacement(new Placement(.2,.1,0,.3));
            Check(f.Board.Placement.X==0&&f.Board.Placement.Y==0,"clearance snapshot frame mutation cannot move live board");
            Check(copy.Boards[0].Placement.RotationRadians==.3,"snapshot frame independently mutable");
            Check(ReferenceEquals(copy.Boards[0].Definition,f.Board.Definition),"immutable definition intentionally shared by snapshot");
            Same(copy.Jumpers[0],f.Current(),"snapshot board movement does not silently rebase copied local controls");
        }
        private static void SnapshotWireInventoryIsolation()
        {
            var f=new JumperLifecycleFixture();
            f.Peer();
            var copy=JumperClearanceGuard.Snapshot(f.Workspace);
            copy.RemoveJumper("fixture.peer");
            Check(f.Workspace.Jumpers.Count==2,"snapshot peer removal cannot mutate live inventory");
            f.Workspace.RemoveJumper(Id);
            Check(copy.Jumpers.Count==1&&copy.Jumpers[0].Id==Id,"live source removal cannot mutate snapshot inventory");
            Check(f.Current("fixture.peer")!=null,"live peer retained independently of snapshot");
        }
        private static void CaptureDoesNotMutate()
        {
            var f=new JumperLifecycleFixture();
            var wire=f.Current();
            var profile=f.Board.ElectricalProfile;
            var guard=new JumperClearanceGuard(f.Context,0);
            Check(ReferenceEquals(wire,f.Current()),"capture does not replace live wire object");
            Check(ReferenceEquals(profile,f.Board.ElectricalProfile),"capture does not replace live profile object");
            Check(f.Seats.Count==0,"capture cannot synthesize seats");
            guard.Validate(f.Context,0);
        }
        private static void DifferentSeatMapAcceptedIfEqual()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            guard.Validate(new JumperEditContext(f.Workspace,new BreadboardSeatMap()),0);
            Check(f.Seats.Count==0,"empty independent seat map is equal by value");
            var occupied=new BreadboardSeatMap();
            occupied.Seat(Pin("part"),f.Hole(4));
            RejectState(()=>guard.Validate(new JumperEditContext(f.Workspace,occupied),0),"different seat content cannot be hidden behind same workspace reference");
        }
        private static void CaptureAtNonzeroRevision()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,27);
            guard.Validate(f.Context,27);
            RejectState(()=>guard.Validate(f.Context,26),"earlier revision cannot consume newer clearance capture");
            RejectState(()=>guard.Validate(f.Context,28),"later revision cannot consume stale clearance capture");
            Check(f.Current().Bends[0].X==-.01,"revision refusals have no adoption side effect");
        }
        private static void RestoredValueAccepted()
        {
            var f=new JumperLifecycleFixture();
            var guard=new JumperClearanceGuard(f.Context,0);
            var original=f.Current().Clone();
            f.Workspace.ReplaceJumper(f.Moved());
            RejectState(()=>guard.Validate(f.Context,0),"changed value refused before restoration");
            f.Workspace.ReplaceJumper(original);
            guard.Validate(f.Context,0);
            Same(f.Current(),original,"value-equal wire restoration accepted without requiring original object identity");
        }
    }
}
