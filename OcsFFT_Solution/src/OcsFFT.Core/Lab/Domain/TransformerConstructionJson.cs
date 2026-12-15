using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class TransformerConstructionJson
    {
        public sealed class Coefficient
        {
            public required string Name { get; set; }
            public required string Unit { get; set; }
            public required double Value { get; set; }
            public required double? MinimumValidity { get; set; }
            public required double? MaximumValidity { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public ScalarValidityRecord ValiditySupport { get; set; }
            public required string Source { get; set; }
            public required string Reference { get; set; }
            public required string Page { get; set; }
            public required string Revision { get; set; }
            public required double? UncertaintyPct { get; set; }
        }
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required string Style { get; set; }
            public required int WindingCount { get; set; }
            public required List<Coefficient> Parameters { get; set; }
        }
        private static JsonSerializerOptions Options => new JsonSerializerOptions {
            WriteIndented=true,MaxDepth=12,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(TransformerConstruction construction)
        {
            if(construction==null) throw new ArgumentNullException(nameof(construction));
            return JsonSerializer.Serialize(new Record {
                Version=1,Law="linear-reluctance-leakage-explicit-terminal-parasitics",Id=construction.Id,Style=construction.Style.ToString(),WindingCount=construction.WindingCount,
                Parameters=construction.Parameters.Select(p=>new Coefficient {
                    Name=p.Name,Unit=p.Unit,Value=p.Typ,MinimumValidity=p.Validity?.Min,MaximumValidity=p.Validity?.Max,ValiditySupport=ScalarValidityJson.Capture(p),
                    Source=p.Provenance.Source.ToString(),Reference=p.Provenance.Reference,Page=p.Provenance.PageOrFigure,Revision=p.Provenance.Revision,UncertaintyPct=p.Provenance.UncertaintyPct
                }).ToList()
            },Options);
        }
        public static TransformerConstruction Read(string json)
        {
            try { return ReadCore(json); }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete transformer construction; no partial adoption.",nameof(json),error);
            }
        }
        private static TransformerConstruction ReadCore(string json)
        {
            if(json==null||json.Length>131072) throw new ArgumentException("Transformer construction exceeds bounded input size.");
            using(var parsed=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=12})) Duplicates(parsed.RootElement);
            var record=JsonSerializer.Deserialize<Record>(json,Options)??throw new ArgumentException("Explicit transformer construction required.");
            if(record.Version!=1||record.Law!="linear-reluctance-leakage-explicit-terminal-parasitics") throw new ArgumentException("Unknown transformer construction schema or law.");
            if(record.Parameters==null||record.Parameters.Count>40||record.Parameters.Any(p=>p==null)) throw new ArgumentException("Bounded explicit transformer parameter array required.");
            var parameters=new List<ParameterSpec>();
            foreach(var row in record.Parameters)
            {
                if(string.IsNullOrWhiteSpace(row.Reference)||row.Reference.Length>4096||row.Page==null||row.Revision==null||row.Page.Length>4096||row.Revision.Length>4096)
                    throw new ArgumentException("Explicit bounded transformer provenance required.");
                if(row.UncertaintyPct.HasValue&&(!double.IsFinite(row.UncertaintyPct.Value)||row.UncertaintyPct<0)) throw new ArgumentException("Finite nonnegative uncertainty required.");
                var provenance=new Provenance(Named<SourceKind>(row.Source),row.Reference,row.Page,row.UncertaintyPct,row.Revision);
                var p=ParameterSpec.Exact(row.Name,row.Unit,row.Value,provenance);
                ScalarValidityJson.Restore(p,row.MinimumValidity,row.MaximumValidity,row.ValiditySupport);
                parameters.Add(p);
            }
            return new TransformerConstruction(record.Id,Named<TransformerBodyStyle>(record.Style),record.WindingCount,parameters);
        }
        public static bool Same(TransformerConstruction a,TransformerConstruction b)
        {
            if(ReferenceEquals(a,b)) return true;
            return a!=null&&b!=null&&Write(a)==Write(b);
        }
        private static T Named<T>(string text) where T:struct,Enum
        {
            if(!Enum.TryParse<T>(text,false,out var value)||!Enum.IsDefined(typeof(T),value)||value.ToString()!=text)
                throw new ArgumentException("Explicit transformer named enumeration required.");
            return value;
        }
        private static void Duplicates(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in element.EnumerateObject())
                {
                    if(!names.Add(field.Name)) throw new ArgumentException("Duplicate transformer construction property: "+field.Name);
                    Duplicates(field.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
            {
                if(element.GetArrayLength()>40) throw new ArgumentException("Transformer construction array exceeds budget.");
                foreach(var item in element.EnumerateArray()) Duplicates(item);
            }
        }
    }
}
