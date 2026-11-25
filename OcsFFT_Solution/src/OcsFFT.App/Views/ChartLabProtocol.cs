// Adapters for a small synthetic protocol preview, not acquisition or output.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.App.Views
{
    public sealed class LabProtocolSnapshot
    {
        public NativeChartDocument Document { get; private set; }
        public NativeProtocolGuides Guides { get; private set; }
        internal LabProtocolSnapshot(NativeChartDocument document, NativeProtocolGuide[] guides)
        {
            Document = document;
            Guides = new NativeProtocolGuides(document, guides);
        }
    }

    public sealed class LabUartComparison
    {
        public LabProtocolSnapshot Snapshot { get; private set; }
        public string DecoderSummary { get; private set; }
        internal DecoderResult Result { get; private set; }
        internal LogicCapture SimulatedCapture { get; private set; }
        internal LabUartComparison(LabProtocolSnapshot snapshot, DecoderResult result, LogicCapture capture, string summary)
        {
            Snapshot = snapshot; Result = result; SimulatedCapture = capture; DecoderSummary = summary;
        }
    }

    public sealed class LabI2cComparison
    {
        public LabProtocolSnapshot Snapshot { get; private set; }
        public string DecoderSummary { get; private set; }
        internal DecoderResult Result { get; private set; }
        internal LogicCapture SimulatedCapture { get; private set; }
        internal LabI2cComparison(LabProtocolSnapshot snapshot, DecoderResult result, LogicCapture capture, string summary)
        {
            Snapshot = snapshot; Result = result; SimulatedCapture = capture; DecoderSummary = summary;
        }
    }

    public static class ChartLabProtocol
    {
        /// <summary>Compile a deliberately small single-shot UART example.
        /// The plan is generated in memory and never sent to hardware.</summary>
        public static CompiledProtocolPlan UartFixture(bool evenParity)
        {
            var commands = new[] { new ProtocolQueueCommand { Payload = "hex:45 A5", PostGapTicks = 8 } };
            return ProtocolEncoderEngine.Compile(EncoderProtocolKind.Uart, commands, 9600, evenParity ? 1 : 0, 0, 0,
                EncoderRepeatMode.SingleShot, 1, new[] { 0 }, new[] { 1 }, new[] { true });
        }

        /// <summary>One small I2C write plan for two simulated display lanes.
        /// Its ACK level is synthesized by the encoder, not observed from a device.</summary>
        public static CompiledProtocolPlan I2cFixture()
        {
            var commands = new[] { new ProtocolQueueCommand { Address = 0x50, Payload = "hex:45", PostGapTicks = 8 } };
            return ProtocolEncoderEngine.Compile(EncoderProtocolKind.I2c, commands, 100000, 0, 0, 0,
                EncoderRepeatMode.SingleShot, 1, new[] { 0, 1 }, new[] { 1, 16 }, new[] { true, true });
        }

        /// <summary>Copy a UART or I2C product preview and its exact supplied
        /// ticks. This is one preview pass: longer product previews may compress
        /// idle intervals and it is not a record of actual hardware output.
        /// Bit cells carry no command identity in the plan, so GroupId stays 0;
        /// only explicit command/cycle indices supply group membership.
        /// Command and cycle spans have no lane field: placing them on TX/SDA
        /// is an adapter display convention, not explicit source metadata.
        /// Bit DataRoleIndex is supplied by the plan and is checked before mapping.
        /// The caller must not mutate the plan while this copy is made.</summary>
        public static LabProtocolSnapshot EncoderSnapshot(CompiledProtocolPlan plan)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            bool uart = plan.Protocol == EncoderProtocolKind.Uart;
            bool i2c = plan.Protocol == EncoderProtocolKind.I2c;
            int roles = uart ? 1 : (i2c ? 2 : 0);
            int dataRole = uart ? 0 : 1;
            if (roles == 0 || plan.Roles == null || plan.Roles.Length != roles
                || (uart && plan.Roles[0] != "TX")
                || (i2c && (plan.Roles[0] != "SCL" || plan.Roles[1] != "SDA"))
                || plan.RepeatMode != EncoderRepeatMode.SingleShot || plan.Clock == null || plan.Clock.Refused
                || !NativeTrace.IsFinite(plan.Clock.Fout) || plan.Clock.Fout <= 0
                || plan.PreviewWords == null || plan.PreviewWords.Length < 1 || plan.PreviewWords.Length >= NativeTrace.MaxSamples
                || plan.CommandCount != plan.CommandSpans.Count
                || (long)plan.CommandSpans.Count + plan.CycleSpans.Count + plan.BitCells.Count > NativeProtocolGuides.MaxGuides)
                throw new ArgumentException("Invalid or unsupported UART/I2C preview plan.", "plan");
            int length = plan.PreviewWords.Length;
            double rate = plan.Clock.Fout;
            var times = new double[length + 1]; var levels = new double[roles][];
            for (int role = 0; role < roles; role++) levels[role] = new double[length + 1];
            uint allowed = (1u << roles) - 1u;
            for (int tick = 0; tick < length; tick++)
            {
                times[tick] = tick / rate;
                uint word = plan.PreviewWords[tick];
                if ((word & ~allowed) != 0u) throw new ArgumentException("Preview has an unrepresented role.", "plan");
                for (int role = 0; role < roles; role++) levels[role][tick] = (word & (1u << role)) != 0u ? 1.0 : 0.0;
            }
            times[length] = length / rate;
            var series = new NativeChartSeries[roles];
            for (int role = 0; role < roles; role++)
            {
                levels[role][length] = levels[role][length - 1];
                string name = uart ? "UART ENC" : (role == 0 ? "I2C SCL" : "I2C SDA");
                series[role] = new NativeChartSeries(name, new NativeTrace(times, levels[role], null, NativeTraceMode.DigitalStep));
            }
            var document = new NativeChartDocument(NativeChartLayout.DigitalLanes, series, -0.2, 1.2);
            var guides = new List<NativeProtocolGuide>();
            var groups = new HashSet<int>();
            foreach (ProtocolCommandSpan span in plan.CommandSpans)
            {
                if (span == null || span.CommandIndex < 0 || span.CommandIndex >= 999999
                    || !groups.Add(span.CommandIndex) || !ValidTicks(span.StartTick, span.EndTick, length))
                    throw new ArgumentException("Invalid command metadata.", "plan");
                int group = span.CommandIndex + 1;
                guides.Add(new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Frame, dataRole,
                    span.StartTick / rate, span.EndTick / rate, "CMD G" + group.ToString(CultureInfo.InvariantCulture), group,
                    NativeProtocolLaneProvenance.DisplayConvention));
            }
            foreach (ProtocolCycleSpan span in plan.CycleSpans)
            {
                if (span == null || !groups.Contains(span.CommandIndex) || !ValidTicks(span.StartTick, span.EndTick, length))
                    throw new ArgumentException("Invalid cycle metadata.", "plan");
                guides.Add(new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Cycle, dataRole,
                    span.StartTick / rate, span.EndTick / rate, span.Label, span.CommandIndex + 1,
                    NativeProtocolLaneProvenance.DisplayConvention));
            }
            foreach (ProtocolBitCell bit in plan.BitCells)
            {
                if (bit == null || bit.DataRoleIndex != dataRole || bit.BitValue < -1 || bit.BitValue > 1
                    || (bit.Tag == "0" && bit.BitValue != 0) || (bit.Tag == "1" && bit.BitValue != 1)
                    || !ValidTicks(bit.StartTick, bit.EndTick, length))
                    throw new ArgumentException("Invalid bit-cell metadata.", "plan");
                string label = bit.Tag;
                if (bit.BitValue >= 0 && label != "0" && label != "1")
                    label += "=" + bit.BitValue.ToString(CultureInfo.InvariantCulture);
                guides.Add(new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, dataRole,
                    bit.StartTick / rate, bit.EndTick / rate, label, 0, NativeProtocolLaneProvenance.SourceRole));
            }
            return new LabProtocolSnapshot(document, guides.ToArray());
        }

        /// <summary>Compare a product UART plan with the real decoder over
        /// an eight-times oversampled simulation of that preview. Optional
        /// parity corruption and a seam are deliberate test fixtures, not
        /// hardware data. Decoder word annotations become selectable frame bands
        /// with their own exact source lane, endpoints and label. No group or
        /// bit/frame relationship is inferred. Parity/framing verdicts remain
        /// in decoder rows; the parity marker is derived at a row's start.</summary>
        public static LabUartComparison UartComparison(bool corruptParity, bool insertSeam)
        {
            CompiledProtocolPlan plan = UartFixture(true);
            LabProtocolSnapshot encoder = EncoderSnapshot(plan);
            const int oversample = 8;
            if (plan.PreviewWords.Length > (NativeTrace.MaxSamples - 1) / oversample)
                throw new ArgumentException("Preview too long for simulated decode.");
            var words = new uint[plan.PreviewWords.Length * oversample];
            for (int i = 0; i < words.Length; i++) words[i] = plan.PreviewWords[i / oversample];
            if (corruptParity)
            {
                ProtocolBitCell parity = plan.BitCells.Find(delegate(ProtocolBitCell bit) { return bit.Tag == "P"; });
                if (parity == null) throw new InvalidOperationException("Fixture has no parity cell.");
                for (int i = parity.StartTick * oversample; i < parity.EndTick * oversample; i++) words[i] ^= 1u;
            }
            var capture = new LogicCapture(words, plan.Clock.Fout * oversample, 1);
            if (insertSeam) capture.SegmentStarts = new[] { plan.BitCells[5].StartTick * oversample + oversample / 2 };
            var config = new DecoderConfig();
            config.MapPin(UartDecoder.RxPin, 0);
            config.SetOption(UartDecoder.BaudOption, ((long)Math.Round(plan.ActualBitRateHz)).ToString(CultureInfo.InvariantCulture));
            config.SetOption(UartDecoder.ParityOption, "even");
            DecoderResult decoded = new UartDecoder().Decode(capture, config);

            var times = new double[words.Length + 1]; var levels = new double[words.Length + 1];
            var breaks = new bool[words.Length + 1];
            for (int i = 0; i < words.Length; i++)
            {
                times[i] = i / capture.SampleRateHz;
                levels[i] = (words[i] & 1u) != 0u ? 1.0 : 0.0;
            }
            times[words.Length] = words.Length / capture.SampleRateHz;
            levels[words.Length] = levels[words.Length - 1];
            foreach (int seam in LogicFilter.BuildSeamIndexArray(capture.SampleCount, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts)) breaks[seam] = true;
            var rx = new NativeTrace(times, levels, breaks, NativeTraceMode.DigitalStep);
            var document = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
                new NativeChartSeries("ENC preview", encoder.Document.SeriesAt(0).Trace),
                new NativeChartSeries("RX sim", rx) }, -0.2, 1.2);
            var guides = new List<NativeProtocolGuide>();
            for (int i = 0; i < encoder.Guides.Count; i++) guides.Add(encoder.Guides.At(i));
            foreach (DecoderAnnotation a in decoded.Annotations)
                AddDecoderGuide(guides, a, NativeProtocolShape.Frame, 0);
            foreach (DecoderAnnotation a in decoded.BitAnnotations)
                AddDecoderGuide(guides, a, NativeProtocolShape.Bit, 1);
            var summaries = new List<string>();
            if (!string.IsNullOrEmpty(decoded.Error)) summaries.Add("Decoder error: " + decoded.Error);
            foreach (DecoderRow row in decoded.Rows)
            {
                summaries.Add(row.Text);
                if (row.Text.IndexOf("parity error", StringComparison.OrdinalIgnoreCase) >= 0)
                    guides.Add(new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Marker, 1,
                        row.StartSeconds, row.StartSeconds, "PARITY ERR", 0, RowLaneProvenance(row, 0)));
            }
            if (decoded.Rows.Count == 0 && string.IsNullOrEmpty(decoded.Error)) summaries.Add("No decoded rows.");
            foreach (string warning in decoded.Warnings) summaries.Add(warning);
            if (guides.Count > NativeProtocolGuides.MaxGuides) throw new ArgumentException("Decoder guide budget exceeded.");
            return new LabUartComparison(new LabProtocolSnapshot(document, guides.ToArray()), decoded, capture,
                string.Join(" · ", summaries.ToArray()));
        }

        /// <summary>Run the product I2C decoder on an eight-times repeated,
        /// two-role preview, optionally with one deliberate discontinuity.
        /// Capture roles 0/1 map to displayed SIM lanes 2/3; only supplied
        /// SDA annotations and condition rows become guides. Byte bands retain
        /// the exact decoder row span, not a transaction or a full ACK clock.
        /// Condition bands are not bytes. ACK is simulated.</summary>
        public static LabI2cComparison I2cComparison(bool insertSeam)
        {
            CompiledProtocolPlan plan = I2cFixture();
            LabProtocolSnapshot encoder = EncoderSnapshot(plan);
            const int oversample = 8;
            if (plan.PreviewWords.Length > (NativeTrace.MaxSamples - 1) / oversample)
                throw new ArgumentException("Preview too long for simulated decode.");
            var words = new uint[plan.PreviewWords.Length * oversample];
            for (int i = 0; i < words.Length; i++) words[i] = plan.PreviewWords[i / oversample];
            var capture = new LogicCapture(words, plan.Clock.Fout * oversample, 2);
            if (insertSeam) capture.SegmentStarts = new[] { plan.BitCells[5].StartTick * oversample + oversample / 2 };
            var config = new DecoderConfig();
            config.MapPin(I2cDecoder.SclPin, 0);
            config.MapPin(I2cDecoder.SdaPin, 1);
            DecoderResult decoded = new I2cDecoder().Decode(capture, config);
            var times = new double[words.Length + 1]; var scl = new double[words.Length + 1];
            var sda = new double[words.Length + 1]; var breaks = new bool[words.Length + 1];
            for (int i = 0; i < words.Length; i++)
            {
                times[i] = i / capture.SampleRateHz;
                scl[i] = (words[i] & 1u) != 0u ? 1.0 : 0.0;
                sda[i] = (words[i] & 2u) != 0u ? 1.0 : 0.0;
            }
            times[words.Length] = words.Length / capture.SampleRateHz;
            scl[words.Length] = scl[words.Length - 1]; sda[words.Length] = sda[words.Length - 1];
            foreach (int seam in LogicFilter.BuildSeamIndexArray(capture.SampleCount, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts)) breaks[seam] = true;
            var document = new NativeChartDocument(NativeChartLayout.DigitalLanes, new[] {
                new NativeChartSeries("ENC SCL", encoder.Document.SeriesAt(0).Trace),
                new NativeChartSeries("ENC SDA", encoder.Document.SeriesAt(1).Trace),
                new NativeChartSeries("SIM SCL", new NativeTrace(times, scl, breaks, NativeTraceMode.DigitalStep)),
                new NativeChartSeries("SIM SDA", new NativeTrace(times, sda, breaks, NativeTraceMode.DigitalStep)) }, -0.2, 1.2);
            var guides = new List<NativeProtocolGuide>();
            for (int i = 0; i < encoder.Guides.Count; i++) guides.Add(encoder.Guides.At(i));
            AddI2cDecoderBands(guides, decoded);
            foreach (DecoderAnnotation a in decoded.BitAnnotations) AddI2cDecoderGuide(guides, a, NativeProtocolShape.Bit, 1);
            var summaries = new List<string>();
            if (!string.IsNullOrEmpty(decoded.Error)) summaries.Add("Decoder error: " + decoded.Error);
            foreach (DecoderRow row in decoded.Rows)
            {
                summaries.Add(row.Text);
                if (row.Kind == "i2c-start" || row.Kind == "i2c-restart" || row.Kind == "i2c-stop")
                    guides.Add(new NativeProtocolGuide(NativeProtocolSource.Decoder, NativeProtocolShape.Marker, 3,
                        row.StartSeconds, row.StartSeconds, row.Text, 0, RowLaneProvenance(row, 1)));
            }
            if (decoded.Rows.Count == 0 && string.IsNullOrEmpty(decoded.Error)) summaries.Add("No decoded rows.");
            foreach (string warning in decoded.Warnings) summaries.Add(warning);
            if (guides.Count > NativeProtocolGuides.MaxGuides) throw new ArgumentException("Decoder guide budget exceeded.");
            return new LabI2cComparison(new LabProtocolSnapshot(document, guides.ToArray()), decoded, capture,
                string.Join(" · ", summaries.ToArray()));
        }

        // I2C's track-0 annotations include conditions as well as bytes.
        // The current decoder emits one row and one annotation per item in
        // the same order. Refuse mismatches rather than classifying by text,
        // time overlap, or a guessed transaction. Commit only after validation.
        internal static void AddI2cDecoderBands(List<NativeProtocolGuide> guides, DecoderResult decoded)
        {
            if (guides == null) throw new ArgumentNullException("guides");
            if (decoded == null) throw new ArgumentNullException("decoded");
            if (decoded.Rows.Count != decoded.Annotations.Count
                || decoded.Rows.Count > NativeProtocolGuides.MaxGuides - guides.Count)
                throw new ArgumentException("I2C row/annotation count or guide budget mismatch.");
            var pending = new List<NativeProtocolGuide>();
            for (int i = 0; i < decoded.Rows.Count; i++)
            {
                DecoderRow row = decoded.Rows[i]; DecoderAnnotation a = decoded.Annotations[i];
                if (row == null || a == null || row.StartSeconds != a.StartSeconds || row.EndSeconds != a.EndSeconds)
                    throw new ArgumentException("I2C row and annotation spans differ.");
                RowLaneProvenance(row, 1); // refuse a conflicting source lane
                bool isByte = row.Kind == "i2c-addr" || row.Kind == "i2c-data";
                string condition = row.Kind == "i2c-start" ? "START"
                    : row.Kind == "i2c-restart" ? "RESTART" : row.Kind == "i2c-stop" ? "STOP" : null;
                if (isByte ? (row.Text != a.Label + " · ACK" && row.Text != a.Label + " · NACK")
                    : (condition == null || row.Text != condition || a.Label != condition))
                    throw new ArgumentException("I2C row kind and annotation do not agree.");
                AddI2cDecoderGuide(pending, a, isByte ? NativeProtocolShape.Frame : NativeProtocolShape.Cycle, 0);
            }
            guides.AddRange(pending);
        }

        // Rows in the current fixtures have Lane == -1. If a future decoder
        // supplies a conflicting role, fail closed rather than silently
        // assigning the event to the wrong simulated display lane.
        internal static NativeProtocolLaneProvenance RowLaneProvenance(DecoderRow row, int expectedSourceLane)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (expectedSourceLane < 0) throw new ArgumentOutOfRangeException("expectedSourceLane");
            if (row.Lane == -1) return NativeProtocolLaneProvenance.DisplayConvention;
            if (row.Lane == expectedSourceLane) return NativeProtocolLaneProvenance.SourceRole;
            throw new ArgumentException("Decoder row lane conflicts with the expected source role.", "row");
        }

        private static void AddI2cDecoderGuide(List<NativeProtocolGuide> guides, DecoderAnnotation a,
            NativeProtocolShape shape, int expectedTrack)
        {
            if (a == null || a.Lane != 1 || a.Track != expectedTrack)
                throw new ArgumentException("Unexpected I2C SDA lane or track.");
            guides.Add(new NativeProtocolGuide(NativeProtocolSource.Decoder, shape, 3,
                a.StartSeconds, a.EndSeconds, a.Label, 0, NativeProtocolLaneProvenance.SourceRole));
        }

        internal static void AddDecoderGuide(List<NativeProtocolGuide> guides, DecoderAnnotation a,
            NativeProtocolShape shape, int expectedTrack)
        {
            if (a == null || a.Lane != 0 || a.Track != expectedTrack)
                throw new ArgumentException("Unexpected decoder lane or track.");
            guides.Add(new NativeProtocolGuide(NativeProtocolSource.Decoder, shape, 1,
                a.StartSeconds, a.EndSeconds, a.Label, 0, NativeProtocolLaneProvenance.SourceRole));
        }

        private static bool ValidTicks(int start, int end, int length)
        {
            return start >= 0 && end > start && end <= length;
        }
    }
}
