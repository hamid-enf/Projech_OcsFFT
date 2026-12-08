using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Tracks vertical front-end conditioning (DC/AC/GND coupling, Probe, Scale, Offset, Invert,
    /// and 20 MHz BW-Limit warm-up filtering) on top of PlanarAcquisitionStore without per-sample
    /// O(N) drain loops at multi-hundred-MS/s and GS/s sample rates.
    /// </summary>
    public sealed class PlanarConditioningTracker
    {
        public const int BwLimitWarmupSamples = 128;
        // Bound temporary memory; if this is insufficient for the requested
        // rate, callers receive an explicit unavailable verdict.
        public const int MaxBwLimitWarmupSamples = 1048576;
        private const double BlockAcThresholdRateHz = 64000.0;

        private readonly object _stateGate = new object();
        private double _dcBaselinePreInvert;
        private bool _baselineInitialized;
        private long _lastProcessedG = -1L;
        private bool _hasFrontEndIdentity;
        private ScopeChannel _frontEndChannel;
        private double _frontEndProbe, _frontEndScale, _frontEndOffset;
        private ChannelCoupling _lastCoupling = ChannelCoupling.DC;
        private PlanarAcquisitionStore _identityStore;
        private long _identityGeneration;
        private int _identityPlane = -1;
        private long _identityCalibration;
        // Deterministic in-assembly test seam; never set in production.
        internal Action TestBeforeConditioningValidation;

        [ThreadStatic]
        private static double[] _bwScratch;
        [ThreadStatic]
        private static bool _bwScratchInUse;
        [ThreadStatic]
        private static double[] _lowRateBaselineScratch;
        [ThreadStatic]
        private static bool _lowRateScratchInUse;

        public double DcBaselinePreInvert
        {
            get { lock (_stateGate) return _dcBaselinePreInvert; }
        }

        public void Reset()
        {
            lock (_stateGate) ResetState();
        }

        private void ResetState()
        {
            _dcBaselinePreInvert = 0.0;
            _baselineInitialized = false;
            _lastProcessedG = -1L;
            _hasFrontEndIdentity = false;
            _frontEndChannel = null;
            _frontEndProbe = _frontEndScale = _frontEndOffset = 0.0;
            _lastCoupling = ChannelCoupling.DC;
            _identityStore = null;
            _identityGeneration = 0;
            _identityPlane = -1;
            _identityCalibration = 0;
        }

        /// <summary>
        /// Advance an approximate AC baseline up to a captured publication
        /// boundary and compose the display map. The tracker serializes its
        /// own readers; reset, epoch, retention, rate or front-end changes
        /// during the calculation return an invalid map for retry. A successful
        /// check does not pin the store or freeze settings for future reads.
        /// </summary>
        public ChannelLinearMap UpdateAndGetDisplayMap(
            PlanarAcquisitionStore store,
            int planeChannel,
            ScopeChannel scopeChannel)
        {
            if (store == null) throw new ArgumentNullException("store");
            lock (_stateGate)
            {
                try { return UpdateAndGetDisplayMapLocked(store, planeChannel, scopeChannel); }
                catch { ResetState(); throw; }
            }
        }

        // Use a caller's frozen end for stateful multi-plane reads. A tracker
        // that has already advanced past that end cannot rewind its baseline:
        // reset and reconstruct the bounded lookback instead. This remains an
        // approximate direct-window conditioner, not the live filter history.
        internal ChannelLinearMap UpdateAndGetDisplayMapAtBoundary(
            PlanarAcquisitionStore store, int planeChannel, ScopeChannel scopeChannel,
            PlanarStoreSnapshot boundary, long calibration, long rateTransitions,
            long endG, double sampleRateHz)
        {
            if (store == null) throw new ArgumentNullException("store");
            lock (_stateGate)
            {
                try
                {
                    ChannelLinearMap hwMap; long currentCalibration, currentRateTransitions;
                    PlanarStoreSnapshot current = store.CaptureConditioningBoundary(planeChannel, out hwMap,
                        out currentCalibration, out currentRateTransitions);
                    if (!boundary.HasSameStoreGeneration(current) || !boundary.IsSeeded
                        || endG <= boundary.FirstValidG || endG > boundary.PublishedG
                        || !(sampleRateHz > 0.0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                        || calibration != currentCalibration || rateTransitions != currentRateTransitions
                        // Identity only: eviction advancing the store's retention
                        // frontier past the snapshot's OLDEST index is routine once
                        // the ring is full (it moves ~frame-cadence * samples/frame).
                        // It must not invalidate a map whose read horizon is still
                        // fully retained. Identity checks what conditioning actually
                        // depends on: owner, generation, fault, seed, calibration,
                        // rate. The read horizon is re-validated separately (AC gap
                        // blocks re-seed on eviction; the final window is gated by
                        // IsSnapshotRangeStillRetained / IsConditioningRangeCurrent).
                        || !store.IsConditioningIdentityCurrent(boundary, calibration, rateTransitions))
                        return ChannelLinearMap.Invalid(hwMap.Unit);
                    var projected = new PlanarStoreSnapshot(boundary.Owner, boundary.Generation, true,
                        boundary.SampleIndexEstimated, boundary.FirstValidG, endG, sampleRateHz,
                        boundary.TimeAxis, boundary.Gaps);
                    if (_lastProcessedG > endG) ResetState();
                    return UpdateAndGetDisplayMapLocked(store, planeChannel, scopeChannel,
                        projected, hwMap, calibration, rateTransitions);
                }
                catch { ResetState(); throw; }
            }
        }

        private ChannelLinearMap UpdateAndGetDisplayMapLocked(
            PlanarAcquisitionStore store, int planeChannel, ScopeChannel scopeChannel)
        {
            ChannelLinearMap hwMap; long calibration, rateTransitions;
            PlanarStoreSnapshot boundary = store.CaptureConditioningBoundary(planeChannel, out hwMap,
                out calibration, out rateTransitions);
            return UpdateAndGetDisplayMapLocked(store, planeChannel, scopeChannel,
                boundary, hwMap, calibration, rateTransitions);
        }

        private ChannelLinearMap UpdateAndGetDisplayMapLocked(
            PlanarAcquisitionStore store, int planeChannel, ScopeChannel scopeChannel,
            PlanarStoreSnapshot boundary, ChannelLinearMap hwMap, long calibration, long rateTransitions)
        {
            if (!object.ReferenceEquals(_identityStore, store) || _identityGeneration != boundary.Generation
                || _identityPlane != planeChannel || _identityCalibration != calibration)
            {
                ResetState();
                _identityStore = store;
                _identityGeneration = boundary.Generation;
                _identityPlane = planeChannel;
                _identityCalibration = calibration;
            }
            long revision = scopeChannel == null ? 0 : scopeChannel.BeginFrontEndObservation();
            ChannelLinearMap result;
            if (scopeChannel == null)
            {
                // A later non-null channel must not inherit this channel's
                // prior baseline, even if the store and plane are unchanged.
                _hasFrontEndIdentity = false;
                _frontEndChannel = null;
                _baselineInitialized = false;
                _dcBaselinePreInvert = 0.0;
                _lastProcessedG = -1L;
                result = hwMap;
            }
            else
            {
                double probe = scopeChannel.Probe;
                double extScale = scopeChannel.Scale;
                double extOffset = scopeChannel.Offset;
                ChannelCoupling coupling = scopeChannel.Coupling;
                bool invert = scopeChannel.Invert;
                // The direct baseline is expressed after this affine front
                // end, before invert/BW. Rebuild its bounded lookback when
                // that interpretation or channel changes; never mix units.
                if (!_hasFrontEndIdentity || !object.ReferenceEquals(_frontEndChannel, scopeChannel)
                    || _frontEndProbe != probe || _frontEndScale != extScale
                    || _frontEndOffset != extOffset || _lastCoupling != coupling)
                {
                    _baselineInitialized = false;
                    _dcBaselinePreInvert = 0.0;
                    _lastProcessedG = -1L;
                }
                _hasFrontEndIdentity = true;
                _frontEndChannel = scopeChannel;
                _frontEndProbe = probe;
                _frontEndScale = extScale;
                _frontEndOffset = extOffset;
                _lastCoupling = coupling;
                bool baselineValid = true;
                if (coupling == ChannelCoupling.AC && boundary.IsSeeded)
                    baselineValid = AdvanceAcBaseline(store, planeChannel, hwMap, probe, extScale, extOffset, boundary);
                else if (coupling == ChannelCoupling.DC)
                    _lastProcessedG = boundary.PublishedG;
                if (!baselineValid)
                {
                    ResetState();
                    result = ChannelLinearMap.Invalid(hwMap.Unit);
                }
                else
                {
                    result = hwMap.ComposeScopeFrontEnd(probe, extScale, extOffset, coupling, invert, _dcBaselinePreInvert);
                    if (double.IsNaN(result.Slope) || double.IsInfinity(result.Slope)
                        || double.IsNaN(result.Intercept) || double.IsInfinity(result.Intercept))
                        result = ChannelLinearMap.Invalid(hwMap.Unit);
                }
            }
            Action injection = TestBeforeConditioningValidation;
            if (injection != null) injection();
            if (!store.IsConditioningIdentityCurrent(boundary, calibration, rateTransitions)
                || (scopeChannel != null && !scopeChannel.IsFrontEndObservationCurrent(revision)))
            {
                ResetState();
                return ChannelLinearMap.Invalid(hwMap.Unit);
            }
            return result;
        }

        /// <summary>
        /// Materialize calibrated &amp; conditioned samples over [startG, startG + count), applying
        /// 20 MHz 1-pole BW-Limit. Warm-up grows with the sample rate;
        /// the overload reporting warmupSufficient identifies incomplete history.
        /// For valid arguments, all count destination positions are written,
        /// with NaN for unavailable/nonfinite samples. The return is the
        /// number of finite positions, never a contiguous prefix length.
        /// </summary>
        public static int ReadConditionedWindow(
            PlanarAcquisitionStore store,
            int planeChannel,
            long startG,
            int count,
            ChannelLinearMap displayMap,
            bool bwLimitEnabled,
            double sampleRateHz,
            double[] dst,
            int dstOffset)
        {
            bool ignored;
            return ReadConditionedWindow(store, planeChannel, startG, count, displayMap,
                bwLimitEnabled, sampleRateHz, dst, dstOffset, out ignored);
        }

        public static int ReadConditionedWindow(
            PlanarAcquisitionStore store, int planeChannel, long startG, int count,
            ChannelLinearMap displayMap, bool bwLimitEnabled, double sampleRateHz,
            double[] dst, int dstOffset, out bool warmupSufficient)
        {
            warmupSufficient = false;
            if (store == null || dst == null || count <= 0)
            {
                return 0;
            }

            bool applyBw = bwLimitEnabled && sampleRateHz >= 2.0 * ScopeChannel.BwLimitHz && !displayMap.IsGnd;
            if (!applyBw)
            {
                warmupSufficient = true;
                return store.CopyCalibratedWindow(planeChannel, startG, count, displayMap, dst, dstOffset);
            }

            PlanarStoreSnapshot boundary = store.CaptureSnapshot();
            double needed = Math.Ceiling(Math.Log(10000.0) * sampleRateHz / (2.0 * Math.PI * ScopeChannel.BwLimitHz));
            if (needed < BwLimitWarmupSamples) needed = BwLimitWarmupSamples;
            int bounded = (int)Math.Min(needed, (double)MaxBwLimitWarmupSamples);
            long warmStart = startG - Math.Min((long)bounded, Math.Max(0L, startG - boundary.FirstValidG));
            TimeAxisBreak segment;
            if (boundary.TimeAxis.TryGetSegmentAt(startG, out segment) && warmStart < segment.StartIndex)
                warmStart = segment.StartIndex;
            int warmCount = startG > warmStart ? (int)(startG - warmStart) : 0;
            warmupSufficient = needed <= warmCount;
            if (warmCount > int.MaxValue - count) throw new ArgumentOutOfRangeException("count");
            int totalWanted = warmCount + count;
            bool ownsScratch = false;
            double[] temp;
            if (!_bwScratchInUse)
            {
                _bwScratchInUse = true;
                ownsScratch = true;
                if (_bwScratch == null || _bwScratch.Length < totalWanted)
                    _bwScratch = new double[totalWanted];
                temp = _bwScratch;
            }
            else
            {
                temp = new double[totalWanted];
            }
            try
            {
                int validTotal = store.CopyCalibratedWindow(planeChannel, warmStart, totalWanted, displayMap, temp, 0);

                double xAlpha = 2.0 * Math.PI * ScopeChannel.BwLimitHz / sampleRateHz;
                double alpha = xAlpha < 1e-5 ? xAlpha * (1.0 - xAlpha * 0.5) : 1.0 - Math.Exp(-xAlpha);
                double lpState = 0.0;
                bool seeded = false;
                for (int i = 0; i < totalWanted; i++)
                {
                    double x = temp[i];
                    if (double.IsNaN(x) || double.IsInfinity(x))
                    {
                        // A missing sample breaks the known filter history.
                        warmupSufficient = false;
                        seeded = false;
                        continue;
                    }
                    if (!seeded)
                    {
                        lpState = x;
                        seeded = true;
                    }
                    else
                    {
                        lpState += alpha * (x - lpState);
                    }
                    temp[i] = lpState;
                }

                Array.Copy(temp, warmCount, dst, dstOffset, count);
                int validOut = 0;
                for (int i = 0; i < count; i++)
                {
                    double v = dst[dstOffset + i];
                    if (!double.IsNaN(v) && !double.IsInfinity(v)) validOut++;
                }
                return validTotal > 0 ? validOut : 0;
            }
            finally
            {
                if (ownsScratch) _bwScratchInUse = false;
            }
        }

        private bool AdvanceAcBaseline(
            PlanarAcquisitionStore store,
            int planeChannel,
            ChannelLinearMap hwMap,
            double probe,
            double extScale,
            double extOffset,
            PlanarStoreSnapshot boundary)
        {
            long firstValid = boundary.FirstValidG;
            long published = boundary.PublishedG;
            double fs = boundary.SampleRateHz;
            if (published <= firstValid || !(fs > 0.0))
            {
                return true;
            }

            ChannelLinearMap preAcMap = hwMap.ComposeScopeFrontEnd(probe, extScale, extOffset, ChannelCoupling.DC, false, 0.0);
            if (!preAcMap.IsValid || double.IsNaN(preAcMap.Slope) || double.IsInfinity(preAcMap.Slope)
                || double.IsNaN(preAcMap.Intercept) || double.IsInfinity(preAcMap.Intercept))
            {
                return false;
            }

            // Five time constants bound the lookback; block means below are
            // an approximation, not a sample-exact filter or timing guarantee.
            double tauSeconds = 1.0 / (2.0 * Math.PI * ScopeChannel.AcCornerHz);
            long available = published - firstValid;
            double desired = Math.Max(64.0, Math.Ceiling(5.0 * tauSeconds * fs));
            long fiveTauSamples = desired >= available ? available : (long)desired;

            long fromG = _lastProcessedG >= 0 ? _lastProcessedG : Math.Max(firstValid, published - fiveTauSamples);
            if (fromG < firstValid) fromG = firstValid;
            if (published - fromG > fiveTauSamples)
            {
                fromG = published - fiveTauSamples;
            }
            if (_lastProcessedG >= 0 && _lastProcessedG < firstValid) _baselineInitialized = false;
            TimeAxisBreak segment;
            if (boundary.TimeAxis.TryGetSegmentAt(published - 1L, out segment) && segment.StartIndex >= fromG)
            {
                fromG = segment.StartIndex;
                _baselineInitialized = false;
            }
            GapLedgerSnapshot gaps = boundary.Gaps;
            for (int i = gaps.Count - 1; i >= 0; i--)
            {
                GapInterval hole = gaps[i];
                if (hole.StartG >= published) continue;
                if (hole.EndG > fromG)
                {
                    fromG = hole.EndG;
                    _baselineInitialized = false;
                }
                break;
            }
            if (fromG >= published)
            {
                return _baselineInitialized;
            }

            if (fs < BlockAcThresholdRateHz)
            {
                int count = (int)Math.Min(published - fromG, 65536L);
                long start = published - count;
                bool ownsLowRate = false;
                double[] buf;
                if (!_lowRateScratchInUse)
                {
                    _lowRateScratchInUse = true;
                    ownsLowRate = true;
                    if (_lowRateBaselineScratch == null || _lowRateBaselineScratch.Length < count)
                        _lowRateBaselineScratch = new double[count > 4096 ? 65536 : count];
                    buf = _lowRateBaselineScratch;
                }
                else
                {
                    buf = new double[count];
                }
                try
                {
                    store.CopyCalibratedWindow(planeChannel, start, count, preAcMap, buf, 0);
                    double alpha = 1.0 - Math.Exp(-2.0 * Math.PI * ScopeChannel.AcCornerHz / fs);
                    for (int i = 0; i < count; i++)
                    {
                        double x = buf[i];
                        if (double.IsNaN(x) || double.IsInfinity(x)) { _baselineInitialized = false; continue; }
                        if (!_baselineInitialized)
                        {
                            _dcBaselinePreInvert = x;
                            _baselineInitialized = true;
                        }
                        else
                        {
                            _dcBaselinePreInvert += alpha * (x - _dcBaselinePreInvert);
                            if (double.IsNaN(_dcBaselinePreInvert) || double.IsInfinity(_dcBaselinePreInvert)) return false;
                        }
                    }
                    _lastProcessedG = published;
                    // No finite sample after the last break means there is
                    // no current baseline to apply to a display map.
                    return _baselineInitialized;
                }
                finally
                {
                    if (ownsLowRate) _lowRateScratchInUse = false;
                }
            }

            // Keep the number of aggregate queries bounded as rates scale;
            // increasing block width changes the approximation, not raw data.
            double targetStep = Math.Max(64.0, Math.Max(fs * 0.00025, (published - fromG) / 512.0));
            long pow2Step = 64L;
            while (pow2Step < targetStep && pow2Step <= long.MaxValue / 2) pow2Step <<= 1;

            long g = fromG;
            while (g < published)
            {
                long next = g + Math.Min(published - g, pow2Step);
                PyramidAggregate agg = store.QueryExactRange(planeChannel, g, next - 1L, gaps);
                if (agg.HasGap)
                {
                    // Locate the LAST unknown sample, including Float64 NaNs
                    // which are not recorded in the wire-gap ledger. Search
                    // suffix aggregates instead of expanding a possibly huge
                    // high-rate block; the retained suffix is seeded afresh.
                    _baselineInitialized = false;
                    _dcBaselinePreInvert = 0.0;
                    long lo = g, hi = next;
                    while (lo + 1L < hi)
                    {
                        long mid = lo + (hi - lo) / 2L;
                        PyramidAggregate suffix = store.QueryExactRange(planeChannel, mid, next - 1L, gaps);
                        if (suffix.HasGap) lo = mid;
                        else hi = mid;
                    }
                    long afterGap = lo + 1L;
                    agg = afterGap < next
                        ? store.QueryExactRange(planeChannel, afterGap, next - 1L, gaps)
                        : PyramidAggregate.Empty(false);
                    // If the store changed while searching, fail closed; final
                    // boundary validation still checks the complete read.
                    if (agg.HasGap) return false;
                }
                if (agg.HasValid && agg.ValidCount > 0)
                {
                    double blockMeanRaw = agg.SumRaw / agg.ValidCount;
                    double blockMeanVolts = preAcMap.MapValue(blockMeanRaw);
                    // Float64 sums and affine mapping can overflow even when
                    // every individual input is finite. Do not silently omit
                    // AC subtraction or poison the baseline for later reads.
                    if (double.IsNaN(blockMeanVolts) || double.IsInfinity(blockMeanVolts)) return false;
                    if (!_baselineInitialized)
                    {
                        _dcBaselinePreInvert = blockMeanVolts;
                        _baselineInitialized = true;
                    }
                    else
                    {
                        double decay = Math.Exp(-2.0 * Math.PI * ScopeChannel.AcCornerHz * agg.ValidCount / fs);
                        _dcBaselinePreInvert = decay * _dcBaselinePreInvert + (1.0 - decay) * blockMeanVolts;
                        if (double.IsNaN(_dcBaselinePreInvert) || double.IsInfinity(_dcBaselinePreInvert)) return false;
                    }
                }
                g = next;
            }
            _lastProcessedG = published;
            return _baselineInitialized;
        }

        public static double EffectiveProcessedRateHz(double rawRateHz, AcquireMode mode, int decimFactor)
        {
            if (!(rawRateHz > 0.0) || double.IsNaN(rawRateHz) || double.IsInfinity(rawRateHz))
                return 0.0;
            int d = decimFactor > 1 ? decimFactor : 1;
            double rate = rawRateHz / d;
            if (mode == AcquireMode.HighRes)
                rate *= 0.5;
            return rate;
        }

        public static long RawSamplesPerOutputSample(AcquireMode mode, int decimFactor)
        {
            // Widen before multiplying; the processing group and output
            // spacing are distinct in PeakDetect and Envelope.
            long d = decimFactor > 1 ? (long)decimFactor : 1L;
            return mode == AcquireMode.HighRes ? 2L * d : d;
        }

        /// <summary>Minimum raw group that the stateless window processor
        /// consumes completely. PeakDetect and Envelope emit TWO values per
        /// pair, unlike HighRes which emits one, so this is not the output
        /// sample spacing. A trailing partial group must be retained or
        /// explicitly discarded at a discontinuity.</summary>
        public static long RawSamplesPerProcessingGroup(AcquireMode mode, int decimFactor)
        {
            long d = decimFactor > 1 ? (long)decimFactor : 1L;
            return mode == AcquireMode.HighRes || mode == AcquireMode.PeakDetect || mode == AcquireMode.Envelope
                ? 2L * d : d;
        }

        /// <summary>An exact absolute output-grid index exists only when the
        /// raw start is aligned to its output spacing. Unknown is -1; rounding
        /// would claim a different raw time and can falsely align channels.
        /// This does not assert physical wire-clock verification.</summary>
        public static long ExactOutputGridIndexOrUnknown(long rawStart, AcquireMode mode, int decimFactor)
        {
            long span = RawSamplesPerOutputSample(mode, decimFactor);
            return rawStart >= 0 && rawStart % span == 0 ? rawStart / span : -1L;
        }

        [ThreadStatic]
        private static double[] _procScratchA;
        [ThreadStatic]
        private static double[] _procScratchTimes;
        [ThreadStatic]
        private static long[] _envMinIdx;
        [ThreadStatic]
        private static double[] _envMinVal;
        [ThreadStatic]
        private static long[] _envMaxIdx;
        [ThreadStatic]
        private static double[] _envMaxVal;

        /// <summary>
        /// Apply host decimation (<paramref name="decimFactor"/> &gt; 1) followed by
        /// <paramref name="mode"/> conditioning over a contiguous window [0, srcCount).
        /// Supports Sample, PeakDetect, HighRes, Average, and Envelope without heap allocations
        /// in steady state. Gaps (NaN/Infinity) are preserved honestly without bridging.
        /// </summary>
        public static int ProcessDecimatedAndAcquireMode(
            double[] src,
            int srcCount,
            AcquireMode mode,
            int decimFactor,
            int avgCount,
            double[] dst,
            out int outCount,
            double[] optionalSrcTimes = null,
            double[] optionalDstTimes = null)
        {
            outCount = 0;
            if (src == null || dst == null || srcCount <= 0) return 0;
            if (srcCount > src.Length) srcCount = src.Length;

            int d = decimFactor > 1 ? decimFactor : 1;
            int decLen;
            double[] stage;
            double[] stageTimes = null;

            if (d > 1)
            {
                decLen = srcCount / d;
                if (decLen <= 0) return 0;
                if (_procScratchA == null || _procScratchA.Length < decLen)
                    _procScratchA = new double[decLen + (decLen >> 2) + 16];
                stage = _procScratchA;
                bool wantTimes = optionalSrcTimes != null && optionalDstTimes != null
                    && optionalSrcTimes.Length >= srcCount && optionalDstTimes.Length >= decLen;
                if (wantTimes)
                {
                    if (_procScratchTimes == null || _procScratchTimes.Length < decLen)
                        _procScratchTimes = new double[decLen + (decLen >> 2) + 16];
                    stageTimes = _procScratchTimes;
                }
                for (int k = 0; k < decLen; k++)
                {
                    int baseIdx = k * d;
                    double sum = 0.0;
                    bool bad = false;
                    for (int j = 0; j < d; j++)
                    {
                        double v = src[baseIdx + j];
                        if (double.IsNaN(v) || double.IsInfinity(v)) { bad = true; break; }
                        sum += v;
                    }
                    stage[k] = bad ? double.NaN : (sum / d);
                    if (wantTimes)
                    {
                        double t0 = optionalSrcTimes[baseIdx];
                        double tLast = optionalSrcTimes[baseIdx + d - 1];
                        stageTimes[k] = t0 + 0.5 * (tLast - t0);
                    }
                }
            }
            else
            {
                decLen = srcCount;
                if (object.ReferenceEquals(src, dst))
                {
                    if (_procScratchA == null || _procScratchA.Length < decLen)
                        _procScratchA = new double[decLen + (decLen >> 2) + 16];
                    Array.Copy(src, 0, _procScratchA, 0, decLen);
                    stage = _procScratchA;
                }
                else
                {
                    stage = src;
                }
                if (optionalSrcTimes != null && optionalDstTimes != null
                    && optionalSrcTimes.Length >= decLen && optionalDstTimes.Length >= decLen)
                {
                    if (object.ReferenceEquals(optionalSrcTimes, optionalDstTimes))
                    {
                        if (_procScratchTimes == null || _procScratchTimes.Length < decLen)
                            _procScratchTimes = new double[decLen + (decLen >> 2) + 16];
                        Array.Copy(optionalSrcTimes, 0, _procScratchTimes, 0, decLen);
                        stageTimes = _procScratchTimes;
                    }
                    else
                    {
                        stageTimes = optionalSrcTimes;
                    }
                }
            }

            bool emitTimes = stageTimes != null && optionalDstTimes != null;
            int valid = 0;

            switch (mode)
            {
                case AcquireMode.PeakDetect:
                {
                    int pairs = decLen / 2;
                    int outLen = 2 * pairs;
                    if (outLen > dst.Length)
                    {
                        pairs = dst.Length / 2;
                        outLen = 2 * pairs;
                    }
                    for (int p = 0; p < pairs; p++)
                    {
                        double a = stage[2 * p];
                        double b = stage[2 * p + 1];
                        if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b))
                        {
                            dst[2 * p] = double.NaN;
                            dst[2 * p + 1] = double.NaN;
                        }
                        else if (a <= b)
                        {
                            dst[2 * p] = a;
                            dst[2 * p + 1] = b;
                            valid += 2;
                        }
                        else
                        {
                            dst[2 * p] = b;
                            dst[2 * p + 1] = a;
                            valid += 2;
                        }
                        if (emitTimes)
                        {
                            optionalDstTimes[2 * p] = stageTimes[2 * p];
                            optionalDstTimes[2 * p + 1] = stageTimes[2 * p + 1];
                        }
                    }
                    outCount = outLen;
                    return valid;
                }
                case AcquireMode.HighRes:
                {
                    int pairs = decLen / 2;
                    if (pairs > dst.Length) pairs = dst.Length;
                    for (int p = 0; p < pairs; p++)
                    {
                        double a = stage[2 * p];
                        double b = stage[2 * p + 1];
                        if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b))
                        {
                            dst[p] = double.NaN;
                        }
                        else
                        {
                            double mean = (Math.Abs(a) <= double.MaxValue * 0.5 && Math.Abs(b) <= double.MaxValue * 0.5)
                                ? (a + b) * 0.5 : (a * 0.5 + b * 0.5);
                            dst[p] = mean;
                            if (!double.IsNaN(mean) && !double.IsInfinity(mean)) valid++;
                        }
                        if (emitTimes)
                        {
                            double t0 = stageTimes[2 * p];
                            double t1 = stageTimes[2 * p + 1];
                            optionalDstTimes[p] = t0 + 0.5 * (t1 - t0);
                        }
                    }
                    outCount = pairs;
                    return valid;
                }
                case AcquireMode.Average:
                {
                    int nAvg = avgCount < 2 ? 2 : (avgCount > 512 ? 512 : avgCount);
                    double alpha = 2.0 / (nAvg + 1);
                    int outLen = decLen > dst.Length ? dst.Length : decLen;
                    double y = 0.0;
                    bool has = false;
                    for (int i = 0; i < outLen; i++)
                    {
                        double x = stage[i];
                        if (double.IsNaN(x) || double.IsInfinity(x))
                        {
                            dst[i] = double.NaN;
                            y = 0.0;
                            has = false;
                        }
                        else
                        {
                            if (!has || double.IsNaN(y) || double.IsInfinity(y))
                            {
                                y = x;
                                has = true;
                            }
                            else
                            {
                                double delta = x - y;
                                y = double.IsInfinity(delta) ? (1.0 - alpha) * y + alpha * x : y + alpha * delta;
                            }
                            dst[i] = y;
                            if (!double.IsNaN(y) && !double.IsInfinity(y)) valid++;
                        }
                        if (emitTimes) optionalDstTimes[i] = stageTimes[i];
                    }
                    outCount = outLen;
                    return valid;
                }
                case AcquireMode.Envelope:
                {
                    int nEnv = avgCount < 2 ? 2 : (avgCount > 512 ? 512 : avgCount);
                    int cap = nEnv + 2;
                    if (_envMinIdx == null || _envMinIdx.Length < cap)
                    {
                        _envMinIdx = new long[cap];
                        _envMinVal = new double[cap];
                        _envMaxIdx = new long[cap];
                        _envMaxVal = new double[cap];
                    }
                    int minHead = 0, minCount = 0;
                    int maxHead = 0, maxCount = 0;
                    long pushed = 0L;
                    int pairs = decLen / 2;
                    int outLen = 2 * pairs;
                    if (outLen > dst.Length)
                    {
                        pairs = dst.Length / 2;
                        outLen = 2 * pairs;
                    }
                    for (int k = 0; k < pairs; k++)
                    {
                        double a = stage[2 * k];
                        double b = stage[2 * k + 1];
                        if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b))
                        {
                            dst[2 * k] = double.NaN;
                            dst[2 * k + 1] = double.NaN;
                            minHead = minCount = maxHead = maxCount = 0;
                            pushed = 0L;
                        }
                        else
                        {
                            for (int s = 0; s < 2; s++)
                            {
                                double v = s == 0 ? a : b;
                                long idx = pushed++;
                                while (minCount > 0 && _envMinVal[(minHead + minCount - 1) % cap] >= v) minCount--;
                                _envMinIdx[(minHead + minCount) % cap] = idx;
                                _envMinVal[(minHead + minCount) % cap] = v;
                                minCount++;
                                while (maxCount > 0 && _envMaxVal[(maxHead + maxCount - 1) % cap] <= v) maxCount--;
                                _envMaxIdx[(maxHead + maxCount) % cap] = idx;
                                _envMaxVal[(maxHead + maxCount) % cap] = v;
                                maxCount++;
                            }
                            long expire = pushed - nEnv;
                            while (minCount > 0 && _envMinIdx[minHead] < expire)
                            {
                                minHead = (minHead + 1) % cap;
                                minCount--;
                            }
                            while (maxCount > 0 && _envMaxIdx[maxHead] < expire)
                            {
                                maxHead = (maxHead + 1) % cap;
                                maxCount--;
                            }
                            dst[2 * k] = minCount > 0 ? _envMinVal[minHead] : double.NaN;
                            dst[2 * k + 1] = maxCount > 0 ? _envMaxVal[maxHead] : double.NaN;
                            if (!double.IsNaN(dst[2 * k]) && !double.IsNaN(dst[2 * k + 1])) valid += 2;
                        }
                        if (emitTimes)
                        {
                            optionalDstTimes[2 * k] = stageTimes[2 * k];
                            optionalDstTimes[2 * k + 1] = stageTimes[2 * k + 1];
                        }
                    }
                    outCount = outLen;
                    return valid;
                }
                default:
                {
                    int outLen = decLen > dst.Length ? dst.Length : decLen;
                    for (int i = 0; i < outLen; i++)
                    {
                        double v = stage[i];
                        dst[i] = v;
                        if (!double.IsNaN(v) && !double.IsInfinity(v)) valid++;
                        if (emitTimes) optionalDstTimes[i] = stageTimes[i];
                    }
                    outCount = outLen;
                    return valid;
                }
            }
        }
    }
}
