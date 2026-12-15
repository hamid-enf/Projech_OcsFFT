using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public enum LibraryDiscoveryScope
    {
        All,
        Generic,
        ExactIdentity,
        Sources,
        Passives,
        Semiconductors
    }

    public enum LibraryDiscoverySort
    {
        Name,
        Definition,
        Package,
        Category,
        PinCount,
        Evidence
    }

    /// <summary>
    /// An explicit snapshot of the supported palette and current session shelf.
    /// No grouping by solver element kind is allowed to hide a real template.
    /// </summary>
    public sealed class SupportedLibrarySnapshot
    {
        private readonly IReadOnlyList<SupportedLibraryRecord> _records;
        private readonly IReadOnlyList<string> _findings;
        public IReadOnlyList<SupportedLibraryRecord> Records => _records;
        public IReadOnlyList<string> Findings => _findings;
        public int GenericCount { get; }
        public int ExactCount { get; }

        public SupportedLibrarySnapshot(IEnumerable<PartTemplate> templates, DiscreteSourceShelf shelf)
        {
            if (templates == null) throw new ArgumentNullException(nameof(templates));
            if (shelf == null) throw new ArgumentNullException(nameof(shelf));
            var records = new List<SupportedLibraryRecord>();
            var findings = new List<string>();
            var byDefinition = new Dictionary<string, PartTemplate>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (PartTemplate template in templates)
            {
                if (template == null)
                {
                    findings.Add("A null palette entry was excluded; no substitute was generated.");
                    continue;
                }
                if (byDefinition.ContainsKey(template.Definition.Value))
                {
                    findings.Add("Duplicate supported definition: " + template.Definition.Value);
                    continue;
                }
                byDefinition.Add(template.Definition.Value, template);
                Add(records, keys, new SupportedLibraryRecord(template), findings);
            }
            GenericCount = records.Count;
            foreach (DiscreteShelfEntry entry in shelf.Entries)
            {
                if (!byDefinition.TryGetValue(entry.Definition.BaseDefinition, out var template))
                {
                    findings.Add("Exact source identity has no current supported base and is not placeable here: " + entry.Identity);
                    continue;
                }
                Add(records, keys, new SupportedLibraryRecord(template, entry.Definition), findings);
            }
            ExactCount = records.Count - GenericCount;
            _records = records.AsReadOnly();
            _findings = findings.AsReadOnly();
        }

        private static void Add(List<SupportedLibraryRecord> records, HashSet<string> keys,
            SupportedLibraryRecord record, List<string> findings)
        {
            if (!keys.Add(record.Key))
            {
                findings.Add("Duplicate discovery key: " + record.Key);
                return;
            }
            records.Add(record);
        }

        public SupportedLibraryRecord Find(string key)
        {
            if (key == null) return null;
            return _records.FirstOrDefault(row => string.Equals(row.Key, key, StringComparison.Ordinal));
        }

        public IReadOnlyList<SupportedLibraryRecord> Search(LibrarySearchQuery query,
            LibraryDiscoveryScope scope, LibraryDiscoverySort sort, bool descending = false)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (!Enum.IsDefined(typeof(LibraryDiscoveryScope), scope))
                throw new ArgumentOutOfRangeException(nameof(scope));
            if (!Enum.IsDefined(typeof(LibraryDiscoverySort), sort))
                throw new ArgumentOutOfRangeException(nameof(sort));
            IEnumerable<SupportedLibraryRecord> selected = _records.Where(row => WithinScope(row, scope) && query.Matches(row));
            IOrderedEnumerable<SupportedLibraryRecord> ordered;
            switch (sort)
            {
                case LibraryDiscoverySort.Definition:
                    ordered = Order(selected, row => row.Definition, descending);
                    break;
                case LibraryDiscoverySort.Package:
                    ordered = Order(selected, row => row.Package, descending);
                    break;
                case LibraryDiscoverySort.Category:
                    ordered = Order(selected, row => row.Category, descending);
                    break;
                case LibraryDiscoverySort.Evidence:
                    ordered = Order(selected, row => row.Evidence, descending);
                    break;
                case LibraryDiscoverySort.PinCount:
                    ordered = descending ? selected.OrderByDescending(row => row.PinCount) : selected.OrderBy(row => row.PinCount);
                    break;
                default:
                    ordered = Order(selected, row => row.Name, descending);
                    break;
            }
            return ordered.ThenBy(row => row.Key, StringComparer.Ordinal).ToList().AsReadOnly();
        }

        private static IOrderedEnumerable<SupportedLibraryRecord> Order(IEnumerable<SupportedLibraryRecord> selected,
            Func<SupportedLibraryRecord, string> key, bool descending)
        {
            return descending ? selected.OrderByDescending(key, StringComparer.OrdinalIgnoreCase)
                : selected.OrderBy(key, StringComparer.OrdinalIgnoreCase);
        }

        public static bool WithinScope(SupportedLibraryRecord row, LibraryDiscoveryScope scope)
        {
            switch (scope)
            {
                case LibraryDiscoveryScope.Generic: return !row.IsExactIdentity;
                case LibraryDiscoveryScope.ExactIdentity: return row.IsExactIdentity;
                case LibraryDiscoveryScope.Sources: return row.Template.IsSource;
                case LibraryDiscoveryScope.Passives: return row.Template.Category == PartCategory.Passives;
                case LibraryDiscoveryScope.Semiconductors: return row.Template.Category == PartCategory.Semiconductors;
                case LibraryDiscoveryScope.All: return true;
                default: throw new ArgumentOutOfRangeException(nameof(scope));
            }
        }

        public IReadOnlyList<LibraryCountRow> Counts()
        {
            var rows = new List<LibraryCountRow>();
            foreach (LibraryDiscoveryScope scope in Enum.GetValues<LibraryDiscoveryScope>())
                rows.Add(new LibraryCountRow(scope.ToString(), _records.Count(row => WithinScope(row, scope))));
            foreach (var package in _records.GroupBy(row => row.Footprint.Style).OrderBy(group => group.Key.ToString(), StringComparer.Ordinal))
                rows.Add(new LibraryCountRow("Package style: " + package.Key, package.Count()));
            return rows.AsReadOnly();
        }
    }

    public sealed class LibraryCountRow
    {
        public string Group { get; }
        public int Count { get; }

        internal LibraryCountRow(string group, int count)
        {
            Group = group;
            Count = count;
        }
    }
}
