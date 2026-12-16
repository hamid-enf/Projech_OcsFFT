using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Portable document history, never a runnable solver checkpoint. Integrity
    /// hashes detect accidental edits; they do not authenticate a file's author.
    /// Opening an archive does not publish a document or move a journal cursor.
    /// </summary>
    public sealed class ProjectHistoryArchive
    {
        public const string Format="ocsfft.document-history";
        public const int Version=1;
        public const int MaximumEnvelopeCharacters=67108864;
        private readonly ReadOnlyCollection<ProjectPublicationPlan> _entries;
        private readonly string _current;
        public IReadOnlyList<ProjectPublicationPlan> Entries => _entries;
        public int Cursor { get; }
        public long Revision { get; }
        public int UndoCount => Cursor;
        public int RedoCount => _entries.Count-Cursor;
        public long RetainedCharacters { get; }
        public string CurrentFingerprint { get; }
        internal ProjectHistoryArchive(IEnumerable<ProjectPublicationPlan> entries,int cursor,
            long revision,LabProject current)
        {
            if(entries==null) throw new ArgumentNullException(nameof(entries));
            if(cursor<0) throw new ArgumentOutOfRangeException(nameof(cursor));
            if(revision<0||revision==long.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(revision),"Archive revision must leave room for a future acknowledgement.");
            var items=new List<ProjectPublicationPlan>();
            long budget=0;
            foreach(var plan in entries)
            {
                if(items.Count==ProjectPublicationJournal.MaximumEntries)
                    throw new ArgumentException("Archive exceeds history entry budget.");
                if(plan==null) throw new ArgumentException("Archive contains a null publication plan.");
                if(!plan.ChangesDocument) throw new ArgumentException("Archive cannot contain no-op history entries.");
                budget=checked(budget+plan.RetainedCharacters);
                if(budget>ProjectPublicationJournal.MaximumRetainedCharacters)
                    throw new ArgumentException("Archive exceeds retained document character budget.");
                if(items.Count!=0&&!items[items.Count-1].MatchesAfter(plan.Before()))
                    throw new ArgumentException("Archive history chain has a discontinuity.");
                items.Add(plan);
            }
            if(cursor>items.Count) throw new ArgumentOutOfRangeException(nameof(cursor));
            if(revision<items.Count)
                throw new ArgumentException("Archive revision cannot precede its accepted entry count.");
            _current=ProjectPublicationPlan.Encode(current);
            if(items.Count!=0)
            {
                var expected=cursor==0?items[0].Before():items[cursor-1].After();
                if(!string.Equals(_current,ProjectPublicationPlan.Encode(expected),StringComparison.Ordinal))
                    throw new ArgumentException("Archive current document does not match its replay cursor.");
            }
            _entries=items.AsReadOnly();
            Cursor=cursor;
            Revision=revision;
            RetainedCharacters=budget;
            CurrentFingerprint=Fingerprint(_current);
        }
        private static string Fingerprint(string text)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
        public LabProject Current()
        {
            var read=LabProject.FromJson(_current);
            if(!read.Ok) throw new InvalidOperationException("Private archive document cannot reopen: "+read.Detail);
            return read.Project;
        }
        public bool MatchesCurrent(LabProject authoritative)
        {
            return string.Equals(_current,ProjectPublicationPlan.Encode(authoritative),StringComparison.Ordinal);
        }
        public string ToJson()
        {
            using(var stream=new MemoryStream())
            {
                using(var writer=new Utf8JsonWriter(stream,new JsonWriterOptions { Indented=true }))
                {
                    writer.WriteStartObject();
                    writer.WriteString("format",Format);
                    writer.WriteNumber("version",Version);
                    writer.WriteNumber("revision",Revision);
                    writer.WriteNumber("cursor",Cursor);
                    writer.WriteString("current",_current);
                    writer.WriteString("currentSha256",CurrentFingerprint);
                    writer.WriteStartArray("entries");
                    foreach(var plan in _entries)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("label",plan.Label);
                        writer.WriteString("before",ProjectPublicationPlan.Encode(plan.Before()));
                        writer.WriteString("after",ProjectPublicationPlan.Encode(plan.After()));
                        writer.WriteString("beforeSha256",plan.BeforeFingerprint);
                        writer.WriteString("afterSha256",plan.AfterFingerprint);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }
                string text=Encoding.UTF8.GetString(stream.ToArray());
                if(text.Length>MaximumEnvelopeCharacters)
                    throw new ArgumentException("Serialized history archive exceeds envelope budget.");
                return text;
            }
        }
        private static Dictionary<string,JsonElement> Fields(JsonElement element,params string[] allowed)
        {
            if(element.ValueKind!=JsonValueKind.Object)
                throw new ArgumentException("History archive object required.");
            var names=new HashSet<string>(allowed,StringComparer.Ordinal);
            var result=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var property in element.EnumerateObject())
            {
                if(!names.Contains(property.Name))
                    throw new ArgumentException("Unknown history archive field: "+property.Name);
                if(!result.TryAdd(property.Name,property.Value))
                    throw new ArgumentException("Duplicate history archive field: "+property.Name);
            }
            foreach(string name in allowed)
                if(!result.ContainsKey(name)) throw new ArgumentException("Missing history archive field: "+name);
            return result;
        }
        private static string Text(Dictionary<string,JsonElement> fields,string name,int maximum)
        {
            var value=fields[name];
            if(value.ValueKind!=JsonValueKind.String)
                throw new ArgumentException("History archive string required: "+name);
            string text=value.GetString();
            if(text.Length>maximum) throw new ArgumentException("History archive field exceeds budget: "+name);
            return text;
        }
        private static long Integer(Dictionary<string,JsonElement> fields,string name)
        {
            var value=fields[name];
            if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt64(out long number))
                throw new ArgumentException("History archive exact integer required: "+name);
            return number;
        }
        private static LabProject Document(Dictionary<string,JsonElement> fields,string name,string hashName)
        {
            string text=Text(fields,name,ProjectPublicationPlan.MaximumDocumentCharacters);
            string hash=Text(fields,hashName,64);
            if(hash.Length!=64||hash.Any(c=>!(c>='0'&&c<='9'||c>='A'&&c<='F')))
                throw new ArgumentException("History archive uppercase SHA256 required: "+hashName);
            if(!string.Equals(hash,Fingerprint(text),StringComparison.Ordinal))
                throw new ArgumentException("History archive checksum mismatch: "+name);
            var read=LabProject.FromJson(text);
            if(!read.Ok) throw new ArgumentException("History archive document cannot reopen: "+read.Detail);
            if(!string.Equals(text,ProjectPublicationPlan.Encode(read.Project),StringComparison.Ordinal))
                throw new ArgumentException("History archive document is not canonical: "+name);
            return read.Project;
        }
        public static ProjectHistoryArchive FromJson(string text)
        {
            if(text==null) throw new ArgumentNullException(nameof(text));
            if(text.Length==0||text.Length>MaximumEnvelopeCharacters)
                throw new ArgumentException("History archive envelope is empty or oversized.");
            try
            {
                using(var document=JsonDocument.Parse(text,new JsonDocumentOptions { MaxDepth=16 }))
                {
                    var root=Fields(document.RootElement,"format","version","revision","cursor","current","currentSha256","entries");
                    if(Text(root,"format",64)!=Format||Integer(root,"version")!=Version)
                        throw new ArgumentException("Unsupported history archive format or version.");
                    long revision=Integer(root,"revision");
                    long cursor=Integer(root,"cursor");
                    if(cursor<0||cursor>ProjectPublicationJournal.MaximumEntries)
                        throw new ArgumentException("History archive cursor out of bounds.");
                    var array=root["entries"];
                    if(array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()>ProjectPublicationJournal.MaximumEntries)
                        throw new ArgumentException("History archive bounded entry array required.");
                    var current=Document(root,"current","currentSha256");
                    var entries=new List<ProjectPublicationPlan>();
                    long budget=0;
                    foreach(var element in array.EnumerateArray())
                    {
                        var fields=Fields(element,"label","before","after","beforeSha256","afterSha256");
                        string label=Text(fields,"label",300);
                        ProjectPublicationPlan.RequireLabel(label);
                        var before=Document(fields,"before","beforeSha256");
                        var after=Document(fields,"after","afterSha256");
                        var plan=new ProjectPublicationPlan(label,before,after);
                        budget=checked(budget+plan.RetainedCharacters);
                        if(budget>ProjectPublicationJournal.MaximumRetainedCharacters)
                            throw new ArgumentException("History archive retained character budget exceeded.");
                        entries.Add(plan);
                    }
                    return new ProjectHistoryArchive(entries,(int)cursor,revision,current);
                }
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Invalid history archive JSON.",error);
            }
        }
        public string Describe()
        {
            return "Portable document history v"+Version.ToString(CultureInfo.InvariantCulture)+
                "\nRevision: "+Revision.ToString(CultureInfo.InvariantCulture)+
                "\nUndo entries: "+UndoCount.ToString(CultureInfo.InvariantCulture)+
                "; redo entries: "+RedoCount.ToString(CultureInfo.InvariantCulture)+
                "\nRetained document characters: "+RetainedCharacters.ToString(CultureInfo.InvariantCulture)+
                "\nCurrent SHA256: "+CurrentFingerprint+
                "\nContains full project documents; treat as sensitive project data. "+
                "Checksums are not signatures. Import requires exact current-document matching. "+
                "No solver trajectory, chart, selection or runtime acceptance is restored.";
        }
    }
}
