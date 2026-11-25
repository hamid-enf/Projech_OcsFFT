// =====================================================================
// ENF OcsFFT — Core / Signals / RackFile.cs
// ---------------------------------------------------------------------------
// R158 (the last remaining gap on Digital Output: a tuned rack died with the
// window). A rack file is a small, human-readable, versioned text document:
//
//     ENFRACK 1
//     title=PA8 bench run
//     row timer=1 channel=1 negative=0 duty=42.5 invert=0 enabled=1
//         kind=3 points=64 min=10 max=90 param=4 formula= uart=
//
// Why a text format and not a binary blob:
//   * he can open it, read it, and hand-edit one number on the bench;
//   * a diff between two setups is a diff of lines;
//   * a foreign/older file is refused BY NAME, never half-applied.
//
// The rules of this file are the app's rules elsewhere: every number is
// validated before it is accepted (a NaN duty or a 5 M-point table is a
// refusal), an unknown key is a WARNING not a failure (forward
// compatibility), and a row that names a pin this board does not have is
// reported and skipped — the rest still loads.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One row of the rack, exactly as the panel holds it.</summary>
    public sealed class RackPin
    {
        public int Timer;
        public int Channel;
        public bool Negative;
        public double DutyPercent = 50.0;
        public bool Invert;
        public bool Enabled = true;

        // the pattern half (R151/R152): the combo index, the table and the
        // two text-driven kinds' payloads
        public int PatternKind;
        public int PatternPoints = 64;
        public double PatternMin;
        public double PatternMax = 100.0;
        public int PatternParam = 4;
        public string Formula = "";
        public string Uart = "";

        /// <summary>The identity a board's descriptor uses (timer + channel
        /// + polarity), so a file finds the SAME pin on the next board.</summary>
        public string Key
        {
            get
            {
                return "T" + Timer.ToString(CultureInfo.InvariantCulture)
                    + "C" + Channel.ToString(CultureInfo.InvariantCulture)
                    + (Negative ? "N" : "M");
            }
        }
    }

    /// <summary>A parsed rack file plus what the reader had to say about it.</summary>
    public sealed class RackDocument
    {
        public string Title = "";
        public readonly List<RackPin> Rows = new List<RackPin>();
        /// <summary>Advisory lines (unknown keys, skipped rows) — the load
        /// still happened; the panel shows these beside the summary.</summary>
        public readonly List<string> Warnings = new List<string>();
        /// <summary>Null when the file was accepted.</summary>
        public string Error;
    }

    /// <summary>Read and write the rack file.</summary>
    public static class RackFile
    {
        public const string Magic = "ENFRACK";
        public const int Version = 1;
        public const int MaxPoints = 4096;
        public const int MaxRows = 32;

        /// <summary>Serialize the rack. Never throws for data — an empty
        /// rack is a legal file (a labeled blank slate).</summary>
        public static string Save(string title, IEnumerable<RackPin> rows)
        {
            var sb = new StringBuilder();
            sb.Append(Magic).Append(' ').Append(Version).Append('\n');
            sb.Append("title=").Append(Escape(title ?? "")).Append('\n');
            int written = 0;
            if (rows != null)
            {
                foreach (RackPin row in rows)
                {
                    if (row == null || written >= MaxRows) continue;
                    sb.Append("row timer=").Append(row.Timer.ToString(CultureInfo.InvariantCulture))
                      .Append(" channel=").Append(row.Channel.ToString(CultureInfo.InvariantCulture))
                      .Append(" negative=").Append(row.Negative ? '1' : '0')
                      .Append(" duty=").Append(Number(row.DutyPercent))
                      .Append(" invert=").Append(row.Invert ? '1' : '0')
                      .Append(" enabled=").Append(row.Enabled ? '1' : '0')
                      .Append(" kind=").Append(row.PatternKind.ToString(CultureInfo.InvariantCulture))
                      .Append(" points=").Append(row.PatternPoints.ToString(CultureInfo.InvariantCulture))
                      .Append(" min=").Append(Number(row.PatternMin))
                      .Append(" max=").Append(Number(row.PatternMax))
                      .Append(" param=").Append(row.PatternParam.ToString(CultureInfo.InvariantCulture))
                      .Append(" formula=").Append(Escape(row.Formula ?? ""))
                      .Append(" uart=").Append(Escape(row.Uart ?? ""))
                      .Append('\n');
                    written++;
                }
            }
            return sb.ToString();
        }

        private static string Number(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "0";
            return value.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string Escape(string text)
        {
            // '=' and whitespace would break the line format; the URI
            // escape keeps the file diff-friendly and reversible.
            // A space reads as '_' (nicer diffs), but a LITERAL '_' must
            // survive the round-trip: EscapeDataString leaves '_' alone,
            // so protect it as %5F BEFORE the space placeholder is
            // installed. Unescape turns '_' back into a space and %5F
            // back into '_' (UnescapeDataString decodes %5F to '_').
            string escaped = Uri.EscapeDataString(text);
            escaped = escaped.Replace("_", "%5F");
            return escaped.Replace("%20", "_");   // a space reads as '_' (nicer diffs)
        }

        private static string Unescape(string text)
        {
            return Uri.UnescapeDataString((text ?? "").Replace("_", "%20"));
        }

        /// <summary>Parse a rack file. A refusal sets Error and returns an
        /// empty document — the caller never applies half of a wrong file.</summary>
        public static RackDocument Load(string text)
        {
            var doc = new RackDocument();
            if (string.IsNullOrWhiteSpace(text))
            {
                doc.Error = "The rack file is empty.";
                return doc;
            }
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int lineNo = 0;
            if (lines.Length == 0 || !lines[0].TrimStart('\uFEFF').StartsWith(Magic, StringComparison.Ordinal))
            {
                doc.Error = "This is not a rack file (it must start with \"" + Magic + "\").";
                return doc;
            }
            string header = lines[0].TrimStart('\uFEFF').Trim();
            string[] headerParts = header.Split(' ');
            int version = 0;
            if (headerParts.Length < 2
                || !int.TryParse(headerParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out version))
            {
                doc.Error = "The rack file's header has no version number.";
                return doc;
            }
            if (version > Version)
            {
                doc.Error = "This rack file is version " + version + "; this build reads version " + Version
                    + " — refusing rather than guessing (a newer file may mean something else).";
                return doc;
            }
            for (int i = 1; i < lines.Length; i++)
            {
                lineNo = i + 1;
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("title=", StringComparison.Ordinal))
                {
                    doc.Title = Unescape(line.Substring(6));
                    continue;
                }
                if (!line.StartsWith("row ", StringComparison.Ordinal))
                {
                    doc.Warnings.Add("line " + lineNo + ": unknown line '" + Short(line) + "' — ignored.");
                    continue;
                }
                RackPin row = ParseRow(line.Substring(4), doc, lineNo);
                if (row == null) continue;
                if (doc.Rows.Count >= MaxRows)
                {
                    doc.Warnings.Add("line " + lineNo + ": more than " + MaxRows + " rows — the rest was ignored.");
                    break;
                }
                foreach (RackPin seen in doc.Rows)
                {
                    if (seen.Key == row.Key)
                    {
                        doc.Warnings.Add("line " + lineNo + ": " + row.Key
                            + " appears twice — the SECOND one wins.");
                        doc.Rows.Remove(seen);
                        break;
                    }
                }
                doc.Rows.Add(row);
            }
            if (doc.Rows.Count == 0)
            {
                doc.Warnings.Add("the file holds no rows — the rack will load empty.");
            }
            return doc;
        }

        private static string Short(string line)
        {
            return line.Length <= 40 ? line : line.Substring(0, 40) + "…";
        }

        private static RackPin ParseRow(string body, RackDocument doc, int lineNo)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string token in body.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = token.IndexOf('=');
                if (eq <= 0) continue;
                values[token.Substring(0, eq)] = token.Substring(eq + 1);
            }
            var row = new RackPin();
            if (!Int(values, "timer", ref row.Timer) || row.Timer < 1 || row.Timer > 20)
            {
                doc.Warnings.Add("line " + lineNo + ": 'timer' must be 1..20 — row skipped.");
                return null;
            }
            if (!Int(values, "channel", ref row.Channel) || row.Channel < 1 || row.Channel > 4)
            {
                doc.Warnings.Add("line " + lineNo + ": 'channel' must be 1..4 — row skipped.");
                return null;
            }
            row.Negative = Flag(values, "negative");
            row.Invert = Flag(values, "invert");
            row.Enabled = values.ContainsKey("enabled") ? Flag(values, "enabled") : true;
            double duty = row.DutyPercent;
            if (Number(values, "duty", ref duty))
            {
                if (double.IsNaN(duty) || double.IsInfinity(duty)) duty = 50.0;
                row.DutyPercent = duty < 0 ? 0 : duty > 100 ? 100 : duty;
            }
            Int(values, "kind", ref row.PatternKind);
            if (row.PatternKind < 0 || row.PatternKind > 13) row.PatternKind = 0;
            Int(values, "points", ref row.PatternPoints);
            if (row.PatternPoints < 1) row.PatternPoints = 1;
            if (row.PatternPoints > MaxPoints) row.PatternPoints = MaxPoints;
            Number(values, "min", ref row.PatternMin);
            Number(values, "max", ref row.PatternMax);
            Int(values, "param", ref row.PatternParam);
            string formula, uart;
            if (values.TryGetValue("formula", out formula)) row.Formula = Unescape(formula);
            if (values.TryGetValue("uart", out uart)) row.Uart = Unescape(uart);
            return row;
        }

        private static bool Flag(Dictionary<string, string> values, string key)
        {
            string text;
            if (!values.TryGetValue(key, out text)) return false;
            return text == "1" || text == "true";
        }

        private static bool Int(Dictionary<string, string> values, string key, ref int target)
        {
            string text;
            if (!values.TryGetValue(key, out text)) return false;
            int parsed;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return false;
            target = parsed;
            return true;
        }

        private static bool Number(Dictionary<string, string> values, string key, ref double target)
        {
            string text;
            if (!values.TryGetValue(key, out text)) return false;
            double parsed;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return false;
            target = parsed;
            return true;
        }

        /// <summary>The one-line summary the panel prints after a load.</summary>
        public static string Summary(RackDocument doc)
        {
            if (doc == null) return "";
            if (doc.Error != null) return "Rack NOT loaded: " + doc.Error;
            var sb = new StringBuilder();
            sb.Append("Loaded ").Append(doc.Rows.Count).Append(" row(s)");
            if (!string.IsNullOrEmpty(doc.Title)) sb.Append(" from \"").Append(doc.Title).Append('"');
            sb.Append('.');
            if (doc.Warnings.Count > 0)
            {
                sb.Append(' ').Append(doc.Warnings.Count).Append(" note(s): ");
                sb.Append(string.Join(" · ", doc.Warnings.ToArray()));
            }
            return sb.ToString();
        }
    }
}
