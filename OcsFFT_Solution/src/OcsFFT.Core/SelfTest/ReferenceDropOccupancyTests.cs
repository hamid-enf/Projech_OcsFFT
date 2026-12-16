using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceDropOccupancyTests
    {
        public static void Run()
        {
            Supply();
            SupplyReturn();
            Generator();
            Scope();
            Jumper();
            OtherDatum();
            OwnAperture();
            RemoteInstrument();
            ChangedAfterReview();
            OccupiedNearestDoesNotSkip();
            DetachedObstacle();
        }
        private static void Occupied(Action<LabProject, BreadboardContactLocation> occupy, string detail)
        {
            var source = Datum();
            var hole = Hole(source, 22, 2);
            occupy(source, hole);
            string saved = source.ToJson();
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source)), detail + " blocks actual datum destination");
            Check(source.ToJson() == saved, detail + " refusal preserves full original document");
            Check(Contact(source, DatumOwner).Equals(Hole(source, 20, 2)), detail + " refusal never detaches original datum first");
        }
        private static void Supply()
        {
            Occupied((p, h) => p.DcSupply.Channel(1).Attach(true, h), "supply tip");
        }
        private static void SupplyReturn()
        {
            Occupied((p, h) => p.DcSupply.Channel(1).Attach(false, h), "supply return");
        }
        private static void Generator()
        {
            Occupied((p, h) => p.Generator.Channel(1).Attach(true, h), "generator signal tip");
        }
        private static void Scope()
        {
            Occupied((p, h) => p.Scope.Channel(1).Attach(false, h), "scope ground clip");
        }
        private static void Jumper()
        {
            Occupied((p, h) => p.Breadboards.AddJumper(BreadboardJumper.Estimated("datum.drop.guard", h,
                Hole(p, 25, 4), JumperRole.Signal, "#335577")), "breadboard jumper");
        }
        private static void OtherDatum()
        {
            var source = Datum();
            source = Reference(source, "datum.obstacle", 22, 2).After();
            string saved = source.ToJson();
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source)), "second datum cannot share exact physical aperture");
            Check(source.ToJson() == saved, "occupied datum refusal retains both logical reference domains");
            Check(source.Graph.Component(new ComponentInstanceId("datum.obstacle")) != null, "occupied destination refusal never removes obstacle reference");
        }
        private static void OwnAperture()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, Pose(source, DatumOwner));
            Check(!draft.ChangesDocument, "own actual contact is not a foreign occupancy obstacle");
            Check(draft.Hole.Equals(Contact(source, DatumOwner)), "own-aperture review retains exact original hole identity");
        }
        private static void RemoteInstrument()
        {
            var source = Datum();
            source.Scope.Channel(1).Attach(true, Hole(source, 45, 4));
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            Check(draft.ChangesDocument, "unrelated scope contact does not block free datum aperture");
            Check(draft.Authorize(source).After().Scope.Channel(1).Tip.Value.Equals(Hole(source, 45, 4)), "datum candidate preserves unrelated scope contact");
        }
        private static void ChangedAfterReview()
        {
            var source = Datum();
            var draft = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            source.Generator.Channel(1).Attach(true, draft.Hole);
            Reject(() => draft.Authorize(source), "new destination occupancy invalidates frozen datum review before publication");
            Check(source.Generator.Channel(1).Positive.HasValue
                && source.Generator.Channel(1).Positive.Value.Equals(draft.Hole),
                "stale refusal preserves newer generator positive terminal");
        }
        private static void OccupiedNearestDoesNotSkip()
        {
            var source = Datum();
            source.Scope.Channel(1).Attach(true, Hole(source, 22, 2));
            var proposed = DatumTarget(source);
            proposed.X += .0001;
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, proposed, 1), "nearest occupied aperture is not silently replaced with a different distant hole");
            Check(Contact(source, DatumOwner).Equals(Hole(source, 20, 2)), "occupied-nearest refusal preserves original datum identity");
        }
        private static void DetachedObstacle()
        {
            var source = Datum();
            source.Scope.Channel(1).Attach(true, Hole(source, 22, 2));
            Reject(() => ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source)), "first explicit datum review sees occupied probe aperture");
            source.Scope.Channel(1).Attach(true, null);
            var fresh = ReferenceMarkerDrop.Prepare(source, DatumOwner, Board(source).Id, DatumTarget(source));
            Check(fresh.ChangesDocument, "new review after explicit probe detachment can prepare free actual aperture");
            Check(!fresh.Authorize(source).After().Scope.Channel(1).Tip.HasValue, "fresh candidate retains deliberate probe detachment");
        }
    }
}
