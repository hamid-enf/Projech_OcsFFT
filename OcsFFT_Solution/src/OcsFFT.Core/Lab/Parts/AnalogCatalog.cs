using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class AnalogCatalogGroup
    {
        public string Name { get; }
        public int Count { get; }
        public IReadOnlyList<AnalogCatalogSubgroup> Subgroups { get; }

        internal AnalogCatalogGroup(string name, IEnumerable<AnalogCatalogEntry> entries)
        {
            var rows = entries.ToArray();
            Name = name;
            Count = rows.Length;
            Subgroups = Array.AsReadOnly(rows
                .GroupBy(row => row.Subgroup, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new AnalogCatalogSubgroup(group.Key, group.Count()))
                .ToArray());
        }
    }

    public sealed class AnalogCatalogSubgroup
    {
        public string Name { get; }
        public int Count { get; }

        internal AnalogCatalogSubgroup(string name, int count)
        {
            Name = name;
            Count = count;
        }
    }

    /// <summary>
    /// Immutable discovery snapshot over existing native and physical catalogs.
    /// The shared base is built once, not on each search keystroke or selection.
    /// Per-session exact source identities are overlaid without global caching.
    /// </summary>
    public sealed class AnalogCatalog
    {
        private static readonly Lazy<IReadOnlyList<AnalogCatalogEntry>> Shared =
            new Lazy<IReadOnlyList<AnalogCatalogEntry>>(BuildBase, LazyThreadSafetyMode.ExecutionAndPublication);

        private readonly Dictionary<string, AnalogCatalogEntry> _byKey;
        public IReadOnlyList<AnalogCatalogEntry> Entries { get; }
        public IReadOnlyList<AnalogCatalogGroup> Groups { get; }
        public int NativeCount { get; }
        public int PhysicalCount { get; }
        public int ExactCount { get; }

        public AnalogCatalog(IEnumerable<DiscreteSourceDefinition> sources = null)
        {
            var entries = new List<AnalogCatalogEntry>(Shared.Value);
            if (sources != null)
            {
                foreach (var source in sources)
                {
                    if (source == null)
                        throw new ArgumentException("Null source identities cannot enter the library.");
                    var template = PartLibrary.Find(new ComponentDefinitionId(source.BaseDefinition));
                    if (template == null || template.IsSource)
                        throw new ArgumentException("Source identity has no supported non-source base model: " + source.Identity);
                    entries.Add(AnalogCatalogEntry.Native(template, source));
                }
            }
            _byKey = new Dictionary<string, AnalogCatalogEntry>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (!_byKey.TryAdd(entry.Key, entry))
                    throw new ArgumentException("Duplicate analog library key: " + entry.Key);
            }
            Entries = new ReadOnlyCollection<AnalogCatalogEntry>(entries
                .OrderBy(entry => entry.Family, StringComparer.Ordinal)
                .ThenBy(entry => entry.Subgroup, StringComparer.Ordinal)
                .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Key, StringComparer.Ordinal)
                .ToList());
            Groups = Array.AsReadOnly(Entries
                .GroupBy(entry => entry.Family, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new AnalogCatalogGroup(group.Key, group))
                .ToArray());
            NativeCount = Entries.Count(entry => !entry.IsPhysical && !entry.IsExactSource);
            PhysicalCount = Entries.Count(entry => entry.IsPhysical);
            ExactCount = Entries.Count(entry => entry.IsExactSource);
        }

        public AnalogCatalogEntry Find(string key)
        {
            if (key == null)
                return null;
            return _byKey.TryGetValue(key, out var entry) ? entry : null;
        }

        public IReadOnlyList<AnalogCatalogEntry> Search(
            string text,
            string family = null,
            string subgroup = null,
            bool exactOnly = false)
        {
            string[] words = Words(text);
            var matches = new List<AnalogCatalogEntry>();
            foreach (var entry in Entries)
            {
                if (family != null && entry.Family != family)
                    continue;
                if (subgroup != null && entry.Subgroup != subgroup)
                    continue;
                if (exactOnly && !entry.IsExactSource)
                    continue;
                bool matched = true;
                foreach (string word in words)
                {
                    if (entry.SearchText.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        matched = false;
                        break;
                    }
                }
                if (matched)
                    matches.Add(entry);
            }
            // Existing order is deterministic. No unstable substring ranking,
            // implicit substitute, or repeated model construction is needed.
            return matches.AsReadOnly();
        }

        public static string[] Words(string text)
        {
            if (text == null)
                return Array.Empty<string>();
            if (text.Length > 300)
                throw new ArgumentException("Library search is limited to 300 characters.");
            return text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        }

        private static IReadOnlyList<AnalogCatalogEntry> BuildBase()
        {
            var rows = new List<AnalogCatalogEntry>();
            foreach (var template in PartLibrary.All)
            {
                if (!template.IsSource)
                    rows.Add(AnalogCatalogEntry.Native(template));
            }
            var physical = new ProjectPhysicalCatalog();
            foreach (var descriptor in physical.Entries)
            {
                var part = descriptor.Create();
                var construction = part.Construction();
                if (!CircuitLabScope.Includes(construction.Analog))
                    continue;
                if (construction.Primitive == AssemblyPrimitive.VoltageDriver)
                    continue;
                rows.Add(AnalogCatalogEntry.Retained(descriptor, part));
            }
            return rows.AsReadOnly();
        }
    }
}
