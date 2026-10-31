// Adapters for a small synthetic protocol preview, not acquisition or output.
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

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

        /// <summary>Copy the product's UART preview and its exact supplied
        /// ticks. This is one preview pass: longer product previews may compress
        /// idle intervals and it is not a record of actual hardware output.
        /// Bit cells carry no command identity in the plan, so GroupId stays 0;
        /// only explicit command/cycle indices supply group membership.
        /// The caller must not mutate the plan while this copy is made.</summary>
        public static LabProtocolSnapshot EncoderSnapshot(CompiledProtocolPlan plan)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (plan.Protocol != EncoderProtocolKind.Uart || plan.Roles == null || plan.Roles.Length != 1
                || plan.RepeatMode != EncoderRepeatMode.SingleShot || plan.Clock == null || plan.Clock.Refused
                || !NativeTrace.IsFinite(plan.Clock.Fout) || plan.Clock.Fout <= 0
                || plan.PreviewWords == null || plan.PreviewWords.Length < 1 || plan.PreviewWords.Length >= NativeTrace.MaxSamples
                || plan.CommandCount != plan.CommandSpans.Count
                || (long)plan.CommandSpans.Count + plan.CycleSpans.Count + plan.BitCells.Count > NativeProtocolGuides.MaxGuides)
                throw new ArgumentException("Invalid or unsupported UART preview plan.", "plan");
            int length = plan.PreviewWords.Length;
            double rate = plan.Clock.Fout;
            var times = new double[length + 1]; var levels = new double[length + 1];
            for (int tick = 0; tick < length; tick++)
            {
                times[tick] = tick / rate;
                uint word = plan.PreviewWords[tick];
                if ((word & ~1u) != 0u) throw new ArgumentException("Preview has an unrepresented role.", "plan");
                levels[tick] = (word & 1u) != 0u ? 1.0 : 0.0;
            }
            times[length] = length / rate;
            levels[length] = levels[length - 1];
            var trace = new NativeTrace(times, levels, null, NativeTraceMode.DigitalStep);
            var document = new NativeChartDocument(NativeChartLayout.DigitalLanes,
                new[] { new NativeChartSeries("UART ENC", trace) }, -0.2, 1.2);
            var guides = new List<NativeProtocolGuide>();
            var groups = new HashSet<int>();
            foreach (ProtocolCommandSpan span in plan.CommandSpans)
            {
                if (span == null || span.CommandIndex < 0 || span.CommandIndex >= 999999
                    || !groups.Add(span.CommandIndex) || !ValidTicks(span.StartTick, span.EndTick, length))
                    throw new ArgumentException("Invalid command metadata.", "plan");
                int group = span.CommandIndex + 1;
                guides.Add(new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Frame, 0,
                    span.StartTick / rate, span.EndTick / rate, "CMD G" + group.ToString(CultureInfo.InvariantCulture), group));
            }
            foreach (ProtocolCycleSpan span in plan.CycleSpans)
            {
                if (span == null || !groups.Contains(span.CommandIndex) || !ValidTicks(span.StartTick, span.EndTick, length))
                    throw new ArgumentException("Invalid cycle metadata.", "plan");
                guides.Add(new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Cycle, 0,
                    span.StartTick / rate, span.EndTick / rate, span.Label, span.CommandIndex + 1));
            }
            foreach (ProtocolBitCell bit in plan.BitCells)
            {
                if (bit == null || bit.DataRoleIndex != 0 || bit.BitValue < -1 || bit.BitValue > 1
                    || (bit.Tag == "0" && bit.BitValue != 0) || (bit.Tag == "1" && bit.BitValue != 1)
                    || !ValidTicks(bit.StartTick, bit.EndTick, length))
                    throw new ArgumentException("Invalid bit-cell metadata.", "plan");
                string label = bit.Tag;
                if (bit.BitValue >= 0 && label != "0" && label != "1")
                    label += "=" + bit.BitValue.ToString(CultureInfo.InvariantCulture);
                guides.Add(new NativeProtocolGuide(NativeProtocolSource.Encoder, NativeProtocolShape.Bit, 0,
                    bit.StartTick / rate, bit.EndTick / rate, label, 0));
            }
            return new LabProtocolSnapshot(document, guides.ToArray());
        }

        private static bool ValidTicks(int start, int end, int length)
        {
            return start >= 0 && end > start && end <= length;
        }
    }
}
