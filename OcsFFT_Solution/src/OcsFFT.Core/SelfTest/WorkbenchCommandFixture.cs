using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchCommandFixture
    {
        internal static readonly Provenance Evidence = new Provenance(SourceKind.UserDefined,
            "Authored unrun S21 workbench command regression witness");

        internal static LabProject Native(string definition = "resistor.metal-film")
        {
            var template = PartLibrary.Find(new ComponentDefinitionId(definition))
                ?? throw new ArgumentException("Fixture definition is missing.");
            return MixedBodyFixture.AddNative(new LabProject(), Owner,
                new Placement(.2, .1, .03, .3), template);
        }

        internal static PartValue Value(LabProject project, ComponentInstanceId? owner = null)
        {
            if(!project.Values.TryGet(owner ?? Owner, out var value))
                throw new ArgumentException("Fixture native value is missing.");
            return value;
        }

        internal static PartValue Resistor(double resistance)
        {
            return new PartValue(ParameterSpec.Exact("R", "ohm", resistance, Evidence));
        }

        internal static BreadboardContactLocation Hole(LabProject project, int strip = 0, int position = 0)
        {
            var board = Board(project);
            var actual = board.Definition.Strips.Where(s => s.Kind == BreadboardContactKind.TerminalStrip).Skip(strip).First();
            return new BreadboardContactLocation(board.Id, new NetId(actual.Id), position, actual.Kind);
        }

        internal static ProjectPublicationPlan Reference(LabProject source, string id = "reference.one",
            int strip = 0, int position = 0)
        {
            return WorkbenchTopologyCommands.PlaceReference(source,
                new ComponentInstanceId(id), id, Hole(source, strip, position));
        }

        internal static void SameNets(LabProject before, LabProject after, ComponentInstanceId owner)
        {
            foreach(var pin in before.Graph.Component(owner).Pins)
            {
                var id = PinId.Of(owner, pin.Name);
                Check(before.Graph.NetOf(id) == after.Graph.NetOf(id), "native command keeps named net: " + id);
            }
        }

        internal static void SameSeats(LabProject before, LabProject after, ComponentInstanceId owner)
        {
            foreach(var pin in before.Graph.Component(owner).Pins)
            {
                var id = PinId.Of(owner, pin.Name);
                bool a = before.BreadboardSeats.TryGet(id, out var old);
                bool b = after.BreadboardSeats.TryGet(id, out var current);
                Check(a == b && (!a || old.Equals(current)), "native command keeps actual seat: " + id);
            }
        }
    }
}
