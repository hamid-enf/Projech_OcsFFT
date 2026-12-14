using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class DielectricNetworkJson
    {
        public sealed class Scalar
        {
            public required string Name { get; set; }
            public required string Unit { get; set; }
            public required double Value { get; set; }
            public required double? MinimumValidity { get; set; }
            public required double? MaximumValidity { get; set; }
            public required CoupledFamilyJson.SourceRecord Evidence { get; set; }
        }
        public sealed class Geometry
        {
            public required double[] PositiveCentre { get; set; }
            public required double[] NegativeCentre { get; set; }
            public required double Width { get; set; }
            public required double Height { get; set; }
            public required string Material { get; set; }
            public required CoupledFamilyJson.SourceRecord Evidence { get; set; }
        }
        public sealed class Path
        {
            public required string Id { get; set; }
            public required string PositivePin { get; set; }
            public required string NegativePin { get; set; }
            public required List<Scalar> Coefficients { get; set; }
            public required Scalar LeakageResistance { get; set; }
            public required Geometry Electrodes { get; set; }
        }
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required List<Path> Paths { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=14,WriteIndented=true
        };
        private static CoupledFamilyJson.SourceRecord Evidence(Provenance p) => new CoupledFamilyJson.SourceRecord {
            Kind=p.Source.ToString(),Reference=p.Reference,Page=p.PageOrFigure,Revision=p.Revision,UncertaintyPct=p.UncertaintyPct
        };
        private static Scalar WriteScalar(ParameterSpec parameter)
        {
            if(parameter==null) return null;
            RetainedPhysicalScalar.Exact(parameter);
            return new Scalar {Name=parameter.Name,Unit=parameter.Unit,Value=parameter.Typ,MinimumValidity=parameter.Validity?.Min,MaximumValidity=parameter.Validity?.Max,Evidence=Evidence(parameter.Provenance)};
        }
        public static string Write(DielectricPackageNetwork network)
        {
            if(network==null) throw new ArgumentNullException(nameof(network));
            string text=JsonSerializer.Serialize(new Record {
                Version=1,Law=DielectricPackageNetwork.Law,Id=network.Id,
                Paths=network.Paths.Select(p=>new Path {
                    Id=p.Id,PositivePin=p.PositivePin,NegativePin=p.NegativePin,Coefficients=p.Inputs.Export().Select(WriteScalar).ToList(),LeakageResistance=WriteScalar(p.LeakageResistance),
                    Electrodes=new Geometry {
                        PositiveCentre=Coordinates(p.Geometry.PositiveCentre),NegativeCentre=Coordinates(p.Geometry.NegativeCentre),Width=p.Geometry.Width,Height=p.Geometry.Height,Material=p.Geometry.Material,Evidence=Evidence(p.Geometry.Evidence)
                    }
                }).ToList()
            },Options);
            if(text.Length>262144) throw new ArgumentException("Complete attributed dielectric network exceeds the retained interchange budget; no truncated record is produced.");
            return text;
        }
        public static DielectricPackageNetwork Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>262144) throw new ArgumentException("Bounded complete dielectric terminal-network record required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=14})) Unique(parsed.RootElement);
                var record=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing complete dielectric network record.");
                if(record.Version!=1||record.Law!=DielectricPackageNetwork.Law||record.Paths==null||record.Paths.Count<1||record.Paths.Count>12||record.Paths.Any(p=>p==null))
                    throw new ArgumentException("Unknown dielectric network law/version or incomplete path inventory.");
                var paths=new List<DielectricRelaxationPath>();
                foreach(var p in record.Paths)
                {
                    if(p.Coefficients==null||p.Coefficients.Count!=DielectricRelaxationPath.Rules.Count||p.Coefficients.Any(c=>c==null)||p.Electrodes==null)
                        throw new ArgumentException("Every dielectric path needs complete independent coefficients and separate physical electrodes.");
                    var g=p.Electrodes;
                    var geometry=new DielectricElectrodeGeometry(Point(g.PositiveCentre),Point(g.NegativeCentre),g.Width,g.Height,g.Material,ReadEvidence(g.Evidence));
                    paths.Add(new DielectricRelaxationPath(p.Id,p.PositivePin,p.NegativePin,p.Coefficients.Select(ReadScalar),p.LeakageResistance==null?null:ReadScalar(p.LeakageResistance),geometry));
                }
                return new DielectricPackageNetwork(record.Id,paths);
            }
            catch(JsonException ex) {throw new ArgumentException("Malformed/incomplete independently attributed dielectric network record.",ex);}
        }
        private static double[] Coordinates(IsolatedPackagePoint p) => new[] {p.X,p.Y,p.Z};
        private static IsolatedPackagePoint Point(double[] p)
        {
            if(p==null||p.Length!=3) throw new ArgumentException("Exactly three independently retained SI electrode coordinates required.");
            return new IsolatedPackagePoint(p[0],p[1],p[2]);
        }
        private static Provenance ReadEvidence(CoupledFamilyJson.SourceRecord source)
        {
            if(source==null||!Enum.TryParse<SourceKind>(source.Kind,out var kind)||!Enum.IsDefined(kind)||kind.ToString()!=source.Kind
                ||string.IsNullOrWhiteSpace(source.Reference)||source.Reference.Length>3000||source.Page?.Length>500||source.Revision?.Length>500)
                throw new ArgumentException("Original bounded independent dielectric coefficient/geometry attribution required.");
            if(source.UncertaintyPct.HasValue&&(!double.IsFinite(source.UncertaintyPct.Value)||source.UncertaintyPct.Value<0))
                throw new ArgumentException("Finite nonnegative original dielectric evidence uncertainty required when present.");
            return new Provenance(kind,source.Reference,source.Page,source.UncertaintyPct,source.Revision);
        }
        private static ParameterSpec ReadScalar(Scalar scalar)
        {
            if(!double.IsFinite(scalar.Value)||scalar.MinimumValidity.HasValue&&!double.IsFinite(scalar.MinimumValidity.Value)||scalar.MaximumValidity.HasValue&&!double.IsFinite(scalar.MaximumValidity.Value))
                throw new ArgumentException("Finite independent exact dielectric coefficient and original validity endpoints required.");
            var p=ParameterSpec.Exact(scalar.Name,scalar.Unit,scalar.Value,ReadEvidence(scalar.Evidence));
            if(scalar.MinimumValidity.HasValue||scalar.MaximumValidity.HasValue) p.ValidWithin(scalar.MinimumValidity,scalar.MaximumValidity);
            return p;
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate retained dielectric network field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
}
