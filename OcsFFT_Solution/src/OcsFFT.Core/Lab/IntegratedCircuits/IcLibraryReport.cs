using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public static class IcLibraryReport
    {
        public static string Describe(IcLibrary library,IcCatalogEntry part)
        {
            if(library==null||part==null||!library.Parts.Contains(part)) throw new ArgumentException("Actual retained library entry required.");
            var text=new StringBuilder(part.PartNumber+" / "+part.Manufacturer+"\n");
            text.AppendLine("Stable identity: "+part.Id);
            text.AppendLine("Category / family / component type: "+part.Category+" / "+part.Family+" / "+part.ComponentType);
            text.AppendLine("Use: "+part.IntendedUse);
            text.AppendLine("Lifecycle: "+part.Lifecycle+". Unknown does not mean active, obsolete or recommended for new design.");
            text.AppendLine("Independent package-specific pinouts: "+part.PinoutIds.Count+"; independently referenced models: "+part.ModelIds.Count);
            text.AppendLine("Original manufacturer document inventory:");
            foreach(string id in part.DocumentIds)
            {
                var source=library.Documents.Single(p=>p.Id==id);
                text.AppendLine("  "+source.Id+" | "+source.State+" | "+source.Url);
                text.AppendLine("  document: "+Known(source.Number)+"; revision: "+Known(source.Revision)+"; publication date: "+Known(source.PublishedDate)+"; retrieval date: "+Known(source.RetrievedDate));
            }
            text.AppendLine("Independent quoted electrical/thermal/dynamic specification inventory:");
            text.AppendLine("key | variant | unit | minimum | typical | maximum | evidence state | original test conditions");
            foreach(var p in part.Specifications)
            {
                text.AppendLine(p.Key+" | "+p.Variant+" | "+p.Unit+" | "+N(p.Minimum)+" | "+N(p.Typical)+" | "+N(p.Maximum)+" | "+p.State+" | "+(p.Citation?.Conditions??"Unknown"));
                if(p.Citation!=null) text.AppendLine("  "+p.Citation.DocumentId+"; pages "+p.Citation.Pages+"; "+p.Citation.TableOrFigure);
            }
            foreach(var curve in part.Curves) text.AppendLine("Retained sampled curve: "+curve.Key+" | "+curve.State+" | "+curve.Points.Count+" actual supplied points; no extrapolation assumed.");
            foreach(string pinoutId in part.PinoutIds)
            {
                var pinout=library.Pinouts.Single(p=>p.Id==pinoutId);
                text.AppendLine("Pinout: "+pinout.Id+" | orderable code "+pinout.OrderingCode+" | geometry "+pinout.GeometryId+" | "+pinout.State);
                foreach(var pin in pinout.Pins) text.AppendLine("  "+pin.Number+": "+pin.Name+" | "+pin.Function+" | mapped terminal "+(pin.ModelTerminal??"none")+" | NC = "+pin.NoConnect);
            }
            foreach(string modelId in part.ModelIds)
            {
                var model=library.Models.Single(p=>p.Id==modelId);
                text.AppendLine("Model: "+model.Id+" | "+model.Level+" | "+model.Format+" | adapter "+Known(model.EngineAdapter));
                text.AppendLine("  "+model.Limitations);
                foreach(var validation in library.Validation.Where(v=>v.ModelId==model.Id)) text.AppendLine("  validation "+validation.Case+": "+validation.Status+" | "+validation.Result);
            }
            text.AppendLine("Limitations / remaining work:");
            foreach(string limitation in part.Limitations) text.AppendLine("- "+limitation);
            text.AppendLine("No placement, hardware accuracy, current lifecycle or manufacturer validation follows from being searchable here. A research candidate and an actual supported circuit component are different states.");
            return text.ToString();
        }
        public static string Summary(IcLibrary library)
        {
            if(library==null) throw new ArgumentNullException(nameof(library));
            var text=new StringBuilder("Power management / general-purpose IC library evidence summary\n");
            foreach(var category in Enum.GetValues<IcCategory>())
            {
                var parts=library.Parts.Where(p=>p.Category==category).ToArray();
                text.AppendLine(category+": "+parts.Length+" retained catalog identities");
                foreach(var family in parts.GroupBy(p=>p.Family,StringComparer.Ordinal))
                    text.AppendLine("  "+family.Key+": "+family.Count()+" candidates; verified quoted scalar fields = "+family.Sum(p=>p.Specifications.Count(s=>s.State==IcEvidenceState.ManufacturerVerified))+"; referenced models = "+family.Sum(p=>p.ModelIds.Count));
            }
            text.AppendLine("Manufacturer-retrieved documents: "+library.Documents.Count(p=>p.State==IcEvidenceState.ManufacturerVerified)+" / "+library.Documents.Count);
            text.AppendLine("Independently retained package geometries / package-specific pinouts / models: "+library.Packages.Count+" / "+library.Pinouts.Count+" / "+library.Models.Count);
            text.AppendLine("Executed validation passed / failed: "+library.Validation.Count(p=>p.Status=="Passed")+" / "+library.Validation.Count(p=>p.Status=="Failed"));
            text.AppendLine("Not-run / unsupported validation records: "+library.Validation.Count(p=>p.Status=="NotRun")+" / "+library.Validation.Count(p=>p.Status=="Unsupported"));
            text.AppendLine("MT3608 is deliberately blocked from a manufacturer-bound candidate record until exact manufacturer and original document identity are supplied. It is not silently merged with another vendor's similarly named device.");
            text.AppendLine("Inverting LM2596 / flyback LM2577 uses are connection-dependent capabilities to qualify, not separate parts or built-in output modules. LM2662 is charge-pump, not inductive boost. Module definitions must retain external magnetics/capacitors/diodes separately from IC profiles.");
            text.AppendLine("The standalone educational signed pass macro is independent of every commercial catalog part; none of these identities silently select its coefficients or its additional RETURN pin.");
            text.AppendLine("No build, execution or validation is performed by opening, searching or exporting this library.");
            return text.ToString();
        }
        public static string CatalogCsv(IcLibrary library,IcCategory category)
        {
            var text=new StringBuilder("id,manufacturer,part_number,category,family,component_type,lifecycle,pinout_count,model_count,verified_scalar_count,unknown_scalar_count,scope\n");
            foreach(var p in library.Parts.Where(p=>p.Category==category))
                Row(text,p.Id,p.Manufacturer,p.PartNumber,p.Category.ToString(),p.Family,p.ComponentType.ToString(),p.Lifecycle.ToString(),p.PinoutIds.Count.ToString(CultureInfo.InvariantCulture),p.ModelIds.Count.ToString(CultureInfo.InvariantCulture),p.Specifications.Count(s=>s.State==IcEvidenceState.ManufacturerVerified).ToString(CultureInfo.InvariantCulture),p.Specifications.Count(s=>s.State==IcEvidenceState.Unknown).ToString(CultureInfo.InvariantCulture),"CATALOG_IDENTITY_NOT_PLACEMENT_QUALIFICATION");
            return text.ToString();
        }
        public static string DocumentsCsv(IcLibrary library)
        {
            var text=new StringBuilder("id,manufacturer,url,document_number,revision,published_date,retrieved_date,state\n");
            foreach(var p in library.Documents) Row(text,p.Id,p.Manufacturer,p.Url,p.Number,p.Revision,p.PublishedDate,p.RetrievedDate,p.State.ToString());
            return text.ToString();
        }
        public static string SpecificationsCsv(IcLibrary library)
        {
            var text=new StringBuilder("part_id,key,variant,unit,minimum,typical,maximum,state,explanation,document_id,pages,table_or_figure,test_conditions\n");
            foreach(var p in library.Parts)
                foreach(var s in p.Specifications) Row(text,p.Id,s.Key,s.Variant,s.Unit,N(s.Minimum),N(s.Typical),N(s.Maximum),s.State.ToString(),s.Explanation,s.Citation?.DocumentId??"",s.Citation?.Pages??"",s.Citation?.TableOrFigure??"",s.Citation?.Conditions??"");
            return text.ToString();
        }
        public static string PinoutsCsv(IcLibrary library)
        {
            var text=new StringBuilder("pinout_id,geometry_id,ordering_code,pin_number,pin_name,function,model_terminal,no_connect,state,document_id,pages\n");
            foreach(var p in library.Pinouts)
                foreach(var pin in p.Pins) Row(text,p.Id,p.GeometryId,p.OrderingCode,pin.Number,pin.Name,pin.Function,pin.ModelTerminal??"",pin.NoConnect.ToString(),p.State.ToString(),p.Citation?.DocumentId??"",p.Citation?.Pages??"");
            return text.ToString();
        }
        public static string GeometryCsv(IcLibrary library)
        {
            var text=new StringBuilder("geometry_id,manufacturer_package,style,length_min_m,length_nominal_m,length_max_m,width_min_m,width_nominal_m,width_max_m,height_min_m,height_nominal_m,height_max_m,pin_one,orientation,state,cad_url\n");
            foreach(var p in library.Packages) Row(text,p.Id,p.ManufacturerPackageCode,p.Style.ToString(),N(p.Length.MinimumMetres),N(p.Length.NominalMetres),N(p.Length.MaximumMetres),N(p.Width.MinimumMetres),N(p.Width.NominalMetres),N(p.Width.MaximumMetres),N(p.Height.MinimumMetres),N(p.Height.NominalMetres),N(p.Height.MaximumMetres),p.PinOneNumber,p.Orientation,p.State.ToString(),p.CadUrl??"");
            return text.ToString();
        }
        public static string ModelsCsv(IcLibrary library)
        {
            var text=new StringBuilder("model_id,level,format,source_url,sha256,engine_adapter,ordered_terminals,limitations\n");
            foreach(var p in library.Models) Row(text,p.Id,p.Level.ToString(),p.Format,p.SourceUrl??"",p.Sha256??"",p.EngineAdapter,string.Join(";",p.Terminals),p.Limitations);
            return text.ToString();
        }
        public static string ValidationCsv(IcLibrary library)
        {
            var text=new StringBuilder("record_id,model_id,case,status,execution_date,result,reference_document,reference_pages,conditions\n");
            foreach(var p in library.Validation) Row(text,p.Id,p.ModelId,p.Case,p.Status,p.ExecutionDate,p.Result,p.Reference?.DocumentId??"",p.Reference?.Pages??"",p.Reference?.Conditions??"");
            return text.ToString();
        }
        public static IReadOnlyDictionary<string,string> Deliverables(IcLibrary library)
        {
            var files=new Dictionary<string,string>(StringComparer.Ordinal) {
                ["Linear_Regulator_Catalog.csv"]=CatalogCsv(library,IcCategory.LinearRegulator),
                ["Switching_Regulator_Catalog.csv"]=CatalogCsv(library,IcCategory.SwitchingRegulator),
                ["General_IC_Catalog.csv"]=CatalogCsv(library,IcCategory.GeneralPurpose),
                ["Manufacturer_Datasheet_References.csv"]=DocumentsCsv(library),
                ["Package_Geometry_Library.csv"]=GeometryCsv(library),
                ["Pinout_Database.csv"]=PinoutsCsv(library),
                ["Simulation_Model_Library.csv"]=ModelsCsv(library),
                ["Electrical_Parameter_Database.csv"]=SpecificationsCsv(library),
                ["Component_Validation_Report.csv"]=ValidationCsv(library),
                ["READ_FIRST_SCOPE.txt"]=Summary(library)+"\nEmpty physical/model/validation inventories mean absent records, never successful validation or supported hardware.\n"
            };
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }
        private static string Known(string value) => string.IsNullOrWhiteSpace(value)?"Unknown":value;
        private static string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unknown";
        private static void Row(StringBuilder text,params string[] fields)
            => text.AppendLine(string.Join(",",fields.Select(p=>"\""+(p??"").Replace("\"","\"\"")+"\"")));
    }
}
