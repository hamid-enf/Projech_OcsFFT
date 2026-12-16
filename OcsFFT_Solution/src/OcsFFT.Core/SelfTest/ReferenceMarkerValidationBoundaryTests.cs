using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceMarkerValidationBoundaryTests
    {
        public static void Run()
        {
            WrongBoardContact();
            MissingMaps();
            WrongOwner();
            ExactToleranceBoundary();
            MissingPhysicalAperture();
            SingleContactCannotBecomePackage();
            HeadingIsCosmetic();
            SeparateBoardHeight();
            RefusedNudgeRetainsMarker();
            MalformedMarkerCannotMove();
        }
        private static readonly ComponentInstanceId Datum = new ComponentInstanceId("reference.one");
        private static LabProject Source() => Reference(new LabProject()).After();
        private static string Failure(LabProject source)
        {
            return ReferenceMarkerPlacement.Failure(source.Graph.Component(Datum), source.Placements,
                source.Breadboards, source.BreadboardSeats.Seats.Single());
        }
        private static void WrongBoardContact()
        {
            var source = Source();
            var original = source.BreadboardSeats.Seats.Single();
            source.BreadboardSeats.RemoveComponent(Datum);
            source.BreadboardSeats.Seat(original.Pin, new BreadboardContactLocation(new BoardId("board.absent"),
                original.Location.StripId, original.Location.Position, original.Location.Kind));
            Check(Failure(source) != null, "datum validator refuses missing actual board rather than exempting all marker geometry");
        }
        private static void MissingMaps()
        {
            var source = Source();
            var marker = source.Graph.Component(Datum);
            var seat = source.BreadboardSeats.Seats.Single();
            Check(ReferenceMarkerPlacement.Failure(marker, null, source.Breadboards, seat) != null, "datum validator requires saved placement map");
            Check(ReferenceMarkerPlacement.Failure(marker, source.Placements, null, seat) != null, "datum validator requires actual board map");
        }
        private static void WrongOwner()
        {
            var source = Source();
            var native = Native();
            var seat = source.BreadboardSeats.Seats.Single();
            Check(ReferenceMarkerPlacement.Failure(native.Graph.Component(Owner), source.Placements, source.Breadboards, seat) != null, "ordinary component cannot inherit single-contact datum exemption");
            Check(ReferenceMarkerPlacement.Failure(null, source.Placements, source.Breadboards, seat) != null, "missing graph owner cannot inherit marker validation");
        }
        private static void ExactToleranceBoundary()
        {
            var source = Source();
            source.Placements.TryGet(Datum, out var pose);
            pose.X += ReferenceMarkerPlacement.PositionTolerance * .25;
            source.Placements.Set(Datum, pose);
            Check(Failure(source) == null, "datum geometry permits tiny represented-coordinate roundoff");
            pose.X += ReferenceMarkerPlacement.PositionTolerance * 4;
            source.Placements.Set(Datum, pose);
            Check(Failure(source) != null, "datum tolerance is not widened to accept visibly wrong aperture alignment");
        }
        private static void MissingPhysicalAperture()
        {
            var source = Source();
            var seat = source.BreadboardSeats.Seats.Single();
            source.BreadboardSeats.RemoveComponent(Datum);
            source.BreadboardSeats.Seat(seat.Pin, new BreadboardContactLocation(seat.Location.BoardId,
                seat.Location.StripId, 10000, seat.Location.Kind));
            Check(Failure(source) != null, "single datum still requires an in-range physical aperture");
        }
        private static void SingleContactCannotBecomePackage()
        {
            var source = Source();
            var marker = source.Graph.Component(Datum);
            marker.Pins.Add(new PinDefinition("extra", PinElectricalType.Passive, 2));
            Check(Failure(source) != null, "marker definition alone cannot waive terminal-inventory checks");
            Check(!LabProject.FromJson(source.ToJson()).Ok, "forged multi-terminal marker remains invalid persisted content");
        }
        private static void HeadingIsCosmetic()
        {
            var source = Source();
            source.Placements.TryGet(Datum, out var pose);
            pose.RotationRadians += .7;
            source.Placements.Set(Datum, pose);
            Check(Failure(source) == null, "one-contact glyph heading does not invent a second physical terminal");
            Check(LabProject.FromJson(source.ToJson()).Ok, "finite rotated glyph above same aperture remains valid");
        }
        private static void SeparateBoardHeight()
        {
            var source = new LabProject();
            Board(source).SetPlacement(new Placement(.02, .01, .017, -.3));
            source = Reference(source).After();
            Check(Failure(source) == null, "datum position uses actual raised board frame");
            source.Placements.TryGet(Datum, out var pose);
            pose.Z = ReferenceMarkerPlacement.GlyphHeight;
            source.Placements.Set(Datum, pose);
            Check(Failure(source) != null, "world-floor glyph cannot masquerade as raised-board contact");
        }
        private static void RefusedNudgeRetainsMarker()
        {
            var source = Source();
            string saved = source.ToJson();
            Reject(() => ReferenceMarkerMotion.Nudge(source, Datum, 1, 0), "out-of-budget datum nudge is refused");
            Check(source.ToJson() == saved, "refused datum nudge preserves root and actual contact");
        }
        private static void MalformedMarkerCannotMove()
        {
            var source = Source();
            source.Placements.Remove(Datum);
            Reject(() => ReferenceMarkerMotion.MoveTo(source, Datum, Hole(source, 2)), "datum relocation cannot repair invalid before document silently");
            Check(!source.Placements.TryGet(Datum, out _), "invalid-before refusal does not invent a missing glyph pose");
        }
    }
}
