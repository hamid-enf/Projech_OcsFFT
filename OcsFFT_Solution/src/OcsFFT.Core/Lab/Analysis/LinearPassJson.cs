using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class LinearPassJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required string Polarity { get; set; }
            public required bool Adjustable { get; set; }
            public required List<ThreeStageInstrumentationJson.Coefficient> Inputs { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {WriteIndented=true,MaxDepth=12,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
        public static string Write(LinearPassIcModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var r=new Record {Version=1,Law=LinearPassIcModel.Law,Id=model.Id,Polarity=model.Polarity.ToString(),Adjustable=model.Adjustable,
                Inputs=model.Inputs.Export().Select(p=>new ThreeStageInstrumentationJson.Coefficient {Scalar=RetainedPhysicalScalar.Exact(p),ValidityMinimum=p.Validity?.Min,ValidityMaximum=p.Validity?.Max}).ToList()};
            string text=JsonSerializer.Serialize(r,Options);
            if(text.Length>131072) throw new ArgumentException("Complete attributed linear pass model exceeds retained record budget.");
            return text;
        }
        public static LinearPassIcModel Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>131072) throw new ArgumentException("Complete bounded linear-pass model record required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12}))
                {
                    Unique(parsed.RootElement);
                    if(!parsed.RootElement.TryGetProperty("Inputs",out var inputs)||inputs.ValueKind!=JsonValueKind.Array) throw new ArgumentException("Explicit complete independent input inventory required.");
                    foreach(var item in inputs.EnumerateArray())
                    {
                        if(item.ValueKind!=JsonValueKind.Object||!item.TryGetProperty("Scalar",out var scalar)||scalar.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Complete original attributed scalar required.");
                        foreach(string key in new[] {"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent"})
                            if(!scalar.TryGetProperty(key,out _)) throw new ArgumentException("Missing attributed input field: "+key);
                    }
                }
                var r=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing linear-pass model record.");
                if(r.Version!=1||r.Law!=LinearPassIcModel.Law||!Enum.TryParse<LinearPassPolarity>(r.Polarity,out var polarity)||!Enum.IsDefined(polarity)||polarity.ToString()!=r.Polarity) throw new ArgumentException("Unknown exact linear-pass model law/polarity/version.");
                if(r.Inputs==null||r.Inputs.Count!=LinearPassIcModel.Rules.Count||r.Inputs.Any(p=>p?.Scalar==null)) throw new ArgumentException("Complete retained input inventory required.");
                var values=new List<ParameterSpec>();
                foreach(var input in r.Inputs)
                {
                    var value=input.Scalar.RequireExact(input.Scalar.Unit);
                    foreach(double? v in new[] {input.ValidityMinimum,input.ValidityMaximum}) if(v.HasValue&&!double.IsFinite(v.Value)) throw new ArgumentException("Finite optional validity bounds required.");
                    if(input.ValidityMinimum.HasValue||input.ValidityMaximum.HasValue) value.ValidWithin(input.ValidityMinimum,input.ValidityMaximum);
                    values.Add(value);
                }
                return new LinearPassIcModel(r.Id,polarity,r.Adjustable,values);
            }
            catch(JsonException ex) {throw new ArgumentException("Malformed/incomplete strict linear-pass model record.",ex);}
        }
        private static void Unique(JsonElement node)
        {
            if(node.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in node.EnumerateObject())
                {
                    if(!names.Add(field.Name)) throw new ArgumentException("Duplicate model field: "+field.Name);
                    Unique(field.Value);
                }
            }
            else if(node.ValueKind==JsonValueKind.Array) foreach(var child in node.EnumerateArray()) Unique(child);
        }
    }
}
