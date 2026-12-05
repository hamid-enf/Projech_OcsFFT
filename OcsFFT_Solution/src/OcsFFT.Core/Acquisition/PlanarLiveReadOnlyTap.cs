using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Outcome of a read-only planar live cursor poll.</summary>
    public enum PlanarLiveReadStatus
    {
        Data,
        NoData,
        Retired,
        ConfigurationChanged,
        StoreFaulted
    }

    /// <summary>
    /// Immutable, caller-owned view of one synchronized planar store segment.
    /// Sample arrays are never exposed; consumers can inspect samples or copy a
    /// plane into their own buffer. Values use the store's hardware maps only:
    /// ScopeChannel vertical conditioning and acquisition-mode reshaping are
    /// not applied. This contract is not a continuity, calibration-traceability,
    /// phase-synchronization, or metrology certification.
    /// </summary>
    public sealed class PlanarLiveReadBlock
    {
        private readonly double[][] _planes;
        private readonly int[] _scopeChannelsByPlane;
        private readonly ChannelLinearMap[] _hardwareMaps;

        public readonly long RunId;
        public readonly long StoreGeneration;
        public readonly long CalibrationTransitions;
        public readonly long AcceptedRateTransitions;
        public readonly long StartSampleIndex;
        public readonly long PublishedSampleIndex;
        public readonly long SkippedSamples;
        public readonly int SkippedGapEvents;
        public readonly long RejectedIngressFrames;
        public readonly long ClockDomainRejectedFrames;
        public readonly long IngressFaultCount;
        public readonly int SampleCount;
        public readonly bool Overflowed;
        public readonly bool GapAfter;
        /// <summary>Run-wide sticky uncertainty: true once any accepted frame used an estimated sample index.</summary>
        public readonly bool SampleIndexEstimated;
        public readonly double SampleRateHz;

        internal PlanarLiveReadBlock(long runId, long storeGeneration,
            long calibrationTransitions, long acceptedRateTransitions,
            long startSampleIndex, long publishedSampleIndex, long skippedSamples,
            int skippedGapEvents, bool overflowed, bool gapAfter, bool estimated,
            double sampleRateHz, long rejectedIngressFrames, long clockDomainRejectedFrames,
            long ingressFaultCount, double[][] planes, int[] scopeChannelsByPlane,
            ChannelLinearMap[] hardwareMaps)
        {
            RunId = runId;
            StoreGeneration = storeGeneration;
            CalibrationTransitions = calibrationTransitions;
            AcceptedRateTransitions = acceptedRateTransitions;
            StartSampleIndex = startSampleIndex;
            PublishedSampleIndex = publishedSampleIndex;
            SkippedSamples = skippedSamples;
            SkippedGapEvents = skippedGapEvents;
            Overflowed = overflowed;
            GapAfter = gapAfter;
            SampleIndexEstimated = estimated;
            SampleRateHz = sampleRateHz;
            RejectedIngressFrames = rejectedIngressFrames;
            ClockDomainRejectedFrames = clockDomainRejectedFrames;
            IngressFaultCount = ingressFaultCount;
            if (planes == null) throw new ArgumentNullException("planes");
            if (scopeChannelsByPlane == null) throw new ArgumentNullException("scopeChannelsByPlane");
            if (hardwareMaps == null) throw new ArgumentNullException("hardwareMaps");
            _planes = planes;
            _scopeChannelsByPlane = (int[])scopeChannelsByPlane.Clone();
            _hardwareMaps = (ChannelLinearMap[])hardwareMaps.Clone();
            if (_planes.Length == 0 || _planes.Length != _scopeChannelsByPlane.Length
                || _planes.Length != _hardwareMaps.Length)
                throw new ArgumentException("Planar block metadata must match the plane count.");
            SampleCount = _planes[0] == null ? 0 : _planes[0].Length;
            for (int p = 0; p < _planes.Length; p++)
            {
                if (_planes[p] == null || _planes[p].Length != SampleCount)
                    throw new ArgumentException("All planar block arrays must have one exact shared length.", "planes");
            }
            if (SampleCount > 0 && (!(sampleRateHz > 0.0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)))
                throw new ArgumentOutOfRangeException("sampleRateHz");
        }

        public int PlaneCount { get { return _planes.Length; } }
        /// <summary>False by design: only the store's hardware map is applied.</summary>
        public bool ScopeFrontEndApplied { get { return false; } }
        /// <summary>Store maps may be invalid; inspect GetHardwareMapForPlane before using values.</summary>
        public ChannelLinearMap GetHardwareMapForPlane(int plane)
        {
            if (plane < 0 || plane >= _hardwareMaps.Length) throw new ArgumentOutOfRangeException("plane");
            return _hardwareMaps[plane];
        }

        public int GetScopeChannelForPlane(int plane)
        {
            if (plane < 0 || plane >= _scopeChannelsByPlane.Length) throw new ArgumentOutOfRangeException("plane");
            return _scopeChannelsByPlane[plane];
        }

        public double GetSample(int plane, int sample)
        {
            if (plane < 0 || plane >= _planes.Length) throw new ArgumentOutOfRangeException("plane");
            if (sample < 0 || sample >= SampleCount) throw new ArgumentOutOfRangeException("sample");
            return _planes[plane][sample];
        }

        /// <summary>Copy one plane to consumer-owned storage. Mutating the destination cannot alter the store or this block.</summary>
        public void CopyPlaneTo(int plane, double[] destination, int destinationOffset)
        {
            if (plane < 0 || plane >= _planes.Length) throw new ArgumentOutOfRangeException("plane");
            if (destination == null) throw new ArgumentNullException("destination");
            if (destinationOffset < 0 || destinationOffset > destination.Length - SampleCount)
                throw new ArgumentOutOfRangeException("destinationOffset");
            Array.Copy(_planes[plane], 0, destination, destinationOffset, SampleCount);
        }
    }

    /// <summary>
    /// Read-only capability for one Scope-owned PlanarLiveSession run. It
    /// exposes neither the session nor the store. Each reader has an
    /// independent cursor beginning at the current live edge; retiring this
    /// capability never stops or disposes acquisition.
    /// </summary>
    public sealed class PlanarLiveReadOnlyTap
    {
        private readonly PlanarLiveSession _session;
        private readonly long _storeGeneration;
        private readonly long _calibrationTransitions;
        private readonly int[] _scopeChannelsByPlane;
        private int _retired;

        internal PlanarLiveReadOnlyTap(PlanarLiveSession session, long runId)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (runId <= 0) throw new ArgumentOutOfRangeException("runId");
            if (session.IsDisposed) throw new ObjectDisposedException("PlanarLiveSession");
            RunId = runId;
            _session = session;
            PlanarAcquisitionStore store = session.Store;
            PlanarStoreSnapshot snapshot = store.CaptureSnapshot();
            _storeGeneration = snapshot.Generation;
            _calibrationTransitions = store.CalibrationTransitions;
            _scopeChannelsByPlane = new int[session.PlaneCount];
            for (int p = 0; p < _scopeChannelsByPlane.Length; p++)
                _scopeChannelsByPlane[p] = session.GetScopeChannelForPlane(p);
        }

        public long RunId { get; private set; }
        public int PlaneCount { get { return _scopeChannelsByPlane.Length; } }
        /// <summary>Return the Scope channel mapped to a plane without exposing the session or store.</summary>
        public int GetScopeChannelForPlane(int plane)
        {
            if (plane < 0 || plane >= _scopeChannelsByPlane.Length)
                throw new ArgumentOutOfRangeException("plane");
            return _scopeChannelsByPlane[plane];
        }

        public bool IsRetired
        {
            get { return Volatile.Read(ref _retired) != 0 || _session.IsDisposed; }
        }

        /// <summary>Retire this reader capability only; the Scope session and device continue unchanged.</summary>
        public void Retire()
        {
            Interlocked.Exchange(ref _retired, 1);
        }

        /// <summary>Create a cursor at the store's current published edge. A new reader never inherits another consumer's cursor.</summary>
        public PlanarLiveReadOnlyReader CreateReader()
        {
            if (IsRetired) throw new ObjectDisposedException("PlanarLiveReadOnlyTap");
            PlanarAcquisitionStore store = _session.Store;
            PlanarStoreSnapshot snapshot = store.CaptureSnapshot();
            long calibration = store.CalibrationTransitions;
            if (snapshot.Generation != _storeGeneration || calibration != _calibrationTransitions)
            {
                Retire();
                throw new InvalidOperationException("Planar live read-only tap crossed a store or calibration epoch; attach a new Scope run.");
            }
            if (IsRetired) throw new ObjectDisposedException("PlanarLiveReadOnlyTap");
            return new PlanarLiveReadOnlyReader(this, _session, _storeGeneration,
                _calibrationTransitions, snapshot.PublishedG, _scopeChannelsByPlane);
        }

        internal bool IsActive { get { return !IsRetired; } }
        internal long StoreGeneration { get { return _storeGeneration; } }
        internal long CalibrationEpoch { get { return _calibrationTransitions; } }
    }

    /// <summary>
    /// Per-consumer, serialized cursor over a Scope-owned planar store. Reads
    /// only copy synchronized contiguous segments; no PlanarChannelStreamSource
    /// cursor is advanced and no session/store lifecycle is changed.
    /// </summary>
    public sealed class PlanarLiveReadOnlyReader : IDisposable
    {
        private readonly object _gate = new object();
        private readonly PlanarLiveReadOnlyTap _tap;
        private readonly PlanarLiveSession _session;
        private readonly long _storeGeneration;
        private readonly long _calibrationTransitions;
        private readonly int[] _scopeChannelsByPlane;
        private long _cursor;
        private bool _retired;

        internal PlanarLiveReadOnlyReader(PlanarLiveReadOnlyTap tap, PlanarLiveSession session,
            long storeGeneration, long calibrationTransitions, long cursor,
            int[] scopeChannelsByPlane)
        {
            _tap = tap;
            _session = session;
            _storeGeneration = storeGeneration;
            _calibrationTransitions = calibrationTransitions;
            _cursor = cursor;
            _scopeChannelsByPlane = (int[])scopeChannelsByPlane.Clone();
        }

        public bool IsRetired
        {
            get { lock (_gate) { return _retired || !_tap.IsActive; } }
        }

        /// <summary>
        /// Copy at most 65,536 synchronized samples per plane. Each non-empty
        /// block is owned and exact-length. A no-data result can still carry
        /// gap/overflow metadata if the shared cursor advanced over a hole.
        /// Accepted sample-rate changes are returned as separate blocks with
        /// the rate of each block; a store reset or calibration transition
        /// retires this tap. Neither observed continuity nor estimated index
        /// status is upgraded by this read.
        /// </summary>
        public PlanarLiveReadStatus TryRead(int maxCount, out PlanarLiveReadBlock block)
        {
            if (maxCount < 1 || maxCount > PlanarAcquisitionStore.MaxSynchronizedDisplayPoints)
                throw new ArgumentOutOfRangeException("maxCount");
            lock (_gate)
            {
                block = null;
                if (_retired || !_tap.IsActive || _session.IsDisposed)
                {
                    _retired = true;
                    return PlanarLiveReadStatus.Retired;
                }

                PlanarAcquisitionStore store = _session.Store;
                if (store.IsFaulted || _session.FaultCount != 0)
                {
                    _retired = true;
                    return PlanarLiveReadStatus.StoreFaulted;
                }
                PlanarStoreSnapshot before = store.CaptureSnapshot();
                long calibrationBefore = store.CalibrationTransitions;
                if (before.Generation != _storeGeneration || calibrationBefore != _calibrationTransitions)
                {
                    _tap.Retire();
                    _retired = true;
                    return PlanarLiveReadStatus.ConfigurationChanged;
                }

                long next = _cursor;
                double[][] planes;
                long wireStart, skipped, published;
                int gaps, count;
                bool overflowed, gapAfter, estimated;
                double rate;
                count = store.CopySynchronizedContiguousSegmentOwned(ref next, maxCount,
                    out planes, out wireStart, out skipped, out gaps, out overflowed,
                    out gapAfter, out rate, out estimated, out published);

                ChannelLinearMap[] maps = new ChannelLinearMap[_session.PlaneCount];
                PlanarStoreSnapshot after = store.CaptureSnapshotWithHardwareMaps(maps);
                long calibrationAfter = store.CalibrationTransitions;
                if (after.Generation != _storeGeneration || calibrationAfter != _calibrationTransitions)
                {
                    _tap.Retire();
                    _retired = true;
                    return PlanarLiveReadStatus.ConfigurationChanged;
                }
                if (store.IsFaulted || _session.FaultCount != 0)
                {
                    _retired = true;
                    return PlanarLiveReadStatus.StoreFaulted;
                }
                if (_retired || !_tap.IsActive || _session.IsDisposed)
                {
                    _retired = true;
                    return PlanarLiveReadStatus.Retired;
                }

                _cursor = next;
                block = new PlanarLiveReadBlock(_tap.RunId, _storeGeneration,
                    _calibrationTransitions, store.RateTransitionsAccepted,
                    count > 0 ? wireStart : -1L, published, skipped, gaps,
                    overflowed, gapAfter, estimated || _session.SampleIndexEstimated,
                    count > 0 ? rate : 0.0, _session.RejectedFrames,
                    _session.ClockDomainRejectedFrames, _session.FaultCount,
                    planes, _scopeChannelsByPlane, maps);
                return count > 0 ? PlanarLiveReadStatus.Data : PlanarLiveReadStatus.NoData;
            }
        }

        /// <summary>Retire this consumer's cursor without touching Scope acquisition.</summary>
        public void Dispose()
        {
            lock (_gate) { _retired = true; }
        }
    }
}
