using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// Bounded, literal catalog search. No regular expressions, network access,
    /// locale-sensitive matching or numerical-unit inference is performed.
    /// Whitespace separates AND terms; quotes retain a multiword term.
    /// </summary>
    public sealed class LibrarySearchQuery
    {
        public const int MaximumLength = 200;
        public const int MaximumTerms = 24;
        private readonly ReadOnlyCollection<LibrarySearchTerm> _terms;
        public IReadOnlyList<LibrarySearchTerm> Terms => _terms;
        public string Text { get; }
        public bool IsEmpty => _terms.Count == 0;

        private LibrarySearchQuery(string text, List<LibrarySearchTerm> terms)
        {
            Text = text;
            _terms = terms.AsReadOnly();
        }

        public static LibrarySearchQuery Literal(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > MaximumLength)
                throw new ArgumentException("Search is limited to 200 characters.", nameof(text));
            var terms = new List<LibrarySearchTerm>();
            foreach(string word in text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                terms.Add(new LibrarySearchTerm("any", word, false));
            return new LibrarySearchQuery(text, terms);
        }

        public static LibrarySearchQuery Parse(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > MaximumLength)
                throw new ArgumentException("Search is limited to 200 characters.", nameof(text));
            var terms = new List<LibrarySearchTerm>();
            int position = 0;
            while (position < text.Length)
            {
                SkipSpace(text, ref position);
                if (position == text.Length) break;
                if (terms.Count == MaximumTerms)
                    throw new ArgumentException("Search is limited to 24 terms.", nameof(text));
                terms.Add(ReadTerm(text, ref position));
            }
            return new LibrarySearchQuery(text, terms);
        }

        public static bool TryParse(string text, out LibrarySearchQuery query, out string error)
        {
            try
            {
                query = Parse(text);
                error = null;
                return true;
            }
            catch (ArgumentException ex)
            {
                query = null;
                error = ex.Message;
                return false;
            }
        }

        private static LibrarySearchTerm ReadTerm(string text, ref int position)
        {
            bool exclude = text[position] == '-';
            if (exclude) position++;
            if (position == text.Length || char.IsWhiteSpace(text[position]))
                throw new ArgumentException("A minus sign must be followed by a search term.");
            string field = "any";
            int start = position;
            while (position < text.Length && !char.IsWhiteSpace(text[position])
                && text[position] != ':' && text[position] != '"')
                position++;
            if (position < text.Length && text[position] == ':')
            {
                field = text.Substring(start, position - start).ToLowerInvariant();
                if (!LibrarySearchTerm.IsField(field))
                    throw new ArgumentException("Unknown search field '" + field
                        + "'. Use name, id, package, category, manufacturer, number, evidence or pins.");
                position++;
            }
            else
            {
                position = start;
            }
            string value = ReadValue(text, ref position);
            if (value.Length == 0)
                throw new ArgumentException("A search field or quoted term cannot be empty.");
            return new LibrarySearchTerm(field, value, exclude);
        }

        private static string ReadValue(string text, ref int position)
        {
            if (position >= text.Length || char.IsWhiteSpace(text[position]))
                throw new ArgumentException("A field needs a value after its colon.");
            if (text[position] != '"')
            {
                int start = position;
                while (position < text.Length && !char.IsWhiteSpace(text[position]))
                {
                    if (text[position] == '"')
                        throw new ArgumentException("Start a quoted term with a quote; embedded quotes require a quoted value.");
                    position++;
                }
                return text.Substring(start, position - start);
            }
            position++;
            var result = new StringBuilder();
            while (position < text.Length)
            {
                char next = text[position++];
                if (next == '"')
                {
                    if (position < text.Length && !char.IsWhiteSpace(text[position]))
                        throw new ArgumentException("Separate quoted search terms with whitespace.");
                    return result.ToString();
                }
                if (next == '\\')
                {
                    if (position == text.Length)
                        throw new ArgumentException("An unfinished quoted escape is not a complete search term.");
                    char escaped = text[position++];
                    if (escaped != '\\' && escaped != '"')
                        throw new ArgumentException("Inside quotes only a backslash or quote can be escaped.");
                    result.Append(escaped);
                }
                else
                {
                    if (char.IsControl(next))
                        throw new ArgumentException("Quoted search terms cannot contain control characters.");
                    result.Append(next);
                }
            }
            throw new ArgumentException("Close the quoted search term before applying the search.");
        }

        private static void SkipSpace(string text, ref int position)
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
        }

        public bool Matches(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            foreach (var term in _terms)
            {
                bool found = Contains(Field(record, term.Field), term.Value);
                if (found == term.Exclude) return false;
            }
            return true;
        }

        public IReadOnlyList<string> Explain(SupportedLibraryRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            var lines = new List<string>();
            if (IsEmpty) lines.Add("Empty search includes every entry within the selected scope.");
            foreach (var term in _terms)
            {
                bool found = Contains(Field(record, term.Field), term.Value);
                bool accepted = found != term.Exclude;
                lines.Add((accepted ? "MATCH: " : "NO MATCH: ")
                    + (term.Exclude ? "exclude " : "require ") + term.Field + " contains '" + term.Value + "'");
            }
            return lines.AsReadOnly();
        }

        private static string Field(SupportedLibraryRecord record, string field)
        {
            switch (field)
            {
                case "name": return record.Name + " " + record.Template.Label;
                case "id": return record.Definition;
                case "package": return record.Package;
                case "category": return record.Category;
                case "manufacturer": return record.Manufacturer;
                case "number": return record.PartNumber;
                case "evidence": return record.Evidence;
                case "pins": return record.PinSearch;
                default: return record.SearchText;
            }
        }

        private static bool Contains(string text, string value)
        {
            return text != null && text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public string Describe()
        {
            if (IsEmpty) return "All entries in the selected scope; no text constraints.";
            var result = new StringBuilder();
            foreach (var term in _terms)
            {
                if (result.Length > 0) result.AppendLine();
                result.Append(term.Exclude ? "Exclude " : "Require ");
                result.Append(term.Field).Append(" containing ").Append(term.Value);
            }
            result.AppendLine();
            result.Append("All terms must agree. Matching is literal, case-insensitive and ordinal; no electrical equivalence is inferred.");
            return result.ToString();
        }
    }

    public sealed class LibrarySearchTerm
    {
        public string Field { get; }
        public string Value { get; }
        public bool Exclude { get; }

        internal LibrarySearchTerm(string field, string value, bool exclude)
        {
            Field = field;
            Value = value;
            Exclude = exclude;
        }

        internal static bool IsField(string field)
        {
            switch (field)
            {
                case "any":
                case "name":
                case "id":
                case "package":
                case "category":
                case "manufacturer":
                case "number":
                case "evidence":
                case "pins":
                    return true;
                default:
                    return false;
            }
        }
    }
}
