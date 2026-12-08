using System;
using System.Threading;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Storage;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Coordinates a live hardware-independent planar acquisition session:
    ///   IPlanarAcquisitionDevice.PlanarDataAvailable
    ///     -> PlanarAcquisitionStore (raw Int8/Int16/Float64 planar pages + SimdEnvelopePyramid + GapLedger)
    ///     -> DeepRecordStream (optional raw planar disk stream, 4x-8x lower NVMe bandwidth)
    ///     -> PlanarConditioningTracker &amp; PlanarWindowMeasurements (30 Hz O(log N) live readouts).
    /// </summary>
    public sealed class PlanarLiveSession : IDisposable
    {
        private readonly IPlanarAcquisitionDevice _device;
        private readonly PlanarAcquisitionStore _store;
        private readonly ScopeDataTrace _trace;
        private readonly bool _normalizeIntegerWidth;
        private readonly int[] _scopeChannelsByPlane;
        private readonly int[] _planeByScopeChannel;
        private readonly PlanarConditioningTracker[] _conditioning;
        private readonly PlanarMeasurementSnapshot[] _latestMeasurements;
        // Deterministic regression seam for ingress between successive plane reads.
        internal Action<int> TestAfterMeasurementPlane;
        private readonly object _ingestGate = new object();
        private readonly object _detachGate = new object();
        private readonly object _frameWaitGate = new object();
        private bool _detached;
        private string[] _channelIdsByPlane;
        private DeepRecordStream _recorder;
        private int[] _recorderChannelByPlane;
        private LosslessCaptureStore[] _losslessRecorders;
        private double[][] _losslessScratch;

        private long _lastConsumedPublishedG;
        private long _rejectedFrames;
        private long _clockDomainRejectedFrames;
        private long _ingestedSamplesTotal;
        private long _ingestedFrames;
        private long _faultCount;
        private long _recorderRejectedChunks;
        private long _recorderUnindexedChunks;
        private bool _sessionIndexEstimated;
        private Exception _lastFault;
        private int _disposed;

        public PlanarLiveSession(
            IPlanarAcquisitionDevice device,
            SampleCodeFormat format,
            int[] scopeChannelsByPlane,
            long retentionSamplesPerChannel,
            SharedTimeAxis sharedTimeAxis)
            : this(device, format, scopeChannelsByPlane, retentionSamplesPerChannel, sharedTimeAxis, null)
        {
        }

        /// <param name="channelIdsByPlane">Optional expected device IDs in plane order.
        /// When omitted the first complete frame establishes that order.</param>
        public PlanarLiveSession(
            IPlanarAcquisitionDevice device,
            SampleCodeFormat format,
            int[] scopeChannelsByPlane,
            long retentionSamplesPerChannel,
            SharedTimeAxis sharedTimeAxis,
            string[] channelIdsByPlane)
            : this(device, format, scopeChannelsByPlane, retentionSamplesPerChannel, sharedTimeAxis, channelIdsByPlane, false)
        {
        }

        /// <summary>Optional compatibility normalization for devices that can
        /// switch between signed-byte and signed-word wire packets in one run.
        /// Int8 codes are left-aligned into Int16 without loss and their map is
        /// adjusted. Byte codes are expanded directly into the store pages.</summary>
        public PlanarLiveSession(IPlanarAcquisitionDevice device, SampleCodeFormat format,
            int[] scopeChannelsByPlane, long retentionSamplesPerChannel, SharedTimeAxis sharedTimeAxis,
            string[] channelIdsByPlane, bool normalizeIntegerWidth)
        {
            if (normalizeIntegerWidth && format != SampleCodeFormat.Int16)
                throw new ArgumentException("Integer width normalization requires an Int16 store.", "format");
            _normalizeIntegerWidth = normalizeIntegerWidth;
            if (device == null) throw new ArgumentNullException("device");
            if (scopeChannelsByPlane == null || scopeChannelsByPlane.Length == 0)
            {
                throw new ArgumentException("At least one channel is required.", "scopeChannelsByPlane");
            }
            _device = device;
            int planeCount = scopeChannelsByPlane.Length;
            _scopeChannelsByPlane = (int[])scopeChannelsByPlane.Clone();
            _planeByScopeChannel = new int[16];
            for (int i = 0; i < _planeByScopeChannel.Length; i++) _planeByScopeChannel[i] = -1;
            for (int p = 0; p < planeCount; p++)
            {
                int sc = scopeChannelsByPlane[p];
                if (sc < 0 || sc >= _planeByScopeChannel.Length || _planeByScopeChannel[sc] >= 0)
                    throw new ArgumentException("Scope channels must be unique and in range 0..15.", "scopeChannelsByPlane");
                _planeByScopeChannel[sc] = p;
            }
            if (channelIdsByPlane != null)
            {
                if (!ValidChannelIds(channelIdsByPlane, planeCount))
                    throw new ArgumentException("Expected channel IDs must be unique and match the plane count.", "channelIdsByPlane");
                _channelIdsByPlane = (string[])channelIdsByPlane.Clone();
            }

            _store = new PlanarAcquisitionStore(planeCount, format, retentionSamplesPerChannel, sharedTimeAxis);
            // Int8 codes are left-aligned into Int16 when width normalization is on:
            // stored = code8 * 256. The positive rail is therefore 127*256 = 32512,
            // not 32767. Using 32767 here silently disables positive clip detection.
            // This must run after the store constructor so it overrides the
            // store's Int16 rails with the normalized Int8-in-Int16 rails.
            if (_normalizeIntegerWidth)
            {
                _store.SetCodeRails(true, -32768.0, 32512.0);
            }
            _conditioning = new PlanarConditioningTracker[planeCount];
            _latestMeasurements = new PlanarMeasurementSnapshot[planeCount];
            for (int p = 0; p < planeCount; p++)
            {
                _conditioning[p] = new PlanarConditioningTracker();
            }

            _trace = ScopeDataTrace.TryCreateFromEnvironment(_device as IScopeDataTraceSource);
            try { _device.PlanarDataAvailable += OnPlanarFrameAvailable; }
            catch { if (_trace != null) _trace.Dispose(); throw; }
            try { if (_trace != null && _device is IScopeDataTraceIngress ingress) ingress.AttachScopeDataTrace(_trace); }
            catch (Exception) { /* telemetry must not affect session creation */ }
        }

        public PlanarAcquisitionStore Store { get { return _store; } }
        /// <summary>Optional per-session diagnostic collector; null unless enabled before session creation.</summary>
        public ScopeDataTrace Trace { get { return _trace; } }
        public int PlaneCount { get { return _scopeChannelsByPlane.Length; } }
        internal bool IsDisposed { get { return Volatile.Read(ref _disposed) != 0; } }

        /// <summary>
        /// Create a capability that can copy synchronized planar blocks without
        /// exposing this session, mutating source cursors, or taking lifecycle
        /// ownership. The caller must supply the Scope run identity that owns
        /// this session; retiring the capability never stops or disposes it.
        /// </summary>
        public PlanarLiveReadOnlyTap CreateReadOnlyTap(long runId)
        {
            if (IsDisposed) throw new ObjectDisposedException("PlanarLiveSession");
            return new PlanarLiveReadOnlyTap(this, runId);
        }
        public long IngestedSamplesTotal { get { return Volatile.Read(ref _ingestedSamplesTotal); } }
        public long IngestedFrames { get { return Volatile.Read(ref _ingestedFrames); } }
        public long RejectedFrames { get { return Volatile.Read(ref _rejectedFrames); } }
        public long ClockDomainRejectedFrames { get { return Volatile.Read(ref _clockDomainRejectedFrames); } }
        public long FaultCount { get { return Volatile.Read(ref _faultCount); } }
        public bool IsForDevice(IAcquisitionDevice device) { return object.ReferenceEquals(_device, device); }
        public long RecorderRejectedChunks { get { return Volatile.Read(ref _recorderRejectedChunks); } }
        /// <summary>Chunks withheld because the recorder format cannot encode
        /// the estimated-index provenance of this run.</summary>
        public long RecorderUnindexedChunks { get { return Volatile.Read(ref _recorderUnindexedChunks); } }
        /// <summary>Uncertainty is sticky for this session, even if its store
        /// is reset independently; create a new session for a new run.</summary>
        public bool SampleIndexEstimated { get { return Volatile.Read(ref _sessionIndexEstimated); } }
        public Exception LastFault { get { return Volatile.Read(ref _lastFault); } }

        public int GetScopeChannelForPlane(int planeIndex)
        {
            return _scopeChannelsByPlane[planeIndex];
        }

        public int GetPlaneForScopeChannel(int scopeChannel)
        {
            if (scopeChannel < 0 || scopeChannel >= _planeByScopeChannel.Length) return -1;
            return _planeByScopeChannel[scopeChannel];
        }

        public void AttachDeepRecorder(DeepRecordStream recorder, int[] recorderChannelByPlane)
        {
            if (recorder != null)
            {
                if (recorderChannelByPlane == null && recorder.Channels < PlaneCount)
                    throw new ArgumentException("The recorder has fewer channels than the session.", "recorder");
                if (recorderChannelByPlane != null)
                {
                    if (recorderChannelByPlane.Length != PlaneCount)
                        throw new ArgumentException("Recorder mapping must cover all planes.", "recorderChannelByPlane");
                    for (int p = 0; p < PlaneCount; p++)
                    {
                        int ch = recorderChannelByPlane[p];
                        if (ch < -1 || ch >= recorder.Channels)
                            throw new ArgumentException("Recorder channel is out of range.", "recorderChannelByPlane");
                        for (int q = 0; q < p; q++)
                            if (ch >= 0 && ch == recorderChannelByPlane[q])
                                throw new ArgumentException("Recorder channels must be unique.", "recorderChannelByPlane");
                    }
                }
            }
            lock (_ingestGate)
            {
                if (_disposed != 0) throw new ObjectDisposedException("PlanarLiveSession");
                _recorder = recorder;
                _recorderChannelByPlane = recorderChannelByPlane != null ? (int[])recorderChannelByPlane.Clone() : null;
            }
        }

        /// <summary>
        /// Phase 3: Attach per-plane LosslessCaptureStore sinks directly to the
        /// planar ingress callback (zero DeviceStreamSource dependency).
        /// Pass null to detach all lossless sinks.
        /// </summary>
        public void AttachLosslessRecorders(LosslessCaptureStore[] recordersByPlane)
        {
            if (recordersByPlane != null && recordersByPlane.Length != PlaneCount)
                throw new ArgumentException("Lossless recorder array must match plane count.", "recordersByPlane");
            lock (_ingestGate)
            {
                if (_disposed != 0)
                {
                    _losslessRecorders = null;
                    _losslessScratch = null;
                    return;
                }
                if (recordersByPlane == null)
                {
                    _losslessRecorders = null;
                    _losslessScratch = null;
                }
                else
                {
                    _losslessRecorders = (LosslessCaptureStore[])recordersByPlane.Clone();
                    if (_losslessScratch == null || _losslessScratch.Length != PlaneCount)
                        _losslessScratch = new double[PlaneCount][];
                }
            }
        }

        public void DetachLosslessRecorders()
        {
            AttachLosslessRecorders(null);
        }

        public bool WaitForNewFrame(ref long observedFrames, int timeoutMs)
        {
            if (Volatile.Read(ref _disposed) != 0) return false;
            lock (_frameWaitGate)
            {
                long cur = Volatile.Read(ref _ingestedFrames);
                if (cur != observedFrames) { observedFrames = cur; return true; }
                if (Volatile.Read(ref _disposed) != 0) return false;
                if (timeoutMs > 0) Monitor.Wait(_frameWaitGate, timeoutMs);
                cur = Volatile.Read(ref _ingestedFrames);
                if (cur != observedFrames) { observedFrames = cur; return true; }
                return false;
            }
        }

        public void PulseFrameWake()
        {
            lock (_frameWaitGate) { Monitor.PulseAll(_frameWaitGate); }
        }

        public ChannelLinearMap UpdateConditioningMap(int planeIndex, ScopeChannel scopeChannel)
        {
            return _conditioning[planeIndex].UpdateAndGetDisplayMap(_store, planeIndex, scopeChannel);
        }

        public PlanarMeasurementSnapshot MeasurePlane(
            int planeIndex,
            double measurementWindowSeconds,
            ScopeChannel scopeChannel)
        {
            return MeasurePlane(planeIndex, measurementWindowSeconds, scopeChannel, AcquireMode.Sample, 1, 1);
        }

        public PlanarMeasurementSnapshot MeasurePlane(
            int planeIndex,
            double measurementWindowSeconds,
            ScopeChannel scopeChannel,
            AcquireMode acquireMode,
            int decimFactor,
            int avgCount)
        {
            ChannelLinearMap map = _conditioning[planeIndex].UpdateAndGetDisplayMap(_store, planeIndex, scopeChannel);
            long firstValid;
            long published;
            double sr;
            _store.GetPublishedSpan(out firstValid, out published, out sr);
            if (published <= firstValid || !(sr > 0.0))
            {
                if (_trace != null) _trace.Record(ScopeDataTraceSite.MeasureEmpty, planeIndex, firstValid, published);
                return new PlanarMeasurementSnapshot();
            }

            long available = published - firstValid;
            double requested = measurementWindowSeconds * sr;
            long winSamples = !(measurementWindowSeconds > 0.0) || double.IsNaN(requested)
                || double.IsInfinity(requested) || requested >= available
                ? available : (long)Math.Max(1.0, Math.Ceiling(requested));
            long endG = published - 1L;
            long startG = endG - winSamples + 1L;
            if (startG < firstValid) startG = firstValid;

            bool bwLimit = scopeChannel != null && scopeChannel.BwLimit;
            if (_trace != null) _trace.Record(ScopeDataTraceSite.MeasureWindow, planeIndex, startG, endG);
            PlanarMeasurementSnapshot snap = PlanarWindowMeasurements.MeasureWindow(
                _store, planeIndex, startG, endG, map, bwLimit, acquireMode, decimFactor, avgCount);
            if (_trace != null)
            {
                long flags = (snap.HasData ? 1L : 0L) | (snap.HasDiscontinuity ? 2L : 0L)
                    | (snap.ConditionedWindowUnavailable ? 4L : 0L);
                long status = (long)snap.UnavailableReason * 8L + flags;
                _trace.Record(ScopeDataTraceSite.MeasureResult, planeIndex, snap.ValidSamples, status);
                _trace.Record(ScopeDataTraceSite.MeasureConfig, (long)acquireMode, decimFactor,
                    (long)avgCount * 2L + (bwLimit ? 1L : 0L));
                _trace.Record((ScopeDataTraceSite)((int)ScopeDataTraceSite.MeasurePlane0 + planeIndex), startG, endG, status);
            }
            _latestMeasurements[planeIndex] = snap;
            Action<int> measurementHook = TestAfterMeasurementPlane;
            if (measurementHook != null) measurementHook(planeIndex);
            return snap;
        }

        /// <summary>
        /// Measure several planes against one captured publication, calibration and rate boundary.
        /// Successful channel results carry the same inclusive G range. Returns false when no
        /// common window can be retained; a reset, calibration/rate transition, write fault, or
        /// eviction refuses the whole batch instead of publishing results from different live heads.
        /// A plane with an invalid conditioning map remains individually unavailable.
        /// </summary>
        public bool TryMeasurePlanes(int[] planeIndices, ScopeChannel[] scopeChannels, int count,
            double measurementWindowSeconds, AcquireMode acquireMode, int decimFactor, int avgCount,
            PlanarMeasurementSnapshot[] results)
        {
            if (planeIndices == null) throw new ArgumentNullException("planeIndices");
            if (scopeChannels == null) throw new ArgumentNullException("scopeChannels");
            if (results == null) throw new ArgumentNullException("results");
            if (count < 1 || count > planeIndices.Length || count > scopeChannels.Length || count > results.Length)
                throw new ArgumentOutOfRangeException("count");

            int boundaryPlane = -1;
            for (int i = 0; i < count; i++)
            {
                int plane = planeIndices[i];
                if (plane < -1 || plane >= PlaneCount)
                    throw new ArgumentOutOfRangeException("planeIndices");
                results[i] = PlanarWindowMeasurements.CreateEmpty();
                if (boundaryPlane < 0 && plane >= 0) boundaryPlane = plane;
            }
            if (boundaryPlane < 0) return false;

            ChannelLinearMap ignoredMap;
            long calibration, rateTransitions;
            PlanarStoreSnapshot boundary = _store.CaptureConditioningBoundary(boundaryPlane,
                out ignoredMap, out calibration, out rateTransitions);
            double sampleRateHz = boundary.SampleRateHz;
            long firstValid = boundary.FirstValidG;
            long published = boundary.PublishedG;
            if (!boundary.IsSeeded || published <= firstValid || !(sampleRateHz > 0.0)
                || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                return false;

            long available = published - firstValid;
            double requested = measurementWindowSeconds * sampleRateHz;
            long windowSamples = !(measurementWindowSeconds > 0.0) || double.IsNaN(requested)
                || double.IsInfinity(requested) || requested >= available
                ? available : (long)Math.Max(1.0, Math.Ceiling(requested));
            long endG = published - 1L;
            long startG = endG - windowSamples + 1L;
            if (startG < firstValid) startG = firstValid;

            bool allRead = true;
            for (int i = 0; i < count; i++)
            {
                int plane = planeIndices[i];
                ScopeChannel scope = scopeChannels[i];
                if (plane < 0 || scope == null) continue;
                if (_trace != null) _trace.Record(ScopeDataTraceSite.MeasureWindow, plane, startG, endG);

                ChannelLinearMap map = _conditioning[plane].UpdateAndGetDisplayMapAtBoundary(
                    _store, plane, scope, boundary, calibration, rateTransitions,
                    boundary.PublishedG, sampleRateHz);
                if (!map.IsValid)
                {
                    // Never publish a silent default snapshot here — a
                    // conditioning refusal is not "no data". Name it.
                    var unavailableMap = PlanarWindowMeasurements.CreateUnavailableSnapshot(
                        PlanarMeasurementUnavailableReason.ConditioningMapRefused, startG, endG);
                    unavailableMap.SampleRateHz = PlanarConditioningTracker.EffectiveProcessedRateHz(
                        sampleRateHz, acquireMode, decimFactor > 1 ? decimFactor : 1);
                    results[i] = unavailableMap;
                }
                else
                {
                    bool bwLimit = scope.BwLimit;
                    PlanarMeasurementSnapshot measured;
                    if (!PlanarWindowMeasurements.TryMeasureWindow(_store, boundary, plane,
                        startG, endG, map, bwLimit, acquireMode, decimFactor, avgCount, out measured))
                    {
                        allRead = false;
                        break;
                    }
                    // Provenance rides on HasDiscontinuity: amplitude
                    // stats cover the gap-excluded valid samples and
                    // frequency/duty time only the contiguous tail after
                    // the last gap. Blanking the whole window is what
                    // blinked the row on every wire hole; publish the
                    // honest gap-aware snapshot instead. True unavailability
                    // (rate transition, warmup, oversized processed window)
                    // still fail-closes unchanged.
                    results[i] = measured;
                }

                Action<int> measurementHook = TestAfterMeasurementPlane;
                if (measurementHook != null) measurementHook(plane);
            }

            if (!allRead || !_store.IsConditioningRangeCurrent(boundary, calibration, rateTransitions, startG, endG))
            {
                for (int i = 0; i < count; i++)
                {
                    int plane = planeIndices[i];
                    if (plane < 0 || scopeChannels[i] == null) continue;
                    results[i] = PlanarWindowMeasurements.CreateUnavailableSnapshot(
                        PlanarMeasurementUnavailableReason.SnapshotChanged, startG, endG);
                    results[i].SampleRateHz = PlanarConditioningTracker.EffectiveProcessedRateHz(
                        sampleRateHz, acquireMode, decimFactor > 1 ? decimFactor : 1);
                }
                allRead = false;
            }

            for (int i = 0; i < count; i++)
            {
                int plane = planeIndices[i];
                if (plane < 0 || scopeChannels[i] == null) continue;
                _latestMeasurements[plane] = results[i];
                if (_trace != null)
                {
                    PlanarMeasurementSnapshot snap = results[i];
                    long flags = (snap.HasData ? 1L : 0L) | (snap.HasDiscontinuity ? 2L : 0L)
                        | (snap.ConditionedWindowUnavailable ? 4L : 0L);
                    long status = (long)snap.UnavailableReason * 8L + flags;
                    _trace.Record(ScopeDataTraceSite.MeasureResult, plane, snap.ValidSamples, status);
                    _trace.Record(ScopeDataTraceSite.MeasureConfig, (long)acquireMode, decimFactor,
                        (long)avgCount * 2L + (scopeChannels[i].BwLimit ? 1L : 0L));
                    _trace.Record((ScopeDataTraceSite)((int)ScopeDataTraceSite.MeasurePlane0 + plane),
                        snap.WindowStartG, snap.WindowEndG, status);
                }
            }
            return allRead;
        }

        /// <summary>
        /// Returns the number of newly published samples per channel since the previous call.
        /// </summary>
        public long ConsumeNewSampleDelta(out long currentPublishedG)
        {
            currentPublishedG = _store.PublishedG;
            if (!_store.IsSeeded)
            {
                return 0L;
            }
            if (_lastConsumedPublishedG == 0L && _store.FirstValidG > 0L)
            {
                _lastConsumedPublishedG = _store.FirstValidG;
            }
            long delta = currentPublishedG - _lastConsumedPublishedG;
            if (delta < 0L) delta = 0L;
            _lastConsumedPublishedG = currentPublishedG;
            return delta;
        }

        private static bool ValidChannelIds(string[] ids, int count)
        {
            if (ids == null || ids.Length != count) return false;
            for (int i = 0; i < ids.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(ids[i])) return false;
                for (int j = 0; j < i; j++)
                    if (string.Equals(ids[i], ids[j], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        private bool HaveSharedClock(string[] ids)
        {
            if (ids.Length < 2) return true;
            IDeviceChannelClockDomains domains = _device as IDeviceChannelClockDomains;
            // A planar device without this optional interface asserts the
            // lockstep contract of IPlanarAcquisitionDevice itself.
            if (domains == null) return true;
            object first = domains.ClockIdentityForChannel(ids[0]);
            if (first == null) return false;
            for (int i = 1; i < ids.Length; i++)
                if (!object.ReferenceEquals(first, domains.ClockIdentityForChannel(ids[i]))) return false;
            return true;
        }

        // A few exact values from one accepted frame, once a second. Read the
        // store after append while the ingest owner still serializes writes.
        // Diagnostic failures are isolated from the acquisition contract.
        private void ProbeAcceptedFrame(PlanarFrameGroup grp)
        {
            try
            {
                _trace.ProbeContext(0, grp.FirstSampleIndex, grp.SampleCount);
                for (int p = 0; p < PlaneCount; p++)
                {
                    int ch = GetScopeChannelForPlane(p);
                    var map = _store.GetHardwareMap(p);
                    _trace.ProbeValue(ScopeTraceValueStage.FrameRate, ch, grp.FirstSampleIndex, grp.SampleRateHz);
                    _trace.ProbeValue(ScopeTraceValueStage.FrameFormat, ch, grp.FirstSampleIndex, (double)grp.Format);
                    _trace.ProbeValue(ScopeTraceValueStage.FrameEstimated, ch, grp.FirstSampleIndex, grp.SampleIndexEstimated ? 1 : 0);
                    _trace.ProbeValue(ScopeTraceValueStage.MapFlags, ch, grp.FirstSampleIndex, (map.IsValid ? 1 : 0) | (map.IsGnd ? 2 : 0));
                    _trace.ProbeValue(ScopeTraceValueStage.MapSlope, ch, grp.FirstSampleIndex, map.Slope);
                    _trace.ProbeValue(ScopeTraceValueStage.MapIntercept, ch, grp.FirstSampleIndex, map.Intercept);
                    // A short consecutive segment retains the intra-cycle
                    // shape needed to distinguish phase drift from a noisy
                    // three-point fit. Bound the total to 144 samples per
                    // checkpoint even on devices with many planes.
                    int prefix = Math.Min(grp.SampleCount, Math.Min(48, Math.Max(1, 144 / PlaneCount)));
                    for (int n = 0; n < prefix; n++)
                    {
                        double value = grp.Int8Planes != null && p < grp.Int8Planes.Length && grp.Int8Planes[p] != null
                            ? grp.Int8Planes[p][n]
                            : grp.Int16Planes != null && p < grp.Int16Planes.Length && grp.Int16Planes[p] != null
                            ? grp.Int16Planes[p][n] : grp.Float64Planes[p][n];
                        _trace.ProbeValue(ScopeTraceValueStage.IngressSeries, ch, grp.FirstSampleIndex + n, value);
                    }
                    int last = grp.SampleCount - 1;
                    for (int k = 0; k < 3 && last >= 0; k++)
                    {
                        int n = k == 0 ? 0 : k == 1 ? last / 2 : last;
                        if (k == 1 && n == 0 || k == 2 && n == last / 2) continue;
                        double input = grp.Int8Planes != null && p < grp.Int8Planes.Length && grp.Int8Planes[p] != null
                            ? grp.Int8Planes[p][n]
                            : grp.Int16Planes != null && p < grp.Int16Planes.Length && grp.Int16Planes[p] != null
                            ? grp.Int16Planes[p][n] : grp.Float64Planes[p][n];
                        long g = grp.FirstSampleIndex + n;
                        double stored;
                        bool ok = _store.TryReadRawSample(p, g, out stored);
                        _trace.ProbeValue(ScopeTraceValueStage.IngressCode, ch, g, input);
                        _trace.ProbeValue(ScopeTraceValueStage.StoredReadOk, ch, g, ok ? 1 : 0);
                        if (ok)
                        {
                            _trace.ProbeValue(ScopeTraceValueStage.StoredCode, ch, g, stored);
                            _trace.ProbeValue(ScopeTraceValueStage.HardwareVolts, ch, g, map.MapValue(stored));
                        }
                    }
                }
            }
            catch (Exception) { _trace.ProbeValue(ScopeTraceValueStage.ProbeError, 0, 0, 0); }
        }

        private void OnPlanarFrameAvailable(object sender, PlanarFrameEventArgs e)
        {
            if (Volatile.Read(ref _disposed) != 0 || e == null || e.Group == null) return;
            lock (_ingestGate)
            {
                if (_disposed != 0) return;
                try
                {
                    PlanarFrameGroup grp = e.Group;
                    if (_trace != null) _trace.Record(ScopeDataTraceSite.FrameIn, grp.FirstSampleIndex, grp.SampleCount,
                        grp.SampleIndexEstimated ? 1 : 0);
                    if (grp.SampleIndexEstimated) Volatile.Write(ref _sessionIndexEstimated, true);
                    if (_sessionIndexEstimated) _store.MarkSampleIndexEstimated();
                    if (!ValidChannelIds(grp.ChannelIds, PlaneCount))
                    {
                        if (_trace != null) _trace.Record(ScopeDataTraceSite.RejectIds, grp.FirstSampleIndex, grp.SampleCount, PlaneCount);
                        Interlocked.Increment(ref _rejectedFrames);
                        return;
                    }
                    if (!HaveSharedClock(grp.ChannelIds))
                    {
                        if (_trace != null) _trace.Record(ScopeDataTraceSite.RejectClock, grp.FirstSampleIndex, grp.SampleCount, PlaneCount);
                        Interlocked.Increment(ref _clockDomainRejectedFrames);
                        Interlocked.Increment(ref _rejectedFrames);
                        return;
                    }
                    if (_channelIdsByPlane != null)
                    {
                        for (int p = 0; p < PlaneCount; p++)
                        {
                            if (!string.Equals(_channelIdsByPlane[p], grp.ChannelIds[p], StringComparison.OrdinalIgnoreCase))
                            {
                                if (_trace != null) _trace.Record(ScopeDataTraceSite.RejectOrder, grp.FirstSampleIndex, grp.SampleCount, p);
                                Interlocked.Increment(ref _rejectedFrames);
                                return;
                            }
                        }
                    }
                    if (_store.IsFaulted)
                    {
                        // The first write exception is already captured. A
                        // poisoned store cannot recover without a new clock;
                        // reject later frames instead of repeatedly throwing.
                        if (_trace != null) _trace.Record(ScopeDataTraceSite.RejectStoreFault, grp.FirstSampleIndex, grp.SampleCount, 0);
                        Interlocked.Increment(ref _rejectedFrames);
                        return;
                    }
                    long previousPublished = _trace != null && _store.IsSeeded ? _store.PublishedG : -1L;
                    bool appended = _normalizeIntegerWidth && grp.Format == SampleCodeFormat.Int8
                        ? _store.AppendNormalizedByteFrame(grp) : _store.AppendFrameGroup(grp);
                    if (!appended)
                    {
                        if (_trace != null) _trace.Record(ScopeDataTraceSite.RejectAppend, grp.FirstSampleIndex, grp.SampleCount, (long)grp.Format);
                        Interlocked.Increment(ref _rejectedFrames);
                        return;
                    }
                    if (_trace != null && _trace.ProbeDue(0)) ProbeAcceptedFrame(grp);
                    if (_trace != null)
                    {
                        _trace.Record(ScopeDataTraceSite.FrameAccepted, grp.FirstSampleIndex, grp.SampleCount, _store.PublishedG);
                        if (previousPublished >= 0 && grp.FirstSampleIndex > previousPublished)
                            _trace.Record(ScopeDataTraceSite.GapObserved, previousPublished, grp.FirstSampleIndex,
                                grp.SampleIndexEstimated ? 1 : 0);
                    }
                    if (_channelIdsByPlane == null) _channelIdsByPlane = (string[])grp.ChannelIds.Clone();
                    long totalSamples = (long)grp.SampleCount * _store.ChannelCount;
                    Interlocked.Add(ref _ingestedSamplesTotal, totalSamples);
                    long ingested = Interlocked.Increment(ref _ingestedFrames);
                    if (_trace != null && (ingested & 63L) == 1L)
                        _trace.Record(ScopeDataTraceSite.StoreFrontierSampled64, _store.FirstValidG, _store.PublishedG, ingested);
                    if (_losslessRecorders != null && grp.SampleCount > 0)
                    {
                        ForwardToLosslessRecorders(_losslessRecorders, grp);
                    }
                    if (_recorder != null && grp.SampleCount > 0)
                    {
                        if (_store.SampleIndexEstimated && !_recorder.ApproximateIndices)
                        {
                            // ENFDEEP1 cannot carry uncertain positions.
                            // ENFDEEP2 marks the entire grid uncertain.
                            for (int p = 0; p < PlaneCount; p++)
                            {
                                if (_recorderChannelByPlane != null && _recorderChannelByPlane[p] < 0) continue;
                                if (_trace != null) _trace.Record(ScopeDataTraceSite.RecorderRejected, grp.FirstSampleIndex, grp.SampleCount, p);
                                Interlocked.Increment(ref _recorderUnindexedChunks);
                                Interlocked.Increment(ref _recorderRejectedChunks);
                            }
                        }
                        else ForwardToDeepRecorder(_recorder, _recorderChannelByPlane, grp);
                    }
                    lock (_frameWaitGate) { Monitor.PulseAll(_frameWaitGate); }
                }
                catch (Exception ex)
                {
                    if (_trace != null) _trace.Record(ScopeDataTraceSite.IngestException, e.Group.FirstSampleIndex, e.Group.SampleCount, 0);
                    Volatile.Write(ref _lastFault, ex);
                    Interlocked.Increment(ref _faultCount);
                    lock (_frameWaitGate) { Monitor.PulseAll(_frameWaitGate); }
                }
            }
        }

        private void ForwardToLosslessRecorders(LosslessCaptureStore[] recorders, PlanarFrameGroup grp)
        {
            int count = grp.SampleCount;
            if (count <= 0 || recorders == null) return;
            for (int p = 0; p < _store.ChannelCount && p < recorders.Length; p++)
            {
                LosslessCaptureStore store = recorders[p];
                if (store == null) continue;
                bool hasFrameMap = grp.LinearMaps != null && p < grp.LinearMaps.Length;
                ChannelLinearMap map = hasFrameMap ? grp.LinearMaps[p] : _store.GetHardwareMap(p);
                if (!hasFrameMap && _normalizeIntegerWidth && grp.Format == SampleCodeFormat.Int8)
                    map.Slope *= 256.0;
                double[] dst = _losslessScratch[p];
                if (dst == null || dst.Length < count)
                {
                    dst = new double[count];
                    _losslessScratch[p] = dst;
                }
                bool has8 = grp.Int8Planes != null && p < grp.Int8Planes.Length && grp.Int8Planes[p] != null;
                bool has16 = grp.Int16Planes != null && p < grp.Int16Planes.Length && grp.Int16Planes[p] != null;
                if (grp.Format == SampleCodeFormat.Int8 && has8)
                {
                    sbyte[] src = grp.Int8Planes[p];
                    for (int i = 0; i < count; i++) dst[i] = map.MapValue(src[i]);
                }
                else if (has16)
                {
                    short[] src = grp.Int16Planes[p];
                    for (int i = 0; i < count; i++) dst[i] = map.MapValue(src[i]);
                }
                else if (grp.Format == SampleCodeFormat.Float64 && grp.Float64Planes != null
                    && p < grp.Float64Planes.Length && grp.Float64Planes[p] != null)
                {
                    double[] src = grp.Float64Planes[p];
                    for (int i = 0; i < count; i++) dst[i] = map.MapValue(src[i]);
                }
                else
                {
                    continue;
                }
                store.Append(dst, count);
            }
        }

        private void ForwardToDeepRecorder(DeepRecordStream rec, int[] recMap, PlanarFrameGroup grp)
        {
            for (int p = 0; p < _store.ChannelCount; p++)
            {
                int recCh = recMap != null ? recMap[p] : p;
                if (recCh < 0) continue;
                bool has8 = grp.Int8Planes != null && p < grp.Int8Planes.Length && grp.Int8Planes[p] != null;
                bool has16 = grp.Int16Planes != null && p < grp.Int16Planes.Length && grp.Int16Planes[p] != null;
                bool hasFrameMap = grp.LinearMaps != null && p < grp.LinearMaps.Length;
                ChannelLinearMap map = hasFrameMap ? grp.LinearMaps[p] : _store.GetHardwareMap(p);
                // Raw codecs store the affine coefficients, not the validity
                // flags. Preserve invalid/grounded map semantics in those bytes.
                if (!map.IsValid) { map.Slope = double.NaN; map.Intercept = double.NaN; }
                else if (map.IsGnd) { map.Slope = 0.0; map.Intercept = 0.0; }
                bool accepted;
                if (grp.Format == SampleCodeFormat.Int8 && has8)
                    accepted = rec.AppendRawInt8(recCh, grp.FirstSampleIndex, grp.Int8Planes[p], 0, grp.SampleCount, map.Slope, map.Intercept);
                else if (grp.Format == SampleCodeFormat.Int8 && has16)
                {
                    // A stored-code map has already been converted; the recorder's
                    // helper expects the original source-code map instead.
                    if (!hasFrameMap && !grp.Int16ContainsSignedByteCodes) map.Slope /= 256.0;
                    accepted = rec.AppendRawInt8FromInt16(recCh, grp.FirstSampleIndex, grp.Int16Planes[p], 0, grp.SampleCount,
                        grp.Int16ContainsSignedByteCodes, map.Slope, map.Intercept);
                }
                else if (grp.Format == SampleCodeFormat.Int16 && has16)
                    accepted = rec.AppendRawInt16(recCh, grp.FirstSampleIndex, grp.Int16Planes[p], 0, grp.SampleCount, map.Slope, map.Intercept);
                else if (grp.Format == SampleCodeFormat.Int16 && has8)
                {
                    if (!hasFrameMap) map.Slope *= 256.0;
                    accepted = rec.AppendRawInt8(recCh, grp.FirstSampleIndex, grp.Int8Planes[p], 0, grp.SampleCount, map.Slope, map.Intercept);
                }
                else if (grp.Format == SampleCodeFormat.Float64 && grp.Float64Planes != null
                    && p < grp.Float64Planes.Length && grp.Float64Planes[p] != null)
                {
                    double[] values = grp.Float64Planes[p];
                    if (!map.IsValid || map.IsGnd || map.Slope != 1.0 || map.Intercept != 0.0)
                    {
                        values = new double[grp.SampleCount];
                        for (int i = 0; i < values.Length; i++) values[i] = map.MapValue(grp.Float64Planes[p][i]);
                    }
                    accepted = rec.Append(recCh, grp.FirstSampleIndex, values, grp.SampleCount);
                }
                else
                    throw new InvalidOperationException("Recorder source plane is unavailable.");
                if (!accepted)
                {
                    if (_trace != null) _trace.Record(ScopeDataTraceSite.RecorderRejected, grp.FirstSampleIndex, grp.SampleCount, p);
                    Interlocked.Increment(ref _recorderRejectedChunks);
                }
            }
        }

        /// <summary>Refuse new callbacks and unsubscribe without explicitly
        /// joining an in-flight callback. The device's event-removal accessor
        /// may itself block. Resources borrowed by that callback must
        /// remain alive until Dispose has completed. A recorder must not be
        /// closed or replaced merely because this method returned.</summary>
        public void RequestDetach()
        {
            lock (_detachGate)
            {
                Volatile.Write(ref _disposed, 1);
                if (!_detached)
                {
                    _device.PlanarDataAvailable -= OnPlanarFrameAvailable;
                    _detached = true;
                }
            }
            lock (_frameWaitGate) { Monitor.PulseAll(_frameWaitGate); }
        }

        public void Dispose()
        {
            RequestDetach();
            // Every caller waits for an already-running callback; a second
            // Dispose must not claim completion while the first is draining.
            // A stale event snapshot checks _disposed after taking this gate.
            lock (_ingestGate)
            {
                _recorder = null;
                _recorderChannelByPlane = null;
                _losslessRecorders = null;
                _losslessScratch = null;
            }
            try { if (_trace != null && _device is IScopeDataTraceIngress ingress) ingress.DetachScopeDataTrace(_trace); }
            catch (Exception) { }
            if (_trace != null) _trace.Dispose();
        }

    }
}
