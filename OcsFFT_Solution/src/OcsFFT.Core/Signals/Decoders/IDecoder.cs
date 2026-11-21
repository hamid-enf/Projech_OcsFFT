// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / IDecoder.cs
// ---------------------------------------------------------------------------
// Stage 6.1: the protocol-decoder EXTENSION POINT (the Saleae HLA model as
// reference). A decoder is a pure function of (LogicCapture, DecoderConfig)
// -> DecoderResult: tabular rows (start/end/kind/text) + inline lane
// annotations (start/end/lane/label). The first built-in decoder
// (ActivityDecoder) proves the whole path end-to-end; UART / I2C / SPI
// (stages 6.2+) implement this same interface — no UI changes needed per
// protocol, which is exactly the extension-point requirement.
//
// Design rules:
//   * decoders NEVER throw for data reasons — a bad config or an
//     undecodable capture returns DecoderResult with Error set (the
//     honest-error rule of the whole app);
//   * argument-null still throws (programmer error);
//   * pin mapping is BY ROLE ("rx", "scl"...) through DecoderConfig, so
//     the same decoder serves any lane assignment.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>A named decoder input pin (role on the bus, not a lane number).</summary>
    public sealed class DecoderPin
    {
        /// <summary>Role name, e.g. "rx", "scl", "mosi".</summary>
        public readonly string Role;
        /// <summary>Must the pin be mapped before decoding?</summary>
        public readonly bool Required;
        public DecoderPin(string role, bool required)
        {
            if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Pin role must not be blank.");
            Role = role;
            Required = required;
        }
    }

    /// <summary>Decoder configuration: role -> lane mapping + free string options.</summary>
    public sealed class DecoderConfig
    {
        private readonly Dictionary<string, int> _pinLane = new Dictionary<string, int>();
        private readonly Dictionary<string, string> _options = new Dictionary<string, string>();

        /// <summary>Number of pins mapped.</summary>
        public int PinCount { get { return _pinLane.Count; } }

        /// <summary>Map a role to a lane (0..15 — the 16-line catalogue).</summary>
        public void MapPin(string role, int lane)
        {
            if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Pin role must not be blank.");
            if (lane < 0 || lane > LogicCapture.MaxLanes - 1)
            {
                throw new ArgumentOutOfRangeException("lane", "Lane must be 0.." + (LogicCapture.MaxLanes - 1) + ".");
            }
            _pinLane[role] = lane;
        }

        /// <summary>Clear a role's mapping (D-1: the explicit "—" choice in
        /// the pin-map panel). Required pins unmapped this way make Decode
        /// report a mapping error instead of guessing a lane.</summary>
        public void UnmapPin(string role)
        {
            if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Pin role must not be blank.");
            _pinLane.Remove(role);
        }

        // R713 (v2 audit B/M-1): WHICH SAMPLES OF THIS SLICE THE CALLER
        // WILL KEEP. The windowed merge gives every decode window a guard
        // overlap so a transaction that straddles a boundary is decoded
        // whole; it then keeps the ROWS of exactly one window (the one that
        // owns the sample a row starts on) and throws the duplicates away.
        // Counted warnings had no such term: both windows decoded the
        // overlap, both counted what they found there, and the merge summed
        // them, so one event inside the 131,072-sample guard was reported
        // twice. Rather than filter after the fact -- which would need every
        // occurrence's anchor carried out of the decoder -- the window tells
        // the decoder which samples it owns, and the decoder counts only
        // those. The default counts everything, so an unmerged decode is
        // byte-identical to what it was.
        private long _countedOwnedStart = long.MinValue;
        private long _countedOwnedEnd = long.MaxValue;

        /// <summary>R713: count only events anchored in [start, end) of the
        /// slice handed to the decoder. Both bounds are SLICE-LOCAL sample
        /// indices, because that is the only coordinate a decoder has.</summary>
        public void RestrictCountsTo(long ownedStartSample, long ownedEndSample)
        {
            _countedOwnedStart = ownedStartSample;
            _countedOwnedEnd = ownedEndSample;
        }

        /// <summary>R713: back to counting every sample (the unmerged
        /// default). The merge restores this when it is done, so a config
        /// reused by the next pass cannot inherit a window's ownership.</summary>
        public void CountEverySample()
        {
            _countedOwnedStart = long.MinValue;
            _countedOwnedEnd = long.MaxValue;
        }

        /// <summary>R713: true when no window has claimed part of this slice.</summary>
        public bool CountsEverySample
        {
            get { return _countedOwnedStart == long.MinValue && _countedOwnedEnd == long.MaxValue; }
        }

        /// <summary>R713: first slice-local sample whose events this window counts.</summary>
        public long CountedOwnedStart { get { return _countedOwnedStart; } }
        /// <summary>R713: one past the last slice-local sample this window counts.</summary>
        public long CountedOwnedEnd { get { return _countedOwnedEnd; } }

        /// <summary>The mapped lane of a role; null when unmapped.</summary>
        public int? LaneOf(string role)
        {
            int lane;
            return _pinLane.TryGetValue(role, out lane) ? lane : (int?)null;
        }

        /// <summary>Set a free-form option (e.g. "baud" = "115200").</summary>
        /// <summary>R106 (S17b4-03): the SESSION WRITER enumerates the
        /// whole map — the LA session used to serialise only the selected
        /// instance; the stack needs every instance's pins and options.
        /// Read-only views of the live dictionaries.</summary>
        public System.Collections.Generic.IReadOnlyDictionary<string, int> PinMap
        {
            get { return _pinLane; }
        }
        /// <summary>R106 (S17b4-03): every stored option (the session
        /// writer's view).</summary>
        public System.Collections.Generic.IReadOnlyDictionary<string, string> Options
        {
            get { return _options; }
        }

        public void SetOption(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Option key must not be blank.");
            _options[key] = value ?? "";
        }

        /// <summary>An option value, or the default when unset.</summary>
        public string Option(string key, string fallback)
        {
            string value;
            return _options.TryGetValue(key, out value) ? value : fallback;
        }
    }

    /// <summary>Evidence provenance for diagnostic rows. Incomplete data is
    /// not a verified protocol fault, even when a legacy decoder uses kind=error.</summary>
    public enum DecoderRowDiagnostic { Unspecified, Fault, Incomplete, Resynchronised }

    /// <summary>One decoded row for the tabular view.</summary>
    public sealed class DecoderRow
    {
        public readonly double StartSeconds;
        public readonly double EndSeconds;
        /// <summary>Row kind, e.g. "activity", "byte", "start".</summary>
        public readonly string Kind;
        public readonly string Text;
        /// <summary>R81 (S17a4-01, his V2 audit): the row's OWN lane.
        /// In full-duplex SPI (and any two-line protocol) MOSI and MISO
        /// bytes decode at the SAME StartSeconds, and the adapter's old
        /// time-keyed map collapsed every MISO row onto the FIRST lane.
        /// -1 = unassigned (the adapter then falls back to the annotation
        /// map — the single-lane protocols, unchanged).</summary>
        public readonly int Lane;
        /// <summary>Data lanes collectively owned by this value (parallel bus).
        /// Zero means only Lane owns it; clocks and other directions are not owned.</summary>
        public uint OwnedLaneMask;
        public DecoderRowDiagnostic Diagnostic;
        /// <summary>R103 (S17b-02, his V2 audit): the logical byte STREAM
        /// the row belongs to — the event SOURCE when set. I2C's address
        /// and data rows carry two KINDS (the DecodeTrigger address arm and
        /// the table ride the kind) but they are ONE physical byte stream:
        /// the old kind->source mapping split the stream in the database
        /// and ProtocolMatcher's run broke at every address->data boundary,
        /// so a pattern spanning address + data NEVER matched. Null (the
        /// default) keeps the old rule — the kind is the source
        /// ("uart-rx"/"spi-mosi" stay separable).</summary>
        public readonly string Stream;
        /// <summary>Observed SPI CS assertion in capture time, when known.
        /// Null means no verified transaction identity, not frame zero.</summary>
        public readonly double? TransactionStartSeconds;
        public DecoderRow(double startSeconds, double endSeconds, string kind, string text)
            : this(startSeconds, endSeconds, kind, text, -1)
        {
        }
        public DecoderRow(double startSeconds, double endSeconds, string kind, string text,
            int lane)
            : this(startSeconds, endSeconds, kind, text, lane, null)
        {
        }
        public DecoderRow(double startSeconds, double endSeconds, string kind, string text,
            int lane, string stream)
            : this(startSeconds, endSeconds, kind, text, lane, stream, null)
        {
        }
        public DecoderRow(double startSeconds, double endSeconds, string kind, string text,
            int lane, string stream, double? transactionStartSeconds)
        {
            StartSeconds = startSeconds;
            EndSeconds = endSeconds;
            Kind = kind ?? "";
            Text = text ?? "";
            Lane = lane;
            Stream = stream;
            TransactionStartSeconds = transactionStartSeconds;
        }
    }

    /// <summary>One inline overlay on a lane.</summary>
    public sealed class DecoderAnnotation
    {
        public readonly double StartSeconds;
        public readonly double EndSeconds;
        public readonly int Lane;
        public readonly string Label;
        /// <summary>Optional annotation subtrack on the lane (0 = data words,
        /// 1 = finer bit cells). The chart keeps overlapping levels readable.</summary>
        public readonly int Track;
        public DecoderAnnotation(double startSeconds, double endSeconds, int lane, string label)
            : this(startSeconds, endSeconds, lane, label, 0)
        {
        }
        public DecoderAnnotation(double startSeconds, double endSeconds, int lane,
            string label, int track)
        {
            StartSeconds = startSeconds;
            EndSeconds = endSeconds;
            Lane = lane;
            Label = label ?? "";
            Track = Math.Max(0, track);
        }
    }

    /// <summary>Decode output: rows for the table, annotations for the lanes.</summary>
    public sealed class DecoderResult
    {
        public readonly List<DecoderRow> Rows = new List<DecoderRow>();

        /// <summary>Place legacy unmapped rows on the decoder's observed data
        /// lane without touching annotations or logical stream identity.</summary>
        public void AssignUnknownRowLanes(int? dataLane)
        {
            if (!dataLane.HasValue || dataLane.Value < 0) return;
            for (int i = 0; i < Rows.Count; i++)
            {
                DecoderRow row = Rows[i];
                if (row == null || row.Lane >= 0) continue;
                Rows[i] = new DecoderRow(row.StartSeconds, row.EndSeconds,
                    row.Kind, row.Text, dataLane.Value, row.Stream,
                    row.TransactionStartSeconds) { OwnedLaneMask = row.OwnedLaneMask,
                        Diagnostic = row.Diagnostic };
            }
        }
        public readonly List<DecoderAnnotation> Annotations = new List<DecoderAnnotation>();
        /// <summary>Optional fine-grained bit-cell overlays, kept separate so
        /// protocol word annotation counts and table semantics remain unchanged.</summary>
        public readonly List<DecoderAnnotation> BitAnnotations = new List<DecoderAnnotation>();
        /// <summary>R104 (S17b-03, his V2 audit): advisory, decode-surviving
        /// notices — the CPOL idle mismatch. Unlike Error, the rows are
        /// still honest work: the decode runs, the notice is NAMED, and
        /// the UI surfaces it beside the summary (the fuzz battery's
        /// "zero errors" stays true — warnings never count as failures).</summary>
        public readonly List<string> Warnings = new List<string>();
        /// <summary>R625: the structured twin of the counted entries in
        /// <see cref="Warnings"/>. A warning like "SPI D1: 2 sampling edge(s)
        /// share ..." is NOT idempotent under string equality: decode the same
        /// capture in three planner windows and the counts come out 2, 3 and 4,
        /// three different strings that a Contains-based merge cannot fold. The
        /// invariant text and the varying counts are kept apart here so a merge
        /// can ADD the counts and render the warning once. Empty for decoders
        /// that emit no counted warnings; never a substitute for Warnings,
        /// which always carries the rendered text for every reader.</summary>
        public readonly List<CountedWarning> CountedWarnings = new List<CountedWarning>();
        /// <summary>R626: warnings that assert a measurement COULD NOT be made.
        /// "SPI has no reliable observed clock-period estimate" is true of an
        /// idle decode window and false of the capture that window came from:
        /// absence of evidence in one slice is not evidence of absence when a
        /// sibling slice measured the very thing. Each entry names what it
        /// failed to measure so a merge can WITHDRAW it.</summary>
        public readonly List<RetractableWarning> RetractableWarnings = new List<RetractableWarning>();
        /// <summary>R626: measurement keys this result DID establish. A merge
        /// retracts any sibling's negative finding carrying one of these.</summary>
        public readonly List<string> MeasurementEvidence = new List<string>();
        /// <summary>Null when the decode succeeded; a human-readable reason otherwise.</summary>
        public string Error;

        /// <summary>Record a negative finding about <paramref name="evidenceKey"/>.
        /// Rendered into <see cref="Warnings"/> immediately, exactly as a plain
        /// Add would, so an unmerged decode is unchanged.</summary>
        public void AddRetractableWarning(string evidenceKey, string text)
        {
            RetractableWarnings.Add(new RetractableWarning(evidenceKey, text));
            Warnings.Add(text);
        }

        /// <summary>Record that this result DID measure <paramref name="evidenceKey"/>.</summary>
        public void NoteEvidence(string evidenceKey)
        {
            if (string.IsNullOrEmpty(evidenceKey)) return;
            if (!MeasurementEvidence.Contains(evidenceKey)) MeasurementEvidence.Add(evidenceKey);
        }

        /// <summary>R627: warnings carrying a MEASUREMENT rather than a count.
        /// A shortest-observed period does not add up across merged windows --
        /// it takes the extreme. Kept apart from CountedWarnings because the
        /// combining rule is different and getting it wrong is silent.</summary>
        public readonly List<MeasuredWarning> MeasuredWarnings = new List<MeasuredWarning>();

        /// <summary>Record a warning whose varying parts are measurements, each
        /// with its own combining rule. Renders into <see cref="Warnings"/>
        /// immediately so an unmerged decode is byte-identical.</summary>
        public void AddMeasuredWarning(string[] segments, double[] values,
            MeasurementMerge[] rules, string[] formats)
        {
            MeasuredWarning warning = new MeasuredWarning(segments, values, rules, formats);
            MeasuredWarnings.Add(warning);
            Warnings.Add(warning.Render());
        }

        // R713 (v2 audit B/M-1): the ownership range for THIS decode, copied
        // from the config once at the top of Decode so that the deep call
        // stack below it does not have to carry the config around.
        private long _countedOwnedStart = long.MinValue;
        private long _countedOwnedEnd = long.MaxValue;

        /// <summary>R713: adopt the caller's ownership range for this decode.
        /// Called once, from the decoder's entry point.</summary>
        public void RestrictCountsTo(long ownedStartSample, long ownedEndSample)
        {
            _countedOwnedStart = ownedStartSample;
            _countedOwnedEnd = ownedEndSample;
        }

        /// <summary>R713: does an event at this SLICE-LOCAL sample belong to
        /// the window that asked for this decode?
        ///
        /// <para>A decoder calls this immediately before it increments a
        /// counter that will end up inside a <see cref="CountedWarning"/>.
        /// Events in the guard overlap answer false in the window that will
        /// discard their rows and true in the window that will keep them, so
        /// the merge's sum is the capture's count -- once.</para></summary>
        public bool CountsSample(long sample)
        {
            return sample >= _countedOwnedStart && sample < _countedOwnedEnd;
        }

        /// <summary>R713: true when nothing restricted this decode (the
        /// single-window default).</summary>
        public bool CountsEverySample
        {
            get { return _countedOwnedStart == long.MinValue && _countedOwnedEnd == long.MaxValue; }
        }

        /// <summary>Record a warning whose only varying part is one count.
        /// Appends the rendered text to <see cref="Warnings"/> exactly as a
        /// plain Add would, so single-window decoding is unchanged.</summary>
        public void AddCountedWarning(string prefix, long count, string suffix)
        {
            AddCountedWarning(new string[] { prefix, suffix }, new long[] { count });
        }

        /// <summary>Record a warning carrying several counts. <paramref name="segments"/>
        /// holds the invariant text and must have exactly one more entry than
        /// <paramref name="counts"/>; the rendering interleaves them. Constants
        /// (caps, thresholds) belong INSIDE a segment — only quantities that
        /// should add up across merged windows may be counts.</summary>
        public void AddCountedWarning(string[] segments, long[] counts)
        {
            CountedWarning warning = new CountedWarning(segments, counts);
            CountedWarnings.Add(warning);
            Warnings.Add(warning.Render());
        }
    }

    /// <summary>R627: how a measurement combines when decode windows merge.
    /// There is deliberately no Sum: a quantity that adds is a COUNT and
    /// belongs in CountedWarning, where the arithmetic is already right.</summary>
    public enum MeasurementMerge
    {
        /// <summary>Keep the smallest -- a shortest observed period.</summary>
        Min = 0,
        /// <summary>Keep the largest -- a rate target derived from one.</summary>
        Max = 1
    }

    /// <summary>R627: a warning whose varying parts are measurements. Merging
    /// two windows takes each value's extreme rather than their sum, so the
    /// sentence describes the capture instead of whichever slice spoke last.</summary>
    public sealed class MeasuredWarning
    {
        /// <summary>Invariant text around the values; one more entry than Values.</summary>
        public readonly string[] Segments;
        /// <summary>The measurements, in the order they appear in the sentence.</summary>
        public readonly double[] Values;
        /// <summary>How each value combines across windows.</summary>
        public readonly MeasurementMerge[] Rules;
        /// <summary>Per-value numeric format, so merging cannot alter rendering.</summary>
        public readonly string[] Formats;

        public MeasuredWarning(string[] segments, double[] values,
            MeasurementMerge[] rules, string[] formats)
        {
            if (segments == null) throw new ArgumentNullException("segments");
            if (values == null) throw new ArgumentNullException("values");
            if (rules == null) throw new ArgumentNullException("rules");
            if (formats == null) throw new ArgumentNullException("formats");
            if (segments.Length != values.Length + 1)
            {
                throw new ArgumentException(
                    "a measured warning needs exactly one more text segment than values",
                    "segments");
            }
            if (rules.Length != values.Length || formats.Length != values.Length)
            {
                throw new ArgumentException(
                    "every measured value needs its own merge rule and format",
                    "rules");
            }
            Segments = segments;
            Values = values;
            Rules = rules;
            Formats = formats;
        }

        /// <summary>Two measured warnings describe the same condition when their
        /// invariant text AND their combining rules match. The rules are part of
        /// identity: the same sentence merged two different ways is two claims.</summary>
        public string Identity
        {
            get
            {
                StringBuilder sb = new StringBuilder(string.Join("\u0001", Segments));
                for (int i = 0; i < Rules.Length; i++)
                {
                    sb.Append('\u0002');
                    sb.Append((int)Rules[i]);
                }
                return sb.ToString();
            }
        }

        /// <summary>The sentence a reader sees.</summary>
        public string Render()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Values.Length; i++)
            {
                sb.Append(Segments[i]);
                sb.Append(Values[i].ToString(Formats[i], CultureInfo.InvariantCulture));
            }
            sb.Append(Segments[Segments.Length - 1]);
            return sb.ToString();
        }

        /// <summary>Combine another window's measurement of the same condition.</summary>
        public MeasuredWarning Combine(MeasuredWarning other)
        {
            if (other == null || other.Values.Length != Values.Length) return this;
            double[] merged = new double[Values.Length];
            for (int i = 0; i < Values.Length; i++)
            {
                merged[i] = Rules[i] == MeasurementMerge.Max
                    ? Math.Max(Values[i], other.Values[i])
                    : Math.Min(Values[i], other.Values[i]);
            }
            return new MeasuredWarning(Segments, merged, Rules, Formats);
        }
    }

    /// <summary>R626: a warning that says a measurement could not be made,
    /// paired with the name of the measurement so that merging decode windows
    /// can withdraw it when another window succeeded.</summary>
    public sealed class RetractableWarning
    {
        /// <summary>What could not be measured.</summary>
        public readonly string EvidenceKey;
        /// <summary>The sentence a reader sees while the finding stands.</summary>
        public readonly string Text;

        public RetractableWarning(string evidenceKey, string text)
        {
            if (string.IsNullOrEmpty(evidenceKey))
            {
                throw new ArgumentException(
                    "a retractable warning must name the measurement it failed to make",
                    "evidenceKey");
            }
            EvidenceKey = evidenceKey;
            Text = text;
        }
    }

    /// <summary>R625: a warning split into invariant text and the counts it
    /// reports, so that merging several decode windows can sum the counts
    /// instead of printing the same sentence once per window with a different
    /// number in it. Identity is the invariant text alone.</summary>
    public sealed class CountedWarning
    {
        /// <summary>Invariant text around the counts; one more entry than Counts.</summary>
        public readonly string[] Segments;
        /// <summary>The quantities, in the order they appear in the sentence.</summary>
        public readonly long[] Counts;

        public CountedWarning(string[] segments, long[] counts)
        {
            if (segments == null) throw new ArgumentNullException("segments");
            if (counts == null) throw new ArgumentNullException("counts");
            if (segments.Length != counts.Length + 1)
            {
                throw new ArgumentException(
                    "a counted warning needs exactly one more text segment than counts",
                    "segments");
            }
            Segments = segments;
            Counts = counts;
        }

        /// <summary>Two counted warnings describe the same condition when their
        /// invariant text matches; only then may their counts be added. The
        /// separator is a control character so it cannot occur in warning prose.</summary>
        public string Identity
        {
            get { return string.Join("\u0001", Segments); }
        }

        /// <summary>The sentence a reader sees.</summary>
        public string Render()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Counts.Length; i++)
            {
                sb.Append(Segments[i]);
                sb.Append(Counts[i].ToString(CultureInfo.InvariantCulture));
            }
            sb.Append(Segments[Segments.Length - 1]);
            return sb.ToString();
        }

        /// <summary>Add another window's counts for the same condition.
        ///
        /// <para>R713 (B/MIN-4): a shape mismatch here cannot happen through
        /// Identity -- two warnings with the same invariant segments have the
        /// same number of counts by construction -- so if it ever does, the
        /// dictionary has been keyed wrongly and silently returning
        /// <c>this</c> would hide a merge that dropped a window's counts.
        /// It is still not thrown (a decode must not die of a warning), but
        /// it is no longer invisible: <see cref="PlusRefused"/> says it
        /// happened.</para></summary>
        public bool PlusRefused { get; private set; }

        public CountedWarning Plus(CountedWarning other)
        {
            if (other == null || other.Counts.Length != Counts.Length)
            {
                PlusRefused = true;
                return this;
            }
            long[] sum = new long[Counts.Length];
            for (int i = 0; i < Counts.Length; i++) sum[i] = Counts[i] + other.Counts[i];
            return new CountedWarning(Segments, sum);
        }
    }

    /// <summary>A protocol decoder over a logic capture (the phase-6 extension point).</summary>
    public interface IDecoder
    {
        /// <summary>Display name, e.g. "UART".</summary>
        string Name { get; }
        /// <summary>One-line description for the UI.</summary>
        string Description { get; }
        /// <summary>The pins this decoder wants (roles).</summary>
        DecoderPin[] Pins { get; }
        /// <summary>Decode a capture. Data errors go to DecoderResult.Error — never thrown.</summary>
        DecoderResult Decode(LogicCapture capture, DecoderConfig config);
    }

    /// <summary>
    /// The first built-in decoder: per-lane ACTIVITY — edge counts, measured
    /// frequency and first/last activity, one row per lane plus an annotation
    /// spanning each lane's active region. Protocol-independent; proves the
    /// extension point end-to-end (stage 6.1).
    /// </summary>
    public sealed class ActivityDecoder : IDecoder
    {
        /// <summary>Optional pin: when "focus" is mapped, decode that lane only.</summary>
        public const string FocusPin = "focus";

        public string Name { get { return "Activity"; } }
        public string Description
        {
            get { return "Per-lane activity: edge count, measured frequency, active span. Protocol-independent."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(FocusPin, false) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            return Decode(capture, config, null);
        }

        /// <summary>Scan only selected lanes; null retains the legacy all-lane
        /// behaviour and a short non-null mask fails closed.</summary>
        public DecoderResult Decode(LogicCapture capture, DecoderConfig config, bool[] laneMask)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? focus = config.LaneOf(FocusPin);
            if (focus != null && (focus.Value < 0 || focus.Value >= capture.LaneCount))
            {
                result.Error = "Focus lane " + focus.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }

            if (focus != null && laneMask != null
                && (focus.Value >= laneMask.Length || !laneMask[focus.Value]))
            {
                result.Error = "Focus lane " + focus.Value + " is not enabled.";
                return result;
            }
            double fs = capture.SampleRateHz;
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (focus != null && lane != focus.Value) continue;
                if (laneMask != null && (lane >= laneMask.Length || !laneMask[lane])) continue;
                LaneStats stats = LogicAnalyzer.Statistics(capture, lane);
                double first = stats.FirstEdgeSample >= 0 ? stats.FirstEdgeSample / fs : 0.0;
                double last = stats.LastEdgeSample >= 0 ? stats.LastEdgeSample / fs : (capture.SampleCount - 1) / fs;
                string frequency = stats.FrequencyHz > 0
                    ? stats.FrequencyHz.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " Hz"
                    : "—";
                result.Rows.Add(new DecoderRow(first, last, "activity",
                    "D" + lane + ": " + stats.EdgeCount + " edges · " + stats.RisingCount + "↑ " + stats.FallingCount
                    + "↓ · f ≈ " + frequency, lane));
                if (stats.EdgeCount > 0)
                {
                    result.Annotations.Add(new DecoderAnnotation(first, last, lane,
                        stats.EdgeCount + " edges"));
                }
            }
            return result;
        }
    }
}
