using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public static class IcLibraryJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required List<Document> Documents { get; set; }
            public required List<Package> Packages { get; set; }
            public required List<Pinout> Pinouts { get; set; }
            public required List<Model> Models { get; set; }
            public required List<Part> Parts { get; set; }
            public required List<Validation> Validation { get; set; }
        }
        public sealed class Citation
        {
            public required string DocumentId { get; set; }
            public required string Pages { get; set; }
            public required string TableOrFigure { get; set; }
            public required string Conditions { get; set; }
        }
        public sealed class Document
        {
            public required string Id { get; set; }
            public required string Manufacturer { get; set; }
            public required string Url { get; set; }
            public required string Number { get; set; }
            public required string Revision { get; set; }
            public required string PublishedDate { get; set; }
            public required string RetrievedDate { get; set; }
            public required string State { get; set; }
        }
        public sealed class Dimension
        {
            public required double MinimumMetres { get; set; }
            public required double NominalMetres { get; set; }
            public required double MaximumMetres { get; set; }
        }
        public sealed class PhysicalPin
        {
            public required string Number { get; set; }
            public required double[] Anchor { get; set; }
            public required double[] End { get; set; }
            public required Dimension Width { get; set; }
            public required Dimension Thickness { get; set; }
            public required bool ExposedPad { get; set; }
        }
        public sealed class Package
        {
            public required string Id { get; set; }
            public required string ManufacturerPackageCode { get; set; }
            public required string Style { get; set; }
            public required Dimension Length { get; set; }
            public required Dimension Width { get; set; }
            public required Dimension Height { get; set; }
            public required Dimension Pitch { get; set; }
            public required List<PhysicalPin> Pins { get; set; }
            public required string PinOne { get; set; }
            public required string Orientation { get; set; }
            public required string Material { get; set; }
            public required string CadUrl { get; set; }
            public required string State { get; set; }
            public required Citation Citation { get; set; }
        }
        public sealed class PinFunction
        {
            public required string Number { get; set; }
            public required string Name { get; set; }
            public required string Function { get; set; }
            public required string Terminal { get; set; }
            public required bool NoConnect { get; set; }
        }
        public sealed class Pinout
        {
            public required string Id { get; set; }
            public required string GeometryId { get; set; }
            public required string OrderingCode { get; set; }
            public required string State { get; set; }
            public required Citation Citation { get; set; }
            public required List<PinFunction> Pins { get; set; }
        }
        public sealed class Model
        {
            public required string Id { get; set; }
            public required string Level { get; set; }
            public required string Format { get; set; }
            public required string SourceUrl { get; set; }
            public required string Sha256 { get; set; }
            public required string EngineAdapter { get; set; }
            public required string Limitations { get; set; }
            public required List<string> Terminals { get; set; }
            public required Citation Citation { get; set; }
        }
        public sealed class Specification
        {
            public required string Key { get; set; }
            public required string Unit { get; set; }
            public required double? Minimum { get; set; }
            public required double? Typical { get; set; }
            public required double? Maximum { get; set; }
            public required string State { get; set; }
            public required string Explanation { get; set; }
            public required string Variant { get; set; }
            public required Citation Citation { get; set; }
        }
        public sealed class CurvePoint
        {
            public required double X { get; set; }
            public required double? Minimum { get; set; }
            public required double? Typical { get; set; }
            public required double? Maximum { get; set; }
        }
        public sealed class Curve
        {
            public required string Key { get; set; }
            public required string XUnit { get; set; }
            public required string YUnit { get; set; }
            public required string State { get; set; }
            public required Citation Citation { get; set; }
            public required List<CurvePoint> Points { get; set; }
        }
        public sealed class Part
        {
            public required string Id { get; set; }
            public required string Manufacturer { get; set; }
            public required string PartNumber { get; set; }
            public required string Category { get; set; }
            public required string Family { get; set; }
            public required string ComponentType { get; set; }
            public required string IntendedUse { get; set; }
            public required string Lifecycle { get; set; }
            public required Citation LifecycleEvidence { get; set; }
            public required List<string> DocumentIds { get; set; }
            public required List<string> PinoutIds { get; set; }
            public required List<string> ModelIds { get; set; }
            public required List<Specification> Specifications { get; set; }
            public required List<Curve> Curves { get; set; }
            public required List<string> Limitations { get; set; }
        }
        public sealed class Validation
        {
            public required string Id { get; set; }
            public required string ModelId { get; set; }
            public required string Case { get; set; }
            public required string Status { get; set; }
            public required string Result { get; set; }
            public required string ExecutionDate { get; set; }
            public required Citation Reference { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {WriteIndented=true,MaxDepth=20,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
        private static Citation C(IcCitation p) => p==null?null:new Citation {DocumentId=p.DocumentId,Pages=p.Pages,TableOrFigure=p.TableOrFigure,Conditions=p.Conditions};
        private static IcCitation C(Citation p) => p==null?null:new IcCitation(p.DocumentId,p.Pages,p.TableOrFigure,p.Conditions);
        private static Dimension D(IcDimension p) => p==null?null:new Dimension {MinimumMetres=p.MinimumMetres,NominalMetres=p.NominalMetres,MaximumMetres=p.MaximumMetres};
        private static IcDimension D(Dimension p) => p==null?null:new IcDimension(p.MinimumMetres,p.NominalMetres,p.MaximumMetres);
        private static T Named<T>(string value) where T:struct,Enum
        {
            if(!Enum.TryParse<T>(value,out var result)||!Enum.IsDefined(result)||result.ToString()!=value) throw new ArgumentException("Exact known enum token required: "+value);
            return result;
        }
        private static T[] List<T>(List<T> values,int maximum) where T:class
        {
            if(values==null||values.Count>maximum||values.Any(p=>p==null)) throw new ArgumentException("Complete bounded nonnull retained inventory required.");
            return values.ToArray();
        }
        public static string Write(IcLibrary library)
        {
            if(library==null) throw new ArgumentNullException(nameof(library));
            var r=new Record {
                Version=1,Law="independent-ic-evidence-package-pinout-model-library-v1",
                Documents=library.Documents.Select(p=>new Document {Id=p.Id,Manufacturer=p.Manufacturer,Url=p.Url,Number=p.Number,Revision=p.Revision,PublishedDate=p.PublishedDate,RetrievedDate=p.RetrievedDate,State=p.State.ToString()}).ToList(),
                Packages=library.Packages.Select(p=>new Package {
                    Id=p.Id,ManufacturerPackageCode=p.ManufacturerPackageCode,Style=p.Style.ToString(),Length=D(p.Length),Width=D(p.Width),Height=D(p.Height),Pitch=D(p.Pitch),
                    Pins=p.Pins.Select(pin=>new PhysicalPin {Number=pin.Number,Anchor=new[] {pin.X,pin.Y,pin.Z},End=new[] {pin.EndX,pin.EndY,pin.EndZ},Width=D(pin.Width),Thickness=D(pin.Thickness),ExposedPad=pin.IsExposedPad}).ToList(),
                    PinOne=p.PinOneNumber,Orientation=p.Orientation,Material=p.Material,CadUrl=p.CadUrl,State=p.State.ToString(),Citation=C(p.Citation)
                }).ToList(),
                Pinouts=library.Pinouts.Select(p=>new Pinout {Id=p.Id,GeometryId=p.GeometryId,OrderingCode=p.OrderingCode,State=p.State.ToString(),Citation=C(p.Citation),Pins=p.Pins.Select(pin=>new PinFunction {Number=pin.Number,Name=pin.Name,Function=pin.Function,Terminal=pin.ModelTerminal,NoConnect=pin.NoConnect}).ToList()}).ToList(),
                Models=library.Models.Select(p=>new Model {Id=p.Id,Level=p.Level.ToString(),Format=p.Format,SourceUrl=p.SourceUrl,Sha256=p.Sha256,EngineAdapter=p.EngineAdapter,Limitations=p.Limitations,Terminals=p.Terminals.ToList(),Citation=C(p.Citation)}).ToList(),
                Parts=library.Parts.Select(p=>new Part {
                    Id=p.Id,Manufacturer=p.Manufacturer,PartNumber=p.PartNumber,Category=p.Category.ToString(),Family=p.Family,ComponentType=p.ComponentType.ToString(),IntendedUse=p.IntendedUse,Lifecycle=p.Lifecycle.ToString(),LifecycleEvidence=C(p.LifecycleEvidence),DocumentIds=p.DocumentIds.ToList(),PinoutIds=p.PinoutIds.ToList(),ModelIds=p.ModelIds.ToList(),Limitations=p.Limitations.ToList(),
                    Specifications=p.Specifications.Select(s=>new Specification {Key=s.Key,Unit=s.Unit,Minimum=s.Minimum,Typical=s.Typical,Maximum=s.Maximum,State=s.State.ToString(),Explanation=s.Explanation,Variant=s.Variant,Citation=C(s.Citation)}).ToList(),
                    Curves=p.Curves.Select(c=>new Curve {Key=c.Key,XUnit=c.XUnit,YUnit=c.YUnit,State=c.State.ToString(),Citation=C(c.Citation),Points=c.Points.Select(pt=>new CurvePoint {X=pt.Abscissa,Minimum=pt.Minimum,Typical=pt.Typical,Maximum=pt.Maximum}).ToList()}).ToList()
                }).ToList(),
                Validation=library.Validation.Select(p=>new Validation {Id=p.Id,ModelId=p.ModelId,Case=p.Case,Status=p.Status,Result=p.Result,ExecutionDate=p.ExecutionDate,Reference=C(p.Reference)}).ToList()
            };
            string json=JsonSerializer.Serialize(r,Options);
            if(json.Length>16777216) throw new ArgumentException("Complete IC evidence library exceeds sixteen-megacharacter interchange budget; no truncated record written.");
            return json;
        }
        public static IcLibrary Read(string json)
        {
            if(string.IsNullOrWhiteSpace(json)||json.Length>16777216) throw new ArgumentException("Bounded complete IC evidence library required.");
            try
            {
                using(var parsed=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=20})) IcCandidateCatalog.Unique(parsed.RootElement);
                var r=JsonSerializer.Deserialize<Record>(json,Options)??throw new ArgumentException("Missing IC evidence library.");
                if(r.Version!=1||r.Law!="independent-ic-evidence-package-pinout-model-library-v1") throw new ArgumentException("Unknown IC evidence library version/law.");
                var documents=List(r.Documents,2000).Select(p=>new IcDocument(p.Id,p.Manufacturer,p.Url,p.Number,p.Revision,p.PublishedDate,p.RetrievedDate,Named<IcEvidenceState>(p.State))).ToArray();
                var packages=List(r.Packages,1000).Select(p=>new IcPackageGeometry(p.Id,p.ManufacturerPackageCode,Named<IcPackageStyle>(p.Style),D(p.Length),D(p.Width),D(p.Height),D(p.Pitch),List(p.Pins,256).Select(Pin),p.PinOne,p.Orientation,p.Material,p.CadUrl,Named<IcEvidenceState>(p.State),C(p.Citation))).ToArray();
                var pinouts=List(r.Pinouts,4000).Select(p=>new IcPinout(p.Id,p.GeometryId,p.OrderingCode,Named<IcEvidenceState>(p.State),C(p.Citation),List(p.Pins,256).Select(pin=>new IcPinFunction(pin.Number,pin.Name,pin.Function,pin.Terminal,pin.NoConnect)))).ToArray();
                var models=List(r.Models,2000).Select(p=>new IcModelReference(p.Id,Named<IcModelLevel>(p.Level),p.Format,p.SourceUrl,p.Sha256,p.EngineAdapter,p.Limitations,p.Terminals,C(p.Citation))).ToArray();
                var parts=List(r.Parts,4000).Select(p=>new IcCatalogEntry(p.Id,p.Manufacturer,p.PartNumber,Named<IcCategory>(p.Category),p.Family,Named<IcComponentType>(p.ComponentType),p.IntendedUse,Named<IcLifecycle>(p.Lifecycle),C(p.LifecycleEvidence),p.DocumentIds,p.PinoutIds,p.ModelIds,
                    List(p.Specifications,400).Select(s=>new IcSpecification(s.Key,s.Unit,s.Minimum,s.Typical,s.Maximum,Named<IcEvidenceState>(s.State),s.Explanation,C(s.Citation),s.Variant)),
                    List(p.Curves,100).Select(c=>new IcCurve(c.Key,c.XUnit,c.YUnit,Named<IcEvidenceState>(c.State),C(c.Citation),List(c.Points,2048).Select(pt=>new IcCurvePoint(pt.X,pt.Minimum,pt.Typical,pt.Maximum)))),p.Limitations)).ToArray();
                var validation=List(r.Validation,16000).Select(p=>new IcValidationRecord(p.Id,p.ModelId,p.Case,p.Status,p.Result,p.ExecutionDate,C(p.Reference))).ToArray();
                return new IcLibrary(documents,packages,pinouts,models,parts,validation);
            }
            catch(JsonException ex) {throw new ArgumentException("Malformed/incomplete strict IC evidence library; no partial import adopted.",ex);}
        }
        private static IcPhysicalPin Pin(PhysicalPin pin)
        {
            if(pin.Anchor==null||pin.Anchor.Length!=3||pin.End==null||pin.End.Length!=3) throw new ArgumentException("Explicit SI local anchor and endpoint triples required for every numbered physical pad/lead.");
            return new IcPhysicalPin(pin.Number,pin.Anchor[0],pin.Anchor[1],pin.Anchor[2],pin.End[0],pin.End[1],pin.End[2],D(pin.Width),D(pin.Thickness),pin.ExposedPad);
        }
    }
}
