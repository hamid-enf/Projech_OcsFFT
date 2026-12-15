using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    /// <summary>Authored source-only regressions; execution belongs to the owner.</summary>
    internal static class AnalogCatalogTests
    {
        public static void Run()
        {
            var catalog = new AnalogCatalog();
            CompleteNativeInventory(catalog);
            CompletePhysicalInventory(catalog);
            IncludedPowerIcTaxonomy(catalog);
            DeterministicSnapshots(catalog);
            FamilyNavigation(catalog);
            SearchContracts(catalog);
            DefaultRecords(catalog);
            DefaultParameters(catalog);
            GeometryAndPins(catalog);
            EducationalEvidence(catalog);
            BeginnerGuidance(catalog);
            LegacyParameterProjection(catalog);
            DeferredModels(catalog);
            InvalidInputs(catalog);
        }

        private static void CompleteNativeInventory(AnalogCatalog catalog)
        {
            int expected = 0;
            foreach (var template in PartLibrary.All)
            {
                if (template.IsSource)
                    continue;
                expected++;
                var entry = catalog.Find("native:" + template.Definition.Value);
                SelfTestHost.Check(entry != null, "unified library includes native model " + template.Definition);
                if (entry == null)
                    continue;
                SelfTestHost.Check(ReferenceEquals(entry.Template, template), "native route preserves the actual selected template");
                SelfTestHost.Check(entry.PhysicalPart == null, "native catalog entry does not invent a physical replacement");
                SelfTestHost.Check(entry.Source == null, "generic row does not invent exact source evidence");
                SelfTestHost.Check(entry.PinCount == template.Pins.Count, "native catalog retains complete pin count");
                SelfTestHost.Check(entry.ReferencePrefix == template.ReferencePrefix, "native catalog retains reference convention");
                SelfTestHost.Check(entry.Family == template.LibraryFamily, "native grouping uses shared family taxonomy");
                SelfTestHost.Check(entry.Subgroup == template.LibrarySubgroup, "native subgroup agrees with component metadata");
            }
            SelfTestHost.Check(catalog.NativeCount == expected, "all non-source native models have exactly one generic library row");
            SelfTestHost.Check(catalog.ExactCount == 0, "empty source shelf produces no exact-number claims");
        }

        private static void CompletePhysicalInventory(AnalogCatalog catalog)
        {
            var source = new ProjectPhysicalCatalog();
            int eligible = 0;
            foreach (var descriptor in source.Entries)
            {
                var part = descriptor.Create();
                var model = part.Construction();
                bool included = CircuitLabScope.Includes(model.Analog)
                    && model.Primitive != AssemblyPrimitive.VoltageDriver;
                var entry = catalog.Find("physical:" + descriptor.Id);
                SelfTestHost.Check((entry != null) == included, "existing physical catalog coverage is explicit: " + descriptor.Id);
                if (!included || entry == null)
                    continue;
                eligible++;
                SelfTestHost.Check(entry.IsPhysical && entry.Template == null, "retained model has exactly its real physical route");
                SelfTestHost.Check(entry.PhysicalPart.CatalogId == part.CatalogId, "physical identity is not reconstructed from display text");
                SelfTestHost.Check(entry.PinNames.SequenceEqual(part.Pins), "physical catalog retains complete external terminal order");
                SelfTestHost.Check(entry.Family != "Other analog parts", "physical families are not buried in a fallback bucket");
                SelfTestHost.Check(entry.Package == AnalogCatalogTaxonomy.Package(model), "physical preview and placement share a package identity");
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(entry.ReferencePrefix), "retained library placement has a normal schematic reference prefix");
            }
            SelfTestHost.Check(catalog.PhysicalCount == eligible, "every eligible existing physical construction is exposed");
            SelfTestHost.Check(catalog.PhysicalCount > 0, "unified browser is not restricted to RLC and LEDs");
        }

        private static void IncludedPowerIcTaxonomy(AnalogCatalog catalog)
        {
            int pwm = 0, bridge = 0;
            foreach (var descriptor in new ProjectPhysicalCatalog().Entries)
            {
                var part = descriptor.Create();
                var construction = part.Construction();
                var ic = construction.Analog?.GeneralIc;
                if (ic == null)
                    continue;
                bool included = CircuitLabScope.Includes(ic.Function);
                var entry = catalog.Find("physical:" + descriptor.Id);
                SelfTestHost.Check((entry != null) == included, "IC catalog eligibility agrees with owner scope: " + ic.Function);
                if (!included)
                {
                    SelfTestHost.CheckThrows<ArgumentException>(() => AnalogCatalogEntry.Retained(descriptor, part),
                        "deferred IC remains refused without poisoning eligible catalog rows");
                    continue;
                }
                var category = AnalogCatalogTaxonomy.Classify(construction);
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(category.Subgroup), "every included IC has explicit taxonomy");
                if (ic.Function == GeneralIcFunction.ExternalRampPwm)
                {
                    pwm++;
                    SelfTestHost.Check(category.Family == "Regulators and power", "existing analog PWM remains in power family");
                    SelfTestHost.Check(category.Subgroup == "External-ramp PWM controllers", "PWM is explicitly classified not a generic fallback");
                    SelfTestHost.Check(category.ReferencePrefix == "U", "PWM reference prefix retained");
                }
                if (ic.Function == GeneralIcFunction.HBridgeDriver)
                {
                    bridge++;
                    SelfTestHost.Check(category.Family == "Regulators and power", "existing analog H-bridge remains in power family");
                    SelfTestHost.Check(category.Subgroup == "H-bridge drivers", "H-bridge explicitly classified without digital scope expansion");
                    SelfTestHost.Check(category.ReferencePrefix == "U", "H-bridge driver reference prefix retained");
                }
            }
            SelfTestHost.Check(pwm > 0, "existing external-ramp PWM catalog rows were actually covered");
            SelfTestHost.Check(bridge > 0, "existing H-bridge catalog rows were actually covered");
            var second = new AnalogCatalog();
            SelfTestHost.Check(catalog.Entries.Select(e => e.Key).SequenceEqual(second.Entries.Select(e => e.Key)),
                "repeated catalog opening remains complete after power IC classification");
        }

        private static void DeterministicSnapshots(AnalogCatalog catalog)
        {
            var next = new AnalogCatalog();
            SelfTestHost.Check(catalog.Entries.Select(entry => entry.Key).SequenceEqual(next.Entries.Select(entry => entry.Key)),
                "catalog ordering is stable across openings");
            SelfTestHost.Check(catalog.Entries.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() == catalog.Entries.Count,
                "unified native/physical keys are unique");
            foreach (var entry in catalog.Entries)
            {
                SelfTestHost.Check(ReferenceEquals(entry, next.Find(entry.Key)), "shared base models are not rebuilt for each browser opening");
                SelfTestHost.Check(ReferenceEquals(entry, catalog.Find(entry.Key)), "selection lookup preserves the selected model object");
            }
            SelfTestHost.Check(catalog.Find(null) == null, "empty selected key does not select a substitute");
            SelfTestHost.Check(catalog.Find("not-a-model") == null, "unknown key does not select a similar-looking component");
        }

        private static void FamilyNavigation(AnalogCatalog catalog)
        {
            string[] required =
            {
                "Resistors",
                "Capacitors",
                "Inductors and magnetics",
                "Diodes",
                "LEDs",
                "Transistors",
                "Regulators and power",
                "Amplifiers",
                "Sensors",
                "Switches and relays",
                "Timers and comparators",
                "Analog signal control",
                "Optical isolation",
                "Thyristors and protection",
                "Connectors",
                "Cells and energy",
                "Lamps and transducers"
            };
            foreach (string family in required)
                SelfTestHost.Check(catalog.Groups.Any(group => group.Name == family), "existing analog family is visible: " + family);
            int total = 0;
            foreach (var family in catalog.Groups)
            {
                var rows = catalog.Search("", family.Name);
                SelfTestHost.Check(rows.Count == family.Count, "family count equals actual filtered entries: " + family.Name);
                SelfTestHost.Check(rows.All(row => row.Family == family.Name), "family navigation never leaks unrelated entries");
                int childTotal = 0;
                foreach (var subgroup in family.Subgroups)
                {
                    var children = catalog.Search("", family.Name, subgroup.Name);
                    SelfTestHost.Check(children.Count == subgroup.Count, "subgroup count equals actual filtered entries");
                    SelfTestHost.Check(children.All(row => row.Subgroup == subgroup.Name), "subgroup retains exact classification");
                    childTotal += subgroup.Count;
                }
                SelfTestHost.Check(childTotal == family.Count, "subgroups partition their family without duplicates or omissions");
                total += family.Count;
            }
            SelfTestHost.Check(total == catalog.Entries.Count, "family navigation accounts for every visible model");
            SelfTestHost.Check(catalog.Search("", "not-a-family").Count == 0, "unknown family produces no hidden fallback");
            SelfTestHost.Check(catalog.Search("", "Resistors", "not-a-group").Count == 0, "unknown subgroup produces no hidden fallback");
        }

        private static void SearchContracts(AnalogCatalog catalog)
        {
            SelfTestHost.Check(catalog.Search("").Count == catalog.Entries.Count, "empty search returns complete visible analog catalog");
            SelfTestHost.Check(catalog.Search("   \t\n").Count == catalog.Entries.Count, "whitespace search does not hide models");
            SelfTestHost.Check(catalog.Search("", exactOnly: true).Count == 0, "exact filter never relabels educational models");
            SelfTestHost.Check(catalog.Search("zzzz-no-such-component-zzzz").Count == 0, "unmatched query does not choose an arbitrary component");
            foreach (var entry in catalog.Entries)
            {
                var byIdentity = catalog.Search(entry.Key);
                SelfTestHost.Check(byIdentity.Any(row => row.Key == entry.Key), "stable catalog identity is searchable");
                var byName = catalog.Search(entry.Name);
                SelfTestHost.Check(byName.Any(row => row.Key == entry.Key), "display name is searchable");
                var byUpperName = catalog.Search(entry.Name.ToUpperInvariant());
                SelfTestHost.Check(byUpperName.Any(row => row.Key == entry.Key), "search is ordinal case-insensitive");
                var byFamily = catalog.Search(entry.Family);
                SelfTestHost.Check(byFamily.Any(row => row.Key == entry.Key), "related family names are searchable");
                foreach (string pin in entry.PinNames)
                    SelfTestHost.Check(catalog.Search(pin).Any(row => row.Key == entry.Key), "actual pin names are searchable: " + pin);
            }
            var forward = catalog.Search("linear regulator").Select(entry => entry.Key).ToArray();
            var reversed = catalog.Search("regulator linear").Select(entry => entry.Key).ToArray();
            SelfTestHost.Check(forward.Length > 0 && forward.SequenceEqual(reversed), "multiword search is order-independent AND matching");
            SelfTestHost.Check(catalog.Search("رگولاتور").Any(entry => entry.Family == "Regulators and power"), "Persian regulator search reaches existing power models");
            SelfTestHost.Check(catalog.Search("ترانزیستور").Any(entry => entry.Family == "Transistors"), "Persian transistor search reaches existing semiconductor models");
            SelfTestHost.Check(AnalogCatalog.Words(" a\tb\nc ").SequenceEqual(new[] { "a", "b", "c" }), "search splits ordinary whitespace consistently");
        }

        private static void DefaultRecords(AnalogCatalog catalog)
        {
            foreach (var entry in catalog.Entries.Where(row => row.IsPhysical))
            {
                var first = entry.PhysicalPart.Construction();
                var second = entry.PhysicalPart.Construction();
                SelfTestHost.Check(first.Id == "construction", "library record keeps canonical unplaced construction identity");
                SelfTestHost.Check(first.Terminals.Values.All(node => node == "unbound"), "preview never adds a hidden ground or connection");
                SelfTestHost.Check(first.Pose.X == 0 && first.Pose.Y == 0 && first.Pose.Z == 0 && first.Pose.Degrees == 0,
                    "unplaced record does not carry another circuit's body pose");
                SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(first) == PhysicalAssemblyJson.WriteComponentConstruction(second),
                    "repeated browsing does not change physical defaults");
                var row = catalog.Find(entry.Key);
                SelfTestHost.Check(row.PhysicalPart.Definition == entry.PhysicalPart.Definition, "search selection does not replace a retained definition");
            }
        }

        private static void DefaultParameters(AnalogCatalog catalog)
        {
            foreach (var entry in catalog.Entries.Where(row => !row.IsPhysical))
            {
                var value = entry.CreateValue();
                var expected = entry.Template.NewValue();
                SelfTestHost.Check(value.Primary.Typ == expected.Primary.Typ, "direct placement uses existing native nominal value");
                SelfTestHost.Check(value.Primary.Unit == expected.Primary.Unit, "direct placement retains native electrical dimension");
                SelfTestHost.Check(value.Primary.Provenance.Reference == expected.Primary.Provenance.Reference,
                    "direct placement does not replace parameter provenance with browser metadata");
                var actualParameters = value.All().ToArray();
                var expectedParameters = expected.All().ToArray();
                SelfTestHost.Check(actualParameters.Length == expectedParameters.Length, "direct defaults retain all specialized parameters");
                for (int index = 0; index < Math.Min(actualParameters.Length, expectedParameters.Length); index++)
                {
                    SelfTestHost.Check(actualParameters[index].Name == expectedParameters[index].Name
                        && actualParameters[index].Typ == expectedParameters[index].Typ,
                        "direct defaults preserve the complete saved electrical model");
                }
            }
        }

        private static void GeometryAndPins(AnalogCatalog catalog)
        {
            foreach (var entry in catalog.Entries)
            {
                SelfTestHost.Check(entry.PinCount >= 2, "every selectable component has an actual terminal inventory");
                SelfTestHost.Check(entry.PinNames.Distinct(StringComparer.Ordinal).Count() == entry.PinCount,
                    "selectable package terminal names are unique");
                SelfTestHost.Check(double.IsFinite(entry.Length) && entry.Length > 0, "preview body length is positive and finite");
                SelfTestHost.Check(double.IsFinite(entry.Width) && entry.Width > 0, "preview body width is positive and finite");
                SelfTestHost.Check(double.IsFinite(entry.Height) && entry.Height > 0, "preview body height is positive and finite");
                SelfTestHost.Check(entry.DimensionsText.EndsWith(" mm", StringComparison.Ordinal), "preview dimension label declares its display unit");
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(entry.Package), "preview has a real retained package description");
            }
        }

        private static void EducationalEvidence(AnalogCatalog catalog)
        {
            foreach (var entry in catalog.Entries)
            {
                SelfTestHost.Check(!entry.IsExactSource, "base analog catalog does not fabricate manufacturer identities");
                SelfTestHost.Check(entry.Evidence.Contains("model", StringComparison.OrdinalIgnoreCase), "library evidence describes model status");
                SelfTestHost.Check(!entry.Evidence.Contains("manufacturer-verified", StringComparison.OrdinalIgnoreCase),
                    "generic library row never claims independent manufacturer verification");
                foreach (var quantity in entry.Quantities)
                {
                    SelfTestHost.Check(double.IsFinite(quantity.Minimum) && double.IsFinite(quantity.Typical) && double.IsFinite(quantity.Maximum),
                        "optional parameter inspection projects finite existing quantities");
                    SelfTestHost.Check(quantity.Minimum <= quantity.Typical && quantity.Typical <= quantity.Maximum,
                        "optional parameter inspection preserves ordered attributed bounds");
                    SelfTestHost.Check(!string.IsNullOrWhiteSpace(quantity.Basis), "optional parameter table exposes actual provenance kind");
                }
            }
        }

        private static void BeginnerGuidance(AnalogCatalog catalog)
        {
            foreach (var entry in catalog.Entries)
            {
                var guide = AnalogCatalogGuide.For(entry);
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(guide.Purpose), "component selection explains its purpose");
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(guide.FirstConnection), "component selection explains the next wiring action");
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(guide.DefaultMeaning), "component selection explains saved defaults");
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(guide.Caution), "component selection retains an honest model limitation");
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(entry.PlacementHint), "every selectable row explains its actual placement route");
                SelfTestHost.Check(!string.IsNullOrWhiteSpace(entry.ModelHint), "every selectable row explains the main solver route");
            }
        }

        private static void LegacyParameterProjection(AnalogCatalog catalog)
        {
            foreach (var entry in catalog.Entries.Where(row => row.IsPhysical))
            {
                var analog = entry.PhysicalPart.Construction().Analog;
                if (analog?.Amplifier != null)
                {
                    var gain = entry.Quantities.Single(row => row.Name == nameof(analog.Amplifier.DcOpenLoopGain));
                    var pole = entry.Quantities.Single(row => row.Name == nameof(analog.Amplifier.DominantPoleHz));
                    var slew = entry.Quantities.Single(row => row.Name == nameof(analog.Amplifier.SlewVoltsPerSecond));
                    SelfTestHost.Check(gain.Typical == analog.Amplifier.DcOpenLoopGain && gain.Unit == "1",
                        "legacy amplifier default inspection reads actual gain, not a generic substitute");
                    SelfTestHost.Check(pole.Typical == analog.Amplifier.DominantPoleHz && pole.Unit == "Hz",
                        "legacy amplifier default inspection retains pole frequency dimension");
                    SelfTestHost.Check(slew.Typical == analog.Amplifier.SlewVoltsPerSecond && slew.Unit == "V/s",
                        "legacy amplifier default inspection retains slew rate dimension");
                    SelfTestHost.Check(entry.Quantities.Count == 12,
                        "all existing scalar amplifier inputs appear in optional default inspection");
                }
                if (analog?.Lamp != null)
                {
                    var resistance = entry.Quantities.Single(row => row.Name == nameof(analog.Lamp.ReferenceOhms));
                    var capacity = entry.Quantities.Single(row => row.Name == nameof(analog.Lamp.HeatCapacityJoulesPerKelvin));
                    SelfTestHost.Check(resistance.Typical == analog.Lamp.ReferenceOhms && resistance.Unit == "ohm",
                        "legacy lamp default inspection preserves actual reference resistance");
                    SelfTestHost.Check(capacity.Typical == analog.Lamp.HeatCapacityJoulesPerKelvin && capacity.Unit == "J/K",
                        "legacy lamp default inspection retains thermal capacity dimension");
                    SelfTestHost.Check(entry.Quantities.Count == 11,
                        "all existing scalar lamp inputs appear in optional default inspection");
                }
                if (analog?.Motor != null)
                {
                    int expected = analog.Motor.Model.Inputs.Export().Count + analog.Motor.Body.Inputs.Export().Count;
                    SelfTestHost.Check(entry.Quantities.Count == expected,
                        "motor inspection keeps electrical/mechanical law and independent body inputs");
                }
                if (analog?.Instrumentation != null)
                    SelfTestHost.Check(entry.Quantities.Count == analog.Instrumentation.Inputs.Export().Count,
                        "three-stage instrumentation inspection retains actual independent coefficients");
            }
        }

        private static void DeferredModels(AnalogCatalog catalog)
        {
            foreach (var entry in catalog.Entries)
            {
                if (!entry.IsPhysical)
                {
                    SelfTestHost.Check(!entry.Template.IsSource, "fixed source templates remain outside ordinary component selection");
                    continue;
                }
                var construction = entry.PhysicalPart.Construction();
                SelfTestHost.Check(CircuitLabScope.Includes(construction.Analog), "digital protocols/converters do not leak into analog catalog");
                SelfTestHost.Check(construction.Primitive != AssemblyPrimitive.VoltageDriver, "bench sources remain in instrument workflow");
                if (construction.Analog?.GeneralIc != null)
                    SelfTestHost.Check(CircuitLabScope.Includes(construction.Analog.GeneralIc.Function), "general IC picker exposes only current analog functions");
            }
        }

        private static void InvalidInputs(AnalogCatalog catalog)
        {
            SelfTestHost.CheckThrows<ArgumentException>(() => catalog.Search(new string('x', 301)), "overlong plain search is refused explicitly");
            SelfTestHost.CheckThrows<ArgumentException>(() => AnalogCatalogEntry.Native(null), "null native row cannot appear selectable");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => AnalogCatalogGuide.For(null), "empty selection does not get invented wiring guidance");
            var physical = catalog.Entries.First(entry => entry.IsPhysical);
            SelfTestHost.CheckThrows<InvalidOperationException>(() => physical.CreateValue(), "physical construction cannot degrade to scalar legacy value");
        }
    }
}
