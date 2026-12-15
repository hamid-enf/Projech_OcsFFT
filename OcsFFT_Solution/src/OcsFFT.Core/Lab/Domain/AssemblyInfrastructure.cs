using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum InfrastructureBranchKind { Resistance, Capacitance, Inductance, Supply, Generator, Junction }
    public sealed class InfrastructureNode
    {
        public string Id { get; }
        public string Origin { get; }
        public string Pin { get; }
        public double Initial { get; }
        [JsonConstructor]
        public InfrastructureNode(string id,string origin,string pin,double initial)
        {
            PhysicalAssemblyDocument.Identifier(id,"infrastructure node");
            if(string.IsNullOrWhiteSpace(origin)||origin.Length>500||!double.IsFinite(initial)||Math.Abs(initial)>1000) throw new ArgumentException("Explicit bounded infrastructure identity/initial condition required.");
            if(pin!=null) PhysicalAssemblyDocument.Identifier(pin,"infrastructure interface pin");
            Id=id;
            Origin=origin;
            Pin=pin;
            Initial=initial;
        }
    }
    public sealed class InfrastructureSupply
    {
        public DcSupplyRange Range { get; }
        public double Voltage { get; }
        public double CurrentLimit { get; }
        public double Resistance { get; }
        public double OverVoltage { get; }
        public bool Enabled { get; }
        public bool TripOnOverCurrent { get; }
        public DcSupplyTrip InitialTrip { get; }
        public double NoiseRms { get; }
        public double NoiseHz { get; }
        public uint NoiseSeed { get; }
        [JsonConstructor]
        public InfrastructureSupply(DcSupplyRange range,double voltage,double currentLimit,double resistance,double overVoltage,bool enabled,bool tripOnOverCurrent,DcSupplyTrip initialTrip,double noiseRms,double noiseHz,uint noiseSeed)
        {
            if(!Enum.IsDefined(initialTrip)) throw new ArgumentException("Unknown retained supply trip state.");
            var validated=new DcSupplySettings(range,voltage,currentLimit,resistance,overVoltage,enabled,tripOnOverCurrent,false,0,noiseRms,noiseHz,noiseSeed);
            Range=validated.Range;
            Voltage=validated.Voltage;
            CurrentLimit=validated.CurrentLimit;
            Resistance=validated.OutputResistance;
            OverVoltage=validated.OverVoltage;
            Enabled=validated.Enabled;
            TripOnOverCurrent=validated.TripOnOverCurrent;
            InitialTrip=initialTrip;
            NoiseRms=validated.NoiseRmsVolts;
            NoiseHz=validated.NoiseKnotRateHz;
            NoiseSeed=validated.NoiseSeed;
        }
        public static InfrastructureSupply From(DcSupplyChannel channel)
        {
            var s=channel.Settings;
            return new InfrastructureSupply(s.Range,s.Voltage,s.CurrentLimit,s.OutputResistance,s.OverVoltage,s.Enabled,s.TripOnOverCurrent,channel.Trip,s.NoiseRmsVolts,s.NoiseKnotRateHz,s.NoiseSeed);
        }
        public double Setpoint(double seconds) => Voltage+SimulationNoise.Volts(seconds,NoiseRms,NoiseHz,NoiseSeed);
    }
    public sealed class InfrastructureBranch
    {
        public string Id { get; }
        public string Origin { get; }
        public InfrastructureBranchKind Kind { get; }
        public string Positive { get; }
        public string Negative { get; }
        public double Value { get; }
        public string Evidence { get; }
        public SourceKind EvidenceKind { get; }
        public double OriginalMinimum { get; }
        public double OriginalMaximum { get; }
        public InfrastructureJunctionLaw JunctionLaw { get; }
        public InfrastructureStorageLaw StorageLaw { get; }
        public InfrastructureThermalLaw ThermalLaw { get; }
        public double? EvidenceUncertaintyPercent { get; }
        public InfrastructureSupply Supply { get; }
        public GeneratorSettings Generator { get; }
        [JsonConstructor]
        public InfrastructureBranch(string id,string origin,InfrastructureBranchKind kind,string positive,string negative,double value,string evidence,SourceKind evidenceKind,InfrastructureSupply supply=null,GeneratorSettings generator=null,double originalMinimum=-1,double originalMaximum=-1,InfrastructureStorageLaw storageLaw=null,InfrastructureThermalLaw thermalLaw=null,double? evidenceUncertaintyPercent=null,InfrastructureJunctionLaw junctionLaw=null)
        {
            PhysicalAssemblyDocument.Identifier(id,"infrastructure branch");
            PhysicalAssemblyDocument.Identifier(positive,"branch positive node");
            PhysicalAssemblyDocument.Identifier(negative,"branch negative node");
            if(!Enum.IsDefined(kind)||!Enum.IsDefined(evidenceKind)||string.IsNullOrWhiteSpace(origin)||origin.Length>500||string.IsNullOrWhiteSpace(evidence)||evidence.Length>4000)
                throw new ArgumentException("Attributed bounded infrastructure law required.");
            if(!double.IsFinite(value)||value<0||value>1e12) throw new ArgumentException("Finite nonnegative retained infrastructure coefficient required.");
            if(kind==InfrastructureBranchKind.Resistance&&value<1e-9||kind==InfrastructureBranchKind.Capacitance&&(value<1e-18||value>1)||kind==InfrastructureBranchKind.Inductance&&(value<1e-15||value>100))
                throw new ArgumentException("Infrastructure scalar is outside its dimensional support.");
            if((kind==InfrastructureBranchKind.Supply)!=(supply!=null)||(kind==InfrastructureBranchKind.Generator)!=(generator!=null)) throw new ArgumentException("Independent supply/generator laws cannot be inferred from passive values or package sharing.");
            if((supply!=null||generator!=null)&&value!=0) throw new ArgumentException("Bench source cannot carry a competing passive coefficient.");
            if(positive==negative&&kind==InfrastructureBranchKind.Inductance) throw new ArgumentException("Shorted ideal infrastructure inductance has no unique branch current; retain finite conductor resistance as its separate series branch.");
            if(originalMinimum<0&&originalMinimum!=-1||originalMaximum<0&&originalMaximum!=-1)
                throw new ArgumentException("Original physical coefficient bounds cannot be negative; only omitted bounds use the explicit constructor sentinel.");
            double low=originalMinimum==-1?value:originalMinimum,high=originalMaximum==-1?value:originalMaximum;
            if(!double.IsFinite(low)||!double.IsFinite(high)||low>value||high<value) throw new ArgumentException("Original infrastructure interval must contain the explicitly selected scalar.");
            if(storageLaw!=null&&((kind!=InfrastructureBranchKind.Capacitance||storageLaw.Kind!=Enf.OcsFFT.Core.Lab.Solver.ElementKind.Capacitor)&&(kind!=InfrastructureBranchKind.Inductance||storageLaw.Kind!=Enf.OcsFFT.Core.Lab.Solver.ElementKind.Inductor)))
                throw new ArgumentException("Charge-voltage and flux-current laws cannot be shared by package or attached to another branch kind.");
            if(thermalLaw!=null&&kind!=InfrastructureBranchKind.Resistance) throw new ArgumentException("Joule-heated resistor needs its own resistive primary branch.");
            if(evidenceUncertaintyPercent.HasValue&&(!double.IsFinite(evidenceUncertaintyPercent.Value)||evidenceUncertaintyPercent.Value<0)) throw new ArgumentException("Finite original uncertainty required.");
            if((evidenceKind==SourceKind.Estimated||evidenceKind==SourceKind.CurveExtracted)&&!(evidenceUncertaintyPercent>0)) throw new ArgumentException("Estimated branch evidence must preserve original stated uncertainty; none is invented.");
            if((kind==InfrastructureBranchKind.Junction)!=(junctionLaw!=null)) throw new ArgumentException("Junction current law must retain its complete independent Is/n/Rs and extension construction.");
            if(junctionLaw!=null&&value!=0) throw new ArgumentException("Conduction law cannot also carry a competing scalar coefficient.");
            JunctionLaw=junctionLaw;
            StorageLaw=storageLaw;
            ThermalLaw=thermalLaw;
            EvidenceUncertaintyPercent=evidenceUncertaintyPercent;
            OriginalMinimum=low;
            OriginalMaximum=high;
            Id=id;
            Origin=origin;
            Kind=kind;
            Positive=positive;
            Negative=negative;
            Value=value;
            Evidence=evidence;
            EvidenceKind=evidenceKind;
            Supply=supply;
            Generator=generator;
        }
    }
    public sealed class InfrastructurePhysicalLead
    {
        public string Pin { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double Radius { get; }
        public string Evidence { get; }
        [JsonConstructor]
        public InfrastructurePhysicalLead(string pin,double x,double y,double z,double radius,string evidence)
        {
            PhysicalAssemblyDocument.Identifier(pin,"independent infrastructure-backed body pin");
            foreach(double coordinate in new[] {x,y,z})
                if(!double.IsFinite(coordinate)||Math.Abs(coordinate)>.2) throw new ArgumentException("Bounded independent retained lead coordinates required.");
            if(!double.IsFinite(radius)||radius<=0||radius>.01||string.IsNullOrWhiteSpace(evidence)||evidence.Length>4000)
                throw new ArgumentException("Explicit independent physical lead radius/evidence required.");
            Pin=pin;
            X=x;
            Y=y;
            Z=z;
            Radius=radius;
            Evidence=evidence;
        }
    }
    public sealed class AssemblyInfrastructure
    {
        public const string Law="retained-bench-copper-interface-v1";
        public IReadOnlyList<InfrastructurePhysicalLead> PhysicalLeads { get; }
        public IReadOnlyList<InfrastructureMutualField> MutualFields { get; }
        public IReadOnlyList<InfrastructureNode> Nodes { get; }
        public IReadOnlyList<InfrastructureBranch> Branches { get; }
        public IReadOnlyList<string> Pins { get; }
        public string Description { get; }
        public AssemblyInfrastructure(IEnumerable<InfrastructureNode> nodes,IEnumerable<InfrastructureBranch> branches,string description,IEnumerable<InfrastructurePhysicalLead> physicalLeads=null,IEnumerable<InfrastructureMutualField> mutualFields=null)
        {
            var n=nodes?.ToArray()??throw new ArgumentNullException(nameof(nodes));
            var b=branches?.ToArray()??throw new ArgumentNullException(nameof(branches));
            if(n.Length<1||n.Length>160||n.Any(x=>x==null)||n.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=n.Length)
                throw new ArgumentException("One to 160 explicit infrastructure nodes required.");
            if(b.Length<1||b.Length>512||b.Any(x=>x==null)||b.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=b.Length)
                throw new ArgumentException("One to 512 independent attributed infrastructure branches required.");
            var ids=new HashSet<string>(n.Select(x=>x.Id),StringComparer.Ordinal);
            if(b.Any(x=>!ids.Contains(x.Positive)||!ids.Contains(x.Negative))) throw new ArgumentException("Infrastructure branch references an undeclared physical node.");
            var pins=n.Where(x=>x.Pin!=null).Select(x=>x.Pin).ToArray();
            if(pins.Length<1||pins.Length>32||pins.Distinct(StringComparer.Ordinal).Count()!=pins.Length) throw new ArgumentException("Distinct bounded infrastructure interface inventory required.");
            if(n.Any(x=>x.Pin==null&&!b.Any(y=>y.Positive==x.Id||y.Negative==x.Id))) throw new ArgumentException("Unused internal copper node would have no equation; it cannot be silently grounded.");
            if(string.IsNullOrWhiteSpace(description)||description.Length>4000) throw new ArgumentException("Explicit infrastructure construction context required.");
            var leads=physicalLeads?.ToArray()??Array.Empty<InfrastructurePhysicalLead>();
            if(leads.Any(l=>l==null)||leads.Length!=0&&(leads.Length!=pins.Length||leads.Select(l=>l.Pin).Distinct(StringComparer.Ordinal).Count()!=pins.Length||leads.Any(l=>!pins.Contains(l.Pin))))
                throw new ArgumentException("An infrastructure-backed actual body must retain every independent physical terminal exactly once. Aggregate copper has no fabricated body leads.");
            var fields=mutualFields?.ToArray()??Array.Empty<InfrastructureMutualField>();
            if(fields.Length>32||fields.Any(f=>f==null)||fields.Select(f=>f.Id).Distinct(StringComparer.Ordinal).Count()!=fields.Length)
                throw new ArgumentException("Distinct bounded independent mutual field inventory required.");
            var windingOwners=new HashSet<string>(StringComparer.Ordinal);
            foreach(var field in fields)
            {
                field.RequireBranches(b);
                foreach(string winding in field.Windings)
                    if(!windingOwners.Add(winding)) throw new ArgumentException("A winding cannot belong to two competing shared magnetic fields.");
            }
            MutualFields=Array.AsReadOnly(fields);
            PhysicalLeads=Array.AsReadOnly(leads);
            Nodes=Array.AsReadOnly(n);
            Branches=Array.AsReadOnly(b);
            Pins=Array.AsReadOnly(pins);
            Description=description;
        }
        public double MaximumStep(double requested)
        {
            double step=requested;
            foreach(var b in Branches)
            {
                if(b.Generator?.Enabled==true) step=Math.Min(step,b.Generator.MaximumStepSeconds());
                if(b.Supply?.NoiseRms>0) step=Math.Min(step,1/(20*b.Supply.NoiseHz));
            }
            return step;
        }
    }
    public static class AssemblyInfrastructureJson
    {
        private sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Description { get; set; }
            public required List<InfrastructureNode> Nodes { get; set; }
            public required List<InfrastructureBranch> Branches { get; set; }
            public List<InfrastructurePhysicalLead> PhysicalLeads { get; set; }
            public List<InfrastructureMutualField> MutualFields { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true,MaxDepth=20,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(AssemblyInfrastructure model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            string json=JsonSerializer.Serialize(new Record {Version=model.MutualFields.Count>0?4:model.Branches.Any(b=>b.JunctionLaw?.Dynamics!=null||b.JunctionLaw?.Optics!=null)?3:2,Law=AssemblyInfrastructure.Law,Description=model.Description,Nodes=model.Nodes.ToList(),Branches=model.Branches.ToList(),PhysicalLeads=model.PhysicalLeads.ToList(),MutualFields=model.MutualFields.Count==0?null:model.MutualFields.ToList()},Options);
            if(json.Length>1048576) throw new ArgumentException("Infrastructure record exceeds portable bounded budget.");
            return json;
        }
        public static AssemblyInfrastructure Read(string json)
        {
            if(string.IsNullOrWhiteSpace(json)||json.Length>1048576) throw new ArgumentException("Bounded strict infrastructure construction required.");
            try
            {
                using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=20})) Unique(document.RootElement);
                var record=JsonSerializer.Deserialize<Record>(json,Options)??throw new ArgumentException("Missing infrastructure record.");
                if((record.Version!=1&&record.Version!=2&&record.Version!=3&&record.Version!=4)||record.Law!=AssemblyInfrastructure.Law) throw new ArgumentException("Unknown physical infrastructure law/version.");
                if(record.Nodes==null||record.Nodes.Count<1||record.Nodes.Count>160||record.Nodes.Any(n=>n==null)
                    ||record.Branches==null||record.Branches.Count<1||record.Branches.Count>512||record.Branches.Any(b=>b==null))
                    throw new ArgumentException("Complete bounded infrastructure node and branch inventories required.");
                if(record.Version<2&&record.Branches.Any(b=>b.StorageLaw!=null||b.ThermalLaw!=null||b.JunctionLaw!=null)) throw new ArgumentException("Version one cannot assert newly retained nonlinear/thermal laws.");
                if(record.Version<3&&record.Branches.Any(b=>b.JunctionLaw?.Dynamics!=null||b.JunctionLaw?.Optics!=null)) throw new ArgumentException("Only format three can retain independent charge, PIN population or spectral collection.");
                if(record.Version<4&&record.MutualFields?.Count>0) throw new ArgumentException("Only format four can assert retained mutual winding fields.");
                return new AssemblyInfrastructure(record.Nodes,record.Branches,record.Description,record.PhysicalLeads,record.MutualFields);
            }
            catch(JsonException ex) { throw new ArgumentException("Malformed/incomplete infrastructure record.",ex); }
        }
        private static void Unique(JsonElement value)
        {
            if(value.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in value.EnumerateObject())
                {
                    if(!names.Add(field.Name)) throw new ArgumentException("Duplicate infrastructure field: "+field.Name);
                    Unique(field.Value);
                }
            }
            if(value.ValueKind==JsonValueKind.Array)
                foreach(var item in value.EnumerateArray()) Unique(item);
        }
    }
}
