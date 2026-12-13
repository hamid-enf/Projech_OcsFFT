using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class DiscreteDocumentCheck
    {
        public string ExpectedSha256 { get; }
        public string ActualSha256 { get; }
        public long ByteCount { get; }
        public bool Matches { get { return ExpectedSha256==ActualSha256; } }
        public bool LooksLikeLfsPointer { get; }
        public bool LooksLikePdf { get; }
        public string Status
        {
            get
            {
                if(LooksLikeLfsPointer) return "REJECTED: Git LFS pointer, not source document bytes";
                return Matches?"Digest matches supplied assertion; authorship/content NOT authenticated":"DIGEST MISMATCH: wrong document or revision";
            }
        }
        private DiscreteDocumentCheck(byte[] bytes,string expected)
        {
            ByteCount=bytes.LongLength;
            ExpectedSha256=expected;
            ActualSha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            string head=Encoding.ASCII.GetString(bytes,0,Math.Min(bytes.Length,160));
            LooksLikeLfsPointer=head.StartsWith("version https://git-lfs.github.com/spec/v1",StringComparison.Ordinal);
            LooksLikePdf=head.StartsWith("%PDF-",StringComparison.Ordinal);
        }
        public static DiscreteDocumentCheck FromBytes(byte[] bytes,string expected)
        {
            if(bytes==null||bytes.Length==0||bytes.Length>64*1024*1024)
                throw new ArgumentException("Source byte inspection requires a nonempty document up to 64 MiB.");
            if(expected==null||expected.Length!=64||expected.Any(c=>!Uri.IsHexDigit(c)))
                throw new ArgumentException("An explicit 64-digit expected SHA-256 is required.");
            return new DiscreteDocumentCheck(bytes,expected.ToLowerInvariant());
        }
        public static DiscreteDocumentCheck FromFile(string path,string expected)
        {
            var info=new FileInfo(path);
            if(!info.Exists||info.Length<=0||info.Length>64*1024*1024)
                throw new ArgumentException("Select a nonempty original document up to 64 MiB; nothing is downloaded.");
            return FromBytes(File.ReadAllBytes(path),expected);
        }
    }

    public sealed class DiscreteShelfEntry
    {
        public DiscreteSourceDefinition Definition { get; }
        public string Identity { get { return Definition.Identity; } }
        public string DisplayName { get { return Definition.Manufacturer+" · "+Definition.PartNumber+" · "+Definition.Technology; } }
        public DiscreteDocumentCheck ElectricalCheck { get; private set; }
        public DiscreteDocumentCheck MechanicalCheck { get; private set; }
        public bool BothDocumentDigestsMatched
        {
            get { return Good(ElectricalCheck)&&Good(MechanicalCheck); }
        }
        internal DiscreteShelfEntry(DiscreteSourceDefinition definition)
        {
            Definition=definition??throw new ArgumentNullException(nameof(definition));
        }
        private static bool Good(DiscreteDocumentCheck check)
        {
            return check!=null&&check.Matches&&!check.LooksLikeLfsPointer;
        }
        public DiscreteDocumentCheck InspectElectrical(string path)
        {
            ElectricalCheck=DiscreteDocumentCheck.FromFile(path,Definition.ElectricalSha256);
            return ElectricalCheck;
        }
        public DiscreteDocumentCheck InspectMechanical(string path)
        {
            MechanicalCheck=DiscreteDocumentCheck.FromFile(path,Definition.MechanicalSha256);
            return MechanicalCheck;
        }
        public string Describe()
        {
            var text=new StringBuilder(Definition.Describe());
            text.AppendLine();
            text.AppendLine("LOCAL DOCUMENT CHECKS — volatile, never restored as verified from a project");
            AppendCheck(text,"Electrical",ElectricalCheck);
            AppendCheck(text,"Mechanical",MechanicalCheck);
            text.AppendLine("Matching bytes prove only equality to the submitted digest. They do not validate document ownership, transcription, supported operating range, renderer fidelity or manufacturer endorsement.");
            return text.ToString();
        }
        private static void AppendCheck(StringBuilder text,string label,DiscreteDocumentCheck check)
        {
            text.Append(label).Append(": ");
            if(check==null)
            {
                text.AppendLine("original bytes not inspected in this session");
                return;
            }
            text.AppendLine(check.Status);
            text.Append("Actual SHA-256: ").AppendLine(check.ActualSha256);
            text.Append("Bytes: ").Append(check.ByteCount).Append("; PDF header: ").AppendLine(check.LooksLikePdf?"yes (not full PDF validation)":"no");
        }
    }

    /// <summary>A bounded, owner-controlled session shelf. Import is atomic;
    /// conflict never silently overwrites another exact ordering identity.</summary>
    public sealed class DiscreteSourceShelf
    {
        public const int MaximumEntries=256;
        public const int MaximumShelfCharacters=4*1024*1024;
        private readonly SortedDictionary<string,DiscreteShelfEntry> _entries=new SortedDictionary<string,DiscreteShelfEntry>(StringComparer.Ordinal);
        public int Count { get { return _entries.Count; } }
        public IReadOnlyList<DiscreteShelfEntry> Entries
        {
            get { return new ReadOnlyCollection<DiscreteShelfEntry>(_entries.Values.ToList()); }
        }
        public DiscreteShelfEntry Find(string identity)
        {
            if(identity==null) return null;
            _entries.TryGetValue(identity,out var entry);
            return entry;
        }
        public DiscreteShelfEntry Add(DiscreteSourceDefinition definition)
        {
            if(definition==null) throw new ArgumentNullException(nameof(definition));
            var existing=Find(definition.Identity);
            if(existing!=null)
            {
                if(existing.Definition.Sha256!=definition.Sha256)
                    throw new ArgumentException("Conflicting definition for exact identity "+definition.Identity+". Remove the previous session entry explicitly before adopting a different revision.");
                return existing;
            }
            if(Count>=MaximumEntries) throw new ArgumentException("Session source shelf is full (256 exact identities).");
            var entry=new DiscreteShelfEntry(definition);
            _entries.Add(definition.Identity,entry);
            return entry;
        }
        public DiscreteShelfEntry ReplaceReviewed(DiscreteSourceDefinition expected,DiscreteSourceDefinition replacement)
        {
            if(expected==null||replacement==null||expected.Identity!=replacement.Identity)
                throw new ArgumentException("Reviewed replacement must retain the exact manufacturer/ordering-number identity.");
            var current=Find(expected.Identity);
            if(current==null||current.Definition.Sha256!=expected.Sha256)
                throw new ArgumentException("Session identity changed since review. Reopen the current entry before replacing it.");
            if(replacement.Network==null||expected.BaseDefinition!=replacement.BaseDefinition
                ||expected.MechanicalSha256!=replacement.MechanicalSha256||expected.ElectricalSha256!=replacement.ElectricalSha256)
                throw new ArgumentException("Native-topology attachment cannot silently replace the selected package/base/source documents.");
            var before=expected.Footprint; var after=replacement.Footprint;
            if(before.PackageId!=after.PackageId||before.Style!=after.Style||before.BodyLengthM!=after.BodyLengthM
                ||before.BodyWidthM!=after.BodyWidthM||before.BodyHeightM!=after.BodyHeightM
                ||before.PinPitchM!=after.PinPitchM||before.LeadDiameterM!=after.LeadDiameterM)
                throw new ArgumentException("Reviewed topology replacement must retain every declared mechanical dimension and seating pitch.");
            var oldLabel=expected.CreateValue().Primary; var newLabel=replacement.CreateValue().Primary;
            if(oldLabel.Unit!=newLabel.Unit||oldLabel.Min!=newLabel.Min||oldLabel.Typ!=newLabel.Typ||oldLabel.Max!=newLabel.Max)
                throw new ArgumentException("Topology attachment cannot silently rewrite the source identity's nominal label or tolerance bounds.");
            var entry=new DiscreteShelfEntry(replacement);
            _entries[expected.Identity]=entry;
            return entry;
        }
        public bool Remove(string identity)
        {
            return identity!=null&&_entries.Remove(identity);
        }
        public IReadOnlyList<DiscreteShelfEntry> Search(DiscreteFamily family,string query)
        {
            query=(query??"").Trim();
            var result=new List<DiscreteShelfEntry>();
            foreach(var entry in _entries.Values)
            {
                var definition=entry.Definition;
                if(definition.Family!=family) continue;
                string searchable=entry.DisplayName+" "+definition.BaseDefinition+" "+definition.Footprint.PackageId;
                if(query.Length!=0&&searchable.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0) continue;
                result.Add(entry);
            }
            return result.AsReadOnly();
        }
        public int Import(string json)
        {
            if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumShelfCharacters)
                throw new ArgumentException("Import requires nonempty bounded source JSON up to 4 Mi characters.");
            var pending=new List<DiscreteSourceDefinition>();
            using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=16}))
            {
                var root=document.RootElement;
                if(root.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Expected source definition or shelf object.");
                if(root.TryGetProperty("manufacturer",out _)) pending.Add(DiscreteSourceDefinition.Parse(json));
                else
                {
                    var seen=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var property in root.EnumerateObject())
                        if((property.Name!="shelfVersion"&&property.Name!="definitions")||!seen.Add(property.Name))
                            throw new ArgumentException("Unknown or duplicate source shelf field.");
                    if(seen.Count!=2||root.GetProperty("shelfVersion").GetInt32()!=1)
                        throw new ArgumentException("Unsupported source shelf version or missing definitions.");
                    var definitions=root.GetProperty("definitions");
                    if(definitions.ValueKind!=JsonValueKind.Array||definitions.GetArrayLength()>MaximumEntries)
                        throw new ArgumentException("Source shelf requires an array of at most 256 definitions.");
                    foreach(var item in definitions.EnumerateArray()) pending.Add(DiscreteSourceDefinition.Parse(item.GetRawText()));
                }
            }
            var staged=new Dictionary<string,DiscreteSourceDefinition>(StringComparer.Ordinal);
            foreach(var definition in pending)
            {
                if(staged.ContainsKey(definition.Identity)) throw new ArgumentException("Duplicate exact identity within import: "+definition.Identity);
                staged.Add(definition.Identity,definition);
                var existing=Find(definition.Identity);
                if(existing!=null&&existing.Definition.Sha256!=definition.Sha256)
                    throw new ArgumentException("Import conflicts with session identity: "+definition.Identity+". No entries were added.");
            }
            int added=staged.Keys.Count(key=>!_entries.ContainsKey(key));
            if(Count+added>MaximumEntries) throw new ArgumentException("Import would exceed the 256-entry shelf budget. No entries were added.");
            foreach(var definition in staged.Values) Add(definition);
            return added;
        }
        public string Export()
        {
            var text=new StringBuilder();
            text.Append("{\"shelfVersion\":1,\"definitions\":[");
            bool first=true;
            foreach(var entry in _entries.Values)
            {
                if(!first) text.Append(',');
                text.Append(entry.Definition.Json);
                first=false;
            }
            text.Append("]}");
            if(text.Length>MaximumShelfCharacters) throw new ArgumentException("Export exceeds bounded shelf document size; export individual definitions instead.");
            return text.ToString();
        }
        public int ImportProject(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var unique=new SortedDictionary<string,DiscreteSourceDefinition>(StringComparer.Ordinal);
            foreach(var component in project.Graph.Components)
            {
                if(!project.Values.TryGet(component.Id,out var value)||value.SourceDefinition==null) continue;
                var definition=value.SourceDefinition;
                definition.RequireBase(component.Definition);
                if(unique.TryGetValue(definition.Identity,out var prior)&&prior.Sha256!=definition.Sha256)
                    throw new ArgumentException("Project contains conflicting source revisions of exact identity "+definition.Identity+"; choose one explicitly, not by iteration order.");
                unique[definition.Identity]=definition;
            }
            string json="{\"shelfVersion\":1,\"definitions\":["+string.Join(",",unique.Values.Select(v=>v.Json))+"]}";
            return Import(json);
        }
    }
}
