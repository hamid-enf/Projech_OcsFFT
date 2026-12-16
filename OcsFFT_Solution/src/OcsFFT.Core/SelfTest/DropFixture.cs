using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DropFixture
    {
        internal static LabProject Free(string definition = "resistor.metal-film")
        {
            var source=Native(definition);
            // These movement tests exercise preservation of existing logical
            // wiring. First insertion of an unconnected terminal is covered by
            // NativeInsertionContractTests and legitimately creates a node.
            foreach(var pin in source.Graph.Component(Owner).Pins)
            {
                var id=PinId.Of(Owner,pin.Name);
                var net=new NetId("drop.fixture."+id.Value);
                source.Graph.AddNet(net,false);
                source.Graph.Connect(id,net);
            }
            return source;
        }
        internal static LabProject Seated(string definition = "resistor.metal-film") => NativeReviewFixture.Seated(definition);
        internal static Placement Pose(LabProject source, ComponentInstanceId? owner = null)
        {
            Check(source.Placements.TryGet(owner ?? Owner, out var pose), "drop fixture has explicit saved pose");
            return pose;
        }
        internal static PinId Pin(LabProject source, int index = 0, ComponentInstanceId? owner = null)
        {
            var id = owner ?? Owner;
            return PinId.Of(id, source.Graph.Component(id).Pins[index].Name);
        }
        internal static Placement Bench(LabProject source)
        {
            var pose = Pose(source);
            return new Placement(.23, .12, pose.Z, pose.RotationRadians);
        }
        internal static Placement Destination(LabProject source)
        {
            var search = PlacementSearchFixture.Search(source);
            Check(search.Found, "drop fixture has actual compatible native destination");
            return search.Plan().Placement;
        }
        internal static Placement Next(LabProject source)
        {
            return NativeKeyboardMotion.Prepare(source, Owner, .00254, 0).Accepted;
        }
        internal static Placement Shunt(LabProject source)
        {
            var component = source.Graph.Component(Owner);
            var f = PartLibrary.Resolve(component, source.Values).Footprint;
            var board = Board(source);
            var hole = Hole(source, 20, 0);
            var strip = board.Definition.FindStrip(hole.StripId.Value);
            double heading = Math.Atan2(strip.StepY, strip.StepX) + board.Placement.RotationRadians;
            var pose = NativeSeatGeometry.AtTerminal(board, f, component.Pins.Count, 0, hole, heading);
            var insertion = NativeProjectInsertion.Prepare(source, Owner, pose, true);
            Check(insertion.Ready && insertion.Plan.ShuntsComponent, "drop shunt fixture is a real complete intentional short candidate");
            return pose;
        }
        internal static LabProject Overlay(string owner = "probe1")
        {
            var source = new LabProject();
            var id = new ComponentInstanceId(owner);
            source.Graph.AddComponent(id, new ComponentDefinitionId(MeasurementOverlayMotion.Definition), "PR1");
            source.Graph.SetPins(id, new[] {
                new PinDefinition("tip", PinElectricalType.Passive, 1),
                new PinDefinition("ref", PinElectricalType.Passive, 2)
            });
            var signal = new NetId("overlay.signal");
            var ground = new NetId("overlay.return");
            source.Graph.AddNet(signal, false);
            source.Graph.AddNet(ground, true);
            source.Graph.Connect(PinId.Of(id, "tip"), signal);
            source.Graph.Connect(PinId.Of(id, "ref"), ground);
            source.Placements.Set(id, new Placement(.03, .02, .003, Math.PI / 2));
            return ProjectPhysicalEdits.Copy(source);
        }
        internal static readonly ComponentInstanceId Probe = new ComponentInstanceId("probe1");
        internal static LabProject Datum()
        {
            return Reference(new LabProject(), "datum.drag", 20, 2).After();
        }
        internal static readonly ComponentInstanceId DatumOwner = new ComponentInstanceId("datum.drag");
        internal static Placement DatumTarget(LabProject source, int strip = 22, int position = 2)
        {
            return ReferenceMarkerPlacement.AtHole(source.Breadboards, Hole(source, strip, position));
        }
        internal static BreadboardContactLocation Contact(LabProject source, ComponentInstanceId owner, int index = 0)
        {
            Check(source.BreadboardSeats.TryGet(Pin(source, index, owner), out var hole), "drop fixture has selected actual terminal contact");
            return hole;
        }
        internal static void Is(NativeDropDraft draft, NativeDropOutcome outcome, string detail)
        {
            Check(draft.Outcome == outcome, detail + " typed outcome");
            Check(draft.RequiresShuntConfirmation == (outcome == NativeDropOutcome.IntentionalShuntReview), detail + " exact consent requirement");
        }
        internal static void Unchanged(LabProject source, Action action, string detail)
        {
            string saved = source.ToJson();
            action();
            Check(source.ToJson() == saved, detail);
        }
        internal static ProjectPublicationPlan Accept(NativeDropDraft draft, LabProject source)
        {
            return draft.Authorize(source, NativeDropDecision.AcceptOrdinaryDrop);
        }
    }
}
