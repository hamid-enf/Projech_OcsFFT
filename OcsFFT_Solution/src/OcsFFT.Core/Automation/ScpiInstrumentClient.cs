// =====================================================================
// ENF OcsFFT — Core / Automation / ScpiInstrumentClient.cs
// ---------------------------------------------------------------------
// Query/response discipline for a real instrument.
//
// The three rules from ScpiClient.cs live here in code:
//
//   DRAIN     after any query that failed to answer, the client marks
//             itself DESYNCHRONIZED and the next query discards stale
//             responses before it asks. A shifted-by-one instrument keeps
//             returning numbers, so nothing else in the program can tell.
//
//   ERRORS    two flavours, because they are different faults:
//             * SCPI -100..-199 are COMMAND errors: the syntax the app
//               sent was wrong. Thrown.
//             * the transport failing is a CONNECTION error. Also thrown,
//               but named differently, because "your instrument did not
//               understand" and "the cable came out" are not the same
//               conversation.
//             Anything else (execution errors) is returned, not thrown:
//             the instrument understood, it just could not comply.
//
//   HONESTY   a reading taken while desynchronized is REFUSED. The
//             alternative -- returning a stale number -- is exactly the
//             class of bug this project exists to delete.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>Where an error number came from.</summary>
    public enum ScpiErrorKind
    {
        /// <summary>The instrument reported an error in its own queue.</summary>
        Instrument,
        /// <summary>The link failed (closed, timed out, reset).</summary>
        Transport,
        /// <summary>The app was about to read a stale response.</summary>
        Desynchronized
    }

    public sealed class ScpiInstrumentException : Exception
    {
        public ScpiErrorKind Kind;
        public int ErrorCode;
        /// <summary>The command that provoked it, so a log names the line.</summary>
        public string Command = "";

        public ScpiInstrumentException(ScpiErrorKind kind, int code, string command, string message)
            : base(message)
        {
            Kind = kind;
            ErrorCode = code;
            Command = command ?? "";
        }

        public bool IsCommandError { get { return Kind == ScpiErrorKind.Instrument && ErrorCode <= -100 && ErrorCode >= -199; } }
        public bool IsExecutionError { get { return Kind == ScpiErrorKind.Instrument && ErrorCode < -199; } }
    }

    /// <summary>
    /// A parsed instrument error queue entry. SCPI answers
    /// "&lt;code&gt;,"&lt;description&gt;"" -- and a conforming instrument says
    /// 0,"No error" when the queue is empty.
    /// </summary>
    public struct ScpiErrorEntry
    {
        public int Code;
        public string Description;
        public bool IsEmpty { get { return Code == 0; } }

        public static ScpiErrorEntry Parse(string text)
        {
            var e = new ScpiErrorEntry { Description = "" };
            if (string.IsNullOrEmpty(text)) return e;
            string t = text.Trim();
            int comma = t.IndexOf(',');
            string num = comma >= 0 ? t.Substring(0, comma) : t;
            int code;
            if (int.TryParse(num.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out code))
                e.Code = code;
            if (comma >= 0 && comma + 1 < t.Length)
            {
                string d = t.Substring(comma + 1).Trim();
                if (d.Length >= 2 && d[0] == '"' && d[d.Length - 1] == '"') d = d.Substring(1, d.Length - 2);
                e.Description = d;
            }
            return e;
        }

        public override string ToString()
        {
            return Code.ToString(CultureInfo.InvariantCulture) + ",\"" + Description + "\"";
        }
    }

    /// <summary>
    /// Drives one external instrument over an <see cref="IScpiLink"/>.
    /// </summary>
    public sealed class ScpiInstrumentClient : IDisposable
    {
        /// <summary>The standard error-query every IEEE 488.2 instrument
        /// answers, case-insensitively.</summary>
        public const string ErrorQuery = "SYST:ERR?";

        private readonly IScpiLink _link;
        /// <summary>True after a query that did not deliver its response.</summary>
        private bool _desynchronized;
        private readonly List<string> _log = new List<string>();

        public ScpiInstrumentClient(IScpiLink link)
        {
            if (link == null) throw new ArgumentNullException("link");
            _link = link;
        }

        /// <summary>True when a previous query failed to answer and the next
        /// one must discard stale bytes first.</summary>
        public bool IsDesynchronized { get { return _desynchronized; } }

        /// <summary>Every line sent and received, in order. Bounded, because a
        /// sweep is thousands of lines and a log that grows forever is a leak.</summary>
        public IList<string> Log { get { return _log; } }
        public const int MaxLogLines = 2000;

        private void Note(string direction, string text)
        {
            if (_log.Count >= MaxLogLines) _log.RemoveAt(0);
            _log.Add(direction + " " + text);
        }

        /// <summary>Send a command that answers nothing (a set).</summary>
        public void Write(string command)
        {
            if (command == null) throw new ArgumentNullException("command");
            try
            {
                _link.Write(command);
                Note(">>", command);
            }
            catch (Exception ex)
            {
                throw new ScpiInstrumentException(ScpiErrorKind.Transport, 0, command,
                    "the link failed while sending '" + command + "': " + ex.Message);
            }
        }

        /// <summary>
        /// Send a query and read its response.
        ///
        /// <para>If the PREVIOUS query did not answer, this one clears the stale
        /// response first -- otherwise every reading from now on belongs to the
        /// command before it, and each individual number still looks fine.</para>
        /// </summary>
        public string Query(string command)
        {
            if (command == null) throw new ArgumentNullException("command");

            // DRAIN ON EVERY QUERY, not only after a known failure.
            //
            // A reply already sitting in the pipe was produced by an EARLIER
            // command -- the instrument answers in order, so anything waiting
            // before this write cannot belong to this question. Reading it is
            // the shifted-by-one bug, and it is undetectable afterwards
            // because the number is well formed and plausible.
            DrainStale(command, _desynchronized);

            try
            {
                _link.Write(command);
                Note(">>", command);
            }
            catch (Exception ex)
            {
                _desynchronized = true;
                throw new ScpiInstrumentException(ScpiErrorKind.Transport, 0, command,
                    "the link failed while sending '" + command + "': " + ex.Message);
            }

            string response;
            try
            {
                response = _link.ReadLine();
            }
            catch (Exception ex)
            {
                _desynchronized = true;
                throw new ScpiInstrumentException(ScpiErrorKind.Transport, 0, command,
                    "no response to '" + command + "': " + ex.Message
                    + " -- the session is now desynchronized; the next query will discard the late reply");
            }

            if (response == null)
            {
                _desynchronized = true;
                throw new ScpiInstrumentException(ScpiErrorKind.Transport, 0, command,
                    "the link closed while waiting for the answer to '" + command + "'");
            }
            Note("<<", response);
            return response.TrimEnd('\r', '\n');
        }

        /// <summary>
        /// Throwing <see cref="Query"/> for a numeric result. A response the
        /// instrument format does not parse is a fault, not a zero.
        /// </summary>
        public double QueryNumber(string command)
        {
            string text = Query(command);
            double value;
            if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw new ScpiInstrumentException(ScpiErrorKind.Instrument, -104, command,
                    "'" + command + "' answered '" + text + "', which is not a number");
            return value;
        }

        /// <summary>
        /// Read a binary block (a trace). The reason this exists separately from
        /// <see cref="Query"/> is rule (2): waveform bytes contain 0x0A and a
        /// line read would cut the trace at a sample that happens to equal it.
        /// </summary>
        public ScpiBlock QueryBlock(string command)
        {
            if (command == null) throw new ArgumentNullException("command");
            DrainStale(command, _desynchronized);

            try
            {
                _link.Write(command);
                Note(">>", command);
            }
            catch (Exception ex)
            {
                _desynchronized = true;
                throw new ScpiInstrumentException(ScpiErrorKind.Transport, 0, command,
                    "the link failed while sending '" + command + "': " + ex.Message);
            }

            ScpiBlock block = ScpiBlockCodec.Read(_link);
            Note("<<", "#block " + block.Status + " " + block.Data.Length + " byte(s)");

            // A block that could not be read leaves unread bytes in the pipe for
            // exactly the same reason a timed-out query does.
            if (block.Status == ScpiBlockStatus.TooLarge || block.Status == ScpiBlockStatus.Truncated)
                _desynchronized = true;
            return block;
        }

        /// <summary>
        /// Clear the error queue, then require it to be empty.
        ///
        /// <para>Called after a group of set commands: those answer nothing
        /// whether they worked or not, so the queue is the only evidence.</para>
        /// </summary>
        public void RequireNoError(string context)
        {
            ScpiErrorEntry e = ReadError();
            if (!e.IsEmpty)
                throw new ScpiInstrumentException(ScpiErrorKind.Instrument, e.Code, context,
                    "the instrument reported " + e.Code.ToString(CultureInfo.InvariantCulture)
                    + " (" + e.Description + ") after " + context);
        }

        /// <summary>Read one entry from the instrument's error queue.</summary>
        public ScpiErrorEntry ReadError()
        {
            return ScpiErrorEntry.Parse(Query(ErrorQuery));
        }

        /// <summary>Drain the whole queue into a list (bounded, so an instrument
        /// stuck at "no error but never 0" cannot loop forever).</summary>
        public IList<ScpiErrorEntry> ReadAllErrors(int maxEntries)
        {
            var list = new List<ScpiErrorEntry>();
            int limit = maxEntries > 0 ? maxEntries : 32;
            for (int i = 0; i < limit; i++)
            {
                ScpiErrorEntry e = ReadError();
                if (e.IsEmpty) break;
                list.Add(e);
            }
            return list;
        }

        /// <summary>
        /// Discard a reply that arrived before this query.
        ///
        /// <para>Two cases, and they are genuinely different:</para>
        ///
        /// <para><b>Something was waiting.</b> It belongs to an earlier command,
        /// so it is read and thrown away, and the count is logged. This is the
        /// normal recovery from a timeout: the instrument was merely slow, and
        /// the session can continue.</para>
        ///
        /// <para><b>Nothing was waiting.</b> That is only acceptable when the
        /// previous query SUCCEEDED (the pipe is simply empty before our write).
        /// If the previous query failed without delivering an answer, then its
        /// reply is still in flight and this query would read somebody else's
        /// answer -- so the session is declared unusable and the caller is told
        /// to re-open it. Guessing here is how a bench produces plausible
        /// wrong numbers for a whole afternoon.</para>
        /// </summary>
        private void DrainStale(string command, bool previousFailed)
        {
            string stale;
            try { stale = _link.ReadLine(); }
            catch (Exception ex)
            {
                _desynchronized = true;
                throw new ScpiInstrumentException(ScpiErrorKind.Transport, 0, command,
                    "could not clear the link before '" + command + "': " + ex.Message);
            }

            if (stale != null)
            {
                Note("<<", "(discarded stale) " + stale);
                DrainCount++;
                _desynchronized = false;
                return;
            }

            if (!previousFailed)
            {
                // The pipe is empty and nothing is owed: this is the normal path.
                _desynchronized = false;
                return;
            }

            _desynchronized = true;
            throw new ScpiInstrumentException(ScpiErrorKind.Desynchronized, 0, command,
                "the previous query never delivered its answer and no stale reply was waiting, so '"
                + command + "' would read the wrong response -- re-open the session");
        }

        /// <summary>How many stale replies have been discarded. A non-zero
        /// count in a log means a session lived through a timeout.</summary>
        public int DrainCount { get; private set; }

        /// <summary>Identity of the instrument; "*IDN?" is mandatory.</summary>
        public string Identify() { return Query("*IDN?"); }

        /// <summary>IEEE 488.2 reset, then the queue must be clean.</summary>
        public void Reset()
        {
            Write("*RST");
            // *RST does not always clear the error queue; *CLS does.
            Write("*CLS");
            _desynchronized = false;
        }

        public void Dispose()
        {
            if (_link != null) _link.Dispose();
        }
    }
}
