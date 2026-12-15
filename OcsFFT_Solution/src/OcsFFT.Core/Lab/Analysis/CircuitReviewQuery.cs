using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Bounded literal search; no regex, script, file access or label-to-ID interpretation.</summary>
    public sealed class CircuitReviewQuery
    {
        private sealed class Term
        {
            internal string Field;
            internal string Text;
            internal bool Exclude;
        }

        public const int MaximumLength = 400;
        public const int MaximumTerms = 24;
        public const string Help = "Plain words match together. Quote a phrase. Prefix a word with - to exclude it. "
            + "Optional fields: kind:, severity:, ref:, name:, family:, state:, net:, tag:, code:. Search is literal and case-insensitive.";
        private readonly Term[] _terms;
        public string Text { get; }
        public int TermCount => _terms.Length;
        public CircuitReviewKind? Kind { get; }
        public CircuitReviewSeverity? MinimumSeverity { get; }
        public bool FindingsOnly { get; }
        public bool AttentionOnly { get; }

        public CircuitReviewQuery(string text = "", CircuitReviewKind? kind = null,
            CircuitReviewSeverity? minimumSeverity = null, bool findingsOnly = false, bool attentionOnly = false)
        {
            Text = text ?? "";
            if (Text.Length > MaximumLength)
                throw new ArgumentException("Review search is limited to 400 characters.");
            if (kind.HasValue && !Enum.IsDefined(kind.Value))
                throw new ArgumentException("Choose a known inventory kind.");
            if (minimumSeverity.HasValue && !Enum.IsDefined(minimumSeverity.Value))
                throw new ArgumentException("Choose a known review severity.");
            Kind = kind;
            MinimumSeverity = minimumSeverity;
            FindingsOnly = findingsOnly;
            AttentionOnly = attentionOnly;
            _terms = Parse(Text).ToArray();
        }

        public bool Matches(CircuitReviewRow row)
        {
            if (row == null)
                throw new ArgumentNullException(nameof(row));
            if (Kind.HasValue && row.Kind != Kind.Value)
                return false;
            if (FindingsOnly && row.Kind != CircuitReviewKind.Finding)
                return false;
            if (MinimumSeverity.HasValue && row.Severity < MinimumSeverity.Value)
                return false;
            if (AttentionOnly && (row.Kind != CircuitReviewKind.Finding || row.Severity < CircuitReviewSeverity.Attention))
                return false;
            foreach (var term in _terms)
            {
                bool match = Match(row, term);
                if (term.Exclude ? match : !match)
                    return false;
            }
            return true;
        }

        public IReadOnlyList<CircuitReviewRow> Apply(IEnumerable<CircuitReviewRow> rows)
        {
            if (rows == null)
                throw new ArgumentNullException(nameof(rows));
            return Array.AsReadOnly(rows.Where(Matches).ToArray());
        }

        private static bool Match(CircuitReviewRow row, Term term)
        {
            string text = term.Field switch
            {
                "kind" => row.KindText,
                "severity" => row.SeverityText,
                "ref" => row.Reference,
                "name" => row.Name,
                "family" => row.Family,
                "state" => row.State,
                "net" => row.NetName,
                "code" => row.Code,
                "tag" => string.Join(" ", row.Tags),
                _ => row.SearchText
            };
            return text.IndexOf(term.Text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static IEnumerable<Term> Parse(string text)
        {
            int cursor = 0;
            int count = 0;
            while (cursor < text.Length)
            {
                while (cursor < text.Length && char.IsWhiteSpace(text[cursor]))
                    cursor++;
                if (cursor == text.Length)
                    yield break;
                if (++count > MaximumTerms)
                    throw new ArgumentException("Review search accepts at most 24 terms.");
                bool exclude = text[cursor] == '-';
                if (exclude)
                    cursor++;
                string field = "";
                int start = cursor;
                while (cursor < text.Length && char.IsAsciiLetter(text[cursor]))
                    cursor++;
                if (cursor < text.Length && text[cursor] == ':' && cursor > start)
                {
                    field = text.Substring(start, cursor - start).ToLowerInvariant();
                    if (!Known(field))
                        throw new ArgumentException("Unknown review-search field " + field + ". " + Help);
                    cursor++;
                }
                else
                {
                    cursor = start;
                }
                var value = new StringBuilder();
                if (cursor < text.Length && text[cursor] == '"')
                {
                    cursor++;
                    bool closed = false;
                    while (cursor < text.Length)
                    {
                        char current = text[cursor++];
                        if (current == '"')
                        {
                            closed = true;
                            break;
                        }
                        value.Append(current);
                    }
                    if (!closed)
                        throw new ArgumentException("Close the quoted review-search phrase.");
                    if (cursor < text.Length && !char.IsWhiteSpace(text[cursor]))
                        throw new ArgumentException("Separate search terms with a space after a quoted phrase.");
                }
                else
                {
                    while (cursor < text.Length && !char.IsWhiteSpace(text[cursor]))
                    {
                        if (text[cursor] == '"')
                            throw new ArgumentException("Put a quote at the start of a whole phrase, optionally after a field prefix.");
                        value.Append(text[cursor++]);
                    }
                }
                if (value.Length == 0 || string.IsNullOrWhiteSpace(value.ToString()))
                    throw new ArgumentException("A search prefix needs a nonempty literal word or quoted phrase.");
                yield return new Term { Field = field, Text = value.ToString(), Exclude = exclude };
            }
        }

        private static bool Known(string field)
        {
            return field == "kind" || field == "severity" || field == "ref" || field == "name"
                || field == "family" || field == "state" || field == "net" || field == "tag" || field == "code";
        }
    }

    public enum CircuitReviewSort
    {
        DocumentOrder,
        Name,
        Reference,
        Severity,
        Net
    }

    public static class CircuitReviewOrdering
    {
        public static IReadOnlyList<CircuitReviewRow> Sort(IEnumerable<CircuitReviewRow> rows,
            CircuitReviewSort sort, bool descending = false)
        {
            if (rows == null)
                throw new ArgumentNullException(nameof(rows));
            if (!Enum.IsDefined(sort))
                throw new ArgumentException("Choose an existing review order.");
            var list = rows.ToArray();
            if (list.Any(row => row == null))
                throw new ArgumentException("A review order cannot contain null rows.");
            if (sort == CircuitReviewSort.DocumentOrder)
                return Array.AsReadOnly(descending ? list.Reverse().ToArray() : list);
            Func<CircuitReviewRow, string> selector = sort switch
            {
                CircuitReviewSort.Reference => row => row.Reference,
                CircuitReviewSort.Net => row => row.NetName,
                CircuitReviewSort.Severity => row => ((int)row.Severity).ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => row => row.Name
            };
            var ordered = descending
                ? list.OrderByDescending(selector, StringComparer.OrdinalIgnoreCase)
                : list.OrderBy(selector, StringComparer.OrdinalIgnoreCase);
            return Array.AsReadOnly(ordered.ThenBy(row => row.Key, StringComparer.Ordinal).ToArray());
        }
    }
}
