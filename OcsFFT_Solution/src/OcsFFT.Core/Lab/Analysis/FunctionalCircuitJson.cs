using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class FunctionalCircuitJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required string Kind { get; set; }
            public required List<RetainedPhysicalScalar> Coefficients { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,
            MaxDepth=12,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(FunctionalCircuitDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var record=new Record {
                Version=1,
                Law=FunctionalCircuitDesign.Law,
                Id=design.Id,
                Kind=design.Kind.ToString(),
                Coefficients=design.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            };
            string text=JsonSerializer.Serialize(record,Options);
            if(text.Length>262144) throw new ArgumentException("Complete functional design exceeds interchange budget.");
            return text;
        }
        public static FunctionalCircuitDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>262144)
                throw new ArgumentException("Bounded complete functional design required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12});
                Unique(parsed.RootElement);
                Require(parsed.RootElement,"Version","Law","Id","Kind","Coefficients");
                var array=parsed.RootElement.GetProperty("Coefficients");
                if(array.ValueKind!=JsonValueKind.Array) throw new ArgumentException("Complete coefficient array required.");
                foreach(var item in array.EnumerateArray())
                    Require(item,"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent");
                var r=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing functional design.");
                if(r.Version!=1||r.Law!=FunctionalCircuitDesign.Law)
                    throw new ArgumentException("Unknown functional circuit law/version.");
                if(!Enum.TryParse<FunctionalCircuitKind>(r.Kind,false,out var kind)||!Enum.IsDefined(kind)||kind.ToString()!=r.Kind)
                    throw new ArgumentException("Exact known functional circuit token required; numeric enum aliases are refused.");
                if(r.Coefficients==null||r.Coefficients.Count!=FunctionalCircuitDesign.Rules.Count||r.Coefficients.Any(p=>p==null))
                    throw new ArgumentException("Complete independent attributed coefficient inventory required.");
                var values=new List<ParameterSpec>();
                foreach(var p in r.Coefficients)
                {
                    var rule=FunctionalCircuitDesign.Rules.SingleOrDefault(v=>v.Key==p.Name)
                        ??throw new ArgumentException("Unknown coefficient: "+p.Name);
                    values.Add(p.RequireExact(rule.Unit));
                }
                return new FunctionalCircuitDesign(r.Id,kind,values);
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete design; no partial graph or coefficient adoption.",error);
            }
        }
        private static void Require(JsonElement element,params string[] names)
        {
            if(element.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Original complete object required.");
            foreach(string name in names)
                if(!element.TryGetProperty(name,out _)) throw new ArgumentException("Missing original field: "+name);
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in element.EnumerateObject())
                {
                    if(!seen.Add(field.Name)) throw new ArgumentException("Duplicate complete design field: "+field.Name);
                    Unique(field.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
}
