using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MeasurementOverlayBoundaryTests
    {
        public static void Run()
        {
            NullSource();
            MissingOwner();
            WrongDefinition();
            WrongNames();
            WrongElectricalType();
            TooManyPins();
            MissingPose();
            ActualSeatRefused();
            ActualMountRefused();
            WorkspaceLimits();
            InvalidCoordinates();
            InvalidDisplacement();
            InvalidTurns();
        }
        private static void NullSource()
        {
            Reject(() => MeasurementOverlayMotion.MoveTo(null, Probe, default(Placement)), "null overlay move source");
            Reject(() => MeasurementOverlayMotion.Nudge(null, Probe, 0, 0), "null overlay nudge source");
            Reject(() => MeasurementOverlayMotion.Rotate(null, Probe, 0), "null overlay rotation source");
        }
        private static void MissingOwner()
        {
            var source = Overlay();
            Reject(() => MeasurementOverlayMotion.Nudge(source, Other, .01, 0), "overlay move cannot substitute another selection");
            Check(source.Placements.TryGet(Probe, out _), "missing selection refusal preserves actual overlay pose");
        }
        private static void WrongDefinition()
        {
            var source = Overlay();
            source.Graph.Component(Probe).Definition = new ComponentDefinitionId("unknown.package");
            Check(!MeasurementOverlayMotion.Supports(source.Graph.Component(Probe)), "unknown electronic package cannot masquerade as measurement overlay");
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, .01, 0), "unknown package bypasses neither physical insertion nor history");
        }
        private static void WrongNames()
        {
            var source = Overlay();
            var tipNet=source.Graph.NetOf(PinId.Of(Probe,"tip"));
            var refNet=source.Graph.NetOf(PinId.Of(Probe,"ref"));
            source.Graph.Disconnect(PinId.Of(Probe,"tip"));
            source.Graph.Disconnect(PinId.Of(Probe,"ref"));
            source.Graph.SetPins(Probe, new[] {new PinDefinition("1", PinElectricalType.Passive, 1), new PinDefinition("2", PinElectricalType.Passive, 2)});
            source.Graph.Connect(PinId.Of(Probe,"1"),tipNet);
            source.Graph.Connect(PinId.Of(Probe,"2"),refNet);
            Check(!MeasurementOverlayMotion.Supports(source.Graph.Component(Probe)), "measurement definition with mismatched terminals is not accepted structurally");
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, .01, 0), "mismatched overlay named inventory");
        }
        private static void WrongElectricalType()
        {
            var source = Overlay();
            var tipNet=source.Graph.NetOf(PinId.Of(Probe,"tip"));
            var refNet=source.Graph.NetOf(PinId.Of(Probe,"ref"));
            source.Graph.Disconnect(PinId.Of(Probe,"tip"));
            source.Graph.Disconnect(PinId.Of(Probe,"ref"));
            source.Graph.SetPins(Probe, new[] {new PinDefinition("tip", PinElectricalType.Input, 1), new PinDefinition("ref", PinElectricalType.Passive, 2)});
            source.Graph.Connect(PinId.Of(Probe,"tip"),tipNet);
            source.Graph.Connect(PinId.Of(Probe,"ref"),refNet);
            Check(!MeasurementOverlayMotion.Supports(source.Graph.Component(Probe)), "passive overlay cannot become active-input fallback");
            Reject(() => MeasurementOverlayMotion.Rotate(source, Probe, .5), "wrong electrical terminal kind");
        }
        private static void TooManyPins()
        {
            var source = Overlay();
            source.Graph.SetPins(Probe, new[] {new PinDefinition("tip", PinElectricalType.Passive, 1), new PinDefinition("ref", PinElectricalType.Passive, 2), new PinDefinition("extra", PinElectricalType.Passive, 3)});
            Check(!MeasurementOverlayMotion.Supports(source.Graph.Component(Probe)), "third overlay terminal cannot be silently ignored");
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, .01, 0), "unexpected overlay terminal inventory");
        }
        private static void MissingPose()
        {
            var source = Overlay();
            source.Placements.Remove(Probe);
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, .01, 0), "missing overlay original pose");
            Check(!source.Placements.TryGet(Probe, out _), "overlay move never invents origin to repair missing pose");
        }
        private static void ActualSeatRefused()
        {
            var source = Overlay();
            source.BreadboardSeats.Seat(PinId.Of(Probe, "tip"), WorkbenchCommandFixture.Hole(source));
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, .01, 0), "overlay pose edit refuses actual physical seating rather than detaching it implicitly");
            Check(source.BreadboardSeats.ContainsOwner(Probe), "invalid overlay seating remains explicit in source after refusal");
        }
        private static void ActualMountRefused()
        {
            var source = Overlay();
            source.Breadboards.Mount(Probe, Board(source).Id);
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, .01, 0), "overlay edit cannot silently unmount a native package");
            Check(source.Breadboards.TryGetMount(Probe, out _), "invalid overlay mount retained for explicit source repair");
        }
        private static void WorkspaceLimits()
        {
            var source = Overlay();
            var exact = new Placement(.5, -.5, .5, 0);
            Check(MeasurementOverlayMotion.MoveTo(source, Probe, exact).ChangesDocument, "inclusive supported overlay workspace boundary");
            Reject(() => MeasurementOverlayMotion.MoveTo(source, Probe, new Placement(.50001, 0, 0, 0)), "overlay x beyond workspace");
            Reject(() => MeasurementOverlayMotion.MoveTo(source, Probe, new Placement(0, -.50001, 0, 0)), "overlay y beyond workspace");
            Reject(() => MeasurementOverlayMotion.MoveTo(source, Probe, new Placement(0, 0, .50001, 0)), "overlay z beyond workspace");
        }
        private static void InvalidCoordinates()
        {
            var source = Overlay();
            var pose = Pose(source, Probe);
            pose.X = double.NaN;
            Reject(() => MeasurementOverlayMotion.MoveTo(source, Probe, pose), "NaN overlay target x");
            pose = Pose(source, Probe);
            pose.RotationRadians = double.PositiveInfinity;
            Reject(() => MeasurementOverlayMotion.MoveTo(source, Probe, pose), "infinite overlay heading");
        }
        private static void InvalidDisplacement()
        {
            var source = Overlay();
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, double.NaN, 0), "NaN overlay nudge");
            Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, 0, double.NegativeInfinity), "infinite overlay nudge");
            Unchanged(source, () => Reject(() => MeasurementOverlayMotion.Nudge(source, Probe, 1, 0), "excessive overlay travel"), "all rejected overlay proposals retain source");
        }
        private static void InvalidTurns()
        {
            var source = Overlay();
            Reject(() => MeasurementOverlayMotion.Rotate(source, Probe, double.NaN), "NaN overlay turn");
            Reject(() => MeasurementOverlayMotion.Rotate(source, Probe, 3 * Math.PI), "overlay turn beyond one full revolution");
            Reject(() => MeasurementOverlayMotion.Rotate(source, Probe, -3 * Math.PI), "negative overlay turn beyond one full revolution");
        }
    }
}
