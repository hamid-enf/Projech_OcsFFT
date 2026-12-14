using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class SwitchedPowerStageJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required string Topology { get; set; }
            public required List<RetainedPhysicalScalar> Coefficients { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,
            MaxDepth=12,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(SwitchedPowerStageDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var record=new Record {
                Version=1,
                Law=SwitchedPowerStageDesign.Law,
                Id=design.Id,
                Topology=design.Topology.ToString(),
                Coefficients=design.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            };
            var text=JsonSerializer.Serialize(record,Options);
            if(text.Length>131072) throw new ArgumentException("Stage design exceeds bounded interchange budget.");
            return text;
        }
        public static SwitchedPowerStageDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>131072) throw new ArgumentException("Complete bounded stage-design record required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12});
                Unique(parsed.RootElement);
                if(!parsed.RootElement.TryGetProperty("Coefficients",out var coefficients)||coefficients.ValueKind!=JsonValueKind.Array)
                    throw new ArgumentException("Complete original attributed coefficient inventory required.");
                foreach(var item in coefficients.EnumerateArray())
                {
                    if(item.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Original attributed coefficient object required.");
                    foreach(string field in new[] {"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent"})
                        if(!item.TryGetProperty(field,out _)) throw new ArgumentException("Missing original stage scalar field: "+field);
                }
                var record=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing stage record.");
                if(record.Version!=1||record.Law!=SwitchedPowerStageDesign.Law)
                    throw new ArgumentException("Unknown exact stage law/version.");
                if(!Enum.TryParse<SwitchedPowerTopology>(record.Topology,out var topology)||!Enum.IsDefined(topology)||record.Topology!=topology.ToString())
                    throw new ArgumentException("Unknown exact switched topology identity.");
                if(record.Coefficients==null||record.Coefficients.Count!=SwitchedPowerStageDesign.Rules.Count||record.Coefficients.Any(p=>p==null))
                    throw new ArgumentException("Complete actual independent stage coefficients required.");
                var values=new List<ParameterSpec>();
                foreach(var scalar in record.Coefficients)
                {
                    var rule=SwitchedPowerStageDesign.Rules.SingleOrDefault(r=>r.Key==scalar.Name)
                        ??throw new ArgumentException("Unknown stage coefficient: "+scalar.Name);
                    values.Add(scalar.RequireExact(rule.Unit));
                }
                return new SwitchedPowerStageDesign(record.Id,topology,values);
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete stage record; no partial design is installed.",error);
            }
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate stage record field: "+property.Name);
                    Unique(property.Value);
                }
            }
            if(element.ValueKind==JsonValueKind.Array)
                foreach(var child in element.EnumerateArray()) Unique(child);
        }
    }
}
