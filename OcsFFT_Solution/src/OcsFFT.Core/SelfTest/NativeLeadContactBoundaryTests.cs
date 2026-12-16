using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeLeadContactBoundaryTests
    {
        public static void Run()
        {
            LegacyOptIn();
            LegacyNeverCreatesSeats();
            RaisedLegacy();
            FreeLegacy();
            InvalidSavedOverridesLegacy();
            DifferentBoardIdentity();
            MissingBoard();
            RaisedBoard();
            RotatedBoard();
            AllPotentiometerLeads();
            SeatedPathLength();
            CorruptSeatPosition();
        }
        private static LabProject LegacySource()
        {
            var source = NativeReviewFixture.Seated();
            source.BreadboardSeats.RemoveComponent(Owner);
            source.Breadboards.Unmount(Owner);
            return source;
        }
        private static void LegacyOptIn()
        {
            var source = LegacySource();
            var net = new NetId("bb.legacy.visual");
            var ordinary = Lead(source, legacy: false, net: net);
            var legacy = Lead(source, legacy: true, net: net);
            Check(ordinary.Contact == NativeLeadContactDisplay.Free, "legacy bb.* assignment alone cannot force legacy rendering without explicit opt-in");
            Check(legacy.Contact == NativeLeadContactDisplay.LegacyIdeal, "explicit legacy preview remains supported at valid board altitude");
            Check(!legacy.Seat.HasValue, "legacy visual is not actual-seat evidence");
            Check(legacy.Notice.Contains("no actual"), "legacy display states that no physical seat is certified");
        }
        private static void LegacyNeverCreatesSeats()
        {
            var source = LegacySource();
            string saved = source.ToJson();
            var lead = Lead(source, legacy: true, net: new NetId("bb.legacy.visual"));
            Check(lead.Contact == NativeLeadContactDisplay.LegacyIdeal, "fixture exercises legacy branch");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "legacy display never materializes physical contacts");
            Check(source.ToJson() == saved, "legacy lead geometry does not edit named wiring or mount inventory");
            Check(!source.Breadboards.TryGetMount(Owner, out _), "legacy display does not invent component mount");
        }
        private static void RaisedLegacy()
        {
            var source = LegacySource();
            var pose = Pose(source);
            pose.Z += .04;
            var lead = Lead(source, pose, legacy: true, net: new NetId("bb.legacy.visual"));
            Check(lead.Contact == NativeLeadContactDisplay.Free, "legacy net does not stretch a raised package to world board plane");
            var ordinary = Lead(source, pose);
            Near(lead.Tip.Z, ordinary.Tip.Z, "raised legacy body has ordinary package-relative tip");
            Near(lead.Length, ordinary.Length, "raised legacy body has ordinary finite free metal length");
        }
        private static void FreeLegacy()
        {
            var source = Native();
            var lead = Lead(source, legacy: true, net: new NetId("bb.remote.visual"));
            Check(lead.Contact == NativeLeadContactDisplay.Free, "off-board bb.* package is not rendered inserted into main board");
            Check(!lead.Seat.HasValue, "off-board visual cannot borrow main board aperture");
            Check(lead.Length < .05, "off-board lead stays local rather than spanning arbitrary bench altitude");
        }
        private static void InvalidSavedOverridesLegacy()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.X += .0001;
            var lead = Lead(source, pose, legacy: true, net: new NetId("bb.legacy.visual"));
            Check(lead.Contact == NativeLeadContactDisplay.InvalidSavedSeat, "misaligned actual contact cannot fall through to misleading legacy ideal display");
            Check(!lead.Seat.HasValue, "invalid saved-seat visual has no certified actual aperture");
            Check(lead.Notice.Contains("not claimed"), "invalid saved-seat display explains non-contact status");
        }
        private static void DifferentBoardIdentity()
        {
            var source = NativeReviewFixture.Seated();
            var old = Contact(source);
            var other = new BreadboardInstance(new BoardId("lead.other"), "Other lead board", Board(source).Definition,
                Board(source).Placement, BreadboardElectricalProfile.CreateGenericEstimate());
            source.Breadboards.Add(other);
            var map = new BreadboardSeatMap();
            var sameCoordinates = new BreadboardContactLocation(other.Id, old.StripId, old.Position, old.Kind);
            map.Seat(Pin(source), sameCoordinates);
            var lead = Lead(source, seats: map);
            Check(lead.Contact == NativeLeadContactDisplay.ActualSeat, "display resolves saved actual seat against its own board even when boards overlap");
            Check(lead.Seat.Value.BoardId == other.Id, "identical hole world coordinates do not erase saved board identity");
        }
        private static void MissingBoard()
        {
            var source = NativeReviewFixture.Seated();
            var old = Contact(source);
            var map = new BreadboardSeatMap();
            map.Seat(Pin(source), new BreadboardContactLocation(new BoardId("missing.lead.board"), old.StripId, old.Position, old.Kind));
            var lead = Lead(source, seats: map);
            Check(lead.Contact == NativeLeadContactDisplay.InvalidSavedSeat, "missing owning board cannot borrow main board copper display");
            Check(!lead.Seat.HasValue, "unknown board never yields certified saved aperture");
        }
        private static void RaisedBoard()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            var board = Board(source);
            var old = board.Placement;
            board.SetPlacement(new Placement(old.X, old.Y, .05, old.RotationRadians));
            pose.Z += .05;
            var lead = Lead(source, pose);
            Check(lead.Contact == NativeLeadContactDisplay.ActualSeat, "actual lead follows raised owning board and raised component together");
            Near(lead.Tip.Z, .05 + NativeLeadGeometry.SeatedTipHeight, "actual tip uses owning board z rather than fixed global z");
            var stale = Lead(source);
            Check(stale.Contact == NativeLeadContactDisplay.InvalidSavedSeat, "moving board without body does not fake retained insertion altitude");
        }
        private static void RotatedBoard()
        {
            var source = NativeKeyboardMotionTests.Centre(boardAngle: .43);
            var lead = Lead(source);
            Check(lead.Contact == NativeLeadContactDisplay.ActualSeat, "noncardinal board transform retains actual lead-seat display");
            var expected = NativeSeatGeometry.HoleCentre(Board(source), Contact(source));
            Near(lead.Tip.X, expected.X, "rotated board actual tip world x");
            Near(lead.Tip.Y, expected.Y, "rotated board actual tip world y");
        }
        private static void AllPotentiometerLeads()
        {
            var source = Seated("potentiometer.rotary.educational");
            for(int index = 0; index < 3; index++)
            {
                var lead = Lead(source, index: index);
                Check(lead.Contact == NativeLeadContactDisplay.ActualSeat, "every pot terminal has actual compatible lead display");
                Check(lead.Seat.Value.Equals(Contact(source, index)), "pot lead display preserves complete named terminal order");
                Check(lead.Pin == Pin(source, index), "pot lead pick maps to exact named terminal");
            }
        }
        private static void SeatedPathLength()
        {
            var source = NativeReviewFixture.Seated();
            var lead = Lead(source);
            double length = 0;
            for(int i = 1; i < lead.Path.Count; i++)
            {
                var a = lead.Path[i - 1];
                var b = lead.Path[i];
                double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
                length += Math.Sqrt(x * x + y * y + z * z);
            }
            Near(lead.Length, length, "lead length is sum of exterior path segments");
            Check(lead.Path.All(p => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z)), "all seated metal path vertices finite");
        }
        private static void CorruptSeatPosition()
        {
            var source = NativeReviewFixture.Seated();
            var hole = Contact(source);
            var seats = new BreadboardSeatMap();
            seats.Seat(Pin(source), new BreadboardContactLocation(hole.BoardId, hole.StripId, 999, hole.Kind));
            var lead = Lead(source, seats: seats);
            Check(lead.Contact == NativeLeadContactDisplay.InvalidSavedSeat, "nonexistent stored hole position does not produce actual-seat glyph");
            Check(!lead.Seat.HasValue, "bad contact position cannot escape into displayed seat identity");
        }
    }
}
