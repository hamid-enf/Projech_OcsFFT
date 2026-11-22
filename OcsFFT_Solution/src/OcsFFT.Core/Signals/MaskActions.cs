// =====================================================================
// ENF OcsFFT — Core / Signals / MaskActions.cs
// ---------------------------------------------------------------------
// R186 (the R184 scan's Tier-1 item 2): the mask-test ACTIONS.
// The R119/R123 verdict engine judges every triggered window and the
// scope paints PASS/FAIL — but until this file, a FAIL only ever
// CHANGED A LABEL. Every bench scope wires the verdict to a response;
// these are ours, each one opt-in:
//
//   Stop run     — stop the acquisition the moment a window fails
//   Save capture — auto-save the failing window's raw samples (.enfcap)
//   Log event    — append the event to the in-app log (CSV-exportable)
//
// THE WHEN RULE (MaskActionPolicy): a FAIL fires only on the TRANSITION
// into FAIL — the previous verdict was PASS, or no verdict yet. A
// continuous FAIL stream never re-fires (the anti-spam edge every bench
// uses); a PASS resets the edge so the next FAIL is a new episode.
// Episodes and verdicts are counted as FACTS about the signal,
// independent of the configured response: all-off settings still count
// the episode, they just respond with nothing.
//
// THE ARCHIVE (MaskEventLog — the R168 MeasurementLog pattern): rows
// with a CALLER-SUPPLIED UTC timestamp (the engine never reads the
// clock — pure functions, the UI owns time), ToCsv() the exact file
// format (header index,timestamp_utc,fail_count,judged,first_failure_s,
// first_failure_v,actions,saved_file — invariant round-trip
// numbers, '+'-joined action tokens, empty field when nothing was
// saved, CSV-quoting for paths with commas), and RecentLines() the UI
// feed format. Loud refusals for impossible rows — never a corrupt
// spreadsheet.
//
// Goldens in MaskActionTests were derived from mirror_r186.py (written
// and run BEFORE this file — the R96/R100b rule; 13/13 on its first
// run, the design contract pinned before any C# existed).
//
// R190 (the R187 scan's small debt ledger): the log rides the SESSION.
// ToConfigRows()/FromConfigRows() are the .enfsession config format —
// seven values per event (ISO-8601 UTC timestamp, fail count, judged
// count, first-failure seconds, first-failure value, action tokens,
// saved file or null), the index POSITIONAL (re-numbered on load),
// the tokens the very ones ActionsCsv writes, and every refusal loud
// (ArgumentException) — Add's own R186 rules still apply THROUGH the
// parse. Contract pinned in mirror_r190.py (10/10 before this code).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The configurable on-fail response.</summary>
    [Flags]
    public enum MaskActionKind
    {
        None = 0,
        StopRun = 1,
        SaveCapture = 2,
        LogEvent = 4
    }

    /// <summary>The three on-fail switches, read live at every verdict.</summary>
    public sealed class MaskActionSettings
    {
        public bool StopRun;
        public bool SaveCapture;
        public bool LogEvent;

        public bool Any
        {
            get { return StopRun || SaveCapture || LogEvent; }
        }
    }

    /// <summary>
    /// The WHEN rule: which actions a verdict stream asks for. Feed it
    /// every window verdict (PASS and FAIL both — the edge needs both);
    /// it answers with the configured actions on a FAIL TRANSITION and
    /// <see cref="MaskActionKind.None"/> otherwise.
    /// </summary>
    public sealed class MaskActionPolicy
    {
        private bool? _lastVerdictPassed;   // null = no verdict yet
        private int _failEpisodes;
        private int _failVerdicts;
        private int _totalVerdicts;        // R194: the run-statistics denominator

        /// <summary>Fail EPISODES so far (transitions into FAIL).</summary>
        public int FailEpisodes
        {
            get { return _failEpisodes; }
        }

        /// <summary>Total FAIL verdicts so far (episodes stretch over
        /// many consecutive verdicts; this counts them all).</summary>
        public int FailVerdicts
        {
            get { return _failVerdicts; }
        }

        /// <summary>Total window verdicts so far, PASS and FAIL both
        /// (R194: the denominator of the run statistics).</summary>
        public int TotalVerdicts
        {
            get { return _totalVerdicts; }
        }

        /// <summary>Feed one window verdict; returns the actions the
        /// settings ask for when this verdict ENTERS a fail episode.</summary>
        public MaskActionKind Feed(bool windowPassed, MaskActionSettings settings)
        {
            _totalVerdicts++;
            if (!windowPassed)
            {
                _failVerdicts++;
            }
            bool edge = !windowPassed && _lastVerdictPassed != false;
            _lastVerdictPassed = windowPassed;
            if (!edge)
            {
                return MaskActionKind.None;
            }
            _failEpisodes++;
            MaskActionKind kind = MaskActionKind.None;
            if (settings != null)
            {
                if (settings.StopRun) kind |= MaskActionKind.StopRun;
                if (settings.SaveCapture) kind |= MaskActionKind.SaveCapture;
                if (settings.LogEvent) kind |= MaskActionKind.LogEvent;
            }
            return kind;
        }

        /// <summary>Discard the last edge state when the tested criteria or
        /// the existence of a verdict changes. The run counters remain facts.</summary>
        public void RetireVerdict()
        {
            _lastVerdictPassed = null;
        }

        /// <summary>A new run: the verdict memory and the counters start
        /// over (the event LOG is an archive and is not touched).</summary>
        public void Reset()
        {
            _lastVerdictPassed = null;
            _failEpisodes = 0;
            _failVerdicts = 0;
            _totalVerdicts = 0;
        }
    }

    /// <summary>One archived mask-fail event.</summary>
    public sealed class MaskEventEntry
    {
        /// <summary>Zero-based insertion index.</summary>
        public int Index;

        /// <summary>UTC timestamp, supplied by the CALLER (the engine
        /// never reads the clock).</summary>
        public DateTime TimestampUtc;

        /// <summary>In-mask samples that were OUT this window.</summary>
        public int FailCount;

        /// <summary>In-mask samples judged this window (pass + fail).</summary>
        public int JudgedCount;

        /// <summary>Seconds from the trigger point to the first failure.</summary>
        public double FirstFailureSeconds;

        /// <summary>Display-unit value at the first failure.</summary>
        public double FirstFailureValue;

        /// <summary>The actions that fired for this episode.</summary>
        public MaskActionKind Actions;

        /// <summary>The saved capture's file name; null when nothing
        /// was saved (or the save failed — the status line says which).</summary>
        public string SavedFile;
    }

    /// <summary>
    /// The mask event log: the rows, the CSV file format and the UI
    /// feed format (the R168 MeasurementLog pattern).
    /// </summary>
    public sealed class MaskEventLog
    {
        private readonly List<MaskEventEntry> _entries = new List<MaskEventEntry>();

        /// <summary>Every logged event, in order.</summary>
        public IList<MaskEventEntry> Entries
        {
            get { return _entries; }
        }

        /// <summary>Log one mask-fail event. Refuses impossible rows
        /// loudly rather than archiving a lie.</summary>
        public MaskEventEntry Add(DateTime timestampUtc, int failCount, int judgedCount,
            double firstFailureSeconds, double firstFailureValue,
            MaskActionKind actions, string savedFile)
        {
            if (failCount < 1)
            {
                throw new ArgumentException("The fail count must be >= 1.");
            }
            if (judgedCount < failCount)
            {
                throw new ArgumentException("The judged count must cover the fail count.");
            }
            if (double.IsNaN(firstFailureSeconds) || double.IsInfinity(firstFailureSeconds)
                || double.IsNaN(firstFailureValue) || double.IsInfinity(firstFailureValue))
            {
                throw new ArgumentException("The first-failure numbers must be finite.");
            }
            if (savedFile != null && savedFile.Trim().Length == 0)
            {
                throw new ArgumentException("The saved file name must not be blank.");
            }
            var entry = new MaskEventEntry
            {
                Index = _entries.Count,
                TimestampUtc = timestampUtc,
                FailCount = failCount,
                JudgedCount = judgedCount,
                FirstFailureSeconds = firstFailureSeconds,
                FirstFailureValue = firstFailureValue,
                Actions = actions,
                SavedFile = savedFile
            };
            _entries.Add(entry);
            return entry;
        }

        /// <summary>The CSV file format: header, then one row per event
        /// (invariant numbers, '+'-joined action tokens, CSV-quoting
        /// for file names with commas — never a corrupt spreadsheet).</summary>
        public string ToCsv()
        {
            var builder = new StringBuilder();
            builder.Append("index,timestamp_utc,fail_count,judged,first_failure_s,"
                + "first_failure_v,actions,saved_file");
            if (_entries.Count > 0)
            {
                builder.Append('\n');
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append('\n');
                    }
                    MaskEventEntry e = _entries[i];
                    builder.Append(e.Index.ToString(CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(e.TimestampUtc.ToString(
                        "yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(e.FailCount.ToString(CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(e.JudgedCount.ToString(CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(e.FirstFailureSeconds.ToString("G17",
                        CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(e.FirstFailureValue.ToString("G17",
                        CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(ActionsCsv(e.Actions));
                    builder.Append(',');
                    if (e.SavedFile != null)
                    {
                        builder.Append(CsvQuote(e.SavedFile));
                    }
                }
                builder.Append('\n');
            }
            return builder.ToString();
        }

        /// <summary>The UI feed: the newest <paramref name="count"/>
        /// events, oldest-first so the latest line lands at the bottom.</summary>
        public List<string> RecentLines(int count)
        {
            var lines = new List<string>();
            if (count <= 0 || _entries.Count == 0)
            {
                return lines;
            }
            int first = Math.Max(0, _entries.Count - count);
            for (int i = first; i < _entries.Count; i++)
            {
                MaskEventEntry e = _entries[i];
                var line = new StringBuilder();
                line.Append(e.TimestampUtc.ToString("HH:mm:ss.fff",
                    CultureInfo.InvariantCulture));
                line.Append("  FAIL  ");
                line.Append(e.FailCount.ToString(CultureInfo.InvariantCulture));
                line.Append('/');
                line.Append(e.JudgedCount.ToString(CultureInfo.InvariantCulture));
                line.Append(" out  first @ ");
                line.Append(e.FirstFailureSeconds.ToString("0.######",
                    CultureInfo.InvariantCulture));
                line.Append(" s, ");
                line.Append(e.FirstFailureValue.ToString("0.###",
                    CultureInfo.InvariantCulture));
                line.Append(" V  \u2192  ");
                line.Append(ActionsFeed(e.Actions));
                if (e.SavedFile != null)
                {
                    line.Append("  \u2192  ");
                    line.Append(e.SavedFile);
                }
                lines.Add(line.ToString());
            }
            return lines;
        }

        // ---------------------------------------------------------------
        // R190: the .enfsession config format (mirror_r190.py is the
        // contract). One row per event, SEVEN values in this order:
        //   [0] timestamp — ISO-8601 UTC, the "o" round-trip form
        //       (tick-exact; an offset row is normalized to UTC)
        //   [1] fail count        [2] judged count
        //   [3] first-failure s   [4] first-failure V
        //   [5] actions — "none" or '+'-joined stop/save/log (the
        //       ActionsCsv tokens, canonical order)
        //   [6] saved file name, or null when nothing was saved
        // The index is POSITIONAL — the row carries none; loading
        // re-numbers 0..n-1. Unknown keys in a session simply mean an
        // empty log (the App writes the key only when non-empty).
        // ---------------------------------------------------------------
        public List<object> ToConfigRows()
        {
            var rows = new List<object>();
            foreach (MaskEventEntry e in _entries)
            {
                var row = new List<object>
                {
                    e.TimestampUtc.ToUniversalTime().ToString(
                        "o", CultureInfo.InvariantCulture),
                    (long)e.FailCount,
                    (long)e.JudgedCount,
                    e.FirstFailureSeconds,
                    e.FirstFailureValue,
                    ActionsCsv(e.Actions),
                    e.SavedFile
                };
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>Rebuild a log from .enfsession config rows — strict:
        /// any inconsistency throws ArgumentException (never a silent
        /// partial restore), and Add's own R186 refusals still apply
        /// through the parse (fail ≥ 1, judged ≥ fail, finite numbers,
        /// non-blank saved names).</summary>
        public static MaskEventLog FromConfigRows(object rowsRaw)
        {
            var rows = rowsRaw as System.Collections.IEnumerable;
            if (rows == null || rowsRaw is string)
            {
                throw new ArgumentException("The config rows must be a list.");
            }
            var log = new MaskEventLog();
            foreach (object rowRaw in rows)
            {
                var row = rowRaw as System.Collections.IEnumerable;
                if (row == null || rowRaw is string)
                {
                    throw new ArgumentException(
                        "A mask event row must be a list of 7 values.");
                }
                var values = new List<object>();
                foreach (object value in row)
                {
                    values.Add(value);
                }
                if (values.Count != 7)
                {
                    throw new ArgumentException(
                        "A mask event row must be a list of 7 values.");
                }
                DateTime timestamp = ParseRowTimestamp(values[0]);
                int failCount = RowCount(values[1]);
                int judgedCount = RowCount(values[2]);
                double firstSeconds = RowNumber(values[3]);
                double firstValue = RowNumber(values[4]);
                MaskActionKind actions = ParseRowActions(values[5]);
                string savedFile = values[6] as string;   // null is honest
                log.Add(timestamp, failCount, judgedCount, firstSeconds,
                    firstValue, actions, savedFile);
            }
            return log;
        }

        private static DateTime ParseRowTimestamp(object value)
        {
            string text = value as string;
            // The gate is EXPLICIT and machine-independent: the row must
            // DECLARE its zone — a trailing "Z" or a trailing ±HH:MM. A
            // zone-less string is refused (the writer always writes UTC
            // "Z"; a hand-made row must be equally explicit). Then
            // DateTimeOffset parses the instant with no Kind ambiguity:
            // "Z" and ±HH:MM both land on the exact UTC moment, on every
            // machine, whatever the local time zone is.
            if (text == null || text.Length < 6
                || !(text.EndsWith("Z", StringComparison.Ordinal)
                    || ((text[text.Length - 6] == '+' || text[text.Length - 6] == '-')
                        && text[text.Length - 3] == ':')))
            {
                throw new ArgumentException(
                    "The mask event timestamp must be an ISO-8601 string.");
            }
            DateTimeOffset parsed;
            if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out parsed))
            {
                throw new ArgumentException(
                    "The mask event timestamp must be an ISO-8601 string.");
            }
            return parsed.UtcDateTime;
        }

        private static int RowCount(object value)
        {
            // The .enfsession reader hands numbers back as doubles (or
            // longs); integral doubles are counts, fractions are not.
            long asLong;
            if (value is long) asLong = (long)value;
            else if (value is int) asLong = (int)value;
            else if (value is double)
            {
                double d = (double)value;
                if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue)
                {
                    throw new ArgumentException(
                        "The mask event counts must be integers.");
                }
                asLong = (long)d;
            }
            else
            {
                throw new ArgumentException(
                    "The mask event counts must be integers.");
            }
            if (asLong < int.MinValue || asLong > int.MaxValue)
            {
                throw new ArgumentException(
                    "The mask event counts must be integers.");
            }
            return (int)asLong;
        }

        private static double RowNumber(object value)
        {
            if (value is double) return (double)value;
            if (value is long) return (long)value;
            if (value is int) return (int)value;
            throw new ArgumentException(
                "The mask event numbers must be numbers.");
        }

        private static MaskActionKind ParseRowActions(object value)
        {
            string text = value as string;
            if (text == null || text.Length == 0)
            {
                throw new ArgumentException(
                    "The actions must be 'none' or '+'-joined stop/save/log tokens.");
            }
            if (text == "none")
            {
                return MaskActionKind.None;
            }
            MaskActionKind kind = MaskActionKind.None;
            var seen = new HashSet<MaskActionKind>();
            foreach (string token in text.Split('+'))
            {
                MaskActionKind bit;
                if (token == "stop") bit = MaskActionKind.StopRun;
                else if (token == "save") bit = MaskActionKind.SaveCapture;
                else if (token == "log") bit = MaskActionKind.LogEvent;
                else
                {
                    throw new ArgumentException(
                        "The actions must be 'none' or '+'-joined stop/save/log tokens.");
                }
                if (!seen.Add(bit))   // "stop+stop" — a duplicate is not a token
                {
                    throw new ArgumentException(
                        "The actions must be 'none' or '+'-joined stop/save/log tokens.");
                }
                kind |= bit;
            }
            return kind;
        }

        internal static string ActionsCsv(MaskActionKind kind)
        {
            if (kind == MaskActionKind.None)
            {
                return "none";
            }
            var builder = new StringBuilder();
            AppendToken(builder, kind, MaskActionKind.StopRun, "stop", "+");
            AppendToken(builder, kind, MaskActionKind.SaveCapture, "save", "+");
            AppendToken(builder, kind, MaskActionKind.LogEvent, "log", "+");
            return builder.ToString();
        }

        internal static string ActionsFeed(MaskActionKind kind)
        {
            if (kind == MaskActionKind.None)
            {
                return "none";
            }
            var builder = new StringBuilder();
            AppendToken(builder, kind, MaskActionKind.StopRun, "stop", ", ");
            AppendToken(builder, kind, MaskActionKind.SaveCapture, "save", ", ");
            AppendToken(builder, kind, MaskActionKind.LogEvent, "log", ", ");
            return builder.ToString();
        }

        private static void AppendToken(StringBuilder builder, MaskActionKind kind,
            MaskActionKind bit, string token, string separator)
        {
            if ((kind & bit) == 0)
            {
                return;
            }
            if (builder.Length > 0)
            {
                builder.Append(separator);
            }
            builder.Append(token);
        }

        private static string CsvQuote(string text)
        {
            if (text.IndexOf(',') >= 0 || text.IndexOf('"') >= 0
                || text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0)
            {
                return "\"" + text.Replace("\"", "\"\"") + "\"";
            }
            return text;
        }
    }
}
