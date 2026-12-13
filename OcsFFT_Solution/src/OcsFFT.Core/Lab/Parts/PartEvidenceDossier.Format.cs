using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed partial class PartEvidenceDossier
    {
        private static void Object(JsonElement row,params string[] names)
        {
            if(row.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Dossier record must be a JSON object.");
            var allowed=new HashSet<string>(names,StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in row.EnumerateObject())
            {
                if(!allowed.Contains(property.Name)||!seen.Add(property.Name)) throw new ArgumentException("Unknown/duplicate dossier field is refused: "+property.Name);
            }
            if(seen.Count!=allowed.Count) throw new ArgumentException("Dossier fields must be explicit, including nullable numeric limits; defaults are not inferred.");
        }
        private static JsonElement Rows(JsonElement parent,string name,int maximum)
        {
            var value=parent.GetProperty(name);
            if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>maximum) throw new ArgumentException("Dossier collection is invalid or exceeds its budget: "+name);
            return value;
        }
        private static string Text(JsonElement parent,string name,int maximum)
        {
            string value=parent.GetProperty(name).GetString();
            if(string.IsNullOrWhiteSpace(value)||value.Length>maximum) throw new ArgumentException("Dossier text is missing or unbounded: "+name);
            foreach(char c in value) if(char.IsControl(c)) throw new ArgumentException("Dossier text fields must be explicit printable text: "+name);
            return value;
        }
        private static double? Value(JsonElement parent,string name)
        {
            var element=parent.GetProperty(name);
            if(element.ValueKind==JsonValueKind.Null) return null;
            if(element.ValueKind!=JsonValueKind.Number) throw new ArgumentException("Dossier limits must be finite numbers or explicit null: "+name);
            double value=element.GetDouble();
            if(!double.IsFinite(value)) throw new ArgumentException("Nonfinite dossier limit is not accepted.");
            return value;
        }
        public IReadOnlyList<PartDossierFact> Search(string query,string domain=null)
        {
            if(query==null) query="";
            if(query.Length>200) throw new ArgumentException("Evidence search exceeds 200 characters.");
            if(domain!=null&&domain!="electrical"&&domain!="mechanical") throw new ArgumentException("Evidence domain filter must be explicit electrical/mechanical or absent.");
            var found=new List<PartDossierFact>();
            string[] terms=query.Split(new[] {' ','\t'},StringSplitOptions.RemoveEmptyEntries);
            foreach(var fact in Facts)
            {
                if(domain!=null&&fact.Domain!=domain) continue;
                bool match=true;
                foreach(string term in terms)
                {
                    bool present=Contains(fact.Id,term)||Contains(fact.Quantity,term)||Contains(fact.Unit,term)
                        ||Contains(fact.Conditions,term)||Contains(fact.Locator,term)||Contains(fact.Quotation,term)
                        ||Contains(fact.Document.Title,term)||Contains(fact.Document.Publisher,term);
                    if(!present) { match=false; break; }
                }
                if(match) found.Add(fact);
            }
            return found.AsReadOnly();
        }
        private static bool Contains(string text,string term)
        {
            return text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine("CONDITIONED SOURCE ASSERTIONS — NOT VERIFIED OR APPLIED TO SOLVER");
            text.Append("Exact identity: ").AppendLine(IdentityKey);
            text.Append("Dossier text SHA-256: ").AppendLine(ManifestSha256);
            foreach(var document in Documents)
            {
                text.Append("Document ").Append(document.Id).Append(" · ").AppendLine(document.Title);
                text.Append("Claimed publisher: ").Append(document.Publisher).Append("; revision: ").AppendLine(document.Revision);
                text.AppendLine(document.Url);
                text.Append("Expected local document bytes SHA-256: ").AppendLine(document.Sha256);
            }
            foreach(var fact in Facts)
            {
                text.AppendLine();
                text.Append(fact.Id).Append(" · ").Append(fact.Domain).Append(" · ").AppendLine(fact.Quantity);
                text.Append("Min=").Append(N(fact.Minimum)).Append("; nominal=").Append(N(fact.Nominal)).Append("; max=").Append(N(fact.Maximum)).Append(' ').AppendLine(fact.Unit);
                text.Append("Operating/dimensional conditions: ").AppendLine(fact.Conditions);
                text.Append("Source document/locator: ").Append(fact.Document.Id).Append(" / ").AppendLine(fact.Locator);
                text.Append("Literal source quotation/assertion: ").AppendLine(fact.Quotation);
            }
            text.AppendLine();
            text.AppendLine("Units, conditions, limits and quotations are literal supplied assertions. No SI conversion, curve fit, operating-range extrapolation, nominal-from-min/max estimate or extraction from PDF bytes is performed. Unknown numeric limits remain null, not zero. An exact identity match is only a linkage check.");
            text.AppendLine("Matching a local document digest proves byte identity only; it cannot authenticate a publisher or validate a transcribed number. All manufacturer-verification and solver-application flags stay false. PCB land coordinates are not automatically replaced by mechanical facts; electrical facts are never silently stamped into the circuit.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("exact_identity,fact_id,domain,quantity,unit,minimum,nominal,maximum,conditions,document_id,source_locator,quotation\n");
            foreach(var fact in Facts)
            {
                text.Append(Cell(IdentityKey)).Append(',').Append(Cell(fact.Id)).Append(',').Append(Cell(fact.Domain)).Append(',');
                text.Append(Cell(fact.Quantity)).Append(',').Append(Cell(fact.Unit)).Append(',').Append(Number(fact.Minimum)).Append(',');
                text.Append(Number(fact.Nominal)).Append(',').Append(Number(fact.Maximum)).Append(',').Append(Cell(fact.Conditions)).Append(',');
                text.Append(Cell(fact.Document.Id)).Append(',').Append(Cell(fact.Locator)).Append(',').Append(Cell(fact.Quotation)).Append('\n');
            }
            return text.ToString();
        }
        private static string N(double? value) { return value?.ToString("G17",CultureInfo.InvariantCulture)??"unknown / not supplied"; }
        private static string Number(double? value) { return value?.ToString("G17",CultureInfo.InvariantCulture)??""; }
        private static string Cell(string value) { return "\"'"+value.Replace("\"","\"\"")+"\""; }
    }
}
