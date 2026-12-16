using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.ExteriorMeshFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PackageExteriorCatalogTests
    {
        public static void Run()
        {
            CapacitorInventory();
            ClassTwoDisc();
            FilmBoxes();
            OxidePackages();
            DoubleLayerPackages();
            NativeAndCarrierOptions();
            NoValuesChanged();
            NoTerminalsChanged();
            NoPlacementChanged();
            LayerInventoryPreserved();
            RollInventoryPreserved();
            OxideInventoryPreserved();
            DoubleLayerInventoryPreserved();
            NominalValueDoesNotSetOutside();
            ModelFlagsDoNotSetOutside();
            NoStateDrivenSwelling();
            ConstructionCoverageNotUpgraded();
            EmptyProjectNotEdited();
        }

        private static PartTemplate[] Capacitors()
        {
            return PartLibrary.All.Where(t => t.Definition.Value.StartsWith("capacitor.", StringComparison.Ordinal)).ToArray();
        }
        private static void Exterior(PartTemplate template, string detail)
        {
            var exterior = PackageExterior.For(template.Footprint);
            var mesh = exterior.Shell();
            Closed(mesh, detail + " closed shell");
            Bounds(mesh, exterior.ShellLength, exterior.ShellWidth, exterior.ShellHeight, exterior.ShellCentreZ, detail + " declared outside");
            Check(ReferenceEquals(exterior.Footprint, template.Footprint), detail + " original physical package retained");
            Check(exterior.HasCarrier == template.Footprint.IsSmdCarrier, detail + " original native/carrier choice retained");
        }

        private static void CapacitorInventory()
        {
            var templates = Capacitors();
            Check(templates.Length > 5, "outside regression covers actual capacitor catalog, not one illustrative example");
            foreach(var template in templates) Exterior(template, template.Definition.Value);
        }

        private static void ClassTwoDisc()
        {
            var template = PartLibrary.Find(new ComponentDefinitionId("capacitor.ceramic.x7r"));
            Check(template != null, "reported X7R catalog identity exists");
            var exterior = PackageExterior.For(template.Footprint);
            Check(exterior.Shape == PackageExteriorShape.CoatedDisc, "X7R renders opaque ceramic coating, not active electrodes");
            Check(!exterior.HasCarrier, "compatible X7R disc keeps native leads");
            Exterior(template, "reported X7R exterior");
            var layered = PartLibrary.Find(new ComponentDefinitionId("capacitor.ceramic.x7r.educational"));
            Check(layered.NewValue().Passive?.Layered != null, "closed educational X7R outside retains independent internal layered physics");
            Exterior(layered, "educational X7R exterior with internal layered physics");
        }

        private static void FilmBoxes()
        {
            var templates = Capacitors().Where(t => t.NewValue().Passive?.FilmRoll != null).ToArray();
            Check(templates.Length > 0, "film outside matrix covers retained roll physics");
            foreach(var template in templates)
            {
                Exterior(template, "film outside " + template.Definition);
                Check(PackageExterior.For(template.Footprint).Shape != PackageExteriorShape.CoatedDisc, "film package does not masquerade as ceramic layer section");
                Check(template.NewValue().Passive.FilmRoll != null, "film package still carries retained internal foil model");
            }
        }

        private static void OxidePackages()
        {
            var templates = Capacitors().Where(t => t.NewValue().Passive?.Oxide != null).ToArray();
            Check(templates.Length > 0, "oxide outside matrix contains actual catalog constructions");
            foreach(var template in templates)
            {
                Exterior(template, "oxide outside " + template.Definition);
                Check(PackageExterior.For(template.Footprint).Shell().SignedVolume() > 0, "oxide outside has closed body rather than exposed thin dielectric plane");
            }
        }

        private static void DoubleLayerPackages()
        {
            var templates = Capacitors().Where(t => t.NewValue().Passive?.DoubleLayer != null).ToArray();
            Check(templates.Length > 0, "double-layer outside matrix contains actual catalog constructions");
            foreach(var template in templates)
            {
                Exterior(template, "double-layer outside " + template.Definition);
                Check(template.NewValue().Passive.DoubleLayer.CellCount >= 1, "closed outside does not remove internal cell count");
            }
        }

        private static void NativeAndCarrierOptions()
        {
            var templates = Capacitors();
            Check(templates.Any(t => t.Footprint.IsSmdCarrier), "outside catalog keeps explicit carrier choices");
            Check(templates.Any(t => !t.Footprint.IsSmdCarrier), "outside catalog keeps compatible native choices");
            foreach(var template in templates)
            {
                var exterior = PackageExterior.For(template.Footprint);
                Check(exterior.HasCarrier == template.Footprint.IsSmdCarrier, "outside generation does not force a DIP carrier: " + template.Definition);
                Check(exterior.Footprint.PinPitchM == template.Footprint.PinPitchM, "outside generation does not change actual terminal pitch: " + template.Definition);
                Check(exterior.Footprint.LeadDiameterM == template.Footprint.LeadDiameterM, "outside generation does not thicken native leads: " + template.Definition);
            }
        }

        private static void NoValuesChanged()
        {
            foreach(var template in Capacitors())
            {
                var source = Native(template.Definition.Value);
                string saved = source.ToJson();
                var exterior = PackageExterior.For(template.Footprint);
                exterior.Shell();
                if(exterior.HasCarrier) exterior.Carrier();
                Check(source.ToJson() == saved, "outside generation cannot change C/ESR/material values: " + template.Definition);
                Check(LabProject.FromJson(source.ToJson()).Ok, "outside generation retains strict persistence: " + template.Definition);
            }
        }

        private static void NoTerminalsChanged()
        {
            foreach(var template in Capacitors())
            {
                var source = Native(template.Definition.Value);
                var pins = source.Graph.Component(Owner).Pins.Select(p => p.Name).ToArray();
                var nets = pins.Select(p => source.Graph.NetOf(PinId.Of(Owner, p))).ToArray();
                PackageExterior.For(template.Footprint).Shell();
                Check(source.Graph.Component(Owner).Pins.Select(p => p.Name).SequenceEqual(pins), "closed outside retains terminal labels");
                Check(pins.Select(p => source.Graph.NetOf(PinId.Of(Owner, p))).SequenceEqual(nets), "closed outside retains explicit wiring nets");
                Check(!source.BreadboardSeats.ContainsOwner(Owner), "cosmetic shell cannot invent physical contacts");
            }
        }

        private static void NoPlacementChanged()
        {
            foreach(var template in Capacitors())
            {
                var source = Native(template.Definition.Value);
                source.Placements.TryGet(Owner, out var before);
                PackageExterior.For(template.Footprint).Shell().Transform(new Placement(.01, .02, .03, .4));
                Check(source.Placements.TryGet(Owner, out var after) && before.Equals(after), "cosmetic world transform does not adopt placement");
                Check(!source.Breadboards.TryGetMount(Owner, out _), "cosmetic world transform cannot invent board mount");
            }
        }

        private static void LayerInventoryPreserved()
        {
            foreach(var template in Capacitors().Where(t => t.NewValue().Passive?.Layered != null))
            {
                var value = template.NewValue();
                var before = LayeredCapacitorGeometry.Create(value.Passive.Layered, template.Footprint);
                PackageExterior.For(template.Footprint).Shell();
                var after = LayeredCapacitorGeometry.Create(value.Passive.Layered, template.Footprint);
                Check(after.Layers.Count == before.Layers.Count, "outside does not delete physics electrodes");
                Relative(after.DielectricVolume, before.DielectricVolume, "outside does not rescale physical dielectric volume");
                Relative(after.ElectrodeVolume, before.ElectrodeVolume, "outside does not rescale physical electrode volume");
                Relative(after.Model.CapacitanceFarads, before.Model.CapacitanceFarads, "outside does not retune derived layered capacitance");
            }
        }

        private static void RollInventoryPreserved()
        {
            foreach(var template in Capacitors().Where(t => t.NewValue().Passive?.FilmRoll != null))
            {
                var value = template.NewValue();
                var model = value.Passive.FilmRoll;
                var before = FilmRollGeometry.Create(model, template.Footprint);
                double capacitance = model.CapacitanceFarads();
                double resistance = model.ResistanceOhms();
                PackageExterior.For(template.Footprint).Shell();
                var after = FilmRollGeometry.Create(model, template.Footprint);
                Check(before.FirstFoil.Count == after.FirstFoil.Count, "outside does not remove first physical foil inventory");
                Check(before.SecondFoil.Count == after.SecondFoil.Count, "outside does not remove second physical foil inventory");
                Relative(model.CapacitanceFarads(), capacitance, "outside does not change roll-derived C");
                Relative(model.ResistanceOhms(), resistance, "outside does not change roll-derived ESR");
            }
        }

        private static void OxideInventoryPreserved()
        {
            foreach(var template in Capacitors().Where(t => t.NewValue().Passive?.Oxide != null))
            {
                var source = Native(template.Definition.Value);
                string saved = source.ToJson();
                var value = Value(source);
                var model = value.Passive.Oxide;
                var before = OxideCapacitorGeometry.Create(model, template.Footprint);
                PackageExterior.For(template.Footprint).Shell();
                var after = OxideCapacitorGeometry.Create(model, template.Footprint);
                Check(ReferenceEquals(before.Model, after.Model), "outside retains same oxide model identity");
                Check(source.ToJson() == saved, "outside retains effective oxide parameters and provenance");
            }
        }

        private static void DoubleLayerInventoryPreserved()
        {
            foreach(var template in Capacitors().Where(t => t.NewValue().Passive?.DoubleLayer != null))
            {
                var source = Native(template.Definition.Value);
                string saved = source.ToJson();
                var model = Value(source).Passive.DoubleLayer;
                var before = DoubleLayerCapacitorGeometry.Create(model, template.Footprint);
                PackageExterior.For(template.Footprint).Shell();
                var after = DoubleLayerCapacitorGeometry.Create(model, template.Footprint);
                Check(before.Model.CellCount == after.Model.CellCount, "closed module outside does not change physical series cell count");
                Check(source.ToJson() == saved, "outside retains double-layer transport and leakage physics");
            }
        }

        private static void NominalValueDoesNotSetOutside()
        {
            var template = PartLibrary.Find(new ComponentDefinitionId("capacitor.ceramic.x7r"));
            var before = PackageExterior.For(template.Footprint).Shell();
            var value = template.NewValue();
            double old = value.Primary.Typ;
            value.Primary = ParameterSpec.Exact("C", "F", old * 2, Evidence);
            var after = PackageExterior.For(template.Footprint).Shell();
            Same(before, after, "typed electrical label cannot resize exterior package");
            Check(template.NewValue().Primary.Typ == old, "outside fixture mutation does not edit library prototype");
        }

        private static void ModelFlagsDoNotSetOutside()
        {
            foreach(var template in Capacitors())
            {
                var f = template.Footprint;
                var before = PackageExterior.For(f).Shell();
                var value = template.NewValue();
                Check(value.Primary != null, "actual capacitor retains primary C for internal physics");
                Same(before, PackageExterior.For(f).Shell(), "model family cannot open cosmetic shell: " + template.Definition);
            }
        }

        private static void NoStateDrivenSwelling()
        {
            var template = Capacitors().First();
            var source = Native(template.Definition.Value);
            var before = PackageExterior.For(template.Footprint).Shell();
            source.AmbientCelsius += 30;
            Same(before, PackageExterior.For(template.Footprint).Shell(), "ambient input alone cannot invent exterior swelling or expose internal fields");
            Check(source.State == null, "outside generation fabricates no solved trajectory");
        }

        private static void ConstructionCoverageNotUpgraded()
        {
            foreach(var template in Capacitors())
            {
                var source = Native(template.Definition.Value);
                var before = NativeBodyBounds.Inspect(source, Owner);
                PackageExterior.For(template.Footprint).Shell();
                var after = NativeBodyBounds.Inspect(source, Owner);
                Check(before.Coverage == after.Coverage, "cosmetic shell cannot upgrade unresolved mechanical clearance");
                Check(before.Reason == after.Reason, "cosmetic shell cannot erase construction reserve limitations");
            }
        }

        private static void EmptyProjectNotEdited()
        {
            var source = new LabProject();
            string saved = source.ToJson();
            foreach(var template in Capacitors()) PackageExterior.For(template.Footprint).Shell();
            Check(source.ToJson() == saved, "catalog outside review adds no components or hidden values to current project");
        }
    }
}
