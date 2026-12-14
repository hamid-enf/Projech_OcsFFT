using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public static class ExpandedComponentCatalogStorage
    {
        public const int MaximumUtf8Bytes=8*1024*1024;
        public static ExpandedComponentCatalog LoadBuiltIn()
        {
            var assembly=typeof(ExpandedComponentCatalog).Assembly;
            using(var stream=assembly.GetManifestResourceStream("Enf.OcsFFT.ExpandedComponents.json"))
            {
                if(stream==null) throw new InvalidOperationException("Built-in component extraction catalog resource is missing; no synthetic replacement generated.");
                return Read(stream);
            }
        }
        public static ExpandedComponentCatalog LoadFile(string path)
        {
            if(string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Explicit catalog path required.");
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(stream.Length>MaximumUtf8Bytes) throw new ArgumentException("Catalog exceeds 8 MiB UTF-8 import budget.");
                return Read(stream);
            }
        }
        private static ExpandedComponentCatalog Read(Stream stream)
        {
            using(var bytes=new MemoryStream())
            {
                var buffer=new byte[8192]; int count;
                while((count=stream.Read(buffer,0,buffer.Length))>0)
                {
                    if(bytes.Length+count>MaximumUtf8Bytes) throw new ArgumentException("Catalog exceeds bounded import budget.");
                    bytes.Write(buffer,0,count);
                }
                byte[] content=bytes.ToArray();
                int offset=content.Length>=3&&content[0]==0xef&&content[1]==0xbb&&content[2]==0xbf?3:0;
                string json=new UTF8Encoding(false,true).GetString(content,offset,content.Length-offset);
                return ExpandedComponentCatalog.FromJson(json);
            }
        }
        public static void WriteAtomic(string destination,string content)
        {
            if(string.IsNullOrWhiteSpace(destination)||content==null) throw new ArgumentException("Explicit export destination and content required.");
            string full=Path.GetFullPath(destination),directory=Path.GetDirectoryName(full);
            if(!Directory.Exists(directory)) throw new ArgumentException("Export parent directory does not exist.");
            string temporary=Path.Combine(directory,".ocsfft-catalog-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))
                {
                    writer.Write(content); writer.Flush(); stream.Flush(true);
                }
                File.Move(temporary,full,true);
            }
            finally
            {
                if(File.Exists(temporary)) File.Delete(temporary);
            }
        }
        public static string SearchCsv(IEnumerable<ExpandedComponentSearchRow> rows)
        {
            if(rows==null) throw new ArgumentNullException(nameof(rows));
            var text=new StringBuilder("# Inspection catalog only: a family/type row is not an executable part. Exact extracted parts are not simulation-ready.\nid,family,type,manufacturer,part_number,package,priority,has_extracted_part,readiness\n");
            foreach(var row in rows)
            {
                string[] values={row.Id,row.Family,row.Type,row.Manufacturer,row.PartNumber,row.Package,row.Priority.ToString(CultureInfo.InvariantCulture),row.HasExtractedPart?"true":"false",row.Readiness};
                text.AppendLine(string.Join(",",values.Select(Csv)));
            }
            return text.ToString();
        }
        public static string TypeReport(ExpandedComponentCatalog catalog,ExpandedComponentType type)
        {
            if(catalog==null||type==null||!ReferenceEquals(catalog.Type(type.Id),type)) throw new ArgumentException("Type report requires a registered catalog type.");
            var text=new StringBuilder("REQUESTED FAMILY / TYPE — NOT AN EXECUTABLE COMPONENT\n");
            text.Append("Stable ID ").AppendLine(type.Id);
            text.Append("Family ").Append(type.Family).Append("; implementation priority ").AppendLine(type.Priority.ToString(CultureInfo.InvariantCulture));
            text.AppendLine(type.Title); text.AppendLine(type.RequiredBehavior);
            text.AppendLine("Required quantities (requirements, not extracted numeric values):");
            foreach(string requirement in type.RequiredQuantities) text.Append("  ").AppendLine(requirement);
            text.AppendLine("Exact extracted parts in this catalog:");
            var parts=catalog.Parts.Where(p=>p.TypeId==type.Id).ToList();
            if(parts.Count==0) text.AppendLine("  None. No unverified part-number placeholder is treated as a component.");
            foreach(var part in parts) text.Append("  ").Append(part.Manufacturer).Append(" / ").Append(part.PartNumber).Append(" / ").AppendLine(part.Id);
            text.AppendLine("Physical package references, pin numbers/functions, sourced electrical/thermal quantities and dynamic laws are independent records. Shared package geometry does not copy electrical parameters. A file can add part records but cannot register arbitrary executable code.");
            text.AppendLine("No placement action is offered for this requested type. A corresponding solver/scene/pin-seat adapter must be implemented and qualified before placement; choosing this row never silently substitutes a resistor, diode or other supported family.");
            return text.ToString();
        }
        public static string CoverageReport(ExpandedComponentCatalog catalog)
        {
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            var text=new StringBuilder("EXPANDED LIBRARY COVERAGE — SOURCE DATA, NOT COMPLETION PERCENTAGE\n");
            foreach(var family in Enum.GetValues<ExpandedFamily>())
            {
                int types=catalog.Types.Count(t=>t.Family==family),parts=catalog.Parts.Count(p=>p.Family==family);
                text.Append(family).Append(": requested types ").Append(types).Append("; exact extracted parts ").Append(parts).AppendLine("; executable adapters in this catalog: 0");
            }
            text.AppendLine("Document revision/date, mechanical dimensions, materials and model coefficients may remain Unknown. An extraction source record is not a manufacturer authenticity check or a complete dynamic law. This expansion catalog is separate from previously executable educational R/C/L/diode templates.");
            return text.ToString();
        }
        private static string Csv(string value)
        {
            // Avoid spreadsheet formula execution when an imported manufacturer,
            // part number or source condition is displayed in a CSV cell.
            string cell=(value??"").Replace("\r"," ").Replace("\n"," ");
            if(cell.Length>0&&"=+-@\t".IndexOf(cell.TrimStart().FirstOrDefault())>=0) cell="'"+cell;
            return "\""+cell.Replace("\"","\"\"")+"\"";
        }
    }
}
