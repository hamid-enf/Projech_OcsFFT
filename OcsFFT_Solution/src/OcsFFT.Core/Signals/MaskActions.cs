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
// first_failure_v,actions,saved_file — invariant trimmed 6/3-decimal
// numbers, '+'-joined action tokens, empty field when nothing was
// saved, CSV-quoting for paths with commas), and RecentLines() the UI
// feed format. Loud refusals for impossible rows — never a corrupt
// spreadsheet.
//
// Goldens in MaskActionTests were derived from mirror_r186.py (written
// and run BEFORE this file — the R96/R100b rule; 13/13 on its first
// run, the design contract pinned before any C# existed).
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

        /// <summary>Feed one window verdict; returns the actions the
        /// settings ask for when this verdict ENTERS a fail episode.</summary>
        public MaskActionKind Feed(bool windowPassed, MaskActionSettings settings)
        {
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

        /// <summary>A new run: the verdict memory and the counters start
        /// over (the event LOG is an archive and is not touched).</summary>
        public void Reset()
        {
            _lastVerdictPassed = null;
            _failEpisodes = 0;
            _failVerdicts = 0;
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
                    builder.Append(e.FirstFailureSeconds.ToString("0.######",
                        CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(e.FirstFailureValue.ToString("0.###",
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
