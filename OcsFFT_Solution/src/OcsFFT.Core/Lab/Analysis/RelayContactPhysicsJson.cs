using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class RelayContactPhysicsJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required List<DielectricNetworkJson.Scalar> Inputs { get; set; }
            public required double[] Geometry { get; set; }
            public required string Material { get; set; }
            public required CoupledFamilyJson.SourceRecord GeometryEvidence { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true,MaxDepth=12,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
        private static CoupledFamilyJson.SourceRecord Source(Provenance p) => new CoupledFamilyJson.SourceRecord {Kind=p.Source.ToString(),Reference=p.Reference,Page=p.PageOrFigure,Revision=p.Revision,UncertaintyPct=p.UncertaintyPct};
        public static string Write(RelayContactPhysics model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var g=model.Geometry;
            var record=new Record {
                Version=1,Law=RelayContactPhysics.Law,Id=model.Id,Material=g.Material,GeometryEvidence=Source(g.Evidence),
                Geometry=new[] {g.RestX,g.LeafAnchorX,g.NoY,g.NcY,g.Z,g.PadRadius,g.PadThickness,g.LeafRadius},
                Inputs=model.Inputs.Export().Select(p=>new DielectricNetworkJson.Scalar {Name=p.Name,Unit=p.Unit,Value=p.Typ,MinimumValidity=p.Validity?.Min,MaximumValidity=p.Validity?.Max,Evidence=Source(p.Provenance)}).ToList()
            };
            string text=JsonSerializer.Serialize(record,Options);
            if(text.Length>131072) throw new ArgumentException("Retained relay contact physics exceeds its complete interchange budget; no partial record is written.");
            return text;
        }
        public static RelayContactPhysics Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>131072) throw new ArgumentException("Bounded complete independently attributed relay contact construction required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12})) Unique(parsed.RootElement);
                var r=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing relay contact construction.");
                if(r.Version!=1||r.Law!=RelayContactPhysics.Law||r.Inputs==null||r.Inputs.Count!=RelayContactPhysics.Rules.Count||r.Inputs.Any(p=>p==null)||r.Geometry==null||r.Geometry.Length!=8)
                    throw new ArgumentException("Unknown/incomplete relay pressure-contact law or independent geometry inventory.");
                var parameters=new List<ParameterSpec>();
                foreach(var p in r.Inputs)
                {
                    if(!double.IsFinite(p.Value)||p.MinimumValidity.HasValue&&!double.IsFinite(p.MinimumValidity.Value)||p.MaximumValidity.HasValue&&!double.IsFinite(p.MaximumValidity.Value)) throw new ArgumentException("Finite original coefficient and optional validity bounds required.");
                    var value=ParameterSpec.Exact(p.Name,p.Unit,p.Value,Evidence(p.Evidence));
                    if(p.MinimumValidity.HasValue||p.MaximumValidity.HasValue) value.ValidWithin(p.MinimumValidity,p.MaximumValidity);
                    parameters.Add(value);
                }
                var g=r.Geometry;
                var geometry=new RelayContactGeometry(g[0],g[1],g[2],g[3],g[4],g[5],g[6],g[7],r.Material,Evidence(r.GeometryEvidence));
                return new RelayContactPhysics(r.Id,parameters,geometry);
            }
            catch(JsonException ex) {throw new ArgumentException("Malformed or incomplete strict relay pressure-contact construction.",ex);}
        }
        private static Provenance Evidence(CoupledFamilyJson.SourceRecord source)
        {
            if(source==null||!Enum.TryParse<SourceKind>(source.Kind,out var kind)||!Enum.IsDefined(kind)||kind.ToString()!=source.Kind||string.IsNullOrWhiteSpace(source.Reference)||source.Reference.Length>3000||source.Page?.Length>500||source.Revision?.Length>500
                ||source.UncertaintyPct.HasValue&&(!double.IsFinite(source.UncertaintyPct.Value)||source.UncertaintyPct.Value<0)) throw new ArgumentException("Original bounded relay coefficient/geometry attribution required.");
            return new Provenance(kind,source.Reference,source.Page,source.UncertaintyPct,source.Revision);
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate relay pressure-contact record field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
}
