using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class InstrumentedJson
    {
        public sealed class SourceDto
        {
            public required string Kind { get; set; }
            public required string Reference { get; set; }
            public required string Page { get; set; }
            public required string Revision { get; set; }
            public required double? UncertaintyPercent { get; set; }
        }
        public sealed class InputDto
        {
            public required string Name { get; set; }
            public required string Unit { get; set; }
            public required double Value { get; set; }
            public required double? ValidityMinimum { get; set; }
            public required double? ValidityMaximum { get; set; }
            public required SourceDto Source { get; set; }
        }
        public sealed class PinDto
        {
            public required string Id { get; set; }
            public required int Number { get; set; }
            public required double[] Anchor { get; set; }
            public required double[] End { get; set; }
        }
        public sealed class PackageDto
        {
            public required string Id { get; set; }
            public required double Length { get; set; }
            public required double Width { get; set; }
            public required double Height { get; set; }
            public required double LeadDiameter { get; set; }
            public required double WindowDiameter { get; set; }
            public required double MovingClearance { get; set; }
            public required string BodyMaterial { get; set; }
            public required string LeadMaterial { get; set; }
            public required List<PinDto> Pins { get; set; }
            public required SourceDto Source { get; set; }
        }
        public sealed class PathDto
        {
            public required string Id { get; set; }
            public required double ContactOhms { get; set; }
            public required double LeadOhms { get; set; }
            public required double ThermalCapacity { get; set; }
            public required double AmbientConductance { get; set; }
            public required SourceDto Source { get; set; }
        }
        public sealed class ExperimentDto
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Family { get; set; }
            public required string Id { get; set; }
            public required List<InputDto> Model { get; set; }
            public required List<InputDto> Fixture { get; set; }
            public required List<PathDto> Paths { get; set; }
            public required PackageDto Package { get; set; }
        }
        private const string Law="independent-instrumented-constructions-v1";
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            PropertyNamingPolicy=JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
            MaxDepth=20,
            WriteIndented=true
        };
        private static SourceDto Source(Provenance source) => new SourceDto {
            Kind=source.Source.ToString(),
            Reference=source.Reference,
            Page=source.PageOrFigure,
            Revision=source.Revision,
            UncertaintyPercent=source.UncertaintyPct
        };
        private static InputDto Input(ParameterSpec input) => new InputDto {
            Name=input.Name,
            Unit=input.Unit,
            Value=input.Typ,
            ValidityMinimum=input.Validity?.Min,
            ValidityMaximum=input.Validity?.Max,
            Source=Source(input.Provenance)
        };
        public static string Write(InstrumentedExperiment experiment)
        {
            if(experiment==null) throw new ArgumentNullException(nameof(experiment));
            var package=experiment.Package;
            var dto=new ExperimentDto {
                Version=1,
                Law=Law,
                Family=experiment.Family.ToString(),
                Id=experiment.Id,
                Model=experiment.Model.Export().Select(Input).ToList(),
                Fixture=experiment.Fixture.Export().Select(Input).ToList(),
                Paths=experiment.Connector==null?new List<PathDto>():experiment.Connector.Paths.Select(p=>new PathDto {
                    Id=p.Id,
                    ContactOhms=p.ContactOhms,
                    LeadOhms=p.LeadOhms,
                    ThermalCapacity=p.ThermalCapacity,
                    AmbientConductance=p.AmbientConductance,
                    Source=Source(p.Evidence)
                }).ToList(),
                Package=new PackageDto {
                    Id=package.Id,
                    Length=package.Length,
                    Width=package.Width,
                    Height=package.Height,
                    LeadDiameter=package.LeadDiameter,
                    WindowDiameter=package.WindowDiameter,
                    MovingClearance=package.MovingClearance,
                    BodyMaterial=package.BodyMaterial,
                    LeadMaterial=package.LeadMaterial,
                    Source=Source(package.Evidence),
                    Pins=package.Pins.Select(p=>new PinDto {
                        Id=p.Id,
                        Number=p.Number,
                        Anchor=new[] {p.X,p.Y,p.Z},
                        End=new[] {p.EndX,p.EndY,p.EndZ}
                    }).ToList()
                }
            };
            return JsonSerializer.Serialize(dto,Options);
        }
        public static InstrumentedExperiment Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>524288) throw new ArgumentException("Bounded nonempty instrumented record required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=20})) Unique(parsed.RootElement);
                var dto=JsonSerializer.Deserialize<ExperimentDto>(text,Options)??throw new ArgumentException("Missing instrumented record.");
                if(dto.Version!=1||dto.Law!=Law) throw new ArgumentException("Unknown schema or constitutive law marker.");
                var family=Named<InstrumentedFamily>(dto.Family);
                if(dto.Model==null||dto.Fixture==null||dto.Model.Count>100||dto.Fixture.Count>100||dto.Model.Any(p=>p==null)||dto.Fixture.Any(p=>p==null)) throw new ArgumentException("Complete bounded independent input inventories required.");
                if(dto.Paths==null||dto.Paths.Count>16||dto.Paths.Any(p=>p==null)) throw new ArgumentException("Explicit bounded connector path inventory required, empty for other families.");
                var p=dto.Package??throw new ArgumentException("Independent physical construction required.");
                if(p.Pins==null||p.Pins.Count>32||p.Pins.Any(pin=>pin==null)) throw new ArgumentException("Explicit bounded physical pin inventory required.");
                var pins=p.Pins.Select(pin=> {
                    Point(pin.Anchor);
                    Point(pin.End);
                    return new InstrumentedPin(pin.Id,pin.Number,pin.Anchor[0],pin.Anchor[1],pin.Anchor[2],pin.End[0],pin.End[1],pin.End[2]);
                }).ToArray();
                var package=new InstrumentedPackage(p.Id,family,p.Length,p.Width,p.Height,p.LeadDiameter,p.WindowDiameter,p.MovingClearance,p.BodyMaterial,p.LeadMaterial,pins,ReadSource(p.Source));
                var paths=dto.Paths.Select(path=>new ConnectorPath(path.Id,path.ContactOhms,path.LeadOhms,path.ThermalCapacity,path.AmbientConductance,ReadSource(path.Source))).ToArray();
                return new InstrumentedExperiment(dto.Id,family,dto.Model.Select(ReadInput),dto.Fixture.Select(ReadInput),package,paths);
            }
            catch(JsonException ex)
            {
                throw new ArgumentException("Malformed or incomplete instrumented construction record.",ex);
            }
        }
        private static void Point(double[] coordinates)
        {
            if(coordinates==null||coordinates.Length!=3||coordinates.Any(v=>!double.IsFinite(v))) throw new ArgumentException("Explicit finite three-dimensional SI coordinate required.");
        }
        private static T Named<T>(string name) where T:struct,Enum
        {
            if(name==null||!Enum.GetNames<T>().Contains(name,StringComparer.Ordinal)) throw new ArgumentException("Unknown named enum value; numeric aliases are not allowed.");
            return Enum.Parse<T>(name,false);
        }
        private static Provenance ReadSource(SourceDto dto)
        {
            if(dto==null||string.IsNullOrWhiteSpace(dto.Reference)||dto.Reference.Length>4000||dto.Page?.Length>1000||dto.Revision?.Length>500) throw new ArgumentException("Bounded attributed source required.");
            if(dto.UncertaintyPercent.HasValue&&(!double.IsFinite(dto.UncertaintyPercent.Value)||dto.UncertaintyPercent.Value<0||dto.UncertaintyPercent.Value>100)) throw new ArgumentException("Source uncertainty must be a finite nonnegative percentage at most 100.");
            return new Provenance(Named<SourceKind>(dto.Kind),dto.Reference,dto.Page,dto.UncertaintyPercent,dto.Revision);
        }
        private static ParameterSpec ReadInput(InputDto dto)
        {
            if(dto.Name?.Length>100||dto.Unit?.Length>40) throw new ArgumentException("Bounded input identity and unit required.");
            var p=ParameterSpec.Exact(dto.Name,dto.Unit,dto.Value,ReadSource(dto.Source));
            if(dto.ValidityMinimum.HasValue!=dto.ValidityMaximum.HasValue) throw new ArgumentException("Validity must be an explicit complete pair.");
            if(dto.ValidityMinimum.HasValue)
            {
                double lo=dto.ValidityMinimum.Value,hi=dto.ValidityMaximum.Value;
                if(!double.IsFinite(lo)||!double.IsFinite(hi)||lo>hi) throw new ArgumentException("Finite ordered validity interval required.");
                p.ValidWithin(lo,hi);
            }
            return p;
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate JSON field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
}
