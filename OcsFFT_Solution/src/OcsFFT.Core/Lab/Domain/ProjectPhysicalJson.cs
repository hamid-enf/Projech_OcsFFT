using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class ProjectPhysicalJson
    {
        public sealed class CarrierRecord
        {
            public required double Pitch { get; set; }
            public required double RowSpacing { get; set; }
            public required List<string> Pins { get; set; }
        }
        public sealed class PartRecord
        {
            public required string Owner { get; set; }
            public required string CatalogId { get; set; }
            public required string Name { get; set; }
            public required string Construction { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public CarrierRecord Carrier { get; set; }
        }
        public sealed class SettingsRecord
        {
            public bool UseNominalInfrastructure { get; set; }
            public required double Step { get; set; }
            public required double Duration { get; set; }
            public required Dictionary<string,double> InitialVolts { get; set; }
        }
        public sealed class NetworkRecord
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required List<PartRecord> Parts { get; set; }
            public required SettingsRecord Settings { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,
            MaxDepth=20,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(ProjectPhysicalPartMap parts,ProjectPhysicalSettings settings)
        {
            if(parts==null||settings==null) throw new ArgumentNullException();
            var record=new NetworkRecord {
                Version=1,
                Law="main-graph-retained-physical-parts-v1",
                Parts=parts.Ids.Select(id=> {
                    var p=parts.Require(id);
                    return new PartRecord {Owner=id.Value,CatalogId=p.CatalogId,Name=p.Name,Construction=PhysicalAssemblyJson.WriteComponentConstruction(p.Construction()),
                        Carrier=p.Carrier==null?null:new CarrierRecord {Pitch=p.Carrier.Pitch,RowSpacing=p.Carrier.RowSpacing,Pins=p.Carrier.Terminals.Select(t=>t.Pin).ToList()}};
                }).ToList(),
                Settings=new SettingsRecord {UseNominalInfrastructure=settings.UseNominalInfrastructure,Step=settings.Step,Duration=settings.Duration,InitialVolts=settings.InitialVolts.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)}
            };
            string encoded=JsonSerializer.Serialize(record,Options);
            if(encoded.Length>4194304) throw new ArgumentException("Main-project physical records exceed four-megacharacter interchange budget.");
            return encoded;
        }
        public static (ProjectPhysicalPartMap parts,ProjectPhysicalSettings settings) Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>4194304) throw new ArgumentException("Bounded main-project physical record required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=20})) Unique(parsed.RootElement);
                var record=JsonSerializer.Deserialize<NetworkRecord>(text,Options)??throw new ArgumentException("Missing main-project physical record.");
                if(record.Version!=1||record.Law!="main-graph-retained-physical-parts-v1") throw new ArgumentException("Unknown retained main-project physical law.");
                if(record.Parts==null||record.Parts.Count>40||record.Parts.Any(p=>p==null)||record.Parts.Select(p=>p.Owner).Distinct(StringComparer.Ordinal).Count()!=record.Parts.Count)
                    throw new ArgumentException("Complete distinct bounded main physical inventory required.");
                if(record.Settings?.InitialVolts==null||record.Settings.InitialVolts.Count>64) throw new ArgumentException("Complete explicit bounded nodal settings required.");
                var parts=new ProjectPhysicalPartMap();
                foreach(var row in record.Parts)
                {
                    var construction=PhysicalAssemblyJson.ReadComponentConstruction(row.Construction);
                    if(construction.Id!="construction"||construction.Pose.X!=0||construction.Pose.Y!=0||construction.Pose.Z!=0||construction.Pose.Degrees!=0||construction.Terminals.Values.Any(v=>v!="unbound"))
                        throw new ArgumentException("Physical value records cannot carry a competing placement or node topology. Main Graph and Placements remain authoritative.");
                    var part=new ProjectPhysicalPart(row.CatalogId,row.Name,construction);
                    if(row.Carrier!=null)
                    {
                        if(row.Carrier.Pins==null||!part.Pins.SequenceEqual(row.Carrier.Pins,StringComparer.Ordinal))
                            throw new ArgumentException("Persisted carrier mapping must match every ordered actual device pin.");
                        part=part.WithCarrier(row.Carrier.Pitch,row.Carrier.RowSpacing);
                    }
                    parts.Set(new ComponentInstanceId(row.Owner),part);
                }
                return (parts,new ProjectPhysicalSettings(record.Settings.Step,record.Settings.Duration,record.Settings.InitialVolts,record.Settings.UseNominalInfrastructure));
            }
            catch(JsonException ex) { throw new ArgumentException("Malformed or incomplete main-project physical JSON.",ex); }
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var fields=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in element.EnumerateObject())
                {
                    if(!fields.Add(field.Name)) throw new ArgumentException("Duplicate retained main-project physical field: "+field.Name);
                    Unique(field.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
    public sealed partial class LabProject
    {
        public ProjectPhysicalPartMap PhysicalParts=new ProjectPhysicalPartMap();
        public ProjectPhysicalSettings PhysicalSettings=new ProjectPhysicalSettings();
        private void ValidatePhysicalParts()
        {
            if(PhysicalParts==null||PhysicalSettings==null) throw new ArgumentException("Missing main-project retained physical records/settings.");
            PhysicalParts.Validate(Graph,Values);
            PhysicalSettings.Validate(Graph);
        }
        private void ReadPhysicalParts(JsonElement root)
        {
            if(root.EnumerateObject().Count(p=>p.Name=="physicalNetwork")>1) throw new ArgumentException("Duplicate authoritative physicalNetwork root field.");
            if(root.TryGetProperty("physicalNetwork",out var physical))
            {
                var loaded=ProjectPhysicalJson.Read(physical.GetRawText());
                if(root.TryGetProperty("schemaVersion",out var version)&&version.GetInt32()<45&&
                    (loaded.parts.Count>0||loaded.settings.InitialVolts.Count>0||loaded.settings.Step!=.00001||loaded.settings.Duration!=.001))
                    throw new ArgumentException("Pre-45 documents cannot assert newly introduced retained physical laws or analysis settings.");
                if(root.TryGetProperty("schemaVersion",out var policyVersion)&&policyVersion.GetInt32()<46&&loaded.settings.UseNominalInfrastructure) throw new ArgumentException("Pre-46 documents cannot claim explicit nominal-infrastructure selection.");
                PhysicalParts=loaded.parts;
                PhysicalSettings=loaded.settings;
            }
            ValidatePhysicalParts();
        }
    }
}
