using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceDropBoardTests
    {
        public static void Run()
        {
            RotatedOriginalBoard();
            RaisedBoard();
            TransferBoard();
            ExplicitOverlapIdentity();
            OtherBoardIsNotFallback();
            BoardMotionStale();
            CanonicalAltitude();
            CanonicalHeading();
        }
        private static BreadboardInstance Extra(LabProject source, Placement pose)
        {
            var board = new BreadboardInstance(new BoardId("datum.target.board"), "Datum target board", Board(source).Definition,
                pose, BreadboardElectricalProfile.CreateGenericEstimate());
            source.Breadboards.Add(board);
            return board;
        }
        private static BreadboardContactLocation On(BreadboardInstance board, BreadboardContactLocation source)
        {
            return new BreadboardContactLocation(board.Id, source.StripId, source.Position, source.Kind);
        }
        private static void RotatedOriginalBoard()
        {
            var source = new LabProject();
            Board(source).SetPlacement(new Placement(.1, -.1, .02, .63));
            source = Reference(source, "datum.drag", 20, 2).After();
            var target = DatumTarget(source);
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, target);
            Check(draft.Hole.Equals(Hole(source, 22, 2)), "rotated world pointer resolves original board-local datum aperture");
            Check(NativePoseGeometry.Same(draft.Destination, target), "rotated datum destination preserves actual board frame");
            Near(draft.SnapDistance, 0, "rigidly transformed actual datum target remains exact");
        }
        private static void RaisedBoard()
        {
            var source = new LabProject();
            Board(source).SetPlacement(new Placement(0, 0, .04, 0));
            source = Reference(source, "datum.drag", 20, 2).After();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            Near(draft.Destination.Z, .04 + ReferenceMarkerPlacement.GlyphHeight, "datum drop glyph altitude follows raised board plane");
            Check(draft.Authorize(source).After().BreadboardSeats.ContainsOwner(DatumOwner), "raised-board datum candidate retains actual one-contact model");
        }
        private static void TransferBoard()
        {
            var source = Datum();
            var board = Extra(source, new Placement(.2, .1, .03, -.4));
            var hole = On(board, Hole(source, 22, 2));
            var target = ReferenceMarkerPlacement.AtHole(source.Breadboards, hole);
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, board.Id, target);
            Check(draft.Board == board.Id && draft.Hole.Equals(hole), "explicit datum rehome can target independently positioned board");
            var next = draft.Authorize(source).After();
            Check(Contact(next, DatumOwner).BoardId == board.Id, "explicit datum board transfer changes actual contact board identity");
            SameNets(source, next, DatumOwner);
            Check(next.Graph.Ground.Id == source.Graph.Ground.Id, "datum board transfer never creates a different logical reference domain");
        }
        private static void ExplicitOverlapIdentity()
        {
            var source = Datum();
            var board = Extra(source, Board(source).Placement);
            var hole = On(board, Hole(source, 22, 2));
            var target = ReferenceMarkerPlacement.AtHole(source.Breadboards, hole);
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, board.Id, target);
            Check(draft.Hole.BoardId == board.Id, "overlapping boards do not erase explicit chosen datum frame");
            Check(Contact(draft.Authorize(source).After(), DatumOwner).BoardId == board.Id, "authorized overlapping-board rehome does not fall back to main board");
        }
        private static void OtherBoardIsNotFallback()
        {
            var source = Datum();
            var board = Extra(source, new Placement(.3, .2, 0, 0));
            var target = ReferenceMarkerPlacement.AtHole(source.Breadboards, On(board, Hole(source, 22, 2)));
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, target), "pointer over another board cannot silently transfer datum without explicitly selecting that board");
            Check(Contact(source, DatumOwner).BoardId == Board(source).Id, "wrong-active-board refusal preserves original datum board");
        }
        private static void BoardMotionStale()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            var pose = Board(source).Placement;
            pose.X += .01;
            Board(source).SetPlacement(pose);
            Reject(() => draft.Authorize(source), "moving actual board after review invalidates frozen datum destination");
            Near(Board(source).Placement.X, pose.X, "stale datum review cannot restore older board transform");
        }
        private static void CanonicalAltitude()
        {
            var source = Datum();
            var pointer = DatumTarget(source);
            pointer.Z += .02;
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, pointer);
            Near(draft.Destination.Z, ReferenceMarkerPlacement.GlyphHeight, "datum drop canonicalizes glyph altitude from actual board, not render-only pointer hover");
            Near(draft.Proposed.Z, pointer.Z, "datum review retains unsnapped pointer altitude as separate evidence");
        }
        private static void CanonicalHeading()
        {
            var source = Datum();
            var pointer = DatumTarget(source);
            pointer.RotationRadians = .8;
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, pointer);
            Near(draft.Destination.RotationRadians, Board(source).Placement.RotationRadians, "datum glyph heading follows canonical chosen board orientation");
            SameNets(source, draft.Authorize(source).After(), DatumOwner);
        }
    }
}
