using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public static class PartDossierExport
    {
        public static IReadOnlyDictionary<string,string> Create(PartEvidenceDossier dossier,PartNumberReference reference)
        {
            if(dossier==null) throw new ArgumentNullException(nameof(dossier));
            dossier.RequireIdentity(reference);
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
            files.Add("conditioned-assertions.json",dossier.Json);
            files.Add("conditioned-assertions.txt",dossier.ToText());
            files.Add("conditioned-assertions.csv",dossier.Csv());
            files.Add("reference-manifest.json",PartReferenceExport.Manifest(reference));
            files.Add("source-documents.csv",Documents(dossier));
            files.Add("release-boundaries.txt",Boundaries(dossier,reference));
            files.Add("README.txt","Conditioned evidence exchange, not a circuit project or executable component.\n"
                +"The dossier JSON is retained exactly, with a SHA-256 over its UTF-8 text. Original file encoding/BOM are not preserved; this manifest digest is not the digest of the source PDF.\n"
                +"The reference manifest is a separate reference-only CAD record. Exact manufacturer/ordering identity matching only links the records; it does not authenticate any claims.\n"
                +"Source documents are NOT included, opened, executed or fetched. No local document-byte match is asserted by this export. Re-select source bytes explicitly in a future review.\n"
                +"CSV text cells are prefixed with an apostrophe to inhibit spreadsheet formula interpretation; use JSON for exact literal strings. Missing numeric limits remain empty CSV cells and explicit JSON null.\n"
                +"No electrical values are applied, no supported solver entry is registered, and no manufacturer-verification flag is granted.\n");
            return new ReadOnlyDictionary<string,string>(files);
        }
        private static string Documents(PartEvidenceDossier dossier)
        {
            var text=new StringBuilder("document_id,claimed_publisher,title,url,revision,expected_sha256\n");
            foreach(var document in dossier.Documents)
            {
                text.Append(Cell(document.Id)).Append(',').Append(Cell(document.Publisher)).Append(',');
                text.Append(Cell(document.Title)).Append(',').Append(Cell(document.Url)).Append(',');
                text.Append(Cell(document.Revision)).Append(',').Append(Cell(document.Sha256)).Append('\n');
            }
            return text.ToString();
        }
        private static string Boundaries(PartEvidenceDossier dossier,PartNumberReference reference)
        {
            var text=new StringBuilder();
            text.Append("Exact identity: ").AppendLine(dossier.IdentityKey);
            text.Append("Dossier manifest SHA-256: ").AppendLine(dossier.ManifestSha256);
            text.Append("CAD source byte SHA-256: ").AppendLine(reference.Source.Sha256);
            text.Append("Conditioned fact count: ").AppendLine(dossier.Facts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            text.AppendLine("Manufacturer identity verified: false");
            text.AppendLine("Manufacturer electrical transcription verified: false");
            text.AppendLine("Manufacturer mechanical envelope verified: false");
            text.AppendLine("Local source documents included: false");
            text.AppendLine("Local source document digest match included: false");
            text.AppendLine("Applied to solver: false");
            text.AppendLine("Placeable simulation component: false");
            text.AppendLine("Numerical pass, hardware pass or owner acceptance inferred: false");
            text.AppendLine("Reference CAD coordinates and assertion units are kept separate. No package-height inference, cross-unit dimension comparison or thermal/electrical model calibration is performed.");
            return text.ToString();
        }
        private static string Cell(string value)
        {
            return "\"'"+value.Replace("\"","\"\"")+"\"";
        }
    }
}
