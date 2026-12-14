using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ThreeStageInstrumentationJson
    {
        public sealed class Coefficient
        {
            public required RetainedPhysicalScalar Scalar { get; set; }
            public required double? ValidityMinimum { get; set; }
            public required double? ValidityMaximum { get; set; }
        }
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required List<Coefficient> Coefficients { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,MaxDepth=12,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(ThreeStageInstrumentationModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var record=new Record {
                Version=1,Law=ThreeStageInstrumentationModel.Law,Id=model.Id,
                Coefficients=model.Inputs.Export().Select(p=>new Coefficient {Scalar=RetainedPhysicalScalar.Exact(p),ValidityMinimum=p.Validity?.Min,ValidityMaximum=p.Validity?.Max}).ToList()
            };
            return JsonSerializer.Serialize(record,Options);
        }
        public static ThreeStageInstrumentationModel Read(string json)
        {
            if(string.IsNullOrWhiteSpace(json)||json.Length>131072) throw new ArgumentException("Bounded complete independently attributed instrumentation record required.");
            try
            {
                using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=12}))
                {
                    Unique(document.RootElement);
                    if(!document.RootElement.TryGetProperty("Coefficients",out var coefficients)||coefficients.ValueKind!=JsonValueKind.Array)
                        throw new ArgumentException("Explicit complete scalar coefficient array required.");
                    foreach(var coefficient in coefficients.EnumerateArray())
                    {
                        if(coefficient.ValueKind!=JsonValueKind.Object||!coefficient.TryGetProperty("Scalar",out var scalar)||scalar.ValueKind!=JsonValueKind.Object)
                            throw new ArgumentException("Every coefficient requires its complete attributed scalar object.");
                        foreach(string field in new[] {"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent"})
                            if(!scalar.TryGetProperty(field,out _)) throw new ArgumentException("Missing original attributed scalar field: "+field+"; omitted values cannot silently become zero or Unknown.");
                    }
                }
                var record=JsonSerializer.Deserialize<Record>(json,Options)??throw new ArgumentException("Missing complete instrumentation record.");
                if(record.Version!=1||record.Law!=ThreeStageInstrumentationModel.Law) throw new ArgumentException("Unknown instrumentation stage law/version.");
                if(record.Coefficients==null||record.Coefficients.Count!=ThreeStageInstrumentationModel.Rules.Count||record.Coefficients.Any(c=>c?.Scalar==null))
                    throw new ArgumentException("Every independent actual instrumentation stage coefficient must be present.");
                var parameters=new List<ParameterSpec>();
                foreach(var coefficient in record.Coefficients)
                {
                    var p=coefficient.Scalar.RequireExact(coefficient.Scalar.Unit);
                    if(coefficient.ValidityMinimum.HasValue&&!double.IsFinite(coefficient.ValidityMinimum.Value)||coefficient.ValidityMaximum.HasValue&&!double.IsFinite(coefficient.ValidityMaximum.Value))
                        throw new ArgumentException("Finite original scalar validity endpoints required when present.");
                    if(coefficient.ValidityMinimum.HasValue||coefficient.ValidityMaximum.HasValue) p.ValidWithin(coefficient.ValidityMinimum,coefficient.ValidityMaximum);
                    parameters.Add(p);
                }
                return new ThreeStageInstrumentationModel(record.Id,parameters);
            }
            catch(JsonException ex) {throw new ArgumentException("Malformed or incomplete independently attributed instrumentation record.",ex);}
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate instrumentation record field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
}
