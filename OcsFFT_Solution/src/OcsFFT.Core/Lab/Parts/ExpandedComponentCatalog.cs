using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class ExpandedComponentType
    {
        public string Id { get; }
        public ExpandedFamily Family { get; }
        public string Title { get; }
        public int Priority { get; }
        public IReadOnlyList<string> RequiredQuantities { get; }
        public string RequiredBehavior { get; }
        public ExpandedComponentType(string id,ExpandedFamily family,string title,int priority,IEnumerable<string> requiredQuantities,string requiredBehavior)
        {
            Id=ExpandedRecordRules.Id(id); ExpandedRecordRules.EnumValue(family); Family=family; Title=ExpandedRecordRules.Text(title,200);
            if(priority<1||priority>4) throw new ArgumentException("Implementation priority must be 1 .. 4.");
            Priority=priority; RequiredQuantities=ExpandedRecordRules.Strings(requiredQuantities,100); RequiredBehavior=ExpandedRecordRules.Text(requiredBehavior,2000);
        }
    }
    public sealed class ExpandedComponentSearchRow
    {
        public string Id { get; internal set; }
        public string Family { get; internal set; }
        public string Type { get; internal set; }
        public string Manufacturer { get; internal set; }
        public string PartNumber { get; internal set; }
        public string Package { get; internal set; }
        public string Readiness { get; internal set; }
        public int Priority { get; internal set; }
        public bool HasExtractedPart { get; internal set; }
        public ExpandedComponentPart Part { get; internal set; }
        public ExpandedComponentType Definition { get; internal set; }
    }
    public sealed partial class ExpandedComponentCatalog
    {
        public const int SchemaVersion=1;
        private readonly Dictionary<string,ComponentDocument> _documents;
        private readonly Dictionary<string,ComponentPackageRecord> _packages;
        private readonly Dictionary<string,ComponentBehaviorRecord> _behaviors;
        private readonly Dictionary<string,ExpandedComponentType> _types;
        private readonly Dictionary<string,ExpandedComponentPart> _parts;
        public IReadOnlyList<ComponentDocument> Documents { get; }
        public IReadOnlyList<ComponentPackageRecord> Packages { get; }
        public IReadOnlyList<ComponentBehaviorRecord> Behaviors { get; }
        public IReadOnlyList<ExpandedComponentType> Types { get; }
        public IReadOnlyList<ExpandedComponentPart> Parts { get; }
        public ExpandedComponentCatalog(IEnumerable<ExpandedComponentType> types,IEnumerable<ComponentDocument> documents,
            IEnumerable<ComponentPackageRecord> packages,IEnumerable<ComponentBehaviorRecord> behaviors,IEnumerable<ExpandedComponentPart> parts)
        {
            var typeList=ExpandedRecordRules.List(types,500); var documentList=ExpandedRecordRules.List(documents,5000);
            var packageList=ExpandedRecordRules.List(packages,5000); var behaviorList=ExpandedRecordRules.List(behaviors,5000);
            var partList=ExpandedRecordRules.List(parts,10000);
            _types=Index(typeList,x=>x.Id); _documents=Index(documentList,x=>x.Id); _packages=Index(packageList,x=>x.Id);
            _behaviors=Index(behaviorList,x=>x.Id); _parts=Index(partList,x=>x.Id);
            var identities=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var package in packageList) foreach(var q in package.Dimensions) CheckEvidence(q.Evidence,null);
            foreach(var part in partList)
            {
                if(!_types.TryGetValue(part.TypeId,out var type)||type.Family!=part.Family) throw new ArgumentException("Part type must resolve in its declared independent family.");
                if(!identities.Add(part.Manufacturer+"\n"+part.PartNumber)) throw new ArgumentException("Duplicate manufacturer/exact part number, regardless of package/model identifier.");
                if(part.PackageId!=null&&!_packages.ContainsKey(part.PackageId)||part.BehaviorId!=null&&!_behaviors.ContainsKey(part.BehaviorId))
                    throw new ArgumentException("Part package/behavior reference is unresolved.");
                CheckEvidence(part.OrderingEvidence,part.Manufacturer);
                foreach(var pin in part.Pins) CheckEvidence(pin.Evidence,part.Manufacturer);
                foreach(var q in part.Quantities) CheckEvidence(q.Evidence,part.Manufacturer);
                if(part.PackageId!=null)
                    foreach(var q in _packages[part.PackageId].Dimensions) CheckEvidence(q.Evidence,part.Manufacturer);
            }
            Types=typeList.AsReadOnly(); Documents=documentList.AsReadOnly(); Packages=packageList.AsReadOnly();
            Behaviors=behaviorList.AsReadOnly(); Parts=partList.AsReadOnly();
        }
        private static Dictionary<string,T> Index<T>(IEnumerable<T> records,Func<T,string> key)
        {
            var result=new Dictionary<string,T>(StringComparer.Ordinal);
            foreach(var record in records) if(!result.TryAdd(key(record),record)) throw new ArgumentException("Duplicate catalog record: "+key(record));
            return result;
        }
        private void CheckEvidence(ComponentEvidence evidence,string manufacturer)
        {
            if(evidence==null) return;
            if(!_documents.TryGetValue(evidence.DocumentId,out var document)) throw new ArgumentException("Unresolved datasheet source reference.");
            if(manufacturer!=null&&!string.Equals(manufacturer,document.Manufacturer,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Extracted values cannot be silently transferred across manufacturers.");
        }
        public ComponentPackageRecord Package(string id) => id!=null&&_packages.TryGetValue(id,out var value)?value:null;
        public ComponentBehaviorRecord Behavior(string id) => id!=null&&_behaviors.TryGetValue(id,out var value)?value:null;
        public ComponentDocument Document(string id) => id!=null&&_documents.TryGetValue(id,out var value)?value:null;
        public ExpandedComponentPart Part(string id) => id!=null&&_parts.TryGetValue(id,out var value)?value:null;
        public ExpandedComponentType Type(string id) => id!=null&&_types.TryGetValue(id,out var value)?value:null;
        public IReadOnlyList<ExpandedComponentSearchRow> Search(string query="",ExpandedFamily? family=null,int? priority=null,bool extractedOnly=false)
        {
            if(query==null) query="";
            if(query.Length>200) throw new ArgumentException("Search text is bounded to 200 characters.");
            if(family.HasValue) ExpandedRecordRules.EnumValue(family.Value);
            if(priority.HasValue&&(priority<1||priority>4)) throw new ArgumentException("Priority filter must be 1 .. 4.");
            var terms=query.Split(new[] {' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            var result=new List<ExpandedComponentSearchRow>();
            foreach(var type in Types.OrderBy(x=>x.Priority).ThenBy(x=>x.Family).ThenBy(x=>x.Title,StringComparer.Ordinal))
            {
                if(family.HasValue&&type.Family!=family.Value||priority.HasValue&&type.Priority!=priority.Value) continue;
                if(!extractedOnly) AddSearch(result,terms,new ExpandedComponentSearchRow {
                    Id=type.Id,Family=type.Family.ToString(),Type=type.Title,Priority=type.Priority,Definition=type,
                    Manufacturer="—",PartNumber="Family/type only",Package="Unknown",Readiness="Not executable; specification scope only"
                });
                foreach(var part in Parts.Where(x=>x.TypeId==type.Id).OrderBy(x=>x.PartNumber,StringComparer.Ordinal))
                    AddSearch(result,terms,new ExpandedComponentSearchRow {
                        Id=part.Id,Family=part.Family.ToString(),Type=type.Title,Priority=type.Priority,Definition=type,Part=part,HasExtractedPart=true,
                        Manufacturer=part.Manufacturer,PartNumber=part.PartNumber,Package=Package(part.PackageId)?.Name??"Unknown",
                        Readiness="Inspection only; "+part.Quantities.Count(x=>x.IsKnown)+" sourced rows; "+part.Quantities.Count(x=>!x.IsKnown)+" explicit Unknown"
                    });
            }
            return result.AsReadOnly();
        }
        private static void AddSearch(List<ExpandedComponentSearchRow> rows,string[] terms,ExpandedComponentSearchRow row)
        {
            string corpus=string.Join(" ",row.Id,row.Family,row.Type,row.Manufacturer,row.PartNumber,row.Package);
            if(terms.All(t=>corpus.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0)) rows.Add(row);
        }
        public ExpandedComponentCatalog Merge(ExpandedComponentCatalog incoming)
        {
            if(incoming==null) throw new ArgumentNullException(nameof(incoming));
            // No last-write-wins overwrite of audited extraction or pinout.
            // A revision must be loaded/reviewed as a complete replacement file.
            return new ExpandedComponentCatalog(Union(Types,incoming.Types,x=>x.Id),Union(Documents,incoming.Documents,x=>x.Id),
                Union(Packages,incoming.Packages,x=>x.Id),Union(Behaviors,incoming.Behaviors,x=>x.Id),Union(Parts,incoming.Parts,x=>x.Id));
        }
        private static IEnumerable<T> Union<T>(IEnumerable<T> left,IEnumerable<T> right,Func<T,string> key)
        {
            var result=left.ToList(); var ids=new HashSet<string>(result.Select(key),StringComparer.Ordinal);
            foreach(var item in right)
            {
                if(!ids.Add(key(item))) throw new ArgumentException("Merge collision; no implicit overwrite: "+key(item));
                result.Add(item);
            }
            return result;
        }
    }
}
