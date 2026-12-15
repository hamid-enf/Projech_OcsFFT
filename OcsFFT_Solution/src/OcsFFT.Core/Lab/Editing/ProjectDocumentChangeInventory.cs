using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum ProjectDocumentSectionKind
    {
        Metadata,
        LogicalGraph,
        Placement,
        PhysicalConstruction,
        Board,
        Contact,
        Routing,
        Instrument,
        Parameter,
        SavedRuntimeState,
        ModelCompatibility,
        Unknown
    }
    public sealed class ProjectDocumentSectionChange
    {
        public string Name { get; }
        public ProjectDocumentSectionKind Kind { get; }
        public int BeforeCharacters { get; }
        public int AfterCharacters { get; }
        public string BeforeDigest { get; }
        public string AfterDigest { get; }
        internal ProjectDocumentSectionChange(string name,string before,string after)
        {
            Name=name;
            Kind=ProjectDocumentChangeInventory.Classify(name);
            BeforeCharacters=before.Length;
            AfterCharacters=after.Length;
            BeforeDigest=Digest(before);
            AfterDigest=Digest(after);
        }
        private static string Digest(string value)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        }
    }
    /// <summary>
    /// Canonical document-change inventory. Categories are conservative record
    /// ownership, not an electrical equivalence proof or an incremental solver.
    /// No parameter values or full construction records are included in exports.
    /// </summary>
    public sealed class ProjectDocumentChangeInventory
    {
        public IReadOnlyList<ProjectDocumentSectionChange> Sections { get; }
        public IReadOnlyList<string> AddedOwners { get; }
        public IReadOnlyList<string> RemovedOwners { get; }
        public IReadOnlyList<string> ChangedOwnerRecords { get; }
        public IReadOnlyList<string> ChangedPlacements { get; }
        public IReadOnlyList<string> ChangedValueRecords { get; }
        public bool HasChanges => Sections.Count!=0;
        public bool OnlyPlacementRecordsChanged => Sections.Count==1&&Sections[0].Name=="placements";
        public bool HasUnknownSectionChange => Sections.Any(s=>s.Kind==ProjectDocumentSectionKind.Unknown);
        public bool LogicalGraphRecordsChanged => Sections.Any(s=>s.Kind==ProjectDocumentSectionKind.LogicalGraph);
        public bool RequiresFreshRuntimeAcceptance => HasChanges;
        private ProjectDocumentChangeInventory(LabProject before,LabProject after)
        {
            using(var oldDocument=JsonDocument.Parse(ProjectPublicationPlan.Encode(before)))
            using(var newDocument=JsonDocument.Parse(ProjectPublicationPlan.Encode(after)))
            {
                var oldRoot=oldDocument.RootElement;
                var newRoot=newDocument.RootElement;
                var names=oldRoot.EnumerateObject().Select(p=>p.Name)
                    .Concat(newRoot.EnumerateObject().Select(p=>p.Name)).Distinct(StringComparer.Ordinal)
                    .OrderBy(n=>n,StringComparer.Ordinal);
                var changes=new List<ProjectDocumentSectionChange>();
                foreach(string name in names)
                {
                    string oldText=Section(oldRoot,name);
                    string newText=Section(newRoot,name);
                    if(!string.Equals(oldText,newText,StringComparison.Ordinal))
                        changes.Add(new ProjectDocumentSectionChange(name,oldText,newText));
                }
                Sections=changes.AsReadOnly();
                var oldOwners=OwnerRecords(oldRoot);
                var newOwners=OwnerRecords(newRoot);
                AddedOwners=ReadOnly(newOwners.Keys.Except(oldOwners.Keys,StringComparer.Ordinal));
                RemovedOwners=ReadOnly(oldOwners.Keys.Except(newOwners.Keys,StringComparer.Ordinal));
                ChangedOwnerRecords=ReadOnly(oldOwners.Keys.Intersect(newOwners.Keys,StringComparer.Ordinal)
                    .Where(id=>oldOwners[id]!=newOwners[id]));
                ChangedPlacements=ChangedMap(oldRoot,newRoot,"placements");
                ChangedValueRecords=ChangedMap(oldRoot,newRoot,"values");
            }
        }
        public static ProjectDocumentChangeInventory Inspect(LabProject before,LabProject after)
        {
            return new ProjectDocumentChangeInventory(before,after);
        }
        internal static ProjectDocumentSectionKind Classify(string name)
        {
            switch(name)
            {
                case "kind":
                case "schemaVersion":
                case "appVersion":
                case "title": return ProjectDocumentSectionKind.Metadata;
                case "components":
                case "nets": return ProjectDocumentSectionKind.LogicalGraph;
                case "placements": return ProjectDocumentSectionKind.Placement;
                case "physicalNetwork": return ProjectDocumentSectionKind.PhysicalConstruction;
                case "breadboards":
                case "boardMounts": return ProjectDocumentSectionKind.Board;
                case "breadboardSeats": return ProjectDocumentSectionKind.Contact;
                case "wireRoutes":
                case "breadboardJumpers":
                case "automaticCableMode": return ProjectDocumentSectionKind.Routing;
                case "dcSupply":
                case "generator":
                case "scope":
                case "instrumentLayout":
                case "probeLoading": return ProjectDocumentSectionKind.Instrument;
                case "ambientCelsius":
                case "values": return ProjectDocumentSectionKind.Parameter;
                case "state": return ProjectDocumentSectionKind.SavedRuntimeState;
                case "modelVersions": return ProjectDocumentSectionKind.ModelCompatibility;
                default: return ProjectDocumentSectionKind.Unknown;
            }
        }
        private static string Section(JsonElement root,string name)
        {
            return root.TryGetProperty(name,out var value)?value.GetRawText():"";
        }
        private static IReadOnlyList<string> ReadOnly(IEnumerable<string> names)
        {
            return Array.AsReadOnly(names.OrderBy(n=>n,StringComparer.Ordinal).ToArray());
        }
        private static Dictionary<string,string> OwnerRecords(JsonElement root)
        {
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var component in root.GetProperty("components").EnumerateArray())
                result.Add(component.GetProperty("id").GetString(),component.GetRawText());
            return result;
        }
        private static Dictionary<string,string> Map(JsonElement root,string name)
        {
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var property in root.GetProperty(name).EnumerateObject())
                result.Add(property.Name,property.Value.GetRawText());
            return result;
        }
        private static IReadOnlyList<string> ChangedMap(JsonElement before,JsonElement after,string name)
        {
            var oldMap=Map(before,name);
            var newMap=Map(after,name);
            return ReadOnly(oldMap.Keys.Concat(newMap.Keys).Distinct(StringComparer.Ordinal)
                .Where(id=>!oldMap.TryGetValue(id,out var oldValue)||
                    !newMap.TryGetValue(id,out var newValue)||oldValue!=newValue));
        }
        public void RequireOnlySections(IEnumerable<string> allowedSections)
        {
            if(allowedSections==null) throw new ArgumentNullException(nameof(allowedSections));
            var names=allowedSections.Take(65).ToArray();
            if(names.Length>64||names.Any(string.IsNullOrWhiteSpace)||names.Any(n=>n.Length>160))
                throw new ArgumentException("A bounded explicit list of permitted document sections is required.");
            var permitted=new HashSet<string>(names,StringComparer.Ordinal);
            var unexpected=Sections.Where(s=>!permitted.Contains(s.Name)).Select(s=>s.Name).ToArray();
            if(unexpected.Length!=0)
                throw new ArgumentException("Operation changed document records outside its contract: "+string.Join(", ",unexpected));
        }
        public string SectionCsv()
        {
            var text=new StringBuilder("section,kind,before_characters,after_characters,before_sha256,after_sha256\n");
            foreach(var section in Sections)
                text.Append('"').Append(section.Name.Replace("\"","\"\"")).Append("\",")
                    .Append(section.Kind).Append(',')
                    .Append(section.BeforeCharacters.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(section.AfterCharacters.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(section.BeforeDigest).Append(',').Append(section.AfterDigest).Append('\n');
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder("Canonical document change inventory\n");
            text.Append("Changed sections: ").AppendLine(Sections.Count.ToString(CultureInfo.InvariantCulture));
            foreach(var section in Sections)
                text.Append(section.Name).Append(" — ").AppendLine(section.Kind.ToString());
            text.Append("Added owners: ").AppendLine(string.Join(", ",AddedOwners));
            text.Append("Removed owners: ").AppendLine(string.Join(", ",RemovedOwners));
            text.Append("Changed owner records: ").AppendLine(string.Join(", ",ChangedOwnerRecords));
            text.Append("Changed placements: ").AppendLine(string.Join(", ",ChangedPlacements));
            text.Append("Changed value records: ").AppendLine(string.Join(", ",ChangedValueRecords));
            text.AppendLine("Record-level differences only; a placement-only edit is not proof of identical conductor geometry, accepted solver state or mechanical safety. Runtime acceptance remains separate.");
            return text.ToString();
        }
    }
}
