// Host-side custom raw-event trigger. Requires an honest continuous stream;
// a finite board snapshot cannot wait for a user-selected start condition.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Transport
{
    public sealed partial class EnfDevice
    {
        public EnfLogicCapture CaptureRawEventRecord(int rateHz, int depth,
            LogicEventSequence start, LogicEventSequence end, int preSamples,
            int groups, ushort laneMask, int timeoutMs, bool autoRollover,
            Func<bool> abort = null)
        {
            if (start == null) throw new ArgumentNullException("start");
            if (depth < 16 || depth > LogicLaws.HostFreezeMaximumSamples)
                throw new ArgumentOutOfRangeException("depth");
            int lanes = LogicLaws.CaptureLaneExtent(Capabilities, groups);
            if (lanes == 0 || start.Lane >= lanes || (end != null && end.Lane >= lanes))
                throw new ArgumentException("The selected raw event lane is not present on this board.");
            if ((laneMask & (1u << start.Lane)) == 0
                || (end != null && (laneMask & (1u << end.Lane)) == 0))
                throw new ArgumentException("A raw event lane is disabled in the acquisition mask.", "laneMask");
            preSamples = Math.Max(0, Math.Min(depth - 1, preSamples));
            int boardDepth = QueryLogicDepthMax(groups);
            int ring = boardDepth > 0 ? Math.Min(65504, boardDepth) : 0;
            if (ring < 16) throw new InvalidOperationException("No usable board logic ring.");
            // Includes the output, pre-history and optional Auto tail. An OOM
            // happens BEFORE ARM, never while the small board ring laps us.
            var collector = new LogicEventCollector(depth, preSamples, start, end, autoRollover);
            if (abort != null && abort()) return null;
            EnfLogicEcho applied = SetLogic(rateHz, ring, 0, 0, 0, groups, laneMask);
            int actualRate = applied.RateHz > 0 ? applied.RateHz : LogicLaws.QuantizeTimerRate(rateHz);
            string refusal;
            bool push;
            if (!TryArmLogicStream(out refusal, out push))
            {
                try { StopLogic(); } catch { }
                throw new InvalidOperationException("Raw custom trigger requires continuous streaming; "
                    + (string.IsNullOrEmpty(refusal) ? "STREAM_ARM unsupported." : refusal));
            }
            var timer = Stopwatch.StartNew();
            long lastDataMs = timer.ElapsedMilliseconds;
            try
            {
                while (!collector.Complete && !collector.EndMissing)
                {
                    if (abort != null && abort()) return null;
                    uint dropped, chunkRate;
                    ushort[] chunk = push
                        ? WaitDequeueLogicStreamPush(20, out dropped, out chunkRate)
                        : ReadLogicStreamSlice(236, out dropped, out chunkRate);
                    if (chunkRate > 0 && chunkRate != (uint)actualRate)
                        throw new InvalidOperationException("Raw trigger stream rate changed; time axis unknown.");
                    if (push && dropped > 0)
                        throw new InvalidOperationException("Raw trigger push reported " + dropped
                            + " missing samples; this firmware cannot certify an unbroken trigger window.");
                    collector.Append(chunk, dropped);
                    if (collector.Interrupted)
                        throw new InvalidOperationException("Raw trigger range crossed " + dropped
                            + " missing samples; incomplete range discarded.");
                    if (collector.EndMissing)
                        throw new InvalidOperationException("Raw trigger end event was not seen within the selected depth; incomplete range discarded.");
                    if (chunk != null && chunk.Length > 0) lastDataMs = timer.ElapsedMilliseconds;
                    if (!collector.Triggered && timer.ElapsedMilliseconds >= Math.Max(60, timeoutMs)) break;
                    if (collector.Triggered && timer.ElapsedMilliseconds - lastDataMs >= 5000)
                        throw new TimeoutException("Raw trigger stream stalled after start; incomplete range discarded.");
                    if ((chunk == null || chunk.Length == 0) && !push) Thread.Sleep(4);
                }
            }
            finally
            {
                StopLogic(); // a failed STOP never reports a successful record
            }
            ushort[] words = collector.Complete ? collector.TriggeredWords()
                : autoRollover ? collector.AutoTail() : new ushort[0];
            return new EnfLogicCapture
            {
                RequestedDepth = depth,
                Depth = words.Length,
                DepthMax = boardDepth,
                HostAssembled = true,
                ActualRateHz = actualRate,
                Groups = groups,
                Words = words,
                Triggered = collector.Complete,
                AutoRolled = !collector.Complete && words.Length > 0,
                TriggerSampleIndex = collector.Complete ? collector.TriggerSampleIndex : -1,
                RangeEndSampleIndex = collector.Complete ? collector.EndSampleIndex : -1,
                Note = collector.ReportedDroppedSamples > 0
                    ? "Earlier pre-trigger segments were discarded after "
                        + collector.ReportedDroppedSamples.ToString(CultureInfo.InvariantCulture)
                        + " reported missing samples."
                    : "HOST raw event trigger; physical sampling and link continuity need board verification."
            };
        }
    }
}
