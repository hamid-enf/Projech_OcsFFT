using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PowerStageControlJson
    {
        public const string Law="actual-resistive-boost-feedback-experiment-v1";
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string PowerStage { get; set; }
            public required List<RetainedPhysicalScalar> Control { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,
            MaxDepth=12,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(PowerStageControlDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var record=new Record {
                Version=1,
                Law=Law,
                PowerStage=SwitchedPowerStageJson.Write(design.PowerStage),
                Control=design.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            };
            string text=JsonSerializer.Serialize(record,Options);
            if(text.Length>262144) throw new ArgumentException("Feedback experiment exceeds complete interchange budget.");
            return text;
        }
        public static PowerStageControlDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>262144) throw new ArgumentException("Bounded complete feedback experiment required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12});
                Unique(parsed.RootElement);
                if(!parsed.RootElement.TryGetProperty("Control",out var control)||control.ValueKind!=JsonValueKind.Array)
                    throw new ArgumentException("Complete original control scalars required.");
                foreach(var item in control.EnumerateArray())
                {
                    if(item.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Original attributed control scalar object required.");
                    foreach(string key in new[] {"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent"})
                        if(!item.TryGetProperty(key,out _)) throw new ArgumentException("Missing original control scalar field: "+key);
                }
                var record=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing feedback record.");
                if(record.Version!=1||record.Law!=Law) throw new ArgumentException("Unknown exact feedback experiment law/version.");
                if(record.Control==null||record.Control.Count!=PowerStageControlDesign.Rules.Count||record.Control.Any(p=>p==null))
                    throw new ArgumentException("Exact complete independent control coefficient inventory required.");
                var values=new List<ParameterSpec>();
                foreach(var scalar in record.Control)
                {
                    var rule=PowerStageControlDesign.Rules.SingleOrDefault(r=>r.Key==scalar.Name)??throw new ArgumentException("Unknown exact control coefficient.");
                    values.Add(scalar.RequireExact(rule.Unit));
                }
                return new PowerStageControlDesign(SwitchedPowerStageJson.Read(record.PowerStage),values);
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete feedback experiment; no partial control/power graph is adopted.",error);
            }
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var p in element.EnumerateObject())
                {
                    if(!seen.Add(p.Name)) throw new ArgumentException("Duplicate feedback record field: "+p.Name);
                    Unique(p.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var p in element.EnumerateArray()) Unique(p);
        }
    }
}
