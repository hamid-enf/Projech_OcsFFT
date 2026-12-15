using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitReviewExportTests
    {
        public static void Run()
        {
            Cells();
            FormulaSafety();
            CsvInventory();
            FilteredCsv();
            ReportScope();
            Detail();
            EmptySelection();
            Membership();
            DuplicateRows();
            InvalidArguments();
            Budgets();
            IdentityColumns();
            ExportDoesNotMutate();
        }

        private static void Cells()
        {
            SelfTestHost.Check(CircuitReviewExport.Cell(null) == "\"\"", "null export cell is an empty quoted literal");
            SelfTestHost.Check(CircuitReviewExport.Cell("") == "\"\"", "empty export cell is quoted deterministically");
            SelfTestHost.Check(CircuitReviewExport.Cell("plain") == "\"plain\"", "plain export text remains literal");
            SelfTestHost.Check(CircuitReviewExport.Cell("a,b") == "\"a,b\"", "commas cannot split a quoted cell");
            SelfTestHost.Check(CircuitReviewExport.Cell("a\"b") == "\"a\"\"b\"", "embedded quote is escaped by CSV doubling");
            SelfTestHost.Check(CircuitReviewExport.Cell("a\nb") == "\"a\nb\"", "multiline detail remains one quoted cell");
            SelfTestHost.Check(CircuitReviewExport.Cell("a\r\nb") == "\"a\r\nb\"", "CRLF detail text is retained inside quoted cell");
            SelfTestHost.Check(CircuitReviewExport.Cell("Ω µ IN+") == "\"Ω µ IN+\"", "dimensional and terminal Unicode labels survive export");
        }

        private static void FormulaSafety()
        {
            foreach (string text in new[] { "=1+1", "+1", "-1", "@SUM(1)", " =HYPERLINK(\"x\")", "\t=1", "\r\n+1" })
            {
                string cell = CircuitReviewExport.Cell(text);
                SelfTestHost.Check(cell.StartsWith("\"'", StringComparison.Ordinal), "formula-leading saved label gets spreadsheet-safe literal prefix");
                SelfTestHost.Check(cell.EndsWith("\"", StringComparison.Ordinal), "neutralized cell remains valid quoted CSV field");
            }
            foreach (string text in new[] { "Signal", "IN+", "node-return", "R1", "already = text", "'literal" })
            {
                SelfTestHost.Check(CircuitReviewExport.Cell(text) == "\"" + text + "\"",
                    "ordinary embedded arithmetic-like characters do not alter saved human labels");
            }
        }

        private static void CsvInventory()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            string csv = CircuitReviewExport.Csv(snapshot, snapshot.Rows);
            SelfTestHost.Check(csv.StartsWith("kind,severity,code,name,reference,family,state,net,component_id,pin_id,net_id,route_id,detail,remedy",
                StringComparison.Ordinal), "CSV states actual review schema rather than pretending to be solver netlist");
            SelfTestHost.Check(csv.Contains("\"Component\"", StringComparison.Ordinal), "CSV includes selected component inventory");
            SelfTestHost.Check(csv.Contains("\"Terminal\"", StringComparison.Ordinal), "CSV includes selected terminal inventory");
            SelfTestHost.Check(csv.Contains("\"Net\"", StringComparison.Ordinal), "CSV includes selected graph nets");
            SelfTestHost.Check(csv.Contains("\"Route\"", StringComparison.Ordinal), "CSV includes authored routes");
            SelfTestHost.Check(csv.Contains("\"Finding\"", StringComparison.Ordinal), "CSV includes selected review findings");
            SelfTestHost.Check(csv.Contains("not a solved result", StringComparison.Ordinal), "CSV retains initial-value qualification inside detail");
        }

        private static void FilteredCsv()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var selected = new CircuitReviewQuery(kind: CircuitReviewKind.Terminal).Apply(snapshot.Rows);
            string csv = CircuitReviewExport.Csv(snapshot, selected);
            SelfTestHost.Check(csv.Contains("\"Terminal\"", StringComparison.Ordinal), "filtered CSV includes chosen category");
            SelfTestHost.Check(!csv.Contains("\"Component\",", StringComparison.Ordinal), "filtered CSV does not silently export omitted inventory categories");
            var one = snapshot.Component(CircuitReviewFixture.First);
            var single = CircuitReviewExport.Csv(snapshot, new[] { one });
            SelfTestHost.Check(single.Contains(CircuitReviewFixture.First.Value, StringComparison.Ordinal), "single-row export retains selected typed component identity");
            SelfTestHost.Check(!single.Contains("\"Finding\",", StringComparison.Ordinal), "single inventory export does not claim all findings were included");
        }

        private static void ReportScope()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var selected = new CircuitReviewQuery(kind: CircuitReviewKind.Net).Apply(snapshot.Rows);
            string report = CircuitReviewExport.Report(snapshot, selected, "Only named nets");
            SelfTestHost.Check(report.Contains("Exported selection: Only named nets", StringComparison.Ordinal), "text report states explicit filtered selection");
            SelfTestHost.Check(report.Contains("Rows exported: 3 of " + snapshot.Rows.Count, StringComparison.Ordinal), "text report states filtered and full inventory counts");
            SelfTestHost.Check(report.Contains("A filtered report can omit findings", StringComparison.Ordinal), "filtered report cannot masquerade as whole-document pass report");
            SelfTestHost.Check(report.Contains(CircuitReviewSnapshot.Disclaimer, StringComparison.Ordinal), "report always retains no-runtime-acceptance disclaimer");
            SelfTestHost.Check(report.Contains("not modify or replace", StringComparison.Ordinal), "review export is distinguished from owner project serialization");
        }

        private static void Detail()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var row = snapshot.Component(CircuitReviewFixture.First);
            string detail = CircuitReviewExport.Detail(snapshot, row);
            SelfTestHost.Check(detail.StartsWith(row.Name, StringComparison.Ordinal), "detail export starts with selected human object name");
            SelfTestHost.Check(detail.Contains("Reference: R2", StringComparison.Ordinal), "detail export includes saved reference");
            SelfTestHost.Check(detail.Contains("Family: " + row.Family, StringComparison.Ordinal), "detail export retains row family");
            SelfTestHost.Check(detail.Contains(row.Detail, StringComparison.Ordinal), "detail export retains complete original inspection detail");
            var finding = CircuitReviewFixture.Finding(snapshot, "unconnected-terminal");
            string message = CircuitReviewExport.Detail(snapshot, finding);
            SelfTestHost.Check(message.Contains("Review action (not an automatic edit)", StringComparison.Ordinal), "finding remedy is explicitly not an applied repair");
            SelfTestHost.Check(message.Contains(finding.Remedy, StringComparison.Ordinal), "finding export retains actionable remedy");
        }

        private static void EmptySelection()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            string csv = CircuitReviewExport.Csv(snapshot, Array.Empty<CircuitReviewRow>());
            SelfTestHost.Check(csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 1, "empty CSV selection exports header, not invented rows");
            string report = CircuitReviewExport.Report(snapshot, Array.Empty<CircuitReviewRow>(), "No matching rows");
            SelfTestHost.Check(report.Contains("Rows exported: 0 of " + snapshot.Rows.Count, StringComparison.Ordinal), "empty filtered report states zero selected rows honestly");
            SelfTestHost.Check(!report.Contains("passed", StringComparison.OrdinalIgnoreCase), "empty filter is not promoted into pass evidence");
        }

        private static void Membership()
        {
            var first = CircuitReviewFixture.Snapshot();
            var second = CircuitReviewFixture.Snapshot();
            var stale = second.Component(CircuitReviewFixture.First);
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Csv(first, new[] { stale }),
                "same stable key from another snapshot cannot be exported as current row");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Report(first, new[] { stale }),
                "text report rejects mixed snapshot membership");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Detail(first, stale),
                "detail export rejects stale row from another snapshot");
            SelfTestHost.Check(CircuitReviewExport.Csv(first, new[] { first.Component(CircuitReviewFixture.First) }).Length > 0,
                "current immutable row remains exportable after rejecting stale selection");
        }

        private static void DuplicateRows()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var row = snapshot.Rows[0];
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Csv(snapshot, new[] { row, row }),
                "duplicate CSV rows cannot inflate inspection inventory");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Report(snapshot, new[] { row, row }),
                "duplicate report rows refused rather than silently counted twice");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Csv(snapshot, new CircuitReviewRow[] { null }),
                "empty row cannot become fabricated export record");
        }

        private static void InvalidArguments()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var row = snapshot.Rows[0];
            SelfTestHost.CheckThrows<ArgumentNullException>(() => CircuitReviewExport.Csv(null, new[] { row }), "CSV needs exact source snapshot");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => CircuitReviewExport.Csv(snapshot, null), "CSV needs explicit selected inventory");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => CircuitReviewExport.Report(null, new[] { row }), "text report needs source snapshot");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => CircuitReviewExport.Detail(null, row), "detail needs source snapshot");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => CircuitReviewExport.Detail(snapshot, null), "detail needs selected row");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Report(snapshot, new[] { row }, null), "text report needs bounded selection description");
        }

        private static void Budgets()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var row = snapshot.Rows[0];
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Csv(snapshot,
                Enumerable.Repeat(row, CircuitReviewExport.MaximumRows + 1)), "export input enumeration is bounded before writing rows");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Report(snapshot,
                new[] { row }, new string('x', 1001)), "selection description budget enforced");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewExport.Cell(new string('x', CircuitReviewExport.MaximumCharacters + 1)),
                "individual CSV cell cannot bypass output text memory budget");
        }

        private static void IdentityColumns()
        {
            var snapshot = CircuitReviewFixture.Snapshot();
            var pin = CircuitReviewFixture.Pin(CircuitReviewFixture.First, "P");
            string csv = CircuitReviewExport.Csv(snapshot, new[] { snapshot.Terminal(pin) });
            SelfTestHost.Check(csv.Contains(CircuitReviewExport.Cell(pin.Value), StringComparison.Ordinal), "terminal CSV carries reversible actual encoded identity");
            SelfTestHost.Check(csv.Contains(CircuitReviewExport.Cell(CircuitReviewFixture.First.Value), StringComparison.Ordinal), "terminal CSV carries independent owner identity column");
            SelfTestHost.Check(csv.Contains(CircuitReviewExport.Cell(CircuitReviewFixture.Signal.Value), StringComparison.Ordinal), "terminal CSV carries actual connected net identity");
            var route = CircuitReviewExport.Csv(snapshot, new[] { snapshot.Route(CircuitReviewFixture.Route) });
            SelfTestHost.Check(route.Contains(CircuitReviewExport.Cell(CircuitReviewFixture.Route.Value), StringComparison.Ordinal), "route CSV carries actual authored route identity");
        }

        private static void ExportDoesNotMutate()
        {
            var project = CircuitReviewFixture.Create(route: true);
            string before = project.ToJson();
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            CircuitReviewExport.Csv(snapshot, snapshot.Rows);
            CircuitReviewExport.Report(snapshot, snapshot.Rows);
            foreach (var row in snapshot.Rows)
                CircuitReviewExport.Detail(snapshot, row);
            CircuitReviewFixture.CheckSourceUnchanged(project, before, "CSV, text and detail export");
        }
    }
}
