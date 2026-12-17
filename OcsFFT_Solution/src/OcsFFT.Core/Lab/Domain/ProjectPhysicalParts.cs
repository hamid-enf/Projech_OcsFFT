using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class ProjectPhysicalPart
    {
        public const string DefinitionPrefix="physical.part.";
        private readonly AssemblyComponent _construction;
        public string CatalogId { get; }
        public string Name { get; }
        public ComponentDefinitionId Definition => new ComponentDefinitionId(DefinitionPrefix+CatalogId);
        public IReadOnlyList<string> Pins => _construction.PinIds;
        public string Family => _construction.FamilyName;
        public DipBreakoutCarrier Carrier { get; }
        public double Span => Carrier==null?_construction.Span:Math.Max(_construction.Span,Math.Max(Carrier.Length,Carrier.Width));
        public ProjectPhysicalPart(string catalogId,string name,AssemblyComponent construction,DipBreakoutCarrier carrier=null)
        {
            PhysicalAssemblyDocument.Identifier(catalogId,"physical catalog");
            if(string.IsNullOrWhiteSpace(name)||name.Length>300) throw new ArgumentException("Bounded physical part display name required.");
            if(construction==null) throw new ArgumentNullException(nameof(construction));
            if(construction.Infrastructure!=null) throw new ArgumentException("Derived bench infrastructure cannot masquerade as a placed part. Reopen the authoritative main project with its boards/equipment instead.");
            CatalogId=catalogId;
            Name=name;
            _construction=Copy(construction,"construction",new AssemblyPose(0,0,0,0),construction.PinIds.Select(pin=>new KeyValuePair<string,string>(pin,"unbound")));
            Carrier=carrier;
            carrier?.RequireCompatible(this);
        }
        public static bool IsDefinition(ComponentDefinitionId definition)
        {
            return definition.Value?.StartsWith(DefinitionPrefix,StringComparison.Ordinal)==true;
        }
        private static AssemblyComponent Copy(AssemblyComponent c,string id,AssemblyPose pose,IEnumerable<KeyValuePair<string,string>> terminals)
        {
            return new AssemblyComponent(id,c.Primitive,c.Value,c.SeriesOhms,c.Length,c.Width,c.Height,c.Instrumented,c.Coupled,c.Drive,c.Environment,pose,terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence,c.Analog);
        }
        public AssemblyComponent Bind(string solverId,Placement placement,IEnumerable<KeyValuePair<string,string>> nodes)
        {
            return Copy(_construction,solverId,new AssemblyPose(placement.X,placement.Y,placement.Z,placement.RotationRadians*180/Math.PI),nodes);
        }
        public AssemblyComponent Construction() => Copy(_construction,"construction",new AssemblyPose(0,0,0,0),_construction.Terminals);
        public IsolatedPackagePoint LocalEndpoint(string pin) => Carrier==null
            ?_construction.LocalEnd(pin,_construction.Instrumented?.Connector==null?0:_construction.Drive.Before)
            :Carrier.Terminal(pin).HeaderEnd;
        public ProjectPhysicalPart WithoutCarrier() => new ProjectPhysicalPart(CatalogId,Name,_construction);
        public ProjectPhysicalPart WithCarrier(double pitch=DipBreakoutCarrier.StandardPitch,double rowSpacing=4*DipBreakoutCarrier.StandardPitch)
        {
            var bare=WithoutCarrier();
            return new ProjectPhysicalPart(CatalogId,Name,_construction,DipBreakoutCarrier.Create(bare,pitch,rowSpacing));
        }
        public void Validate(ComponentInstance component)
        {
            if(component==null||component.Definition!=Definition) throw new ArgumentException("Physical part record and graph definition disagree.");
            if(component.Pins.Count!=Pins.Count||component.Pins.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=Pins.Count||Pins.Any(pin=>!component.HasPin(pin)))
                throw new ArgumentException("Physical package pins and the main graph terminal inventory disagree: "+component.Id);
        }
        public ProjectPhysicalPart WithConstruction(AssemblyComponent construction)
        {
            if(construction==null||construction.PinIds.Count!=Pins.Count||Pins.Any(pin=>!construction.PinIds.Contains(pin)))
                throw new ArgumentException("Construction replacement must preserve the complete external pin inventory.");
            if(Carrier!=null&&!Pins.SequenceEqual(construction.PinIds,StringComparer.Ordinal))
                throw new ArgumentException("Carrier header numbers require stable ordered device pins during construction edits.");
            var next=new ProjectPhysicalPart(CatalogId,Name,construction);
            return Carrier==null?next:next.WithCarrier(Carrier.Pitch,Carrier.RowSpacing);
        }
    }
    public sealed class ProjectPhysicalPartMap
    {
        private readonly SortedDictionary<string,ProjectPhysicalPart> _parts=new SortedDictionary<string,ProjectPhysicalPart>(StringComparer.Ordinal);
        public int Count => _parts.Count;
        public IEnumerable<ComponentInstanceId> Ids => _parts.Keys.Select(id=>new ComponentInstanceId(id));
        public void Set(ComponentInstanceId id,ProjectPhysicalPart part)
        {
            if(id.IsEmpty||part==null) throw new ArgumentException("Explicit main-project identity and retained physical construction required.");
            if(!_parts.ContainsKey(id.Value)&&Count>=40) throw new ArgumentException("Physical-project construction inventory exceeds forty-part support budget.");
            _parts[id.Value]=part;
        }
        public bool TryGet(ComponentInstanceId id,out ProjectPhysicalPart part)
        {
            part=null;
            return !id.IsEmpty&&_parts.TryGetValue(id.Value,out part);
        }
        public ProjectPhysicalPart Require(ComponentInstanceId id)
        {
            return TryGet(id,out var part)?part:throw new ArgumentException("Missing retained main-project physical construction: "+id);
        }
        public bool Remove(ComponentInstanceId id) => !id.IsEmpty&&_parts.Remove(id.Value);
        public ProjectPhysicalPartMap Clone()
        {
            var result=new ProjectPhysicalPartMap();
            foreach(var pair in _parts) result.Set(new ComponentInstanceId(pair.Key),pair.Value);
            return result;
        }
        public void Validate(CircuitGraph graph,ValueMap legacy)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            foreach(var id in Ids)
            {
                var component=graph.Component(id)??throw new ArgumentException("Orphan retained physical record: "+id);
                Require(id).Validate(component);
                if(legacy!=null&&legacy.TryGet(id,out _)) throw new ArgumentException("A physical construction cannot simultaneously carry a legacy primary/source equivalent: "+id);
            }
            foreach(var component in graph.Components)
                if(ProjectPhysicalPart.IsDefinition(component.Definition)&&!TryGet(component.Id,out _))
                    throw new ArgumentException("Physical main-project definition is missing its retained law/package record: "+component.Id);
        }
    }
    public sealed class ProjectPhysicalSettings
    {
        private readonly SortedDictionary<string,double> _initial=new SortedDictionary<string,double>(StringComparer.Ordinal);
        public double Step { get; }
        public double Duration { get; }
        public bool UseNominalInfrastructure { get; }
        public IReadOnlyDictionary<string,double> InitialVolts => new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(_initial);
        public ProjectPhysicalSettings(double step=.00001,double duration=.001,IEnumerable<KeyValuePair<string,double>> initial=null,bool useNominalInfrastructure=false)
        {
            CoupledTimeGrid.RequireRun(step,duration,16000);
            UseNominalInfrastructure=useNominalInfrastructure;
            Step=step;
            Duration=duration;
            foreach(var pair in initial??Array.Empty<KeyValuePair<string,double>>())
            {
                if(string.IsNullOrWhiteSpace(pair.Key)||pair.Key.Length>300||_initial.ContainsKey(pair.Key)) throw new ArgumentException("Distinct bounded main-net initial-condition identity required.");
                new NetId(pair.Key);
                InstrumentedInputs.Range(pair.Value,-1000,1000,"Main-net initial potential");
                if(_initial.Count==64) throw new ArgumentException("Initial-condition inventory exceeds shared nodal budget.");
                _initial.Add(pair.Key,pair.Value);
            }
            if(_initial.Count>64) throw new ArgumentException("Initial-condition inventory exceeds shared nodal budget.");
        }
        public double Initial(NetId id)
        {
            if(id.IsEmpty) throw new ArgumentException("Explicit main-net identity required.");
            return _initial.TryGetValue(id.Value,out double value)?value:0;
        }
        public ProjectPhysicalSettings WithTiming(double step,double duration) => new ProjectPhysicalSettings(step,duration,_initial,UseNominalInfrastructure);
        /// <summary>VH-01: an in-memory copy for LabProject.Clone. The
        /// constructor re-materializes the initial-condition map into its own
        /// sorted dictionary, so the copy shares no storage with the original
        /// and keeps the timing, the inventory and the nominal-infrastructure
        /// flag exactly as the JSON round-trip would have.</summary>
        public ProjectPhysicalSettings Clone() =>
            new ProjectPhysicalSettings(Step,Duration,_initial,UseNominalInfrastructure);
        public ProjectPhysicalSettings WithInitial(NetId id,double value)
        {
            if(id.IsEmpty) throw new ArgumentException("Existing main net identity required.");
            var next=_initial.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
            next[id.Value]=value;
            return new ProjectPhysicalSettings(Step,Duration,next,UseNominalInfrastructure);
        }
        public void Validate(CircuitGraph graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            foreach(var pair in _initial)
            {
                var net=graph.Net(new NetId(pair.Key))??throw new ArgumentException("Initial potential refers to a missing main-project net: "+pair.Key);
                if(net.IsGround&&pair.Value!=0) throw new ArgumentException("Explicit reference net must have zero initial potential.");
            }
        }
        public ProjectPhysicalSettings Prune(CircuitGraph graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            return new ProjectPhysicalSettings(Step,Duration,_initial.Where(p=>graph.Net(new NetId(p.Key))!=null),UseNominalInfrastructure);
        }
    }
}
