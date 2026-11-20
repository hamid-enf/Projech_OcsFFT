// =====================================================================
// ENF OcsFFT — Core / Automation / ScpiEngine.cs
// ---------------------------------------------------------------------------
// R116 (Epoch 2.4, SCPI v1): the platform as a scriptable instrument.
// The engine is the full SCPI-1999 speaking surface; everything it drives
// sits behind IScpiInstrument (the App adapts the oscilloscope; later the
// wire device and every other instrument).
//
// GRAMMAR (IEEE 488.2 / SCPI subset, v1 — documented honestly):
//   [:]<mnemonic>[:<mnemonic>...] [?] [ <parameter>[,<parameter>...]]
//   * common commands (*IDN? etc.) are single nodes starting with '*'
//   * mnemonics are case-insensitive; each node accepts the LONG form
//     (ACQuire) or the SCPI SHORT form (first 4 letters, or first 3 when
//     the 4th is a vowel: ERRor->ERR, MAXimum->MAX, PTPeak->PTP)
//   * a node may carry a numeric suffix (CHANnel3 = the channel selector)
//   * parameters are comma-separated plain tokens (no quoted strings in
//     v1); numbers use the invariant culture ("2.5E6")
//
// ERROR MODEL — the honesty doctrine, SCPI edition: a rejected command
// NEVER throws past Execute; it is queued (FIFO, capacity 256) exactly as
// the standard demands, and SYSTem:ERRor? reports it. Codes used in v1:
//   -102 syntax error        -109 missing parameter
//   -108 parameter not allowed   -121 invalid character in number
//   -113 undefined header    -222 data out of range
//   -200 execution error     -350 queue overflow (the standard's rule: the
//                             newest entry is replaced when the queue is full)
// Not-measurable values answer as 9.91E+307 (the SCPI NR3 encoding of NaN).
//
// THREADING: v1 is single-threaded (the console runs on the UI thread;
// the self-test is sequential). Not yet a remote TCP/serial service —
// that is the E3 step, and it will bring its own marshalling.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>An SCPI error with its standard code. Thrown by handlers;
    /// always caught by the engine and queued — never escapes Execute.</summary>
    public sealed class ScpiException : Exception
    {
        public readonly int Code;

        public ScpiException(int code, string message) : base(message)
        {
            Code = code;
        }
    }

    /// <summary>One parsed command line (mnemonic nodes upper-cased, query
    /// flag, raw parameter tokens).</summary>
    public sealed class ScpiCommand
    {
        public string[] Nodes;
        public bool IsQuery;
        public string[] Params;
        public bool IsCommon;
        /// <summary>The numeric suffix captured from the matched mnemonic
        /// (e.g. 3 for CHANnel3); -1 when the match had none.</summary>
        public int NumericSuffix = -1;
    }

    /// <summary>Snapshot of a channel's live measurements (NaN = not
    /// computable with the data the instrument currently has).</summary>
    public struct ScpiMeasurement
    {
        public long Count;
        public double Mean;
        public double Min;
        public double Max;
        public double Vpp;
        public double Rms;
        public double FrequencyHz;
    }

    /// <summary>The instrument surface SCPI v1 drives. Implementations run
    /// on the engine's thread and may throw ScpiException for honest
    /// instrument-level refusals (queued, never thrown to the caller).</summary>
    public interface IScpiInstrument
    {
        /// <summary>*IDN? — "manufacturer,model,serial,version".</summary>
        string Identity();

        /// <summary>*CLS — clear instrument state (v1: advisory).</summary>
        void Clear();

        /// <summary>Number of analog channels (1-based channel indexes).</summary>
        int ChannelCount { get; }

        double GetSampleRate();
        void SetSampleRate(double hz);

        void Run();
        void Stop();
        bool IsRunning();

        bool IsChannelEnabled(int channel);
        void SetChannelEnabled(int channel, bool enabled);

        /// <summary>Live measurement snapshot of one channel (1-based).</summary>
        ScpiMeasurement Measure(int channel);
    }

    /// <summary>Parses one command line. Returns null for a blank line
    /// (a documented no-op). Throws ScpiException on syntax errors.</summary>
    public static class ScpiParser
    {
        public static ScpiCommand Parse(string line)
        {
            if (line == null) return null;
            line = line.Trim();
            if (line.Length == 0) return null;

            int space = line.IndexOf(' ');
            string header = space < 0 ? line : line.Substring(0, space);
            string rest = space < 0 ? "" : line.Substring(space + 1).Trim();

            bool query = header.EndsWith("?", StringComparison.Ordinal);
            if (query) header = header.Substring(0, header.Length - 1);
            if (header.Length == 0)
            {
                throw new ScpiException(-102, "Syntax error: empty header.");
            }

            if (header[0] == '*')
            {
                string body = header.Substring(1);
                if (body.Length == 0 || !IsAlnum(body))
                {
                    throw new ScpiException(-102, "Syntax error: bad common command.");
                }
                return new ScpiCommand
                {
                    IsCommon = true,
                    Nodes = new[] { "*" + body.ToUpperInvariant() },
                    IsQuery = query,
                    Params = SplitParams(rest)
                };
            }

            if (header[0] == ':') header = header.Substring(1);   // optional root colon
            if (header.Length == 0)
            {
                throw new ScpiException(-102, "Syntax error: empty header.");
            }
            string[] rawNodes = header.Split(':');
            string[] nodes = new string[rawNodes.Length];
            for (int i = 0; i < rawNodes.Length; i++)
            {
                string node = rawNodes[i];
                if (node.Length == 0)
                {
                    throw new ScpiException(-102, "Syntax error: empty mnemonic.");
                }
                int j = 0;
                while (j < node.Length && char.IsLetter(node, j)) j++;
                if (j == 0)
                {
                    throw new ScpiException(-102, "Syntax error: mnemonic must start with a letter.");
                }
                for (int k = j; k < node.Length; k++)
                {
                    if (!char.IsDigit(node, k))
                    {
                        throw new ScpiException(-102, "Syntax error: bad mnemonic suffix.");
                    }
                }
                nodes[i] = node.ToUpperInvariant();
            }
            return new ScpiCommand { Nodes = nodes, IsQuery = query, Params = SplitParams(rest) };
        }

        private static bool IsAlnum(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (!char.IsLetterOrDigit(text, i)) return false;
            }
            return true;
        }

        private static string[] SplitParams(string rest)
        {
            if (rest.Length == 0) return new string[0];
            string[] parts = rest.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = parts[i].Trim();
                if (parts[i].Length == 0)
                {
                    throw new ScpiException(-102, "Syntax error: empty parameter.");
                }
            }
            return parts;
        }
    }

    /// <summary>LX-01: optional extension interface for instruments that
    /// report per-channel engineering units ("V", "A", ...).</summary>
    public interface IScpiUnitProvider
    {
        string GetChannelUnit(int channel1Based);
    }

    /// <summary>The SCPI engine: registration table, mnemonic matching and
    /// the standard error queue around one IScpiInstrument.</summary>
    public sealed class ScpiEngine
    {
        /// <summary>The SCPI version this layer speaks.</summary>
        public const string ScpiVersion = "1999.0";
        private const int ErrorQueueCapacity = 256;
        /// <summary>The SCPI NR3 encoding of "not measurable" (NaN).</summary>
        public const string NotMeasurable = "9.91E+307";
        /// <summary>R93 (S17a-06, his V2 report): the IEEE 488.2 EVENT
        /// STATUS REGISTER bits the engine tracks — *OPC sets bit 0,
        /// command errors (-1xx) set bit 5, execution errors (-2xx) bit
        /// 4, device/queue errors (-3xx) bit 3. *ESR? reads-and-clears;
        /// *STB? summarises (EAV + ESB); *CLS and *RST clear it.</summary>
        public const int EsrOpc = 1;
        public const int EsrDde = 8;
        public const int EsrExe = 16;
        public const int EsrCme = 32;

        private sealed class Registration
        {
            public string[] CanonicalNodes;   // mixed-case long forms; '#' = numeric-suffix slot
            public bool IsQuery;
            public Func<ScpiCommand, string> Handler;
        }

        private sealed class ScpiErrorEntry
        {
            public readonly int Code;
            public readonly string Message;

            public ScpiErrorEntry(int code, string message)
            {
                Code = code;
                Message = message;
            }
        }

        private readonly IScpiInstrument _instrument;
        private readonly List<Registration> _registrations = new List<Registration>();
        private readonly List<ScpiErrorEntry> _errors = new List<ScpiErrorEntry>();
        private int _esr;   // R93 (S17a-06): the event status register (EsrOpc/EsrDde/EsrExe/EsrCme bits)

        public ScpiEngine(IScpiInstrument instrument)
        {
            if (instrument == null) throw new ArgumentNullException("instrument");
            _instrument = instrument;
            RegisterCommon();
            RegisterSystem();
            RegisterAcquire();
            RegisterMeasure();
        }

        /// <summary>Errors queued and not yet read (the console badge).</summary>
        public int PendingErrorCount
        {
            get { return _errors.Count; }
        }

        /// <summary>Queue a transport-level SCPI error (e.g. -110 execution interrupted) so SYST:ERR? and *STB? reflect it.</summary>
        public void QueueTransportError(int code, string message)
        {
            QueueError(code, message);
        }

        /// <summary>Execute one command line (supports IEEE 488.2 compound ';' chains). Returns the response text for
        /// queries, null for commands and rejected lines — errors are
        /// ALWAYS queued, never thrown.</summary>
        public string Execute(string line)
        {
            if (line == null) return null;
            string trimmed = line.Trim();
            if (trimmed.Length == 0) return null;

            string[] parts = trimmed.Split(';');
            if (parts.Length == 1) return ExecuteSingle(parts[0], null);

            var responses = new List<string>();
            string[] lastPrefixNodes = null;
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.Length == 0)
                {
                    QueueError(-102, "Syntax error: empty command segment in compound line.");
                    continue;
                }
                ScpiCommand parsed;
                string res = ExecuteSingle(part, lastPrefixNodes, out parsed);
                if (res != null) responses.Add(res);
                if (parsed != null && !parsed.IsCommon && parsed.Nodes != null && parsed.Nodes.Length > 1)
                {
                    lastPrefixNodes = new string[parsed.Nodes.Length - 1];
                    Array.Copy(parsed.Nodes, 0, lastPrefixNodes, 0, parsed.Nodes.Length - 1);
                }
                else if (parsed != null && (parsed.IsCommon || part.StartsWith(":", StringComparison.Ordinal)))
                {
                    if (parsed.IsCommon) lastPrefixNodes = null;
                }
            }
            return responses.Count > 0 ? string.Join(";", responses) : null;
        }

        private string ExecuteSingle(string line, string[] relativePrefix)
        {
            ScpiCommand ignored;
            return ExecuteSingle(line, relativePrefix, out ignored);
        }

        private string ExecuteSingle(string line, string[] relativePrefix, out ScpiCommand command)
        {
            command = null;
            string trimmed = line == null ? "" : line.Trim();
            bool explicitRoot = trimmed.StartsWith(":", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal);
            try
            {
                command = ScpiParser.Parse(trimmed);
            }
            catch (ScpiException ex)
            {
                QueueError(ex.Code, ex.Message);
                return null;
            }
            if (command == null) return null;   // blank line: no-op, no error

            // IEEE 488.2 compound relative path: if segment has no leading ':' or '*',
            // try matching as-is first (root), and if no registration matches, try prepending relativePrefix.
            string res;
            if (TryDispatch(command, out res)) return res;

            if (!explicitRoot && !command.IsCommon && relativePrefix != null && relativePrefix.Length > 0)
            {
                var relNodes = new string[relativePrefix.Length + command.Nodes.Length];
                Array.Copy(relativePrefix, 0, relNodes, 0, relativePrefix.Length);
                Array.Copy(command.Nodes, 0, relNodes, relativePrefix.Length, command.Nodes.Length);
                var relCmd = new ScpiCommand
                {
                    Nodes = relNodes,
                    IsQuery = command.IsQuery,
                    Params = command.Params,
                    IsCommon = false
                };
                if (TryDispatch(relCmd, out res))
                {
                    command = relCmd;
                    return res;
                }
            }

            QueueError(-113, "Undefined header: " + line);
            return null;
        }

        private bool TryDispatch(ScpiCommand command, out string result)
        {
            result = null;
            foreach (Registration registration in _registrations)
            {
                if (!Matches(registration, command)) continue;
                if (registration.IsQuery != command.IsQuery)
                {
                    continue;
                }
                try
                {
                    result = registration.Handler(command);
                    return true;
                }
                catch (ScpiException ex)
                {
                    QueueError(ex.Code, ex.Message);
                    result = null;
                    return true;
                }
                catch (Exception ex)
                {
                    QueueError(-200, "Execution error: " + ex.Message);
                    result = null;
                    return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------
        // Registration
        // ------------------------------------------------------------------
        private void Register(string canonicalHeader, Func<ScpiCommand, string> handler)
        {
            bool query = canonicalHeader.EndsWith("?", StringComparison.Ordinal);
            if (query) canonicalHeader = canonicalHeader.Substring(0, canonicalHeader.Length - 1);
            _registrations.Add(new Registration
            {
                CanonicalNodes = canonicalHeader.Split(':'),
                IsQuery = query,
                Handler = handler
            });
        }

        private void RegisterCommon()
        {
            Register("*IDN?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                return _instrument.Identity();
            });
            Register("*CLS", delegate
            {
                _errors.Clear();
                _esr = 0;   // R93 (S17a-06): *CLS clears the event register with the queue (IEEE 488.2)
                _instrument.Clear();
                return null;
            });
            Register("*OPC?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                return "1";
            });
            // R93 (S17a-06, his catch): the IEEE 488.2 base was incomplete —
            // a standard VISA bench (NI-MAX after *CLS) asked *ESR?/*STB?
            // and ate -113s on the STATUS queries themselves. The family:
            Register("*OPC", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                _esr |= EsrOpc;   // the standard's pair: the COMMAND sets the bit, the QUERY answers 1
                return null;
            });
            Register("*ESR?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                int value = _esr;   // read-and-clear (IEEE 488.2)
                _esr = 0;
                return value.ToString(CultureInfo.InvariantCulture);
            });
            Register("*STB?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                // a LIVE summary (clears nothing): EAV (bit 2 -> 4) while
                // the queue holds errors, ESB (bit 5 -> 32) while any event
                // bit stands.
                int stb = 0;
                if (_errors.Count > 0) stb |= 4;
                if (_esr != 0) stb |= 32;
                return stb.ToString(CultureInfo.InvariantCulture);
            });
            Register("*RST", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                // the device reset: the queue and the event register die,
                // the instrument's advisory Clear rides (the v1 surface).
                _errors.Clear();
                _esr = 0;
                _instrument.Clear();
                return null;
            });
        }

        private void RegisterSystem()
        {
            Register("SYSTem:VERSion?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                return ScpiVersion;
            });
            Register("SYSTem:ERRor?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                if (_errors.Count == 0) return "0,\"No error\"";
                ScpiErrorEntry entry = _errors[0];
                _errors.RemoveAt(0);
                return entry.Code.ToString(CultureInfo.InvariantCulture) + ",\"" + entry.Message + "\"";
            });
            Register("SYSTem:ERRor:COUNt?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                // R93 (S17a-06): the VISA-bench status query — how many
                // errors the queue holds, without draining one by one.
                return _errors.Count.ToString(CultureInfo.InvariantCulture);
            });
            Register("SYSTem:ERRor:ALL?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                // R93 (S17a-06): the whole queue in one answer — every
                // entry in FIFO order, ;-joined, drained by the read (the
                // ALL semantic); the empty queue answers the standard's
                // "0,No error". The per-entry messages are already clamped
                // at the queue (the log-bound law), so the joined answer
                // stays bounded.
                if (_errors.Count == 0) return "0,\"No error\"";
                string[] parts = new string[_errors.Count];
                for (int i = 0; i < _errors.Count; i++)
                {
                    parts[i] = _errors[i].Code.ToString(CultureInfo.InvariantCulture)
                        + ",\"" + _errors[i].Message + "\"";
                }
                _errors.Clear();
                return string.Join(";", parts);
            });
        }

        private void RegisterAcquire()
        {
            Register("ACQuire:SRATe", delegate(ScpiCommand c)
            {
                double hz = RequireNumber(c.Params);
                if (double.IsNaN(hz) || double.IsInfinity(hz) || hz <= 0)
                {
                    throw new ScpiException(-222, "Data out of range: sample rate must be > 0.");
                }
                _instrument.SetSampleRate(hz);
                return null;
            });
            Register("ACQuire:SRATe?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                return FormatNumber(_instrument.GetSampleRate());
            });
            Register("ACQuire:RUN", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                _instrument.Run();
                return null;
            });
            Register("ACQuire:STOP", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                _instrument.Stop();
                return null;
            });
            Register("ACQuire:STATe?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                return _instrument.IsRunning() ? "RUN" : "STOP";
            });
            Register("ACQuire:CHANnel#:ENABle", delegate(ScpiCommand c)
            {
                int channel = RequireSuffixChannel(c, _instrument.ChannelCount);
                _instrument.SetChannelEnabled(channel, RequireOnOff(c.Params));
                return null;
            });
            Register("ACQuire:CHANnel#:ENABle?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                int channel = RequireSuffixChannel(c, _instrument.ChannelCount);
                return _instrument.IsChannelEnabled(channel) ? "1" : "0";
            });
            Register("ACQuire:CHANnel#:UNIT?", delegate(ScpiCommand c)
            {
                RequireNoParams(c.Params);
                int channel = RequireSuffixChannel(c, _instrument.ChannelCount);
                var unitProvider = _instrument as IScpiUnitProvider;
                string u = unitProvider != null ? unitProvider.GetChannelUnit(channel) : "V";
                return Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(u);
            });
        }

        private void EnsureChannelQuantity(int channel, string expectedUnit, string altHint)
        {
            var unitProvider = _instrument as IScpiUnitProvider;
            if (unitProvider == null) return;
            string actual = Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(unitProvider.GetChannelUnit(channel));
            if (!string.Equals(actual, expectedUnit, StringComparison.OrdinalIgnoreCase))
            {
                throw new ScpiException(-222, "Channel " + channel + " unit is " + actual + "; use " + altHint + ".");
            }
        }

        private void RegisterMeasure()
        {
            Register("MEASure:VOLTage:DC?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "V", "MEASure:CURRent:DC?");
                return FormatNumber(_instrument.Measure(ch).Mean);
            });
            Register("MEASure:VOLTage:AC?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "V", "MEASure:CURRent:AC?");
                ScpiMeasurement m = _instrument.Measure(ch);
                double variance = m.Rms * m.Rms - m.Mean * m.Mean;
                return FormatNumber(variance <= 0 ? 0.0 : Math.Sqrt(variance));
            });
            Register("MEASure:VOLTage:MAXimum?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "V", "MEASure:CURRent:MAXimum?");
                return FormatNumber(_instrument.Measure(ch).Max);
            });
            Register("MEASure:VOLTage:MINimum?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "V", "MEASure:CURRent:MINimum?");
                return FormatNumber(_instrument.Measure(ch).Min);
            });
            Register("MEASure:VOLTage:PTPeak?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "V", "MEASure:CURRent:PTPeak?");
                return FormatNumber(_instrument.Measure(ch).Vpp);
            });
            Register("MEASure:CURRent:DC?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "A", "MEASure:VOLTage:DC?");
                return FormatNumber(_instrument.Measure(ch).Mean);
            });
            Register("MEASure:CURRent:AC?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "A", "MEASure:VOLTage:AC?");
                ScpiMeasurement m = _instrument.Measure(ch);
                double variance = m.Rms * m.Rms - m.Mean * m.Mean;
                return FormatNumber(variance <= 0 ? 0.0 : Math.Sqrt(variance));
            });
            Register("MEASure:CURRent:MAXimum?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "A", "MEASure:VOLTage:MAXimum?");
                return FormatNumber(_instrument.Measure(ch).Max);
            });
            Register("MEASure:CURRent:MINimum?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "A", "MEASure:VOLTage:MINimum?");
                return FormatNumber(_instrument.Measure(ch).Min);
            });
            Register("MEASure:CURRent:PTPeak?", delegate(ScpiCommand c)
            {
                int ch = RequireChannelParam(c, _instrument.ChannelCount);
                EnsureChannelQuantity(ch, "A", "MEASure:VOLTage:PTPeak?");
                return FormatNumber(_instrument.Measure(ch).Vpp);
            });
            Register("MEASure:FREQuency?", delegate(ScpiCommand c)
            {
                return FormatNumber(_instrument.Measure(RequireChannelParam(c, _instrument.ChannelCount)).FrequencyHz);
            });
        }

        // ------------------------------------------------------------------
        // Matching
        // ------------------------------------------------------------------
        private bool Matches(Registration registration, ScpiCommand command)
        {
            if (registration.CanonicalNodes.Length != command.Nodes.Length) return false;
            bool common = registration.CanonicalNodes[0].Length > 0
                && registration.CanonicalNodes[0][0] == '*';
            if (common != command.IsCommon) return false;

            command.NumericSuffix = -1;
            for (int i = 0; i < registration.CanonicalNodes.Length; i++)
            {
                string canonical = registration.CanonicalNodes[i];
                bool suffixSlot = canonical.Length > 0 && canonical[canonical.Length - 1] == '#';
                // The parser upper-cases every input node; the SAME
                // transform applies to the reference before comparing
                // (catch #20: the mixed-case canonical made every LONG
                // form mismatch while short forms accidentally matched).
                string canonicalUpper = (suffixSlot
                    ? canonical.Substring(0, canonical.Length - 1)
                    : canonical).ToUpperInvariant();

                string input = command.Nodes[i];
                string stem;
                int suffix;
                SplitSuffix(input, out stem, out suffix);

                if (common)
                {
                    // Common commands match exactly (no short forms).
                    if (stem != canonicalUpper || suffix != -1) return false;
                    continue;
                }
                if (suffixSlot)
                {
                    if (suffix < 0) return false;          // the channel selector is required
                }
                else if (suffix >= 0)
                {
                    return false;                          // suffix where none is registered
                }
                if (!MatchesNode(stem, canonicalUpper)) return false;
                if (suffixSlot) command.NumericSuffix = suffix;
            }
            return true;
        }

        private static bool MatchesNode(string inputStem, string canonicalLongUpper)
        {
            if (inputStem == canonicalLongUpper) return true;
            return inputStem == ShortForm(canonicalLongUpper);
        }

        /// <summary>The SCPI short form: first four letters, or first three
        /// when the fourth is a vowel (ERRor->ERR, MAXimum->MAX).</summary>
        public static string ShortForm(string longUpper)
        {
            if (longUpper.Length <= 4) return longUpper;
            char fourth = longUpper[3];
            if (fourth == 'A' || fourth == 'E' || fourth == 'I' || fourth == 'O' || fourth == 'U')
            {
                return longUpper.Substring(0, 3);
            }
            return longUpper.Substring(0, 4);
        }

        private static void SplitSuffix(string node, out string stem, out int suffix)
        {
            int i = node.Length;
            while (i > 0 && node[i - 1] >= '0' && node[i - 1] <= '9') i--;
            stem = node.Substring(0, i);
            suffix = -1;
            if (i < node.Length)
            {
                int value;
                if (!int.TryParse(node.Substring(i), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value))
                {
                    return;   // absurdly long digit run: leave -1, stems won't match
                }
                suffix = value;
            }
        }

        // ------------------------------------------------------------------
        // Parameter helpers (handlers call these; they throw the honest code)
        // ------------------------------------------------------------------
        private static double RequireNumber(string[] parameters)
        {
            RequireArity(parameters, 1);
            double value;
            if (!double.TryParse(parameters[0], NumberStyles.Float,
                CultureInfo.InvariantCulture, out value))
            {
                throw new ScpiException(-121, "Invalid character in number: " + parameters[0]);
            }
            return value;
        }

        private static bool RequireOnOff(string[] parameters)
        {
            RequireArity(parameters, 1);
            string token = parameters[0].ToUpperInvariant();
            if (token == "1" || token == "ON") return true;
            if (token == "0" || token == "OFF") return false;
            throw new ScpiException(-108, "Parameter not allowed: " + parameters[0]
                + " (need ON, OFF, 1 or 0).");
        }

        /// <summary>Queries and commands that take no parameter reject any.</summary>
        private static void RequireNoParams(string[] parameters)
        {
            if (parameters.Length > 0)
            {
                throw new ScpiException(-108, "Parameter not allowed: this command takes no parameter.");
            }
        }

        private static void RequireArity(string[] parameters, int count)
        {
            if (parameters.Length < count)
            {
                throw new ScpiException(-109, "Missing parameter.");
            }
            if (parameters.Length > count)
            {
                throw new ScpiException(-108, "Parameter not allowed: expected "
                    + count.ToString(CultureInfo.InvariantCulture) + ", got "
                    + parameters.Length.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }

        /// <summary>Channel from the mnemonic suffix (CHANnel3), validated.</summary>
        private static int RequireSuffixChannel(ScpiCommand command, int channelCount)
        {
            int channel = command.NumericSuffix;
            if (channel < 1 || channel > channelCount)
            {
                throw new ScpiException(-222, "Data out of range: channel "
                    + channel.ToString(CultureInfo.InvariantCulture)
                    + " does not exist (1.." + channelCount.ToString(CultureInfo.InvariantCulture) + ").");
            }
            return channel;
        }

        /// <summary>Channel from a parameter ("CH3" or "3"), validated.</summary>
        private static int RequireChannelParam(ScpiCommand command, int channelCount)
        {
            RequireArity(command.Params, 1);
            string token = command.Params[0].ToUpperInvariant();
            if (token.Length > 2 && token[0] == 'C' && token[1] == 'H')
            {
                token = token.Substring(2);
            }
            int channel;
            if (!int.TryParse(token, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out channel)
                || channel < 1 || channel > channelCount)
            {
                throw new ScpiException(-222, "Data out of range: channel '"
                    + command.Params[0] + "' does not exist (1.."
                    + channelCount.ToString(CultureInfo.InvariantCulture) + ").");
            }
            return channel;
        }

        /// <summary>SCPI NR3 number formatting (invariant; NaN/Inf = not measurable).</summary>
        public static string FormatNumber(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return NotMeasurable;
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------
        // The error queue
        // ------------------------------------------------------------------
        private void QueueError(int code, string message)
        {
            // R93 (S17a-05): the log-bound law rides the queue too — the
            // queue is a log-like surface (SYST:ERR?/ALL? echo it), so an
            // echoed 64 KiB junk header never explodes the response.
            if (message != null && message.Length > 256)
            {
                message = message.Substring(0, 253) + "...";
            }
            if (_errors.Count >= ErrorQueueCapacity)
            {
                // IEEE 488.2: when full, the newest entry is lost and
                // replaced by the queue-overflow marker.
                _errors[_errors.Count - 1] = new ScpiErrorEntry(-350, "Queue overflow");
                _esr |= EsrDde;   // R93: -3xx is the device/queue-error class
                return;
            }
            _errors.Add(new ScpiErrorEntry(code, message));
            // R93 (S17a-06): the event register's own law — command errors
            // (-1xx) set CME, device/queue errors (-3xx) set DDE, the rest
            // (-2xx and unknown families) set EXE.
            if (code <= -100 && code > -200) _esr |= EsrCme;
            else if (code <= -300 && code > -400) _esr |= EsrDde;
            else _esr |= EsrExe;
        }
    }
}
