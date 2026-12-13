using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Strict bounded interchange for ordinary finite constitutive
    /// events. Parsing never mutates a session. Bind every row, then call the
    /// session's atomic ScheduleChanges transaction once.</summary>
    public sealed class TransientScheduleDocument
    {
        public const int MaximumUtf8Bytes=4*1024*1024;
        public const string Format="Circuit Laboratory finite-law schedule";
        public IReadOnlyList<TransientScheduleEntry> Entries { get; }

        public TransientScheduleDocument(IEnumerable<TransientScheduleEntry> entries)
        {
            if(entries==null) throw new ArgumentNullException(nameof(entries));
            var copy=new List<TransientScheduleEntry>();
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in entries)
            {
                if(entry==null||!ids.Add(entry.Id)) throw new ArgumentException("Schedule document has null rows or duplicate IDs.");
                if(copy.Count>=TransientSession.MaximumPendingChanges) throw new ArgumentException("Schedule document exceeds its event budget.");
                copy.Add(entry);
            }
            copy.Sort((a,b)=> { int order=a.TimeSeconds.CompareTo(b.TimeSeconds); return order!=0?order:string.CompareOrdinal(a.Id,b.Id); });
            Entries=copy.AsReadOnly();
        }

        public IReadOnlyList<TransientScheduledChange> Bind(IReadOnlyList<TransientScheduleTarget> targets)
        {
            if(targets==null) throw new ArgumentNullException(nameof(targets));
            var byOwner=new Dictionary<ComponentInstanceId,TransientScheduleTarget>();
            foreach(var target in targets)
            {
                if(target==null||byOwner.ContainsKey(target.Owner)) throw new ArgumentException("Compiled target identities are not unique.");
                byOwner.Add(target.Owner,target);
            }
            var changes=new List<TransientScheduledChange>(Entries.Count);
            foreach(var entry in Entries)
            {
                TransientScheduleTarget target;
                if(!byOwner.TryGetValue(entry.Owner,out target)) throw new ArgumentException("No schedulable compiled owner: "+entry.Owner);
                changes.Add(entry.Bind(target));
            }
            return changes.AsReadOnly();
        }

        public static TransientScheduleDocument FromChanges(IEnumerable<TransientScheduledChange> changes)
        {
            if(changes==null) throw new ArgumentNullException(nameof(changes));
            var entries=new List<TransientScheduleEntry>();
            foreach(var change in changes)
            {
                if(entries.Count>=TransientSession.MaximumPendingChanges) throw new ArgumentException("Schedule export exceeds its event budget.");
                entries.Add(TransientScheduleEntry.FromChange(change));
            }
            return new TransientScheduleDocument(entries);
        }

        public string ToJson()
        {
            using(var stream=new MemoryStream())
            {
                using(var writer=new Utf8JsonWriter(stream,new JsonWriterOptions {Indented=true}))
                {
                    writer.WriteStartObject();
                    writer.WriteString("format",Format);
                    writer.WriteNumber("version",1);
                    writer.WriteStartArray("events");
                    foreach(var entry in Entries)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("id",entry.Id);
                        writer.WriteNumber("timeSeconds",entry.TimeSeconds);
                        writer.WriteString("owner",entry.Owner.Value);
                        writer.WriteString("kind",entry.Kind.ToString());
                        writer.WriteString("terminalA",entry.TerminalA.Value);
                        writer.WriteString("terminalB",entry.TerminalB.Value);
                        writer.WriteNumber("value",entry.Value);
                        writer.WriteString("unit",entry.Unit);
                        if(entry.SeriesResistanceOhms.HasValue) writer.WriteNumber("seriesResistanceOhms",entry.SeriesResistanceOhms.Value);
                        else writer.WriteNull("seriesResistanceOhms");
                        writer.WriteString("description",entry.Description);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }
                if(stream.Length>MaximumUtf8Bytes) throw new ArgumentException("Schedule JSON exceeds its byte budget.");
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static TransientScheduleDocument Parse(string json)
        {
            if(json==null||json.Length>MaximumUtf8Bytes||Encoding.UTF8.GetByteCount(json)>MaximumUtf8Bytes)
                throw new ArgumentException("Schedule JSON is missing or exceeds its byte budget.");
            try
            {
                using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=8}))
                {
                    var root=document.RootElement;
                    Fields(root,new[]{"format","version","events"});
                    if(Text(root,"format",100)!=Format||root.GetProperty("version").ValueKind!=JsonValueKind.Number
                        ||!root.GetProperty("version").TryGetInt32(out int version)||version!=1)
                        throw new ArgumentException("Unsupported schedule format/version.");
                    var events=root.GetProperty("events");
                    if(events.ValueKind!=JsonValueKind.Array||events.GetArrayLength()>TransientSession.MaximumPendingChanges)
                        throw new ArgumentException("Schedule events must be a bounded array.");
                    var entries=new List<TransientScheduleEntry>();
                    foreach(var row in events.EnumerateArray()) entries.Add(ReadEntry(row));
                    return new TransientScheduleDocument(entries);
                }
            }
            catch(JsonException ex) { throw new ArgumentException("Malformed schedule JSON: "+ex.Message,ex); }
        }

        private static TransientScheduleEntry ReadEntry(JsonElement row)
        {
            Fields(row,new[]{"id","timeSeconds","owner","kind","terminalA","terminalB","value","unit","seriesResistanceOhms","description"});
            string name=Text(row,"kind",32);
            ElementKind kind;
            if(name=="Resistor") kind=ElementKind.Resistor;
            else if(name=="VoltageSource") kind=ElementKind.VoltageSource;
            else if(name=="CurrentSource") kind=ElementKind.CurrentSource;
            else throw new ArgumentException("Schedule kind is not an ordinary finite resistor/source law.");
            var series=row.GetProperty("seriesResistanceOhms");
            double? resistance=series.ValueKind==JsonValueKind.Null?(double?)null:Number(row,"seriesResistanceOhms");
            var entry=new TransientScheduleEntry(Text(row,"id",160),Number(row,"timeSeconds"),
                new ComponentInstanceId(Text(row,"owner",512)),kind,new NetId(Text(row,"terminalA",512)),new NetId(Text(row,"terminalB",512)),
                Number(row,"value"),resistance,Text(row,"description",4096,true));
            if(Text(row,"unit",16)!=entry.Unit) throw new ArgumentException("Schedule unit does not match its element kind.");
            return entry;
        }

        private static void Fields(JsonElement element,string[] expected)
        {
            if(element.ValueKind!=JsonValueKind.Object) throw new ArgumentException("A schedule row must be a JSON object.");
            var names=new HashSet<string>(expected,StringComparer.Ordinal);
            foreach(var property in element.EnumerateObject())
                if(!names.Remove(property.Name)) throw new ArgumentException("Unknown or duplicate schedule property: "+property.Name);
            if(names.Count!=0) throw new ArgumentException("Schedule object is missing required properties.");
        }

        private static string Text(JsonElement row,string name,int maximum,bool allowEmpty=false)
        {
            var value=row.GetProperty(name);
            if(value.ValueKind!=JsonValueKind.String) throw new ArgumentException("Schedule field "+name+" must be text.");
            string text=value.GetString();
            if(text.Length>maximum||(!allowEmpty&&string.IsNullOrWhiteSpace(text)))
                throw new ArgumentException("Schedule field "+name+" has invalid text length.");
            return text;
        }

        private static double Number(JsonElement row,string name)
        {
            var value=row.GetProperty(name);
            if(value.ValueKind!=JsonValueKind.Number||!value.TryGetDouble(out double number)||!double.IsFinite(number))
                throw new ArgumentException("Schedule field "+name+" must be a finite JSON number.");
            return number;
        }
    }
}
