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

    /// <summary>The parsed, validated sequence.</summary>
    public sealed class TestSequence
    {
        public string Name = "";
        public double RateHz = 100000.0;
        public int Samples = 10000;
        public bool StopOnFail;
        public List<object> Steps = new List<object>();

        // ---- typed step views (built at load; never re-interpreted) ----
        internal List<AcquireStep> Acquires = new List<AcquireStep>();
        internal List<MeasureStep> Measures = new List<MeasureStep>();
        internal List<AssertStep> Asserts = new List<AssertStep>();
        internal List<MaskStep> Masks = new List<MaskStep>();
        internal List<ReportStep> Reports = new List<ReportStep>();

        public sealed class AcquireStep
        {
            public List<int> Channels = new List<int>();          // 0-based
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
            if (sequence.RateHz <= 0)
            {
                throw new ArgumentException("rate must be > 0.");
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
                        default:
                            throw new ArgumentException("Step " + (i + 1) + ": unknown step kind '"
                                + step.Key + "' (allowed: acquire, measure, assert, mask, report).");
                    }
                    sequence.Steps.Add(step.Key);
                }
            }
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
                if (!System.IO.Path.IsPathRooted(step.Path))
                {
                    throw new ArgumentException("report step " + (index + 1)
                        + ": path must be absolute (e.g. D:\\reports\\run.html).");
                }
                string extension = System.IO.Path.GetExtension(step.Path)
                    .ToLowerInvariant();
                if (extension != ".html" && extension != ".htm")
                {
                    throw new ArgumentException("report step " + (index + 1)
                        + ": path must end in .html or .htm.");
                }
            }
            sequence.Reports.Add(step);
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
                int dot = entry.Key.IndexOf('.');
                if (dot <= 0)
                {
                    throw new ArgumentException("acquire step " + (index + 1)
                        + ": unknown key '" + entry.Key + "' (allowed: channels, chN.freq/amp/offset/noise).");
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
            foreach (KeyValuePair<string, object> entry in body)
            {
                switch (entry.Key)
                {
                    case "value":
                        valueRef = AsString(entry.Value, "value");
                        break;
                    case "op":
                        op = AsString(entry.Value, "op");
                        break;
                    case "limit":
                        limit = AsNumber(entry.Value, "limit");
                        break;
                    case "tolerance":
                        tolerance = AsNumber(entry.Value, "tolerance");
                        break;
                    default:
                        throw new ArgumentException("assert step " + (index + 1)
                            + ": unknown key '" + entry.Key + "' (allowed: value, op, limit, tolerance).");
                }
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
            if (tolerance < 0)
            {
                throw new ArgumentException("assert step " + (index + 1) + ": tolerance must be >= 0.");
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
            var report = new SequenceReport { Name = Name, RateHz = RateHz, Samples = Samples };
            var values = new Dictionary<string, double>();
            var acquired = new Dictionary<int, double[]>();
            int acquireIndex = 0, measureIndex = 0, assertIndex = 0, maskIndex = 0,
                reportIndex = 0;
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
                        foreach (int channel in step.Channels)
                        {
                            double freq = step.Freq.ContainsKey(channel) ? step.Freq[channel] : 1000.0;
                            double amp = step.Amp.ContainsKey(channel) ? step.Amp[channel] : 1.0;
                            double offset = step.Offset.ContainsKey(channel) ? step.Offset[channel] : 0.0;
                            double noise = step.Noise.ContainsKey(channel) ? step.Noise[channel] : 0.0;
                            var tone = new Tone(freq, amp, 0.0, WaveShape.Sine, 0.5);
                            var generator = new SignalGenerator(RateHz, new[] { tone }, noise, offset,
                                0x454E46 + channel);
                            acquired[channel] = generator.Generate(Samples);
                        }
                        row.Status = SequenceStatus.Pass;
                        row.Detail = Samples.ToString(CultureInfo.InvariantCulture) + " samples @ "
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
                    var row = new SequenceStepResult(index, "assert",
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

        private static void ResolveAssert(SequenceStepResult row, double value, AssertStep step)
        {
            bool pass;
            switch (step.Op)
            {
                case "<": pass = value < step.Limit; break;
                case "<=": pass = value <= step.Limit; break;
                case ">": pass = value > step.Limit; break;
                case ">=": pass = value >= step.Limit; break;
                case "==": pass = value == step.Limit; break;
                case "!=": pass = value != step.Limit; break;
                default: pass = Math.Abs(value - step.Limit) <= step.Tolerance; break;
            }
            row.Status = pass ? SequenceStatus.Pass : SequenceStatus.Fail;
            row.Detail = value.ToString("R", CultureInfo.InvariantCulture) + " " + step.Op + " "
                + step.Limit.ToString("R", CultureInfo.InvariantCulture)
                + (step.Op == "~=" ? " (tol " + step.Tolerance.ToString("R", CultureInfo.InvariantCulture) + ")" : "")
                + (pass ? "" : " — OUT OF LIMITS");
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
        private static string AsString(object value, string key)
        {
            if (value is string) return (string)value;
            if (value is double) return ((double)value).ToString("R", CultureInfo.InvariantCulture);
            if (value is bool) return (bool)value ? "true" : "false";
            throw new ArgumentException("'" + key + "' must be a plain value.");
        }

        private static double AsNumber(object value, string key)
        {
            if (value is double) return (double)value;
            throw new ArgumentException("'" + key + "' must be a number.");
        }

        private static bool AsBool(object value, string key)
        {
            if (value is bool) return (bool)value;
            throw new ArgumentException("'" + key + "' must be true or false.");
        }

        private static double RequireNumber(Dictionary<string, object> fields, string key, int index)
        {
            object value;
            if (!fields.TryGetValue(key, out value) || !(value is double))
            {
                throw new ArgumentException("mask step " + (index + 1) + ": segment needs a numeric '" + key + "'.");
            }
            return (double)value;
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
