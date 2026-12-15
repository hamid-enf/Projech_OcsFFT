using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitReviewQueryTests
    {
        public static void Run()
        {
            BlankQueries();
            LiteralWords();
            QuotedPhrases();
            NegativeTerms();
            FieldTerms();
            TypedFilters();
            InvalidSyntax();
            Budgets();
            CultureIndependence();
            NullArguments();
            Ordering();
            SeverityOrdering();
            QueryDoesNotMutate();
        }

        private static IReadOnlyList<CircuitReviewRow> Rows()
        {
            return CircuitReviewFixture.Snapshot().Rows;
        }

        private static void BlankQueries()
        {
            var rows = Rows();
            foreach (string text in new[] { "", " ", "\t\r\n", null })
            {
                var query = new CircuitReviewQuery(text);
                SelfTestHost.Check(query.TermCount == 0, "blank query contains no synthetic search terms");
                SelfTestHost.Check(query.Apply(rows).Count == rows.Count, "blank query preserves all review rows");
                SelfTestHost.Check(query.Apply(rows).Select(row => row.Key).SequenceEqual(rows.Select(row => row.Key)),
                    "blank query preserves stable document ordering");
            }
        }

        private static void LiteralWords()
        {
            var rows = Rows();
            var query = new CircuitReviewQuery("R2");
            var result = query.Apply(rows);
            SelfTestHost.Check(result.Count > 0, "plain readable reference finds review rows");
            SelfTestHost.Check(result.All(row => row.SearchText.Contains("R2", StringComparison.OrdinalIgnoreCase)),
                "plain word is a literal case-insensitive substring match");
            var combined = new CircuitReviewQuery("R2 P").Apply(rows);
            SelfTestHost.Check(combined.All(row => row.SearchText.Contains("R2", StringComparison.OrdinalIgnoreCase)
                && row.SearchText.Contains("P", StringComparison.OrdinalIgnoreCase)), "all plain query words must match");
            SelfTestHost.Check(new CircuitReviewQuery("definitely-not-a-row").Apply(rows).Count == 0,
                "unmatched literal query never produces guessed recommendations");
            SelfTestHost.Check(new CircuitReviewQuery(".*").Apply(rows).Count == 0, "review search does not execute regex wildcards");
            SelfTestHost.Check(new CircuitReviewQuery("[A-Z]").Apply(rows).Count == 0, "review search treats regex classes literally");
            SelfTestHost.Check(new CircuitReviewQuery("R2").TermCount == 1, "one plain word has one bounded term");
            SelfTestHost.Check(new CircuitReviewQuery("R2 P").TermCount == 2, "two plain words remain distinct AND terms");
        }

        private static void QuotedPhrases()
        {
            var rows = Rows();
            var result = new CircuitReviewQuery("\"main net\"").Apply(rows);
            SelfTestHost.Check(result.Count > 0, "quoted phrase can find actual detail text");
            SelfTestHost.Check(result.All(row => row.SearchText.Contains("main net", StringComparison.OrdinalIgnoreCase)),
                "quoted phrase retains interior spaces as one literal match");
            SelfTestHost.Check(new CircuitReviewQuery("\"main net\"").TermCount == 1, "quoted phrase consumes one search term");
            var prefixed = new CircuitReviewQuery("state:\"Backed by common net\"").Apply(rows);
            SelfTestHost.Check(prefixed.Count == 1 && prefixed[0].Kind == CircuitReviewKind.Route,
                "quoted field phrase matches state rather than all descriptive detail");
            var multiple = new CircuitReviewQuery("\"main net\" \"graph\"").Apply(rows);
            SelfTestHost.Check(multiple.All(row => row.SearchText.Contains("main net", StringComparison.OrdinalIgnoreCase)
                && row.SearchText.Contains("graph", StringComparison.OrdinalIgnoreCase)), "multiple quoted phrases compose with AND");
        }

        private static void NegativeTerms()
        {
            var rows = Rows();
            var excluded = new CircuitReviewQuery("-R2").Apply(rows);
            SelfTestHost.Check(excluded.All(row => !row.SearchText.Contains("R2", StringComparison.OrdinalIgnoreCase)),
                "negative literal excludes every matching row");
            var filtered = new CircuitReviewQuery("kind:Terminal -ref:R2").Apply(rows);
            SelfTestHost.Check(filtered.Count == 2, "negative reference field leaves only other component terminal rows");
            SelfTestHost.Check(filtered.All(row => row.Reference == "R1"), "field exclusion does not depend on detail mentioning another component");
            var phrase = new CircuitReviewQuery("-state:\"Backed by common net\"").Apply(rows);
            SelfTestHost.Check(!phrase.Any(row => row.Kind == CircuitReviewKind.Route), "negative quoted field phrase excludes backed route row");
            var impossible = new CircuitReviewQuery("ref:R2 -ref:R2").Apply(rows);
            SelfTestHost.Check(impossible.Count == 0, "contradictory literal filters produce empty set without inventing an override");
        }

        private static void FieldTerms()
        {
            var rows = Rows();
            SelfTestHost.Check(new CircuitReviewQuery("kind:Component").Apply(rows).Count == 2, "kind field isolates component inventory");
            SelfTestHost.Check(new CircuitReviewQuery("kind:Terminal").Apply(rows).Count == 4, "kind field isolates exact terminal inventory");
            SelfTestHost.Check(new CircuitReviewQuery("kind:Net").Apply(rows).Count == 3, "kind field isolates actual main nets");
            SelfTestHost.Check(new CircuitReviewQuery("kind:Route").Apply(rows).Count == 1, "kind field isolates authored route inventory");
            SelfTestHost.Check(new CircuitReviewQuery("kind:Finding").Apply(rows).All(row => row.Kind == CircuitReviewKind.Finding),
                "kind finding field includes only actual review items");
            SelfTestHost.Check(new CircuitReviewQuery("ref:R2 kind:Terminal").Apply(rows).Count == 2, "ref field matches display reference exactly as literal substring");
            SelfTestHost.Check(new CircuitReviewQuery("name:P kind:Terminal").Apply(rows).Count == 2, "name field matches actual terminal name");
            var netInventory = new CircuitReviewQuery("family:\"Main graph net\" kind:Net").Apply(rows);
            SelfTestHost.Check(netInventory.Count == 3 && netInventory.All(row => row.Kind == CircuitReviewKind.Net),
                "family and kind fields select exactly the three actual main-net inventory rows");
            var netFamily = new CircuitReviewQuery("family:\"Main graph net\"").Apply(rows);
            var expectedNetFamily = rows.Where(row => row.Family.Contains("Main graph net", StringComparison.OrdinalIgnoreCase));
            SelfTestHost.Check(netFamily.Select(row => row.Key).SequenceEqual(expectedNetFamily.Select(row => row.Key)),
                "unscoped family search retains every matching inventory and finding row in document order");
            SelfTestHost.Check(netFamily.Any(row => row.Kind == CircuitReviewKind.Finding && row.Code == "empty-net")
                && netFamily.Any(row => row.Kind == CircuitReviewKind.Finding && row.Code == "singleton-net"),
                "net findings remain discoverable through their inherited subject family");
            SelfTestHost.Check(new CircuitReviewQuery("state:Unconnected kind:Terminal").Apply(rows).Count == 1, "state field distinguishes graph disconnection");
            SelfTestHost.Check(new CircuitReviewQuery("net:Signal kind:Terminal").Apply(rows).Count == 2, "net field matches saved human net label");
            SelfTestHost.Check(new CircuitReviewQuery("tag:disconnected kind:Terminal").Apply(rows).Count == 1, "tag field exposes explicit disconnected classification");
            SelfTestHost.Check(new CircuitReviewQuery("code:unconnected-terminal").Apply(rows).Count == 1, "code field finds stable review-item class");
            SelfTestHost.Check(new CircuitReviewQuery("severity:Attention").Apply(rows).All(row => row.Severity == CircuitReviewSeverity.Attention),
                "severity field searches actual classification rather than a word appearing in detail");
            SelfTestHost.Check(new CircuitReviewQuery("KIND:terminal REF:r2").Apply(rows).Count == 2, "field prefixes and values use case-insensitive discovery");
        }

        private static void TypedFilters()
        {
            var rows = Rows();
            foreach (var kind in Enum.GetValues<CircuitReviewKind>())
            {
                var query = new CircuitReviewQuery(kind: kind);
                SelfTestHost.Check(query.Apply(rows).Count == rows.Count(row => row.Kind == kind), "typed category filter preserves exact category count");
            }
            var findings = new CircuitReviewQuery(findingsOnly: true).Apply(rows);
            SelfTestHost.Check(findings.All(row => row.Kind == CircuitReviewKind.Finding), "findings-only checkbox cannot include ordinary inventory");
            var attention = new CircuitReviewQuery(attentionOnly: true).Apply(rows);
            SelfTestHost.Check(attention.Count > 0, "fixture has actual attention review items");
            SelfTestHost.Check(attention.All(row => row.Kind == CircuitReviewKind.Finding && row.Severity >= CircuitReviewSeverity.Attention),
                "attention checkbox is restricted to findings at declared severity");
            var minimum = new CircuitReviewQuery(minimumSeverity: CircuitReviewSeverity.Attention).Apply(rows);
            SelfTestHost.Check(minimum.All(row => row.Severity >= CircuitReviewSeverity.Attention), "minimum severity is an ordered typed filter");
            SelfTestHost.Check(new CircuitReviewQuery(kind: CircuitReviewKind.Component, findingsOnly: true).Apply(rows).Count == 0,
                "conflicting typed controls return empty set rather than silently ignoring a filter");
            SelfTestHost.Check(new CircuitReviewQuery("ref:R2", kind: CircuitReviewKind.Terminal).Apply(rows).Count == 2,
                "typed category and literal field query compose");
        }

        private static void InvalidSyntax()
        {
            string[] invalid =
            {
                "unknown:value",
                "file:/tmp/record",
                "kind:",
                "ref:",
                "-",
                "-kind:",
                "\"unclosed",
                "name:\"unclosed",
                "\"\"",
                "\"  \"",
                "ref:\"\"",
                "\"phrase\"tail",
                "name:\"phrase\"tail",
                "mid\"phrase\""
            };
            foreach (string text in invalid)
                SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewQuery(text), "ambiguous search syntax is actionable rather than silently altered: " + text);
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewQuery(kind: (CircuitReviewKind)1000), "unknown category enum refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewQuery(minimumSeverity: (CircuitReviewSeverity)1000),
                "unknown severity enum refused");
        }

        private static void Budgets()
        {
            SelfTestHost.Check(new CircuitReviewQuery(new string('x', 400)).TermCount == 1, "exact search character budget accepted");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewQuery(new string('x', 401)), "overlong review search refused");
            string terms = string.Join(" ", Enumerable.Repeat("x", 24));
            SelfTestHost.Check(new CircuitReviewQuery(terms).TermCount == 24, "exact literal-term budget accepted");
            SelfTestHost.CheckThrows<ArgumentException>(() => new CircuitReviewQuery(terms + " x"), "term budget bounds parser work");
            string phrase = "\"" + string.Join(" ", Enumerable.Repeat("x", 25)) + "\"";
            SelfTestHost.Check(new CircuitReviewQuery(phrase).TermCount == 1, "spaces inside one bounded phrase do not inflate term count");
        }

        private static void CultureIndependence()
        {
            var rows = Rows();
            var previous = CultureInfo.CurrentCulture;
            try
            {
                var expected = new CircuitReviewQuery("KIND:terminal").Apply(rows).Select(row => row.Key).ToArray();
                foreach (string culture in new[] { "tr-TR", "sv-SE", "en-US" })
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                    var actual = new CircuitReviewQuery("KIND:terminal").Apply(rows).Select(row => row.Key).ToArray();
                    SelfTestHost.Check(actual.SequenceEqual(expected), "query field matching is ordinal across current cultures");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        private static void NullArguments()
        {
            var query = new CircuitReviewQuery();
            SelfTestHost.CheckThrows<ArgumentNullException>(() => query.Matches(null), "query cannot interpret null row as a match");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => query.Apply(null), "query requires actual row inventory");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => CircuitReviewOrdering.Sort(null, CircuitReviewSort.Name), "ordering requires row inventory");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewOrdering.Sort(new CircuitReviewRow[] { null }, CircuitReviewSort.Name),
                "ordering rejects null row inventory");
            SelfTestHost.CheckThrows<ArgumentException>(() => CircuitReviewOrdering.Sort(Rows(), (CircuitReviewSort)1000), "ordering refuses unknown sort enum");
        }

        private static void Ordering()
        {
            var rows = Rows();
            var original = rows.Select(row => row.Key).ToArray();
            foreach (var sort in Enum.GetValues<CircuitReviewSort>())
            {
                var sorted = CircuitReviewOrdering.Sort(rows, sort);
                SelfTestHost.Check(sorted.Count == rows.Count, "ordering retains exact selected inventory size");
                SelfTestHost.Check(sorted.Select(row => row.Key).OrderBy(key => key, StringComparer.Ordinal)
                    .SequenceEqual(original.OrderBy(key => key, StringComparer.Ordinal)), "ordering cannot drop or invent review rows");
                SelfTestHost.Check(rows.Select(row => row.Key).SequenceEqual(original), "ordering never mutates immutable source inventory");
            }
            SelfTestHost.Check(CircuitReviewOrdering.Sort(rows, CircuitReviewSort.DocumentOrder).Select(row => row.Key).SequenceEqual(original),
                "document order preserves supplied inventory order");
            SelfTestHost.Check(CircuitReviewOrdering.Sort(rows, CircuitReviewSort.DocumentOrder, true).Select(row => row.Key).SequenceEqual(original.Reverse()),
                "descending document order is explicit reverse of supplied inventory");
            var names = CircuitReviewOrdering.Sort(rows, CircuitReviewSort.Name);
            SelfTestHost.Check(names.Select(row => row.Name).SequenceEqual(rows.OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).Select(row => row.Name)),
                "name ordering uses ordinal human-readable labels");
        }

        private static void SeverityOrdering()
        {
            var rows = Rows();
            var sorted = CircuitReviewOrdering.Sort(rows, CircuitReviewSort.Severity, true);
            for (int i = 1; i < sorted.Count; i++)
                SelfTestHost.Check(sorted[i - 1].Severity >= sorted[i].Severity, "descending severity brings higher review classifications first");
            var reversedInput = rows.Reverse().ToArray();
            var a = CircuitReviewOrdering.Sort(rows, CircuitReviewSort.Reference);
            var b = CircuitReviewOrdering.Sort(reversedInput, CircuitReviewSort.Reference);
            SelfTestHost.Check(a.Select(row => row.Key).SequenceEqual(b.Select(row => row.Key)), "equal labels use stable keys to break ordering ties");
        }

        private static void QueryDoesNotMutate()
        {
            var project = CircuitReviewFixture.Create(route: true);
            string before = project.ToJson();
            var snapshot = CircuitReviewSnapshot.Inspect(project);
            foreach (string text in new[] { "", "R1", "kind:Terminal", "-net:Signal", "tag:singleton", "code:empty-net" })
            {
                var query = new CircuitReviewQuery(text);
                var selected = query.Apply(snapshot.Rows);
                CircuitReviewOrdering.Sort(selected, CircuitReviewSort.Name);
                CircuitReviewFixture.CheckSourceUnchanged(project, before, "literal filter and view ordering");
            }
        }
    }
}
