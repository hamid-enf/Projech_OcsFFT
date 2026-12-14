using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class IcModelReference
    {
        public string Id { get; }
        public IcModelLevel Level { get; }
        public string Format { get; }
        public string SourceUrl { get; }
        public string Sha256 { get; }
        public string EngineAdapter { get; }
        public string Limitations { get; }
        public IReadOnlyList<string> Terminals { get; }
        public IcCitation Citation { get; }
        public IcModelReference(string id,IcModelLevel level,string format,string sourceUrl,string sha256,string engineAdapter,string limitations,IEnumerable<string> terminals,IcCitation citation)
        {
            IcGuard.Id(id);
            IcGuard.Enum(level);
            IcGuard.Text(format,100,false);
            IcGuard.Text(engineAdapter,300,true);
            IcGuard.Text(limitations,4000,false);
            if(sourceUrl!=null) IcGuard.Https(sourceUrl);
            if(sha256!=null&&(sha256.Length!=64||sha256.Any(c=>!Uri.IsHexDigit(c)))) throw new ArgumentException("Model content hash must be an actual SHA-256 hexadecimal digest.");
            if(level==IcModelLevel.ManufacturerDevice&&(sourceUrl==null||sha256==null||citation==null)) throw new ArgumentException("Manufacturer device model requires original source, retained content identity and exact model-document citation.");
            var inventory=terminals?.ToArray()??throw new ArgumentNullException(nameof(terminals));
            if(inventory.Length<2||inventory.Length>256||inventory.Distinct(StringComparer.Ordinal).Count()!=inventory.Length) throw new ArgumentException("Distinct ordered simulation model pins required.");
            foreach(string pin in inventory) IcGuard.Id(pin);
            Id=id;
            Level=level;
            Format=format;
            SourceUrl=sourceUrl;
            Sha256=sha256;
            EngineAdapter=engineAdapter;
            Limitations=limitations;
            Terminals=Array.AsReadOnly(inventory);
            Citation=citation;
        }
    }
    public sealed class IcValidationRecord
    {
        public string Id { get; }
        public string ModelId { get; }
        public string Case { get; }
        public string Status { get; }
        public string Result { get; }
        public string ExecutionDate { get; }
        public IcCitation Reference { get; }
        public IcValidationRecord(string id,string modelId,string caseName,string status,string result,string executionDate,IcCitation reference)
        {
            IcGuard.Id(id);
            IcGuard.Id(modelId);
            IcGuard.Text(caseName,500,false);
            IcGuard.Text(result,4000,false);
            IcGuard.Date(executionDate,true);
            if(!new[] {"NotRun","Passed","Failed","Unsupported"}.Contains(status,StringComparer.Ordinal)) throw new ArgumentException("Explicit known validation execution status required.");
            if((status=="Passed"||status=="Failed")&&executionDate.Length==0) throw new ArgumentException("Actual executed validation result requires an execution date.");
            if((status=="NotRun"||status=="Unsupported")&&executionDate.Length!=0) throw new ArgumentException("Unexecuted validation cannot carry a fabricated execution date.");
            Id=id;
            ModelId=modelId;
            Case=caseName;
            Status=status;
            Result=result;
            ExecutionDate=executionDate;
            Reference=reference;
        }
    }
    public sealed class IcCatalogEntry
    {
        public string Id { get; }
        public string Manufacturer { get; }
        public string PartNumber { get; }
        public IcCategory Category { get; }
        public string Family { get; }
        public IcComponentType ComponentType { get; }
        public string IntendedUse { get; }
        public IcLifecycle Lifecycle { get; }
        public IcCitation LifecycleEvidence { get; }
        public IReadOnlyList<string> DocumentIds { get; }
        public IReadOnlyList<string> PinoutIds { get; }
        public IReadOnlyList<string> ModelIds { get; }
        public IReadOnlyList<IcSpecification> Specifications { get; }
        public IReadOnlyList<IcCurve> Curves { get; }
        public IReadOnlyList<string> Limitations { get; }
        public IcCatalogEntry(string id,string manufacturer,string partNumber,IcCategory category,string family,IcComponentType componentType,string intendedUse,IcLifecycle lifecycle,IcCitation lifecycleEvidence,IEnumerable<string> documents,IEnumerable<string> pinouts,IEnumerable<string> models,IEnumerable<IcSpecification> specifications,IEnumerable<IcCurve> curves,IEnumerable<string> limitations)
        {
            IcGuard.Id(id);
            IcGuard.Text(manufacturer,200,false);
            IcGuard.Text(partNumber,160,false);
            IcGuard.Id(family);
            IcGuard.Text(intendedUse,1000,false);
            IcGuard.Enum(category);
            IcGuard.Enum(componentType);
            IcGuard.Enum(lifecycle);
            if(lifecycle!=IcLifecycle.Unknown&&lifecycleEvidence==null) throw new ArgumentException("Active/NRND/obsolete/discontinued status needs dated original manufacturer evidence, not age or popularity.");
            Id=id;
            Manufacturer=manufacturer;
            PartNumber=partNumber;
            Category=category;
            Family=family;
            ComponentType=componentType;
            IntendedUse=intendedUse;
            Lifecycle=lifecycle;
            LifecycleEvidence=lifecycleEvidence;
            DocumentIds=Ids(documents,32);
            PinoutIds=Ids(pinouts,64);
            ModelIds=Ids(models,32);
            Specifications=Array.AsReadOnly(IcGuard.Inventory(specifications,400,p=>p.Key+"/"+p.Variant));
            Curves=Array.AsReadOnly(IcGuard.Inventory(curves,100,p=>p.Key));
            var notes=limitations?.ToArray()??throw new ArgumentNullException(nameof(limitations));
            if(notes.Length>100) throw new ArgumentException("Bounded explicit limitation inventory required.");
            foreach(string note in notes) IcGuard.Text(note,3000,false);
            Limitations=Array.AsReadOnly(notes);
        }
        private static IReadOnlyList<string> Ids(IEnumerable<string> values,int maximum)
        {
            var result=values?.Take(maximum+1).ToArray()??throw new ArgumentNullException(nameof(values));
            if(result.Length>maximum||result.Distinct(StringComparer.Ordinal).Count()!=result.Length) throw new ArgumentException("Bounded distinct retained references required.");
            foreach(string id in result) IcGuard.Id(id);
            return Array.AsReadOnly(result);
        }
    }
    public sealed class IcLibrary
    {
        public IReadOnlyList<IcDocument> Documents { get; }
        public IReadOnlyList<IcPackageGeometry> Packages { get; }
        public IReadOnlyList<IcPinout> Pinouts { get; }
        public IReadOnlyList<IcModelReference> Models { get; }
        public IReadOnlyList<IcCatalogEntry> Parts { get; }
        public IReadOnlyList<IcValidationRecord> Validation { get; }
        public IcLibrary(IEnumerable<IcDocument> documents,IEnumerable<IcPackageGeometry> packages,IEnumerable<IcPinout> pinouts,IEnumerable<IcModelReference> models,IEnumerable<IcCatalogEntry> parts,IEnumerable<IcValidationRecord> validation)
        {
            Documents=Array.AsReadOnly(IcGuard.Inventory(documents,2000,p=>p.Id));
            Packages=Array.AsReadOnly(IcGuard.Inventory(packages,1000,p=>p.Id));
            Pinouts=Array.AsReadOnly(IcGuard.Inventory(pinouts,4000,p=>p.Id));
            Models=Array.AsReadOnly(IcGuard.Inventory(models,2000,p=>p.Id));
            Parts=Array.AsReadOnly(IcGuard.Inventory(parts,4000,p=>p.Id));
            Validation=Array.AsReadOnly(IcGuard.Inventory(validation,16000,p=>p.Id));
            foreach(var pinout in Pinouts)
            {
                pinout.RequireGeometry(Packages.SingleOrDefault(p=>p.Id==pinout.GeometryId)??throw new ArgumentException("Orphan package-specific pinout reference."));
                RequireCitation(pinout.Citation,pinout.State==IcEvidenceState.ManufacturerVerified);
            }
            foreach(var package in Packages) RequireCitation(package.Citation,package.State==IcEvidenceState.ManufacturerVerified);
            foreach(var model in Models) RequireCitation(model.Citation,model.Level==IcModelLevel.ManufacturerDevice);
            if(Parts.Select(p=>p.Manufacturer+"/"+p.PartNumber+"/"+p.ComponentType).Distinct(StringComparer.Ordinal).Count()!=Parts.Count) throw new ArgumentException("One manufacturer/part/component-type identity must bind its own package variants instead of duplicate profiles with divergent claims.");
            foreach(var entry in Parts)
            {
                foreach(string id in entry.DocumentIds) if(!Documents.Any(d=>d.Id==id&&d.Manufacturer==entry.Manufacturer)) throw new ArgumentException("Part document must belong to the exact original manufacturer, not a similarly named clone.");
                foreach(string id in entry.PinoutIds) if(!Pinouts.Any(p=>p.Id==id)) throw new ArgumentException("Orphan part pinout reference.");
                foreach(string id in entry.ModelIds) if(!Models.Any(p=>p.Id==id)) throw new ArgumentException("Orphan part model reference.");
                foreach(string pinoutId in entry.PinoutIds)
                {
                    var pinout=Pinouts.Single(p=>p.Id==pinoutId);
                    RequirePartCitation(entry,pinout.Citation,pinout.State==IcEvidenceState.ManufacturerVerified);
                }
                foreach(string modelId in entry.ModelIds)
                {
                    var model=Models.Single(p=>p.Id==modelId);
                    RequirePartCitation(entry,model.Citation,model.Level==IcModelLevel.ManufacturerDevice);
                }
                RequirePartCitation(entry,entry.LifecycleEvidence,entry.Lifecycle!=IcLifecycle.Unknown);
                foreach(var spec in entry.Specifications) RequirePartCitation(entry,spec.Citation,spec.State==IcEvidenceState.ManufacturerVerified||spec.State==IcEvidenceState.NotApplicable);
                foreach(var curve in entry.Curves) RequirePartCitation(entry,curve.Citation,curve.State==IcEvidenceState.ManufacturerVerified);
            }
            foreach(var record in Validation)
            {
                if(!Models.Any(m=>m.Id==record.ModelId)) throw new ArgumentException("Orphan validation model reference.");
                RequireCitation(record.Reference,record.Status=="Passed");
            }
        }
        private void RequirePartCitation(IcCatalogEntry part,IcCitation citation,bool verified)
        {
            RequireCitation(citation,verified);
            if(citation!=null&&!part.DocumentIds.Contains(citation.DocumentId,StringComparer.Ordinal)) throw new ArgumentException("Part specification cites a document outside its retained manufacturer source inventory.");
        }
        private void RequireCitation(IcCitation citation,bool verified)
        {
            if(citation==null)
            {
                if(verified) throw new ArgumentException("Verified claim needs a complete original citation.");
                return;
            }
            var source=Documents.SingleOrDefault(p=>p.Id==citation.DocumentId)??throw new ArgumentException("Citation points to an unknown retained document.");
            if(verified&&source.State!=IcEvidenceState.ManufacturerVerified) throw new ArgumentException("Unretrieved candidate links cannot support verified specifications, geometry, lifecycle or validation.");
        }
        public IReadOnlyList<IcCatalogEntry> Search(string query,IcCategory? category=null)
        {
            IcGuard.Text(query??"",500,true);
            var words=(query??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            return Array.AsReadOnly(Parts.Where(p=>(!category.HasValue||p.Category==category)&&words.All(w=>(p.PartNumber+" "+p.Manufacturer+" "+p.Family+" "+p.Id+" "+p.IntendedUse).Contains(w,StringComparison.OrdinalIgnoreCase))).OrderBy(p=>p.Category).ThenBy(p=>p.Family,StringComparer.Ordinal).ThenBy(p=>p.PartNumber,StringComparer.Ordinal).ToArray());
        }
        public void RequirePlacement(string partId,string pinoutId,string modelId,IReadOnlySet<string> supportedEngineAdapters=null)
        {
            var part=Parts.SingleOrDefault(p=>p.Id==partId)??throw new ArgumentException("Stable existing catalog identity required.");
            if(!part.PinoutIds.Contains(pinoutId,StringComparer.Ordinal)||!part.ModelIds.Contains(modelId,StringComparer.Ordinal)) throw new ArgumentException("Placement requires an explicitly bound package-specific pinout and model; family resemblance is not a binding.");
            var pinout=Pinouts.Single(p=>p.Id==pinoutId);
            var model=Models.Single(p=>p.Id==modelId);
            pinout.RequireTerminals(model.Terminals);
            if(pinout.State!=IcEvidenceState.ManufacturerVerified||Packages.Single(p=>p.Id==pinout.GeometryId).State!=IcEvidenceState.ManufacturerVerified) throw new ArgumentException("A real numbered commercial IC cannot use estimated package/pinout data silently.");
            if(supportedEngineAdapters==null||!supportedEngineAdapters.Contains(model.EngineAdapter)) throw new ArgumentException("The caller has not registered a compatible executable engine adapter for this exact model; a nonempty adapter name in imported data is not solver support.");
            if(model.EngineAdapter.Length==0) throw new ArgumentException("A referenced SPICE/IBIS/PSpice file is not automatically executable in this nodal solver; an actual compatible engine adapter is required.");
        }
    }
}
