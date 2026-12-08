using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Why a known retained window cannot be measured using the
    /// current bounded processed-window algorithm. None does not prove that
    /// acquisition was complete or that every metric is observable.</summary>
    public enum PlanarMeasurementUnavailableReason
    {
        None,
        ProcessedWindowTooLarge,
        BandwidthWindowTooLarge,
        RateTransition,
        FilterWarmup,
        NoValidProcessedSamples,
        DiscontinuousWindow,
        // Retention, reset, map or write state changed while reading. This
        // is not evidence of a gap in the source data.
        SnapshotChanged,
        // The per-plane conditioning identity or front-end observation went
        // stale while composing the display map (e.g. a setting changed
        // mid-pass). Not a gap, not analog clipping, not loss.
        ConditioningMapRefused
    }

    /// <summary>
    /// Immutable oscilloscope metrology snapshot computed at UI readout cadence (~30 Hz)
    /// directly from SimdEnvelopePyramid + candidate crossing blocks.
    /// Uses aggregate summaries rather than per-sample RunningMeasurements.AddSample calls.
    /// </summary>
    public struct PlanarMeasurementSnapshot
    {
        public bool HasData;
        public bool HasDiscontinuity;
        /// <summary>True when the complete conditioned or processed window
        /// cannot be measured. Numeric measurements are NaN in that case.</summary>
        public bool ConditionedWindowUnavailable;
        public PlanarMeasurementUnavailableReason UnavailableReason;
        /// <summary>Inclusive global-index range measured from the shared planar timeline.
        /// Check HasData or ConditionedWindowUnavailable before treating it as provenance;
        /// a default-initialized snapshot has no valid range.</summary>
        public long WindowStartG;
        public long WindowEndG;
        /// <summary>Raw positions in the retained measurement window, including gaps.</summary>
        public long RawWindowSamples;
        public long ValidSamples;
        /// <summary>True when all valid raw input samples in this window are
        /// integer ADC codes with a known wire/storage format and resolution.</summary>
        public bool RailCodeStatsAvailable;
        /// <summary>Valid raw samples equal to either digital ADC endpoint code.
        /// This is not a measurement of analog clipping.</summary>
        public long RailCodeHitCount;
        /// <summary>LOW-side endpoint hits only. Split of RailCodeHitCount,
        /// produced natively by the pyramid buckets. A UNIPOLAR 0..Vref
        /// channel parks its low level exactly on the LOW endpoint; this is
        /// a code-quality observation, not analog-clipping proof.</summary>
        public long RailCodeLowHitCount;
        /// <summary>HIGH-side endpoint hits only. Split of RailCodeHitCount.</summary>
        public long RailCodeHighHitCount;
        /// <summary>Raw valid samples used as the rail fraction denominator;
        /// this may differ from ValidSamples in processed acquisition modes.</summary>
        public long RailCodeValidSamples;
        /// <summary>RailCodeHitCount / RailCodeValidSamples, or NaN when unavailable.</summary>
        public double RailCodeHitFraction;
        /// <summary>RailCodeLowHitCount / RailCodeValidSamples, or NaN when unavailable.</summary>
        public double RailCodeLowHitFraction;
        /// <summary>RailCodeHighHitCount / RailCodeValidSamples, or NaN when unavailable.</summary>
        public double RailCodeHighHitFraction;
        /// <summary>True when at least one digital endpoint-code hit is present;
        /// this is not evidence of analog clipping.</summary>
        public bool RailCodeSaturated;
        public double SampleRateHz;
        public double Min;
        public double Max;
        public double Vpp;
        public double Mean;
        public double Rms;
        public double AcRms;
        public double FrequencyHz;     // NaN when < 2 full cycles in window
        public double PeriodSeconds;   // NaN when < 2 full cycles in window
        public double DutyCyclePercent;// NaN when unavailable
        public double RiseTimeSeconds; // 10%-90%, NaN when unavailable
        public double FallTimeSeconds; // 90%-10%, NaN when unavailable
        public int RiseEdgeCount;      // count of complete 10%-90% rising transitions
        public int FallEdgeCount;      // count of complete 90%-10% falling transitions
        /// <summary>
        /// At least one raw code in the measured window sits exactly on the
        /// acquisition front-end's lower or upper rail. Amplitude, mean, RMS,
        /// duty and every spectral metric derived from this window are not
        /// trustworthy. This is not a gap and not a transport fault, and it
        /// does not by itself prove an analog root cause.
        /// </summary>
        public bool RailHitLow;
        public bool RailHitHigh;
        public bool IsClipped;

        /// <summary>Fail closed for consumers that promise a complete-window
        /// measurement. The original snapshot remains available to callers
        /// that explicitly support partial-window provenance.</summary>
        public PlanarMeasurementSnapshot ForCompleteWindow()
        {
            var result = this;
            if (!result.HasDiscontinuity) return result;
            if (!result.ConditionedWindowUnavailable)
                result.UnavailableReason = PlanarMeasurementUnavailableReason.DiscontinuousWindow;
            result.ConditionedWindowUnavailable = true;
            result.Min = result.Max = result.Vpp = result.Mean = result.Rms = result.AcRms = double.NaN;
            result.FrequencyHz = result.PeriodSeconds = result.DutyCyclePercent = double.NaN;
            result.RiseTimeSeconds = result.FallTimeSeconds = double.NaN;
            result.RiseEdgeCount = result.FallEdgeCount = 0;
            return result;
        }
    }

    public static class PlanarWindowMeasurements
    {
        private const int FastContiguousSliceCap = 65536;
        // Support the observed 3 MS/s x 50 ms unfiltered, undecimated
        // processed windows without raising the BW-filter cap. Up to two 192K
        // double buffers (about 3 MiB payload) may remain per worker thread;
        // re-entrant calls can temporarily allocate more. The input is copied
        // under bounded 4096-sample lock holds.
        private const int ExtendedUnfilteredModeCap = 196608;
        private const int ExtendedCopyChunk = 4096;
        private const int MaxTrackedCrossings = 256;

        private sealed class MeasurementScratch
        {
            public bool InUse;
            public double[] Conditioned;
            public double[] Slice;
            public double[] BlockBuf;
            public readonly List<double> Rising = new List<double>(MaxTrackedCrossings);
            public readonly List<double> Falling = new List<double>(MaxTrackedCrossings);
        }

        [ThreadStatic]
        private static MeasurementScratch _threadScratch;

        public static PlanarMeasurementSnapshot MeasureWindow(
            PlanarAcquisitionStore store,
            int planeChannel,
            long windowStartG,
            long windowEndG,
            ChannelLinearMap displayMap,
            bool bwLimitEnabled)
        {
            return MeasureWindow(store, planeChannel, windowStartG, windowEndG, displayMap,
                bwLimitEnabled, AcquireMode.Sample, 1, 1);
        }

        public static PlanarMeasurementSnapshot MeasureWindow(
            PlanarAcquisitionStore store,
            int planeChannel,
            long windowStartG,
            long windowEndG,
            ChannelLinearMap displayMap,
            bool bwLimitEnabled,
            AcquireMode acquireMode,
            int decimFactor,
            int avgCount)
        {
            if (store == null || !displayMap.IsValid || planeChannel < 0 || planeChannel >= store.ChannelCount || windowEndG < windowStartG)
                return CreateEmpty();
            PlanarStoreSnapshot boundary = store.CaptureSnapshot();
            if (windowStartG < boundary.FirstValidG) windowStartG = boundary.FirstValidG;
            if (windowEndG >= boundary.PublishedG) windowEndG = boundary.PublishedG - 1L;
            PlanarMeasurementSnapshot result;
            if (TryMeasureWindow(store, boundary, planeChannel, windowStartG, windowEndG,
                displayMap, bwLimitEnabled, acquireMode, decimFactor, avgCount, out result)) return result;
            // Previously this became an indistinguishable empty snapshot:
            // the UI cleared a row but logged no reason. Do not retain stale
            // numeric values or call a snapshot race a physical data gap.
            return CreateUnavailableSnapshot(PlanarMeasurementUnavailableReason.SnapshotChanged,
                windowStartG, windowEndG);
        }

        /// <summary>
        /// Measure a fully retained range in a caller's frozen boundary. Pages
        /// are not pinned: if reset, eviction, calibration retirement or a
        /// write fault occurs during the multi-step measurement, refuse the
        /// result. The caller owns the stability and provenance of displayMap.
        /// A successful result is not a guarantee of later retention, exact
        /// wire indices, legacy-meter parity or UI suitability.
        /// </summary>
        public static bool TryMeasureWindow(PlanarAcquisitionStore store, PlanarStoreSnapshot boundary,
            int planeChannel, long windowStartG, long windowEndG, ChannelLinearMap displayMap,
            bool bwLimitEnabled, out PlanarMeasurementSnapshot result)
        {
            return TryMeasureWindowCore(store, boundary, planeChannel, windowStartG, windowEndG,
                displayMap, bwLimitEnabled, AcquireMode.Sample, 1, 1, null, out result);
        }

        public static bool TryMeasureWindow(PlanarAcquisitionStore store, PlanarStoreSnapshot boundary,
            int planeChannel, long windowStartG, long windowEndG, ChannelLinearMap displayMap,
            bool bwLimitEnabled, AcquireMode acquireMode, int decimFactor, int avgCount,
            out PlanarMeasurementSnapshot result)
        {
            return TryMeasureWindowCore(store, boundary, planeChannel, windowStartG, windowEndG,
                displayMap, bwLimitEnabled, acquireMode, decimFactor, avgCount, null, out result);
        }

        // Test seam forces a reset/eviction between the multi-step read and
        // the final check; production callers always pass null.
        internal static bool TryMeasureWindowCore(PlanarAcquisitionStore store, PlanarStoreSnapshot boundary,
            int planeChannel, long windowStartG, long windowEndG, ChannelLinearMap displayMap,
            bool bwLimitEnabled, Action beforeFinalValidation, out PlanarMeasurementSnapshot result)
        {
            return TryMeasureWindowCore(store, boundary, planeChannel, windowStartG, windowEndG,
                displayMap, bwLimitEnabled, AcquireMode.Sample, 1, 1, beforeFinalValidation, out result);
        }

        internal static bool TryMeasureWindowCore(PlanarAcquisitionStore store, PlanarStoreSnapshot boundary,
            int planeChannel, long windowStartG, long windowEndG, ChannelLinearMap displayMap,
            bool bwLimitEnabled, AcquireMode acquireMode, int decimFactor, int avgCount,
            Action beforeFinalValidation, out PlanarMeasurementSnapshot result)
        {
            result = CreateEmpty();
            if (store == null || !displayMap.IsValid || planeChannel < 0 || planeChannel >= store.ChannelCount
                || !store.IsSnapshotRangeStillRetained(boundary, windowStartG, windowEndG)) return false;
            PlanarMeasurementSnapshot measured = MeasureWindowAtBoundary(store, boundary, planeChannel,
                windowStartG, windowEndG, displayMap, bwLimitEnabled, acquireMode, decimFactor, avgCount);
            if (beforeFinalValidation != null) beforeFinalValidation();
            if (!store.IsSnapshotRangeStillRetained(boundary, windowStartG, windowEndG)) return false;
            result = measured;
            return true;
        }

        private static PlanarMeasurementSnapshot MeasureWindowAtBoundary(PlanarAcquisitionStore store,
            PlanarStoreSnapshot boundary, int planeChannel, long windowStartG, long windowEndG,
            ChannelLinearMap displayMap, bool bwLimitEnabled,
            AcquireMode acquireMode, int decimFactor, int avgCount)
        {
            PlanarMeasurementSnapshot snap = CreateEmpty();
            long firstValid = boundary.FirstValidG;
            long published = boundary.PublishedG;
            double fs = boundary.SampleRateHz;
            if (!(fs > 0.0) || published <= firstValid)
            {
                return snap;
            }

            if (windowStartG < firstValid) windowStartG = firstValid;
            if (windowEndG >= published) windowEndG = published - 1L;
            if (windowEndG < windowStartG)
            {
                return snap;
            }
            snap.WindowStartG = windowStartG;
            snap.WindowEndG = windowEndG;

            TimeAxisBreak endingSegment;
            if (!boundary.TimeAxis.TryGetSegmentAt(windowEndG, out endingSegment)) return snap;
            fs = 1.0 / endingSegment.SecondsPerSample;
            if (!(fs > 0.0) || double.IsInfinity(fs)) return snap;
            int d = decimFactor > 1 ? decimFactor : 1;
            double effFs = PlanarConditioningTracker.EffectiveProcessedRateHz(fs, acquireMode, d);
            if (!(effFs > 0.0) || double.IsInfinity(effFs)) return snap;
            snap.SampleRateHz = effFs;
            long totalLen = windowEndG - windowStartG + 1L;
            snap.RawWindowSamples = totalLen;
            GapLedgerSnapshot gaps = boundary.Gaps;
            PyramidAggregate agg = store.QueryExactRange(planeChannel, windowStartG, windowEndG, gaps);
            snap.RailCodeStatsAvailable = agg.RailCodeStatsAvailable && agg.ValidCount > 0;
            snap.RailCodeHitCount = snap.RailCodeStatsAvailable ? agg.RailCodeHitCount : 0L;
            snap.RailCodeLowHitCount = snap.RailCodeStatsAvailable ? agg.RailCodeLowHitCount : 0L;
            snap.RailCodeHighHitCount = snap.RailCodeStatsAvailable ? agg.RailCodeHighHitCount : 0L;
            snap.RailCodeValidSamples = snap.RailCodeStatsAvailable ? agg.ValidCount : 0L;
            snap.RailCodeHitFraction = snap.RailCodeStatsAvailable
                ? agg.RailCodeHitCount / (double)agg.ValidCount : double.NaN;
            snap.RailCodeLowHitFraction = snap.RailCodeStatsAvailable
                ? agg.RailCodeLowHitCount / (double)agg.ValidCount : double.NaN;
            snap.RailCodeHighHitFraction = snap.RailCodeStatsAvailable
                ? agg.RailCodeHighHitCount / (double)agg.ValidCount : double.NaN;
            snap.RailCodeSaturated = snap.RailCodeStatsAvailable && agg.RailCodeHitCount > 0;
            if (!agg.HasValid || agg.ValidCount <= 0)
            {
                snap.HasDiscontinuity = agg.HasGap;
                return snap;
            }

            snap.HasData = true;
            snap.HasDiscontinuity = agg.HasGap;
            snap.ValidSamples = agg.ValidCount;
            // agg is in raw stored-code space (pyramid buckets ingest the
            // stored Int16/Int8/Float64 codes directly; displayMap is only
            // applied below). Codes are integral; half a code is an
            // exact-enough margin and protects against a float round-trip
            // landing a hair off the rail.
            if (store.HasCodeRails)
            {
                const double RailEpsilon = 0.5;

                snap.RailHitLow = agg.MinRaw <= store.CodeRailLow + RailEpsilon;
                snap.RailHitHigh = agg.MaxRaw >= store.CodeRailHigh - RailEpsilon;
                snap.IsClipped = snap.RailHitLow || snap.RailHitHigh;
            }
            if (displayMap.IsGnd) return snap;
            bool applyBw = bwLimitEnabled && fs >= 2.0 * Enf.OcsFFT.Core.Signals.ScopeChannel.BwLimitHz;
            bool needSliceProcessing = acquireMode != AcquireMode.Sample || d > 1;
            bool extendedMode = !applyBw && d == 1
                && (acquireMode == AcquireMode.HighRes || acquireMode == AcquireMode.Average
                    || acquireMode == AcquireMode.PeakDetect || acquireMode == AcquireMode.Envelope);
            int processingCap = extendedMode ? ExtendedUnfilteredModeCap : FastContiguousSliceCap;
            // Every non-Sample mode needs the whole processed window. Never
            // fall through to raw-pyramid moments when that window is too big.
            bool oversizedNonSample = needSliceProcessing && totalLen > processingCap;
            if ((bwLimitEnabled && endingSegment.StartIndex > windowStartG)
                || (applyBw && totalLen > FastContiguousSliceCap)
                || (needSliceProcessing && endingSegment.StartIndex > windowStartG)
                || oversizedNonSample)
            {
                snap.ConditionedWindowUnavailable = true;
                snap.UnavailableReason = ((bwLimitEnabled || needSliceProcessing) && endingSegment.StartIndex > windowStartG)
                    ? PlanarMeasurementUnavailableReason.RateTransition
                    : applyBw && totalLen > FastContiguousSliceCap
                        ? PlanarMeasurementUnavailableReason.BandwidthWindowTooLarge
                        : PlanarMeasurementUnavailableReason.ProcessedWindowTooLarge;
                snap.Min = snap.Max = snap.Vpp = snap.Mean = snap.Rms = snap.AcRms = double.NaN;
                return snap;
            }

            double yMin;
            double yMax;
            displayMap.MapExtrema(agg.MinRaw, agg.MaxRaw, out yMin, out yMax);
            snap.Min = yMin;
            snap.Max = yMax;
            snap.Vpp = yMax - yMin;

            double mean;
            double rms;
            double acRms;
            displayMap.MapMoments(agg.ValidCount, agg.SumRaw, agg.SumSqRaw, out mean, out rms, out acRms);
            snap.Mean = mean;
            snap.Rms = rms;
            snap.AcRms = acRms;

            // Filter or reshape complete short windows before computing moments & edge timing.
            MeasurementScratch scratch = _threadScratch;
            bool ownsScratch = false;
            if (scratch == null)
            {
                scratch = new MeasurementScratch();
                _threadScratch = scratch;
            }
            if (!scratch.InUse)
            {
                scratch.InUse = true;
                ownsScratch = true;
            }
            else
            {
                scratch = new MeasurementScratch();
            }

            try
            {
                double[] conditioned = null;
                int condLen = (int)totalLen;
                if (applyBw || (needSliceProcessing && totalLen <= processingCap))
                {
                    int allocCond = condLen > FastContiguousSliceCap ? processingCap
                        : condLen > 4096 ? FastContiguousSliceCap : condLen;
                    if (scratch.Conditioned == null || scratch.Conditioned.Length < condLen)
                        scratch.Conditioned = new double[allocCond];
                    conditioned = scratch.Conditioned;
                    bool warmupSufficient;
                    if (extendedMode && condLen > FastContiguousSliceCap)
                    {
                        // Copy a frozen range in bounded lock holds. No filter
                        // state is reset here: processing still happens ONCE
                        // over the complete materialized window below. The
                        // existing final retention/generation check rejects an
                        // eviction or reset between chunks and publication.
                        for (int offset = 0; offset < condLen;)
                        {
                            int count = Math.Min(ExtendedCopyChunk, condLen - offset);
                            store.CopyCalibratedWindow(planeChannel, windowStartG + offset, count,
                                displayMap, conditioned, offset);
                            offset += count;
                        }
                        warmupSufficient = true;
                    }
                    else
                    {
                        PlanarConditioningTracker.ReadConditionedWindow(
                            store, planeChannel, windowStartG, condLen, displayMap, applyBw, fs, conditioned, 0, out warmupSufficient);
                    }
                    if (applyBw && !warmupSufficient)
                    {
                        snap.ConditionedWindowUnavailable = true;
                        snap.UnavailableReason = PlanarMeasurementUnavailableReason.FilterWarmup;
                        snap.Min = snap.Max = snap.Vpp = snap.Mean = snap.Rms = snap.AcRms = double.NaN;
                        return snap;
                    }
                    if (needSliceProcessing)
                    {
                        if (scratch.Slice == null || scratch.Slice.Length < condLen)
                            scratch.Slice = new double[allocCond];
                        int outLen;
                        int outValid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                            conditioned, condLen, acquireMode, d, avgCount, scratch.Slice, out outLen);
                        if (outValid <= 0 || outLen <= 0)
                        {
                            snap.HasData = false;
                            snap.UnavailableReason = PlanarMeasurementUnavailableReason.NoValidProcessedSamples;
                            snap.ValidSamples = 0;
                            snap.Min = snap.Max = snap.Vpp = snap.Mean = snap.Rms = snap.AcRms = double.NaN;
                            return snap;
                        }
                        snap.ValidSamples = outValid;
                        RecomputeMomentsFromConditionedSlice(scratch.Slice, outLen, ref snap);
                        if (snap.Vpp <= 1e-12 || outValid < 4) return snap;
                        // Envelope is a rolling extrema representation, not
                        // a uniformly sampled source waveform. Its artificial
                        // min/max transitions must not be published as source
                        // frequency, duty, or edge counts.
                        if (acquireMode == AcquireMode.Envelope) return snap;
                        TryExtractTimingFromSlice(scratch.Slice, outLen, effFs, snap.Min, snap.Max, scratch.Rising, scratch.Falling, ref snap);
                        return snap;
                    }
                    RecomputeMomentsFromConditionedSlice(conditioned, condLen, ref snap);
                }
                if (snap.Vpp <= 1e-12 || agg.ValidCount < 4) return snap;

                // Edge intervals cannot span a missing region or a sample-rate change.
                long timingStart = windowStartG;
                if (endingSegment.StartIndex > timingStart)
                    timingStart = endingSegment.StartIndex;
                for (int i = gaps.Count - 1; i >= 0; i--)
                {
                    GapInterval gap = gaps[i];
                    if (gap.StartG > windowEndG) continue;
                    if (gap.EndG > timingStart) timingStart = gap.EndG;
                    break;
                }
                if (timingStart > windowEndG) return snap;
                long timingLength = windowEndG - timingStart + 1L;
                int tailLen = (int)Math.Min(timingLength, (long)FastContiguousSliceCap);
                long tailStart = windowEndG - tailLen + 1L;
                int allocSlice = tailLen > 4096 ? FastContiguousSliceCap : tailLen;
                if (scratch.Slice == null || scratch.Slice.Length < tailLen)
                    scratch.Slice = new double[allocSlice];
                double[] slice = scratch.Slice;
                if (conditioned != null)
                    Array.Copy(conditioned, (int)(tailStart - windowStartG), slice, 0, tailLen);
                else
                    PlanarConditioningTracker.ReadConditionedWindow(
                        store, planeChannel, tailStart, tailLen, displayMap, false, fs, slice, 0);

                if (TryExtractTimingFromSlice(slice, tailLen, effFs, snap.Min, snap.Max, scratch.Rising, scratch.Falling, ref snap)) return snap;
                if (timingLength > FastContiguousSliceCap && !needSliceProcessing)
                {
                    if (scratch.BlockBuf == null || scratch.BlockBuf.Length < SimdEnvelopePyramid.L0Size + 1)
                        scratch.BlockBuf = new double[SimdEnvelopePyramid.L0Size + 1];
                    TryExtractTimingViaPyramidDescent(store, planeChannel, timingStart, windowEndG, effFs, displayMap, agg.MinRaw, agg.MaxRaw, gaps, scratch.Rising, scratch.Falling, scratch.BlockBuf, ref snap);
                }

                return snap;
            }
            finally
            {
                if (ownsScratch) scratch.InUse = false;
            }
        }

        private static void RecomputeMomentsFromConditionedSlice(double[] slice, int length, ref PlanarMeasurementSnapshot snap)
        {
            double mn = double.PositiveInfinity;
            double mx = double.NegativeInfinity;
            double sum = 0.0;
            double sq = 0.0;
            long cnt = 0L;
            for (int i = 0; i < length; i++)
            {
                double v = slice[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < mn) mn = v;
                if (v > mx) mx = v;
                sum += v;
                sq += v * v;
                cnt++;
            }
            if (cnt > 0)
            {
                snap.Min = mn;
                snap.Max = mx;
                snap.Vpp = mx - mn;
                snap.Mean = sum / cnt;
                snap.Rms = Math.Sqrt(sq / cnt);
                double variance = (sq / cnt) - snap.Mean * snap.Mean;
                snap.AcRms = Math.Sqrt(variance > 0.0 ? variance : 0.0);
            }
        }

        private static bool TryExtractTimingFromSlice(
            double[] y,
            int sampleCount,
            double fs,
            double yMin,
            double yMax,
            List<double> rising,
            List<double> falling,
            ref PlanarMeasurementSnapshot snap)
        {
            double vpp = yMax - yMin;
            if (!(vpp > 1e-12) || sampleCount < 2) return false;

            double mid = 0.5 * (yMin + yMax);
            double hyst = 0.05 * vpp;
            double armLow = mid - hyst;
            double armHigh = mid + hyst;
            double v10 = yMin + 0.10 * vpp;
            double v90 = yMin + 0.90 * vpp;

            rising.Clear();
            falling.Clear();
            double riseSum = 0.0;
            int riseCount = 0;
            double fallSum = 0.0;
            int fallCount = 0;

            int state = 0; // -1 armed below armLow, +1 armed above armHigh
            double tCross10 = double.NaN;
            double tCross90 = double.NaN;

            for (int i = 1; i < sampleCount; i++)
            {
                double prev = y[i - 1];
                double cur = y[i];
                if (double.IsNaN(prev) || double.IsNaN(cur) || double.IsInfinity(prev) || double.IsInfinity(cur))
                {
                    state = 0;
                    tCross10 = double.NaN;
                    tCross90 = double.NaN;
                    rising.Clear();
                    falling.Clear();
                    riseSum = fallSum = 0.0;
                    riseCount = fallCount = 0;
                    continue;
                }

                if (state == 0)
                {
                    if (cur <= armLow) state = -1;
                    else if (cur >= armHigh) state = 1;
                }

                // Track 10% and 90% crossings for rise/fall metrology
                if (prev < v10 && cur >= v10 && cur > prev)
                {
                    tCross10 = (i - 1) + (v10 - prev) / (cur - prev);
                }
                if (prev <= v90 && cur >= v90 && cur > prev && !double.IsNaN(tCross10))
                {
                    double t90 = (i - 1) + (v90 - prev) / (cur - prev);
                    if (t90 >= tCross10)
                    {
                        riseSum += (t90 - tCross10) / fs;
                        riseCount++;
                    }
                    tCross10 = double.NaN;
                }

                if (prev > v90 && cur <= v90 && prev > cur)
                {
                    tCross90 = (i - 1) + (prev - v90) / (prev - cur);
                }
                if (prev >= v10 && cur <= v10 && prev > cur && !double.IsNaN(tCross90))
                {
                    double t10 = (i - 1) + (prev - v10) / (prev - cur);
                    if (t10 >= tCross90)
                    {
                        fallSum += (t10 - tCross90) / fs;
                        fallCount++;
                    }
                    tCross90 = double.NaN;
                }

                if (state == -1 && cur >= armHigh)
                {
                    // Walk back to exact mid crossing in this monotonic transition
                    double cross = FindBackwardsMidCrossing(y, i, mid, true);
                    // Keep recent edges, not the first 256 in the slice. A
                    // high-frequency prefix must not hide a changed or stopped
                    // signal at the live end of the window.
                    if (rising.Count == MaxTrackedCrossings)
                        rising.RemoveRange(0, MaxTrackedCrossings / 2);
                    rising.Add(cross);
                    state = 1;
                }
                else if (state == 1 && cur <= armLow)
                {
                    double cross = FindBackwardsMidCrossing(y, i, mid, false);
                    if (falling.Count == MaxTrackedCrossings)
                        falling.RemoveRange(0, MaxTrackedCrossings / 2);
                    falling.Add(cross);
                    state = -1;
                }
            }

            if (rising.Count < 2)
            {
                return false;
            }

            int cycles = rising.Count - 1;
            double totalSamplesSpan = rising[rising.Count - 1] - rising[0];
            if (!(totalSamplesSpan > 0.0))
            {
                return false;
            }

            double avgPeriodSamples = totalSamplesSpan / cycles;
            // Do not keep reporting an old oscillation after the input goes
            // flat. As with the legacy live meter, require a recent edge.
            if (sampleCount - 1 - rising[rising.Count - 1] > 3.0 * avgPeriodSamples)
                return false;
            snap.PeriodSeconds = avgPeriodSamples / fs;
            snap.FrequencyHz = fs / avgPeriodSamples;

            // Duty cycle from paired rising -> falling -> rising intervals
            double highSum = 0.0;
            int dutyCycles = 0;
            int fIdx = 0;
            for (int r = 0; r < rising.Count - 1; r++)
            {
                double r0 = rising[r];
                double r1 = rising[r + 1];
                while (fIdx < falling.Count && falling[fIdx] <= r0) fIdx++;
                if (fIdx < falling.Count && falling[fIdx] < r1)
                {
                    highSum += (falling[fIdx] - r0) / (r1 - r0);
                    dutyCycles++;
                }
            }
            if (dutyCycles > 0)
            {
                snap.DutyCyclePercent = 100.0 * (highSum / dutyCycles);
            }
            if (riseCount > 0)
            {
                snap.RiseTimeSeconds = riseSum / riseCount;
                snap.RiseEdgeCount = riseCount;
            }
            if (fallCount > 0)
            {
                snap.FallTimeSeconds = fallSum / fallCount;
                snap.FallEdgeCount = fallCount;
            }
            return true;
        }

        private static double FindBackwardsMidCrossing(double[] y, int triggerIdx, double mid, bool rising)
        {
            for (int k = triggerIdx; k >= 1 && k > triggerIdx - 1024; k--)
            {
                double a = y[k - 1];
                double b = y[k];
                if (double.IsNaN(a) || double.IsNaN(b)) break;
                if (rising && a <= mid && b >= mid && b > a)
                {
                    return (k - 1) + (mid - a) / (b - a);
                }
                if (!rising && a >= mid && b <= mid && a > b)
                {
                    return (k - 1) + (a - mid) / (a - b);
                }
            }
            return triggerIdx;
        }

        private static void TryExtractTimingViaPyramidDescent(
            PlanarAcquisitionStore store,
            int planeChannel,
            long windowStartG,
            long windowEndG,
            double fs,
            ChannelLinearMap displayMap,
            double rawMin,
            double rawMax,
            GapLedgerSnapshot gaps,
            List<double> risingG,
            List<double> fallingG,
            double[] blockBuf,
            ref PlanarMeasurementSnapshot snap)
        {
            double rawSpan = rawMax - rawMin;
            if (!(rawSpan > 0.0)) return;

            double midRaw = 0.5 * (rawMin + rawMax);
            double hystRaw = 0.05 * rawSpan;
            double rawLow = midRaw - hystRaw;
            double rawHigh = midRaw + hystRaw;
            bool inverted = displayMap.Slope < 0.0;

            long startB0 = windowStartG >> SimdEnvelopePyramid.L0Shift;
            long endB0 = windowEndG >> SimdEnvelopePyramid.L0Shift;

            risingG.Clear();
            fallingG.Clear();
            int state = 0; // -1 = below rawLow, +1 = above rawHigh
            ChannelLinearMap rawIdentity = ChannelLinearMap.Identity(16);

            long curB0 = startB0;
            while (curB0 <= endB0 && risingG.Count < 32)
            {
                // Skip large non-crossing pyramid subtrees in O(1)!
                int skipLevel = 0;
                for (int lv = SimdEnvelopePyramid.LevelCount - 1; lv >= 1; lv--)
                {
                    int relShift = lv * SimdEnvelopePyramid.RadixShift;
                    long step = 1L << relShift;
                    if ((curB0 & (step - 1L)) == 0L && curB0 + step - 1L <= endB0
                        && (curB0 << SimdEnvelopePyramid.L0Shift) >= windowStartG
                        && ((curB0 + step) << SimdEnvelopePyramid.L0Shift) - 1L <= windowEndG)
                    {
                        PyramidAggregate pAgg;
                        if (store.TryReadPyramidBucket(planeChannel, lv, curB0 >> relShift, out pAgg) && pAgg.HasValid && !pAgg.HasGap)
                        {
                            bool staysLow = state == -1 && pAgg.MaxRaw < rawHigh;
                            bool staysHigh = state == 1 && pAgg.MinRaw > rawLow;
                            if (staysLow || staysHigh)
                            {
                                skipLevel = lv;
                                break;
                            }
                        }
                    }
                }

                if (skipLevel > 0)
                {
                    curB0 += (1L << (skipLevel * SimdEnvelopePyramid.RadixShift));
                    continue;
                }

                long blkStartG = curB0 << SimdEnvelopePyramid.L0Shift;
                PyramidAggregate l0;
                bool canSkipL0 = false;
                if (blkStartG >= windowStartG && blkStartG + SimdEnvelopePyramid.L0Size - 1L <= windowEndG
                    && store.TryReadPyramidBucket(planeChannel, 0, curB0, out l0) && l0.HasValid && !l0.HasGap)
                {
                    if (state == -1 && l0.MaxRaw < rawHigh) canSkipL0 = true;
                    else if (state == 1 && l0.MinRaw > rawLow) canSkipL0 = true;
                    else if (state == 0 && l0.MaxRaw <= rawLow) { state = -1; canSkipL0 = true; }
                    else if (state == 0 && l0.MinRaw >= rawHigh) { state = 1; canSkipL0 = true; }
                }

                if (!canSkipL0)
                {
                    long readFrom = blkStartG > windowStartG ? blkStartG - 1L : windowStartG;
                    int readLen = (int)(Math.Min(windowEndG, blkStartG + SimdEnvelopePyramid.L0Size - 1L) - readFrom + 1L);
                    if (readLen > 0)
                    {
                        if (gaps.IntersectsInclusive(readFrom, readFrom + readLen - 1L))
                        {
                            state = 0;
                            risingG.Clear();
                            fallingG.Clear();
                        }
                        else
                        {
                            store.CopyCalibratedWindow(planeChannel, readFrom, readLen, rawIdentity, blockBuf, 0);
                            for (int i = 0; i < readLen; i++)
                            {
                                double r = blockBuf[i];
                                if (double.IsNaN(r) || double.IsInfinity(r))
                                {
                                    state = 0;
                                    risingG.Clear();
                                    fallingG.Clear();
                                    continue;
                                }
                                if (state == 0)
                                {
                                    if (r <= rawLow) state = -1;
                                    else if (r >= rawHigh) state = 1;
                                }
                                else if (state == -1 && r >= rawHigh)
                                {
                                    double prevR = i > 0 ? blockBuf[i - 1] : r;
                                    double frac = (r > prevR && prevR <= midRaw && r >= midRaw) ? (midRaw - prevR) / (r - prevR) : 1.0;
                                    double crossG = (readFrom + i - 1) + frac;
                                    if (!inverted) risingG.Add(crossG);
                                    else fallingG.Add(crossG);
                                    state = 1;
                                }
                                else if (state == 1 && r <= rawLow)
                                {
                                    double prevR = i > 0 ? blockBuf[i - 1] : r;
                                    double frac = (prevR > r && prevR >= midRaw && r <= midRaw) ? (prevR - midRaw) / (prevR - r) : 1.0;
                                    double crossG = (readFrom + i - 1) + frac;
                                    if (!inverted) fallingG.Add(crossG);
                                    else risingG.Add(crossG);
                                    state = -1;
                                }
                            }
                        }
                    }
                }
                curB0++;
            }

            // Reaching the bounded edge cap before the end leaves later
            // edges and nonfinite samples unexamined. Such a partial scan
            // cannot establish a current period or a continuous tail.
            if (curB0 <= endB0) return;
            if (risingG.Count >= 2)
            {
                double spanSamples = risingG[risingG.Count - 1] - risingG[0];
                int cyc = risingG.Count - 1;
                if (spanSamples > 0.0)
                {
                    double periodSamples = spanSamples / cyc;
                    // The bounded descent can stop after 32 old crossings.
                    // Refuse stale results rather than report an early burst
                    // as if it still described the end of the window.
                    if (windowEndG - risingG[risingG.Count - 1] > 3.0 * periodSamples)
                        return;
                    snap.PeriodSeconds = periodSamples / fs;
                    snap.FrequencyHz = fs / periodSamples;

                    double highSum = 0.0;
                    int dutyCount = 0;
                    int fi = 0;
                    for (int r = 0; r < risingG.Count - 1; r++)
                    {
                        double r0 = risingG[r];
                        double r1 = risingG[r + 1];
                        while (fi < fallingG.Count && fallingG[fi] <= r0) fi++;
                        if (fi < fallingG.Count && fallingG[fi] < r1)
                        {
                            highSum += (fallingG[fi] - r0) / (r1 - r0);
                            dutyCount++;
                        }
                    }
                    if (dutyCount > 0)
                    {
                        snap.DutyCyclePercent = 100.0 * (highSum / dutyCount);
                    }
                }
            }
        }

        internal static PlanarMeasurementSnapshot CreateUnavailableSnapshot(
            PlanarMeasurementUnavailableReason reason, long windowStartG, long windowEndG)
        {
            PlanarMeasurementSnapshot s = CreateEmpty();
            s.ConditionedWindowUnavailable = true;
            s.UnavailableReason = reason;
            s.WindowStartG = windowStartG;
            s.WindowEndG = windowEndG;
            s.RawWindowSamples = windowEndG >= windowStartG ? windowEndG - windowStartG + 1L : 0L;
            s.Min = s.Max = s.Vpp = s.Mean = s.Rms = s.AcRms = double.NaN;
            return s;
        }

        internal static PlanarMeasurementSnapshot CreateEmpty()
        {
            PlanarMeasurementSnapshot s = new PlanarMeasurementSnapshot();
            s.HasData = false;
            s.HasDiscontinuity = false;
            s.WindowStartG = -1L;
            s.WindowEndG = -1L;
            s.ValidSamples = 0L;
            s.RailCodeStatsAvailable = false;
            s.RailCodeHitCount = 0L;
            s.RailCodeLowHitCount = 0L;
            s.RailCodeHighHitCount = 0L;
            s.RailCodeValidSamples = 0L;
            s.RailCodeHitFraction = double.NaN;
            s.RailCodeLowHitFraction = double.NaN;
            s.RailCodeHighHitFraction = double.NaN;
            s.RailCodeSaturated = false;
            s.SampleRateHz = 0.0;
            s.Min = 0.0;
            s.Max = 0.0;
            s.Vpp = 0.0;
            s.Mean = 0.0;
            s.Rms = 0.0;
            s.AcRms = 0.0;
            s.FrequencyHz = double.NaN;
            s.PeriodSeconds = double.NaN;
            s.DutyCyclePercent = double.NaN;
            s.RiseTimeSeconds = double.NaN;
            s.FallTimeSeconds = double.NaN;
            s.RiseEdgeCount = 0;
            s.FallEdgeCount = 0;
            return s;
        }
    }
}
