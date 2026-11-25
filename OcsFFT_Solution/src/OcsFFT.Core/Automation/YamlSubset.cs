// =====================================================================
// ENF OcsFFT — Core / Automation / YamlSubset.cs
// ---------------------------------------------------------------------------
// R120 (Epoch 3.2): the parser behind YAML test sequences. AN HONEST,
// DOCUMENTED SUBSET — never a silent misparse:
//
//   * block mappings by indentation (SPACES ONLY — a tab in the
//     indentation is a plain-language error);
//   * block lists with "- " items (the item may continue as a mapping
//     on the same line: "- measure: {…}" or "- acquire:" + deeper block);
//   * flow forms: [a, b, c] lists and {k: v, k2: v2} mappings;
//   * scalars: invariant numbers (1, -2.5, 3e4), true/false, strings;
//   * comments: '#' to end of line; blank lines ignored;
//   * duplicate keys in one mapping are an error; inconsistent
//     indentation is an error; a head line that is neither "- item"
//     nor "key: value" is refused with its line number (catch #26 —
//     loading a non-YAML file must be a plain-language refusal, never
//     a framework ArgumentOutOfRangeException); anything else is
//     refused loudly.
//
// NOT supported (v1, by design — use JSON for rich data): anchors,
// multi-line strings, quoted strings, tags, flow nesting inside flow
// scalars beyond one level.
//
// The result tree: Dictionary<string,object> / List<object> / string /
// bool / YamlScalar (R79: a numeric token keeps BOTH its source text
// and its number — "007" is Text "007", Number 7; the text consumers
// read Text, the numeric ones read Number). Every error carries the
// line number.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Automation
{
    public static class YamlSubset
    {
        private sealed class SourceLine
        {
            public int Number;
            public int Indent;
            public string Text;
        }

        private sealed class ParseCursor
        {
            public List<SourceLine> Lines;
            public int Pos;
            public int Depth;   // R95 (S17a2-07): the block-nesting counter (the cap's own ledger)
        }

        /// <summary>R95 (S17a2-07, his catch): the nesting cap — the
        /// block recursion (ParseBlock -> ParseMapping -> ParseBlock,
        /// one line per level) and the flow recursion
        /// (ParseFlowOrScalar -> ParseFlowMap -> ParseFlowOrScalar,
        /// `a: {{{...}}}` on ONE line) both recursed without bound: a
        /// hostile or corrupt file with a few thousand levels killed
        /// the process with an UNCATCHABLE StackOverflow. 64 sits an
        /// order of magnitude above any honest sequence shape (a real
        /// step nests ~4 levels); both paths refuse by name before
        /// the stack grows.</summary>
        public const int MaxNestingDepth = 64;

        /// <summary>Parse a document. Throws ArgumentException with a
        /// plain-language message (and the line number) on anything the
        /// subset does not define.</summary>
        public static object Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            ParseCursor cursor = new ParseCursor { Lines = Scan(text) };
            if (cursor.Lines.Count == 0)
            {
                throw new ArgumentException("The document is empty (after comments).");
            }
            object result = ParseBlock(cursor, cursor.Lines[0].Indent);
            if (cursor.Pos < cursor.Lines.Count)
            {
                SourceLine stray = cursor.Lines[cursor.Pos];
                throw new ArgumentException("Line " + stray.Number
                    + ": inconsistent indentation ('" + stray.Text + "' does not close any open block).");
            }
            return result;
        }

        // ------------------------------------------------------------------
        // scanning
        // ------------------------------------------------------------------
        private static List<SourceLine> Scan(string text)
        {
            var lines = new List<SourceLine>();
            string[] raw = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int number = 1; number <= raw.Length; number++)
            {
                string source = raw[number - 1];
                int indent = 0;
                while (indent < source.Length && source[indent] == ' ') indent++;
                if (indent < source.Length && source[indent] == '\t')
                {
                    throw new ArgumentException("Line " + number
                        + ": tabs are not allowed for indentation (spaces only).");
                }
                string content = source.Substring(indent);
                // R79 (S17a2-01, his V2 audit): '#' starts a comment
                // only when preceded by whitespace (or at the line's
                // start) — the YAML rule. The old cut at the FIRST '#'
                // anywhere amputated the value: "LED#1 on" became "LED"
                // (an incomplete command on the wire), "AT#SGACT=1,1"
                // became "AT", "contains: ID#42" became the LOOSER
                // pattern "ID" (a false PASS) — all silent.
                int comment = -1;
                for (int i = 0; i < content.Length; i++)
                {
                    if (content[i] == '#'
                        && (i == 0 || content[i - 1] == ' '))
                    {
                        comment = i;
                        break;
                    }
                }
                if (comment >= 0) content = content.Substring(0, comment);
                content = content.Trim();
                if (content.Length == 0) continue;
                lines.Add(new SourceLine { Number = number, Indent = indent, Text = content });
            }
            return lines;
        }

        // ------------------------------------------------------------------
        // block parsing
        // ------------------------------------------------------------------
        private static object ParseBlock(ParseCursor cursor, int indent)
        {
            // R95 (S17a2-07): THE BLOCK GATE — every recursive block path
            // passes through this hub, so one counter caps them all; the
            // refusal is a catchable, named ArgumentException (with the
            // offending line), never the uncatchable StackOverflow.
            if (cursor.Depth >= MaxNestingDepth)
            {
                throw new ArgumentException("Line " + cursor.Lines[cursor.Pos].Number
                    + ": nesting deeper than " + MaxNestingDepth
                    + " levels — the document is hostile or corrupt.");
            }
            cursor.Depth++;
            try
            {
                return ParseBlockCore(cursor, indent);
            }
            finally
            {
                cursor.Depth--;
            }
        }

        private static object ParseBlockCore(ParseCursor cursor, int indent)
        {
            SourceLine head = cursor.Lines[cursor.Pos];
            if (head.Text.StartsWith("- ", StringComparison.Ordinal)
                || head.Text == "-")
            {
                return ParseList(cursor, indent);   // ParseList consumes its own items
            }
            // Catch #26: a head line that is neither a list item nor a
            // 'key: value' entry must be refused HERE, plain-language —
            // ParseMapping's Substring(0, colon) with colon == -1 used to
            // die as ArgumentOutOfRangeException ("Parameter name: length")
            // when a non-YAML file (e.g. a saved HTML report) was loaded.
            if (!IsMappingEntry(head.Text))
            {
                throw new ArgumentException("Line " + head.Number
                    + ": not a mapping entry (expected 'key: value' or '- item') — got '"
                    + head.Text + "'.");
            }
            // Catch #24: the head line becomes firstEntry — the cursor MUST
            // advance past it, or the mapping's while-loop re-consumes it
            // and every multi-line mapping dies as a duplicate key.
            cursor.Pos++;
            return ParseMapping(cursor, indent, head.Text);
        }

        private static List<object> ParseList(ParseCursor cursor, int indent)
        {
            var items = new List<object>();
            while (cursor.Pos < cursor.Lines.Count)
            {
                SourceLine line = cursor.Lines[cursor.Pos];
                if (line.Indent < indent) break;
                if (line.Indent > indent)
                {
                    throw new ArgumentException("Line " + line.Number
                        + ": inconsistent indentation in a list item.");
                }
                if (!(line.Text.StartsWith("- ", StringComparison.Ordinal) || line.Text == "-"))
                {
                    throw new ArgumentException("Line " + line.Number
                        + ": expected a list item ('- ') at this indentation, got '" + line.Text + "'.");
                }
                cursor.Pos++;
                string rest = line.Text == "-" ? "" : line.Text.Substring(2).Trim();
                if (rest.Length == 0)
                {
                    // "- " alone: the item is the deeper block that follows.
                    items.Add(ParseChildBlock(cursor, indent));
                }
                else if (rest.StartsWith("{", StringComparison.Ordinal)
                    || rest.StartsWith("[", StringComparison.Ordinal))
                {
                    // A flow form ("- {start: …}") — checked BEFORE the
                    // mapping-entry test: a '{' also contains colons.
                    // R98c (the compile shadow): the flow chain STARTS here
                    // — depth 0, the same fresh start as the mapping-value
                    // site (the R95 signature change missed this call).
                    items.Add(ParseFlowOrScalar(rest, line.Number, 0));
                }
                else if (IsMappingEntry(rest))
                {
                    items.Add(ParseMapping(cursor, indent + 2, rest));
                }
                else
                {
                    // R98c (the compile shadow): the plain-scalar list item
                    // rides the same fresh-start depth 0.
                    items.Add(ParseFlowOrScalar(rest, line.Number, 0));
                }
            }
            return items;
        }

        private static Dictionary<string, object> ParseMapping(ParseCursor cursor, int indent,
            string firstEntry)
        {
            var map = new Dictionary<string, object>();
            int? childIndent = null;
            Action<string> consume = delegate(string entry)
            {
                int colon = entry.IndexOf(':');
                if (colon <= 0)
                {
                    // backstop (catch #26): unreachable while every caller
                    // validates entries — but the failure stays plain-language
                    throw new ArgumentException("not a mapping entry (expected 'key: value') — got '"
                        + entry + "'.");
                }
                string key = entry.Substring(0, colon).Trim();
                string rawValue = entry.Substring(colon + 1).Trim();
                if (map.ContainsKey(key))
                {
                    throw new ArgumentException("Duplicate key '" + key + "'.");
                }
                if (rawValue.Length == 0)
                {
                    // value is the deeper block that follows (or null).
                    if (cursor.Pos < cursor.Lines.Count && cursor.Lines[cursor.Pos].Indent > indent)
                    {
                        int thisChild = cursor.Lines[cursor.Pos].Indent;
                        if (childIndent.HasValue && childIndent.Value != thisChild)
                        {
                            throw new ArgumentException("Line " + cursor.Lines[cursor.Pos].Number
                                + ": inconsistent indentation (siblings must align).");
                        }
                        childIndent = thisChild;
                        map[key] = ParseBlock(cursor, thisChild);
                    }
                    else
                    {
                        map[key] = null;
                    }
                }
                else
                {
                    map[key] = ParseFlowOrScalar(rawValue, 0, 0);
                }
            };

            consume(firstEntry);
            while (cursor.Pos < cursor.Lines.Count)
            {
                SourceLine line = cursor.Lines[cursor.Pos];
                if (line.Indent < indent) break;
                if (line.Indent > indent)
                {
                    throw new ArgumentException("Line " + line.Number
                        + ": unexpected indentation under '" + line.Text + "'.");
                }
                if (line.Text.StartsWith("- ", StringComparison.Ordinal) || line.Text == "-")
                {
                    break;   // a sibling list at the same indent ends this mapping
                }
                if (!IsMappingEntry(line.Text))
                {
                    throw new ArgumentException("Line " + line.Number
                        + ": expected 'key: value', got '" + line.Text + "'.");
                }
                cursor.Pos++;
                consume(line.Text);
            }
            return map;
        }

        /// <summary>The block belonging to a bare "-" / "key:" — must be
        /// deeper than the parent.</summary>
        private static object ParseChildBlock(ParseCursor cursor, int parentIndent)
        {
            if (cursor.Pos >= cursor.Lines.Count || cursor.Lines[cursor.Pos].Indent <= parentIndent)
            {
                throw new ArgumentException("Line " + (cursor.Pos < cursor.Lines.Count
                        ? cursor.Lines[cursor.Pos].Number : cursor.Lines[cursor.Lines.Count - 1].Number)
                    + ": expected an indented block here.");
            }
            return ParseBlock(cursor, cursor.Lines[cursor.Pos].Indent);
        }

        private static bool IsMappingEntry(string text)
        {
            int colon = text.IndexOf(':');
            if (colon <= 0) return false;
            char next = colon + 1 < text.Length ? text[colon + 1] : ' ';
            return next == ' ' || colon + 1 == text.Length;
        }

        // ------------------------------------------------------------------
        // flow forms + scalars
        // ------------------------------------------------------------------
        private static object ParseFlowOrScalar(string text, int lineNumber, int flowDepth)
        {
            text = text.Trim();
            if (text.StartsWith("{", StringComparison.Ordinal))
            {
                if (!text.EndsWith("}", StringComparison.Ordinal))
                {
                    throw new ArgumentException((lineNumber > 0 ? "Line " + lineNumber + ": " : "")
                        + "unclosed flow mapping '{'.");
                }
                return ParseFlowMap(text.Substring(1, text.Length - 2), flowDepth);
            }
            if (text.StartsWith("[", StringComparison.Ordinal))
            {
                if (!text.EndsWith("]", StringComparison.Ordinal))
                {
                    throw new ArgumentException((lineNumber > 0 ? "Line " + lineNumber + ": " : "")
                        + "unclosed flow list '['.");
                }
                return ParseFlowList(text.Substring(1, text.Length - 2), flowDepth);
            }
            return ParseScalar(text);
        }

        private static List<object> ParseFlowList(string inner, int flowDepth)
        {
            // R95 (S17a2-07): THE FLOW GATE — `a: {{{...}}}` nests on ONE
            // line; the flow chain carries its own depth against the same
            // cap (a one-line hostile file is as dead as the 10k-line one).
            if (flowDepth >= MaxNestingDepth)
            {
                throw new ArgumentException("Flow nesting deeper than " + MaxNestingDepth
                    + " levels — the document is hostile or corrupt.");
            }
            var items = new List<object>();
            foreach (string part in SplitFlow(inner))
            {
                items.Add(ParseFlowOrScalar(part, 0, flowDepth + 1));
            }
            return items;
        }

        private static Dictionary<string, object> ParseFlowMap(string inner, int flowDepth)
        {
            // R95 (S17a2-07): the flow gate's mapping half.
            if (flowDepth >= MaxNestingDepth)
            {
                throw new ArgumentException("Flow nesting deeper than " + MaxNestingDepth
                    + " levels — the document is hostile or corrupt.");
            }
            var map = new Dictionary<string, object>();
            foreach (string part in SplitFlow(inner))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0)
                {
                    throw new ArgumentException("Bad flow mapping entry '" + part.Trim() + "'.");
                }
                string key = part.Substring(0, colon).Trim();
                if (map.ContainsKey(key))
                {
                    throw new ArgumentException("Duplicate key '" + key + "'.");
                }
                map[key] = ParseFlowOrScalar(part.Substring(colon + 1), 0, flowDepth + 1);
            }
            return map;
        }

        private static List<string> SplitFlow(string inner)
        {
            var parts = new List<string>();
            int depth = 0;
            int start = 0;
            for (int i = 0; i < inner.Length; i++)
            {
                char c = inner[i];
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']') depth--;
                else if (c == ',' && depth == 0)
                {
                    parts.Add(inner.Substring(start, i - start));
                    start = i + 1;
                }
            }
            if (inner.Trim().Length > 0) parts.Add(inner.Substring(start));
            return parts;
        }

        private static object ParseScalar(string text)
        {
            text = text.Trim();
            if (text.Length == 0) return "";
            double number;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                && !text.EndsWith(".", StringComparison.Ordinal))
            {
                // R79 (S17a2-02, his V2 audit): the node keeps BOTH
                // truths — the SOURCE TEXT for the text consumers
                // (send/expect/assert-text: "007" is "007, never "7";
                // "3.30" is "3.30", never "3.3") and the NUMBER for
                // the numeric ones (rate, segments, limits). The old
                // bare double replaced the author's text and the wire
                // carried the re-rendered number.
                return new YamlScalar(text, number);
            }
            if (text == "true") return true;
            if (text == "false") return false;
            if (text == "null") return null;
            return text;
        }
    }

}
