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
        Count
    }

    /// <summary>
    /// Opt-in, per-session bounded diagnostic counters. No samples or strings
    /// are retained by the hot-path recorder. The snapshots are intentionally
    /// non-transactional: a, b, c, count and timestamps may reflect concurrent
    /// records. This must not be used to make acquisition decisions.
    /// </summary>
    public sealed class ScopeDataTrace : IDisposable
    {
        public const string EnvironmentVariable = "OCSFFT_SCOPE_TRACE";
        private static long _nextId;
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

        private ScopeDataTrace() { }

        /// <summary>Environment is read once per session. A diagnostics failure
        /// cannot reject or alter an acquisition.</summary>
        public static ScopeDataTrace TryCreateFromEnvironment(IScopeDataTraceSource source)
        {
            try
            {
                if (!string.Equals(Environment.GetEnvironmentVariable(EnvironmentVariable), "1", StringComparison.Ordinal)) return null;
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
            Interlocked.Exchange(ref _lastTicks[i], Stopwatch.GetTimestamp());
            Interlocked.Increment(ref _counts[i]);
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
            text.Append(" snapshot=non_atomic");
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
                    Log.Info(Snapshot("periodic"));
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
            try { Log.Info(Snapshot("end")); } catch (Exception) { }
        }
    }
}
