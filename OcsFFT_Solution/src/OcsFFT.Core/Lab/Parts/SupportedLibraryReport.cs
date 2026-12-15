using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Deterministic, offline discovery exports. These are not qualification certificates.</summary>
    public static class SupportedLibraryReport
    {
        public static string Describe(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var text = new StringBuilder();
            text.AppendLine("SUPPORTED LIBRARY DISCOVERY RECORD");
            Line(text, "Name", record.Name);
            Line(text, "Key", record.Key);
            Line(text, "Definition", record.Definition);
            Line(text, "Category", record.Category);
            Line(text, "Evidence", record.Evidence);
            Line(text, "Placement route", record.PlacementRoute);
            Line(text, "Model boundary", record.ModelBoundary);
            text.AppendLine();
            text.AppendLine("NAMED TEMPLATE TERMINALS");
            foreach (var pin in record.Pins)
                text.Append(pin.Name).Append(" | ").Append(pin.Type).Append(" | display order ").AppendLine(pin.DisplayOrder.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Display order does not establish a manufacturer package pin map.");
            text.AppendLine();
            text.AppendLine("DECLARED QUANTITIES — SI UNITS");
            foreach (var row in record.Quantities)
            {
                text.Append(row.Key).Append(" | ").Append(row.Name).Append(" = ").Append(row.Bounds).Append(' ').AppendLine(row.Unit);
                Line(text, "  Value validity", row.ValueValidity);
                Line(text, "  Frequency validity", row.FrequencyValidity);
                text.Append("  ").Append(row.Origin).Append(" | ").Append(row.Reference).Append(" | ").Append(row.Locator).Append(" | ").AppendLine(row.Revision);
            }
            text.AppendLine("Bounds are declared min/nominal/max, not a statistical distribution or a solved operating point.");
            text.AppendLine();
            text.AppendLine("DECLARED GEOMETRY");
            Line(text, "Package", record.Package);
            Line(text, "Renderer", record.Footprint.Style.ToString());
            foreach (var row in record.Dimensions)
                text.Append(row.Name).Append(" = ").Append(N(row.Metres)).Append(" m / ").Append(N(row.Millimetres)).AppendLine(" mm");
            text.AppendLine("Nominal package dimensions are not toleranced seating or clearance certification.");
            text.AppendLine();
            text.AppendLine("EVIDENCE AND LIMITATIONS");
            foreach (var row in record.Sources)
            {
                Line(text, row.Subject, row.Value);
                text.Append("  ").AppendLine(row.Boundary);
            }
            text.AppendLine();
            text.AppendLine("No network fetch, simulation, source-byte authentication or project modification was performed by this report.");
            return text.ToString();
        }

        public static string CatalogCsv(IEnumerable<SupportedLibraryRecord> records)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            var text = new StringBuilder();
            Csv(text, "key", "name", "category", "definition", "package", "evidence", "manufacturer", "part_number", "revision", "definition_sha256", "pin_count", "placement_route", "model_boundary");
            foreach (var row in records)
                Csv(text, row.Key, row.Name, row.Category, row.Definition, row.Package, row.Evidence,
                    row.Manufacturer, row.PartNumber, row.Revision, row.Digest,
                    row.PinCount.ToString(CultureInfo.InvariantCulture), row.PlacementRoute, row.ModelBoundary);
            return text.ToString();
        }

        public static string QuantitiesCsv(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var text = new StringBuilder();
            Csv(text, "record_key", "key", "name", "unit", "minimum", "nominal", "maximum", "origin", "reference", "locator", "revision", "value_validity", "frequency_validity");
            foreach (var row in record.Quantities)
                Csv(text, record.Key, row.Key, row.Name, row.Unit, N(row.Minimum), N(row.Nominal), N(row.Maximum), row.Origin, row.Reference, row.Locator, row.Revision, row.ValueValidity, row.FrequencyValidity);
            return text.ToString();
        }

        public static string PinsCsv(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var text = new StringBuilder();
            Csv(text, "record_key", "terminal_name", "electrical_type", "display_order", "identity_boundary");
            foreach (var row in record.Pins)
                Csv(text, record.Key, row.Name, row.Type, row.DisplayOrder.ToString(CultureInfo.InvariantCulture), row.IdentityRule);
            return text.ToString();
        }

        public static string GeometryCsv(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var text = new StringBuilder();
            Csv(text, "record_key", "package", "key", "name", "metres", "millimetres", "boundary");
            foreach (var row in record.Dimensions)
                Csv(text, record.Key, record.Package, row.Key, row.Name, N(row.Metres), N(row.Millimetres), row.Declaration);
            return text.ToString();
        }

        public static string EvidenceCsv(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var text = new StringBuilder();
            Csv(text, "record_key", "subject", "value", "boundary");
            foreach (var row in record.Sources)
                Csv(text, record.Key, row.Subject, row.Value, row.Boundary);
            return text.ToString();
        }

        public static string ComparisonCsv(SupportedLibraryComparison comparison)
        {
            if (comparison == null) throw new ArgumentNullException(nameof(comparison));
            var text = new StringBuilder();
            Csv(text, "left_key", "right_key", "field_key", "field", "left", "right", "unit", "relation", "right_minus_left", "boundary");
            foreach (var row in comparison.Rows)
                Csv(text, comparison.Left.Key, comparison.Right.Key, row.Key, row.Name, row.Left, row.Right,
                    row.Unit, row.Relation, row.RightMinusLeft, comparison.Boundary);
            return text.ToString();
        }

        public static string ComparisonText(SupportedLibraryComparison comparison)
        {
            if (comparison == null) throw new ArgumentNullException(nameof(comparison));
            var text = new StringBuilder();
            text.AppendLine("INDEPENDENT LIBRARY DECLARATION COMPARISON");
            Line(text, "Left", comparison.Left.Name + " / " + comparison.Left.Key);
            Line(text, "Right", comparison.Right.Name + " / " + comparison.Right.Key);
            text.AppendLine(comparison.Boundary);
            foreach (var row in comparison.Rows)
            {
                text.AppendLine();
                text.Append(row.Name).Append(" [").Append(row.Key).AppendLine("]");
                Line(text, "  Left", row.Left);
                Line(text, "  Right", row.Right);
                Line(text, "  Unit", row.Unit);
                Line(text, "  Relation", row.Relation);
                Line(text, "  Right minus left", row.RightMinusLeft);
            }
            return text.ToString();
        }

        public static string Coverage(SupportedLibrarySnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var text = new StringBuilder();
            text.AppendLine("SUPPORTED DISCOVERY COVERAGE — NOT MODEL QUALIFICATION");
            foreach (var row in snapshot.Counts())
                Line(text, row.Group, row.Count.ToString(CultureInfo.InvariantCulture));
            text.AppendLine();
            text.AppendLine("Snapshot findings:");
            if (snapshot.Findings.Count == 0) text.AppendLine("No discovery identity conflicts found in this snapshot.");
            foreach (string finding in snapshot.Findings) text.AppendLine(finding);
            text.AppendLine();
            text.AppendLine("Counts include every supported template independently, not one representative per element kind.");
            text.AppendLine("Exact identities count only the session shelf entries resolving to supported bases.");
            text.AppendLine("Reference-only catalogs are not included; these counts must not be described as manufacturer coverage.");
            return text.ToString();
        }

        public static string ReviewCsv(SupportedLibraryReview review)
        {
            if (review == null) throw new ArgumentNullException(nameof(review));
            var text = new StringBuilder();
            Csv(text, "record_key", "level", "finding_key", "message", "boundary");
            foreach (var row in review.Findings)
                Csv(text, review.Record.Key, row.Level, row.Key, row.Message, row.Boundary);
            return text.ToString();
        }

        public static string SearchReceipt(SupportedLibrarySnapshot snapshot, LibrarySearchQuery query,
            LibraryDiscoveryScope scope, LibraryDiscoverySort sort, bool descending, string family=null, string subgroup=null)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (query == null) throw new ArgumentNullException(nameof(query));
            var rows = snapshot.Search(query, scope, sort, descending)
                .Where(row=>(family==null||row.Family==family)&&(subgroup==null||row.Subgroup==subgroup)).ToList();
            var text = new StringBuilder();
            text.AppendLine("SUPPORTED LIBRARY SEARCH RECEIPT — DISCOVERY ONLY");
            Line(text, "Input text", query.Text);
            Line(text, "Scope", scope.ToString());
            Line(text, "Family", family??"All analog families");
            Line(text, "Subgroup", subgroup??"All subgroups");
            Line(text, "Sort", sort.ToString());
            Line(text, "Descending", descending ? "yes" : "no");
            Line(text, "Matching rows", rows.Count.ToString(CultureInfo.InvariantCulture));
            text.AppendLine(query.Describe());
            text.AppendLine();
            foreach (var row in rows)
            {
                Line(text, "Key", row.Key);
                Line(text, "Name", row.Name);
                Line(text, "Source digest", row.IsExactIdentity ? row.Digest : "generic; no imported exact source assertion");
                Line(text, "Placement route", row.PlacementRoute);
                foreach (string reason in query.Explain(row)) text.AppendLine("  " + reason);
                text.AppendLine();
            }
            text.AppendLine("This receipt records matching declarations, not electrical equivalence, source authentication or numerical results.");
            text.AppendLine("Reproduce against the same palette and session source revisions; a changed shelf can change results.");
            return text.ToString();
        }

        private static void Line(StringBuilder text, string key, string value)
        {
            text.Append(key).Append(": ").AppendLine(value ?? "[not declared]");
        }

        private static string N(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static void Csv(StringBuilder text, params string[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0) text.Append(',');
                string value = fields[i] ?? "";
                // Discovery text may be owner-supplied. Prevent spreadsheet formula
                // activation without changing stored identities or numeric models.
                int first = 0;
                while (first < value.Length && char.IsWhiteSpace(value[first])) first++;
                if (first < value.Length && "=+-@".IndexOf(value[first]) >= 0)
                    value = "'" + value;
                text.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
            }
            text.Append("\r\n");
        }
    }
}
