using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// A read-only view of volatile local document inspections. Neither matching
    /// digests nor this view authorize placement or authenticate a manufacturer.
    /// </summary>
    public sealed class LibrarySourceChecks
    {
        public IReadOnlyList<LibrarySourceCheckRow> Rows { get; }
        public int IdentityCount { get; }
        public int MatchingDocumentCount => Rows.Count(row => row.State == "Digest matches supplied assertion");
        public int UninspectedCount => Rows.Count(row => row.State == "Not inspected this session");
        public int RejectedCount => Rows.Count(row => row.State == "Digest mismatch" || row.State == "LFS pointer, not document bytes");

        public LibrarySourceChecks(DiscreteSourceShelf shelf)
        {
            if (shelf == null) throw new ArgumentNullException(nameof(shelf));
            var rows = new List<LibrarySourceCheckRow>();
            IdentityCount = shelf.Count;
            foreach (var entry in shelf.Entries)
            {
                rows.Add(new LibrarySourceCheckRow(entry, true));
                rows.Add(new LibrarySourceCheckRow(entry, false));
            }
            Rows = rows.AsReadOnly();
        }

        public string Describe()
        {
            var text = new StringBuilder();
            text.AppendLine("SESSION SOURCE-DOCUMENT CHECK SNAPSHOT");
            text.Append("Exact identities: ").AppendLine(IdentityCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Matching document assertions: ").AppendLine(MatchingDocumentCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Not inspected this session: ").AppendLine(UninspectedCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Mismatches / pointer files: ").AppendLine(RejectedCount.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Matching bytes do not authenticate authorship, extraction accuracy, license or model validity.");
            text.AppendLine("Checks are volatile session observations. They are not restored as verified from a project.");
            text.AppendLine("No local path or source document content is included in this snapshot.");
            foreach (var row in Rows)
            {
                text.AppendLine();
                text.AppendLine(row.Identity + " / " + row.Role);
                text.Append("State: ").AppendLine(row.State);
                text.Append("Expected digest: ").AppendLine(row.ExpectedDigest);
                text.Append("Observed digest: ").AppendLine(row.ActualDigest);
                text.Append("Observed bytes: ").AppendLine(row.ByteCountText);
                text.Append("PDF header heuristic: ").AppendLine(row.PdfHeader);
                text.Append("Document locator: ").AppendLine(row.Locator);
                text.Append("Source assertion: ").AppendLine(row.SourceUrl);
            }
            return text.ToString();
        }

        public string Csv()
        {
            var text = new StringBuilder();
            WriteCsv(text, "identity", "manufacturer", "part_number", "role", "state", "expected_sha256", "observed_sha256", "observed_bytes", "pdf_header_heuristic", "source_assertion", "locator", "boundary");
            foreach (var row in Rows)
                WriteCsv(text, row.Identity, row.Manufacturer, row.PartNumber, row.Role, row.State,
                    row.ExpectedDigest, row.ActualDigest, row.ByteCountText, row.PdfHeader,
                    row.SourceUrl, row.Locator, row.Boundary);
            return text.ToString();
        }

        private static void WriteCsv(StringBuilder text, params string[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (i != 0) text.Append(',');
                string value = fields[i] ?? "";
                string trimmed = value.TrimStart();
                if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0) value = "'" + value;
                text.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
            }
            text.Append("\r\n");
        }
    }

    public sealed class LibrarySourceCheckRow
    {
        public DiscreteSourceDefinition Definition { get; }
        public string Identity => Definition.Identity;
        public string Manufacturer => Definition.Manufacturer;
        public string PartNumber => Definition.PartNumber;
        public string Role { get; }
        public string State { get; }
        public string ExpectedDigest { get; }
        public string ActualDigest { get; }
        public long? ByteCount { get; }
        public string ByteCountText => ByteCount.HasValue ? ByteCount.Value.ToString(CultureInfo.InvariantCulture) : "not inspected";
        public string PdfHeader { get; }
        public string SourceUrl { get; }
        public string Locator { get; }
        public string Boundary => "Owner assertion and volatile local byte check only; not manufacturer authentication or model qualification.";

        internal LibrarySourceCheckRow(DiscreteShelfEntry entry, bool electrical)
        {
            Definition = entry.Definition;
            Role = electrical ? "Electrical" : "Mechanical";
            var check = electrical ? entry.ElectricalCheck : entry.MechanicalCheck;
            ExpectedDigest = electrical ? Definition.ElectricalSha256 : Definition.MechanicalSha256;
            SourceUrl = electrical ? Definition.ElectricalUrl : Definition.MechanicalUrl;
            Locator = electrical ? Definition.ElectricalLocator : Definition.MechanicalLocator;
            ActualDigest = check?.ActualSha256 ?? "not inspected";
            ByteCount = check?.ByteCount;
            PdfHeader = check == null ? "not inspected" : check.LooksLikePdf ? "PDF header present; content not parsed" : "No PDF header; format not authenticated";
            if (check == null)
                State = "Not inspected this session";
            else if (check.LooksLikeLfsPointer)
                State = "LFS pointer, not document bytes";
            else if (!check.Matches)
                State = "Digest mismatch";
            else
                State = "Digest matches supplied assertion";
        }
    }
}
