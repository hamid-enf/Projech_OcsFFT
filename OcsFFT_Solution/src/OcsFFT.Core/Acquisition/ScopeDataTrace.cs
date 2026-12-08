using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Optional, nonblocking diagnostic sampling of a device instance.
    /// Values need not belong exclusively to the session requesting the sample.</summary>
    public interface IScopeDataTraceSource
    {
        void SampleScopeDataTrace(ScopeDataTrace trace);
    }

    /// <summary>Optional attachment for bounded ingress checkpoints.</summary>
    public interface IScopeDataTraceIngress
    {
        void AttachScopeDataTrace(ScopeDataTrace trace);
        void DetachScopeDataTrace(ScopeDataTrace trace);
    }

    // Values and their units are documented in docs/SCOPE_DATA_TRACE_FA.md.
    // Append sites; do not change existing site meanings without a version bump.
    public enum ScopeDataTraceSite
    {
        FrameIn, FrameAccepted, StoreFrontierSampled64, GapObserved, RejectIds, RejectClock, RejectOrder, RejectStoreFault,
        RejectAppend, IngestException, RecorderRejected,
        SyncRead, SyncAnomaly, SyncException, MeasureWindow, MeasureResult, MeasureConfig, MeasureEmpty,
        EdgeStart, EdgeScanSampled64, EdgeAnomaly, EdgeCandidate, EdgeCancel,
        AdvancedStart, AdvancedStepSampled64, AdvancedCapture, AdvancedCancel, AdvancedException,
        DisplayBuilt, DisplayBuildUnavailable, DisplayApplied, DisplayRejected,
        RollingProcessed, UdpLifetime, UdpLossLifetime, DeviceParser, DeviceParserEvents,
        DeviceParserGaps, DeviceFrameLifetime, DeviceGateBusy, DeviceSampleException,
        DrainTick, DrainFault, LegacyChunk, LegacyConfig, LegacySeam, LegacyOutput,
        LegacyPlane0, LegacyPlane1, LegacyPlane2, LegacyPlane3,
        LegacyPlane4, LegacyPlane5, LegacyPlane6, LegacyPlane7,
        LegacyPlane8, LegacyPlane9, LegacyPlane10, LegacyPlane11,
        LegacyPlane12, LegacyPlane13, LegacyPlane14, LegacyPlane15,
        MeasurePlane0, MeasurePlane1, MeasurePlane2, MeasurePlane3,
        MeasurePlane4, MeasurePlane5, MeasurePlane6, MeasurePlane7,
        MeasurePlane8, MeasurePlane9, MeasurePlane10, MeasurePlane11,
        MeasurePlane12, MeasurePlane13, MeasurePlane14, MeasurePlane15,
        BuildRawPoints, BuildRawPyramid, BuildProcessedPoints, BuildProcessedBuckets, BuildProcessedPyramid,
        DisplayConfig, DisplayMathUnavailable, DisplayWorkerException,
        TriggerRun, TriggerConfig, TriggerFastPath, TriggerFallbackPath, TriggerOutcome, TriggerLoopFault,
        SegmentConfig, SegmentCaptured, SegmentOutcome, AutoSweepPath,
        DeviceReplay, DeviceReplayQueue, DeviceReplayGateBusy,
        DisplayAppliedRange,
        ProbeContext, ProbeValue,
        DisplayClockRejected, DisplayPublished, DisplayNoSlot, DisplaySlotRejected, DisplayAxisUnseeded,
        TcpLifetime, TcpErrorsLifetime,
        Count
    }

    // Numeric values are append-only; see the trace guide for stage and index domains.
    public enum ScopeTraceValueStage
    {
        IngressCode = 1, StoredCode, HardwareVolts, MapSlope, MapIntercept,
        RollingInput, RollingConditioned, RollingAcquired,
        LegacyInput, LegacyAcquired, TriggerRaw, TriggerDecimated, TriggerConditioned,
        TriggerView, DisplayPoint, DisplayTime, DisplayBucketMin, DisplayBucketMax,
        DisplayBucketFlags, ChartValue, DisplayVdiv, DisplayPosition,
        StoredReadOk, FrameRate, FrameFormat, FrameEstimated, MapFlags, ProbeError, ChartReadOk,
        DatagramSid, DatagramReplay, DatagramAccepted, DatagramFrameSeq, DatagramFrameCount, DecodedCode, DecodedSum, DecodedFormat, DisplayRoute, DisplayMode,
        ChartMin, ChartMax, ChartFlags, ChartTime, DisplayCount, DisplayLeft, DisplayRight,
        RollingMode, RollingDecimation, RollingDepth, RollingRate, RollingSeam,
        LegacyConditioned, TriggerDecimation, TriggerIndex, TriggerVisible, TriggerDisplayMode,
        ChartBitmap, ChartRebuilt, ChartRenderMs, ChartLineMask, TriggerTimeOrigin, TriggerRate,
        AutoInput, AutoConditioned, AutoAcquired, AutoView, XyX, XyY,
        PersistenceInput, PersistenceConditioned, PersistenceOutput, PersistenceDisplay, PersistencePainted, PersistenceMeta,
        FrontEndCoupling, FrontEndBandwidth, FrontEndProbe, FrontEndScale, FrontEndOffset, FrontEndInvert,
        DisplayMapSlope, DisplayMapIntercept, DisplaySinc, XySelectedX, XySelectedY, XyRoute, XyGuard,
        IngressSeries, WireCodeSeries, WireCompared, WireMismatches
    }

    /// <summary>
    /// Configurable per-session bounded diagnostic counters and sampled numeric
    /// checkpoints. Neither strings nor complete waveforms are retained. The snapshots are intentionally
    /// non-transactional: a, b, c, count and timestamps may reflect concurrent
    /// records. This must not be used to make acquisition decisions.
    /// </summary>
    public sealed class ScopeDataTrace : IDisposable
    {
        public const string EnvironmentVariable = "OCSFFT_SCOPE_TRACE";
        private static long _nextId;
        // Application opts in after logger initialization; libraries and tests
        // remain opt-in. OCSFFT_SCOPE_TRACE=0 always explicitly disables it.
        public static bool EnabledByDefault { get; set; }
        private readonly long[] _probeLastTicks = new long[256];
        private readonly long[] _counts = new long[(int)ScopeDataTraceSite.Count];
        private readonly long[] _a = new long[(int)ScopeDataTraceSite.Count];
        private readonly long[] _b = new long[(int)ScopeDataTraceSite.Count];
        private readonly long[] _c = new long[(int)ScopeDataTraceSite.Count];
        private readonly long[] _lastTicks = new long[(int)ScopeDataTraceSite.Count];
        private readonly long _created = Stopwatch.GetTimestamp();
        private readonly long _id = Interlocked.Increment(ref _nextId);
        private Timer _timer;
        private IScopeDataTraceSource _source;
        private int _writing;
        private int _closed;
        private long _skippedReports;
        public const int EventCapacity = 1024;
        private struct TraceEvent
        {
            public long Ticks, A, B, C, Sequence;
            public int Site, Thread;
        }
        private readonly object _eventGate = new object();
        private readonly TraceEvent[] _events = new TraceEvent[EventCapacity];
        private int _eventStart, _eventCount;
        private long _eventSequence, _eventOverwritten, _eventContended;

        private ScopeDataTrace() { }

        public static bool IsEnabled
        {
            get
            {
                string setting = Environment.GetEnvironmentVariable(EnvironmentVariable);
                if (string.Equals(setting, "0", StringComparison.Ordinal)) return false;
                return string.Equals(setting, "1", StringComparison.Ordinal) || EnabledByDefault;
            }
        }

        /// <summary>Environment is read once per session. A diagnostics failure
        /// cannot reject or alter an acquisition.</summary>
        public static ScopeDataTrace TryCreateFromEnvironment(IScopeDataTraceSource source)
        {
            try
            {
                if (!IsEnabled) return null;
                var trace = new ScopeDataTrace();
                trace._source = source;
                trace._timer = new Timer(trace.OnTimer, null, 0, 1000);
                return trace;
            }
            catch (Exception) { return null; }
        }

        // Test seam: no timer, logger, or environment mutation.
        internal static ScopeDataTrace CreateForTest() { return new ScopeDataTrace(); }
        public long Id { get { return _id; } }

        public void Record(ScopeDataTraceSite site, long a, long b, long c)
        {
            int i = (int)site;
            if ((uint)i >= (uint)ScopeDataTraceSite.Count || Volatile.Read(ref _closed) != 0) return;
            Interlocked.Exchange(ref _a[i], a);
            Interlocked.Exchange(ref _b[i], b);
            Interlocked.Exchange(ref _c[i], c);
            long now = Stopwatch.GetTimestamp();
            Interlocked.Exchange(ref _lastTicks[i], now);
            Interlocked.Increment(ref _counts[i]);
            if (IsEventSite(site)) RecordEvent(i, now, a, b, c);
        }

        /// <summary>One bounded checkpoint per group/lane per second. A lane
        /// is per channel for independent legacy streams, zero for lockstep
        /// batches. A missed event is counted, never waits for disk or a lock.</summary>
        public bool ProbeDue(int group, int lane = 0)
        {
            if ((uint)group >= 16 || (uint)lane >= 16 || Volatile.Read(ref _closed) != 0) return false;
            int i = group * 16 + lane;
            long now = Stopwatch.GetTimestamp();
            long last = Interlocked.Read(ref _probeLastTicks[i]);
            if (last != 0 && now - last < Stopwatch.Frequency) return false;
            return Interlocked.CompareExchange(ref _probeLastTicks[i], now, last) == last;
        }

        public void ProbeContext(int group, long anchor, long count, int lane = 0)
        {
            Record(ScopeDataTraceSite.ProbeContext, group | (lane << 8), anchor, count);
        }

        // channel is a zero-based scope channel, index is documented per stage.
        public void ProbeValue(ScopeTraceValueStage stage, int channel, long index, double value)
        {
            if ((uint)channel > 255) return;
            Record(ScopeDataTraceSite.ProbeValue, ((long)stage << 8) | (uint)channel,
                index, BitConverter.DoubleToInt64Bits(value));
        }

        public void ProbeArray(ScopeTraceValueStage stage, int channel, long anchor, double[] values)
        {
            ProbeValue(stage, channel, -1, values == null ? -1 : values.Length);
            if (values == null || values.Length == 0) return;
            int last = values.Length - 1, middle = last / 2;
            ProbeValue(stage, channel, anchor, values[0]);
            if (middle > 0) ProbeValue(stage, channel, anchor + middle, values[middle]);
            if (last > middle) ProbeValue(stage, channel, anchor + last, values[last]);
        }

        public void ProbeSpan(ScopeTraceValueStage stage, int channel, long anchor, double[] values, int count)
        {
            ProbeValue(stage, channel, -1, values == null || count < 0 || count > values.Length ? -1 : count);
            if (values == null || count <= 0 || count > values.Length) return;
            int last = count - 1, middle = last / 2;
            ProbeValue(stage, channel, anchor, values[0]);
            if (middle > 0) ProbeValue(stage, channel, anchor + middle, values[middle]);
            if (last > middle) ProbeValue(stage, channel, anchor + last, values[last]);
        }

        /// <summary>Non-atomic observation of the configured front-end fields,
        /// not proof the configuration stayed stable throughout processing.</summary>
        public void ProbeFrontEnd(int channel, Enf.OcsFFT.Core.Signals.ScopeChannel settings)
        {
            if (settings == null) return;
            ProbeValue(ScopeTraceValueStage.FrontEndCoupling, channel, 0, (int)settings.Coupling);
            ProbeValue(ScopeTraceValueStage.FrontEndBandwidth, channel, 0, settings.BwLimit ? 1 : 0);
            ProbeValue(ScopeTraceValueStage.FrontEndProbe, channel, 0, settings.Probe);
            ProbeValue(ScopeTraceValueStage.FrontEndScale, channel, 0, settings.Scale);
            ProbeValue(ScopeTraceValueStage.FrontEndOffset, channel, 0, settings.Offset);
            ProbeValue(ScopeTraceValueStage.FrontEndInvert, channel, 0, settings.Invert ? 1 : 0);
        }

        // The caller supplies channel order; indices here are local array
        // offsets unless an explicit raw-grid anchor is supplied.
        public void ProbePlanes(ScopeTraceValueStage stage, double[][] planes, long anchor = 0)
        {
            if (planes == null) return;
            for (int ch = 0; ch < planes.Length && ch < 16; ch++)
                ProbeArray(stage, ch, anchor, planes[ch]);
        }

        private static bool IsEventSite(ScopeDataTraceSite site)
        {
            switch (site)
            {
                case ScopeDataTraceSite.ProbeContext: case ScopeDataTraceSite.ProbeValue:
                case ScopeDataTraceSite.GapObserved:
                case ScopeDataTraceSite.RejectIds: case ScopeDataTraceSite.RejectClock:
                case ScopeDataTraceSite.RejectOrder: case ScopeDataTraceSite.RejectStoreFault:
                case ScopeDataTraceSite.RejectAppend: case ScopeDataTraceSite.IngestException:
                case ScopeDataTraceSite.RecorderRejected: case ScopeDataTraceSite.SyncAnomaly:
                case ScopeDataTraceSite.SyncException: case ScopeDataTraceSite.EdgeAnomaly:
                case ScopeDataTraceSite.EdgeCandidate: case ScopeDataTraceSite.EdgeCancel:
                case ScopeDataTraceSite.AdvancedCapture: case ScopeDataTraceSite.AdvancedCancel:
                case ScopeDataTraceSite.AdvancedException: case ScopeDataTraceSite.DrainFault:
                case ScopeDataTraceSite.LegacySeam: case ScopeDataTraceSite.DisplayWorkerException:
                case ScopeDataTraceSite.DeviceSampleException: case ScopeDataTraceSite.TriggerLoopFault:
                case ScopeDataTraceSite.SegmentCaptured: case ScopeDataTraceSite.SegmentOutcome:
                    return true;
                default: return false;
            }
        }

        private void RecordEvent(int site, long ticks, long a, long b, long c)
        {
            // Diagnostics must never wait on the consumer or on other writers.
            if (!Monitor.TryEnter(_eventGate)) { Interlocked.Increment(ref _eventContended); return; }
            try
            {
                if (Volatile.Read(ref _closed) != 0) return;
                if (_eventCount == EventCapacity)
                {
                    _eventStart = (_eventStart + 1) % EventCapacity;
                    _eventCount--;
                    Interlocked.Increment(ref _eventOverwritten);
                }
                int slot = (_eventStart + _eventCount++) % EventCapacity;
                _events[slot] = new TraceEvent { Ticks = ticks, A = a, B = b, C = c,
                    Site = site, Thread = Environment.CurrentManagedThreadId, Sequence = ++_eventSequence };
            }
            finally { Monitor.Exit(_eventGate); }
        }

        // The background reporter drains a bounded batch; entries are coherent
        // under the gate. Writers never wait and account for contention.
        internal string DrainEvents()
        {
            TraceEvent[] batch;
            long overwritten;
            lock (_eventGate)
            {
                if (_eventCount == 0) return null;
                batch = new TraceEvent[_eventCount];
                for (int i = 0; i < batch.Length; i++) batch[i] = _events[(_eventStart + i) % EventCapacity];
                _eventStart = _eventCount = 0;
                overwritten = _eventOverwritten;
            }
            var ci = CultureInfo.InvariantCulture;
            var text = new StringBuilder(256 + batch.Length * 48);
            text.Append("SCOPE_TRACE_EVENTS v=1 id=").Append(_id.ToString(ci));
            text.Append(" overwritten_total=").Append(overwritten.ToString(ci));
            text.Append(" contended_total=").Append(Interlocked.Read(ref _eventContended).ToString(ci));
            for (int i = 0; i < batch.Length; i++)
            {
                TraceEvent e = batch[i];
                if (e.Site == (int)ScopeDataTraceSite.ProbeValue)
                {
                    text.Append(" probe=").Append(e.Sequence.ToString(ci)).Append(',')
                        .Append(ToMs(e.Ticks - _created).ToString(ci)).Append(',')
                        .Append(e.Thread.ToString(ci)).Append(',')
                        .Append(((ScopeTraceValueStage)(e.A >> 8)).ToString()).Append(',')
                        .Append((e.A & 255).ToString(ci)).Append(',').Append(e.B.ToString(ci))
                        .Append(',').Append(BitConverter.Int64BitsToDouble(e.C).ToString("R", ci));
                    continue;
                }
                text.Append(" event=").Append(e.Sequence.ToString(ci)).Append(',')
                    .Append(ToMs(e.Ticks - _created).ToString(ci)).Append(',')
                    .Append(((ScopeDataTraceSite)e.Site).ToString()).Append(',')
                    .Append(e.Thread.ToString(ci)).Append(',').Append(e.A.ToString(ci)).Append(',')
                    .Append(e.B.ToString(ci)).Append(',').Append(e.C.ToString(ci));
            }
            return text.ToString();
        }

        public string Snapshot(string phase)
        {
            var ci = CultureInfo.InvariantCulture;
            long now = Stopwatch.GetTimestamp();
            var text = new StringBuilder(2048);
            text.Append("SCOPE_TRACE v=1 id=").Append(_id.ToString(ci));
            text.Append(" phase=").Append(phase == "end" ? "end" : "periodic");
            text.Append(" elapsed_ms=").Append(ToMs(now - _created).ToString(ci));
            text.Append(" skipped_reports=").Append(Interlocked.Read(ref _skippedReports).ToString(ci));
            text.Append(" event_overwritten=").Append(Interlocked.Read(ref _eventOverwritten).ToString(ci));
            text.Append(" event_contended=").Append(Interlocked.Read(ref _eventContended).ToString(ci));
            text.Append(" snapshot=non_atomic probe_schema=1 probe_interval_ms=1000 event_capacity=1024");
            for (int i = 0; i < (int)ScopeDataTraceSite.Count; i++)
            {
                long count = Interlocked.Read(ref _counts[i]);
                long ticks = Interlocked.Read(ref _lastTicks[i]);
                text.Append(' ').Append(((ScopeDataTraceSite)i).ToString()).Append('=');
                text.Append(count.ToString(ci)).Append(',');
                text.Append((ticks == 0 ? -1L : ToMs(now - ticks)).ToString(ci)).Append(',');
                text.Append(Interlocked.Read(ref _a[i]).ToString(ci)).Append(',');
                text.Append(Interlocked.Read(ref _b[i]).ToString(ci)).Append(',');
                text.Append(Interlocked.Read(ref _c[i]).ToString(ci));
            }
            return text.ToString();
        }

        private static long ToMs(long ticks)
        {
            if (ticks <= 0) return 0;
            return (long)((double)ticks * 1000.0 / Stopwatch.Frequency);
        }

        private void OnTimer(object ignored)
        {
            if (Volatile.Read(ref _closed) != 0) return;
            if (Interlocked.CompareExchange(ref _writing, 1, 0) != 0)
            {
                Interlocked.Increment(ref _skippedReports);
                return;
            }
            try
            {
                if (Volatile.Read(ref _closed) == 0)
                {
                    try { if (_source != null) _source.SampleScopeDataTrace(this); }
                    catch (Exception) { Record(ScopeDataTraceSite.DeviceSampleException, 0, 0, 0); }
                    Log.Debug(Snapshot("periodic"));   // 1 Hz — Deep level only
                    string events = DrainEvents();
                    if (events != null) Log.Debug(events);
                }
            }
            catch (Exception) { /* telemetry cannot take down acquisition */ }
            finally { Volatile.Write(ref _writing, 0); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            Timer timer = Interlocked.Exchange(ref _timer, null);
            if (timer != null) timer.Dispose();
            try
            {
                Log.Info(Snapshot("end"));
                string events = DrainEvents();
                if (events != null) Log.Info(events);
            }
            catch (Exception) { }
        }
    }
}
