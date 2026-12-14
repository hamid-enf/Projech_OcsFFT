using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class GeneralIcJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required string Function { get; set; }
            public required List<ThreeStageInstrumentationJson.Coefficient> Coefficients { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {WriteIndented=true,MaxDepth=12,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
        public static string Write(GeneralIcModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var record=new Record {Version=1,Law=GeneralIcModel.Law,Id=model.Id,Function=model.Function.ToString(),Coefficients=model.Inputs.Export().Select(p=>new ThreeStageInstrumentationJson.Coefficient {Scalar=RetainedPhysicalScalar.Exact(p),ValidityMinimum=p.Validity?.Min,ValidityMaximum=p.Validity?.Max}).ToList()};
            string text=JsonSerializer.Serialize(record,Options);
            if(text.Length>131072) throw new ArgumentException("Complete general IC construction exceeds retained interchange budget.");
            return text;
        }
        public static GeneralIcModel Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>131072) throw new ArgumentException("Bounded complete general IC construction required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12}))
                {
                    Unique(parsed.RootElement);
                    if(!parsed.RootElement.TryGetProperty("Coefficients",out var list)||list.ValueKind!=JsonValueKind.Array) throw new ArgumentException("Complete independent coefficient inventory required.");
                    foreach(var item in list.EnumerateArray())
                    {
                        if(item.ValueKind!=JsonValueKind.Object||!item.TryGetProperty("Scalar",out var scalar)||scalar.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Every original attributed scalar must be retained explicitly.");
                        foreach(string field in new[] {"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent"})
                            if(!scalar.TryGetProperty(field,out _)) throw new ArgumentException("Missing original coefficient field: "+field);
                    }
                }
                var r=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing general IC record.");
                if(r.Version!=1||r.Law!=GeneralIcModel.Law||!Enum.TryParse<GeneralIcFunction>(r.Function,out var function)||!Enum.IsDefined(function)||function.ToString()!=r.Function) throw new ArgumentException("Unknown exact general IC law/function/version.");
                if(r.Coefficients==null||r.Coefficients.Count!=GeneralIcModel.RulesFor(function).Count||r.Coefficients.Any(p=>p?.Scalar==null)) throw new ArgumentException("Complete distinct actual general IC coefficient set required.");
                var values=new List<ParameterSpec>();
                foreach(var item in r.Coefficients)
                {
                    var parameter=item.Scalar.RequireExact(item.Scalar.Unit);
                    foreach(double? limit in new[] {item.ValidityMinimum,item.ValidityMaximum}) if(limit.HasValue&&!double.IsFinite(limit.Value)) throw new ArgumentException("Finite optional original validity bounds required.");
                    if(item.ValidityMinimum.HasValue||item.ValidityMaximum.HasValue) parameter.ValidWithin(item.ValidityMinimum,item.ValidityMaximum);
                    values.Add(parameter);
                }
                return new GeneralIcModel(r.Id,function,values);
            }
            catch(JsonException ex) {throw new ArgumentException("Malformed/incomplete strict general IC record; no partial state/model is adopted.",ex);}
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var item in element.EnumerateObject())
                {
                    if(!names.Add(item.Name)) throw new ArgumentException("Duplicate general IC record field: "+item.Name);
                    Unique(item.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array) foreach(var child in element.EnumerateArray()) Unique(child);
        }
    }
}
