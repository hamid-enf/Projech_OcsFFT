using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>All-or-nothing reference-only adoption plan. Exact identity or
    /// source-ID conflicts are review failures, never silent replacement.</summary>
    public sealed class PartCatalogMerge
    {
        public PartNumberCatalog Existing { get; }
        public PartNumberCatalog Incoming { get; }
        public PartNumberCatalog Merged { get; }
        public IReadOnlyList<string> Conflicts { get; }
        public IReadOnlyList<PartReferenceComparison> ConflictingReferences { get; }
        public int AddedEntries { get; }
        public int IdenticalEntriesSkipped { get; }
        public bool CanAdopt { get { return Merged!=null&&Conflicts.Count==0; } }
        public PartCatalogMerge(PartNumberCatalog existing,PartNumberCatalog incoming)
        {
            Existing=existing??throw new ArgumentNullException(nameof(existing));
            Incoming=incoming??throw new ArgumentNullException(nameof(incoming));
            var conflicts=new List<string>();
            var comparisons=new List<PartReferenceComparison>();
            var entries=new List<PartNumberReference>(existing.Entries);
            var identities=new Dictionary<string,PartNumberReference>(StringComparer.Ordinal);
            var sources=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var entry in existing.Entries) identities.Add(entry.IdentityKey,entry);
            foreach(var source in existing.Sources) sources.Add(source.Id,SourceIdentity(source));
            foreach(var source in incoming.Sources)
            {
                string description=SourceIdentity(source);
                if(sources.TryGetValue(source.Id,out var prior)&&prior!=description)
                    conflicts.Add("Source ID '"+source.Id+"' has different metadata/content identity. No source receipt is overwritten.");
                else sources[source.Id]=description;
            }
            int added=0,skipped=0;
            foreach(var entry in incoming.Entries)
            {
                if(identities.TryGetValue(entry.IdentityKey,out var prior))
                {
                    if(PartReferenceExport.Manifest(prior)==PartReferenceExport.Manifest(entry)) skipped++;
                    else
                    {
                        conflicts.Add("Exact identity already exists with different source/facts: "+entry.IdentityKey+". Compare the two references; adoption does not replace built-in or session data.");
                        comparisons.Add(new PartReferenceComparison(prior,entry));
                    }
                }
                else
                {
                    identities.Add(entry.IdentityKey,entry);
                    entries.Add(entry);
                    added++;
                }
            }
            if(entries.Count>PartNumberCatalog.MaximumEntries) conflicts.Add("Merged catalog exceeds the 128-entry budget.");
            if(sources.Count>32) conflicts.Add("Merged catalog exceeds the 32-source budget.");
            if(incoming.Entries.Count==0) conflicts.Add("Incoming catalog contains no reference entries; an empty successful adoption is not manufactured.");
            AddedEntries=added;
            IdenticalEntriesSkipped=skipped;
            if(conflicts.Count==0)
            {
                try { Merged=PartNumberCatalog.Parse(Compose(entries)); }
                catch(ArgumentException ex) { conflicts.Add("Merged manifest refused: "+ex.Message); }
            }
            Conflicts=conflicts.AsReadOnly();
            ConflictingReferences=comparisons.AsReadOnly();
        }
        private static string SourceIdentity(PartEvidenceSource source)
        {
            return JsonSerializer.Serialize(new {source.Id,source.Publisher,source.Kind,source.Url,source.Revision,source.Sha256,source.License,source.LicenseUrl,source.RetrievedUtc});
        }
        public static string Compose(IReadOnlyList<PartNumberReference> entries)
        {
            if(entries==null||entries.Count>PartNumberCatalog.MaximumEntries) throw new ArgumentException("Reference entry budget exceeded.");
            var sourceRows=new List<JsonElement>();
            var entryRows=new List<JsonElement>();
            var sources=new Dictionary<string,string>(StringComparer.Ordinal);
            var identities=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in entries)
            {
                if(entry==null||!identities.Add(entry.IdentityKey)) throw new ArgumentException("Null/duplicate exact reference identity in catalog export.");
                using(var document=JsonDocument.Parse(PartReferenceExport.Manifest(entry)))
                {
                    var source=document.RootElement.GetProperty("sources")[0];
                    string identity=SourceIdentity(entry.Source);
                    if(sources.TryGetValue(entry.Source.Id,out var prior))
                    {
                        if(prior!=identity) throw new ArgumentException("Ambiguous source ID cannot be serialized as one receipt.");
                    }
                    else
                    {
                        sources.Add(entry.Source.Id,identity);
                        sourceRows.Add(source.Clone());
                    }
                    entryRows.Add(document.RootElement.GetProperty("entries")[0].Clone());
                }
            }
            if(sourceRows.Count>32) throw new ArgumentException("Reference source inventory exceeds 32 receipts.");
            string json=JsonSerializer.Serialize(new {schemaVersion=1,sources=sourceRows,entries=entryRows},new JsonSerializerOptions {WriteIndented=true});
            if(json.Length>1024*1024) throw new ArgumentException("Combined reference manifest exceeds one million characters.");
            return json;
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(CanAdopt?"REFERENCE ADOPTION PLAN — no conflicts recorded":"REFERENCE ADOPTION BLOCKED — nothing installed");
            text.Append("Existing manifest SHA-256: ").AppendLine(Existing.ManifestSha256);
            text.Append("Incoming manifest SHA-256: ").AppendLine(Incoming.ManifestSha256);
            text.Append("New identity candidates: ").Append(AddedEntries).Append("; identical records skipped: ").AppendLine(IdenticalEntriesSkipped.ToString());
            foreach(string conflict in Conflicts) text.Append("BLOCKED: ").AppendLine(conflict);
            foreach(var comparison in ConflictingReferences) text.AppendLine(comparison.ToText());
            text.AppendLine("Adoption applies only to the in-memory reference browser after explicit confirmation. It does not alter embedded files, a circuit project, supported solver parts, source settings, accepted V/I data or global graphics preferences. Persistence requires an explicit Save reference catalog action.");
            text.AppendLine("Identical-record detection uses the complete normalized reference manifest including metadata and array order; it is deliberately strict, not electrical equivalence or a family/suffix substitute matcher.");
            return text.ToString();
        }
    }
}
