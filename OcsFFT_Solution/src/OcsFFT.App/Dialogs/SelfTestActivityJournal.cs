using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.App.Dialogs
{
    /// <summary>
    /// Bounded observer of runner messages, not a second test runner. Silence is
    /// measured with a monotonic clock and never classified as a deadlock.
    /// </summary>
    internal sealed class SelfTestActivityJournal
    {
        private const int MaximumBoundaries = 256;
        private const int MaximumDisplayCharacters = 600;
        private readonly object _gate = new object();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly Queue<SelfTestActivityRow> _boundaries = new Queue<SelfTestActivityRow>();
        private string _section = "No run";
        private string _operation = "No operation observed";
        private string _lastMessage = "No messages observed";
        private long _lastMessageTicks;
        private long _operationTicks;
        private long _messageCount;
        private long _omittedBoundaries;
        private bool _running;
        private string _outcome = "NotRun";
        private long _sequence;
        private long _runNumber;

        public void Begin(string section)
        {
            lock (_gate)
            {
                _runNumber++;
                _clock.Restart();
                _section = section ?? "All sections (master)";
                _operation = "Waiting for first RUN/WORK boundary";
                _lastMessage = "No runner messages yet";
                _lastMessageTicks = 0;
                _operationTicks = 0;
                _messageCount = 0;
                _omittedBoundaries = 0;
                _sequence = 0;
                _running = true;
                _outcome = "Running";
                _boundaries.Clear();
                Boundary("Observer", "Run observer started; no progress percentage inferred.");
            }
        }

        public void Observe(string line)
        {
            lock (_gate)
            {
                if (!_running) return;
                string text = (line ?? "").TrimStart();
                long now = _clock.ElapsedTicks;
                _lastMessageTicks = now;
                _lastMessage = Shorten(text);
                _messageCount++;
                string kind = Kind(text);
                if (kind == null) return;
                if (kind == "RUN" || kind == "WORK")
                {
                    _operation = Shorten(text);
                    _operationTicks = now;
                }
                Boundary(kind, text);
            }
        }

        public void Complete(string outcome)
        {
            lock (_gate)
            {
                if (!_running) return;
                _outcome = outcome ?? "Finished; consult authoritative runner result";
                Boundary("Observer", _outcome);
                _clock.Stop();
                _running = false;
            }
        }

        private void Boundary(string kind, string text)
        {
            if (_boundaries.Count == MaximumBoundaries)
            {
                _boundaries.Dequeue();
                _omittedBoundaries++;
            }
            _boundaries.Enqueue(new SelfTestActivityRow(++_sequence,
                Seconds(_clock.ElapsedTicks), kind, Shorten(text)));
        }

        private static string Kind(string line)
        {
            if (line.StartsWith("[RUN]", StringComparison.Ordinal)) return "RUN";
            if (line.StartsWith("[WORK]", StringComparison.Ordinal)) return "WORK";
            if (line.StartsWith("[FAIL]", StringComparison.Ordinal)) return "FAIL";
            if (line.StartsWith("RUNNER CRASHED:", StringComparison.Ordinal)) return "CRASH";
            return null;
        }

        public SelfTestActivitySnapshot Capture()
        {
            lock (_gate)
            {
                long elapsed = _clock.ElapsedTicks;
                return new SelfTestActivitySnapshot(_runNumber, _section, _running, _outcome,
                    Seconds(elapsed), Seconds(Math.Max(0, elapsed - _lastMessageTicks)),
                    Seconds(Math.Max(0, elapsed - _operationTicks)), _operation,
                    _lastMessage, _messageCount, _omittedBoundaries,
                    _boundaries.ToList().AsReadOnly());
            }
        }

        private static string Shorten(string line)
        {
            if (line.Length <= MaximumDisplayCharacters) return line;
            return line.Substring(0, MaximumDisplayCharacters) + " … [observer display truncated; full text remains in runner log]";
        }

        private static double Seconds(long ticks)
        {
            return ticks / (double)Stopwatch.Frequency;
        }
    }

    internal sealed class SelfTestActivitySnapshot
    {
        public long RunNumber { get; }
        public string Section { get; }
        public bool Running { get; }
        public string Outcome { get; }
        public double ElapsedSeconds { get; }
        public double QuietSeconds { get; }
        public double SinceBoundarySeconds { get; }
        public string Operation { get; }
        public string LastMessage { get; }
        public long MessageCount { get; }
        public long OmittedBoundaries { get; }
        public IReadOnlyList<SelfTestActivityRow> Rows { get; }
        public string Summary => (Running ? "Running" : Outcome) + " · elapsed " + Duration(ElapsedSeconds)
            + " · last log " + QuietSeconds.ToString("F0", CultureInfo.InvariantCulture) + " s ago · " + Operation;

        public SelfTestActivitySnapshot(long runNumber, string section, bool running, string outcome,
            double elapsed, double quiet, double sinceBoundary, string operation,
            string lastMessage, long messageCount, long omitted, IReadOnlyList<SelfTestActivityRow> rows)
        {
            RunNumber = runNumber;
            Section = section;
            Running = running;
            Outcome = outcome;
            ElapsedSeconds = elapsed;
            QuietSeconds = quiet;
            SinceBoundarySeconds = sinceBoundary;
            Operation = operation;
            LastMessage = lastMessage;
            MessageCount = messageCount;
            OmittedBoundaries = omitted;
            Rows = rows;
        }

        public string Describe()
        {
            var text = new StringBuilder();
            text.AppendLine("SELF-TEST ACTIVITY OBSERVER SNAPSHOT");
            text.Append("Observer run number: ").AppendLine(RunNumber.ToString(CultureInfo.InvariantCulture));
            text.Append("Section: ").AppendLine(Section);
            text.Append("Observer state: ").AppendLine(Outcome);
            text.Append("Elapsed seconds: ").AppendLine(N(ElapsedSeconds));
            text.Append("Seconds since any log: ").AppendLine(N(QuietSeconds));
            text.Append("Seconds since RUN/WORK boundary: ").AppendLine(N(SinceBoundarySeconds));
            text.Append("Messages observed: ").AppendLine(MessageCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Earlier boundary rows omitted: ").AppendLine(OmittedBoundaries.ToString(CultureInfo.InvariantCulture));
            text.Append("Last RUN/WORK: ").AppendLine(Operation);
            text.Append("Last message: ").AppendLine(LastMessage);
            text.AppendLine();
            text.AppendLine("Elapsed time and silence do not establish numerical progress, convergence, failure or deadlock.");
            text.AppendLine("WORK START/END rows are source-instrumented boundaries; a START without END may mean work is still running or an exception occurred.");
            text.AppendLine("The authoritative pass/fail/skip result remains the test runner's result and full log.");
            text.AppendLine("This observer has no cancellation, timeout, retry or assertion-changing behavior.");
            text.AppendLine();
            foreach (var row in Rows)
                text.Append(row.Sequence).Append(" | ").Append(N(row.ElapsedSeconds)).Append(" s | ")
                    .Append(row.Kind).Append(" | ").AppendLine(row.Message);
            return text.ToString();
        }

        private static string N(double value)
        {
            return value.ToString("F3", CultureInfo.InvariantCulture);
        }

        private static string Duration(double seconds)
        {
            var elapsed = TimeSpan.FromSeconds(seconds);
            return ((long)elapsed.TotalHours).ToString("D2", CultureInfo.InvariantCulture) + ":"
                + elapsed.Minutes.ToString("D2", CultureInfo.InvariantCulture) + ":"
                + elapsed.Seconds.ToString("D2", CultureInfo.InvariantCulture);
        }
    }

    internal sealed class SelfTestActivityRow
    {
        public long Sequence { get; }
        public double ElapsedSeconds { get; }
        public string Kind { get; }
        public string Message { get; }

        public SelfTestActivityRow(long sequence, double elapsed, string kind, string message)
        {
            Sequence = sequence;
            ElapsedSeconds = elapsed;
            Kind = kind;
            Message = message;
        }
    }
}
