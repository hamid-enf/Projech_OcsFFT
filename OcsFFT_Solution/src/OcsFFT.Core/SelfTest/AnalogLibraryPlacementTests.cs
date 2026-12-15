using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class AnalogLibraryPlacementTests
    {
        public static void Run()
        {
            var catalog = new AnalogCatalog();
            UniqueReferences(catalog);
            DirectRetainedPlacement(catalog);
            RepeatedPlacement(catalog);
            PlacementDoesNotAlias(catalog);
            Persistence(catalog);
            ConfiguredConstruction(catalog);
            Refusals(catalog);
        }

        private static AnalogCatalogEntry Pick(AnalogCatalog catalog, string subgroup)
        {
            return catalog.Entries.First(entry => entry.IsPhysical && entry.Subgroup == subgroup);
        }

        private static void UniqueReferences(AnalogCatalog catalog)
        {
            var project = new LabProject();
            SelfTestHost.Check(AnalogLibraryPlacement.NextReference(project, "Q") == "Q1", "empty circuit starts with normal Q1 reference");
            var row = Pick(catalog, "Bipolar / NPN");
            var first = AnalogLibraryPlacement.Prepare(project, row, default(BoardId), false);
            SelfTestHost.Check(first.Reference == "Q1", "transistor placement uses its family reference prefix");
            SelfTestHost.Check(first.Owner.Value == "q1", "component identity follows actual chosen reference");
            SelfTestHost.Check(AnalogLibraryPlacement.NextReference(first.Project, "Q") == "Q2", "next reference checks existing components");
            SelfTestHost.Check(AnalogLibraryPlacement.NextReference(first.Project, "R") == "R1", "unrelated reference families remain independent");
            var regulator = Pick(catalog, "Linear regulators");
            var second = AnalogLibraryPlacement.Prepare(first.Project, regulator, default(BoardId), false);
            SelfTestHost.Check(second.Reference == "U1", "regulator receives an ordinary IC reference");
            SelfTestHost.Check(second.Project.Graph.Component(first.Owner) != null, "placing a regulator preserves the earlier transistor");
        }

        private static void DirectRetainedPlacement(AnalogCatalog catalog)
        {
            string[] representativeGroups =
            {
                "Bipolar / NPN",
                "Bipolar / PNP",
                "MOSFET / N-channel",
                "MOSFET / P-channel",
                "IGBT",
                "Linear regulators",
                "Switching regulators",
                "Operational amplifiers",
                "Instrumentation amplifiers",
                "Comparators",
                "Mechanical switches",
                "Relays",
                "Transformers",
                "Thermistors",
                "Hall sensors",
                "Fuses",
                "SCR",
                "TRIAC",
                "Optical couplers"
            };
            foreach (string group in representativeGroups)
            {
                var row = Pick(catalog, group);
                var before = new LabProject();
                string original = before.ToJson();
                var result = AnalogLibraryPlacement.Prepare(before, row, default(BoardId), false);
                SelfTestHost.Check(before.ToJson() == original, "placement planning does not mutate caller document: " + group);
                SelfTestHost.Check(result.Project.Graph.ComponentCount == 1, "one library action inserts one component: " + group);
                SelfTestHost.Check(result.Project.PhysicalParts.Count == 1, "physical construction is retained on main project: " + group);
                SelfTestHost.Check(!result.Seated, "no-board placement does not invent breadboard contacts: " + group);
                SelfTestHost.Check(result.Project.BreadboardSeats.Seats.Count == 0, "bench placement does not invent seating data");
                SelfTestHost.Check(result.Project.Placements.TryGet(result.Owner, out var pose), "selected construction has an actual visible body pose");
                SelfTestHost.Check(Math.Abs(pose.X) < .5 && Math.Abs(pose.Y) < .5, "initial bench pose remains inside supported workspace");
                var part = result.Project.PhysicalParts.Require(result.Owner);
                var component = result.Project.Graph.Component(result.Owner);
                SelfTestHost.Check(component.Definition == row.PhysicalPart.Definition, "placed graph uses the selected physical definition");
                SelfTestHost.Check(part.CatalogId == row.PhysicalPart.CatalogId, "placement does not substitute a similarly named model");
                SelfTestHost.Check(part.Pins.SequenceEqual(row.PinNames), "all external terminals survive direct library placement");
                SelfTestHost.Check(result.Project.Values.Count == 0, "retained law has no fake legacy scalar value");
                foreach (string pin in part.Pins)
                    SelfTestHost.Check(result.Project.Graph.NetOf(PinId.Of(result.Owner, pin)).IsEmpty,
                        "direct bench placement adds no hidden ground or automatic circuit edge");
                SelfTestHost.Check(result.Notice.Contains("named terminals", StringComparison.Ordinal), "bench fallback explains how to wire the actual package");
            }
        }

        private static void RepeatedPlacement(AnalogCatalog catalog)
        {
            var row = Pick(catalog, "MOSFET / N-channel");
            var project = new LabProject();
            var first = AnalogLibraryPlacement.Prepare(project, row, default(BoardId), false);
            var second = AnalogLibraryPlacement.Prepare(first.Project, row, default(BoardId), false);
            SelfTestHost.Check(first.Owner != second.Owner, "repeated placement has independent component identities");
            SelfTestHost.Check(second.Project.Graph.ComponentCount == 2, "repeated placement retains both components");
            first.Project.Placements.TryGet(first.Owner, out var a);
            second.Project.Placements.TryGet(second.Owner, out var b);
            SelfTestHost.Check(a.X != b.X || a.Y != b.Y, "successive components do not occupy the identical bench pose");
            SelfTestHost.Check(second.Project.PhysicalParts.Require(first.Owner).CatalogId == row.PhysicalPart.CatalogId,
                "placing another instance does not change the first model");
            SelfTestHost.Check(first.Project.Graph.ComponentCount == 1, "preparing the second transaction leaves the first snapshot unchanged");
        }

        private static void PlacementDoesNotAlias(AnalogCatalog catalog)
        {
            var npn = Pick(catalog, "Bipolar / NPN");
            var pnp = Pick(catalog, "Bipolar / PNP");
            var first = AnalogLibraryPlacement.Prepare(new LabProject(), npn, default(BoardId), false);
            var second = AnalogLibraryPlacement.Prepare(first.Project, pnp, default(BoardId), false);
            var actualNpn = second.Project.PhysicalParts.Require(first.Owner).Construction().Analog;
            var actualPnp = second.Project.PhysicalParts.Require(second.Owner).Construction().Analog;
            SelfTestHost.Check(actualNpn.Family == AssemblyAnalogFamily.Npn, "NPN selection retains its actual polarity");
            SelfTestHost.Check(actualPnp.Family == AssemblyAnalogFamily.Pnp, "PNP selection retains its actual polarity");
            SelfTestHost.Check(actualNpn.Semiconductor.Model.Polarity != actualPnp.Semiconductor.Model.Polarity,
                "search taxonomy never turns related transistor families into one electrical model");
        }

        private static void Persistence(AnalogCatalog catalog)
        {
            var row = Pick(catalog, "Linear regulators");
            var placement = AnalogLibraryPlacement.Prepare(new LabProject(), row, default(BoardId), false);
            string json = placement.Project.ToJson();
            var loaded = LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok, "direct library placement saves through the existing project format", loaded.Detail);
            if (!loaded.Ok)
                return;
            var retained = loaded.Project.PhysicalParts.Require(placement.Owner);
            SelfTestHost.Check(retained.Definition == row.PhysicalPart.Definition, "saved library instance retains selected definition");
            SelfTestHost.Check(retained.Pins.SequenceEqual(row.PinNames), "saved library instance retains named terminals");
            SelfTestHost.Check(loaded.Project.Graph.Component(placement.Owner).Reference == placement.Reference,
                "saved library instance retains normal reference designator");
            SelfTestHost.Check(loaded.Project.Values.Count == 0, "saved retained instance does not acquire a nominal scalar placeholder");
        }

        private static void ConfiguredConstruction(AnalogCatalog catalog)
        {
            var row = catalog.Entries.First(entry => entry.IsPhysical && entry.PhysicalPart.Construction().Analog?.LinearPass != null);
            var original = row.PhysicalPart.Construction();
            var configured = row.PhysicalPart.WithConstruction(original);
            var result = AnalogLibraryPlacement.Prepare(new LabProject(), row, default(BoardId), false, configured);
            SelfTestHost.Check(result.Project.PhysicalParts.Require(result.Owner).CatalogId == configured.CatalogId,
                "optional existing editor can return a complete configured physical record");
            SelfTestHost.Check(row.PhysicalPart.Construction().Analog.LinearPass.Id == original.Analog.LinearPass.Id,
                "advanced editing path does not mutate the shared catalog row");
        }

        private static void Refusals(AnalogCatalog catalog)
        {
            var row = Pick(catalog, "Linear regulators");
            var native = catalog.Entries.First(entry => !entry.IsPhysical);
            SelfTestHost.CheckThrows<ArgumentNullException>(
                () => AnalogLibraryPlacement.Prepare(null, row, default(BoardId)),
                "null project cannot produce a placement transaction");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => AnalogLibraryPlacement.Prepare(new LabProject(), null, default(BoardId)),
                "empty selection cannot place a fallback component");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => AnalogLibraryPlacement.Prepare(new LabProject(), native, default(BoardId)),
                "native components must use their existing insertion path");
            SelfTestHost.CheckThrows<ArgumentException>(
                () => AnalogLibraryPlacement.NextReference(new LabProject(), ""),
                "empty reference prefix is not silently invented");
        }
    }
}
