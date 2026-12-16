using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MeasurementOverlayMotionTests
    {
        public static void Run()
        {
            ExplicitOverlay();
            Move();
            Nudge();
            ReverseNudge();
            Rotate();
            WholeTurn();
            NoChange();
            OnlyPlacementSection();
            NamedProbeWiring();
            NoActualSeat();
            CopyIsolation();
            DottedOwner();
        }
        private static void ExplicitOverlay()
        {
            var source = Overlay();
            Check(MeasurementOverlayMotion.Supports(source.Graph.Component(Probe)), "explicit passive measurement overlay is recognized structurally");
            Check(!MeasurementOverlayMotion.Supports(null), "absent component is not an overlay");
            Check(!MeasurementOverlayMotion.Supports(Free().Graph.Component(Owner)), "native electronic part is not a generic overlay");
            Check(!MeasurementOverlayMotion.Supports(Datum().Graph.Component(DatumOwner)), "voltage datum is not passive probe overlay");
        }
        private static void Move()
        {
            var source = Overlay();
            var target = new Placement(.08, -.02, .004, .3);
            var plan = MeasurementOverlayMotion.MoveTo(source, Probe, target);
            Check(plan.ChangesDocument, "changed overlay pose produces real document delta");
            Check(NativePoseGeometry.Same(Pose(plan.After(), Probe), target), "overlay motion preserves exact requested pose without native snapping");
            PublicationFixture.Equal(plan.Before(), source, "overlay before snapshot retains full authoritative document");
            Check(plan.MatchesBefore(source), "overlay plan retains expected-before guard");
        }
        private static void Nudge()
        {
            var source = Overlay();
            var pose = Pose(source, Probe);
            var next = MeasurementOverlayMotion.Nudge(source, Probe, .00254, -.001).After();
            Near(Pose(next, Probe).X, pose.X + .00254, "overlay nudge exact world x");
            Near(Pose(next, Probe).Y, pose.Y - .001, "overlay nudge exact world y");
            Near(Pose(next, Probe).Z, pose.Z, "overlay nudge never invents board insertion altitude");
            Near(Pose(next, Probe).RotationRadians, pose.RotationRadians, "overlay nudge preserves heading");
        }
        private static void ReverseNudge()
        {
            var source = Overlay();
            var forward = MeasurementOverlayMotion.Nudge(source, Probe, .003, .004).After();
            var reverse = MeasurementOverlayMotion.Nudge(forward, Probe, -.003, -.004).After();
            Check(NativePoseGeometry.Same(Pose(source, Probe), Pose(reverse, Probe)), "opposite overlay nudges restore exact original physical glyph pose");
            SameNets(source, reverse, Probe);
        }
        private static void Rotate()
        {
            var source = Overlay();
            var original = Pose(source, Probe);
            var next = MeasurementOverlayMotion.Rotate(source, Probe, -.4).After();
            var pose = Pose(next, Probe);
            Near(pose.X, original.X, "overlay rotation preserves centre x");
            Near(pose.Y, original.Y, "overlay rotation preserves centre y");
            Near(pose.Z, original.Z, "overlay rotation preserves glyph altitude");
            Near(pose.RotationRadians, original.RotationRadians - .4, "overlay rotation changes requested heading only");
        }
        private static void WholeTurn()
        {
            var source = Overlay();
            foreach(double angle in new[] {0.0, 2 * Math.PI, -2 * Math.PI})
            {
                var plan = MeasurementOverlayMotion.Rotate(source, Probe, angle);
                Check(!plan.ChangesDocument, "full overlay turn remains no-op history candidate");
                PublicationFixture.Equal(plan.After(), source, "full overlay turn retains document identity");
            }
        }
        private static void NoChange()
        {
            var source = Overlay();
            var plan = MeasurementOverlayMotion.MoveTo(source, Probe, Pose(source, Probe));
            Check(!plan.ChangesDocument, "same overlay pose is explicit no-op");
            Check(plan.BeforeFingerprint == plan.AfterFingerprint, "same overlay pose cannot hide serialized side effects");
            Unchanged(source, () => MeasurementOverlayMotion.Nudge(source, Probe, .01, 0), "private overlay preparation cannot move authoritative glyph");
        }
        private static void OnlyPlacementSection()
        {
            var source = Overlay();
            var plan = MeasurementOverlayMotion.Nudge(source, Probe, .01, 0);
            plan.InspectChanges().RequireOnlySections(new[] {"placements"});
            Check(!plan.InspectChanges().LogicalGraphRecordsChanged, "moving overlay ink cannot change circuit graph records");
            Check(plan.InspectChanges().ChangedValueRecords.Count == 0, "moving overlay ink cannot change configured probe loading model values");
        }
        private static void NamedProbeWiring()
        {
            var source = Overlay();
            var next = MeasurementOverlayMotion.Nudge(source, Probe, .01, 0).After();
            SameNets(source, next, Probe);
            Check(next.Graph.Ground.Id == source.Graph.Ground.Id, "overlay movement preserves return reference identity");
            Check(next.Graph.Component(Probe).Pins.Count == 2, "overlay movement never adds native adapter contacts");
            Check(next.Graph.Component(Probe).Definition.Value == MeasurementOverlayMotion.Definition, "overlay movement retains measurement definition");
        }
        private static void NoActualSeat()
        {
            var source = Overlay();
            var next = MeasurementOverlayMotion.MoveTo(source, Probe, new Placement(0, 0, .003, 0)).After();
            Check(!next.BreadboardSeats.ContainsOwner(Probe), "over-board glyph movement cannot create physical package seats");
            Check(!next.Breadboards.TryGetMount(Probe, out _), "over-board overlay movement cannot fabricate package mount");
            Check(next.PhysicalParts.Count == 0, "overlay movement cannot create retained assembly");
        }
        private static void CopyIsolation()
        {
            var source = Overlay();
            var plan = MeasurementOverlayMotion.Nudge(source, Probe, .01, 0);
            var copy = plan.After();
            copy.Placements.Remove(Probe);
            Check(plan.After().Placements.TryGet(Probe, out _), "overlay after accessor is detached from private publication candidate");
            var before = plan.Before();
            before.Graph.Disconnect(PinId.Of(Probe, "tip"));
            SameNets(source, plan.Before(), Probe);
        }
        private static void DottedOwner()
        {
            var source = Overlay("measurement.custom.owner");
            var id = new ComponentInstanceId("measurement.custom.owner");
            var next = MeasurementOverlayMotion.Nudge(source, id, .01, 0).After();
            Check(next.Placements.TryGet(id, out _), "explicit overlay motion supports reversible dotted owner identity");
            SameNets(source, next, id);
        }
    }
}
