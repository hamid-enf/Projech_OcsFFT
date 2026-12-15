using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PhysicalAssemblyJson
    {
        public sealed class DriveRecord
        {
            public List<double[]> Timeline { get; set; }
            public required double Before { get; set; }
            public required double During { get; set; }
            public required double On { get; set; }
            public required double Off { get; set; }
            public required double RampSeconds { get; set; }
            public required InstrumentedJson.SourceDto Source { get; set; }
        }
        public sealed class ScalarRecord
        {
            public required string Name { get; set; }
            public required string Unit { get; set; }
            public required double Value { get; set; }
            public required double? ValidityMinimum { get; set; }
            public required double? ValidityMaximum { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public ScalarValidityRecord ValiditySupport { get; set; }
            public required InstrumentedJson.SourceDto Source { get; set; }
        }
        public sealed class NodeRecord
        {
            public required string Id { get; set; }
            public required double InitialVolts { get; set; }
        }
        public sealed class ComponentRecord
        {
            public required string Id { get; set; }
            public required string Primitive { get; set; }
            public required ScalarRecord Value { get; set; }
            public required double SeriesOhms { get; set; }
            public required double[] PrimitiveBodyMetres { get; set; }
            public required string PrimitiveBodyMaterial { get; set; }
            public required string PrimitiveLeadMaterial { get; set; }
            public required InstrumentedJson.SourceDto PrimitiveBodySource { get; set; }
            public required string InstrumentedJson { get; set; }
            public required string CoupledJson { get; set; }
            public string AnalogJson { get; set; }
            public string InfrastructureJson { get; set; }
            public required DriveRecord Drive { get; set; }
            public required DriveRecord Environment { get; set; }
            public required double[] PoseMetresDegrees { get; set; }
            public required Dictionary<string,string> Terminals { get; set; }
        }
        public sealed class DocumentRecord
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required double StepSeconds { get; set; }
            public required double DurationSeconds { get; set; }
            public required List<NodeRecord> Nodes { get; set; }
            public required List<ComponentRecord> Components { get; set; }
        }
        private const string Law="explicit-physical-node-state-assembly-v2";
        private const string LegacyLaw="explicit-physical-node-state-assembly-v1";
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,
            PropertyNamingPolicy=JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
            MaxDepth=16
        };
        private static InstrumentedJson.SourceDto Source(Provenance p)
        {
            if(p==null) throw new ArgumentException("Explicit attributed assembly source required for export.");
            var record=new InstrumentedJson.SourceDto {
                Kind=p.Source.ToString(),Reference=p.Reference,Page=p.PageOrFigure,Revision=p.Revision,UncertaintyPercent=p.UncertaintyPct
            };
            ReadSource(record);
            return record;
        }
        private static DriveRecord Drive(AssemblyDrive p) => new DriveRecord {
            Timeline=p.Timeline?.Edges.Select(e=>new[] {e.Seconds,e.ValueAfter}).ToList(),Before=p.Before,During=p.During,On=p.On,Off=p.Off,RampSeconds=p.RampSeconds,Source=Source(p.Evidence)
        };
        public static string Write(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var dto=new DocumentRecord {
                Version=document.Components.Any(c=>c.Infrastructure!=null)?3:2,
                Law=document.Components.Any(c=>c.Infrastructure!=null)?"explicit-physical-node-state-assembly-v3":Law,
                Id=document.Id,
                StepSeconds=document.Step,
                DurationSeconds=document.Duration,
                Nodes=document.Nodes.Select(n=>new NodeRecord {Id=n.Id,InitialVolts=n.InitialVolts}).ToList(),
                Components=document.Components.Select(ComponentRecordOf).ToList()
            };
            foreach(var component in dto.Components)
            {
                RequireEmbeddedBudgets(component);
            }
            string encoded=JsonSerializer.Serialize(dto,Options);
            if(encoded.Length>2097152) throw new ArgumentException("Assembly exceeds strict persisted-document size budget.");
            return encoded;
        }
        private static void RequireEmbeddedBudgets(ComponentRecord component)
        {
            if(component.InstrumentedJson?.Length>524288||component.CoupledJson?.Length>262144
                ||component.AnalogJson?.Length>524288||component.InfrastructureJson?.Length>1048576)
                throw new ArgumentException("Embedded construction exceeds its strict import budget; no unreadable project is exported.");
        }
        private static ComponentRecord ComponentRecordOf(AssemblyComponent c)
        {
            return new ComponentRecord {
                    Id=c.Id,
                    Primitive=c.Primitive?.ToString(),
                    Value=c.Value==null?null:new ScalarRecord {Name=c.Value.Name,Unit=c.Value.Unit,Value=c.Value.Typ,ValidityMinimum=c.Value.Validity?.Min,ValidityMaximum=c.Value.Validity?.Max,ValiditySupport=ScalarValidityJson.Capture(c.Value),Source=Source(c.Value.Provenance)},
                    SeriesOhms=c.SeriesOhms,
                    PrimitiveBodyMetres=new[] {c.Length,c.Width,c.Height},
                    PrimitiveBodyMaterial=c.BodyMaterial,
                    PrimitiveLeadMaterial=c.LeadMaterial,
                    PrimitiveBodySource=Source(c.BodyEvidence),
                    InstrumentedJson=c.Instrumented==null?null:InstrumentedJson.Write(c.Instrumented),
                    CoupledJson=c.Coupled==null?null:CoupledFamilyJson.Write(c.Coupled),
                    AnalogJson=c.Analog==null?null:AssemblyAnalogJson.Write(c.Analog),
                    InfrastructureJson=c.Infrastructure==null?null:AssemblyInfrastructureJson.Write(c.Infrastructure),
                    Drive=Drive(c.Drive),
                    Environment=Drive(c.Environment),
                    PoseMetresDegrees=new[] {c.Pose.X,c.Pose.Y,c.Pose.Z,c.Pose.Degrees},
                    Terminals=c.Terminals.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)
            };
        }
        public static string WriteComponentConstruction(AssemblyComponent component)
        {
            if(component==null) throw new ArgumentNullException(nameof(component));
            var record=ComponentRecordOf(component);
            RequireEmbeddedBudgets(record);
            string text=JsonSerializer.Serialize(record,Options);
            if(text.Length>1048576) throw new ArgumentException("Component construction exceeds portable size budget.");
            return text;
        }
        public static AssemblyComponent ReadComponentConstruction(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>1048576) throw new ArgumentException("Bounded component construction record required.");
            try
            {
                using(var document=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16})) Unique(document.RootElement);
                return ReadComponent(JsonSerializer.Deserialize<ComponentRecord>(text,Options)??throw new ArgumentException("Missing component construction."));
            }
            catch(JsonException ex) { throw new ArgumentException("Malformed component construction JSON.",ex); }
        }
        public static PhysicalAssemblyDocument Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>2097152) throw new ArgumentException("Bounded nonempty assembly document required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16})) Unique(parsed.RootElement);
                var dto=JsonSerializer.Deserialize<DocumentRecord>(text,Options)??throw new ArgumentException("Missing assembly document.");
                bool legacy=dto.Version==1&&dto.Law==LegacyLaw;
                if(!legacy&&!(dto.Version==3&&dto.Law=="explicit-physical-node-state-assembly-v3")&&(dto.Version!=2||dto.Law!=Law)) throw new ArgumentException("Unknown assembly schema/constitutive-adapter law.");
                if(dto.Nodes==null||dto.Nodes.Count>64||dto.Nodes.Any(n=>n==null)||dto.Components==null||dto.Components.Count>40||dto.Components.Any(c=>c==null)) throw new ArgumentException("Complete bounded node and component inventories required.");
                if(dto.Version<3&&dto.Components.Any(c=>c.InfrastructureJson!=null)) throw new ArgumentException("Older assembly versions cannot claim derived infrastructure equations.");
                if(legacy&&dto.Components.Any(c=>c.AnalogJson!=null||c.Drive?.Timeline!=null||c.Environment?.Timeline!=null))
                    throw new ArgumentException("Version-one documents cannot claim the version-two analog or scheduled-source law.");
                return new PhysicalAssemblyDocument(dto.Id,dto.StepSeconds,dto.DurationSeconds,dto.Nodes.Select(n=>new AssemblyNode(n.Id,n.InitialVolts)),dto.Components.Select(ReadComponent));
            }
            catch(JsonException ex) { throw new ArgumentException("Malformed/incomplete physical assembly JSON.",ex); }
        }
        private static AssemblyComponent ReadComponent(ComponentRecord c)
        {
            Coordinates(c.PrimitiveBodyMetres,3);
            Coordinates(c.PoseMetresDegrees,4);
            if(c.Terminals==null||c.Terminals.Count>32) throw new ArgumentException("Explicit complete bounded terminal-node inventory required.");
            AssemblyPrimitive? primitive=c.Primitive==null?null:Named<AssemblyPrimitive>(c.Primitive);
            var value=c.Value==null?null:ParameterSpec.Exact(c.Value.Name,c.Value.Unit,c.Value.Value,ReadSource(c.Value.Source));
            if(c.Value!=null)
            {
                ScalarValidityJson.Restore(value,c.Value.ValidityMinimum,c.Value.ValidityMaximum,c.Value.ValiditySupport);
            }
            var instrumented=c.InstrumentedJson==null?null:InstrumentedJson.Read(c.InstrumentedJson);
            var coupled=c.CoupledJson==null?null:CoupledFamilyJson.Read(c.CoupledJson);
            var pose=new AssemblyPose(c.PoseMetresDegrees[0],c.PoseMetresDegrees[1],c.PoseMetresDegrees[2],c.PoseMetresDegrees[3]);
            return new AssemblyComponent(c.Id,primitive,value,c.SeriesOhms,c.PrimitiveBodyMetres[0],c.PrimitiveBodyMetres[1],c.PrimitiveBodyMetres[2],instrumented,coupled,ReadDrive(c.Drive),ReadDrive(c.Environment),pose,c.Terminals,c.PrimitiveBodyMaterial,c.PrimitiveLeadMaterial,ReadSource(c.PrimitiveBodySource),c.AnalogJson==null?null:AssemblyAnalogJson.Read(c.AnalogJson),c.InfrastructureJson==null?null:AssemblyInfrastructureJson.Read(c.InfrastructureJson));
        }
        private static void Coordinates(double[] values,int count)
        {
            if(values==null||values.Length!=count||values.Any(v=>!double.IsFinite(v))) throw new ArgumentException("Complete finite SI coordinate tuple required.");
        }
        private static AssemblyDrive ReadDrive(DriveRecord d)
        {
            if(d==null) throw new ArgumentException("Explicit attributed source/environment drive required.");
            if(d.Timeline!=null)
            {
                if(d.Timeline.Count>2048||d.Before!=d.During||d.On!=0||d.Off!=10||d.RampSeconds!=0) throw new ArgumentException("Ambiguous or unbounded timeline/pulse source record.");
                foreach(var edge in d.Timeline) Coordinates(edge,2);
                return new AssemblyDrive(new AssemblyDriveTimeline(d.Before,d.Timeline.Select(e=>new AssemblyDriveEdge(e[0],e[1])),ReadSource(d.Source)));
            }
            return new AssemblyDrive(d.Before,d.During,d.On,d.Off,ReadSource(d.Source),d.RampSeconds);
        }
        private static T Named<T>(string name) where T:struct,Enum
        {
            if(!Enum.GetNames<T>().Contains(name,StringComparer.Ordinal)) throw new ArgumentException("Unknown named assembly enum; numeric aliases are refused.");
            return Enum.Parse<T>(name,false);
        }
        private static Provenance ReadSource(InstrumentedJson.SourceDto source)
        {
            if(source==null||string.IsNullOrWhiteSpace(source.Reference)||source.Reference.Length>4000||source.Page?.Length>1000||source.Revision?.Length>1000) throw new ArgumentException("Bounded attributed source required.");
            if(source.UncertaintyPercent.HasValue&&(!double.IsFinite(source.UncertaintyPercent.Value)||source.UncertaintyPercent.Value<0||source.UncertaintyPercent.Value>100)) throw new ArgumentException("Finite uncertainty percentage in [0,100] required.");
            return new Provenance(Named<SourceKind>(source.Kind),source.Reference,source.Page,source.UncertaintyPercent,source.Revision);
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate assembly JSON field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
}
