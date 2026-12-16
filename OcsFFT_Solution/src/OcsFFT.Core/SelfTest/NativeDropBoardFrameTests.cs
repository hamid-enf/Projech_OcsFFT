using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeDropBoardFrameTests
    {
        public static void Run()
        {
            RotatedBoard();
            RaisedBoard();
            ExplicitOtherBoard();
            NoDefaultBoardFallback();
            BoardMutationStale();
            ContactAltitude();
            PointerAltitudeNotSeatEvidence();
            SamePoseOnRotatedBoard();
        }
        private static LabProject Transformed(double z, double angle)
        {
            var source = Free();
            Board(source).SetPlacement(new Placement(.03, -.02, z, angle));
            return source;
        }
        private static void RotatedBoard()
        {
            var source = Transformed(0, .43);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            Is(draft, NativeDropOutcome.SeatOnBoard, "independently rotated native board frame");
            var next = Accept(draft, source).After();
            foreach(var c in draft.TerminalContacts)
                Check(next.BreadboardSeats.TryGet(c.Pin, out var hole) && hole.Equals(c.ProposedHole), "rotated board preserves actual terminal-to-aperture mapping");
            Check(next.Breadboards.TryGetMount(Owner, out var board) && board == Board(source).Id, "rotated native drop retains exact board ownership");
        }
        private static void RaisedBoard()
        {
            var source = Transformed(.04, 0);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            var f = PartLibrary.Resolve(source.Graph.Component(Owner), source.Values).Footprint;
            Near(draft.Destination.Value.Z, .04 + NativeSeatGeometry.BodyHeight(f, 2), "drop insertion height is relative to owning raised board");
            Check(Accept(draft, source).After().BreadboardSeats.ContainsOwner(Owner), "raised native board drop prepares actual contacts");
        }
        private static void ExplicitOtherBoard()
        {
            var source = Free();
            var extra = new BreadboardInstance(new BoardId("native.drop.target"), "Native target", Board(source).Definition,
                new Placement(-.22, -.18, .02, .3), BreadboardElectricalProfile.CreateGenericEstimate());
            source.Breadboards.Add(extra);
            var search = PlacementSearchFixture.Search(source, board: extra.Id);
            Check(search.Found, "authored independent board has compatible native destination");
            var draft = NativeDropDraft.Prepare(source, Owner, search.Plan().Placement);
            Check(draft.Board == extra.Id, "mouse drop over isolated second board identifies actual destination instance");
            Check(draft.TerminalContacts.All(c => c.ProposedHole.BoardId == extra.Id), "all proposed terminals retain selected second-board identity");
            var next = Accept(draft, source).After();
            Check(next.Breadboards.TryGetMount(Owner, out var board) && board == extra.Id, "authorized second-board mouse drop mounts only on reviewed board");
        }
        private static void NoDefaultBoardFallback()
        {
            var source = Free();
            Board(source).SetPlacement(new Placement(-.3, -.2, 0, 0));
            var pointer = new Placement(0, 0, .03, .3);
            var draft = NativeDropDraft.Prepare(source, Owner, pointer);
            Is(draft, NativeDropOutcome.FreeBench, "old main-board world position is now ordinary bench");
            Check(draft.Contacts.Count == 0 && draft.Board.IsEmpty, "drop does not invent contacts against default untransformed board geometry");
        }
        private static void BoardMutationStale()
        {
            var source = Free();
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            var pose = Board(source).Placement;
            pose.RotationRadians += .1;
            Board(source).SetPlacement(pose);
            Check(!draft.Matches(source), "board rotation after mouse-up review invalidates frozen native target geometry");
            Reject(() => Accept(draft, source), "board transform changes require new complete drop review");
            Near(Board(source).Placement.RotationRadians, pose.RotationRadians, "stale drop cannot restore previous board orientation");
        }
        private static void ContactAltitude()
        {
            var source = Transformed(.04, .43);
            var draft = NativeDropDraft.Prepare(source, Owner, Destination(source));
            var next = Accept(draft, source).After();
            var component = next.Graph.Component(Owner);
            var footprint = PartLibrary.Resolve(component, next.Values).Footprint;
            foreach(var contact in draft.TerminalContacts)
            {
                var lead = NativeLeadGeometry.Create(component, footprint, Pose(next), contact.Index, next.BreadboardSeats, next.Breadboards);
                Near(lead.Tip.Z, .04 + NativeLeadGeometry.SeatedTipHeight, "frozen raised-board drop and exterior tip altitude agree");
                Check(lead.Contact == NativeLeadContactDisplay.ActualSeat, "frozen raised-board drop renders actual saved terminal seat");
            }
        }
        private static void PointerAltitudeNotSeatEvidence()
        {
            var source = Free();
            var pointer = Destination(source);
            pointer.Z += .05;
            var draft = NativeDropDraft.Prepare(source, Owner, pointer);
            Check(draft.Prepared, "mouse drop may deliberately snap hover altitude into supported board seating");
            Check(Math.Abs(draft.Proposed.Z - draft.Destination.Value.Z) > .04, "review retains separate hover proposal and actual seated destination");
            Check(!NativePoseGeometry.Same(draft.Proposed, draft.Destination.Value), "drop snap is explicitly distinguishable from exact keyboard/rotation policy");
        }
        private static void SamePoseOnRotatedBoard()
        {
            var source = NativeKeyboardMotionTests.Centre(boardAngle: .43);
            var draft = NativeDropDraft.Prepare(source, Owner, Pose(source));
            Is(draft, NativeDropOutcome.NoChange, "no-travel release in noncardinal original board frame");
            Check(!draft.ChangesDocument && draft.Contacts.Count == 2, "rotated-board no-op preserves original complete contact evidence without re-planning");
            SameSeats(source, Accept(draft, source).After(), Owner);
        }
    }
}
