// =====================================================================
// ENF OcsFFT — Core / Automation / TestSequence.cs
// ---------------------------------------------------------------------------
// R120 (Epoch 3.2): YAML test sequences — "tests live in Git, diff
// cleanly, run anywhere". A sequence ACQUIRES (a deterministic
// simulation), MEASURES (the live-measurement engine), ASSERTS (named
// values or literals) and MASKS (the R119 waveform mask) — the ATE loop
// on the ENF stack.
//
// Document shape (the documented v1 surface — see YamlSubset for the syntax):
//
//   name: sine-check
//   rate: 100000          # sample rate, > 0 (default 100000)
//   samples: 10000        # samples per acquisition (default 10000)
//   stop-on-fail: false   # halt at the first failing step (default false)
//   steps:
//     - acquire:
//         channels: [ch1, ch2]
//         ch1.freq: 1000  # per-channel tone: freq/amp/offset/noise/
//         ch1.amp: 3.3    #   shape (sine|square|triangle|sawtooth)/duty
//     - measure: {channel: ch1, metric: vpp, as: vpp1}
//       # metrics: vpp mean rms min max frequency
//     - assert: {value: vpp1, op: ~=, limit: 6.6, tolerance: 0.001}
//       # ops: < <= > >= == != ~= (tolerance, default 1e-9)
//     - mask:
//         channel: ch1
//         segments:
//           - {start: 0.0, end: 0.001, min: -4.0, max: 4.0}
//     - report: {}                    # snapshot the run so far as HTML
//       # report: {path: D:\\reports\\run.html}  (absolute, .html/.htm)
//     - send: {text: *IDN?, checksum: none, terminator: lf}
//       # R175 (C3): talk to the WIRE (the serial console). checksum:
//       # none|sum8|xor8|crc16 (the C1 family); terminator:
//       # none|cr|lf|crlf. Needs a connected console - otherwise the
//       # step Errors honestly.
//     - expect: {contains: ENF, timeout_ms: 1000}
//       # wait for the pattern in the response (100..60000 ms). A
//       # timeout is a FAIL; stop-on-fail applies like any fail.
//       # QUOTING RULE (the YamlSubset v1 contract): the subset does NOT
//       # do YAML quoting - a fully quote-wrapped text/contains value is
//       # REFUSED at load time (the quotes would otherwise ride the wire
//       # as content, a silent misparse). Write scalars unquoted.
//     - expect: {contains: SN, capture: serial}
//       # R179 (C3): EXPECT-MACROS — capture the matched response into a
//       # NAMED value (a plain identifier). The captured text is the
//       # accumulated response with outer whitespace trimmed (a real
//       # *IDN? answer ends with CRLF; the content stays verbatim). A
//       # second capture with the same name OVERWRITES (later steps see
//       # the newer value).
//     - send: {text: SET:SN {serial}}
//       # {name} substitutes the captured value at RUN time — the
//       # checksum covers the FINAL text (what actually goes on the
//       # wire). A reference that never captured ERRORS the step loudly
//       # (never sends literal braces). Braces that are not a plain
//       # identifier stay literal: '{"a": 1}' and '{9x}' pass through.
//       # HONEST LIMIT: a text cannot START with '{' (the YAML subset
//       # reads a leading brace as a flow mapping — it refuses loudly);
//       # prefix anything, e.g. x{serial}.
//     - assert: {text: serial, contains: SN}
//       # the TEXT assert (R179): compares a captured value instead of a
//       # measured number. op keys: contains | equals (exactly one); the
//       # pattern substitutes {name} references too. Never mix the text
//       # form with value/op/limit/tolerance — the load refuses it.
//
// Semantics (honest, documented):
//   * LOAD-TIME validation refuses everything the model does not define
//     (unknown keys/steps, bad channels/ops/metrics, duplicate value
//     names) — a sequence never misparses into a wrong test;
//   * an assert/mask FAIL is recorded and the run CONTINUES (unless
//     stop-on-fail); the remaining steps of a halted run are NotRun;
//   * a runner error (unknown value reference) marks that step Error and
//     the sequence verdict is a failure — nothing silent;
//   * the overall verdict: Passed == no Fail and no Error steps;
//   * a `report` step snapshots the run SO FAR (R121): the HTML derives
//     every count from the rows at that moment — later steps (and its
//     own row) are not in the snapshot. With `path` it also writes the
//     file (absolute path, .html/.htm — validated at load time).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>Step outcome.</summary>
    public enum SequenceStatus
    {
        Pass,
        Fail,
        Error,
        NotRun
    }

    /// <summary>One step's outcome row.</summary>
    public sealed class SequenceStepResult
    {
        public readonly int Index;
        public readonly string Kind;
        public readonly string Label;
        public SequenceStatus Status;
        public string Detail = "";

        public SequenceStepResult(int index, string kind, string label)
        {
            Index = index;
            Kind = kind;
            Label = label;
        }
    }

    /// <summary>The run outcome.</summary>
    public sealed class SequenceReport
    {
        public string Name = "";
        public double RateHz;
        public int Samples;
        public List<SequenceStepResult> Steps = new List<SequenceStepResult>();
        /// <summary>Named measured values, in measurement order (R121).</summary>
        public List<KeyValuePair<string, double>> Values =
            new List<KeyValuePair<string, double>>();
        /// <summary>HTML snapshots produced by `report` steps, in order (R121).</summary>
        public List<string> GeneratedReports = new List<string>();
        /// <summary>True when no step failed or errored.</summary>
        public bool Passed;
        public int FailCount;
        public int ErrorCount;

        public string Summary()
        {
            return (Name.Length > 0 ? Name + ": " : "") + (Passed ? "PASS" : "FAIL")
                + " — " + Steps.Count + " step(s), " + FailCount + " fail, " + ErrorCount + " error";
        }
    }

    /// <summary>
    /// R175 (C3): the wire the send/expect steps talk through. The engine
    /// never owns a port - the app injects the implementation (the serial
    /// console's service). Send pushes the payload out; WaitResponse
    /// returns the response text once it CONTAINS the pattern, or null on
    /// timeout (null IS the timeout - an empty-but-matched response is a
    /// pass).
    /// </summary>
    public interface ISequenceWire
    {
        /// <summary>Push the payload text out (one frame, as-is).</summary>
        void Send(string payloadText);

        /// <summary>Wait up to timeoutMs for a response containing the
        /// pattern; the matched response text, or null on timeout.</summary>
        string WaitResponse(string contains, int timeoutMs);
    }

    /// <summary>A synchronized acquisition supplied by an explicitly connected source.
    /// Channel arrays must cover the same time interval and contain exactly the requested samples.</summary>
    public sealed class SequenceAcquisition
    {
        public double SampleRateHz;
        public Dictionary<int, double[]> Channels = new Dictionary<int, double[]>();
        public string Provenance = "";
    }

    /// <summary>Live source implementation injected by the host. Implementations
    /// must refuse gaps, unsynchronized channels, stale sessions and unavailable data.</summary>
    public interface ISequenceAcquisitionSource
    {
        SequenceAcquisition Capture(int[] channels, int sampleCount, double sampleRateHz);
    }

    /// <summary>The parsed, validated sequence.</summary>
    public sealed class TestSequence
    {
        public string Name = "";
        public double RateHz = 100000.0;
        public int Samples = 10000;
        public bool StopOnFail;
        public List<object> Steps = new List<object>();

        /// <summary>Whether at least one acquire step requires an injected scope tap.</summary>
        public bool UsesScopeTap
        {
            get { foreach (AcquireStep step in Acquires) if (step.Source == "scope_tap") return true; return false; }
        }

        // ---- typed step views (built at load; never re-interpreted) ----
        internal List<AcquireStep> Acquires = new List<AcquireStep>();
        internal List<MeasureStep> Measures = new List<MeasureStep>();
        internal List<AssertStep> Asserts = new List<AssertStep>();
        internal List<MaskStep> Masks = new List<MaskStep>();
        internal List<ReportStep> Reports = new List<ReportStep>();
        internal List<SendStep> Sends = new List<SendStep>();
        internal List<ExpectStep> Expects = new List<ExpectStep>();

        public sealed class AcquireStep
        {
            public List<int> Channels = new List<int>();          // 0-based
            public string Source = "simulation";
            public Dictionary<int, double> Freq = new Dictionary<int, double>();
            public Dictionary<int, double> Amp = new Dictionary<int, double>();
            public Dictionary<int, double> Offset = new Dictionary<int, double>();
            public Dictionary<int, double> Noise = new Dictionary<int, double>();
        }

        public sealed class MeasureStep
        {
            public int Channel;
            public string Metric;
            public string ValueName;
        }

        public sealed class AssertStep
        {
            public string ValueRef;
            public string Op;
            public double Limit;
            public double Tolerance = 1e-9;
            /// <summary>R179 (C3): the TEXT assert form — the captured
            /// value to compare (empty = the numeric form).</summary>
            public string TextRef = "";
            /// <summary>The contains/equals pattern (substituted).</summary>
            public string TextPattern = "";
            /// <summary>True = equals, false = contains.</summary>
            public bool TextEquals;
        }

        /// <summary>R175 (C3): one wire send.</summary>
        public sealed class SendStep
        {
            public string Text = "";
            public CommandChecksumKind Checksum = CommandChecksumKind.None;
            public string Terminator = "\n";
        }

        /// <summary>R175 (C3): one wire expectation.</summary>
        public sealed class ExpectStep
        {
            public string Contains = "";
            public int TimeoutMs = 1000;
            /// <summary>R179 (C3): capture the matched response into this
            /// named value (empty = don't capture).</summary>
            public string Capture = "";
        }

        public sealed class MaskStep
        {
            public int Channel;
            public List<MaskSegment> Segments = new List<MaskSegment>();
        }

        public sealed class ReportStep
        {
            /// <summary>Empty = in-memory snapshot only (no disk write).</summary>
            public string Path = "";
        }

        /// <summary>Parse + validate YAML text into a runnable sequence.
        /// Throws ArgumentException with a plain-language message.</summary>
        public static TestSequence Load(string yamlText)
        {
            object root = YamlSubset.Parse(yamlText);
            var map = root as Dictionary<string, object>;
            if (map == null)
            {
                throw new ArgumentException("A sequence must be a mapping at the top level.");
            }
            var sequence = new TestSequence();
            foreach (KeyValuePair<string, object> entry in map)
            {
                switch (entry.Key)
                {
                    case "name":
                        sequence.Name = AsString(entry.Value, "name");
                        break;
                    case "rate":
                        sequence.RateHz = AsNumber(entry.Value, "rate");
                        break;
                    case "samples":
                        sequence.Samples = (int)AsNumber(entry.Value, "samples");
                        break;
                    case "stop-on-fail":
                        sequence.StopOnFail = AsBool(entry.Value, "stop-on-fail");
                        break;
                    case "steps":
                        ParseSteps(entry.Value, sequence);
                        break;
                    default:
                        throw new ArgumentException("Unknown top-level key '" + entry.Key
                            + "' (allowed: name, rate, samples, stop-on-fail, steps).");
                }
            }
            // R78 (S17a2-03, his V2 audit): rate must be FINITE and > 0 —
            // the old (rate <= 0) passed NaN (NaN <= 0 is False) and
            // +Infinity: a sequence armed at an infinite sample rate.
            if (!(sequence.RateHz > 0) || double.IsInfinity(sequence.RateHz))
            {
                throw new ArgumentException("rate must be finite and > 0.");
            }
            if (sequence.Samples < 1)
            {
                throw new ArgumentException("samples must be >= 1.");
            }
            if (sequence.Steps.Count == 0)
            {
                throw new ArgumentException("A sequence needs at least one step.");
            }
            return sequence;
        }

        // ------------------------------------------------------------------
        // step parsing (load-time, strict)
        // ------------------------------------------------------------------
        private static void ParseSteps(object value, TestSequence sequence)
        {
            var list = value as List<object>;
            if (list == null)
            {
                throw new ArgumentException("steps must be a list of steps.");
            }
            var valueNames = new HashSet<string>();
            for (int i = 0; i < list.Count; i++)
            {
                var stepMap = list[i] as Dictionary<string, object>;
                if (stepMap == null || stepMap.Count != 1)
                {
                    throw new ArgumentException("Step " + (i + 1) + " must be exactly one 'kind: …' mapping.");
                }
                foreach (KeyValuePair<string, object> step in stepMap)
                {
                    var body = step.Value as Dictionary<string, object>;
                    if (body == null)
                    {
                        throw new ArgumentException("Step " + (i + 1) + " ('" + step.Key
                            + "') needs an indented body.");
                    }
                    switch (step.Key)
                    {
                        case "acquire":
                            ParseAcquire(body, i, sequence);
                            break;
                        case "measure":
                            ParseMeasure(body, i, sequence, valueNames);
                            break;
                        case "assert":
                            ParseAssert(body, i, sequence);
                            break;
                        case "mask":
                            ParseMask(body, i, sequence);
                            break;
                        case "report":
                            ParseReport(body, i, sequence);
                            break;
                        case "send":
                            ParseSend(body, i, sequence);
                            break;
                        case "expect":
                            ParseExpect(body, i, sequence);
                            break;
                        default:
                            throw new ArgumentException("Step " + (i + 1) + ": unknown step kind '"
                                + step.Key + "' (allowed: acquire, measure, assert, mask, report, send, expect).");
                    }
                    sequence.Steps.Add(step.Key);
                }
            }
        }

        /// <summary>Absolute in the sense the SEQUENCE means, independent of the
        /// host that parses it: a Windows drive root, a UNC share, or a POSIX
        /// root. Path.IsPathRooted alone is wrong here because it consults the
        /// current platform (see the call site).</summary>
        private static bool IsAbsolutePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path[0] == '/' || path[0] == '\\') return true;   // POSIX root or UNC preamble
            if (System.IO.Path.IsPathRooted(path)) return true;    // the host agrees
            // A drive letter in ANY letter case, with the colon the format
            // requires. "C:run.html" is drive-relative, not absolute, so the
            // separator is required after the colon.
            if (path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':'
                && (path[2] == '\\' || path[2] == '/'))
            {
                return true;
            }
            return false;
        }

        /// <summary>The extension of a SEQUENCE path, taken from the last dot in
        /// the final segment -- host-independent, so "D:\\a\\run.html" answers
        /// ".html" on Linux too.</summary>
        private static string PathExtension(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int slash = path.LastIndexOfAny(new[] { '/', '\\' });
            int dot = path.LastIndexOf('.');
            if (dot <= slash || dot < 0) return "";
            return path.Substring(dot);
        }

        private static void ParseReport(Dictionary<string, object> body, int index,
            TestSequence sequence)
        {
            var step = new ReportStep();
            foreach (KeyValuePair<string, object> entry in body)
            {
                if (entry.Key == "path")
                {
                    step.Path = AsString(entry.Value, "path").Trim();
                    continue;
                }
                throw new ArgumentException("report step " + (index + 1) + ": unknown key '"
                    + entry.Key + "' (allowed: path).");
            }
            if (step.Path.Length > 0)
            {
                // paths are validated at LOAD time (fail fast, honest);
                // System.IO.Path is fully qualified on purpose — the step's
                // `Path` field must not shadow the type name.
                //
                // Round الف fix: Path.IsPathRooted is HOST-dependent. On Linux
                // and macOS "D:\\reports\\run.html" is not rooted, so a valid
                // Windows sequence would be rejected by any batch/CI/cross
                // build, and GetExtension returns "" for the same reason --
                // "run.html" would be read as extensionless. A sequence file
                // means the same thing whichever machine reads it, so the
                // test is made explicit: a drive letter, a UNC share, or a
                // POSIX root all count as absolute, and the extension is taken
                // from the last dot rather than from the host's separator.
                if (!IsAbsolutePath(step.Path))
                {
                    throw new ArgumentException("report step " + (index + 1)
                        + ": path must be absolute (e.g. D:\\reports\\run.html).");
                }
                string extension = PathExtension(step.Path).ToLowerInvariant();
                if (extension != ".html" && extension != ".htm")
                {
                    throw new ArgumentException("report step " + (index + 1)
                        + ": path must end in .html or .htm.");
                }
            }
            sequence.Reports.Add(step);
        }

        // ------------------------------------------------------------------
        // R175 (C3): the wire steps
        // ------------------------------------------------------------------
        private static void ParseSend(Dictionary<string, object> body, int index,
            TestSequence sequence)
        {
            var step = new SendStep();
            foreach (KeyValuePair<string, object> entry in body)
            {
                if (entry.Key == "text")
                {
                    step.Text = AsString(entry.Value, "text").Trim();
                    continue;
                }
                if (entry.Key == "checksum")
                {
                    string name = AsString(entry.Value, "checksum").Trim().ToLowerInvariant();
                    switch (name)
                    {
                        case "none": step.Checksum = CommandChecksumKind.None; break;
                        case "sum8": step.Checksum = CommandChecksumKind.Sum8; break;
                        case "xor8": step.Checksum = CommandChecksumKind.Xor8; break;
                        case "crc16": step.Checksum = CommandChecksumKind.Crc16; break;
                        default:
                            throw new ArgumentException("send step " + (index + 1)
                                + ": checksum must be none, sum8, xor8 or crc16 (got '"
                                + name + "').");
                    }
                    continue;
                }
                if (entry.Key == "terminator")
                {
                    string name = AsString(entry.Value, "terminator").Trim().ToLowerInvariant();
                    switch (name)
                    {
                        case "none": step.Terminator = ""; break;
                        case "cr": step.Terminator = "\r"; break;
                        case "lf": step.Terminator = "\n"; break;
                        case "crlf": step.Terminator = "\r\n"; break;
                        default:
                            throw new ArgumentException("send step " + (index + 1)
                                + ": terminator must be none, cr, lf or crlf (got '"
                                + name + "').");
                    }
                    continue;
                }
                throw new ArgumentException("send step " + (index + 1) + ": unknown key '"
                    + entry.Key + "' (allowed: text, checksum, terminator).");
            }
            if (step.Text.Length >= 2 && step.Text[0] == '"' && step.Text[step.Text.Length - 1] == '"')
            {
                // R175c: the YamlSubset does not do YAML quoting - the
                // quotes would ride the wire as CONTENT (a silent
                // misparse). Refused loudly, never sent.
                throw new ArgumentException("send step " + (index + 1)
                    + ": quoted scalars are not supported by the YAML subset - write the text unquoted"
                    + " (e.g. text: *IDN?), the quotes are not content.");
            }
            if (step.Text.Length == 0)
            {
                throw new ArgumentException("send step " + (index + 1)
                    + ": 'text' is required (non-empty).");
            }
            sequence.Sends.Add(step);
        }

        private static void ParseExpect(Dictionary<string, object> body, int index,
            TestSequence sequence)
        {
            var step = new ExpectStep();
            foreach (KeyValuePair<string, object> entry in body)
            {
                if (entry.Key == "contains")
                {
                    step.Contains = AsString(entry.Value, "contains");
                    continue;
                }
                if (entry.Key == "timeout_ms")
                {
                    double ms = AsNumber(entry.Value, "timeout_ms");
                    if (ms != Math.Floor(ms) || ms < 100 || ms > 60000)
                    {
                        throw new ArgumentException("expect step " + (index + 1)
                            + ": timeout_ms must be a whole number 100..60000 (got "
                            + ms.ToString("R", CultureInfo.InvariantCulture) + ").");
                    }
                    step.TimeoutMs = (int)ms;
                    continue;
                }
                if (entry.Key == "capture")
                {
                    // R179 (C3): the matched response becomes a named value
                    string name = AsString(entry.Value, "capture").Trim();
                    if (name.Length >= 2 && name[0] == '"' && name[name.Length - 1] == '"')
                    {
                        // see ParseSend - the quotes would ride as content
                        throw new ArgumentException("expect step " + (index + 1)
                            + ": quoted scalars are not supported by the YAML subset - write the name unquoted"
                            + " (e.g. capture: serial), the quotes are not content.");
                    }
                    if (!IsCaptureName(name))
                    {
                        throw new ArgumentException("expect step " + (index + 1)
                            + ": capture must be a plain name (letters, digits, underscore;"
                            + " not starting with a digit) - got '" + name + "'.");
                    }
                    step.Capture = name;
                    continue;
                }
                throw new ArgumentException("expect step " + (index + 1) + ": unknown key '"
                    + entry.Key + "' (allowed: contains, timeout_ms, capture).");
            }
            if (step.Contains.Length >= 2 && step.Contains[0] == '"' && step.Contains[step.Contains.Length - 1] == '"')
            {
                // R175c: see ParseSend - the quotes would become part of
                // the pattern and the expect could never match.
                throw new ArgumentException("expect step " + (index + 1)
                    + ": quoted scalars are not supported by the YAML subset - write the pattern unquoted"
                    + " (e.g. contains: ENF), the quotes are not content.");
            }
            if (step.Contains.Length == 0)
            {
                throw new ArgumentException("expect step " + (index + 1)
                    + ": 'contains' is required (non-empty).");
            }
            sequence.Expects.Add(step);
        }

        private static void ParseAcquire(Dictionary<string, object> body, int index,
            TestSequence sequence)
        {
            var step = new AcquireStep();
            foreach (KeyValuePair<string, object> entry in body)
            {
                if (entry.Key == "channels")
                {
                    var channels = entry.Value as List<object>;
                    if (channels == null || channels.Count == 0)
                    {
                        throw new ArgumentException("acquire step " + (index + 1)
                            + ": channels must be a non-empty list.");
                    }
                    // (catch #23: the loop variable must not share a name
                    //  with the `channel` local below — C# forbids the
                    //  enclosing-scope reuse, CS0136.)
                    foreach (object channelName in channels)
                    {
                        step.Channels.Add(ParseChannel(AsString(channelName, "channels")));
                    }
                    continue;
                }
                if (entry.Key == "source")
                {
                    step.Source = AsString(entry.Value, "source").Trim().ToLowerInvariant();
                    if (step.Source != "simulation" && step.Source != "scope_tap")
                        throw new ArgumentException("acquire step " + (index + 1) + ": source must be simulation or scope_tap.");
                    continue;
                }
                int dot = entry.Key.IndexOf('.');
                if (dot <= 0)
                {
                    throw new ArgumentException("acquire step " + (index + 1)
                        + ": unknown key '" + entry.Key + "' (allowed: source, channels, chN.freq/amp/offset/noise).");
                }
                int channel = ParseChannel(entry.Key.Substring(0, dot));
                string knob = entry.Key.Substring(dot + 1);
                double value = AsNumber(entry.Value, entry.Key);
                switch (knob)
                {
                    case "freq":
                        step.Freq[channel] = value;
                        break;
                    case "amp":
                        step.Amp[channel] = value;
                        break;
                    case "offset":
                        step.Offset[channel] = value;
                        break;
                    case "noise":
                        step.Noise[channel] = value;
                        break;
                    default:
                        throw new ArgumentException("acquire step " + (index + 1)
                            + ": unknown tone knob '" + entry.Key + "'.");
                }
            }
            if (step.Channels.Count == 0)
            {
                throw new ArgumentException("acquire step " + (index + 1)
                    + ": channels is required.");
            }
            if (step.Source == "scope_tap" && (step.Freq.Count != 0 || step.Amp.Count != 0 || step.Offset.Count != 0 || step.Noise.Count != 0))
                throw new ArgumentException("acquire step " + (index + 1) + ": simulated tone settings cannot be used with scope_tap.");
            if (new HashSet<int>(step.Channels).Count != step.Channels.Count)
                throw new ArgumentException("acquire step " + (index + 1) + ": duplicate channels are not allowed.");
            sequence.Acquires.Add(step);
        }

        private static void ParseMeasure(Dictionary<string, object> body, int index,
            TestSequence sequence, HashSet<string> valueNames)
        {
            string metric = null, valueName = null;
            int channel = -1;
            foreach (KeyValuePair<string, object> entry in body)
            {
                switch (entry.Key)
                {
                    case "channel":
                        channel = ParseChannel(AsString(entry.Value, "channel"));
                        break;
                    case "metric":
                        metric = AsString(entry.Value, "metric");
                        break;
                    case "as":
                        valueName = AsString(entry.Value, "as");
                        break;
                    default:
                        throw new ArgumentException("measure step " + (index + 1)
                            + ": unknown key '" + entry.Key + "' (allowed: channel, metric, as).");
                }
            }
            if (channel < 0 || metric == null || valueName == null)
            {
                throw new ArgumentException("measure step " + (index + 1)
                    + ": channel, metric and as are all required.");
            }
            if (metric != "vpp" && metric != "mean" && metric != "rms"
                && metric != "min" && metric != "max" && metric != "frequency")
            {
                throw new ArgumentException("measure step " + (index + 1) + ": unknown metric '"
                    + metric + "' (allowed: vpp, mean, rms, min, max, frequency).");
            }
            if (!valueNames.Add(valueName))
            {
                throw new ArgumentException("measure step " + (index + 1)
                    + ": value name '" + valueName + "' is already used.");
            }
            sequence.Measures.Add(new MeasureStep { Channel = channel, Metric = metric, ValueName = valueName });
        }

        private static void ParseAssert(Dictionary<string, object> body, int index,
            TestSequence sequence)
        {
            string valueRef = null, op = null;
            double limit = double.NaN, tolerance = 1e-9;
            bool hasValue = false, hasOp = false, hasLimit = false, hasTolerance = false;
            // R179 (C3): the TEXT assert form (a captured value compared
            // with contains/equals instead of a measured number)
            string textRef = null, textContains = null, textEquals = null;
            foreach (KeyValuePair<string, object> entry in body)
            {
                switch (entry.Key)
                {
                    case "value":
                        valueRef = AsString(entry.Value, "value");
                        hasValue = true;
                        break;
                    case "op":
                        op = AsString(entry.Value, "op");
                        hasOp = true;
                        break;
                    case "limit":
                        limit = AsNumber(entry.Value, "limit");
                        hasLimit = true;
                        break;
                    case "tolerance":
                        tolerance = AsNumber(entry.Value, "tolerance");
                        hasTolerance = true;
                        break;
                    case "text":
                        textRef = AsString(entry.Value, "text").Trim();
                        break;
                    case "contains":
                        textContains = AsString(entry.Value, "contains");
                        break;
                    case "equals":
                        textEquals = AsString(entry.Value, "equals");
                        break;
                    default:
                        throw new ArgumentException("assert step " + (index + 1)
                            + ": unknown key '" + entry.Key + "' (allowed: value, op, limit, tolerance, text, contains, equals).");
                }
            }
            if (textRef != null || textContains != null || textEquals != null)
            {
                // the text form: text + exactly one of contains/equals,
                // never mixed with the numeric keys
                bool numericKeys = hasValue || hasOp || hasLimit || hasTolerance;
                if (numericKeys)
                {
                    throw new ArgumentException("assert step " + (index + 1)
                        + ": the text assert takes text and contains-or-equals only -"
                        + " never mix it with value/op/limit/tolerance.");
                }
                if ((textContains != null) == (textEquals != null))
                {
                    throw new ArgumentException("assert step " + (index + 1)
                        + ": a text assert needs exactly one of contains or equals.");
                }
                if (textRef == null || textRef.Length == 0)
                {
                    throw new ArgumentException("assert step " + (index + 1)
                        + ": 'text' is required (the capture name to compare).");
                }
                if (!IsCaptureName(textRef))
                {
                    throw new ArgumentException("assert step " + (index + 1)
                        + ": text must be a plain capture name (letters, digits,"
                        + " underscore; not starting with a digit) - got '" + textRef + "'.");
                }
                string pattern = textContains != null ? textContains : textEquals;
                if (pattern.Length == 0)
                {
                    throw new ArgumentException("assert step " + (index + 1)
                        + ": the contains/equals pattern is required (non-empty).");
                }
                sequence.Asserts.Add(new AssertStep
                {
                    TextRef = textRef,
                    TextPattern = pattern,
                    TextEquals = textEquals != null
                });
                return;
            }
            if (valueRef == null || op == null || double.IsNaN(limit))
            {
                throw new ArgumentException("assert step " + (index + 1)
                    + ": value, op and limit are all required.");
            }
            if (op != "<" && op != "<=" && op != ">" && op != ">="
                && op != "==" && op != "!=" && op != "~=")
            {
                throw new ArgumentException("assert step " + (index + 1) + ": unknown op '" + op
                    + "' (allowed: < <= > >= == != ~=).");
            }
            // R78 (S17a2-03): tolerance must be FINITE and >= 0 — the old
            // (tolerance < 0) passed NaN (every later comparison False: the
            // assert silently "passed") and +Infinity.
            if (!(tolerance >= 0) || double.IsInfinity(tolerance))
            {
                throw new ArgumentException("assert step " + (index + 1) + ": tolerance must be finite and >= 0.");
            }
            if (double.IsInfinity(limit))
            {
                throw new ArgumentException("assert step " + (index + 1) + ": limit must be a finite number (NaN means absent).");
            }
            sequence.Asserts.Add(new AssertStep { ValueRef = valueRef, Op = op, Limit = limit, Tolerance = tolerance });
        }

        private static void ParseMask(Dictionary<string, object> body, int index,
            TestSequence sequence)
        {
            var step = new MaskStep();
            foreach (KeyValuePair<string, object> entry in body)
            {
                if (entry.Key == "channel")
                {
                    step.Channel = ParseChannel(AsString(entry.Value, "channel"));
                    continue;
                }
                if (entry.Key != "segments")
                {
                    throw new ArgumentException("mask step " + (index + 1)
                        + ": unknown key '" + entry.Key + "' (allowed: channel, segments).");
                }
                var segments = entry.Value as List<object>;
                if (segments == null || segments.Count == 0)
                {
                    throw new ArgumentException("mask step " + (index + 1)
                        + ": segments must be a non-empty list.");
                }
                foreach (object segment in segments)
                {
                    var fields = segment as Dictionary<string, object>;
                    if (fields == null)
                    {
                        throw new ArgumentException("mask step " + (index + 1)
                            + ": every segment must be a {start, end, min, max} mapping.");
                    }
                    step.Segments.Add(new MaskSegment
                    {
                        StartSeconds = RequireNumber(fields, "start", index),
                        EndSeconds = RequireNumber(fields, "end", index),
                        MinValue = RequireNumber(fields, "min", index),
                        MaxValue = RequireNumber(fields, "max", index)
                    });
                }
            }
            if (step.Channel < 0)
            {
                throw new ArgumentException("mask step " + (index + 1) + ": channel is required.");
            }
            sequence.Masks.Add(step);
        }

        // ------------------------------------------------------------------
        // the runner
        // ------------------------------------------------------------------
        public SequenceReport Run()
        {
            return Run(null);
        }

        /// <summary>R175 (C3): run with a wire - the send/expect steps
        /// talk through it; without one (the historical call) they Error
        /// honestly, never silently skip.</summary>
        public SequenceReport Run(ISequenceWire wire)
        {
            return Run(wire, null);
        }

        /// <summary>Run with an optional synchronized live scope source. Live
        /// acquisition errors rather than substituting simulated data.</summary>
        public SequenceReport Run(ISequenceWire wire, ISequenceAcquisitionSource scopeTap)
        {
            var report = new SequenceReport { Name = Name, RateHz = RateHz, Samples = Samples };
            var values = new Dictionary<string, double>();
            var acquired = new Dictionary<int, double[]>();
            // R179 (C3): the expect-macro store — captured response text
            // by name (a second capture overwrites; later steps
            // substitute {name} in sends, expects and text asserts)
            var captures = new Dictionary<string, string>();
            int acquireIndex = 0, measureIndex = 0, assertIndex = 0, maskIndex = 0,
                reportIndex = 0, sendIndex = 0, expectIndex = 0;
            bool halted = false;

            foreach (object kind in Steps)
            {
                int index = report.Steps.Count + 1;
                if (halted)
                {
                    report.Steps.Add(new SequenceStepResult(index, (string)kind, "—")
                    {
                        Status = SequenceStatus.NotRun,
                        Detail = "halted by stop-on-fail"
                    });
                    continue;
                }

                if ((string)kind == "acquire")
                {
                    AcquireStep step = Acquires[acquireIndex++];
                    var row = new SequenceStepResult(index, "acquire",
                        step.Channels.Count + " channel(s)");
                    try
                    {
                        acquired.Clear();
                        var next = new Dictionary<int, double[]>();
                        string sourceLabel;
                        if (step.Source == "scope_tap")
                        {
                            if (scopeTap == null) throw new InvalidOperationException("Scope Tap is not connected; no simulated data was substituted.");
                            SequenceAcquisition capture = scopeTap.Capture(step.Channels.ToArray(), Samples, RateHz);
                            if (capture == null || capture.Channels == null || capture.SampleRateHz != RateHz)
                                throw new InvalidOperationException("Scope Tap sample rate differs from the sequence rate, or acquisition is invalid.");
                            foreach (int channel in step.Channels)
                            {
                                double[] samples;
                                if (!capture.Channels.TryGetValue(channel, out samples) || samples == null || samples.Length != Samples)
                                    throw new InvalidOperationException("Scope Tap did not provide the exact requested sample count on every channel.");
                                next.Add(channel, samples);
                            }
                            sourceLabel = "scope tap" + (string.IsNullOrWhiteSpace(capture.Provenance) ? "" : " (" + capture.Provenance + ")");
                        }
                        else
                        {
                            foreach (int channel in step.Channels)
                            {
                                double freq = step.Freq.ContainsKey(channel) ? step.Freq[channel] : 1000.0;
                                double amp = step.Amp.ContainsKey(channel) ? step.Amp[channel] : 1.0;
                                double offset = step.Offset.ContainsKey(channel) ? step.Offset[channel] : 0.0;
                                double noise = step.Noise.ContainsKey(channel) ? step.Noise[channel] : 0.0;
                                var tone = new Tone(freq, amp, 0.0, WaveShape.Sine, 0.5);
                                var generator = new SignalGenerator(RateHz, new[] { tone }, noise, offset,
                                    0x454E46 + channel);
                                next.Add(channel, generator.Generate(Samples));
                            }
                            sourceLabel = "simulation";
                        }
                        acquired = next;
                        row.Status = SequenceStatus.Pass;
                        row.Detail = sourceLabel + ": " + Samples.ToString(CultureInfo.InvariantCulture) + " samples @ "
                            + RateHz.ToString("0.#", CultureInfo.InvariantCulture) + " Hz";
                    }
                    catch (Exception ex)
                    {
                        row.Status = SequenceStatus.Error;
                        row.Detail = ex.Message;
                    }
                    report.Steps.Add(row);
                }
                else if ((string)kind == "measure")
                {
                    MeasureStep step = Measures[measureIndex++];
                    var row = new SequenceStepResult(index, "measure", step.ValueName);
                    double[] samples;
                    if (!acquired.TryGetValue(step.Channel, out samples))
                    {
                        row.Status = SequenceStatus.Error;
                        row.Detail = "channel ch" + (step.Channel + 1) + " has no acquisition yet";
                    }
                    else
                    {
                        var measurements = new RunningMeasurements();
                        measurements.Add(samples);
                        double value = MetricOf(measurements, step.Metric, RateHz);
                        values[step.ValueName] = value;
                        report.Values.Add(new KeyValuePair<string, double>(step.ValueName, value));
                        row.Status = SequenceStatus.Pass;
                        row.Detail = step.ValueName + " = "
                            + value.ToString("R", CultureInfo.InvariantCulture);
                    }
                    report.Steps.Add(row);
                }
                else if ((string)kind == "assert")
                {
                    AssertStep step = Asserts[assertIndex++];
                    if (step.TextRef.Length > 0)
                    {
                        // R179 (C3): the TEXT assert — a captured value
                        // compared with contains/equals (substituted)
                        var textRow = new SequenceStepResult(index, "assert",
                            "text " + step.TextRef + " " + (step.TextEquals ? "equals" : "contains")
                            + " '" + TruncateText(step.TextPattern, 40) + "'");
                        string captured;
                        if (!captures.TryGetValue(step.TextRef, out captured))
                        {
                            textRow.Status = SequenceStatus.Error;
                            textRow.Detail = "unknown capture '" + step.TextRef
                                + "' (expect it with capture: first)";
                        }
                        else
                        {
                            string unknownName;
                            string pattern = Substitute(step.TextPattern, captures, out unknownName);
                            if (pattern == null)
                            {
                                textRow.Status = SequenceStatus.Error;
                                textRow.Detail = "unknown capture '{" + unknownName
                                    + "}' in the pattern (expect it with capture: first)";
                            }
                            else if (step.TextEquals)
                            {
                                textRow.Status = captured == pattern ? SequenceStatus.Pass : SequenceStatus.Fail;
                                textRow.Detail = captured == pattern
                                    ? "text " + step.TextRef + " equals '" + TruncateText(pattern, 40) + "'"
                                    : "'" + TruncateText(captured, 40) + "' != '" + TruncateText(pattern, 40) + "'";
                            }
                            else
                            {
                                bool hit = captured.IndexOf(pattern, StringComparison.Ordinal) >= 0;
                                textRow.Status = hit ? SequenceStatus.Pass : SequenceStatus.Fail;
                                textRow.Detail = hit
                                    ? "text " + step.TextRef + " contains '" + TruncateText(pattern, 40)
                                    + "' — got '" + TruncateText(captured, 40) + "'"
                                    : "'" + TruncateText(captured, 40) + "' does not contain '"
                                    + TruncateText(pattern, 40) + "'";
                            }
                        }
                        report.Steps.Add(textRow);
                        continue;
                    }
                    SequenceStepResult row = new SequenceStepResult(index, "assert",
                        step.ValueRef + " " + step.Op + " " + step.Limit.ToString("R", CultureInfo.InvariantCulture));
                    double value;
                    if (values.TryGetValue(step.ValueRef, out value))
                    {
                        ResolveAssert(row, value, step);
                    }
                    else
                    {
                        double literal;
                        if (double.TryParse(step.ValueRef, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out literal))
                        {
                            ResolveAssert(row, literal, step);
                        }
                        else
                        {
                            row.Status = SequenceStatus.Error;
                            row.Detail = "unknown value '" + step.ValueRef
                                + "' (measure it first, or use a literal number)";
                        }
                    }
                    report.Steps.Add(row);
                }
                else if ((string)kind == "report")
                {
                    ReportStep step = Reports[reportIndex++];
                    var row = new SequenceStepResult(index, "report",
                        step.Path.Length > 0 ? step.Path : "in-memory snapshot");
                    try
                    {
                        // snapshot of the run SO FAR — HtmlReport derives the
                        // counts from report.Steps at this moment (the step's
                        // own row is added below, so it is not in the snapshot)
                        string html = HtmlReport.FromRun(report);
                        report.GeneratedReports.Add(html);
                        if (step.Path.Length > 0)
                        {
                            System.IO.File.WriteAllText(step.Path, html);
                        }
                        row.Status = SequenceStatus.Pass;
                        row.Detail = "report generated — " + report.Steps.Count + " step(s)"
                            + (step.Path.Length > 0 ? " — " + step.Path : "");
                    }
                    catch (Exception ex)
                    {
                        row.Status = SequenceStatus.Error;
                        row.Detail = ex.Message;
                    }
                    report.Steps.Add(row);
                }
                else if ((string)kind == "send")
                {
                    SendStep step = Sends[sendIndex++];
                    var row = new SequenceStepResult(index, "send",
                        "'" + TruncateText(step.Text, 40) + "'");
                    if (wire == null)
                    {
                        row.Status = SequenceStatus.Error;
                        row.Detail = "no wire — connect the serial console first";
                    }
                    else
                    {
                        try
                        {
                            // R179 (C3): substitute {name} captures FIRST —
                            // then checksum over the TEXT bytes, hex after a
                            // space (the C1 AppendTo contract), THEN the
                            // terminator. The checksum covers the FINAL
                            // text (what actually goes on the wire).
                            string unknownName;
                            string text = Substitute(step.Text, captures, out unknownName);
                            if (text == null)
                            {
                                row.Status = SequenceStatus.Error;
                                row.Detail = "unknown capture '{" + unknownName
                                    + "}' (expect it with capture: first)";
                            }
                            else
                            {
                                byte[] bytes = System.Text.Encoding.ASCII.GetBytes(text);
                                string payload = CommandChecksum.AppendTo(text, bytes, step.Checksum);
                                payload += step.Terminator;
                                wire.Send(payload);
                                row.Status = SequenceStatus.Pass;
                                row.Detail = "sent '" + ReadableControlChars(payload, 60) + "'";
                            }
                        }
                        catch (Exception ex)
                        {
                            row.Status = SequenceStatus.Error;
                            row.Detail = ex.Message;
                        }
                    }
                    report.Steps.Add(row);
                }
                else if ((string)kind == "expect")
                {
                    ExpectStep step = Expects[expectIndex++];
                    var row = new SequenceStepResult(index, "expect",
                        "'" + TruncateText(step.Contains, 40) + "'");
                    if (wire == null)
                    {
                        row.Status = SequenceStatus.Error;
                        row.Detail = "no wire — connect the serial console first";
                    }
                    else
                    {
                        // R179 (C3): the pattern substitutes {name}
                        // references too (a later expect can match what an
                        // earlier one captured)
                        string unknownName;
                        string pattern = Substitute(step.Contains, captures, out unknownName);
                        if (pattern == null)
                        {
                            row.Status = SequenceStatus.Error;
                            row.Detail = "unknown capture '{" + unknownName
                                + "}' (expect it with capture: first)";
                        }
                        else
                        {
                            string response = wire.WaitResponse(pattern, step.TimeoutMs);
                            if (response == null)
                            {
                                row.Status = SequenceStatus.Fail;
                                row.Detail = "timeout after " + step.TimeoutMs.ToString(CultureInfo.InvariantCulture)
                                    + " ms waiting for '" + pattern + "'";
                            }
                            else if (step.Capture.Length > 0)
                            {
                                // the matched response becomes a named value:
                                // outer whitespace trimmed (a real answer ends
                                // with CRLF), the content verbatim
                                captures[step.Capture] = response.Trim();
                                row.Status = SequenceStatus.Pass;
                                row.Detail = "captured '" + ReadableControlChars(response, 60)
                                    + "' as " + step.Capture;
                            }
                            else
                            {
                                row.Status = SequenceStatus.Pass;
                                row.Detail = "got '" + ReadableControlChars(response, 60) + "'";
                            }
                        }
                    }
                    report.Steps.Add(row);
                }
                else // mask
                {
                    MaskStep step = Masks[maskIndex++];
                    var row = new SequenceStepResult(index, "mask",
                        step.Segments.Count + " segment(s), ch" + (step.Channel + 1));
                    double[] samples;
                    if (!acquired.TryGetValue(step.Channel, out samples))
                    {
                        row.Status = SequenceStatus.Error;
                        row.Detail = "channel ch" + (step.Channel + 1) + " has no acquisition yet";
                    }
                    else
                    {
                        try
                        {
                            var mask = new WaveformMask(step.Segments);
                            WaveformMaskResult result = mask.Evaluate(samples, RateHz, 0.0);
                            row.Status = result.Passed ? SequenceStatus.Pass : SequenceStatus.Fail;
                            row.Detail = result.Passed
                                ? result.PassCount + " in-mask samples pass"
                                : result.FailCount + " of " + (result.PassCount + result.FailCount)
                                  + " in-mask samples OUT OF MASK (first @ "
                                  + result.FirstFailure.TimeSeconds.ToString("0.######", CultureInfo.InvariantCulture)
                                  + " s, " + result.FirstFailure.Value.ToString("R", CultureInfo.InvariantCulture) + " V)";
                        }
                        catch (Exception ex)
                        {
                            row.Status = SequenceStatus.Error;
                            row.Detail = ex.Message;
                        }
                    }
                    report.Steps.Add(row);
                }

                if (report.Steps[report.Steps.Count - 1].Status == SequenceStatus.Fail && StopOnFail)
                {
                    halted = true;
                }
            }

            foreach (SequenceStepResult row in report.Steps)
            {
                if (row.Status == SequenceStatus.Fail) report.FailCount++;
                if (row.Status == SequenceStatus.Error) report.ErrorCount++;
            }
            report.Passed = report.FailCount == 0 && report.ErrorCount == 0;
            return report;
        }

        internal static void ResolveAssert(SequenceStepResult row, double value, AssertStep step)   // R95: same-assembly test visibility (the StftWindowValidationTests precedent)
        {
            bool pass;
            switch (step.Op)
            {
                case "<": pass = value < step.Limit; break;
                case "<=": pass = value <= step.Limit; break;
                case ">": pass = value > step.Limit; break;
                case ">=": pass = value >= step.Limit; break;
                case "==": pass = value == step.Limit; break;
                // R95 (S17a2-06, his catch): NaN != limit is TRUE — a dead
                // channel (NaN measurement) auto-PASSED a "!= 0" assert.
                // THE LAW (his fix): != is fail-closed like the other six
                // (every comparison with NaN is false, so != was the ONE
                // operator that inverted the law).
                case "!=": pass = !double.IsNaN(value) && value != step.Limit; break;
                default: pass = Math.Abs(value - step.Limit) <= step.Tolerance; break;
            }
            row.Status = pass ? SequenceStatus.Pass : SequenceStatus.Fail;
            // R95 (S17a2-06, the R94 family law): a FAILING NaN verdict is
            // NAMED "NOT MEASURABLE", never "OUT OF LIMITS" — a dead
            // channel is not out of limits, it is not measurable at all.
            bool notMeasurable = !pass && double.IsNaN(value);
            row.Detail = value.ToString("R", CultureInfo.InvariantCulture) + " " + step.Op + " "
                + step.Limit.ToString("R", CultureInfo.InvariantCulture)
                + (step.Op == "~=" ? " (tol " + step.Tolerance.ToString("R", CultureInfo.InvariantCulture) + ")" : "")
                + (pass ? "" : (notMeasurable ? " — NOT MEASURABLE" : " — OUT OF LIMITS"));
        }

        private static double MetricOf(RunningMeasurements measurements, string metric, double fs)
        {
            switch (metric)
            {
                case "vpp": return measurements.Vpp;
                case "mean": return measurements.Mean;
                case "rms": return measurements.Rms;
                case "min": return measurements.Min;
                case "max": return measurements.Max;
                default: return measurements.FrequencyHz(fs);
            }
        }

        // ------------------------------------------------------------------
        // scalar coercions (strict, plain-language)
        // ------------------------------------------------------------------
        /// <summary>R175: keep a step detail on ONE line (control
        /// characters become \r \n literals).</summary>
        private static string ReadableControlChars(string text, int max)
        {
            string source = TruncateText(text, max);
            var readable = new System.Text.StringBuilder(source.Length + 8);
            foreach (char c in source)
            {
                if (c == '\r') readable.Append("\\r");
                else if (c == '\n') readable.Append("\\n");
                else readable.Append(c);
            }
            return readable.ToString();
        }

        /// <summary>R179 (C3): a capture/macro name — a plain identifier
        /// (letters, digits, underscore; not starting with a digit).</summary>
        private static bool IsCaptureName(string name)
        {
            if (name == null || name.Length == 0) return false;
            if (!char.IsLetter(name[0]) && name[0] != '_') return false;
            for (int i = 1; i < name.Length; i++)
            {
                if (!char.IsLetterOrDigit(name[i]) && name[i] != '_') return false;
            }
            return true;
        }

        /// <summary>R179 (C3): substitute {name} references with the
        /// captured values. Every {identifier} MUST resolve — an
        /// unresolved reference returns null and names itself in
        /// unknownName (the step errors loudly, literal braces are never
        /// sent). Braces that are not a plain identifier stay literal
        /// ('{"a": 1}', '{9x}', '{}').</summary>
        private static string Substitute(string text,
            Dictionary<string, string> captures, out string unknownName)
        {
            if (text == null || text.IndexOf('{') < 0)
            {
                unknownName = null;
                return text;
            }
            var result = new System.Text.StringBuilder(text.Length + 16);
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == '{')
                {
                    int close = text.IndexOf('}', i + 1);
                    if (close > i + 1)
                    {
                        string name = text.Substring(i + 1, close - i - 1);
                        if (IsCaptureName(name))
                        {
                            string value;
                            if (!captures.TryGetValue(name, out value))
                            {
                                unknownName = name;
                                return null;
                            }
                            result.Append(value);
                            i = close + 1;
                            continue;
                        }
                    }
                }
                result.Append(text[i]);
                i++;
            }
            unknownName = null;
            return result.ToString();
        }

        private static string TruncateText(string text, int max)
        {
            if (text == null) return "";
            if (text.Length <= max) return text;
            return text.Substring(0, max) + "…";
        }

        private static string AsString(object value, string key)
        {
            // R79 (S17a2-02): a scalar's TEXT is its SOURCE — the
            // number view never re-renders it ("007" is "007", never
            // "7"; "3.30" is "3.30", never "3.3").
            YamlScalar scalar = value as YamlScalar;
            if (scalar != null) return scalar.Text;
            if (value is string) return (string)value;
            if (value is bool) return (bool)value ? "true" : "false";
            throw new ArgumentException("'" + key + "' must be a plain value.");
        }

        private static double AsNumber(object value, string key)
        {
            // R79 (S17a2-02, his own design): the number view, and
            // ONLY the number view — the gate never parses the text
            // (the parse happened once, in the lexer) and a non-numeric
            // scalar is refused exactly as before.
            YamlScalar scalar = value as YamlScalar;
            if (scalar != null && scalar.Number.HasValue) return scalar.Number.Value;
            throw new ArgumentException("'" + key + "' must be a number.");
        }

        private static bool AsBool(object value, string key)
        {
            if (value is bool) return (bool)value;
            throw new ArgumentException("'" + key + "' must be true or false.");
        }

        private static double RequireNumber(Dictionary<string, object> fields, string key, int index)
        {
            // R79 (S17a2-02): rides the scalar node's number view.
            object value;
            YamlScalar scalar;
            if (!fields.TryGetValue(key, out value)
                || (scalar = value as YamlScalar) == null
                || !scalar.Number.HasValue)
            {
                throw new ArgumentException("mask step " + (index + 1) + ": segment needs a numeric '" + key + "'.");
            }
            return scalar.Number.Value;
        }

        private static int ParseChannel(string text)
        {
            if (text == null || text.Length < 3 || text[0] != 'c' || text[1] != 'h'
                || !int.TryParse(text.Substring(2), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int channel)
                || channel < 1 || channel > 4)
            {
                throw new ArgumentException("Bad channel '" + text + "' (expected ch1..ch4).");
            }
            return channel - 1;
        }
    }
}
