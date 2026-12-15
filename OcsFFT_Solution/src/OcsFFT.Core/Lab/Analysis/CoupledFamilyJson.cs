using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class CoupledFamilyJson
    {
        public sealed class SourceRecord
        {
            public required string Kind { get; set; }
            public required string Reference { get; set; }
            public required string Page { get; set; }
            public required string Revision { get; set; }
            public required double? UncertaintyPct { get; set; }
        }
        public sealed class InputRecord
        {
            public required string Name { get; set; }
            public required string Unit { get; set; }
            public required double Value { get; set; }
            public required double? MinimumValidity { get; set; }
            public required double? MaximumValidity { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public ScalarValidityRecord ValiditySupport { get; set; }
            public required SourceRecord Source { get; set; }
        }
        public sealed class PinRecord
        {
            public required string Id { get; set; }
            public required int Number { get; set; }
            public required double[] Anchor { get; set; }
            public required double[] End { get; set; }
        }
        public sealed class PackageRecord
        {
            public required string Id { get; set; }
            public required string Style { get; set; }
            public required double Length { get; set; }
            public required double Width { get; set; }
            public required double Height { get; set; }
            public required double LeadDiameter { get; set; }
            public required double MotionClearance { get; set; }
            public required List<PinRecord> Pins { get; set; }
            public required SourceRecord Source { get; set; }
        }
        public sealed class ExperimentRecord
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required string Family { get; set; }
            public required List<InputRecord> Model { get; set; }
            public required List<InputRecord> Fixture { get; set; }
            public required PackageRecord Package { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string DielectricNetwork { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string RelayContacts { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=16,WriteIndented=true
        };
        private const string Law="explicit-coupled-educational-fixtures-v1";
        private static SourceRecord Source(Provenance p) => new SourceRecord {
            Kind=p.Source.ToString(),Reference=p.Reference,Page=p.PageOrFigure,Revision=p.Revision,UncertaintyPct=p.UncertaintyPct
        };
        private static InputRecord Input(ParameterSpec p) => new InputRecord {
            Name=p.Name,Unit=p.Unit,Value=p.Typ,MinimumValidity=p.Validity?.Min,MaximumValidity=p.Validity?.Max,ValiditySupport=ScalarValidityJson.Capture(p),Source=Source(p.Provenance)
        };
        public static string Write(CoupledFamilyExperiment experiment)
        {
            if(experiment==null) throw new ArgumentNullException(nameof(experiment));
            var p=experiment.Package;
            string text=JsonSerializer.Serialize(new ExperimentRecord {
                Version=experiment.RelayContacts!=null?3:experiment.Dielectrics==null?1:2,RelayContacts=experiment.RelayContacts==null?null:RelayContactPhysicsJson.Write(experiment.RelayContacts),DielectricNetwork=experiment.Dielectrics==null?null:DielectricNetworkJson.Write(experiment.Dielectrics),Law=Law,Id=experiment.Id,Family=experiment.Family.ToString(),Model=experiment.ModelInputs.Select(Input).ToList(),Fixture=experiment.FixtureInputs.Select(Input).ToList(),
                Package=new PackageRecord {
                    Id=p.Id,Style=p.Style.ToString(),Length=p.Length,Width=p.Width,Height=p.Height,LeadDiameter=p.LeadDiameter,MotionClearance=p.MotionClearance,Source=Source(p.Provenance),
                    Pins=p.Pins.Select(pin=>new PinRecord {Id=pin.Id,Number=pin.Number,Anchor=new[] {pin.BodyAnchor.X,pin.BodyAnchor.Y,pin.BodyAnchor.Z},End=new[] {pin.End.X,pin.End.Y,pin.End.Z}}).ToList()
                }
            },Options);
            if(text.Length>262144) throw new ArgumentException("Complete retained coupled construction exceeds its interchange budget; no truncated/dropped dielectric network is written.");
            return text;
        }
        public static CoupledFamilyExperiment Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>262144) throw new ArgumentException("Bounded nonempty connected experiment record required.");
            try
            {
                using(var document=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16})) Duplicates(document.RootElement);
                var record=JsonSerializer.Deserialize<ExperimentRecord>(text,Options)??throw new ArgumentException("Missing experiment record.");
                if((record.Version!=1&&record.Version!=2&&record.Version!=3)||record.Law!=Law||record.Package==null||record.Model==null||record.Fixture==null||record.Model.Count>30||record.Fixture.Count>16)
                    throw new ArgumentException("Unknown connected fixture schema/law or excessive input inventory.");
                if((record.Version==3)!=(record.RelayContacts!=null)||record.Version==1&&record.DielectricNetwork!=null||record.Version==2&&record.DielectricNetwork==null)
                    throw new ArgumentException("Pressure contacts require coupled format three; dielectric-only constructions require format two; no retained physics may be dropped by a version downgrade.");
                var family=Named<CoupledDeviceFamily>(record.Family);
                var p=record.Package;
                if(p.Pins==null||p.Pins.Count>8||p.Pins.Any(pin=>pin==null)) throw new ArgumentException("Bounded explicit physical terminal inventory required.");
                var package=new IsolatedFamilyPackage(p.Id,family,Named<IsolatedBodyStyle>(p.Style),p.Length,p.Width,p.Height,p.LeadDiameter,p.MotionClearance,
                    p.Pins.Select(pin=>new IsolatedPackagePin(pin.Id,pin.Number,Point(pin.Anchor),Point(pin.End))),ReadSource(p.Source));
                return new CoupledFamilyExperiment(record.Id,family,record.Model.Select(ReadInput),record.Fixture.Select(ReadInput),package,record.DielectricNetwork==null?null:DielectricNetworkJson.Read(record.DielectricNetwork),record.RelayContacts==null?null:RelayContactPhysicsJson.Read(record.RelayContacts));
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete coupled-family experiment; no partial adoption.",nameof(text),error);
            }
        }

        private static IsolatedPackagePoint Point(double[] coordinates)
        {
            if(coordinates==null||coordinates.Length!=3) throw new ArgumentException("Physical pin needs exactly three SI coordinates.");
            return new IsolatedPackagePoint(coordinates[0],coordinates[1],coordinates[2]);
        }
        private static T Named<T>(string value) where T:struct,Enum
        {
            if(!Enum.TryParse<T>(value,out var parsed)||!Enum.IsDefined(typeof(T),parsed)||parsed.ToString()!=value) throw new ArgumentException("Unknown named fixture enum: "+value);
            return parsed;
        }
        private static Provenance ReadSource(SourceRecord source)
        {
            if(source==null||string.IsNullOrWhiteSpace(source.Reference)||source.Reference.Length>3000||source.Page?.Length>500||source.Revision?.Length>500
                ||source.UncertaintyPct.HasValue&&(!double.IsFinite(source.UncertaintyPct.Value)||source.UncertaintyPct<0)) throw new ArgumentException("Bounded attributed source record required.");
            return new Provenance(Named<SourceKind>(source.Kind),source.Reference,source.Page,source.UncertaintyPct,source.Revision);
        }
        private static ParameterSpec ReadInput(InputRecord input)
        {
            if(input==null||!double.IsFinite(input.Value)||input.MinimumValidity.HasValue&&!double.IsFinite(input.MinimumValidity.Value)
                ||input.MaximumValidity.HasValue&&!double.IsFinite(input.MaximumValidity.Value)) throw new ArgumentException("Finite exact input and optional validity bounds required.");
            var p=ParameterSpec.Exact(input.Name,input.Unit,input.Value,ReadSource(input.Source));
            ScalarValidityJson.Restore(p,input.MinimumValidity,input.MaximumValidity,input.ValiditySupport);
            return p;
        }
        private static void Duplicates(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!seen.Add(property.Name)) throw new ArgumentException("Duplicate connected experiment field: "+property.Name);
                    Duplicates(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Duplicates(item);
        }
    }
}
