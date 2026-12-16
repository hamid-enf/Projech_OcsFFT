using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class AnalogCatalogSourceTests
    {
        public static void Run()
        {
            var source = DiscreteSourceDefinition.Parse(DiscreteSourceTests.Fixture());
            var baseline = new AnalogCatalog();
            var catalog = new AnalogCatalog(new[] { source });
            var key = "source:" + source.Identity;
            var row = catalog.Find(key);
            SelfTestHost.Check(row != null, "source identity appears alongside generic and retained analog entries");
            if (row == null)
                return;
            Identity(row, source);
            Geometry(row, source);
            Defaults(row, source);
            Search(catalog, row, source);
            SnapshotIsolation(baseline, catalog, key);
            Refusals(source);
        }

        private static void Identity(AnalogCatalogEntry row, DiscreteSourceDefinition source)
        {
            SelfTestHost.Check(row.IsExactSource, "source-bound row is explicitly distinguished from generic defaults");
            SelfTestHost.Check(!row.IsPhysical, "source-bound native row keeps the actual native insertion route");
            SelfTestHost.Check(ReferenceEquals(row.Source, source), "selected source is the actual imported definition");
            SelfTestHost.Check(row.Template.Definition.Value == source.BaseDefinition,
                "source row is bound to its explicitly supported base law");
            SelfTestHost.Check(row.Name.Contains(source.PartNumber, StringComparison.Ordinal),
                "exact part number is visible in ordinary library selection");
            SelfTestHost.Check(row.Name.Contains(source.Manufacturer, StringComparison.Ordinal),
                "source manufacturer assertion is visible without a second review wizard");
            SelfTestHost.Check(row.Evidence.Contains("owner-supplied", StringComparison.Ordinal),
                "direct source selection does not promote supplied evidence to authentication");
            SelfTestHost.Check(!source.ManufacturerAuthenticated,
                "ordinary placement cannot authenticate manufacturer evidence");
        }

        private static void Geometry(AnalogCatalogEntry row, DiscreteSourceDefinition source)
        {
            SelfTestHost.Check(row.Package == source.Footprint.PackageId,
                "exact row displays its own declared package rather than generic package metadata");
            SelfTestHost.Check(row.Length == source.Footprint.BodyLengthM,
                "exact row retains declared source body length");
            SelfTestHost.Check(row.Width == source.Footprint.BodyWidthM,
                "exact row retains declared source body width");
            SelfTestHost.Check(row.Height == source.Footprint.BodyHeightM,
                "exact row retains declared source body height");
            SelfTestHost.Check(row.PinNames.SequenceEqual(row.Template.Pins.Select(pin => pin.Name)),
                "source identity cannot silently change the base terminal contract");
        }

        private static void Defaults(AnalogCatalogEntry row, DiscreteSourceDefinition source)
        {
            var value = row.CreateValue();
            PartTemplate firstTemplate = source.ResolveTemplate(value);
            PartTemplate secondTemplate = source.ResolveTemplate(value);
            SelfTestHost.Check(ReferenceEquals(firstTemplate, secondTemplate),
                "source: repeated resolution reuses the immutable source-bound PartTemplate");
            SelfTestHost.Check(source.HasOriginalElectricalValues(value),
                "direct placement starts with the actual imported electrical values");
            SelfTestHost.Check(value.SourceDefinition != null && value.SourceDefinition.Sha256 == source.Sha256,
                "direct source defaults retain canonical source binding");
            var expected = source.CreateValue().All().ToArray();
            var actual = value.All().ToArray();
            SelfTestHost.Check(actual.Length == expected.Length,
                "source defaults preserve complete coefficient inventory");
            for (int index = 0; index < Math.Min(actual.Length, expected.Length); index++)
            {
                SelfTestHost.Check(actual[index].Name == expected[index].Name,
                    "source-default coefficient names are unchanged");
                SelfTestHost.Check(actual[index].Typ == expected[index].Typ,
                    "source-default coefficient values are unchanged");
                SelfTestHost.Check(actual[index].Unit == expected[index].Unit,
                    "source-default coefficient dimensions are unchanged");
            }
        }

        private static void Search(AnalogCatalog catalog, AnalogCatalogEntry row, DiscreteSourceDefinition source)
        {
            SelfTestHost.Check(catalog.ExactCount == 1, "single imported source adds exactly one exact row");
            SelfTestHost.Check(catalog.Search("", exactOnly: true).Single().Key == row.Key,
                "exact-only filter excludes generic and educational physical models");
            SelfTestHost.Check(catalog.Search(source.PartNumber, exactOnly: true).Single().Key == row.Key,
                "exact ordering number is searchable in the simple library");
            SelfTestHost.Check(catalog.Search(source.Manufacturer + " " + source.PartNumber).Any(entry => entry.Key == row.Key),
                "manufacturer and part number combine as a multiword search");
            SelfTestHost.Check(catalog.Search("", row.Family, row.Subgroup, true).Any(entry => entry.Key == row.Key),
                "exact identities remain under their electrical family and subgroup");
        }

        private static void SnapshotIsolation(AnalogCatalog baseline, AnalogCatalog overlaid, string key)
        {
            SelfTestHost.Check(baseline.Find(key) == null,
                "session source overlay does not mutate shared generic catalog");
            SelfTestHost.Check(new AnalogCatalog().Find(key) == null,
                "later empty shelf does not inherit another session's source identity");
            SelfTestHost.Check(baseline.NativeCount == overlaid.NativeCount,
                "exact source overlay does not hide native educational options");
            SelfTestHost.Check(baseline.PhysicalCount == overlaid.PhysicalCount,
                "exact source overlay does not hide developed physical families");
            SelfTestHost.Check(overlaid.Entries.Count == baseline.Entries.Count + 1,
                "source overlay adds only its own row");
        }

        private static void Refusals(DiscreteSourceDefinition source)
        {
            int baselineCount = new AnalogCatalog().Entries.Count;
            var duplicateOverlay = new AnalogCatalog(new[] { source, source });
            SelfTestHost.Check(duplicateOverlay.ExactCount == 1
                && duplicateOverlay.Warnings.Count == 1
                && duplicateOverlay.Warnings[0].Contains(source.Identity, StringComparison.Ordinal),
                "duplicate source identity skips only the duplicate row and reports the identity");
            var nullOverlay = new AnalogCatalog(new DiscreteSourceDefinition[] { null });
            SelfTestHost.Check(nullOverlay.ExactCount == 0
                && nullOverlay.Warnings.Count == 1
                && nullOverlay.Entries.Count == baselineCount,
                "null imported source is reported without disabling generic or physical catalog entries");
            var wrong = PartLibrary.Find(new ComponentDefinitionId("capacitor.ceramic.x7r"));
            SelfTestHost.CheckThrows<ArgumentException>(
                () => AnalogCatalogEntry.Native(wrong, source),
                "source row refuses unsupported family/model substitution");
        }
    }
}
