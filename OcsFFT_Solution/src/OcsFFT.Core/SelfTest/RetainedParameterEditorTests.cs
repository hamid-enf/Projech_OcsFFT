using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedParameterEditorTests
    {
        private const string Assumption = "Owner-entered educational parameter edit; no manufacturer claim";

        public static void Run()
        {
            var catalog = new AnalogCatalog();
            FieldInventory(catalog);
            EmptyChanges(catalog);
            ExplicitUnchangedValues(catalog);
            MetadataIsolation(catalog);
            UnknownFields(catalog);
            InvalidTransactions(catalog);
            ScalarLimits(catalog);
            SimpleEdits(catalog);
            TransistorEvidence(catalog);
            RegulatorEvidence(catalog);
            LegacyBlockAttribution(catalog);
            PackageAndTopology(catalog);
            ParameterDifferences(catalog);
            PortablePart(catalog);
            DeferredInventory(catalog);
        }

        private static IEnumerable<AssemblyComponent> Constructions(AnalogCatalog catalog)
        {
            return catalog.Entries.Where(entry => entry.IsPhysical)
                .Select(entry => entry.PhysicalPart.Construction());
        }

        private static AssemblyComponent Transistor(AnalogCatalog catalog)
        {
            return Constructions(catalog).First(construction => construction.Analog?.Semiconductor != null);
        }

        private static AssemblyComponent Regulator(AnalogCatalog catalog)
        {
            return Constructions(catalog).First(construction => construction.Analog?.LinearPass != null);
        }

        private static void FieldInventory(AnalogCatalog catalog)
        {
            int exposed = 0;
            foreach (var construction in Constructions(catalog))
            {
                var fields = RetainedParameterEditor.Fields(construction);
                SelfTestHost.Check(fields.Select(field => field.Path).Distinct(StringComparer.Ordinal).Count() == fields.Count,
                    "parameter field paths are unambiguous within a construction");
                foreach (var field in fields)
                {
                    exposed++;
                    SelfTestHost.Check(!string.IsNullOrWhiteSpace(field.Key), "simple field retains original key");
                    SelfTestHost.Check(!string.IsNullOrWhiteSpace(field.Group), "simple field has a human group");
                    SelfTestHost.Check(field.Path == field.Group + "/" + field.Key, "stable field path uses group plus model key");
                    SelfTestHost.Check(field.Unit != null, "simple field retains explicit dimensional unit");
                    SelfTestHost.Check(!string.IsNullOrWhiteSpace(field.Meaning), "simple field explains original coefficient meaning");
                    SelfTestHost.Check(!string.IsNullOrWhiteSpace(field.Evidence), "simple field exposes retained evidence");
                    SelfTestHost.Check(double.IsFinite(field.Value), "simple field never invents a nonfinite default");
                    SelfTestHost.Check(!field.Minimum.HasValue || field.Value >= field.Minimum, "default respects exposed lower bound");
                    SelfTestHost.Check(!field.Maximum.HasValue || field.Value <= field.Maximum, "default respects exposed upper bound");
                    SelfTestHost.Check(field.LimitsText.Length > 0, "parameter limits are visible before editing");
                    SelfTestHost.Check(RetainedEngineeringNumber.TryParse(field.ValueText, field.Unit, out double parsed, out _)
                        && parsed == field.Value, "displayed G17 value exactly recovers original retained coefficient");
                }
            }
            SelfTestHost.Check(exposed > 100, "optional parameter editor covers existing analog coefficient inventories, not only passives");
        }

        private static void EmptyChanges(AnalogCatalog catalog)
        {
            foreach (var construction in Constructions(catalog))
            {
                string before = PhysicalAssemblyJson.WriteComponentConstruction(construction);
                var copy = RetainedParameterEditor.Apply(construction, Array.Empty<RetainedParameterChange>(), "");
                SelfTestHost.Check(!ReferenceEquals(copy, construction), "no-op editor returns an isolated strict copy");
                SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(copy) == before,
                    "no-op retains full portable construction including evidence and package");
                SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(construction) == before,
                    "no-op cannot mutate catalog source construction");
            }
        }

        private static void ExplicitUnchangedValues(AnalogCatalog catalog)
        {
            foreach (var construction in Constructions(catalog))
            {
                var fields = RetainedParameterEditor.Fields(construction);
                if (fields.Count == 0)
                    continue;
                string before = PhysicalAssemblyJson.WriteComponentConstruction(construction);
                var changes = fields.Select(field => new RetainedParameterChange(field.Path, field.Value));
                var result = RetainedParameterEditor.Apply(construction, changes, Assumption);
                SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(result) == before,
                    "submitting unchanged values must not downgrade or replace original evidence");
                SelfTestHost.Check(RetainedParameterEditor.Differences(construction,
                    fields.Select(field => new RetainedParameterChange(field.Path, field.Value))).Count == 0,
                    "explicit unchanged fields create no numerical differences");
            }
        }

        private static void MetadataIsolation(AnalogCatalog catalog)
        {
            var construction = Transistor(catalog);
            var first = RetainedParameterEditor.Fields(construction);
            var second = RetainedParameterEditor.Fields(construction);
            SelfTestHost.Check(!ReferenceEquals(first, second), "field collections are snapshots rather than mutable global state");
            SelfTestHost.Check(first.Select(field => field.Path).SequenceEqual(second.Select(field => field.Path)),
                "field ordering is stable across snapshots");
            SelfTestHost.Check(first.Select(field => field.Value).SequenceEqual(second.Select(field => field.Value)),
                "metadata inspection never changes numerical coefficients");
            SelfTestHost.Check(first is IList<RetainedParameterField>, "published field collection exposes standard read-only list semantics");
            if (first is IList<RetainedParameterField> list)
            {
                SelfTestHost.Check(list.IsReadOnly, "published metadata cannot be rewritten by the view");
                SelfTestHost.CheckThrows<NotSupportedException>(() => list.Clear(), "metadata mutation is explicitly refused");
            }
        }

        private static void UnknownFields(AnalogCatalog catalog)
        {
            var construction = Transistor(catalog);
            string before = PhysicalAssemblyJson.WriteComponentConstruction(construction);
            var unknown = new RetainedParameterChange("Transistor/not-a-law-input", 1);
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction, new[] { unknown }, Assumption),
                "unknown keys cannot be silently added to existing model");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Differences(construction, new[] { unknown }),
                "difference review refuses unknown fields as well");
            var field = RetainedParameterEditor.Fields(construction)[0];
            var wrongCase = new RetainedParameterChange(field.Path.ToUpperInvariant(), field.Value);
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction, new[] { wrongCase }, Assumption),
                "field identity is exact and does not use display-label guessing");
            SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(construction) == before,
                "failed field lookup leaves source portable record untouched");
        }

        private static void InvalidTransactions(AnalogCatalog catalog)
        {
            var construction = Transistor(catalog);
            var field = RetainedParameterEditor.Fields(construction)[0];
            var change = new RetainedParameterChange(field.Path, field.Value);
            SelfTestHost.CheckThrows<ArgumentNullException>(() => RetainedParameterEditor.Fields(null), "null construction has no invented fields");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => RetainedParameterEditor.Apply(null, new[] { change }, Assumption),
                "null construction cannot be edited");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => RetainedParameterEditor.Apply(construction, null, Assumption),
                "null transaction inventory is not interpreted as acceptance");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction,
                new RetainedParameterChange[] { null }, Assumption), "null change rows are rejected");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction,
                new[] { change, change }, Assumption), "duplicate changes refuse last-write-wins ambiguity");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction,
                Enumerable.Repeat(change, 257), Assumption), "transaction input enumeration is bounded");
            SelfTestHost.CheckThrows<ArgumentException>(() => new RetainedParameterChange("", 1), "empty paths refused before staging");
            SelfTestHost.CheckThrows<ArgumentException>(() => new RetainedParameterChange(new string('x', 201), 1), "overlong paths refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => new RetainedParameterChange(field.Path, double.NaN), "NaN cannot enter draft changes");
            SelfTestHost.CheckThrows<ArgumentException>(() => new RetainedParameterChange(field.Path, double.PositiveInfinity),
                "infinite parameter changes refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction, new[] { change }, ""),
                "explicit transaction requires an attribution reference");
            SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction, new[] { change }, new string('x', 4001)),
                "unbounded attribution reference refused");
            foreach (double uncertainty in new[] { -1.0, 100.01, double.NaN, double.PositiveInfinity })
            {
                SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction,
                    new[] { change }, Assumption, uncertainty), "invalid uncertainty is not silently normalized");
            }
        }

        private static void ScalarLimits(AnalogCatalog catalog)
        {
            foreach (var construction in Constructions(catalog))
            {
                string before = PhysicalAssemblyJson.WriteComponentConstruction(construction);
                foreach (var field in RetainedParameterEditor.Fields(construction))
                {
                    if (field.Minimum.HasValue)
                    {
                        double invalid = field.Minimum.Value - Math.Max(1, Math.Abs(field.Minimum.Value));
                        var change = new RetainedParameterChange(field.Path, invalid);
                        SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction,
                            new[] { change }, Assumption), "existing lower contract enforced: " + field.Path);
                    }
                    if (field.Maximum.HasValue)
                    {
                        double invalid = field.Maximum.Value + Math.Max(1, Math.Abs(field.Maximum.Value));
                        var change = new RetainedParameterChange(field.Path, invalid);
                        SelfTestHost.CheckThrows<ArgumentException>(() => RetainedParameterEditor.Apply(construction,
                            new[] { change }, Assumption), "existing upper contract enforced: " + field.Path);
                    }
                }
                SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(construction) == before,
                    "all rejected boundary transactions preserve original model");
            }
        }

        private static void SimpleEdits(AnalogCatalog catalog)
        {
            foreach (var construction in Constructions(catalog).Where(item => item.Primitive.HasValue))
            {
                var fields = RetainedParameterEditor.Fields(construction);
                if (fields.Count == 0)
                    continue;
                var field = fields[0];
                double value = field.Value * 1.1;
                if (value > field.Maximum || value < field.Minimum)
                    continue;
                var next = RetainedParameterEditor.Apply(construction,
                    new[] { new RetainedParameterChange(field.Path, value) }, Assumption, 2.5);
                SelfTestHost.Check(next.Value.Typ == value, "passive edit changes its actual retained law value");
                SelfTestHost.Check(next.Value.Unit == construction.Value.Unit, "passive edit retains actual dimensional unit");
                SelfTestHost.Check(next.Value.Provenance.Source == SourceKind.UserDefined, "changed passive is user supplied");
                SelfTestHost.Check(next.Value.Provenance.Reference == Assumption, "changed passive has entered attribution");
                SelfTestHost.Check(next.Value.Provenance.UncertaintyPct == 2.5, "optional uncertainty survives portable edit");
                SelfTestHost.Check(next.Length == construction.Length && next.Width == construction.Width && next.Height == construction.Height,
                    "electrical value is not used to resize the independent passive body");
                SelfTestHost.Check(next.SeriesOhms == construction.SeriesOhms, "primary value edit retains independent loss");
            }
        }

        private static void TransistorEvidence(AnalogCatalog catalog)
        {
            var construction = Transistor(catalog);
            var field = RetainedParameterEditor.Fields(construction).First(item => item.Key == "reverseLeakageS");
            double value = field.Value == 1e-8 ? 2e-8 : 1e-8;
            var result = RetainedParameterEditor.Apply(construction,
                new[] { new RetainedParameterChange(field.Path, value) }, Assumption);
            var original = construction.Analog.Semiconductor;
            var changed = result.Analog.Semiconductor;
            SelfTestHost.Check(changed.Model.Value(field.Key) == value, "transistor adapter invokes its actual typed coefficient edit");
            SelfTestHost.Check(changed.Model.Parameter(field.Key).Provenance.Source == SourceKind.UserDefined,
                "transistor replacement cannot reuse manufacturer attribution");
            SelfTestHost.Check(changed.Model.Parameter(field.Key).Provenance.Reference == Assumption,
                "transistor replacement uses explicitly entered source");
            SelfTestHost.Check(changed.Model.Family == original.Model.Family, "coefficient edit cannot change transistor family");
            SelfTestHost.Check(changed.Model.Polarity == original.Model.Polarity, "coefficient edit cannot swap transistor polarity");
            SelfTestHost.Check(changed.Package.Id == original.Package.Id, "transistor package identity remains retained");
            foreach (var parameter in original.Model.Parameters.Where(input => input.Name != field.Key))
            {
                var other = changed.Model.Parameter(parameter.Name);
                SelfTestHost.Check(other.Typ == parameter.Typ, "unselected transistor coefficient is unchanged");
                SelfTestHost.Check(other.Provenance.Reference == parameter.Provenance.Reference,
                    "unselected transistor evidence remains its own");
            }
        }

        private static void RegulatorEvidence(AnalogCatalog catalog)
        {
            var construction = Regulator(catalog);
            var fields = RetainedParameterEditor.Fields(construction);
            var field = fields.First(item => item.Key == "idleAmps");
            double value = field.Value * 1.01 + 1e-8;
            var result = RetainedParameterEditor.Apply(construction,
                new[] { new RetainedParameterChange(field.Path, value) }, Assumption);
            var original = construction.Analog.LinearPass;
            var changed = result.Analog.LinearPass;
            SelfTestHost.Check(changed.V(field.Key) == value, "regulator simple entry changes retained idle current");
            SelfTestHost.Check(changed.Polarity == original.Polarity && changed.Adjustable == original.Adjustable,
                "regulator edit retains polarity and adjustability law");
            SelfTestHost.Check(changed.Id == original.Id, "regulator coefficient edit retains original model identity");
            foreach (var parameter in changed.Inputs.Export())
            {
                if (parameter.Name == field.Key)
                {
                    SelfTestHost.Check(parameter.Provenance.Source == SourceKind.UserDefined,
                        "regulator changed input is user-defined");
                    SelfTestHost.Check(parameter.Provenance.Reference == Assumption,
                        "regulator changed input is explicitly attributed");
                }
                else
                {
                    var prior = original.Inputs.Export().Single(input => input.Name == parameter.Name);
                    SelfTestHost.Check(parameter.Typ == prior.Typ, "other regulator coefficients remain exact");
                    SelfTestHost.Check(parameter.Provenance.Reference == prior.Provenance.Reference,
                        "other regulator evidence is not replaced with editor source");
                }
            }
        }

        private static void LegacyBlockAttribution(AnalogCatalog catalog)
        {
            foreach (var construction in Constructions(catalog).Where(item => item.Analog?.Amplifier != null || item.Analog?.Lamp != null))
            {
                var fields = RetainedParameterEditor.Fields(construction);
                var field = fields.First(item => item.Key == "gain" || item.Key == "referenceOhms");
                double value = field.Value * 1.01;
                var result = RetainedParameterEditor.Apply(construction,
                    new[] { new RetainedParameterChange(field.Path, value) }, Assumption);
                var source = result.Analog.Amplifier?.Provenance ?? result.Analog.Lamp.Provenance;
                SelfTestHost.Check(source.Source == SourceKind.UserDefined,
                    "legacy coefficient block explicitly downgrades shared evidence on an edit");
                SelfTestHost.Check(source.Reference == Assumption, "legacy shared block carries entered attribution");
                var changed = RetainedParameterEditor.Fields(result).Single(item => item.Path == field.Path);
                SelfTestHost.Check(changed.Value == value, "legacy adapter edits actual model coefficient rather than display-only value");
                SelfTestHost.Check(fields.Where(item => item.Path != field.Path).All(item =>
                    RetainedParameterEditor.Fields(result).Single(other => other.Path == item.Path).Value == item.Value),
                    "legacy model's unselected numerical values are retained despite shared evidence semantics");
            }
        }

        private static void PackageAndTopology(AnalogCatalog catalog)
        {
            var original = Transistor(catalog);
            var field = RetainedParameterEditor.Fields(original).First(item => item.Key == "reverseLeakageS");
            var result = RetainedParameterEditor.Apply(original,
                new[] { new RetainedParameterChange(field.Path, 1e-8) }, Assumption);
            SelfTestHost.Check(result.Id == original.Id, "parameter editing retains construction identity");
            SelfTestHost.Check(result.PinIds.SequenceEqual(original.PinIds), "parameter editing retains pin order and labels");
            SelfTestHost.Check(result.Terminals.OrderBy(item => item.Key).SequenceEqual(original.Terminals.OrderBy(item => item.Key)),
                "parameter editing cannot create a competing terminal map");
            SelfTestHost.Check(result.Pose.X == original.Pose.X && result.Pose.Y == original.Pose.Y
                && result.Pose.Z == original.Pose.Z && result.Pose.Degrees == original.Pose.Degrees,
                "parameter editing retains all physical placement coordinates");
            SelfTestHost.Check(result.BodyMaterial == original.BodyMaterial && result.LeadMaterial == original.LeadMaterial,
                "electrical coefficient edit does not change material descriptions");
            SelfTestHost.Check(result.Drive.Before == original.Drive.Before && result.Drive.During == original.Drive.During,
                "parameter editing does not replace prescribed drive inputs");
            SelfTestHost.Check(result.Environment.Before == original.Environment.Before,
                "parameter editing retains imposed environment");
            foreach (string pin in original.PinIds)
            {
                var before = original.LocalEnd(pin);
                var after = result.LocalEnd(pin);
                SelfTestHost.Check(before.X == after.X && before.Y == after.Y && before.Z == after.Z,
                    "parameter editing preserves actual package endpoint: " + pin);
            }
        }

        private static void ParameterDifferences(AnalogCatalog catalog)
        {
            var construction = Transistor(catalog);
            var fields = RetainedParameterEditor.Fields(construction);
            var field = fields.First(item => item.Key == "reverseLeakageS");
            double value = field.Value == 1e-8 ? 2e-8 : 1e-8;
            var differences = RetainedParameterEditor.Differences(construction,
                new[] { new RetainedParameterChange(field.Path, value) });
            SelfTestHost.Check(differences.Count == 1, "review contains only explicit numerical change");
            var difference = differences[0];
            SelfTestHost.Check(difference.Path == field.Path, "review identifies original model field");
            SelfTestHost.Check(difference.Before == field.Value && difference.After == value,
                "review states old and proposed values without modifying either");
            SelfTestHost.Check(difference.Unit == field.Unit, "review retains dimensional unit");
            SelfTestHost.Check(difference.ToString().Contains(field.Path, StringComparison.Ordinal), "readable review names field");
            SelfTestHost.Check(difference.ToString().Contains("→", StringComparison.Ordinal), "readable review identifies replacement direction");
        }

        private static void PortablePart(AnalogCatalog catalog)
        {
            var part = catalog.Entries.First(entry => entry.IsPhysical && entry.PhysicalPart.Construction().Analog?.Semiconductor != null).PhysicalPart;
            var construction = part.Construction();
            var field = RetainedParameterEditor.Fields(construction).First(item => item.Key == "reverseLeakageS");
            var changed = part.WithConstruction(RetainedParameterEditor.Apply(construction,
                new[] { new RetainedParameterChange(field.Path, 1e-8) }, Assumption));
            SelfTestHost.Check(changed.CatalogId == part.CatalogId && changed.Name == part.Name,
                "optional edit can be retained without changing library selection identity");
            SelfTestHost.Check(changed.Pins.SequenceEqual(part.Pins), "optional edit is compatible with direct placement pin contract");
            var map = new ProjectPhysicalPartMap();
            var id = new ComponentInstanceId("portable-edited-analog");
            map.Set(id, changed);
            var portable = ProjectPhysicalJson.Read(ProjectPhysicalJson.Write(map, new ProjectPhysicalSettings()));
            var reopened = portable.parts.Require(id);
            SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(reopened.Construction())
                == PhysicalAssemblyJson.WriteComponentConstruction(changed.Construction()),
                "edited construction survives existing strict portable-part interchange");
        }

        private static void DeferredInventory(AnalogCatalog catalog)
        {
            foreach (var construction in Constructions(catalog))
            {
                SelfTestHost.Check(CircuitLabScope.Includes(construction.Analog), "simple editor does not expose deferred digital inventory");
                foreach (var field in RetainedParameterEditor.Fields(construction))
                {
                    SelfTestHost.Check(field.Group != "Differential link", "deferred serial-link editing is not introduced");
                    SelfTestHost.Check(field.Group != "Weighted DAC", "deferred converter editing is not introduced");
                }
            }
        }
    }
}
