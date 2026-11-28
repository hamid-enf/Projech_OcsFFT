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

        private double _dcBaselinePreInvert;
        private bool _baselineInitialized;
        private long _lastProcessedG = -1L;
        private ChannelCoupling _lastCoupling = ChannelCoupling.DC;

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
            get { return _dcBaselinePreInvert; }
        }

        public void Reset()
        {
            _dcBaselinePreInvert = 0.0;
            _baselineInitialized = false;
            _lastProcessedG = -1L;
        }

        /// <summary>
        /// Advance AC-coupling baseline up to publishedG and compose the active ChannelLinearMap
        /// for display and pyramid-backed metrology.
        /// </summary>
        public ChannelLinearMap UpdateAndGetDisplayMap(
            PlanarAcquisitionStore store,
            int planeChannel,
            ScopeChannel scopeChannel)
        {
            if (store == null) throw new ArgumentNullException("store");
            ChannelLinearMap hwMap = store.GetHardwareMap(planeChannel);
            if (scopeChannel == null)
            {
                return hwMap;
            }

            double probe = scopeChannel.Probe;
            double extScale = scopeChannel.Scale;
            double extOffset = scopeChannel.Offset;
            ChannelCoupling coupling = scopeChannel.Coupling;
            bool invert = scopeChannel.Invert;

            if (coupling != _lastCoupling)
            {
                if (coupling == ChannelCoupling.GND)
                {
                    _dcBaselinePreInvert = 0.0;
                }
                _lastCoupling = coupling;
            }

            if (coupling == ChannelCoupling.AC && store.IsSeeded)
            {
                AdvanceAcBaseline(store, planeChannel, hwMap, probe, extScale, extOffset);
            }
            else if (coupling == ChannelCoupling.DC)
            {
                _lastProcessedG = store.PublishedG;
            }

            return hwMap.ComposeScopeFrontEnd(
                probe,
                extScale,
                extOffset,
                coupling,
                invert,
                _dcBaselinePreInvert);
        }

        /// <summary>
        /// Materialize calibrated &amp; conditioned samples over [startG, startG + count), applying
        /// 20 MHz 1-pole BW-Limit. Warm-up grows with the sample rate;
        /// the overload reporting warmupSufficient identifies incomplete history.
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

        private void AdvanceAcBaseline(
            PlanarAcquisitionStore store,
            int planeChannel,
            ChannelLinearMap hwMap,
            double probe,
            double extScale,
            double extOffset)
        {
            PlanarStoreSnapshot boundary = store.CaptureSnapshot();
            long firstValid = boundary.FirstValidG;
            long published = boundary.PublishedG;
            double fs = boundary.SampleRateHz;
            if (published <= firstValid || !(fs > 0.0))
            {
                return;
            }

            ChannelLinearMap preAcMap = hwMap.ComposeScopeFrontEnd(probe, extScale, extOffset, ChannelCoupling.DC, false, 0.0);
            if (!preAcMap.IsValid)
            {
                return;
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
            if (boundary.TimeAxis.TryGetSegmentAt(published - 1L, out segment) && segment.StartIndex > fromG)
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
                return;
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
                        }
                    }
                    _lastProcessedG = published;
                    return;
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
                    // A block containing an unknown value cannot seed a
                    // continuous filter state. Resume at the next block.
                    _baselineInitialized = false;
                }
                else if (agg.HasValid && agg.ValidCount > 0)
                {
                    double blockMeanRaw = agg.SumRaw / agg.ValidCount;
                    double blockMeanVolts = preAcMap.MapValue(blockMeanRaw);
                    if (!_baselineInitialized)
                    {
                        _dcBaselinePreInvert = blockMeanVolts;
                        _baselineInitialized = true;
                    }
                    else
                    {
                        double decay = Math.Exp(-2.0 * Math.PI * ScopeChannel.AcCornerHz * agg.ValidCount / fs);
                        _dcBaselinePreInvert = decay * _dcBaselinePreInvert + (1.0 - decay) * blockMeanVolts;
                    }
                }
                g = next;
            }
            _lastProcessedG = published;
        }
    }
}
