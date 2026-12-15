using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Optional scalar editing for retained analog constructions. This does not
    /// own topology, pose, package selection, or a replacement constitutive law.
    /// </summary>
    public static class RetainedParameterEditor
    {
        public const int MaximumChanges = 256;
        private static readonly JsonSerializerOptions ComponentOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            MaxDepth = 16
        };

        public static IReadOnlyList<RetainedParameterField> Fields(AssemblyComponent construction)
        {
            if (construction == null)
                throw new ArgumentNullException(nameof(construction));
            return Array.AsReadOnly(RetainedConstructionRoutes.For(construction)
                .Select(route => route.Field).ToArray());
        }

        public static AssemblyComponent Apply(
            AssemblyComponent construction,
            IEnumerable<RetainedParameterChange> changes,
            string reference,
            double? uncertaintyPercent = null)
        {
            if (construction == null)
                throw new ArgumentNullException(nameof(construction));
            var list = Bounded(changes);
            if (list.Length == 0)
                return Clone(construction);
            if (string.IsNullOrWhiteSpace(reference) || reference.Trim().Length > 4000)
                throw new ArgumentException("Describe the source or assumption for changed values (up to 4000 characters).");
            if (uncertaintyPercent.HasValue && (!double.IsFinite(uncertaintyPercent.Value)
                || uncertaintyPercent.Value < 0 || uncertaintyPercent.Value > 100))
                throw new ArgumentException("Uncertainty, if provided, must be between zero and 100 percent.");
            var routes = RetainedConstructionRoutes.For(construction)
                .ToDictionary(route => route.Field.Path, StringComparer.Ordinal);
            foreach (var change in list)
            {
                if (!routes.TryGetValue(change.Path, out var route))
                    throw new ArgumentException("This construction has no editable input named " + change.Path + ".");
                route.Field.Require(change.Value);
            }
            var evidence = new Provenance(SourceKind.UserDefined, reference.Trim(),
                uncertaintyPct: uncertaintyPercent);
            var record = JsonSerializer.Deserialize<PhysicalAssemblyJson.ComponentRecord>(PhysicalAssemblyJson.WriteComponentConstruction(construction), ComponentOptions);
            foreach (var change in list)
            {
                var route = routes[change.Path];
                if (route.Field.Value != change.Value)
                    route.Change(record, change.Value, evidence);
            }
            return PhysicalAssemblyJson.ReadComponentConstruction(JsonSerializer.Serialize(record, ComponentOptions));
        }

        public static IReadOnlyList<RetainedParameterDifference> Differences(
            AssemblyComponent construction,
            IEnumerable<RetainedParameterChange> changes)
        {
            var list = Bounded(changes);
            var fields = Fields(construction).ToDictionary(field => field.Path, StringComparer.Ordinal);
            var differences = new List<RetainedParameterDifference>();
            foreach (var change in list)
            {
                if (!fields.TryGetValue(change.Path, out var field))
                    throw new ArgumentException("Unknown original field: " + change.Path);
                field.Require(change.Value);
                if (field.Value != change.Value)
                    differences.Add(new RetainedParameterDifference(field, change.Value));
            }
            return differences.AsReadOnly();
        }

        private static RetainedParameterChange[] Bounded(IEnumerable<RetainedParameterChange> changes)
        {
            if (changes == null)
                throw new ArgumentNullException(nameof(changes));
            var list = changes.Take(MaximumChanges + 1).ToArray();
            if (list.Length > MaximumChanges || list.Any(change => change == null))
                throw new ArgumentException("At most 256 explicit parameter changes may be applied at once.");
            if (list.Select(change => change.Path).Distinct(StringComparer.Ordinal).Count() != list.Length)
                throw new ArgumentException("A field may be changed only once per atomic edit.");
            return list;
        }

        private static AssemblyComponent Clone(AssemblyComponent construction)
        {
            return PhysicalAssemblyJson.ReadComponentConstruction(
                PhysicalAssemblyJson.WriteComponentConstruction(construction));
        }
    }
}
