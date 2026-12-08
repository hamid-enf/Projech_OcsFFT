using System;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Outcome of a bounded, synchronized raw-ingress capture copy.</summary>
    public enum PlanarCaptureWindowStatus
    {
        Success,
        WaitingForData,
        Evicted,
        Gap,
        RateBoundary,
        InvalidData,
        StoreFaulted,
        GenerationChanged
    }

    /// <summary>
    /// Hardware-independent multi-channel planar sample ring and SIMD envelope pyramid store.
    ///
    /// Architectural invariants:
    ///   1. All synchronized channels share ONE monotonic 64-bit sample index G, ONE FirstValidG,
    ///      ONE PublishedG, ONE SharedTimeAxis, and ONE GapLedger. Renderers must still take
    ///      one common snapshot per pass to avoid drawing channels at different publication points.
    ///   2. Samples remain in compact native planar pages (1 B Int8, 2 B Int16, or 8 B Float64)
    ///      with PageSamples = 65,536 (shift 16, mask 0xFFFF — zero 64-bit modulo division).
    ///   3. PublishedG advances atomically on EVERY appended frame — even a single 1-sample frame
    ///      at 1 S/s (1 Hz) is immediately readable with zero 64-sample or 4096-sample batch wait.
    ///   4. Wire gaps are represented as intervals, without filling each missing sample.
    /// </summary>
    public sealed class PlanarAcquisitionStore
    {
        public const int PageShift = 16;
        public const int PageSamples = 1 << PageShift; // 65,536 samples/page
        public const int PageMask = PageSamples - 1;
        public const long DefaultRetentionSamples = 1L << 26; // 64 MSa/ch (64 MB/ch in Int8)
        // Current ring implementation limit, not a sample-rate limit. Requests
        // beyond it are rejected explicitly until the ring is segmented.
        public const long MaxRetentionSamples = 1L << 32;

        private readonly object _writeGate = new object();
        private readonly int _channelCount;
        private readonly SampleCodeFormat _format;
        private readonly int _pageRingCount;
        private readonly int _pageRingMask;
        private readonly long _retentionCapacitySamples;

        // Planar page rings: [channel][pageSlot][offsetInPage]
        private readonly sbyte[][][] _i8Pages;
        private readonly short[][][] _i16Pages;
        private readonly double[][][] _f64Pages;
        private readonly long[] _pageTags; // pageIndex currently stored in pageSlot, or -1

        private readonly SimdEnvelopePyramid[] _pyramids;
        private readonly ChannelLinearMap[] _hardwareMaps;
        private readonly short[] _railLowCodeByChannel;
        private readonly short[] _railHighCodeByChannel;
        private readonly bool[] _railCodeStatsAvailableByChannel;
        private readonly short[] _nextRailLowCodeByChannel;
        private readonly short[] _nextRailHighCodeByChannel;
        private readonly bool[] _nextRailCodeStatsAvailableByChannel;
        private readonly SharedTimeAxis _timeAxis;
        private readonly GapLedger _gapLedger;
        // §5.2: typed epoch boundaries (WireGap / RateTransition / CalibrationTransition / GapLedgerSaturation).
        private readonly EpochBoundaryLedger _epochLedger = new EpochBoundaryLedger();

        // Partial unaligned L0 block staging so single-sample (1 Hz) or odd-sized frames
        // still build exact L0 pyramid buckets once a 64-sample block completes or crosses a gap.
        private readonly sbyte[][] _l0ScratchI8;
        private readonly short[][] _l0ScratchI16;
        private readonly double[][] _l0ScratchF64;
        private readonly bool[] _l0ScratchValid;
        private long _openL0BucketIndex = -1L;

        private long _firstValidG;
        private long _initialFirstG = -1L;
        private long _evictedThroughG;
        private long _publishedG;
        private long _totalAppendedSamplesPerChannel;
        private long _framesAppended;
        private long _backwardFramesSkipped;
        private long _calibrationTransitions;
        private long _rateTransitionsAccepted;
        private long _rateTransitionsRejected;
        private long _estimatedIndexFrames;
        private bool _sampleIndexEstimated;
        private long _generation;
        private Exception _writeFault;
        // Deterministic in-assembly fault injection after page writes, before publication.
        internal Action TestBeforePublication = null;
        // In-assembly regression hook; called outside the writer gate after a
        // chunk copy so tests can deterministically interleave a store mutation.
        internal Action<int> TestAfterCaptureCopyChunk = null;
        // Tests may inject an ingress change after owned-read planning; this
        // is invoked outside the writer lock and is null in production.
        internal Action TestAfterOwnedReadPlan = null;
        private double _sampleRateHz;
        private bool _seeded;

        public PlanarAcquisitionStore(
            int channelCount,
            SampleCodeFormat format,
            long retentionSamples,
            SharedTimeAxis sharedTimeAxis)
        {
            if (channelCount < 1)
            {
                throw new ArgumentOutOfRangeException("channelCount");
            }
            if (retentionSamples > MaxRetentionSamples)
            {
                throw new ArgumentOutOfRangeException("retentionSamples", "Requested retention exceeds the current unsegmented ring capacity.");
            }
            if (format != SampleCodeFormat.Int8 && format != SampleCodeFormat.Int16 && format != SampleCodeFormat.Float64)
            {
                throw new ArgumentOutOfRangeException("format");
            }
            if (retentionSamples < PageSamples)
            {
                retentionSamples = PageSamples;
            }
            _channelCount = channelCount;
            _format = format;
            long pagesNeeded = 1L + ((retentionSamples - 1L) >> PageShift);
            int ringPages = NextPowerOfTwoClamped(pagesNeeded, 2, 1 << 16);
            _pageRingCount = ringPages;
            _pageRingMask = ringPages - 1;
            _retentionCapacitySamples = (long)ringPages << PageShift;

            _pageTags = new long[ringPages];
            for (int i = 0; i < ringPages; i++)
            {
                _pageTags[i] = -1L;
            }

            _i8Pages = format == SampleCodeFormat.Int8 ? new sbyte[channelCount][][] : null;
            _i16Pages = format == SampleCodeFormat.Int16 ? new short[channelCount][][] : null;
            _f64Pages = format == SampleCodeFormat.Float64 ? new double[channelCount][][] : null;
            _pyramids = new SimdEnvelopePyramid[channelCount];
            _hardwareMaps = new ChannelLinearMap[channelCount];
            _railLowCodeByChannel = new short[channelCount];
            _railHighCodeByChannel = new short[channelCount];
            _railCodeStatsAvailableByChannel = new bool[channelCount];
            _nextRailLowCodeByChannel = new short[channelCount];
            _nextRailHighCodeByChannel = new short[channelCount];
            _nextRailCodeStatsAvailableByChannel = new bool[channelCount];

            _l0ScratchI8 = format == SampleCodeFormat.Int8 ? new sbyte[channelCount][] : null;
            _l0ScratchI16 = format == SampleCodeFormat.Int16 ? new short[channelCount][] : null;
            _l0ScratchF64 = format == SampleCodeFormat.Float64 ? new double[channelCount][] : null;
            _l0ScratchValid = new bool[SimdEnvelopePyramid.L0Size];

            for (int ch = 0; ch < channelCount; ch++)
            {
                if (_i8Pages != null)
                {
                    _i8Pages[ch] = new sbyte[ringPages][];
                    _l0ScratchI8[ch] = new sbyte[SimdEnvelopePyramid.L0Size];
                }
                else if (_i16Pages != null)
                {
                    _i16Pages[ch] = new short[ringPages][];
                    _l0ScratchI16[ch] = new short[SimdEnvelopePyramid.L0Size];
                }
                else
                {
                    _f64Pages[ch] = new double[ringPages][];
                    _l0ScratchF64[ch] = new double[SimdEnvelopePyramid.L0Size];
                }
                _pyramids[ch] = new SimdEnvelopePyramid(format, _retentionCapacitySamples);
                _hardwareMaps[ch] = ChannelLinearMap.Identity(format == SampleCodeFormat.Int8 ? 8 : 16);
            }

            _timeAxis = sharedTimeAxis ?? new SharedTimeAxis();
            _gapLedger = new GapLedger();
            if (format == SampleCodeFormat.Int8)
            {
                SetCodeRails(true, -128.0, 127.0);
            }
            else if (format == SampleCodeFormat.Int16)
            {
                SetCodeRails(true, -32768.0, 32767.0);
            }
            else
            {
                SetCodeRails(false, 0.0, 0.0);
            }
        }

        public int ChannelCount { get { return _channelCount; } }
        public SampleCodeFormat Format { get { return _format; } }
        public long RetentionCapacitySamples { get { return _retentionCapacitySamples; } }
        /// <summary>The axis is exposed for snapshots. Its mutation must be
        /// exclusively owned by this store during acquisition; external reset,
        /// seed or break calls can invalidate the store's timeline.</summary>
        public SharedTimeAxis TimeAxis { get { return _timeAxis; } }
        public GapLedger Gaps { get { return _gapLedger; } }
        /// <summary>§5.2: immutable snapshot of epoch boundaries on the shared timeline. Never null.</summary>
        public EpochBoundarySnapshot Epochs { get { return _epochLedger.GetSnapshot(); } }

        public long PublishedG { get { return Volatile.Read(ref _publishedG); } }
        public long FirstValidG { get { return Volatile.Read(ref _firstValidG); } }
        public long TotalAppendedSamplesPerChannel { get { return Volatile.Read(ref _totalAppendedSamplesPerChannel); } }
        public long FramesAppended { get { return Volatile.Read(ref _framesAppended); } }
        public long BackwardFramesSkipped { get { return Volatile.Read(ref _backwardFramesSkipped); } }
        /// <summary>Changes that retired history because a single map cannot represent both calibrations.</summary>
        public long CalibrationTransitions { get { return Volatile.Read(ref _calibrationTransitions); } }
        public long RateTransitionsAccepted { get { return Volatile.Read(ref _rateTransitionsAccepted); } }
        public long RateTransitionsRejected { get { return Volatile.Read(ref _rateTransitionsRejected); } }
        /// <summary>Once any accepted frame has an estimated index, the run's
        /// absolute axis remains untrusted until a full clock reset.</summary>
        public bool SampleIndexEstimated { get { return Volatile.Read(ref _sampleIndexEstimated); } }
        public long EstimatedIndexFrames { get { return Volatile.Read(ref _estimatedIndexFrames); } }
        public bool IsFaulted { get { return Volatile.Read(ref _writeFault) != null; } }
        public Exception LastWriteFault { get { return Volatile.Read(ref _writeFault); } }
        public double SampleRateHz { get { return Volatile.Read(ref _sampleRateHz); } }
        public bool IsSeeded { get { return Volatile.Read(ref _seeded); } }
        /// <summary>
        /// The lowest and highest code this store's front-end can physically
        /// produce. A sample sitting exactly on a rail is saturated, not
        /// measured, so every amplitude-derived metric over it is invalid.
        /// HasCodeRails is false for floating-point stores, which have no rails.
        /// </summary>
        public bool HasCodeRails { get; private set; }
        public double CodeRailLow { get; private set; }
        public double CodeRailHigh { get; private set; }

        internal void SetCodeRails(bool hasRails, double low, double high)
        {
            HasCodeRails = hasRails;
            CodeRailLow = low;
            CodeRailHigh = high;
        }

        /// <summary>Direct access is intended for diagnostics only; callers
        /// must not read mutable pyramid arrays concurrently with ingestion.
        /// Use TryReadPyramidBucket for synchronized reads.</summary>
        public SimdEnvelopePyramid GetPyramid(int channel)
        {
            if (channel < 0 || channel >= _channelCount) throw new ArgumentOutOfRangeException("channel");
            return _pyramids[channel];
        }

        public bool TryReadPyramidBucket(int channel, int level, long bucketIndex, out PyramidAggregate aggregate)
        {
            aggregate = PyramidAggregate.Empty(false);
            if (channel < 0 || channel >= _channelCount || level < 0 || level >= SimdEnvelopePyramid.LevelCount
                || bucketIndex < 0) return false;
            int shift = SimdEnvelopePyramid.L0Shift + level * SimdEnvelopePyramid.RadixShift;
            long width = 1L << shift;
            if (bucketIndex > ((long.MaxValue - width) >> shift)) return false;
            long first = bucketIndex << shift;
            lock (_writeGate)
            {
                if (!_seeded || first < _firstValidG || first + width > _publishedG) return false;
                return _pyramids[channel].TryReadBucket(level, bucketIndex, out aggregate);
            }
        }

        public ChannelLinearMap GetHardwareMap(int channel)
        {
            if (channel < 0 || channel >= _channelCount) throw new ArgumentOutOfRangeException("channel");
            lock (_writeGate)
            {
                return _hardwareMaps[channel];
            }
        }

        public void SetHardwareMap(int channel, ChannelLinearMap map)
        {
            if (channel < 0 || channel >= _channelCount) throw new ArgumentOutOfRangeException("channel");
            lock (_writeGate)
            {
                if (_seeded && !SameMap(_hardwareMaps[channel], map))
                {
                    Volatile.Write(ref _firstValidG, _publishedG);
                    _gapLedger.PruneBefore(_publishedG);
                    _epochLedger.PruneBefore(_publishedG);
                    _epochLedger.Record(_publishedG, EpochBoundaryReason.CalibrationTransition, "sethardwaremap");
                    Interlocked.Increment(ref _calibrationTransitions);
                }
                _hardwareMaps[channel] = map;
            }
        }

        // A session can observe uncertainty even in a frame it must reject.
        // Never allow that rejection to make later indexed records look exact.
        internal void MarkSampleIndexEstimated()
        {
            lock (_writeGate) { Volatile.Write(ref _sampleIndexEstimated, true); }
        }

        public void Reset(bool resetTimeAxis)
        {
            lock (_writeGate)
            {
                if (_writeFault != null && !resetTimeAxis)
                    throw new InvalidOperationException("A faulted store requires a full clock reset.");
                for (int i = 0; i < _pageTags.Length; i++)
                {
                    _pageTags[i] = -1L;
                }
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    _pyramids[ch].Reset();
                }
                Array.Clear(_l0ScratchValid, 0, _l0ScratchValid.Length);
                Array.Clear(_railLowCodeByChannel, 0, _railLowCodeByChannel.Length);
                Array.Clear(_railHighCodeByChannel, 0, _railHighCodeByChannel.Length);
                Array.Clear(_railCodeStatsAvailableByChannel, 0, _railCodeStatsAvailableByChannel.Length);
                Array.Clear(_nextRailLowCodeByChannel, 0, _nextRailLowCodeByChannel.Length);
                Array.Clear(_nextRailHighCodeByChannel, 0, _nextRailHighCodeByChannel.Length);
                Array.Clear(_nextRailCodeStatsAvailableByChannel, 0, _nextRailCodeStatsAvailableByChannel.Length);
                _openL0BucketIndex = -1L;
                _gapLedger.Reset();
                _epochLedger.Reset();
                if (resetTimeAxis)
                {
                    _timeAxis.Reset();
                    Volatile.Write(ref _sampleIndexEstimated, false);
                }
                Volatile.Write(ref _estimatedIndexFrames, 0L);
                Volatile.Write(ref _firstValidG, 0L);
                _initialFirstG = -1L;
                _evictedThroughG = 0L;
                Volatile.Write(ref _publishedG, 0L);
                Volatile.Write(ref _totalAppendedSamplesPerChannel, 0L);
                Volatile.Write(ref _framesAppended, 0L);
                Volatile.Write(ref _backwardFramesSkipped, 0L);
                Volatile.Write(ref _calibrationTransitions, 0L);
                Volatile.Write(ref _rateTransitionsAccepted, 0L);
                Volatile.Write(ref _rateTransitionsRejected, 0L);
                Volatile.Write(ref _writeFault, null);
                _generation++;
                Volatile.Write(ref _seeded, false);
            }
        }

        /// <summary>
        /// Atomically snapshot the timeline window [firstValidG, publishedG) for lockstep consumers.
        /// </summary>
        public void GetPublishedSpan(out long firstValidG, out long publishedG, out double sampleRateHz)
        {
            lock (_writeGate)
            {
                publishedG = _publishedG;
                firstValidG = _firstValidG;
                sampleRateHz = _sampleRateHz;
                long minRetained = publishedG - _retentionCapacitySamples;
                if (minRetained > firstValidG) firstValidG = minRetained;
            }
        }

        /// <summary>
        /// Freeze one publication boundary and clock for all channels in a
        /// render pass. This does not pin retained pages against later eviction.
        /// </summary>
        public PlanarStoreSnapshot CaptureSnapshot()
        {
            lock (_writeGate)
            {
                long first = _firstValidG;
                long oldest = _publishedG - _retentionCapacitySamples;
                if (oldest > first) first = oldest;
                return new PlanarStoreSnapshot(this, _generation, _seeded, _sampleIndexEstimated,
                    first, _publishedG, _sampleRateHz, _timeAxis.GetSnapshot(), _gapLedger.GetSnapshot());
            }
        }

        /// <summary>Capture the same boundary and hardware maps under one
        /// lock. Caller supplies storage for every channel. The maps remain
        /// meaningful only while the corresponding boundary remains retained;
        /// synchronized read methods reject a retired boundary.</summary>
        public PlanarStoreSnapshot CaptureSnapshotWithHardwareMaps(ChannelLinearMap[] maps)
        {
            if (maps == null || maps.Length < _channelCount)
                throw new ArgumentException("A map slot is required for every channel.", "maps");
            lock (_writeGate)
            {
                Array.Copy(_hardwareMaps, maps, _channelCount);
                return CaptureSnapshot();
            }
        }

        // Capture one conditioning plane and the epoch counters with the
        // timeline under the same gate. The snapshot does not pin pages.
        internal PlanarStoreSnapshot CaptureConditioningBoundary(int channel, out ChannelLinearMap map,
            out long calibration, out long rateTransitions)
        {
            if (channel < 0 || channel >= _channelCount) throw new ArgumentOutOfRangeException("channel");
            lock (_writeGate)
            {
                map = _hardwareMaps[channel];
                calibration = _calibrationTransitions;
                rateTransitions = _rateTransitionsAccepted;
                return CaptureSnapshot();
            }
        }

        // An instantaneous validation, not a reservation. Continuously
        // appended samples are allowed; reset, eviction, calibration, rate
        // transition, write fault and a newly seeded boundary are not.
        internal bool IsConditioningBoundaryCurrent(PlanarStoreSnapshot snapshot, long calibration, long rateTransitions)
        {
            lock (_writeGate)
            {
                return object.ReferenceEquals(snapshot.Owner, this) && snapshot.Generation == _generation
                    && _writeFault == null && snapshot.IsSeeded == _seeded
                    && calibration == _calibrationTransitions && rateTransitions == _rateTransitionsAccepted
                    && (!snapshot.IsSeeded || (snapshot.FirstValidG >= _firstValidG && snapshot.PublishedG <= _publishedG));
            }
        }

        // Identity only, for a stream's already-consumed state: eviction of
        // unrelated old pages must not by itself change conditioning. This
        // does not validate or pin any particular data range.
        internal bool IsConditioningIdentityCurrent(PlanarStoreSnapshot snapshot, long calibration, long rateTransitions)
        {
            lock (_writeGate)
            {
                return object.ReferenceEquals(snapshot.Owner, this) && snapshot.Generation == _generation
                    && _writeFault == null && snapshot.IsSeeded && _seeded
                    && calibration == _calibrationTransitions && rateTransitions == _rateTransitionsAccepted;
            }
        }

        // Validate only the copied range, together with its conditioning
        // identity, under one store gate. Does not reserve or pin the pages.
        internal bool IsConditioningRangeCurrent(PlanarStoreSnapshot snapshot, long calibration, long rateTransitions,
            long startG, long endG)
        {
            lock (_writeGate)
            {
                return startG >= 0 && endG >= startG
                    && object.ReferenceEquals(snapshot.Owner, this) && snapshot.Generation == _generation
                    && snapshot.IsSeeded && _seeded && _writeFault == null
                    && calibration == _calibrationTransitions && rateTransitions == _rateTransitionsAccepted
                    && startG >= snapshot.FirstValidG && startG >= _firstValidG
                    && endG < snapshot.PublishedG && endG < _publishedG;
            }
        }

        /// <summary>Atomically read the currently retained global index bounds
        /// and their physical timestamps without allocating or copying samples.
        /// Used by standalone M5 direct-planar axis pinning and overview.</summary>
        public bool TryGetRetainedTimeBounds(out long firstValidG, out long publishedG,
            out double firstSeconds, out double lastSeconds, out double sampleDtSeconds)
        {
            firstValidG = publishedG = 0;
            firstSeconds = lastSeconds = sampleDtSeconds = double.NaN;
            lock (_writeGate)
            {
                if (!_seeded || _writeFault != null || _publishedG <= _firstValidG
                    || _timeAxis == null || !_timeAxis.IsSeeded || !(_sampleRateHz > 0.0))
                    return false;
                long first = _firstValidG;
                long oldest = _publishedG - _retentionCapacitySamples;
                if (oldest > first) first = oldest;
                if (_publishedG <= first) return false;
                double fSec = _timeAxis.SecondsAt(first);
                double lSec = _timeAxis.SecondsAt(_publishedG - 1L);
                double dt = (_publishedG - first >= 2L)
                    ? (lSec - _timeAxis.SecondsAt(_publishedG - 2L))
                    : (1.0 / _sampleRateHz);
                if (double.IsNaN(fSec) || double.IsInfinity(fSec)
                    || double.IsNaN(lSec) || double.IsInfinity(lSec)
                    || !(dt > 0.0) || double.IsInfinity(dt))
                    return false;
                firstValidG = first;
                publishedG = _publishedG;
                firstSeconds = fSec;
                lastSeconds = lSec;
                sampleDtSeconds = dt;
                return true;
            }
        }

        /// <summary>Check whether the entire captured boundary is still retained
        /// by this store and has not been retired by a reset, calibration change
        /// or write fault. This check does not pin pages or prove gap-free data;
        /// it is only valid at the instant of the check. Use after copying all
        /// data required by a multi-step reader, and retry if it returns false.</summary>
        public bool IsSnapshotStillRetained(PlanarStoreSnapshot snapshot)
        {
            lock (_writeGate)
            {
                return object.ReferenceEquals(snapshot.Owner, this) && snapshot.Generation == _generation
                    && snapshot.IsSeeded && _seeded && _writeFault == null
                    && snapshot.FirstValidG >= _firstValidG && snapshot.PublishedG <= _publishedG;
            }
        }

        // Checks a specific part of a frozen boundary after a multi-step read.
        // Pages are not pinned: a successful check is an observation at this
        // instant, and does not keep them alive for a later read.
        internal bool IsSnapshotRangeStillRetained(PlanarStoreSnapshot snapshot, long startG, long endG)
        {
            lock (_writeGate)
            {
                return startG >= 0 && endG >= startG
                    && object.ReferenceEquals(snapshot.Owner, this) && snapshot.Generation == _generation
                    && snapshot.IsSeeded && _seeded && _writeFault == null
                    && startG >= snapshot.FirstValidG && startG >= _firstValidG
                    && endG < snapshot.PublishedG && endG < _publishedG;
            }
        }

        /// <summary>
        /// Append a lockstep multi-channel PlanarFrameGroup onto the shared 64-bit timeline G.
        /// Updates raw planar pages, records wire holes as intervals, updates multi-level SIMD
        /// pyramids, and advances PublishedG atomically (including single-sample 1 Hz frames).
        /// </summary>
        public bool AppendFrameGroup(PlanarFrameGroup group)
        {
            return AppendFrameGroupCore(group, false);
        }

        // The session's mixed-width compatibility mode stores byte codes as
        // left-aligned Int16 directly into pages, without allocating a second
        // set of per-frame planes. The borrowed input remains read-only.
        internal bool AppendNormalizedByteFrame(PlanarFrameGroup group)
        {
            if (_format != SampleCodeFormat.Int16 || group == null || group.Format != SampleCodeFormat.Int8
                || group.SampleCount < 1
                || group.LinearMaps == null || group.LinearMaps.Length < _channelCount) return false;
            int n = group.SampleCount;
            for (int ch = 0; ch < _channelCount; ch++)
            {
                sbyte[] narrow = group.Int8Planes != null && ch < group.Int8Planes.Length ? group.Int8Planes[ch] : null;
                short[] wide = group.Int16Planes != null && ch < group.Int16Planes.Length ? group.Int16Planes[ch] : null;
                if (narrow != null) { if (narrow.Length < n) return false; continue; }
                if (wide == null || wide.Length < n) return false;
                for (int i = 0; i < n; i++)
                {
                    int value = wide[i];
                    if (group.Int16ContainsSignedByteCodes)
                    {
                        if (value < sbyte.MinValue || value > sbyte.MaxValue) return false;
                    }
                    else if ((value & 255) != 0) return false;
                }
            }
            return AppendFrameGroupCore(group, true);
        }

        private bool AppendFrameGroupCore(PlanarFrameGroup group, bool normalizeByte)
        {
            if (group == null || group.SampleCount <= 0)
            {
                return false;
            }
            int n = group.SampleCount;
            long startG = group.FirstSampleIndex;
            if (startG < 0 || startG > long.MaxValue - n || (!normalizeByte && (group.Format != _format || !HasCompletePlanes(group, n))))
            {
                return false;
            }

            lock (_writeGate)
            {
                if (_writeFault != null)
                    throw new InvalidOperationException("The store is faulted; reset the store and clock before reuse.", _writeFault);
                if (!(group.SampleRateHz > 0.0) || double.IsNaN(group.SampleRateHz) || double.IsInfinity(group.SampleRateHz))
                {
                    Interlocked.Increment(ref _rateTransitionsRejected);
                    return false;
                }
                double dx = 1.0 / group.SampleRateHz;
                if (!(dx > 0.0) || double.IsInfinity(dx) || double.IsNaN(dx))
                {
                    Interlocked.Increment(ref _rateTransitionsRejected);
                    return false;
                }
                try
                {
                    bool wasSeeded = _seeded;
                    if (!_seeded)
                    {
                        if (!_timeAxis.IsSeeded)
                        {
                            _timeAxis.Seed(startG, dx);
                        }
                        else
                        {
                            SharedTimeAxisSnapshot axis = _timeAxis.GetSnapshot();
                            TimeAxisBreak segment;
                            if (axis.LatestBreakIndex > startG || !axis.TryGetSegmentAt(startG, out segment))
                            {
                                Interlocked.Increment(ref _rateTransitionsRejected);
                                return false;
                            }
                            // Use the same relative policy as later appends and
                            // readers. A rounding-only first seed must not
                            // create an artificial rate epoch or exhaust a
                            // full shared axis. The existing segment remains
                            // the time mapping when the rates are equivalent.
                            if (Math.Abs(segment.SecondsPerSample - dx) > segment.SecondsPerSample * 1e-9)
                            {
                                if (!_timeAxis.Break(startG, dx))
                                {
                                    Interlocked.Increment(ref _rateTransitionsRejected);
                                    return false;
                                }
                                Interlocked.Increment(ref _rateTransitionsAccepted);
                            }
                        }
                        Volatile.Write(ref _firstValidG, startG);
                        _initialFirstG = startG;
                        _evictedThroughG = startG;
                        Volatile.Write(ref _publishedG, startG);
                        Volatile.Write(ref _sampleRateHz, group.SampleRateHz);
                        Volatile.Write(ref _seeded, true);
                    }
                    else
                    {
                        long prevEnd = _publishedG;
                        if (startG < prevEnd)
                        {
                            // Duplicate or out-of-order overlap — skip whole and count honestly.
                            Interlocked.Increment(ref _backwardFramesSkipped);
                            return false;
                        }
                        double prevRate = _sampleRateHz;
                        if (Math.Abs(group.SampleRateHz - prevRate) > prevRate * 1e-9)
                        {
                            // The axis can refuse a break (for example its bounded
                            // history is full). Do not publish with a false clock.
                            if (!_timeAxis.IsSeeded || startG < _timeAxis.FirstIndex || !_timeAxis.Break(startG, dx))
                            {
                                Interlocked.Increment(ref _rateTransitionsRejected);
                                return false;
                            }
                            Interlocked.Increment(ref _rateTransitionsAccepted);
                            Volatile.Write(ref _sampleRateHz, group.SampleRateHz);
                            _epochLedger.Record(startG, EpochBoundaryReason.RateTransition, null);
                        }
                        if (startG > prevEnd)
                        {
                            // Keep the staged samples when both sides of the gap
                            // occupy the same L0 bucket; the untouched validity bits
                            // represent the hole. Flushing here would overwrite the
                            // pre-gap portion when the bucket is completed later.
                            if (_openL0BucketIndex != (startG >> SimdEnvelopePyramid.L0Shift))
                            {
                                FlushOpenL0WithTrailingGapLocked();
                            }
                            // The ledger has a bounded number of intervals. Never
                            // discard an old hole while its samples remain readable:
                            // conservatively retire the prefix through that hole.
                            if (_gapLedger.RetainedIntervalCount >= GapLedger.MaxRetainedIntervals)
                            {
                                GapLedgerSnapshot retainedGaps = _gapLedger.GetSnapshot();
                                // Gaps is externally visible; check again if a
                                // concurrent external Reset changed the count.
                                if (retainedGaps.Count >= GapLedger.MaxRetainedIntervals)
                                {
                                    long retainedFrom = retainedGaps[0].EndG;
                                    if (retainedFrom > _firstValidG)
                                    {
                                        Volatile.Write(ref _firstValidG, retainedFrom);
                                        _gapLedger.PruneBefore(retainedFrom);
                                        _epochLedger.PruneBefore(retainedFrom);
                                        _epochLedger.Record(retainedFrom, EpochBoundaryReason.GapLedgerSaturation, "maxretained");
                                    }
                                }
                            }
                            _gapLedger.RecordGap(prevEnd, startG);
                            _epochLedger.Record(startG, EpochBoundaryReason.WireGap, null);
                        }
                    }

                    bool railProfileChanged = PrepareNextRailCodeProfile(group);
                    bool mapChanged = false;
                    if (group.LinearMaps != null)
                    {
                        int mapCount = Math.Min(_channelCount, group.LinearMaps.Length);
                        for (int ch = 0; ch < mapCount; ch++)
                        {
                            ChannelLinearMap map = MapForStoredCodes(group, ch, group.LinearMaps[ch], normalizeByte);
                            if (wasSeeded && !SameMap(_hardwareMaps[ch], map)) mapChanged = true;
                            _hardwareMaps[ch] = map;
                        }
                    }
                    if ((mapChanged || railProfileChanged) && wasSeeded)
                    {
                        // A map or raw-code interpretation transition cannot
                        // share one truthful measurement provenance with older
                        // retained data. Close a partial pyramid bucket before
                        // changing its endpoint policy, then retire the prefix.
                        if (railProfileChanged) FlushOpenL0WithTrailingGapLocked();
                        Volatile.Write(ref _firstValidG, startG);
                        _gapLedger.PruneBefore(startG);
                        _epochLedger.PruneBefore(startG);
                        _epochLedger.Record(startG, EpochBoundaryReason.CalibrationTransition, "maprail");
                        Interlocked.Increment(ref _calibrationTransitions);
                    }
                    Array.Copy(_nextRailLowCodeByChannel, _railLowCodeByChannel, _channelCount);
                    Array.Copy(_nextRailHighCodeByChannel, _railHighCodeByChannel, _channelCount);
                    Array.Copy(_nextRailCodeStatsAvailableByChannel, _railCodeStatsAvailableByChannel, _channelCount);

                    long endG = startG + n;
                    long newFirstValid = _firstValidG;
                    long earliestRetained = endG - _retentionCapacitySamples;
                    if (earliestRetained > newFirstValid)
                    {
                        newFirstValid = earliestRetained;
                        Volatile.Write(ref _firstValidG, newFirstValid);
                        if (newFirstValid > _evictedThroughG) _evictedThroughG = newFirstValid;
                        _gapLedger.PruneBefore(newFirstValid);
                        _epochLedger.PruneBefore(newFirstValid);
                    }

                    WritePlanesAndPyramidsLocked(group, startG, n, normalizeByte);
                    Action injection = TestBeforePublication;
                    if (injection != null) injection();

                    if (group.SampleIndexEstimated)
                    {
                        Volatile.Write(ref _sampleIndexEstimated, true);
                        if (_estimatedIndexFrames < long.MaxValue) Interlocked.Increment(ref _estimatedIndexFrames);
                    }
                    Volatile.Write(ref _publishedG, endG);
                    Interlocked.Add(ref _totalAppendedSamplesPerChannel, n);
                    Interlocked.Increment(ref _framesAppended);
                    return true;
                }
                catch (Exception ex)
                {
                    // A partially overwritten page/pyramid must never be read
                    // or reused as if it were a complete committed frame.
                    Volatile.Write(ref _writeFault, ex);
                    Volatile.Write(ref _firstValidG, _publishedG);
                    Volatile.Write(ref _seeded, false);
                    _generation++;
                    throw;
                }
            }
        }

        private static bool SameMap(ChannelLinearMap a, ChannelLinearMap b)
        {
            return a.Slope.Equals(b.Slope) && a.Intercept.Equals(b.Intercept)
                && a.IsGnd == b.IsGnd && a.IsValid == b.IsValid
                && a.ResolutionBits == b.ResolutionBits && string.Equals(a.Unit, b.Unit, StringComparison.Ordinal);
        }

        private bool PrepareNextRailCodeProfile(PlanarFrameGroup group)
        {
            bool changed = false;
            for (int ch = 0; ch < _channelCount; ch++)
            {
                short low, high;
                bool available = TryGetRailCodeBounds(group, out low, out high);
                _nextRailLowCodeByChannel[ch] = low;
                _nextRailHighCodeByChannel[ch] = high;
                _nextRailCodeStatsAvailableByChannel[ch] = available;
                if (available != _railCodeStatsAvailableByChannel[ch]
                    || (available && (low != _railLowCodeByChannel[ch] || high != _railHighCodeByChannel[ch])))
                    changed = true;
            }
            return changed;
        }

        private bool TryGetRailCodeBounds(PlanarFrameGroup group,
            out short lowRailCode, out short highRailCode)
        {
            lowRailCode = highRailCode = 0;
            if (group == null || !group.IsRawAdcCodeData) return false;

            if (_format == SampleCodeFormat.Int8)
            {
                // The store contains signed-byte codes only. FmtI8's rails are
                // -128/+127; they are not the same numeric values as normalized
                // I16 or packed offset-binary RAW codes.
                if ((group.Format != SampleCodeFormat.Int8 && !group.Int16ContainsSignedByteCodes)
                    || group.ResolutionBits != 8) return false;
                lowRailCode = sbyte.MinValue;
                highRailCode = sbyte.MaxValue;
                return true;
            }

            if (_format != SampleCodeFormat.Int16) return false;
            if (group.Format == SampleCodeFormat.Int8)
            {
                if (group.ResolutionBits != 8) return false;
            }
            else if (group.Format != SampleCodeFormat.Int16 || group.Int16ContainsSignedByteCodes)
            {
                return false;
            }

            int bits = group.ResolutionBits;
            if (bits != 8 && bits != 10 && bits != 12 && bits != 14 && bits != 16)
                return false;

            // Legacy I16 and decoded FmtPackedRaw are both stored as signed,
            // left-aligned codes. Packed RAW's offset-binary wire value is
            // normalized by the transport first, so the same endpoint equation
            // is correct without confusing its wire representation with FmtI8.
            int lowPaddingMask = (1 << (16 - bits)) - 1;
            lowRailCode = short.MinValue;
            highRailCode = (short)(short.MaxValue - lowPaddingMask);
            return true;
        }

        private static ChannelLinearMap MapForStoredCodes(PlanarFrameGroup group, int channel, ChannelLinearMap map, bool normalizeByte)
        {
            bool has8 = group.Int8Planes != null && channel < group.Int8Planes.Length && group.Int8Planes[channel] != null;
            bool has16 = group.Int16Planes != null && channel < group.Int16Planes.Length && group.Int16Planes[channel] != null;
            if (normalizeByte)
            {
                if (has8 || group.Int16ContainsSignedByteCodes) map.Slope /= 256.0;
            }
            else if (group.Format == SampleCodeFormat.Int8 && !has8 && has16 && !group.Int16ContainsSignedByteCodes)
                map.Slope *= 256.0;
            else if (group.Format == SampleCodeFormat.Int16 && !has16 && has8)
                map.Slope /= 256.0;
            if (double.IsNaN(map.Slope) || double.IsInfinity(map.Slope)) map.IsValid = false;
            return map;
        }

        /// <summary>
        /// Atomically read all raw planes at one index under the captured boundary.
        /// A snapshot does not pin pages: eviction, reset or a foreign snapshot
        /// causes a false return, never a mixture of generations or channels.
        /// </summary>
        public bool TryReadSynchronizedRaw(PlanarStoreSnapshot snapshot, long g, double[] values)
        {
            if (values == null || values.Length < _channelCount) throw new ArgumentException("Destination must cover all channels.", "values");
            lock (_writeGate)
            {
                bool ok = object.ReferenceEquals(snapshot.Owner, this) && snapshot.Generation == _generation
                    && snapshot.IsSeeded && g >= snapshot.FirstValidG && g < snapshot.PublishedG;
                for (int ch = 0; ok && ch < _channelCount; ch++)
                    ok = TryReadRawSampleLocked(ch, g, out values[ch]);
                if (!ok) for (int ch = 0; ch < _channelCount; ch++) values[ch] = double.NaN;
                return ok;
            }
        }

        /// <summary>
        /// Interpolate a cursor value between two real adjacent samples from
        /// one frozen boundary. Never cross a gap or read an evicted point.
        /// An estimated absolute axis, nonfinite input, or insufficient
        /// floating-point time resolution makes the value unavailable.
        /// </summary>
        public bool TryReadCalibratedAtTime(PlanarStoreSnapshot snapshot, int channel,
            double seconds, double lineSkewSeconds, ChannelLinearMap map, out double value)
        {
            value = double.NaN;
            if (channel < 0 || channel >= _channelCount || double.IsNaN(seconds) || double.IsInfinity(seconds)
                || double.IsNaN(lineSkewSeconds) || double.IsInfinity(lineSkewSeconds)) return false;
            lock (_writeGate)
            {
                if (!object.ReferenceEquals(snapshot.Owner, this) || snapshot.Generation != _generation
                    || !snapshot.IsSeeded || !_seeded || _writeFault != null || snapshot.SampleIndexEstimated || _sampleIndexEstimated
                    || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || snapshot.PublishedG > _publishedG || snapshot.PublishedG <= snapshot.FirstValidG)
                    return false;
                double pos;
                if (!snapshot.TimeAxis.TryGetFractionalIndex(seconds - lineSkewSeconds, out pos)
                    || pos < snapshot.FirstValidG || pos > snapshot.PublishedG - 1
                    // Beyond 2^53 a double cannot represent every index.
                    || pos >= 9007199254740992.0) return false;
                long i0 = (long)Math.Floor(pos);
                if (i0 < _firstValidG) return false;
                double raw0;
                if (!TryReadRawSampleLocked(channel, i0, out raw0)) return false;
                double y0 = map.MapValue(raw0);
                if (double.IsNaN(y0) || double.IsInfinity(y0)) return false;
                double t0 = snapshot.TimeAxis.SecondsAt(i0) + lineSkewSeconds;
                if (double.IsNaN(t0) || double.IsInfinity(t0)) return false;
                // Even an exact equality is ambiguous if the floating-point
                // timeline collapses neighbouring samples to the same time.
                if (i0 + 1 < snapshot.PublishedG
                    && !(snapshot.TimeAxis.SecondsAt(i0 + 1) + lineSkewSeconds > t0)) return false;
                if (i0 > snapshot.FirstValidG
                    && !(snapshot.TimeAxis.SecondsAt(i0 - 1) + lineSkewSeconds < t0)) return false;
                if (seconds == t0) { value = y0; return true; }
                long i1 = i0 + 1;
                if (i1 >= snapshot.PublishedG) return false;
                double t1 = snapshot.TimeAxis.SecondsAt(i1) + lineSkewSeconds;
                if (!(t1 > t0) || double.IsInfinity(t1) || seconds < t0 || seconds > t1) return false;
                double raw1;
                if (!TryReadRawSampleLocked(channel, i1, out raw1)) return false;
                double y1 = map.MapValue(raw1);
                if (double.IsNaN(y1) || double.IsInfinity(y1)) return false;
                double result = y0 + ((seconds - t0) / (t1 - t0)) * (y1 - y0);
                if (double.IsNaN(result) || double.IsInfinity(result)) return false;
                value = result;
                return true;
            }
        }

        /// <summary>
        /// Capture a bounded, synchronized X/Y pair from the
        /// latest clock segment at a frozen publication boundary. A sampled
        /// point is NaN in both arrays when any value since the previous point
        /// is missing or non-finite, so a decimated trace cannot bridge a gap.
        /// Estimated absolute indices and stale/evicted windows are refused.
        /// Phase consumers must additionally reject any NaNs before fitting.
        /// The writer is blocked while the pair is copied; callers must measure
        /// contention, and must only consume the returned count on success.
        /// </summary>
        public bool TrySnapshotSynchronizedPair(PlanarStoreSnapshot snapshot, int xChannel, int yChannel,
            long windowSamples, int budget, ChannelLinearMap xMap, ChannelLinearMap yMap,
            double[] xs, double[] ys, out int count, out double sampleRateHz)
        {
            return TrySnapshotSynchronizedPairThrough(snapshot, xChannel, yChannel, snapshot.PublishedG,
                windowSamples, budget, xMap, yMap, xs, ys, out count, out sampleRateHz);
        }

        /// <summary>
        /// As above, but the caller can bound the pair at an older
        /// exclusive head (for example, the common head already consumed by
        /// both compatibility channels). No newer planar samples leak into
        /// the pair; stale or foreign boundaries are refused.
        /// </summary>
        public bool TrySnapshotSynchronizedPairThrough(PlanarStoreSnapshot snapshot, int xChannel, int yChannel,
            long endExclusive, long windowSamples, int budget, ChannelLinearMap xMap, ChannelLinearMap yMap,
            double[] xs, double[] ys, out int count, out double sampleRateHz)
        {
            return TrySnapshotSynchronizedPairThrough(snapshot, xChannel, yChannel, endExclusive, windowSamples,
                budget, xMap, yMap, xs, ys, out count, out sampleRateHz, false);
        }

        /// <summary>
        /// Overload for presentation/relative-phase callers that can label
        /// an estimated absolute index axis explicitly while still reading
        /// strictly simultaneous channel samples on the shared packet grid
        /// and marking real wire gaps with NaN.
        /// </summary>
        public bool TrySnapshotSynchronizedPairThrough(PlanarStoreSnapshot snapshot, int xChannel, int yChannel,
            long endExclusive, long windowSamples, int budget, ChannelLinearMap xMap, ChannelLinearMap yMap,
            double[] xs, double[] ys, out int count, out double sampleRateHz, bool allowEstimatedIndex)
        {
            count = 0;
            sampleRateHz = 0;
            if (xChannel < 0 || xChannel >= _channelCount || yChannel < 0 || yChannel >= _channelCount
                || xChannel == yChannel || windowSamples < 2 || budget < 2)
                return false;
            if (xs == null || ys == null || object.ReferenceEquals(xs, ys)
                || xs.Length < budget || ys.Length < budget)
                throw new ArgumentException("Distinct output arrays must each hold the requested budget.");
            lock (_writeGate)
            {
                if (!object.ReferenceEquals(snapshot.Owner, this) || snapshot.Generation != _generation
                    || !snapshot.IsSeeded || (!allowEstimatedIndex && (snapshot.SampleIndexEstimated || _sampleIndexEstimated))
                    || _writeFault != null || !_seeded || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || snapshot.PublishedG > _publishedG || endExclusive > snapshot.PublishedG
                    || endExclusive <= snapshot.FirstValidG)
                    return false;
                long hi = endExclusive - 1;
                TimeAxisBreak segment;
                if (!snapshot.TimeAxis.TryGetSegmentAt(hi, out segment)) return false;
                long lo = snapshot.FirstValidG;
                if (hi - lo >= windowSamples) lo = hi - windowSamples + 1;
                if (segment.StartIndex > lo) lo = segment.StartIndex;
                if (lo < _firstValidG || hi >= _publishedG || hi - lo < 1) return false;
                double rate = 1.0 / segment.SecondsPerSample;
                if (!(rate > 0.0) || double.IsInfinity(rate) || double.IsNaN(rate)) return false;
                long length = hi - lo + 1;
                long stride = 1 + (length - 1) / budget;
                PyramidAggregate xWhole = QueryExactRangeLocked(xChannel, lo, hi, snapshot.Gaps);
                PyramidAggregate yWhole = QueryExactRangeLocked(yChannel, lo, hi, snapshot.Gaps);
                bool noGapsInSpan = !xWhole.HasGap && !yWhole.HasGap
                    && xWhole.ValidCount == length && yWhole.ValidCount == length;
                long previous = lo;
                int written = 0;
                for (long g = lo; ; )
                {
                    long from = written == 0 ? g : previous + 1;
                    bool spanClean = noGapsInSpan;
                    if (!spanClean)
                    {
                        PyramidAggregate xSpan = QueryExactRangeLocked(xChannel, from, g, snapshot.Gaps);
                        PyramidAggregate ySpan = QueryExactRangeLocked(yChannel, from, g, snapshot.Gaps);
                        spanClean = !xSpan.HasGap && !ySpan.HasGap
                            && xSpan.ValidCount == g - from + 1 && ySpan.ValidCount == g - from + 1;
                    }
                    double rawX = 0, rawY = 0;
                    bool valid = spanClean
                        && TryReadRawSampleLocked(xChannel, g, out rawX)
                        && TryReadRawSampleLocked(yChannel, g, out rawY);
                    if (valid)
                    {
                        xs[written] = xMap.MapValue(rawX);
                        ys[written] = yMap.MapValue(rawY);
                        valid = !double.IsNaN(xs[written]) && !double.IsInfinity(xs[written])
                            && !double.IsNaN(ys[written]) && !double.IsInfinity(ys[written]);
                    }
                    if (!valid) { xs[written] = double.NaN; ys[written] = double.NaN; }
                    written++;
                    previous = g;
                    if (hi - g < stride) break;
                    g += stride;
                }
                count = written;
                sampleRateHz = rate;
                return written >= 2;
            }
        }

        /// <summary>
        /// Coherent symmetric boxcar-averaged pair snapshot for relative phase on
        /// low-frequency signals at high sample rates. Both channels average the
        /// exact same contiguous sample blocks (zero differential group delay,
        /// natural sinc anti-aliasing, NaN across any block containing a gap).
        /// </summary>
        public bool TrySnapshotSynchronizedBoxcarPairThrough(PlanarStoreSnapshot snapshot, int xChannel, int yChannel,
            long endExclusive, int decimationFactor, int maxBlocks, ChannelLinearMap xMap, ChannelLinearMap yMap,
            double[] xs, double[] ys, out int count, out double effectiveRateHz, bool allowEstimatedIndex)
        {
            count = 0;
            effectiveRateHz = 0;
            if (xChannel < 0 || xChannel >= _channelCount || yChannel < 0 || yChannel >= _channelCount
                || xChannel == yChannel || decimationFactor < 2 || maxBlocks < 2)
                return false;
            if (xs == null || ys == null || object.ReferenceEquals(xs, ys)
                || xs.Length < maxBlocks || ys.Length < maxBlocks)
                throw new ArgumentException("Distinct output arrays must each hold maxBlocks.");
            lock (_writeGate)
            {
                if (!object.ReferenceEquals(snapshot.Owner, this) || snapshot.Generation != _generation
                    || !snapshot.IsSeeded || (!allowEstimatedIndex && (snapshot.SampleIndexEstimated || _sampleIndexEstimated))
                    || _writeFault != null || !_seeded || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || snapshot.PublishedG > _publishedG || endExclusive > snapshot.PublishedG
                    || endExclusive <= snapshot.FirstValidG)
                    return false;
                long hi = endExclusive - 1;
                TimeAxisBreak segment;
                if (!snapshot.TimeAxis.TryGetSegmentAt(hi, out segment)) return false;
                long lo = snapshot.FirstValidG;
                if (segment.StartIndex > lo) lo = segment.StartIndex;
                if (lo < _firstValidG) lo = _firstValidG;
                long availSeg = hi - lo + 1;
                long blockCountLong = Math.Min((long)maxBlocks, availSeg / decimationFactor);
                if (blockCountLong < 32) return false;
                int blocks = (int)blockCountLong;
                long spanStart = hi - (long)blocks * decimationFactor + 1;
                if (spanStart < lo) return false;
                double rate = 1.0 / segment.SecondsPerSample;
                double effRate = rate / decimationFactor;
                if (!(effRate > 0.0) || double.IsInfinity(effRate) || double.IsNaN(effRate)) return false;

                PyramidAggregate xWhole = QueryExactRangeLocked(xChannel, spanStart, hi, snapshot.Gaps);
                PyramidAggregate yWhole = QueryExactRangeLocked(yChannel, spanStart, hi, snapshot.Gaps);
                bool noGapsInSpan = !xWhole.HasGap && !yWhole.HasGap
                    && xWhole.ValidCount == (hi - spanStart + 1) && yWhole.ValidCount == (hi - spanStart + 1);
                double invD = 1.0 / decimationFactor;
                long g = spanStart;
                for (int b = 0; b < blocks; b++)
                {
                    long blockEnd = g + decimationFactor - 1;
                    bool clean = noGapsInSpan;
                    if (!clean)
                    {
                        PyramidAggregate xSpan = QueryExactRangeLocked(xChannel, g, blockEnd, snapshot.Gaps);
                        PyramidAggregate ySpan = QueryExactRangeLocked(yChannel, g, blockEnd, snapshot.Gaps);
                        clean = !xSpan.HasGap && !ySpan.HasGap
                            && xSpan.ValidCount == decimationFactor && ySpan.ValidCount == decimationFactor;
                    }
                    if (!clean)
                    {
                        xs[b] = double.NaN;
                        ys[b] = double.NaN;
                        g += decimationFactor;
                        continue;
                    }
                    double sumX = 0.0, sumY = 0.0;
                    bool ok = true;
                    for (int k = 0; k < decimationFactor; k++)
                    {
                        double rx, ry;
                        if (!TryReadRawSampleLocked(xChannel, g + k, out rx)
                            || !TryReadRawSampleLocked(yChannel, g + k, out ry))
                        { ok = false; break; }
                        double mx = xMap.MapValue(rx), my = yMap.MapValue(ry);
                        if (double.IsNaN(mx) || double.IsInfinity(mx)
                            || double.IsNaN(my) || double.IsInfinity(my))
                        { ok = false; break; }
                        sumX += mx;
                        sumY += my;
                    }
                    if (ok)
                    {
                        xs[b] = sumX * invD;
                        ys[b] = sumY * invD;
                    }
                    else
                    {
                        xs[b] = double.NaN;
                        ys[b] = double.NaN;
                    }
                    g += decimationFactor;
                }
                count = blocks;
                effectiveRateHz = effRate;
                return true;
            }
        }

        // Refuse incomplete groups before changing the shared timeline or any pages.
        // Otherwise a missing or short plane could publish stale data as a real sample
        // (or leave a partially written frame after Array.Copy throws).
        private bool HasCompletePlanes(PlanarFrameGroup group, int count)
        {
            for (int ch = 0; ch < _channelCount; ch++)
            {
                bool has8 = group.Int8Planes != null && ch < group.Int8Planes.Length
                    && group.Int8Planes[ch] != null && group.Int8Planes[ch].Length >= count;
                bool has16 = group.Int16Planes != null && ch < group.Int16Planes.Length
                    && group.Int16Planes[ch] != null && group.Int16Planes[ch].Length >= count;
                bool has64 = group.Float64Planes != null && ch < group.Float64Planes.Length
                    && group.Float64Planes[ch] != null && group.Float64Planes[ch].Length >= count;
                // Match the writer's source precedence, including a short preferred plane.
                if (_format == SampleCodeFormat.Int8)
                {
                    if (group.Int8Planes != null && ch < group.Int8Planes.Length && group.Int8Planes[ch] != null)
                    {
                        if (!has8) return false;
                    }
                    else
                    {
                        if (!has16) return false;
                        short[] source = group.Int16Planes[ch];
                        for (int i = 0; i < count; i++)
                        {
                            int value = source[i];
                            // Reject a lossy or malformed conversion before
                            // changing any page or publication boundary.
                            if (group.Int16ContainsSignedByteCodes)
                            {
                                if (value < sbyte.MinValue || value > sbyte.MaxValue) return false;
                            }
                            else if ((value & 255) != 0) return false;
                        }
                    }
                }
                else if (_format == SampleCodeFormat.Int16)
                {
                    if (group.Int16Planes != null && ch < group.Int16Planes.Length && group.Int16Planes[ch] != null)
                    {
                        if (!has16) return false;
                    }
                    else if (!has8) return false;
                }
                else if (!has64) return false;
            }
            return true;
        }

        /// <summary>
        /// Try to read a single raw code at global index g (returns false if evicted, unwritten, or inside a gap).
        /// </summary>
        public bool TryReadRawSample(int channel, long g, out double rawCode)
        {
            lock (_writeGate) return TryReadRawSampleLocked(channel, g, out rawCode);
        }

        private bool TryReadRawSampleLocked(int channel, long g, out double rawCode)
        {
            rawCode = 0.0;
            if (channel < 0 || channel >= _channelCount || !Volatile.Read(ref _seeded))
            {
                return false;
            }
            long pub = Volatile.Read(ref _publishedG);
            long first = Volatile.Read(ref _firstValidG);
            long minRet = pub - _retentionCapacitySamples;
            if (minRet > first) first = minRet;
            if (g < first || g >= pub)
            {
                return false;
            }
            if (_gapLedger.GetSnapshot().IntersectsInclusive(g, g))
            {
                return false;
            }
            long pageIdx = g >> PageShift;
            int slot = (int)(pageIdx & _pageRingMask);
            if (Volatile.Read(ref _pageTags[slot]) != pageIdx)
            {
                return false;
            }
            int offset = (int)(g & PageMask);
            if (_format == SampleCodeFormat.Int8)
            {
                sbyte[] p = _i8Pages[channel][slot];
                if (p == null) return false;
                rawCode = p[offset];
            }
            else if (_format == SampleCodeFormat.Int16)
            {
                short[] p = _i16Pages[channel][slot];
                if (p == null) return false;
                rawCode = p[offset];
            }
            else
            {
                double[] p = _f64Pages[channel][slot];
                if (p == null) return false;
                rawCode = p[offset];
                if (double.IsNaN(rawCode) || double.IsInfinity(rawCode)) return false;
            }
            return true;
        }

        public bool TryReadCalibratedSample(int channel, long g, ChannelLinearMap map, out double value)
        {
            value = 0.0;
            double raw;
            if (!TryReadRawSample(channel, g, out raw))
            {
                return false;
            }
            value = map.MapValue(raw);
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>
        /// Copy calibrated samples over [startG, startG + count) into dst[0..count).
        /// Missing/gap positions are filled with double.NaN so downstream consumers see honest breaks.
        /// Used for zoomed-in windows (<= screen buckets), BW-limit warm-up slices, and live FFT windows.
        /// </summary>
        public int CopyCalibratedWindow(
            int channel,
            long startG,
            int count,
            ChannelLinearMap map,
            double[] dst,
            int dstOffset)
        {
            if (channel < 0 || channel >= _channelCount || dst == null || count <= 0) return 0;
            if (dstOffset < 0 || count > dst.Length || dstOffset > dst.Length - count)
                throw new ArgumentOutOfRangeException("dstOffset");
            if (startG > long.MaxValue - count) throw new ArgumentOutOfRangeException("startG");
            lock (_writeGate)
                return CopyCalibratedWindowLocked(channel, startG, count, map, dst, dstOffset);
        }

        private int CopyCalibratedWindowLocked(int channel, long startG, int count,
            ChannelLinearMap map, double[] dst, int dstOffset)
        {
            long firstValid;
            long published;
            double sr;
            GetPublishedSpan(out firstValid, out published, out sr);
            GapLedgerSnapshot gaps = _gapLedger.GetSnapshot();

            int validWritten = 0;
            long g = startG;
            long endG = startG + count;
            int outIdx = dstOffset;

            while (g < endG)
            {
                if (g < firstValid || g >= published)
                {
                    dst[outIdx++] = double.NaN;
                    g++;
                    continue;
                }
                long pageIdx = g >> PageShift;
                int slot = (int)(pageIdx & _pageRingMask);
                int offset = (int)(g & PageMask);
                int chunk = (int)Math.Min(endG - g, (long)(PageSamples - offset));
                if (g + chunk > published)
                {
                    chunk = (int)(published - g);
                }

                if (Volatile.Read(ref _pageTags[slot]) != pageIdx)
                {
                    for (int i = 0; i < chunk; i++) dst[outIdx++] = double.NaN;
                    g += chunk;
                    continue;
                }

                bool chunkHasGap = gaps.IntersectsInclusive(g, g + chunk - 1L);
                if (_format == SampleCodeFormat.Int8)
                {
                    sbyte[] page = _i8Pages[channel][slot];
                    for (int i = 0; i < chunk; i++)
                    {
                        if (chunkHasGap && gaps.IntersectsInclusive(g + i, g + i))
                        {
                            dst[outIdx++] = double.NaN;
                        }
                        else
                        {
                            double value = map.MapValue(page[offset + i]);
                            if (double.IsNaN(value) || double.IsInfinity(value)) dst[outIdx++] = double.NaN;
                            else { dst[outIdx++] = value; validWritten++; }
                        }
                    }
                }
                else if (_format == SampleCodeFormat.Int16)
                {
                    short[] page = _i16Pages[channel][slot];
                    for (int i = 0; i < chunk; i++)
                    {
                        if (chunkHasGap && gaps.IntersectsInclusive(g + i, g + i))
                        {
                            dst[outIdx++] = double.NaN;
                        }
                        else
                        {
                            double value = map.MapValue(page[offset + i]);
                            if (double.IsNaN(value) || double.IsInfinity(value)) dst[outIdx++] = double.NaN;
                            else { dst[outIdx++] = value; validWritten++; }
                        }
                    }
                }
                else
                {
                    double[] page = _f64Pages[channel][slot];
                    for (int i = 0; i < chunk; i++)
                    {
                        double raw = page[offset + i];
                        if ((chunkHasGap && gaps.IntersectsInclusive(g + i, g + i))
                            || double.IsNaN(raw) || double.IsInfinity(raw))
                        {
                            dst[outIdx++] = double.NaN;
                        }
                        else
                        {
                            double value = map.MapValue(raw);
                            if (double.IsNaN(value) || double.IsInfinity(value)) dst[outIdx++] = double.NaN;
                            else { dst[outIdx++] = value; validWritten++; }
                        }
                    }
                }
                g += chunk;
            }
            return validWritten;
        }

        /// <summary>
        /// Exact arbitrary-range [g0, g1] aggregate combining scalar head/tail fragments (< 64 samples)
        /// with O(log N) multi-level SimdEnvelopePyramid interior queries.
        /// Works identically at 1 S/s (g1 - g0 == 0) and 1 GS/s (g1 - g0 == 1,000,000,000).
        /// </summary>
        public PyramidAggregate QueryExactRange(int channel, long g0, long g1, GapLedgerSnapshot gapsSnapshot)
        {
            lock (_writeGate) return QueryExactRangeLocked(channel, g0, g1, gapsSnapshot);
        }

        private PyramidAggregate QueryExactRangeLocked(int channel, long g0, long g1, GapLedgerSnapshot gapsSnapshot)
        {
            if (g1 < g0 || channel < 0 || channel >= _channelCount)
            {
                return PyramidAggregate.Empty(false);
            }
            GapLedgerSnapshot currentGaps = _gapLedger.GetSnapshot();
            // A caller's snapshot may predate a newly recorded hole. Never
            // use it to interpret newer pages as if that hole contained data.
            GapLedgerSnapshot gaps = object.ReferenceEquals(gapsSnapshot, currentGaps) ? gapsSnapshot : currentGaps;
            long firstValid;
            long published;
            double sr;
            GetPublishedSpan(out firstValid, out published, out sr);
            return QueryExactRangeKnownLocked(channel, g0, g1, gaps, firstValid, published);
        }

        // Call only under _writeGate. A render pass can reuse these immutable
        // boundaries for every bucket instead of reacquiring the same lock and
        // snapshot thousands of times. The public query keeps its own checks.
        private PyramidAggregate QueryExactRangeKnownLocked(int channel, long g0, long g1,
            GapLedgerSnapshot gaps, long firstValid, long published)
        {
            PyramidAggregate agg = PyramidAggregate.Empty(false);
            if (g0 < firstValid)
            {
                agg.HasGap = true;
                g0 = firstValid;
            }
            if (g1 >= published)
            {
                if (g0 >= published)
                {
                    return agg;
                }
                g1 = published - 1L;
            }
            if (g1 < g0)
            {
                return agg;
            }

            // Never walk absent pyramid buckets one by one: a single wire
            // outage may cover billions of indices. Fold each retained data
            // interval separately, skipping each ledger gap in one step.
            int gapIndex = gaps.FirstEndingAfter(g0);
            long cursor = g0;
            while (gapIndex < gaps.Count && gaps[gapIndex].StartG <= g1)
            {
                GapInterval hole = gaps[gapIndex++];
                if (cursor < hole.StartG)
                    AccumulateGapFreeRange(channel, cursor, hole.StartG - 1L, published, gaps, ref agg);
                agg.HasGap = true;
                if (hole.EndG > cursor) cursor = hole.EndG;
                if (cursor > g1) return agg;
            }
            if (cursor <= g1)
                AccumulateGapFreeRange(channel, cursor, g1, published, gaps, ref agg);
            return agg;
        }

        private void AccumulateGapFreeRange(int channel, long g0, long g1, long published,
            GapLedgerSnapshot gaps, ref PyramidAggregate agg)
        {
            long totalSpan = g1 - g0 + 1L;
            if (totalSpan < SimdEnvelopePyramid.L0Size * 2)
            {
                AccumulateRawScalarRange(channel, g0, g1, gaps, ref agg);
                return;
            }

            long alignedStartG = (g0 + (SimdEnvelopePyramid.L0Size - 1L)) & ~((long)SimdEnvelopePyramid.L0Size - 1L);
            // Exclude any currently-open incomplete tail L0 bucket from aligned pyramid query;
            // the right scalar tail reads those live samples directly from the raw page.
            long completedEndG = published & ~((long)SimdEnvelopePyramid.L0Size - 1L);
            long alignedEndG = (g1 + 1L) & ~((long)SimdEnvelopePyramid.L0Size - 1L);
            if (alignedEndG > completedEndG)
            {
                alignedEndG = completedEndG;
            }

            if (alignedStartG >= alignedEndG)
            {
                AccumulateRawScalarRange(channel, g0, g1, gaps, ref agg);
                return;
            }

            if (g0 < alignedStartG)
            {
                AccumulateRawScalarRange(channel, g0, alignedStartG - 1L, gaps, ref agg);
            }

            long startB0 = alignedStartG >> SimdEnvelopePyramid.L0Shift;
            long endB0 = alignedEndG >> SimdEnvelopePyramid.L0Shift;
            PyramidAggregate mid = _pyramids[channel].QueryAlignedL0Span(startB0, endB0);
            agg.Merge(mid);

            if (alignedEndG <= g1)
            {
                AccumulateRawScalarRange(channel, alignedEndG, g1, gaps, ref agg);
            }
        }

        /// <summary>
        /// Fold an arbitrary time/index window into screen buckets using pyramid aggregates.
        /// Actual render cost and throughput depend on the retained data and workload.
        /// </summary>
        public int FoldDisplayBuckets(
            int channel,
            long windowStartG,
            long windowEndG,
            double leftEdgeSeconds,
            double windowSeconds,
            SharedTimeAxisSnapshot axisSnapshot,
            double lineSkewSeconds,
            ChannelLinearMap displayMap,
            int bucketCount,
            double[] bucketX,
            double[] bucketMin,
            double[] bucketMax,
            bool[] bucketHas,
            bool[] bucketGap,
            bool useBucketMean = false)
        {
            lock (_writeGate)
                return FoldDisplayBucketsLocked(channel, windowStartG, windowEndG, leftEdgeSeconds, windowSeconds,
                    axisSnapshot, lineSkewSeconds, displayMap, bucketCount, bucketX, bucketMin, bucketMax, bucketHas, bucketGap, useBucketMean);
        }

        private int FoldDisplayBucketsLocked(
            int channel, long windowStartG, long windowEndG, double leftEdgeSeconds, double windowSeconds,
            SharedTimeAxisSnapshot axisSnapshot, double lineSkewSeconds, ChannelLinearMap displayMap,
            int bucketCount, double[] bucketX, double[] bucketMin, double[] bucketMax, bool[] bucketHas, bool[] bucketGap,
            bool useBucketMean = false)
        {
            if (bucketCount <= 0 || windowEndG < windowStartG || windowSeconds <= 0.0)
            {
                return 0;
            }
            Array.Clear(bucketHas, 0, bucketCount);
            Array.Clear(bucketGap, 0, bucketCount);
            if (channel < 0 || channel >= _channelCount) return 0;

            GapLedgerSnapshot gaps = _gapLedger.GetSnapshot();
            long firstValid, published;
            double ignoredRate;
            GetPublishedSpan(out firstValid, out published, out ignoredRate);
            int filled = 0;
            double dtBucket = windowSeconds / bucketCount;
            int segHint = -1;

            for (int b = 0; b < bucketCount; b++)
            {
                double t0 = leftEdgeSeconds + b * dtBucket;
                double t1 = t0 + dtBucket;
                // The average of two finite, same-sign times can overflow
                // before scaling; this midpoint remains inside the bucket.
                double tMid = t0 + 0.5 * dtBucket;
                bucketX[b] = tMid;

                long bg0;
                long bg1;
                if (axisSnapshot != null && axisSnapshot.IsSeeded)
                {
                    double rawT0 = t0 - lineSkewSeconds;
                    double rawT1 = t1 - lineSkewSeconds;
                    long after;
                    // A bucket owns [t0, t1), not both endpoints. Assigning
                    // an exact boundary sample to both pixels shifts extrema
                    // and can conceal the location of a one-sample impulse.
                    if (!axisSnapshot.TryGetIndexAtOrAfterSeconds(rawT0, out bg0)
                        || !axisSnapshot.TryGetIndexAtOrAfterSeconds(rawT1, out after)
                        || after == long.MinValue)
                    {
                        continue;
                    }
                    bg1 = after - 1;
                }
                else
                {
                    continue;
                }

                if (bg0 < windowStartG) bg0 = windowStartG;
                if (bg1 > windowEndG) bg1 = windowEndG;
                if (bg1 < bg0)
                {
                    continue;
                }

                PyramidAggregate agg = QueryExactRangeKnownLocked(channel, bg0, bg1, gaps, firstValid, published);
                if (agg.HasGap)
                {
                    bucketGap[b] = true;
                    // Honest gap display law: never bridge across a missing wire interval.
                    continue;
                }
                if (!agg.HasValid)
                {
                    continue;
                }

                double yMin;
                double yMax;
                if (useBucketMean && agg.ValidCount > 0)
                {
                    double meanRaw = agg.SumRaw / agg.ValidCount;
                    double yMean = displayMap.MapValue(meanRaw);
                    yMin = yMean;
                    yMax = yMean;
                }
                else
                {
                    displayMap.MapExtrema(agg.MinRaw, agg.MaxRaw, out yMin, out yMax);
                }
                if (double.IsNaN(yMin) || double.IsInfinity(yMin) || double.IsNaN(yMax) || double.IsInfinity(yMax))
                {
                    continue;
                }
                double xSample = axisSnapshot.SecondsAt(bg0, ref segHint) + lineSkewSeconds;
                if (bg0 == bg1 && xSample >= t0 && xSample <= t1)
                {
                    bucketX[b] = xSample;
                }
                bucketMin[b] = yMin;
                bucketMax[b] = yMax;
                bucketHas[b] = true;
                filled++;
            }
            return filled;
        }

        /// <summary>Copy one bounded, already published frame for legacy
        /// consumers. All channel maps and samples come from one store lock.
        /// Returns false on eviction/reset/fault rather than supplying a
        /// partially copied frame. Values may be NaN for invalid maps/data.
        /// This compatibility copy is O(samples), not the pyramid fast path.</summary>
        public bool TryCopySynchronizedHardwareFrame(PlanarStoreSnapshot snapshot, long startG, int count,
            ChannelLinearMap[] maps, double[][] values)
        {
            if (count < 1 || count > MaxSynchronizedDisplayPoints || startG < 0 || startG > long.MaxValue - count)
                throw new ArgumentOutOfRangeException("count");
            if (maps == null || maps.Length < _channelCount || values == null || values.Length < _channelCount)
                throw new ArgumentException("Every plane requires an output buffer and map.");
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (values[ch] == null || values[ch].Length < count) throw new ArgumentException("Plane output buffer is too small.");
                for (int prev = 0; prev < ch; prev++)
                    if (object.ReferenceEquals(values[ch], values[prev])) throw new ArgumentException("Plane output buffers must be distinct.");
            }
            lock (_writeGate)
            {
                if (!object.ReferenceEquals(snapshot.Owner, this) || snapshot.Generation != _generation
                    || !snapshot.IsSeeded || !_seeded || _writeFault != null
                    || startG < snapshot.FirstValidG || startG < _firstValidG
                    || startG + count > snapshot.PublishedG || startG + count > _publishedG)
                {
                    for (int ch = 0; ch < _channelCount; ch++)
                    {
                        maps[ch] = ChannelLinearMap.Invalid("V");
                        for (int i = 0; i < count; i++) values[ch][i] = double.NaN;
                    }
                    return false;
                }
                // The copy writes every output position, including NaN for
                // gaps and invalid data. Clear only on refusal; clearing here
                // would write the entire successful frame twice under the gate.
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    maps[ch] = _hardwareMaps[ch];
                    CopyCalibratedWindowLocked(ch, startG, count, maps[ch], values[ch], 0);
                }
                return true;
            }
        }

        /// <summary>Maximum point-mode copy under the writer gate. Large
        /// windows should use the synchronized bucket fold instead.</summary>
        public const int MaxSynchronizedDisplayPoints = 65536;

        /// <summary>
        /// Copy exact point-mode samples for every plane at a single frozen
        /// boundary. Times are the common, unskewed axis; the caller applies
        /// per-line deskew separately. Gaps and nonfinite mapped samples are
        /// NaN, never filled or interpolated. A stale, reset, faulted, evicted
        /// or time-resolution-collapsed boundary fails closed and clears the
        /// entire requested output to NaN. The supplied maps must describe the
        /// captured calibration/conditioning; callers own their stability.
        /// The writer is blocked for this bounded copy.
        /// </summary>
        public bool TryCopySynchronizedDisplayPoints(PlanarStoreSnapshot snapshot,
            long startG, int count, ChannelLinearMap[] maps, double[] times, double[][] values)
        {
            if (count < 1 || count > MaxSynchronizedDisplayPoints || startG < 0 || startG > long.MaxValue - count)
                throw new ArgumentOutOfRangeException("count");
            if (maps == null || maps.Length < _channelCount || times == null || times.Length < count
                || values == null || values.Length < _channelCount)
                throw new ArgumentException("Every plane requires a map and a sufficiently sized output buffer.");
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (values[ch] == null || values[ch].Length < count || object.ReferenceEquals(times, values[ch]))
                    throw new ArgumentException("Time and plane output buffers must be distinct and sufficiently sized.");
                for (int other = 0; other < ch; other++)
                    if (object.ReferenceEquals(values[ch], values[other]))
                        throw new ArgumentException("Plane output buffers must be distinct.");
            }
            lock (_writeGate)
            {
                for (int i = 0; i < count; i++) times[i] = double.NaN;
                for (int ch = 0; ch < _channelCount; ch++)
                    for (int i = 0; i < count; i++) values[ch][i] = double.NaN;
                long end = startG + count;
                if (!object.ReferenceEquals(snapshot.Owner, this) || snapshot.Generation != _generation
                    || !snapshot.IsSeeded || !_seeded || _writeFault != null
                    || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || startG < snapshot.FirstValidG || startG < _firstValidG
                    || end > snapshot.PublishedG || end > _publishedG) return false;
                int hint = -1;
                double previous = double.NegativeInfinity;
                for (int i = 0; i < count; i++)
                {
                    double time = snapshot.TimeAxis.SecondsAt(startG + i, ref hint);
                    if (double.IsNaN(time) || double.IsInfinity(time) || !(time > previous))
                    {
                        for (int j = 0; j < count; j++) times[j] = double.NaN;
                        return false;
                    }
                    times[i] = time;
                    previous = time;
                }
                for (int ch = 0; ch < _channelCount; ch++)
                    CopyCalibratedWindowLocked(ch, startG, count, maps[ch], values[ch], 0);
                return true;
            }
        }

        /// <summary>Copy per-channel skewed calibrated sample points from one
        /// frozen store snapshot without widening the shared index window by
        /// opposing channel XPos / deskew offsets. Each channel's timestamps are
        /// written shifted by <paramref name="lineSkews"/>[ch].</summary>
        public bool TryCopySkewedDisplayPoints(PlanarStoreSnapshot snapshot,
            long[] channelStartG, int[] channelCounts, ChannelLinearMap[] maps, double[] lineSkews,
            double[][] channelTimes, double[][] values)
        {
            if (channelStartG == null || channelCounts == null || maps == null || lineSkews == null
                || channelTimes == null || values == null
                || channelStartG.Length < _channelCount || channelCounts.Length < _channelCount
                || maps.Length < _channelCount || lineSkews.Length < _channelCount
                || channelTimes.Length < _channelCount || values.Length < _channelCount)
                throw new ArgumentException("Every plane requires start index, count, map, skew, and output buffers.");
            for (int ch = 0; ch < _channelCount; ch++)
            {
                int count = channelCounts[ch];
                if (count < 0 || count > MaxSynchronizedDisplayPoints)
                    throw new ArgumentOutOfRangeException("channelCounts");
                if (count == 0) continue;
                if (channelStartG[ch] < 0 || channelStartG[ch] > long.MaxValue - count)
                    throw new ArgumentOutOfRangeException("channelStartG");
                if (channelTimes[ch] == null || channelTimes[ch].Length < count
                    || values[ch] == null || values[ch].Length < count
                    || object.ReferenceEquals(channelTimes[ch], values[ch]))
                    throw new ArgumentException("Time and plane output buffers must be distinct and sufficiently sized.");
                for (int other = 0; other < ch; other++)
                {
                    if (object.ReferenceEquals(values[ch], values[other])
                        || object.ReferenceEquals(channelTimes[ch], channelTimes[other]))
                        throw new ArgumentException("Plane output buffers must be distinct.");
                }
            }
            lock (_writeGate)
            {
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    int cnt = channelCounts[ch];
                    for (int i = 0; i < cnt; i++)
                    {
                        channelTimes[ch][i] = double.NaN;
                        values[ch][i] = double.NaN;
                    }
                }
                if (!object.ReferenceEquals(snapshot.Owner, this) || snapshot.Generation != _generation
                    || !snapshot.IsSeeded || !_seeded || _writeFault != null
                    || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded)
                    return false;
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    int cnt = channelCounts[ch];
                    if (cnt == 0) continue;
                    long sg = channelStartG[ch];
                    long eg = sg + cnt;
                    if (sg < snapshot.FirstValidG || sg < _firstValidG
                        || eg > snapshot.PublishedG || eg > _publishedG)
                        return false;
                }
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    int cnt = channelCounts[ch];
                    if (cnt == 0) continue;
                    long sg = channelStartG[ch];
                    double skew = lineSkews[ch];
                    if (double.IsNaN(skew) || double.IsInfinity(skew)) return false;
                    int hint = -1;
                    double previous = double.NegativeInfinity;
                    for (int i = 0; i < cnt; i++)
                    {
                        double time = snapshot.TimeAxis.SecondsAt(sg + i, ref hint) + skew;
                        if (double.IsNaN(time) || double.IsInfinity(time) || !(time > previous))
                        {
                            for (int c2 = 0; c2 < _channelCount; c2++)
                                for (int j = 0; j < channelCounts[c2]; j++)
                                {
                                    channelTimes[c2][j] = double.NaN;
                                    values[c2][j] = double.NaN;
                                }
                            return false;
                        }
                        channelTimes[ch][i] = time;
                        previous = time;
                    }
                    CopyCalibratedWindowLocked(ch, sg, cnt, maps[ch], values[ch], 0);
                }
                return true;
            }
        }

        /// <summary>
        /// Fold all channels against one frozen boundary while preventing page
        /// eviction during the fold. If the boundary has already been evicted
        /// or reset, return false and clear all output validity flags. This lock
        /// also blocks ingestion for the duration: measure contention/latency.
        /// </summary>
        // R-8G-7: skip is channel-aligned — one snapshot, one window [G0,G1) for all channels (report #7)
        public bool TryFoldSynchronizedDisplayBuckets(
            PlanarStoreSnapshot snapshot, long windowStartG, long windowEndG,
            double leftEdgeSeconds, double windowSeconds, ChannelLinearMap[] maps, double[] lineSkews,
            int bucketCount, double[][] x, double[][] min, double[][] max,
            bool[][] has, bool[][] gap, int[] filled)
        {
            return TryFoldSynchronizedDisplayBuckets(snapshot, windowStartG, windowEndG,
                leftEdgeSeconds, windowSeconds, maps, lineSkews,
                bucketCount, x, min, max, has, gap, filled, false);
        }

        public bool TryFoldSynchronizedDisplayBuckets(
            PlanarStoreSnapshot snapshot, long windowStartG, long windowEndG,
            double leftEdgeSeconds, double windowSeconds, ChannelLinearMap[] maps, double[] lineSkews,
            int bucketCount, double[][] x, double[][] min, double[][] max,
            bool[][] has, bool[][] gap, int[] filled, bool useBucketMean)
        {
            if (bucketCount <= 0 || windowEndG < windowStartG || !(windowSeconds > 0.0)
                || double.IsInfinity(windowSeconds) || double.IsNaN(leftEdgeSeconds) || double.IsInfinity(leftEdgeSeconds))
                throw new ArgumentOutOfRangeException("bucketCount", "A finite positive window and valid range are required.");
            if (maps == null || x == null || min == null || max == null || has == null || gap == null || filled == null
                || maps.Length < _channelCount || x.Length < _channelCount || min.Length < _channelCount
                || max.Length < _channelCount || has.Length < _channelCount || gap.Length < _channelCount
                || filled.Length < _channelCount || (lineSkews != null && lineSkews.Length < _channelCount))
                throw new ArgumentException("All channels require output arrays and optional skew values.");
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (x[ch] == null || min[ch] == null || max[ch] == null || has[ch] == null || gap[ch] == null
                    || x[ch].Length < bucketCount || min[ch].Length < bucketCount || max[ch].Length < bucketCount
                    || has[ch].Length < bucketCount || gap[ch].Length < bucketCount)
                    throw new ArgumentException("Each output plane must contain bucketCount elements.");
            }
            lock (_writeGate)
            {
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    filled[ch] = 0;
                    Array.Clear(has[ch], 0, bucketCount);
                    Array.Clear(gap[ch], 0, bucketCount);
                }
                if (!object.ReferenceEquals(snapshot.Owner, this) || snapshot.Generation != _generation
                    || !snapshot.IsSeeded || !_seeded || _writeFault != null
                    || snapshot.TimeAxis == null || !snapshot.TimeAxis.IsSeeded
                    || windowStartG < snapshot.FirstValidG || windowStartG < _firstValidG
                    || windowEndG >= snapshot.PublishedG || windowEndG >= _publishedG) return false;
                for (int ch = 0; ch < _channelCount; ch++)
                    filled[ch] = FoldDisplayBucketsLocked(ch, windowStartG, windowEndG, leftEdgeSeconds, windowSeconds,
                        snapshot.TimeAxis, lineSkews == null ? 0.0 : lineSkews[ch], maps[ch],
                        bucketCount, x[ch], min[ch], max[ch], has[ch], gap[ch], useBucketMean);
                return true;
            }
        }

        private void AccumulateRawScalarRange(int channel, long g0, long g1, GapLedgerSnapshot gaps, ref PyramidAggregate agg)
        {
            long g = g0;
            while (g <= g1)
            {
                long pageIdx = g >> PageShift;
                int slot = (int)(pageIdx & _pageRingMask);
                int off = (int)(g & PageMask);
                int n = (int)Math.Min(g1 - g + 1L, (long)(PageSamples - off));
                if (Volatile.Read(ref _pageTags[slot]) != pageIdx)
                {
                    agg.HasGap = true;
                    g += n;
                    continue;
                }
                bool hasGapInSub = gaps.IntersectsInclusive(g, g + n - 1L);
                if (_format == SampleCodeFormat.Int8)
                {
                    sbyte[] p = _i8Pages[channel][slot];
                    for (int i = 0; i < n; i++)
                    {
                        if (hasGapInSub && gaps.IntersectsInclusive(g + i, g + i))
                        {
                            agg.HasGap = true;
                        }
                        else
                        {
                            short code = p[off + i];
                            // Attribute rail hits the same way the pyramid
                            // fold does: low wins an exact both-endpoints tie
                            // (else-if in Count*RailCodeHits), combined is
                            // low || high, and a code is at most one hit.
                            bool isLow = _railCodeStatsAvailableByChannel[channel]
                                && code == _railLowCodeByChannel[channel];
                            bool isHigh = _railCodeStatsAvailableByChannel[channel] && !isLow
                                && code == _railHighCodeByChannel[channel];
                            agg.MergeSample(code, _railCodeStatsAvailableByChannel[channel],
                                isLow || isHigh, isLow, isHigh);
                        }
                    }
                }
                else if (_format == SampleCodeFormat.Int16)
                {
                    short[] p = _i16Pages[channel][slot];
                    for (int i = 0; i < n; i++)
                    {
                        if (hasGapInSub && gaps.IntersectsInclusive(g + i, g + i))
                        {
                            agg.HasGap = true;
                        }
                        else
                        {
                            short code = p[off + i];
                            bool isLow = _railCodeStatsAvailableByChannel[channel]
                                && code == _railLowCodeByChannel[channel];
                            bool isHigh = _railCodeStatsAvailableByChannel[channel] && !isLow
                                && code == _railHighCodeByChannel[channel];
                            agg.MergeSample(code, _railCodeStatsAvailableByChannel[channel],
                                isLow || isHigh, isLow, isHigh);
                        }
                    }
                }
                else
                {
                    double[] p = _f64Pages[channel][slot];
                    for (int i = 0; i < n; i++)
                    {
                        if (hasGapInSub && gaps.IntersectsInclusive(g + i, g + i))
                        {
                            agg.HasGap = true;
                        }
                        else
                        {
                            agg.MergeSample(p[off + i]);
                        }
                    }
                }
                g += n;
            }
        }

        private void WritePlanesAndPyramidsLocked(PlanarFrameGroup group, long startG, int totalSamples, bool normalizeByte)
        {
            int srcPos = 0;
            long curG = startG;
            int remaining = totalSamples;

            while (remaining > 0)
            {
                long pageIdx = curG >> PageShift;
                int pageSlot = (int)(pageIdx & _pageRingMask);
                int pageOff = (int)(curG & PageMask);
                int chunk = Math.Min(remaining, PageSamples - pageOff);

                EnsurePageAllocatedLocked(pageIdx, pageSlot);

                // Copy planar payload into each channel's page
                if (_format == SampleCodeFormat.Int8)
                {
                    for (int ch = 0; ch < _channelCount; ch++)
                    {
                        sbyte[] dstPage = _i8Pages[ch][pageSlot];
                        if (group.Int8Planes != null && ch < group.Int8Planes.Length && group.Int8Planes[ch] != null)
                        {
                            Array.Copy(group.Int8Planes[ch], srcPos, dstPage, pageOff, chunk);
                        }
                        else if (group.Int16Planes != null && ch < group.Int16Planes.Length && group.Int16Planes[ch] != null)
                        {
                            short[] src16 = group.Int16Planes[ch];
                            if (group.Int16ContainsSignedByteCodes)
                            {
                                for (int i = 0; i < chunk; i++) dstPage[pageOff + i] = (sbyte)src16[srcPos + i];
                            }
                            else
                            {
                                for (int i = 0; i < chunk; i++) dstPage[pageOff + i] = (sbyte)(src16[srcPos + i] >> 8);
                            }
                        }
                    }
                }
                else if (_format == SampleCodeFormat.Int16)
                {
                    for (int ch = 0; ch < _channelCount; ch++)
                    {
                        short[] dstPage = _i16Pages[ch][pageSlot];
                        if (normalizeByte && group.Int8Planes != null && ch < group.Int8Planes.Length && group.Int8Planes[ch] != null)
                        {
                            sbyte[] src8 = group.Int8Planes[ch];
                            for (int i = 0; i < chunk; i++) dstPage[pageOff + i] = (short)(src8[srcPos + i] << 8);
                        }
                        else if (normalizeByte && group.Int16ContainsSignedByteCodes)
                        {
                            short[] src16 = group.Int16Planes[ch];
                            for (int i = 0; i < chunk; i++) dstPage[pageOff + i] = (short)(src16[srcPos + i] << 8);
                        }
                        else if (group.Int16Planes != null && ch < group.Int16Planes.Length && group.Int16Planes[ch] != null)
                        {
                            Array.Copy(group.Int16Planes[ch], srcPos, dstPage, pageOff, chunk);
                        }
                        else if (group.Int8Planes != null && ch < group.Int8Planes.Length && group.Int8Planes[ch] != null)
                        {
                            sbyte[] src8 = group.Int8Planes[ch];
                            for (int i = 0; i < chunk; i++) dstPage[pageOff + i] = (short)(src8[srcPos + i] << 8);
                        }
                    }
                }
                else
                {
                    for (int ch = 0; ch < _channelCount; ch++)
                    {
                        double[] dstPage = _f64Pages[ch][pageSlot];
                        if (group.Float64Planes != null && ch < group.Float64Planes.Length && group.Float64Planes[ch] != null)
                        {
                            Array.Copy(group.Float64Planes[ch], srcPos, dstPage, pageOff, chunk);
                        }
                    }
                }

                Volatile.Write(ref _pageTags[pageSlot], pageIdx);

                // Update pyramid levels across [curG, curG + chunk)
                IngestPageSliceIntoPyramidsLocked(pageSlot, curG, pageOff, chunk);

                curG += chunk;
                srcPos += chunk;
                remaining -= chunk;
            }
        }

        private void EnsurePageAllocatedLocked(long pageIdx, int pageSlot)
        {
            if (_pageTags[pageSlot] == pageIdx)
            {
                return;
            }
            // A reused page loses its entire old contents at once, not just
            // the prefix implied by sample-count retention. Retire through the
            // page end so aggregates cannot outlive the corresponding raw data.
            long oldPage = _pageTags[pageSlot];
            if (oldPage >= 0 && oldPage < pageIdx)
            {
                long retiredThrough = (oldPage + 1L) << PageShift;
                if (retiredThrough > _firstValidG)
                {
                    Volatile.Write(ref _firstValidG, retiredThrough);
                    if (retiredThrough > _evictedThroughG) _evictedThroughG = retiredThrough;
                    _gapLedger.PruneBefore(retiredThrough);
                    _epochLedger.PruneBefore(retiredThrough);
                }
            }
            // Retire the old tag before overwriting its arrays.
            Volatile.Write(ref _pageTags[pageSlot], -1L);
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (_format == SampleCodeFormat.Int8)
                {
                    if (_i8Pages[ch][pageSlot] == null) _i8Pages[ch][pageSlot] = new sbyte[PageSamples];
                }
                else if (_format == SampleCodeFormat.Int16)
                {
                    if (_i16Pages[ch][pageSlot] == null) _i16Pages[ch][pageSlot] = new short[PageSamples];
                }
                else
                {
                    if (_f64Pages[ch][pageSlot] == null) _f64Pages[ch][pageSlot] = new double[PageSamples];
                }
            }
        }

        private void IngestPageSliceIntoPyramidsLocked(int pageSlot, long sliceStartG, int pageOff, int count)
        {
            int pos = 0;
            long g = sliceStartG;
            int rem = count;

            // 1. If slice starts mid-L0-bucket, stage into _l0Scratch and flush if completed
            int headMod = (int)(g & (SimdEnvelopePyramid.L0Size - 1));
            if (headMod != 0 || _openL0BucketIndex >= 0)
            {
                long bIdx = g >> SimdEnvelopePyramid.L0Shift;
                if (_openL0BucketIndex >= 0 && _openL0BucketIndex != bIdx)
                {
                    FlushOpenL0WithTrailingGapLocked();
                }
                if (headMod != 0)
                {
                    if (_openL0BucketIndex != bIdx)
                    {
                        Array.Clear(_l0ScratchValid, 0, SimdEnvelopePyramid.L0Size);
                        _openL0BucketIndex = bIdx;
                    }
                    int take = Math.Min(rem, SimdEnvelopePyramid.L0Size - headMod);
                    StageIntoL0ScratchLocked(pageSlot, pageOff + pos, headMod, take);
                    if (headMod + take == SimdEnvelopePyramid.L0Size)
                    {
                        FlushOpenL0BucketLocked(false);
                    }
                    g += take;
                    pos += take;
                    rem -= take;
                }
            }

            // 2. Fast aligned SIMD path for all complete 64-sample blocks in this page slice!
            int fullBlocks = rem >> SimdEnvelopePyramid.L0Shift;
            if (fullBlocks > 0)
            {
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    if (_format == SampleCodeFormat.Int8)
                    {
                        _pyramids[ch].IngestAlignedInt8Blocks(g, _i8Pages[ch][pageSlot], pageOff + pos, fullBlocks,
                            _railCodeStatsAvailableByChannel[ch]);
                    }
                    else if (_format == SampleCodeFormat.Int16)
                    {
                        _pyramids[ch].IngestAlignedInt16Blocks(g, _i16Pages[ch][pageSlot], pageOff + pos, fullBlocks,
                            _railLowCodeByChannel[ch], _railHighCodeByChannel[ch], _railCodeStatsAvailableByChannel[ch]);
                    }
                    else
                    {
                        _pyramids[ch].IngestAlignedFloat64Blocks(g, _f64Pages[ch][pageSlot], pageOff + pos, fullBlocks);
                    }
                }
                int consumed = fullBlocks << SimdEnvelopePyramid.L0Shift;
                g += consumed;
                pos += consumed;
                rem -= consumed;
            }

            // 3. Stage any trailing < 64 samples into _l0Scratch for seamless continuation on next frame
            if (rem > 0)
            {
                long tailBIdx = g >> SimdEnvelopePyramid.L0Shift;
                Array.Clear(_l0ScratchValid, 0, SimdEnvelopePyramid.L0Size);
                _openL0BucketIndex = tailBIdx;
                StageIntoL0ScratchLocked(pageSlot, pageOff + pos, 0, rem);
            }
        }

        private void StageIntoL0ScratchLocked(int pageSlot, int srcOff, int scratchOff, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _l0ScratchValid[scratchOff + i] = true;
            }
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (_format == SampleCodeFormat.Int8)
                {
                    Array.Copy(_i8Pages[ch][pageSlot], srcOff, _l0ScratchI8[ch], scratchOff, count);
                }
                else if (_format == SampleCodeFormat.Int16)
                {
                    Array.Copy(_i16Pages[ch][pageSlot], srcOff, _l0ScratchI16[ch], scratchOff, count);
                }
                else
                {
                    Array.Copy(_f64Pages[ch][pageSlot], srcOff, _l0ScratchF64[ch], scratchOff, count);
                }
            }
        }

        private void FlushOpenL0WithTrailingGapLocked()
        {
            if (_openL0BucketIndex < 0) return;
            FlushOpenL0BucketLocked(true);
        }

        private void FlushOpenL0BucketLocked(bool forceGapFlag)
        {
            long bIdx = _openL0BucketIndex;
            if (bIdx < 0) return;

            bool allValid = !forceGapFlag;
            for (int i = 0; i < SimdEnvelopePyramid.L0Size && allValid; i++)
            {
                if (!_l0ScratchValid[i]) allValid = false;
            }

            if (allValid)
            {
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    if (_format == SampleCodeFormat.Int8)
                    {
                        _pyramids[ch].IngestAlignedInt8Blocks(bIdx << SimdEnvelopePyramid.L0Shift,
                            _l0ScratchI8[ch], 0, 1, _railCodeStatsAvailableByChannel[ch]);
                    }
                    else if (_format == SampleCodeFormat.Int16)
                    {
                        _pyramids[ch].IngestAlignedInt16Blocks(bIdx << SimdEnvelopePyramid.L0Shift,
                            _l0ScratchI16[ch], 0, 1, _railLowCodeByChannel[ch], _railHighCodeByChannel[ch],
                            _railCodeStatsAvailableByChannel[ch]);
                    }
                    else
                    {
                        _pyramids[ch].IngestAlignedFloat64Blocks(bIdx << SimdEnvelopePyramid.L0Shift, _l0ScratchF64[ch], 0, 1);
                    }
                }
            }
            else
            {
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    if (_format == SampleCodeFormat.Float64)
                    {
                        double mn = double.PositiveInfinity;
                        double mx = double.NegativeInfinity;
                        double sm = 0.0;
                        double sq = 0.0;
                        int valid = 0;
                        bool gap = forceGapFlag;
                        for (int i = 0; i < SimdEnvelopePyramid.L0Size; i++)
                        {
                            if (!_l0ScratchValid[i]) { gap = true; continue; }
                            double v = _l0ScratchF64[ch][i];
                            if (double.IsNaN(v) || double.IsInfinity(v)) { gap = true; continue; }
                            if (v < mn) mn = v;
                            if (v > mx) mx = v;
                            sm += v;
                            sq += v * v;
                            valid++;
                        }
                        _pyramids[ch].IngestPartialL0FloatBucket(bIdx, valid > 0 ? mn : 0.0, valid > 0 ? mx : 0.0, sm, sq, valid, gap);
                    }
                    else
                    {
                        short mn = short.MaxValue;
                        short mx = short.MinValue;
                        long sm = 0L;
                        ulong sq = 0UL;
                        int valid = 0;
                        int railLow = 0, railHigh = 0;
                        bool railStatsAvailable = _railCodeStatsAvailableByChannel[ch];
                        short lowRailCode = _railLowCodeByChannel[ch];
                        short highRailCode = _railHighCodeByChannel[ch];
                        bool gap = forceGapFlag;
                        for (int i = 0; i < SimdEnvelopePyramid.L0Size; i++)
                        {
                            if (!_l0ScratchValid[i]) { gap = true; continue; }
                            short s = _format == SampleCodeFormat.Int8 ? (short)_l0ScratchI8[ch][i] : _l0ScratchI16[ch][i];
                            if (s < mn) mn = s;
                            if (s > mx) mx = s;
                            if (railStatsAvailable && s == lowRailCode) railLow++;
                            else if (railStatsAvailable && s == highRailCode) railHigh++;
                            long lv = s;
                            sm += lv;
                            sq += (ulong)(lv * lv);
                            valid++;
                        }
                        _pyramids[ch].IngestPartialL0IntegerBucket(bIdx,
                            valid > 0 ? mn : (short)0, valid > 0 ? mx : (short)0,
                            sm, sq, valid, gap, railStatsAvailable, railLow, railHigh);
                    }
                }
            }

            _openL0BucketIndex = -1L;
            Array.Clear(_l0ScratchValid, 0, SimdEnvelopePyramid.L0Size);
        }

        /// <summary>Copies the newest continuous post-gap, single-clock tail of
        /// length count calibrated via map into dst. Refuses if any wire gap,
        /// rate/calibration seam, eviction, or non-finite value intersects the span.</summary>
        public bool TryCopyLatestContinuousCalibrated(int channel, ChannelLinearMap map, double[] dst, int count)
        {
            if (channel < 0 || channel >= _channelCount || !map.IsValid || dst == null
                || count < 2 || count > dst.Length)
            {
                return false;
            }
            lock (_writeGate)
            {
                if (!_seeded || _writeFault != null || _publishedG <= _firstValidG
                    || (_publishedG - _firstValidG) < (long)count
                    || _timeAxis == null || !_timeAxis.IsSeeded)
                {
                    return false;
                }
                long endG = _publishedG;
                long startG = endG - (long)count;
                if (startG < _firstValidG) return false;
                TimeAxisBreak seg;
                if (!_timeAxis.GetSnapshot().TryGetSegmentAt(endG - 1L, out seg) || seg.StartIndex > startG)
                {
                    return false;
                }
                if (_gapLedger.GetSnapshot().IntersectsInclusive(startG, endG - 1L))
                {
                    return false;
                }
                CopyCalibratedWindowLocked(channel, startG, count, map, dst, 0);
                for (int i = 0; i < count; i++)
                {
                    if (double.IsNaN(dst[i]) || double.IsInfinity(dst[i])) return false;
                }
                return true;
            }
        }

        /// <summary>
        /// Phase 3: Copy the next contiguous post-gap calibrated segment on a
        /// single channel into caller-supplied dst (zero heap allocation), advancing
        /// cursorG across any GapLedger holes or eviction gaps honestly.
        /// The result is bounded to one sample-rate epoch and reports that
        /// epoch's rate. holeCapped is true only at a real gap. Use the
        /// overload with rateCapped when an unaligned tail must be discarded
        /// at a rate boundary. Pass cursorG &lt; 0 to anchor at FirstValidG.
        /// </summary>
        public int TryCopyNextContiguousCalibratedSegment(
            int channel,
            ref long cursorG,
            double[] dst,
            int maxCount,
            out long wireStart,
            out long gapSamplesSkipped,
            out int gapEventsSkipped,
            out bool overflowed,
            out bool holeCapped,
            out double sampleRateHz,
            out bool estimated,
            out long publishedGOut,
            out long bufferedRemaining)
        {
            bool rateCapped;
            return TryCopyNextContiguousCalibratedSegment(channel, ref cursorG, dst, maxCount,
                out wireStart, out gapSamplesSkipped, out gapEventsSkipped, out overflowed,
                out holeCapped, out rateCapped, out sampleRateHz, out estimated, out publishedGOut, out bufferedRemaining);
        }

        /// <summary>Like the compatibility overload, also reports whether the
        /// returned segment ends at a known sample-rate change. Rate and gap
        /// boundaries can coincide. This flag does not imply missing samples.</summary>
        public int TryCopyNextContiguousCalibratedSegment(
            int channel, ref long cursorG, double[] dst, int maxCount,
            out long wireStart, out long gapSamplesSkipped, out int gapEventsSkipped,
            out bool overflowed, out bool holeCapped, out bool rateCapped, out double sampleRateHz,
            out bool estimated, out long publishedGOut, out long bufferedRemaining)
        {
            wireStart = 0L;
            gapSamplesSkipped = 0L;
            gapEventsSkipped = 0;
            overflowed = false;
            holeCapped = false;
            rateCapped = false;
            sampleRateHz = 0.0;
            estimated = false;
            publishedGOut = 0L;
            bufferedRemaining = 0L;
            if (channel < 0 || channel >= _channelCount || dst == null || maxCount <= 0) return 0;
            if (maxCount > dst.Length) maxCount = dst.Length;

            lock (_writeGate)
            {
                if (!_seeded || _writeFault != null || _publishedG <= _firstValidG)
                    return 0;

                long retainedFirst = _firstValidG;
                long oldest = _publishedG - _retentionCapacitySamples;
                if (oldest > retainedFirst) retainedFirst = oldest;

                publishedGOut = _publishedG;
                sampleRateHz = _sampleRateHz;
                estimated = _sampleIndexEstimated;

                if (cursorG < 0L)
                {
                    if (_initialFirstG >= 0L && _evictedThroughG > _initialFirstG && retainedFirst > _initialFirstG)
                    {
                        overflowed = true;
                        gapSamplesSkipped += retainedFirst - _initialFirstG;
                    }
                    cursorG = retainedFirst;
                }
                else if (cursorG < retainedFirst)
                {
                    overflowed = true;
                    gapSamplesSkipped += retainedFirst - cursorG;
                    cursorG = retainedFirst;
                }

                GapLedgerSnapshot gaps = _gapLedger.GetSnapshot();
                int gi = gaps.FirstEndingAfter(cursorG);
                while (gi < gaps.Count && gaps[gi].StartG <= cursorG)
                {
                    long gapEnd = gaps[gi].EndG;
                    if (gapEnd > _publishedG) gapEnd = _publishedG;
                    if (gapEnd <= cursorG)
                    {
                        bufferedRemaining = Math.Max(0L, _publishedG - cursorG);
                        return 0;
                    }
                    gapSamplesSkipped += gapEnd - cursorG;
                    gapEventsSkipped++;
                    cursorG = gapEnd;
                    gi++;
                }

                if (cursorG >= _publishedG)
                {
                    bufferedRemaining = 0L;
                    return 0;
                }

                long segEnd = _publishedG;
                if (gi < gaps.Count && gaps[gi].StartG < segEnd)
                {
                    segEnd = gaps[gi].StartG;
                }

                TimeAxisBreak rateSegment;
                long nextRateBreak;
                if (!_timeAxis.GetSnapshot().TryGetSegmentSpanAt(cursorG, out rateSegment, out nextRateBreak))
                {
                    sampleRateHz = 0.0;
                    bufferedRemaining = Math.Max(0L, _publishedG - cursorG);
                    return 0;
                }
                if (nextRateBreak < segEnd) segEnd = nextRateBreak;
                sampleRateHz = 1.0 / rateSegment.SecondsPerSample;
                long avail = segEnd - cursorG;
                if (avail <= 0L)
                {
                    bufferedRemaining = Math.Max(0L, _publishedG - cursorG);
                    return 0;
                }

                int take = avail > maxCount ? maxCount : (int)avail;
                wireStart = cursorG;
                CopyCalibratedWindowLocked(channel, cursorG, take, _hardwareMaps[channel], dst, 0);
                cursorG += take;
                if (gi < gaps.Count && gaps[gi].StartG == cursorG)
                    holeCapped = true;
                rateCapped = nextRateBreak != long.MaxValue && nextRateBreak == cursorG;
                bufferedRemaining = Math.Max(0L, _publishedG - cursorG);
                return take;
            }
        }

        /// <summary>
        /// Copy one bounded, gap-free, single-rate capture window for all planes
        /// under the writer lock, using the store's matching hardware maps.
        /// This does not claim a physically verified wire index. On any status
        /// other than Success, caller-owned output buffers are unspecified.
        /// A snapshot is not pinned across subsequent calls.
        /// </summary>
        public PlanarCaptureWindowStatus TryCopyPlanarCaptureWindow(long startG, int count,
            double[][] dstByPlane, out double sampleRateHz, out bool estimated)
        {
            sampleRateHz = 0.0;
            estimated = false;
            if (count < 1 || count > MaxSynchronizedDisplayPoints || startG < 0 || startG > long.MaxValue - count)
                throw new ArgumentOutOfRangeException("count", "Capture range must fit a bounded nonnegative index window.");
            if (dstByPlane == null || dstByPlane.Length < _channelCount)
                throw new ArgumentException("A buffer is required for every plane.", "dstByPlane");
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (dstByPlane[ch] == null || dstByPlane[ch].Length < count)
                    throw new ArgumentException("Each plane buffer must fit the capture window.", "dstByPlane");
                for (int prior = 0; prior < ch; prior++)
                    if (object.ReferenceEquals(dstByPlane[ch], dstByPlane[prior]))
                        throw new ArgumentException("Capture plane buffers must be distinct.", "dstByPlane");
            }

            lock (_writeGate)
            {
                if (_writeFault != null) return PlanarCaptureWindowStatus.StoreFaulted;
                if (!_seeded) return PlanarCaptureWindowStatus.WaitingForData;
                long retainedFirst = Math.Max(_firstValidG, _publishedG - _retentionCapacitySamples);
                if (startG < retainedFirst) return PlanarCaptureWindowStatus.Evicted;
                long endG = startG + count;
                if (endG > _publishedG) return PlanarCaptureWindowStatus.WaitingForData;
                if (_gapLedger.GetSnapshot().IntersectsInclusive(startG, endG - 1L))
                    return PlanarCaptureWindowStatus.Gap;
                TimeAxisBreak segment;
                if (!_timeAxis.GetSnapshot().TryGetSegmentAt(endG - 1L, out segment)
                    || segment.StartIndex > startG)
                    return PlanarCaptureWindowStatus.RateBoundary;
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    if (!_hardwareMaps[ch].IsValid) return PlanarCaptureWindowStatus.InvalidData;
                    CopyCalibratedWindowLocked(ch, startG, count, _hardwareMaps[ch], dstByPlane[ch], 0);
                    for (int i = 0; i < count; i++)
                        if (double.IsNaN(dstByPlane[ch][i]) || double.IsInfinity(dstByPlane[ch][i]))
                            return PlanarCaptureWindowStatus.InvalidData;
                }
                sampleRateHz = 1.0 / segment.SecondsPerSample;
                estimated = _sampleIndexEstimated;
                return PlanarCaptureWindowStatus.Success;
            }
        }

        /// <summary>
        /// Copy a gap-free, single-rate capture window against one frozen store
        /// boundary, in bounded pieces so an arbitrarily large window does not
        /// hold the writer lock for its entire copy. Caller owns and budgets all
        /// output arrays. On any result other than Success all outputs (including
        /// rate and estimated) are unspecified except that rate is zero and
        /// estimated is false. The store does not pin pages; generation, fault
        /// and retention are rechecked under the lock for every piece and once
        /// after the last piece. A successful check is not a physical wire-index
        /// certificate and cannot exclude faults after the final check.
        /// </summary>
        public PlanarCaptureWindowStatus TryCopyPlanarCaptureWindowChunked(long startG, int count,
            double[][] dstByPlane, int chunkSamples, out double sampleRateHz, out bool estimated)
        {
            sampleRateHz = 0.0;
            estimated = false;
            if (count < 1 || startG < 0 || startG > long.MaxValue - count
                || (long)count > _retentionCapacitySamples)
                throw new ArgumentOutOfRangeException("count", "Capture range must fit the retained store.");
            if (chunkSamples < 1 || chunkSamples > MaxSynchronizedDisplayPoints)
                throw new ArgumentOutOfRangeException("chunkSamples");
            if (dstByPlane == null || dstByPlane.Length < _channelCount)
                throw new ArgumentException("A buffer is required for every plane.", "dstByPlane");
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (dstByPlane[ch] == null || dstByPlane[ch].Length < count)
                    throw new ArgumentException("Each plane buffer must fit the capture window.", "dstByPlane");
                for (int prior = 0; prior < ch; prior++)
                    if (object.ReferenceEquals(dstByPlane[ch], dstByPlane[prior]))
                        throw new ArgumentException("Capture plane buffers must be distinct.", "dstByPlane");
            }

            long endG = startG + count;
            PlanarStoreSnapshot boundary;
            lock (_writeGate)
            {
                if (_writeFault != null) return PlanarCaptureWindowStatus.StoreFaulted;
                boundary = CaptureSnapshot();
                if (!boundary.IsSeeded) return PlanarCaptureWindowStatus.WaitingForData;
                if (startG < boundary.FirstValidG) return PlanarCaptureWindowStatus.Evicted;
                if (endG > boundary.PublishedG) return PlanarCaptureWindowStatus.WaitingForData;
            }
            if (boundary.Gaps.IntersectsInclusive(startG, endG - 1L))
                return PlanarCaptureWindowStatus.Gap;
            TimeAxisBreak segment;
            if (!boundary.TimeAxis.TryGetSegmentAt(endG - 1L, out segment) || segment.StartIndex > startG)
                return PlanarCaptureWindowStatus.RateBoundary;

            for (int offset = 0; offset < count; )
            {
                int take = Math.Min(chunkSamples, count - offset);
                lock (_writeGate)
                {
                    if (_writeFault != null) return PlanarCaptureWindowStatus.StoreFaulted;
                    if (_generation != boundary.Generation) return PlanarCaptureWindowStatus.GenerationChanged;
                    if (!_seeded || startG < _firstValidG || endG > _publishedG)
                        return PlanarCaptureWindowStatus.Evicted;
                    for (int ch = 0; ch < _channelCount; ch++)
                    {
                        if (!_hardwareMaps[ch].IsValid
                            || CopyCalibratedWindowLocked(ch, startG + offset, take, _hardwareMaps[ch],
                                dstByPlane[ch], offset) != take)
                            return PlanarCaptureWindowStatus.InvalidData;
                    }
                }
                offset += take;
                Action<int> injection = TestAfterCaptureCopyChunk;
                if (injection != null) injection(offset);
            }
            lock (_writeGate)
            {
                if (_writeFault != null) return PlanarCaptureWindowStatus.StoreFaulted;
                if (_generation != boundary.Generation) return PlanarCaptureWindowStatus.GenerationChanged;
                if (!_seeded || startG < _firstValidG || endG > _publishedG)
                    return PlanarCaptureWindowStatus.Evicted;
                sampleRateHz = 1.0 / segment.SecondsPerSample;
                estimated = boundary.SampleIndexEstimated || _sampleIndexEstimated;
                return PlanarCaptureWindowStatus.Success;
            }
        }

        /// <summary>
        /// Phase 3: Copy the next contiguous post-gap calibrated segment for ALL
        /// planes simultaneously from one shared cursorG under a single store lock.
        /// Every returned segment is limited to one sample-rate epoch and its
        /// rate is reported from that epoch. holeCapped marks an actual gap
        /// immediately after the returned segment, not a later gap beyond it.
        /// Output arrays must be distinct. Guarantees 0-sample cross-channel skew.
        /// </summary>
        public int TryCopySynchronizedContiguousSegment(
            ref long cursorG,
            double[][] dstByPlane,
            int maxCount,
            out long wireStart,
            out long gapSamplesSkipped,
            out int gapEventsSkipped,
            out bool overflowed,
            out bool holeCapped,
            out double sampleRateHz,
            out bool estimated,
            out long publishedGOut)
        {
            return CopySynchronizedContiguousSegment(ref cursorG, dstByPlane, maxCount, false,
                out wireStart, out gapSamplesSkipped, out gapEventsSkipped, out overflowed,
                out holeCapped, out sampleRateHz, out estimated, out publishedGOut);
        }

        // Plan a bounded length under the writer gate, allocate outside it,
        // then redo the entire segment decision and copy under the gate. The
        // second pass owns the returned metadata and cursor: intervening
        // eviction, gap or rate changes can shorten or redirect the copy.
        // A dry plan returns immediately; an append just afterwards is visible
        // to the next read. This does not pin pages or make source updates atomic.
        internal int CopySynchronizedContiguousSegmentOwned(
            ref long cursorG, int maxCount, out double[][] dstByPlane,
            out long wireStart, out long gapSamplesSkipped, out int gapEventsSkipped,
            out bool overflowed, out bool holeCapped, out double sampleRateHz,
            out bool estimated, out long publishedGOut)
        {
            return CopySynchronizedContiguousSegmentOwned(ref cursorG, maxCount, out dstByPlane,
                out wireStart, out gapSamplesSkipped, out gapEventsSkipped, out overflowed,
                out holeCapped, out sampleRateHz, out estimated, out publishedGOut, TestAfterOwnedReadPlan);
        }

        // Deterministic test seam: invoked after planning and outside the gate.
        internal int CopySynchronizedContiguousSegmentOwned(
            ref long cursorG, int maxCount, out double[][] dstByPlane,
            out long wireStart, out long gapSamplesSkipped, out int gapEventsSkipped,
            out bool overflowed, out bool holeCapped, out double sampleRateHz,
            out bool estimated, out long publishedGOut, Action afterPlan)
        {
            if (maxCount < 1 || maxCount > MaxSynchronizedDisplayPoints)
                throw new ArgumentOutOfRangeException("maxCount");
            dstByPlane = new double[_channelCount][];
            for (int ch = 0; ch < _channelCount; ch++) dstByPlane[ch] = Array.Empty<double>();
            long plannedCursor = cursorG;
            int planned = CopySynchronizedContiguousSegment(ref plannedCursor, null, maxCount, true,
                out wireStart, out gapSamplesSkipped, out gapEventsSkipped, out overflowed,
                out holeCapped, out sampleRateHz, out estimated, out publishedGOut);
            if (afterPlan != null) afterPlan();
            if (planned == 0) { cursorG = plannedCursor; return 0; }
            for (int ch = 0; ch < _channelCount; ch++) dstByPlane[ch] = new double[planned];
            int copied = CopySynchronizedContiguousSegment(ref cursorG, dstByPlane, planned, false,
                out wireStart, out gapSamplesSkipped, out gapEventsSkipped, out overflowed,
                out holeCapped, out sampleRateHz, out estimated, out publishedGOut);
            if (copied != planned)
                for (int ch = 0; ch < _channelCount; ch++) Array.Resize(ref dstByPlane[ch], copied);
            return copied;
        }

        private int CopySynchronizedContiguousSegment(
            ref long cursorG, double[][] dstByPlane, int maxCount, bool planOnly,
            out long wireStart, out long gapSamplesSkipped, out int gapEventsSkipped,
            out bool overflowed, out bool holeCapped, out double sampleRateHz,
            out bool estimated, out long publishedGOut)
        {
            wireStart = 0L;
            gapSamplesSkipped = 0L;
            gapEventsSkipped = 0;
            overflowed = false;
            holeCapped = false;
            sampleRateHz = 0.0;
            estimated = false;
            publishedGOut = 0L;
            if (maxCount <= 0) return 0;
            if (!planOnly)
            {
                if (dstByPlane == null || dstByPlane.Length < _channelCount) return 0;
                for (int ch = 0; ch < _channelCount; ch++)
                {
                    if (dstByPlane[ch] == null || dstByPlane[ch].Length < maxCount) return 0;
                    for (int prev = 0; prev < ch; prev++)
                        if (object.ReferenceEquals(dstByPlane[ch], dstByPlane[prev])) return 0;
                }
            }

            lock (_writeGate)
            {
                if (!_seeded || _writeFault != null || _publishedG <= _firstValidG)
                    return 0;

                long retainedFirst = _firstValidG;
                long oldest = _publishedG - _retentionCapacitySamples;
                if (oldest > retainedFirst) retainedFirst = oldest;

                publishedGOut = _publishedG;
                estimated = _sampleIndexEstimated;

                if (cursorG < 0L)
                {
                    if (_initialFirstG >= 0L && _evictedThroughG > _initialFirstG && retainedFirst > _initialFirstG)
                    {
                        overflowed = true;
                        gapSamplesSkipped += retainedFirst - _initialFirstG;
                    }
                    cursorG = retainedFirst;
                }
                else if (cursorG < retainedFirst)
                {
                    overflowed = true;
                    gapSamplesSkipped += retainedFirst - cursorG;
                    cursorG = retainedFirst;
                }

                GapLedgerSnapshot gaps = _gapLedger.GetSnapshot();
                int gi = gaps.FirstEndingAfter(cursorG);
                while (gi < gaps.Count && gaps[gi].StartG <= cursorG)
                {
                    long gapEnd = gaps[gi].EndG;
                    if (gapEnd > _publishedG) gapEnd = _publishedG;
                    if (gapEnd <= cursorG) return 0;
                    gapSamplesSkipped += gapEnd - cursorG;
                    gapEventsSkipped++;
                    cursorG = gapEnd;
                    gi++;
                }

                if (cursorG >= _publishedG) return 0;

                long segEnd = _publishedG;
                if (gi < gaps.Count && gaps[gi].StartG < segEnd)
                    segEnd = gaps[gi].StartG;
                TimeAxisBreak segment;
                long nextRateBreak;
                if (!_timeAxis.GetSnapshot().TryGetSegmentSpanAt(cursorG, out segment, out nextRateBreak))
                    return 0;
                if (nextRateBreak < segEnd) segEnd = nextRateBreak;
                sampleRateHz = 1.0 / segment.SecondsPerSample;

                long avail = segEnd - cursorG;
                if (avail <= 0L) return 0;

                int take = avail > maxCount ? maxCount : (int)avail;
                wireStart = cursorG;
                if (!planOnly)
                    for (int ch = 0; ch < _channelCount; ch++)
                        CopyCalibratedWindowLocked(ch, cursorG, take, _hardwareMaps[ch], dstByPlane[ch], 0);
                cursorG += take;
                if (gi < gaps.Count && gaps[gi].StartG == cursorG)
                    holeCapped = true;
                return take;
            }
        }

        /// <summary>
        /// Phase 3 fast-path edge trigger scan directly over retained planar pages
        /// without per-chunk double[] allocation. Supports DC-coupled rising/falling/both
        /// edge triggers with optional hysteresis on Int8/Int16/Float64 planes.
        /// Returns 1 when triggered and all plane windows [trigG-pre, trigG+post) are copied,
        /// 0 when no crossing found yet (advancing searchG), or -1 if waiting for post samples.
        /// </summary>
        public int TryScanEdgeTriggerWindow(
            int triggerPlane,
            ref long searchG,
            ChannelLinearMap triggerMap,
            double levelEng,
            double hysteresisEng,
            int edgeMode, // 0=Rising, 1=Falling, 2=Both
            int preSamples,
            int postSamples,
            int maxScanSamples,
            ChannelLinearMap[] outputMaps,
            double[][] outWindows,
            out long triggerG,
            out double sampleRateHz,
            out bool estimated,
            out bool overflowed,
            bool useCurrentHardwareMap = false)
        {
            triggerG = -1L;
            sampleRateHz = 0.0;
            estimated = false;
            overflowed = false;
            if (triggerPlane < 0 || triggerPlane >= _channelCount)
                return 0;
            long totalWinLong = (long)preSamples + postSamples;
            if (totalWinLong < 2 || totalWinLong > int.MaxValue || postSamples < 1 || preSamples < 0 || maxScanSamples < 2)
                return 0;
            int totalWin = (int)totalWinLong;
            if (outWindows == null || outWindows.Length < _channelCount || outputMaps == null || outputMaps.Length < _channelCount)
                return 0;
            for (int ch = 0; ch < _channelCount; ch++)
            {
                if (outWindows[ch] == null || outWindows[ch].Length < totalWin) return 0;
            }

            double hyst = hysteresisEng > 0.0 ? hysteresisEng : 0.0;
            double loLevel = levelEng - hyst;
            double hiLevel = levelEng + hyst;

            lock (_writeGate)
            {
                if (!_seeded || _writeFault != null || _publishedG <= _firstValidG)
                    return 0;
                // Resolve the map under the same lock as the retained data.
                // A pre-START map can be an identity placeholder; calibration
                // changes retire the old data prefix under this same lock.
                if (useCurrentHardwareMap) triggerMap = _hardwareMaps[triggerPlane];
                if (!triggerMap.IsValid || triggerMap.IsGnd) return 0;

                long retainedFirst = _firstValidG;
                long oldest = _publishedG - _retentionCapacitySamples;
                if (oldest > retainedFirst) retainedFirst = oldest;

                sampleRateHz = _sampleRateHz;
                estimated = _sampleIndexEstimated;

                if (searchG < 0L && _initialFirstG >= 0L && _evictedThroughG > _initialFirstG
                    && retainedFirst > _initialFirstG) overflowed = true;
                // A device index can be close to Int64.MaxValue. Do not wrap
                // the pre-window into a negative search cursor.
                if (retainedFirst > long.MaxValue - preSamples) return -1;
                long minStart = retainedFirst + preSamples;
                if (searchG < 0L)
                {
                    // The caller has never scanned; overflow was checked above.
                    searchG = minStart;
                }
                else if (searchG < minStart)
                {
                    if (searchG < retainedFirst) overflowed = true;
                    searchG = minStart;
                }

                long maxTrig = _publishedG - postSamples;
                if (maxTrig < searchG) return -1;

                long limit = maxTrig + 1L; // postSamples >= 1, so this is representable
                long scanEnd = searchG + Math.Min((long)maxScanSamples, limit - searchG);

                GapLedgerSnapshot gaps = _gapLedger.GetSnapshot();
                SharedTimeAxisSnapshot timeAxis = _timeAxis.GetSnapshot();
                long g = searchG;
                bool hasPrev = false;
                double prevVal = 0.0;
                bool armedRising = false;
                bool armedFalling = false;

                if (g - 1L >= retainedFirst && !gaps.IntersectsInclusive(g - 1L, g - 1L))
                {
                    if (TryReadRawSampleLocked(triggerPlane, g - 1L, out double prevRaw))
                    {
                        prevVal = triggerMap.MapValue(prevRaw);
                        if (!double.IsNaN(prevVal) && !double.IsInfinity(prevVal))
                        {
                            hasPrev = true;
                            armedRising = prevVal <= loLevel;
                            armedFalling = prevVal >= hiLevel;
                        }
                    }
                }

                while (g < scanEnd)
                {
                    int gi = gaps.FirstEndingAfter(g);
                    if (gi < gaps.Count && gaps[gi].StartG <= g)
                    {
                        long gapEnd = gaps[gi].EndG;
                        long jump = gapEnd > long.MaxValue - preSamples ? long.MaxValue : gapEnd + preSamples;
                        if (jump <= g) jump = g + 1L;
                        g = jump;
                        hasPrev = false;
                        armedRising = armedFalling = false;
                        continue;
                    }

                    long pageIdx = g >> PageShift;
                    int slot = (int)(pageIdx & _pageRingMask);
                    int offset = (int)(g & PageMask);
                    long chunkEnd = g + Math.Min(scanEnd - g, (long)(PageSamples - offset));
                    if (gi < gaps.Count && gaps[gi].StartG < chunkEnd) chunkEnd = gaps[gi].StartG;

                    if (Volatile.Read(ref _pageTags[slot]) != pageIdx || chunkEnd <= g)
                    {
                        g = Math.Max(g + 1L, chunkEnd);
                        hasPrev = false;
                        armedRising = armedFalling = false;
                        continue;
                    }

                    int chunk = (int)(chunkEnd - g);
                    sbyte[] p8 = _format == SampleCodeFormat.Int8 ? _i8Pages[triggerPlane][slot] : null;
                    short[] p16 = _format == SampleCodeFormat.Int16 ? _i16Pages[triggerPlane][slot] : null;
                    double[] p64 = _format == SampleCodeFormat.Float64 ? _f64Pages[triggerPlane][slot] : null;

                    for (int i = 0; i < chunk; i++, g++)
                    {
                        double raw = p8 != null ? (double)p8[offset + i]
                            : p16 != null ? (double)p16[offset + i]
                            : p64[offset + i];
                        double val = _format == SampleCodeFormat.Float64 && (double.IsNaN(raw) || double.IsInfinity(raw))
                            ? double.NaN : triggerMap.MapValue(raw);
                        if (double.IsNaN(val) || double.IsInfinity(val))
                        {
                            hasPrev = false;
                            armedRising = armedFalling = false;
                            continue;
                        }

                        bool hit = false;
                        if (hasPrev)
                        {
                            if (edgeMode == 0 || edgeMode == 2)
                            {
                                if (hyst <= 0.0)
                                {
                                    if (prevVal < levelEng && val >= levelEng) hit = true;
                                }
                                else
                                {
                                    if (prevVal <= loLevel) armedRising = true;
                                    if (armedRising && val >= hiLevel) { hit = true; armedRising = false; }
                                }
                            }
                            if (!hit && (edgeMode == 1 || edgeMode == 2))
                            {
                                if (hyst <= 0.0)
                                {
                                    if (prevVal > levelEng && val <= levelEng) hit = true;
                                }
                                else
                                {
                                    if (prevVal >= hiLevel) armedFalling = true;
                                    if (armedFalling && val <= loLevel) { hit = true; armedFalling = false; }
                                }
                            }
                        }
                        else
                        {
                            armedRising = val <= loLevel;
                            armedFalling = val >= hiLevel;
                        }

                        if (hit)
                        {
                            long winStart = g - preSamples;
                            long winEndInc = g + postSamples - 1L;
                            TimeAxisBreak segment;
                            // The crossing needs g-1 as well as the requested
                            // window. Neither may straddle a sample-rate break.
                            long requiredStart = Math.Min(winStart, g - 1L);
                            if (winStart >= retainedFirst && winEndInc < _publishedG
                                && !gaps.IntersectsInclusive(winStart, winEndInc)
                                && timeAxis.TryGetSegmentAt(winEndInc, out segment)
                                && segment.StartIndex <= requiredStart)
                            {
                                sampleRateHz = 1.0 / segment.SecondsPerSample;
                                for (int ch = 0; ch < _channelCount; ch++)
                                {
                                    ChannelLinearMap m = outputMaps[ch].IsValid ? outputMaps[ch] : _hardwareMaps[ch];
                                    CopyCalibratedWindowLocked(ch, winStart, totalWin, m, outWindows[ch], 0);
                                }
                                triggerG = g;
                                searchG = g + 1L;
                                return 1;
                            }
                        }

                        prevVal = val;
                        hasPrev = true;
                    }
                }

                searchG = g;
                return 0;
            }
        }

        /// <summary>M6: Audit per-level pyramid completeness across all retained
        /// aligned buckets in [FirstValidG, PublishedG) and verify every recorded
        /// GapLedger interval flagged any materialized covering pyramid buckets.
        /// Pass maxChecksPerLevel = 0 for an exhaustive check at Stop/tests, or
        /// e.g. 256 for bounded live polling.</summary>
        public PyramidCompletenessReport AuditPyramidCompleteness(int maxChecksPerLevel = 0)
        {
            var levels = new PyramidLevelHealth[SimdEnvelopePyramid.LevelCount];
            long firstValid, published, gapMissing;
            bool seeded;
            bool faulted;
            int completeLevels = 0;
            long totalMissing = 0L;
            long totalGapMismatch = 0L;

            lock (_writeGate)
            {
                seeded = _seeded;
                faulted = _writeFault != null;
                firstValid = _firstValidG;
                published = _publishedG;
                GapLedgerSnapshot gaps = _gapLedger.GetSnapshot();
                gapMissing = gaps.TotalMissingSamples;

                for (int lv = 0; lv < SimdEnvelopePyramid.LevelCount; lv++)
                {
                    int shift = _pyramids[0].LevelShift(lv);
                    long stride = 1L << shift;
                    int cap = _pyramids[0].LevelCapacity(lv);
                    long expectedPerChannel = 0L;
                    long present = 0L;
                    long missing = 0L;
                    long gapFlagged = 0L;
                    long gapMismatch = 0L;

                    if (seeded && !faulted && published > firstValid)
                    {
                        long firstFull = (firstValid + stride - 1L) >> shift;
                        long endFull = published >> shift;
                        long checkStart = Math.Max(firstFull, endFull - cap);
                        if (endFull > checkStart)
                        {
                            long fullSpan = endFull - checkStart;
                            long step = (maxChecksPerLevel > 0 && fullSpan > maxChecksPerLevel)
                                ? Math.Max(1L, fullSpan / maxChecksPerLevel)
                                : 1L;
                            for (long b = checkStart; b < endFull; b += step)
                            {
                                expectedPerChannel++;
                                long bStart = b << shift;
                                long bEnd = bStart + stride - 1L;
                                bool ledgerGap = gaps.IntersectsInclusive(bStart, bEnd);
                                for (int ch = 0; ch < _channelCount; ch++)
                                {
                                    PyramidAggregate agg;
                                    if (!_pyramids[ch].TryReadBucket(lv, b, out agg))
                                    {
                                        if (!ledgerGap)
                                        {
                                            missing++;
                                        }
                                    }
                                    else
                                    {
                                        present++;
                                        if (agg.HasGap) gapFlagged++;
                                        if (ledgerGap && !agg.HasGap) gapMismatch++;
                                    }
                                }
                            }
                        }
                    }

                    bool levelOk = seeded && !faulted && missing == 0L && gapMismatch == 0L;
                    if (levelOk) completeLevels++;
                    totalMissing += missing;
                    totalGapMismatch += gapMismatch;
                    levels[lv] = new PyramidLevelHealth(lv, stride, cap, expectedPerChannel * _channelCount,
                        present, missing, gapFlagged, gapMismatch);
                }
            }

            return new PyramidCompletenessReport(
                _channelCount, firstValid, published, gapMissing, seeded, faulted,
                completeLevels, totalMissing, totalGapMismatch, levels);
        }

        private static int NextPowerOfTwoClamped(long value, int minPow2, int maxPow2)
        {
            long p = minPow2;
            while (p < value && p < maxPow2)
            {
                p <<= 1;
            }
            return (int)p;
        }
    }

    public struct PyramidLevelHealth
    {
        public readonly int Level;
        public readonly long StrideSamples;
        public readonly int CapacityBuckets;
        public readonly long CheckedBuckets;
        public readonly long PresentBuckets;
        public readonly long MissingBuckets;
        public readonly long GapFlaggedBuckets;
        public readonly long GapMismatchBuckets;

        public PyramidLevelHealth(int level, long strideSamples, int capacityBuckets,
            long checkedBuckets, long presentBuckets, long missingBuckets,
            long gapFlaggedBuckets, long gapMismatchBuckets)
        {
            Level = level;
            StrideSamples = strideSamples;
            CapacityBuckets = capacityBuckets;
            CheckedBuckets = checkedBuckets;
            PresentBuckets = presentBuckets;
            MissingBuckets = missingBuckets;
            GapFlaggedBuckets = gapFlaggedBuckets;
            GapMismatchBuckets = gapMismatchBuckets;
        }

        public bool IsComplete
        {
            get { return MissingBuckets == 0L && GapMismatchBuckets == 0L; }
        }
    }

    public sealed class PyramidCompletenessReport
    {
        public int ChannelCount { get; private set; }
        public long FirstValidG { get; private set; }
        public long PublishedG { get; private set; }
        public long GapMissingSamples { get; private set; }
        public bool Seeded { get; private set; }
        public bool Faulted { get; private set; }
        public int CompleteLevelsCount { get; private set; }
        public long TotalMissingBuckets { get; private set; }
        public long TotalGapMismatchBuckets { get; private set; }
        public PyramidLevelHealth[] Levels { get; private set; }

        public bool IsComplete
        {
            get { return Seeded && !Faulted && TotalMissingBuckets == 0L && TotalGapMismatchBuckets == 0L; }
        }

        public PyramidCompletenessReport(int channelCount, long firstValidG, long publishedG,
            long gapMissingSamples, bool seeded, bool faulted, int completeLevelsCount,
            long totalMissingBuckets, long totalGapMismatchBuckets, PyramidLevelHealth[] levels)
        {
            ChannelCount = channelCount;
            FirstValidG = firstValidG;
            PublishedG = publishedG;
            GapMissingSamples = gapMissingSamples;
            Seeded = seeded;
            Faulted = faulted;
            CompleteLevelsCount = completeLevelsCount;
            TotalMissingBuckets = totalMissingBuckets;
            TotalGapMismatchBuckets = totalGapMismatchBuckets;
            Levels = levels;
        }

        public string FormatSummary()
        {
            if (!Seeded) return "L0..L" + (SimdEnvelopePyramid.LevelCount - 1) + "=unseeded";
            if (Faulted) return "L0..L" + (SimdEnvelopePyramid.LevelCount - 1) + "=faulted";
            if (IsComplete)
            {
                return "L0..L" + (SimdEnvelopePyramid.LevelCount - 1) + "="
                    + CompleteLevelsCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "/" + SimdEnvelopePyramid.LevelCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " ok (retained=" + (PublishedG - FirstValidG).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ", gapMissing=" + GapMissingSamples.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
            }
            var sb = new System.Text.StringBuilder();
            sb.Append("L0..L").Append(SimdEnvelopePyramid.LevelCount - 1).Append("=")
              .Append(CompleteLevelsCount).Append("/").Append(SimdEnvelopePyramid.LevelCount)
              .Append(" incomplete (");
            bool first = true;
            for (int i = 0; Levels != null && i < Levels.Length; i++)
            {
                if (Levels[i].IsComplete) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append('L').Append(Levels[i].Level)
                  .Append(":m=").Append(Levels[i].MissingBuckets)
                  .Append(",g=").Append(Levels[i].GapMismatchBuckets);
            }
            sb.Append(")");
            return sb.ToString();
        }
    }
}
