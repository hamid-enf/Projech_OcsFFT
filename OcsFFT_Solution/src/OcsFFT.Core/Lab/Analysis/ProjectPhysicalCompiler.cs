using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ProjectPhysicalProblem
    {
        public string Owner { get; }
        public string Detail { get; }
        public string Remedy { get; }
        public ProjectPhysicalProblem(string owner,string detail,string remedy)
        {
            Owner=owner;
            Detail=detail;
            Remedy=remedy;
        }
        public override string ToString() => Owner+": "+Detail+" — "+Remedy;
    }
    public sealed class ProjectPhysicalCompilation
    {
        public PhysicalAssemblyDocument Assembly { get; }
        public IReadOnlyList<ProjectPhysicalProblem> Problems { get; }
        public IReadOnlyDictionary<string,ComponentInstanceId> ComponentOwners { get; }
        public IReadOnlyDictionary<string,NetId> NodeOwners { get; }
        public IReadOnlyDictionary<string,PinId> TerminalOwners { get; }
        public bool Ok => Assembly!=null&&Problems.Count==0;
        internal ProjectPhysicalCompilation(PhysicalAssemblyDocument assembly,IEnumerable<ProjectPhysicalProblem> problems,
            IDictionary<string,ComponentInstanceId> components,IDictionary<string,NetId> nodes,IDictionary<string,PinId> terminals)
        {
            Assembly=assembly;
            Problems=Array.AsReadOnly(problems.ToArray());
            ComponentOwners=new System.Collections.ObjectModel.ReadOnlyDictionary<string,ComponentInstanceId>(new Dictionary<string,ComponentInstanceId>(components,StringComparer.Ordinal));
            NodeOwners=new System.Collections.ObjectModel.ReadOnlyDictionary<string,NetId>(new Dictionary<string,NetId>(nodes,StringComparer.Ordinal));
            TerminalOwners=new System.Collections.ObjectModel.ReadOnlyDictionary<string,PinId>(new Dictionary<string,PinId>(terminals,StringComparer.Ordinal));
        }
        public PhysicalAssemblyDocument RequireAssembly()
        {
            if(!Ok) throw new InvalidOperationException(Describe());
            return Assembly;
        }
        public string Describe()
        {
            var text=new StringBuilder("Main Graph → physical nodal/state compilation\n");
            text.AppendLine("Graph alone supplies connectivity; Placements alone supplies pose; typed physical records supply laws/packages/boundaries. No saved prototype node bindings are compiled.");
            if(!Ok)
            {
                text.AppendLine("REFUSED as a whole. No partial network, omitted device or legacy equivalent is published.");
                foreach(var p in Problems) text.AppendLine(p.ToString());
                return text.ToString();
            }
            foreach(var pair in ComponentOwners) text.Append(pair.Value).Append(" → solver ").AppendLine(pair.Key);
            foreach(var pair in NodeOwners) text.Append(pair.Value).Append(" → solver node ").AppendLine(pair.Key);
            if(Assembly.Components.Any(c=>c.Infrastructure!=null)) text.AppendLine("Derived infrastructure is a separately labelled solver multiport, not an authored MAIN component. Its NET interface pins map actual main nets; internal copper/bench branches remain independently attributed in its ledger.");
            text.AppendLine("Unnamed initial potentials default explicitly to zero; this is an initial condition, not an operating-point solve. Floating islands are not grounded automatically.");
            return text.ToString();
        }
    }
    public static class ProjectPhysicalCompiler
    {
        /// <summary>
        /// One numerical anchor per connected island of physical terminals,
        /// deterministically the lowest net id (ordinal) of each island.
        /// Two terminals of one component belong to the same island: every
        /// retained model keeps finite inter-terminal paths, so anchoring
        /// one terminal gives the whole device a structural reference path.
        /// Used only when the document has no explicit datum and no
        /// attached bench source — the source-free half of BenchReference's
        /// independent-domain policy.
        /// </summary>
        private static List<NetId> IslandAnchors(LabProject project,IEnumerable<ComponentInstance> active)
        {
            var parent=new Dictionary<NetId,NetId>();
            NetId Find(NetId node)
            {
                NetId root=node;
                while(parent.TryGetValue(root,out NetId up)&&!up.Equals(root)) root=up;
                while(parent.TryGetValue(node,out NetId up)&&!up.Equals(node))
                {
                    NetId next=up;
                    parent[node]=root;
                    node=next;
                }
                return root;
            }
            void Union(NetId first,NetId second)
            {
                if(!parent.ContainsKey(first)) parent[first]=first;
                if(!parent.ContainsKey(second)) parent[second]=second;
                NetId a=Find(first),b=Find(second);
                if(a.Equals(b)) return;
                if(StringComparer.Ordinal.Compare(a.Value,b.Value)<=0) parent[b]=a;
                else parent[a]=b;
            }
            foreach(var part in active)
            {
                bool have=false;
                NetId first=default;
                foreach(var pin in part.Pins)
                {
                    NetId net=project.Graph.NetOf(PinId.Of(part.Id,pin.Name));
                    if(net.IsEmpty) continue;
                    if(!have) { first=net; have=true; if(!parent.ContainsKey(net)) parent[net]=net; }
                    else Union(first,net);
                }
            }
            var anchors=new Dictionary<NetId,NetId>();
            foreach(var node in parent.Keys)
            {
                NetId root=Find(node);
                if(!anchors.TryGetValue(root,out NetId current)
                    || StringComparer.Ordinal.Compare(node.Value,current.Value)<0)
                    anchors[root]=node;
            }
            var ordered=new List<NetId>(anchors.Values);
            ordered.Sort((x,y)=>StringComparer.Ordinal.Compare(x.Value,y.Value));
            return ordered;
        }
        public static ProjectPhysicalCompilation Compile(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var problems=new List<ProjectPhysicalProblem>();
            var components=new Dictionary<string,ComponentInstanceId>(StringComparer.Ordinal);
            var nodes=new Dictionary<string,NetId>(StringComparer.Ordinal);
            var terminals=new Dictionary<string,PinId>(StringComparer.Ordinal);
            void Problem(string owner,string detail,string remedy) => problems.Add(new ProjectPhysicalProblem(owner,detail,remedy));
            try
            {
                project.PhysicalParts.Validate(project.Graph,project.Values);
                project.PhysicalSettings.Validate(project.Graph);
            }
            catch(ArgumentException ex) { Problem("document",ex.Message,"Repair the typed physical record before compiling."); }
            try
            {
                var inventory=ProjectPhysicalContactInventory.Inspect(project);
                foreach(var conflict in inventory.Conflicts)
                    Problem(conflict.Location.ToString(),"Actual physical aperture is occupied by multiple independent leads/tips.","Detach or move one actual contact; shared copper never means shared aperture occupancy.");
            }
            catch(ArgumentException ex) { Problem("physical-contact-inventory",ex.Message,"Repair the actual persisted hole identities."); }
            foreach(var issue in project.Graph.Validate().Where(p=>p.Severity=="error")) Problem(issue.Object,issue.Detail,issue.Remedy);
            var active=project.Graph.Components.Where(c=>c.Definition.Value!="reference.voltage").OrderBy(c=>c.Id.Value,StringComparer.Ordinal).ToArray();
            var references=project.Graph.Nets.Where(n=>n.IsGround).Select(n=>n.Id).ToList();
            foreach(var marker in project.Graph.Components.Where(c=>c.Definition.Value=="reference.voltage"))
            {
                var id=project.Graph.NetOf(PinId.Of(marker.Id,"ref"));
                if(id.IsEmpty) Problem(marker.Id.Value,"Reference marker is unconnected.","Wire its actual ref pin to the intended datum node.");
                else if(!references.Contains(id)) references.Add(id);
            }
            // Mirror BenchReference's legacy rule so a wired bench circuit
            // can start: an instrument return that is actually present as a
            // graph net is an EXPLICIT datum — the operator connected it —
            // not a hidden reference. A floating supply (no wired return net)
            // still counts as nothing, and an explicit marker/ground always
            // wins because this fallback only runs when nothing else
            // qualifies. Supply CH1 return beats a generator return, the
            // same priority the legacy bench reference uses.
            if(references.Count==0&&project.DcSupply!=null)
                foreach(var channel in project.DcSupply.Channels)
                    if(channel.Connected)
                    {
                        var candidate=DcSupplyNetwork.Terminal(channel.Number,false);
                        if(project.Graph.Net(candidate)!=null) { references.Add(candidate); break; }
                    }
            if(references.Count==0&&project.Generator!=null)
                foreach(var channel in project.Generator.Channels)
                    if(channel.Connected)
                    {
                        var candidate=GeneratorNetwork.Terminal(channel.Number,false);
                        if(project.Graph.Net(candidate)!=null) { references.Add(candidate); break; }
                    }
            // Source-free documents (no marker/ground, no wired instrument
            // return, no attached bench source) mirror the legacy
            // BenchReference independent-island policy so Main Play can
            // start: every connected island of physical terminals receives
            // ONE numerical anchor mapped to solver node 0. No element is
            // added, so no conductive bond is inferred — this is the same
            // anchor-per-island semantics the graph solver applies when
            // IndependentIslandDatums is on. An ATTACHED bench source whose
            // return net is absent stays a refusal above: a floating supply
            // is never a hidden reference.
            bool autoDatum=false;
            if(references.Count==0)
            {
                bool floatingSource=false;
                if(project.DcSupply!=null)
                    foreach(var channel in project.DcSupply.Channels)
                        if(channel.Connected&&project.Graph.Net(DcSupplyNetwork.Terminal(channel.Number,false))==null)
                            floatingSource=true;
                if(project.Generator!=null)
                    foreach(var channel in project.Generator.Channels)
                        if(channel.Connected&&project.Graph.Net(GeneratorNetwork.Terminal(channel.Number,false))==null)
                            floatingSource=true;
                if(!floatingSource)
                {
                    foreach(NetId anchor in IslandAnchors(project,active))
                        if(!references.Contains(anchor)) references.Add(anchor);
                    autoDatum=references.Count>0;
                }
            }
            bool datumReady=autoDatum||references.Count==1;
            if(!datumReady) Problem("reference","Exactly one explicit datum net is required; found "+references.Count+".","Choose one reference node. A visual board or floating supply is not a hidden electrical reference.");
            var netToSolver=new Dictionary<NetId,string>();
            if(datumReady)
            {
                // One explicit datum maps a single net; the source-free
                // policy maps each island's deterministic anchor (lowest
                // net id of the island) to the same solver node 0. Islands
                // share no element, so mapping them together never joins
                // them conductively — it only drops each island's redundant
                // common-mode equation, exactly as IndependentIslandDatums
                // does in the graph MNA.
                foreach(var anchor in references) netToSolver[anchor]="0";
                nodes.Add("0",references[0]);
            }
            foreach(var part in active)
                foreach(var pin in part.Pins)
                {
                    var main=project.Graph.NetOf(PinId.Of(part.Id,pin.Name));
                    if(main.IsEmpty) Problem(part.Id.Value+":"+pin.Name,"Actual physical terminal is unconnected.","Explicitly connect every package pin; no implicit ground/rail straps are inserted.");
                    else if(!netToSolver.ContainsKey(main))
                    {
                        string key="n"+(netToSolver.Count+1).ToString(CultureInfo.InvariantCulture);
                        netToSolver.Add(main,key);
                        nodes.Add(key,main);
                    }
                }
            ProjectPhysicalInfrastructure infrastructure=null;
            if(datumReady&&ProjectPhysicalInfrastructure.Needed(project))
            {
                try
                {
                    infrastructure=ProjectPhysicalInfrastructure.Compile(project,references[0]);
                    foreach(var main in infrastructure.Interfaces.Values)
                        if(!netToSolver.ContainsKey(main))
                        {
                            string alias="n"+(netToSolver.Count+1).ToString(CultureInfo.InvariantCulture);
                            netToSolver.Add(main,alias);
                            nodes.Add(alias,main);
                        }
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { Problem("physical infrastructure",ex.Message,"Retain all contacts and equipment. Review explicit nominal/exact profile selection, seating fit, node budgets and attached input/output support."); }
            }
            var parts=new List<AssemblyComponent>();
            foreach(var main in active)
            {
                string solver="part"+(components.Count+1).ToString(CultureInfo.InvariantCulture);
                components.Add(solver,main.Id);
                try
                {
                    if(!project.Placements.TryGet(main.Id,out var placement)) throw new ArgumentException("Part has no explicit main-project placement.");
                    string Node(string pin)
                    {
                        var net=project.Graph.NetOf(PinId.Of(main.Id,pin));
                        if(net.IsEmpty||!netToSolver.TryGetValue(net,out var node)) throw new ArgumentException("Missing terminal-node mapping for "+pin);
                        return node;
                    }
                    AssemblyComponent bound;
                    if(project.PhysicalParts.TryGet(main.Id,out var retained))
                    {
                        bound=retained.Bind(solver,placement,retained.Pins.Select(pin=>new KeyValuePair<string,string>(pin,Node(pin))));
                        foreach(string pin in retained.Pins) terminals.Add(solver+":"+pin,PinId.Of(main.Id,pin));
                    }
                    else bound=Legacy(project,main,solver,placement,Node,terminals);
                    parts.Add(bound);
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                {
                    Problem(main.Id.Value,ex.Message,"Preserve the existing model. Replace only through an explicitly selected supported complete construction, never by its nominal primary value alone.");
                }
            }
            if(infrastructure!=null)
            {
                parts.Add(infrastructure.Bind(main=>netToSolver[main]));
                components.Add("infrastructure",ProjectPhysicalInfrastructure.Owner);
                foreach(var pair in infrastructure.Interfaces) terminals.Add("infrastructure:"+pair.Key,PinId.Of(ProjectPhysicalInfrastructure.Owner,pair.Key));
            }
            PhysicalAssemblyDocument assembly=null;
            if(problems.Count==0)
            {
                try
                {
                    var inventory=nodes.Select(pair=>new AssemblyNode(pair.Key,pair.Key=="0"?0:project.PhysicalSettings.Initial(pair.Value)));
                    assembly=new PhysicalAssemblyDocument("compiled-main-project",ProjectPhysicalBenchCampaign.Review(project).RequireStep(),project.PhysicalSettings.Duration,inventory,parts);
                    new AssemblyUnknownLayout(assembly);
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                {
                    Problem("assembly",ex.Message,"Review supported size, timing, initial states and construction-domain constraints.");
                    assembly=null;
                }
            }
            return new ProjectPhysicalCompilation(assembly,problems,components,nodes,terminals);
        }
        private static AssemblyComponent Legacy(LabProject project,ComponentInstance part,string solver,Placement placement,Func<string,string> node,Dictionary<string,PinId> owners)
        {
            if(!project.Values.TryGet(part.Id,out var value)) throw new ArgumentException("No saved legacy law is present; no library default was substituted.");
            var known=PartLibrary.Resolve(part,project.Values)??throw new ArgumentException("No retained registered legacy package definition.");
            if(value.Potentiometer!=null)
            {
                var body=PotentiometerPackage.ForDefinition(part.Definition.Value);
                var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.ManualPotentiometer,AssemblyAnalogGeometry.ManualPotentiometer(body),potentiometer:value.Potentiometer,potentiometerBody:body);
                foreach(string pin in new[] {"A","W","B"}) owners.Add(solver+":"+pin,PinId.Of(part.Id,pin));
                return Analog(solver,placement,analog,analog.Package.Pins.Select(pin=>new KeyValuePair<string,string>(pin.Id,node(pin.Id))),project.AmbientCelsius);
            }
            if(value.Magnetic?.Transformer!=null)
            {
                var analog=AssemblyAnalogConstruction.FromTransformer(value.Magnetic.Transformer);
                var links=new Dictionary<string,string>(StringComparer.Ordinal);
                for(int i=0;i<value.Magnetic.WindingCount;i++)
                    for(int end=0;end<2;end++)
                    {
                        string mainPin=MagneticCircuitCompiler.Pin(i,end==0);
                        string pin="W"+(i+1)+(end==0?"D":"E");
                        string mapped=mainPin;
                        if(i>0&&value.Magnetic.ReverseSecondary) mapped=MagneticCircuitCompiler.Pin(i,end!=0);
                        links.Add(pin,node(mapped));
                        owners.Add(solver+":"+pin,PinId.Of(part.Id,mapped));
                    }
                return Analog(solver,placement,analog,links,project.AmbientCelsius);
            }
            if(known.IsDiode||value.Junction!=null) return ProjectPhysicalLegacyJunction.Compile(project,part,known,value,solver,placement,node,owners);
            if(value.Magnetic!=null) return ProjectPhysicalLegacyMutualField.Compile(project,part,known,value,solver,placement,node,owners);
            if(value.Passive!=null&&!value.Passive.Ideal) return ProjectPhysicalLinearPassive.Compile(project,part,known,value,solver,placement,node,owners);
            if(value.SourceDefinition!=null) throw new ArgumentException("Retained legacy source network/provenance requires its complete source adapter.");
            if(part.Pins.Count!=2) throw new ArgumentException("Only explicitly two-terminal bare legacy components can be migrated by this adapter.");
            AssemblyPrimitive primitive=known.Kind switch {
                ElementKind.Resistor=>AssemblyPrimitive.Resistor,
                ElementKind.Capacitor=>AssemblyPrimitive.Capacitor,
                ElementKind.Inductor=>AssemblyPrimitive.Inductor,
                ElementKind.VoltageSource=>AssemblyPrimitive.VoltageDriver,
                _=>throw new ArgumentException("Unsupported legacy source/device law; no substitution performed.")
            };
            var primary=value.Primary;
            double series=.1;
            AssemblyDrive drive=AssemblyDrive.Constant(0);
            if(primitive==AssemblyPrimitive.VoltageDriver)
            {
                if(value.Source?.IsExact!=true||value.Source.Unit!="V"||value.SeriesResistance?.IsExact!=true||value.SeriesResistance.Typ<=0)
                    throw new ArgumentException("Legacy voltage source needs an exact explicit finite output resistance; ideal sources are not weakened silently.");
                series=value.SeriesResistance.Typ;
                drive=new AssemblyDrive(value.Source.Typ,value.Source.Typ,0,10,value.Source.Provenance);
                primary=ParameterSpec.Exact("declared-driver-support","V",1000,new Provenance(SourceKind.UserDefined,"Shared-solver numerical source voltage domain, not a manufacturer value"));
            }
            else
            {
                if(primary?.IsExact!=true) throw new ArgumentException("An uncertain legacy interval cannot silently become its typical value in an exact-construction solver.");
                if(primitive==AssemblyPrimitive.Inductor)
                {
                    if(value.SeriesResistance?.IsExact!=true||value.SeriesResistance.Typ<=0) throw new ArgumentException("Bare legacy inductor needs explicit positive DCR; no numerical resistance is fabricated.");
                    series=value.SeriesResistance.Typ;
                }
                else if(value.SeriesResistance?.Typ>0) throw new ArgumentException("Legacy series branch must be retained explicitly rather than discarded.");
            }
            string first=part.Pins[0].Name,second=part.Pins[1].Name;
            owners.Add(solver+":P",PinId.Of(part.Id,first));
            owners.Add(solver+":N",PinId.Of(part.Id,second));
            var f=known.Footprint;
            return new AssemblyComponent(solver,primitive,primary,series,f.BodyLengthM,f.BodyWidthM,f.BodyHeightM,null,null,drive,AssemblyDrive.Constant(project.AmbientCelsius+273.15),Pose(placement),
                new[] {new KeyValuePair<string,string>("P",node(first)),new KeyValuePair<string,string>("N",node(second))},bodyEvidence:new Provenance(SourceKind.UserDefined,"Retained registered legacy envelope; shared primitive rendering is an unqualified lumped-body representation"));
        }
        private static AssemblyPose Pose(Placement p) => new AssemblyPose(p.X,p.Y,p.Z,p.RotationRadians*180/Math.PI);
        private static AssemblyComponent Analog(string id,Placement pose,AssemblyAnalogConstruction analog,IEnumerable<KeyValuePair<string,string>> links,double celsius)
        {
            return new AssemblyComponent(id,null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(celsius+273.15),Pose(pose),links,analog:analog);
        }
    }
}
