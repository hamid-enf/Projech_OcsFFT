using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Bounded review exports, separate from project serialization or a solver netlist.</summary>
    public static class CircuitReviewExport
    {
        public const int MaximumRows = 12000;
        public const int MaximumCharacters = 4194304;

        public static string Csv(CircuitReviewSnapshot snapshot, IEnumerable<CircuitReviewRow> rows)
        {
            var selected = Validate(snapshot, rows);
            var text = new StringBuilder();
            text.AppendLine("kind,severity,code,name,reference,family,state,net,component_id,pin_id,net_id,route_id,detail,remedy");
            foreach (var row in selected)
            {
                var target = row.Target;
                string[] cells =
                {
                    row.KindText,
                    row.SeverityText,
                    row.Code,
                    row.Name,
                    row.Reference,
                    row.Family,
                    row.State,
                    row.NetName,
                    target.Component?.Value ?? "",
                    target.Pin?.Value ?? "",
                    target.Net?.Value ?? "",
                    target.Route?.Value ?? "",
                    row.Detail,
                    row.Remedy
                };
                text.AppendLine(string.Join(",", cells.Select(Cell)));
                Budget(text);
            }
            return text.ToString();
        }

        public static string Report(CircuitReviewSnapshot snapshot, IEnumerable<CircuitReviewRow> rows,
            string filterDescription = "All review rows")
        {
            var selected = Validate(snapshot, rows);
            if (filterDescription == null || filterDescription.Length > 1000)
                throw new ArgumentException("A bounded description of the exported selection is required.");
            var text = new StringBuilder();
            text.AppendLine("Circuit Lab 3D · saved-document inspection");
            text.AppendLine(CircuitReviewSnapshot.Disclaimer);
            text.AppendLine(snapshot.Counts.Summary);
            text.AppendLine("Exported selection: " + filterDescription);
            text.AppendLine("Rows exported: " + selected.Length.ToString(CultureInfo.InvariantCulture)
                + " of " + snapshot.Rows.Count.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("A filtered report can omit findings. This export does not modify or replace the saved main project.");
            text.AppendLine();
            foreach (var row in selected)
            {
                text.AppendLine(row.KindText + " · " + row.Name + " · " + row.SeverityText);
                if (row.Reference.Length > 0)
                    text.AppendLine("Reference: " + row.Reference);
                text.AppendLine("State: " + row.State);
                text.AppendLine("Identity: " + row.Key);
                text.AppendLine(row.Detail);
                if (row.Remedy.Length > 0)
                    text.AppendLine("Suggested review: " + row.Remedy);
                if (row.Related.Count > 0)
                {
                    text.AppendLine("Related actual document objects:");
                    foreach (var target in row.Related)
                        text.AppendLine("  " + target.Label);
                }
                text.AppendLine();
                Budget(text);
            }
            return text.ToString();
        }

        public static string Detail(CircuitReviewSnapshot snapshot, CircuitReviewRow row)
        {
            if (snapshot == null || row == null)
                throw new ArgumentNullException(snapshot == null ? nameof(snapshot) : nameof(row));
            RequireMember(snapshot, row);
            var text = new StringBuilder();
            text.AppendLine(row.Name);
            text.AppendLine(row.KindText + " · " + row.State);
            text.AppendLine("Reference: " + row.Reference);
            text.AppendLine("Family: " + row.Family);
            text.AppendLine("Net: " + row.NetName);
            text.AppendLine();
            text.AppendLine(row.Detail);
            if (row.Remedy.Length > 0)
            {
                text.AppendLine();
                text.AppendLine("Review action (not an automatic edit):");
                text.AppendLine(row.Remedy);
            }
            text.AppendLine();
            text.AppendLine(CircuitReviewSnapshot.Disclaimer);
            Budget(text);
            return text.ToString();
        }

        public static string Cell(string value)
        {
            string text = value ?? "";
            if (text.Length > MaximumCharacters)
                throw new ArgumentException("A review cell exceeds the bounded export size.");
            // Spreadsheet apps may execute a quoted cell beginning with one of
            // these characters. CSV quoting alone does not neutralize formulas.
            string trimmed = text.TrimStart();
            if (trimmed.Length > 0 && (trimmed[0] == '=' || trimmed[0] == '+'
                || trimmed[0] == '-' || trimmed[0] == '@'))
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        private static CircuitReviewRow[] Validate(CircuitReviewSnapshot snapshot, IEnumerable<CircuitReviewRow> rows)
        {
            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));
            if (rows == null)
                throw new ArgumentNullException(nameof(rows));
            var selected = rows.Take(MaximumRows + 1).ToArray();
            if (selected.Length > MaximumRows)
                throw new ArgumentException("Review export exceeds 12000 rows; narrow the selection.");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in selected)
            {
                if (row == null)
                    throw new ArgumentException("A review export cannot contain empty rows.");
                RequireMember(snapshot, row);
                if (!keys.Add(row.Key))
                    throw new ArgumentException("A row may appear only once in a review export.");
            }
            return selected;
        }

        private static void RequireMember(CircuitReviewSnapshot snapshot, CircuitReviewRow row)
        {
            if (!ReferenceEquals(snapshot.Require(row.Key), row))
                throw new ArgumentException("Review rows must belong to this exact snapshot; reload stale selections.");
        }

        private static void Budget(StringBuilder text)
        {
            if (text.Length > MaximumCharacters)
                throw new ArgumentException("Review export exceeds four megacharacters; narrow the exported selection.");
        }
    }
}
