using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class ProjectPhysicalCatalogEntry
    {
        private readonly Func<ProjectPhysicalPart> _create;
        public string Id { get; }
        public string Name { get; }
        public string Family { get; }
        public string Description { get; }
        public ProjectPhysicalCatalogEntry(string id,string name,string family,string description,Func<ProjectPhysicalPart> create)
        {
            PhysicalAssemblyDocument.Identifier(id,"physical catalog entry");
            Id=id;
            Name=name??throw new ArgumentNullException(nameof(name));
            Family=family??throw new ArgumentNullException(nameof(family));
            Description=description??throw new ArgumentNullException(nameof(description));
            _create=create??throw new ArgumentNullException(nameof(create));
        }
        public ProjectPhysicalPart Create() => _create();
    }
    public sealed class ProjectPhysicalCatalog
    {
        private readonly SortedDictionary<string,ProjectPhysicalCatalogEntry> _entries=new SortedDictionary<string,ProjectPhysicalCatalogEntry>(StringComparer.Ordinal);
        public IReadOnlyList<ProjectPhysicalCatalogEntry> Entries => _entries.Values.ToArray();
        public ProjectPhysicalCatalog(bool includeEducational=true)
        {
            if(!includeEducational) return;
            foreach(var variant in AssemblyAnalogVariantLibrary.All)
            {
                var captured=variant;
                Add(new ProjectPhysicalCatalogEntry(variant.Id,variant.Name,"Analog",variant.Description,()=> {
                    var a=captured.Create();
                    var prototype=Prototype(analog:a);
                    return new ProjectPhysicalPart(captured.Id,captured.Name,prototype);
                }));
            }
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var captured=family;
                string id="instrumented."+family.ToString().ToLowerInvariant();
                Add(new ProjectPhysicalCatalogEntry(id,InstrumentedIdentity.Description(family),"Sensors / amplifiers / power / connectors",
                    "Retained independent package, actual external terminals and coupled model states; educational construction, not manufacturer ratings",
                    ()=>new ProjectPhysicalPart(id,InstrumentedIdentity.Description(captured),Prototype(instrumented:InstrumentedExperiment.Educational(captured)))));
            }
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var captured=family;
                string id="coupled."+family.ToString().ToLowerInvariant();
                Add(new ProjectPhysicalCatalogEntry(id,family.ToString(),"Relay / protection / thyristors / optical isolation",
                    "Retained contact/magnetic/thermal/optical construction with real independent pin mapping; unsupported clearing/arc domains refused",
                    ()=>new ProjectPhysicalPart(id,captured.ToString(),Prototype(coupled:CoupledFamilyExperiment.Educational(captured)))));
            }
            foreach(var primitive in Enum.GetValues<AssemblyPrimitive>())
            {
                var captured=primitive;
                string id="explicit."+primitive.ToString().ToLowerInvariant();
                Add(new ProjectPhysicalCatalogEntry(id,"Explicit "+primitive,"Declared lumped components",
                    "Independent attributed exact electrical coefficient and declared physical body; not an inferred manufacturer technology",
                    ()=>Primitive(id,captured)));
            }
        }
        private static AssemblyComponent Prototype(AssemblyAnalogConstruction analog=null,InstrumentedExperiment instrumented=null,CoupledFamilyExperiment coupled=null)
        {
            var pins=analog?.Package.Pins.Select(p=>p.Id)??instrumented?.Package.Pins.Select(p=>p.Id)??coupled.Package.Pins.Select(p=>p.Id);
            return new AssemblyComponent("construction",null,null,.1,.01,.01,.01,instrumented,coupled,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),pins.Select(pin=>new KeyValuePair<string,string>(pin,"unbound")),analog:analog);
        }
        private static ProjectPhysicalPart Primitive(string id,AssemblyPrimitive kind)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit editable main-project educational lumped law and independent package; not manufacturer data");
            string unit=kind==AssemblyPrimitive.Resistor?"ohm":kind==AssemblyPrimitive.Capacitor?"F":kind==AssemblyPrimitive.Inductor?"H":"V";
            double value=kind==AssemblyPrimitive.Resistor?1000:kind==AssemblyPrimitive.Capacitor?1e-7:kind==AssemblyPrimitive.Inductor?.001:1000;
            var c=new AssemblyComponent("construction",kind,ParameterSpec.Exact("value",unit,value,evidence),.1,.012,.005,.005,null,null,
                AssemblyDrive.Constant(kind==AssemblyPrimitive.VoltageDriver?5:0),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),new[] {new KeyValuePair<string,string>("P","unbound"),new KeyValuePair<string,string>("N","unbound")});
            return new ProjectPhysicalPart(id,"Explicit "+kind,c);
        }
        public void Add(ProjectPhysicalCatalogEntry entry)
        {
            if(entry==null||!_entries.TryAdd(entry.Id,entry)) throw new ArgumentException("Physical catalog requires a unique stable identity; existing ordering codes are never overwritten.");
        }
        public void AddDataDefined(ProjectPhysicalPart part,string description)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            Add(new ProjectPhysicalCatalogEntry(part.CatalogId,part.Name,part.Family,description,()=>part));
        }
        public ProjectPhysicalCatalogEntry Find(string id)
        {
            return _entries.TryGetValue(id,out var entry)?entry:throw new ArgumentException("Unknown main physical catalog identity.");
        }
        public IReadOnlyList<ProjectPhysicalCatalogEntry> Search(string query)
        {
            var words=(query??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            return _entries.Values.Where(e=>words.All(word=>(e.Id+" "+e.Name+" "+e.Family+" "+e.Description).Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
        }
    }
}
