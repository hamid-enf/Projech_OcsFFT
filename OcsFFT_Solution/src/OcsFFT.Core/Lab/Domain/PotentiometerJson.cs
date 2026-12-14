using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class PotentiometerJson
    {
        private sealed class Input
        {
            public Input() { }
            public required string Name { get; set; }
            public required string Unit { get; set; }
            public required double Value { get; set; }
            public required string SourceKind { get; set; }
            public required string Reference { get; set; }
            public required string Page { get; set; }
            public required string Revision { get; set; }
            public required double? UncertaintyPct { get; set; }
            public required double? MinimumValidity { get; set; }
            public required double? MaximumValidity { get; set; }
        }
        private sealed class Record
        {
            public Record() { }
            public required int Version { get; set; }
            public required string Id { get; set; }
            public required string Law { get; set; }
            public required string Taper { get; set; }
            public required List<Input> Inputs { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,PropertyNamingPolicy=JsonNamingPolicy.CamelCase,
            MaxDepth=12,WriteIndented=false
        };
        public static string Write(PotentiometerModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            return JsonSerializer.Serialize(new Record {
                Version=1,Id=model.Id,Law="positive-three-branch-isothermal-track",Taper=model.Taper.ToString(),
                Inputs=model.Parameters.Select(p=>new Input {
                    Name=p.Name,Unit=p.Unit,Value=p.Typ,SourceKind=p.Provenance.Source.ToString(),Reference=p.Provenance.Reference,
                    Page=p.Provenance.PageOrFigure,Revision=p.Provenance.Revision,UncertaintyPct=p.Provenance.UncertaintyPct,
                    MinimumValidity=p.Validity?.Min,MaximumValidity=p.Validity?.Max
                }).ToList()
            },Options);
        }
        public static PotentiometerModel Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>131072) throw new ArgumentException("Bounded nonempty potentiometer record required.");
            using(var document=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12})) RejectDuplicates(document.RootElement);
            var record=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing potentiometer record.");
            if(record.Version!=1||record.Law!="positive-three-branch-isothermal-track"||!Enum.TryParse<PotentiometerTaper>(record.Taper,out var taper)
                ||!Enum.IsDefined(typeof(PotentiometerTaper),taper)||record.Taper!=taper.ToString()||record.Inputs==null||record.Inputs.Count!=PotentiometerModel.Rules.Count)
                throw new ArgumentException("Unknown potentiometer schema/law/taper or incomplete coefficient inventory.");
            var parameters=new List<ParameterSpec>();
            foreach(var input in record.Inputs)
            {
                if(input==null||!Enum.TryParse<SourceKind>(input.SourceKind,out var kind)||!Enum.IsDefined(typeof(SourceKind),kind)||input.SourceKind!=kind.ToString()
                    ||string.IsNullOrWhiteSpace(input.Reference)||input.Reference.Length>2000||input.Page?.Length>200||input.Revision?.Length>200)
                    throw new ArgumentException("Bounded attributed potentiometer coefficient source required.");
                if(input.UncertaintyPct.HasValue&&(!double.IsFinite(input.UncertaintyPct.Value)||input.UncertaintyPct.Value<0)
                    ||input.MinimumValidity.HasValue&&!double.IsFinite(input.MinimumValidity.Value)||input.MaximumValidity.HasValue&&!double.IsFinite(input.MaximumValidity.Value))
                    throw new ArgumentException("Finite optional uncertainty and validity bounds required.");
                var provenance=new Provenance(kind,input.Reference,input.Page,input.UncertaintyPct,input.Revision);
                var parameter=ParameterSpec.Exact(input.Name,input.Unit,input.Value,provenance);
                if(input.MinimumValidity.HasValue||input.MaximumValidity.HasValue) parameter.ValidWithin(input.MinimumValidity,input.MaximumValidity);
                parameters.Add(parameter);
            }
            return new PotentiometerModel(record.Id,taper,parameters);
        }
        private static void RejectDuplicates(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!seen.Add(property.Name)) throw new ArgumentException("Duplicate potentiometer JSON field: "+property.Name);
                    RejectDuplicates(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) RejectDuplicates(item);
        }
    }
}
