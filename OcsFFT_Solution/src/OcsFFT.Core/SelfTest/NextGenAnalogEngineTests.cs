using System;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Runtime.Intrinsics.X86;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Storage;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.Core
{
    internal static class NextGenAnalogEngineTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Oscilloscope / planar acquisition primitives");
            CheckRetentionPlanner();
            CheckIntegerKernels();
            CheckPublicationAndGaps();
            CheckFrozenRenderBoundary();
            CheckRetentionAndCalibration();
            CheckConcurrentSnapshots();
            CheckSynchronizedFolds();
            CheckSynchronizedFoldOracle();
            CheckPlanarDisplayFrameBuilder();
            CheckConcurrentPlanarDisplayFrames();
            CheckDirectDisplaySettings();
            CheckDirectPlanarProcessingModesAndMath();
            CheckAuditAxisBoundsAndDisplay();
            CheckAuditDenseDisplayAndBandwidth();
            CheckSynchronizedDisplayPoints();
            CheckSynchronizedHardwareFrameCopy();
            CheckConcurrentDisplayPoints();
            CheckPlanarStandaloneOverviewAndRetainedBounds();
            CheckSynchronizedChannelAlignedSkip();
            CheckPlanarFftTapContiguousConditionedAndGapSafe();
            CheckPlanarFftProcessingAndMsoInterleavings();
            CheckPlanarMsoRateTransitionDuringRead();
            CheckPlanarMsoContinuousAppendDuringRead();
            CheckPlanarMsoFrozenProcessingMatrix();
            CheckPlanarFrozenHighRateBaselineOracle();
            CheckPlanarMsoConcurrentAcAppend();
            CheckPlanarFftHistoricalAcBoundary();
            CheckFrozenConditioningBoundaryValidation();
            CheckPlanarMsoUnequalBuffersAndNonfinite();
            CheckPlanarMsoCapacityAndModeMatrix();
            CheckPlanarFftConfigEpochs();
            CheckPlanarFftEpochCollision();
            CheckPlanarFftEpochOwnershipAndTransitions();
            CheckPlanarFftDelayedEpochObservation();
            CheckPlanarFftEpochEvictionContract();
            CheckPlanarFftEpochThreadInterleaving();
            CheckPlanarTapChannelArrayOwnership();
            CheckPlanarFftConcurrentProcessing();
            CheckPlanarStftTapContiguousGapsRateBreaksAndWrapLag();
            CheckStftPartialRateBoundaryProgress();
            CheckStftRetentionAndSeamAccounting();
            CheckStftBoundaryValidationInterleavings();
            CheckStftProcessingEpochInterleaving();
            CheckStftProcessingEpochBoundaryPaths();
            CheckStftConcurrentProcessingHeads();
            CheckStftFrontendSeamDoesNotJoin();
            CheckStftChannelEpochContract();
            CheckStftChannelEpochGapInterleavings();
            CheckStftEpochRetainedRangeOnEviction();
            CheckStftEpochContinuousFeedParity();
            CheckStftFrozenAcConditioning();
            CheckStftFrozenAcProcessingMatrix();
            CheckStftAcGapBoundary();
            CheckStftFrontendAba();
            CheckStftCalibrationReadInterleaving();
            CheckStftEpochNonfiniteHole();
            CheckPlanarTapFrontEndInputRate();
            CheckStftBudgetedFeedFramesZeroAllocParity();
            CheckStftFailureAtomicity();
            CheckStftGapOverflow();
            CheckStftSinkFailureRetirement();
            CheckStftSinkAliasing();
            CheckStftExclusiveOperation();
            CheckStftNearLongLimit();
            CheckStftHugeGapMaterialization();
            CheckStftFiniteMagnitudeOverflow();
            CheckStftFailureAndGapParityMatrix();
            CheckStftIndependentGridOracle();
            CheckStftSinkSteadyAllocation();
            CheckM6PyramidCompletenessAndContinuousTailCopy();
            CheckPlanarDisplayFrameBuilderSkewAndExactEndFftTap();
            CheckPlanarStftSharedEndAndSynchronizedMsoTap();
            CheckRateEpochLogLastFirstSample();
            CheckSynchronizedPairSnapshot();
            CheckPhaseDriftIsNamedOnRefusal();
            CheckPlanarCursor();
            CheckEstimatedIndexProvenance();
            CheckIndependentClockRefusal();
            CheckSessionDisposeInFlight();
            CheckSessionFaultContainment();
            CheckPlanarStreamTaps();
            CheckPlanarOversizedFrameRetention();
            CheckPlanarTriggered();
            CheckDirectPlanarTriggerCurrentMap();
            CheckDirectPlanarEdgeParity();
            CheckDirectPlanarEdgeRateBoundary();
            CheckDirectPlanarEdgeHighIndex();
            CheckSynchronizedTriggerReadEpochs();
            CheckSinglePlaneRateEpochReads();
            CheckSinglePlaneRateParityAndSource();
            CheckDirectProcessingGroupBoundaries();
            CheckConditionedWindowFiniteCountIsNotLength();
            CheckPlanarSynchronizedReader();
            CheckPlanarLiveReadOnlyTap();
            CheckPowerStreamProcessor();
            CheckPowerLaboratoryStreamProcessor();
            CheckPlanarOwnedExactShortReads();
            CheckOwnedReadInterleavings();
            CheckOwnedReadWriterProgress();
            CheckOwnedStoreFormats();
            CheckPlanarBorrowedReader();
            CheckPlanarBorrowedShortReads();
            CheckPlanarRollingProcessor();
            CheckPlanarRollingDecimatorScratch();
            CheckPlanarRollingReadParity();
            CheckLargeSynchronizedRead();
            CheckAggregateOwnedAssembly();
            CheckAggregateReferenceParity();
            CheckPlanarCaptureWindowPrimitive();
            CheckChunkedPlanarCaptureWindow();
            CheckChunkedPlanarCaptureInterleavings();
            CheckPlanarAdvancedTriggerScanner();
            CheckLargePlanarAdvancedTrigger();
            CheckPlanarAdvancedTriggerRunner();
            CheckPlanarTriggerPacedRearm();
            CheckPlanarAcPacedRearm();
            CheckPlanarGapRecoveryPaired();
            CheckPlanarGapRecoveryRepeated();
            CheckPlanarOutputRateEstimate();
            CheckPlanarIngressProgress();
            CheckPlanarConsumerProgress();
            CheckPlanarPersistenceBudget();
            CheckPlanarAdvancedTriggerParity();
            CheckPlanarAdvancedPendingFailures();
            CheckPlanarAdvancedIrrecoverableFailures();
            CheckTriggerEvictionBeforeFirstScan();
            CheckTriggerDiagnosticsMidScanEviction();
            CheckMixedWidthPlanar();
            CheckNormalizedByteRecording();
            CheckPlanarConditioning();
            CheckConditioningEpochIsolation();
            CheckConditioningFrontendBoundary();
            CheckConditioningEvictionFrontier();
            CheckConditioningPostAcChanges();
            CheckConditioningStreamingTransitionContract();
            CheckConditioningOverflowRecovery();
            CheckConditioningNullAndMapOverflow();
            CheckConditioningNonFiniteSuffix();
            CheckConditioningRandomGapOracle();
            CheckConditioningGapTapIntegration();
            CheckConditioningLargeGapSuffixAndAppend();
            CheckConditioningGapValidationInterleavings();
            CheckConditioningValidationInterleavings();
            CheckConditioningConcurrentReaders();
            CheckSessionAndFftConditioningEpochs();
            CheckPlanarRecording();
            CheckPlanarRecordingRejectedTail();
            CheckApproximateRecordingRoundTrip();
            CheckApproximateRecordTail();
            CheckApproximateRawPlanarRecorder();
            CheckPlanarSessionFaultIsolation();
            CheckDrainStageProfiler();
            CheckSegmentExtremaOracle();
            CheckExactExtremaOracle();
            CheckProfiledMeasurementParity();
            CheckFaultContainmentAndClockCapacity();
            CheckHighRateFilterWarmup();
            CheckRandomGapRanges();
            CheckLargeGapRange();
            CheckGapCapacity();
            CheckGapSnapshotPublication();
            CheckScopeDataTrace();
            CheckMeasurementHonesty();
            CheckRailCodeMetrics();
            CheckRailSplitCounts();
            CheckRailHitDetection();
            CheckPlanarMeasurementBoundaries();
            CheckSynchronizedMeasurementWindows();
            CheckMeasurementBatchTask9();
            CheckProcessedMeasurementAvailability();
            CheckRawDiagnosticGapLedger();
            CheckPlanarMeasurementTimingFreshness();
            CheckFastMetricsParityAndEdges();
            CheckDeepRecordRoundTrip();
            CheckConcurrentRecorderClose();
            CheckSessionRecordFormats();
            CheckSessionRecordInvalidAndGround();
            CheckSyntheticSession();
            CheckSyntheticHighRateAndLimits();
            CheckSyntheticRetirement();
        }

        private static void CheckRetentionPlanner()
        {
            var small = PlanarRetentionPlanner.Choose(2, SampleCodeFormat.Int16, 65536, PlanarRetentionPlanner.DefaultPayloadBudgetBytes);
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            long slots = 0;
            for (int level = 0; level < SimdEnvelopePyramid.LevelCount; level++)
                slots += store.GetPyramid(0).LevelCapacity(level);
            long pages = store.RetentionCapacitySamples / PlanarAcquisitionStore.PageSamples;
            long expected = 2 * (store.RetentionCapacitySamples * 2 + slots * 37 + SimdEnvelopePyramid.L0Size * 2)
                + pages * (8 + 2 * 8) + SimdEnvelopePyramid.L0Size;
            SelfTestHost.Check(small.CapacitySamples == store.RetentionCapacitySamples && small.EstimatedPayloadBytes == expected,
                "planar retention estimate matches actual integer pyramid capacities");
            var wide = PlanarRetentionPlanner.Choose(4, SampleCodeFormat.Float64, 1L << 24, PlanarRetentionPlanner.DefaultPayloadBudgetBytes);
            var narrow = PlanarRetentionPlanner.Choose(4, SampleCodeFormat.Int8, 1L << 24, PlanarRetentionPlanner.DefaultPayloadBudgetBytes);
            SelfTestHost.Check(wide.LimitedByBudget && wide.EstimatedPayloadBytes <= PlanarRetentionPlanner.DefaultPayloadBudgetBytes
                && narrow.CapacitySamples >= wide.CapacitySamples,
                "planar retention respects payload budget and sample width");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
                { PlanarRetentionPlanner.Choose(1, SampleCodeFormat.Float64, 65536, 1); },
                "planar retention refuses a budget below the minimum ring");
        }

        private static void CheckIntegerKernels()
        {
            if (!Avx2.IsSupported || !Sse41.IsSupported)
            {
                SelfTestHost.Check(true, "AVX2 comparison skipped on unsupported CPU");
                return;
            }
            Random random = new Random(62193);
            bool same = true;
            for (int iteration = 0; iteration < 2048 && same; iteration++)
            {
                short[] wide = new short[64];
                sbyte[] narrow = new sbyte[64];
                for (int i = 0; i < 64; i++)
                {
                    wide[i] = (short)random.Next(short.MinValue, 32768);
                    narrow[i] = (sbyte)random.Next(-128, 128);
                    if (iteration == 0) wide[i] = short.MinValue;
                }
                short min1, max1, min2, max2;
                long sum1, sum2;
                ulong sq1, sq2;
                int railLow1, railHigh1, railLow2, railHigh2;
                SimdEnvelopePyramid.FoldBlock64Int16Scalar(wide, short.MinValue, 32752,
                    out min1, out max1, out sum1, out sq1, out railLow1, out railHigh1);
                SimdEnvelopePyramid.FoldBlock64Int16Avx2(wide, short.MinValue, 32752,
                    out min2, out max2, out sum2, out sq2, out railLow2, out railHigh2);
                same = min1 == min2 && max1 == max2 && sum1 == sum2 && sq1 == sq2
                    && railLow1 == railLow2 && railHigh1 == railHigh2;
                SimdEnvelopePyramid.FoldBlock64Int8Scalar(narrow, out min1, out max1, out sum1, out sq1, out railLow1, out railHigh1);
                SimdEnvelopePyramid.FoldBlock64Int8Avx2(narrow, out min2, out max2, out sum2, out sq2, out railLow2, out railHigh2);
                same = same && min1 == min2 && max1 == max2 && sum1 == sum2 && sq1 == sq2
                    && railLow1 == railLow2 && railHigh1 == railHigh2;
            }
            SelfTestHost.Check(same, "integer AVX2 envelopes match scalar, including full-scale negative codes");
        }

        private static PlanarFrameGroup Frame(long first, int count, double rate)
        {
            short[][] planes = new short[2][] { new short[count], new short[count] };
            for (int i = 0; i < count; i++)
            {
                planes[0][i] = (short)(first + i);
                planes[1][i] = (short)(1000 + first + i);
            }
            return new PlanarFrameGroup
            {
                FirstSampleIndex = first,
                SampleCount = count,
                SampleRateHz = rate,
                Format = SampleCodeFormat.Int16,
                Int16Planes = planes
            };
        }

        private static void CheckSynchronizedHardwareFrameCopy()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Float64, 65536, null);
            var map0 = ChannelLinearMap.Identity(16); map0.Slope = 2; map0.Intercept = 1;
            var invalid = ChannelLinearMap.Invalid("V");
            var maps = new ChannelLinearMap[] { map0, invalid };
            bool ok = store.AppendFrameGroup(new PlanarFrameGroup {
                FirstSampleIndex = 0, SampleCount = 3, SampleRateHz = 1000,
                Format = SampleCodeFormat.Float64, LinearMaps = maps,
                Float64Planes = new double[][] { new double[] { 1, double.NaN, double.PositiveInfinity }, new double[] { 7, 8, 9 } }
            });
            ok = store.AppendFrameGroup(new PlanarFrameGroup {
                FirstSampleIndex = 5, SampleCount = 2, SampleRateHz = 1000,
                Format = SampleCodeFormat.Float64, LinearMaps = maps,
                Float64Planes = new double[][] { new double[] { 4, -3 }, new double[] { 1, 2 } }
            }) && ok;
            var snap = store.CaptureSnapshot();
            var resultMaps = new ChannelLinearMap[2];
            var values = new double[][] { new double[8], new double[8] };
            for (int ch = 0; ch < 2; ch++)
                for (int i = 0; i < 8; i++) values[ch][i] = 12345;
            ok = store.TryCopySynchronizedHardwareFrame(snap, 0, 7, resultMaps, values) && ok;
            ok = ok && resultMaps[0].IsValid && !resultMaps[1].IsValid
                && values[0][0] == 3 && values[0][5] == 9 && values[0][6] == -5;
            for (int i = 1; i < 5; i++) ok = ok && double.IsNaN(values[0][i]);
            for (int i = 0; i < 7; i++) ok = ok && double.IsNaN(values[1][i]);
            ok = ok && values[0][7] == 12345 && values[1][7] == 12345;
            store.Reset(true);
            ok = !store.TryCopySynchronizedHardwareFrame(snap, 0, 7, resultMaps, values) && ok;
            for (int ch = 0; ch < 2; ch++)
            {
                ok = ok && !resultMaps[ch].IsValid && values[ch][7] == 12345;
                for (int i = 0; i < 7; i++) ok = ok && double.IsNaN(values[ch][i]);
            }
            SelfTestHost.Check(ok, "hardware frame copy overwrites all positions, preserves gaps and clears stale outputs");
        }

        private static void CheckFrozenRenderBoundary()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 1, 1.0));
            PlanarStoreSnapshot pass = store.CaptureSnapshot();
            store.AppendFrameGroup(Frame(1, 1, 2.0));
            store.AppendFrameGroup(Frame(5, 1, 2.0));
            PlanarStoreSnapshot next = store.CaptureSnapshot();
            bool ok = pass.IsSeeded && pass.FirstValidG == 0 && pass.PublishedG == 1
                && pass.SampleRateHz == 1.0 && pass.Gaps.Count == 0
                && pass.TimeAxis.SecondsAt(0) == 0.0 && pass.TimeAxis.SecondsAt(2) == 2.0
                && next.PublishedG == 6 && next.SampleRateHz == 2.0 && next.Gaps.Count == 1
                && next.TimeAxis.SecondsAt(2) == 1.5;
            SelfTestHost.Check(ok, "one frozen publication boundary and axis survive later frames, rate changes and gaps");
        }

        private static void CheckRetentionAndCalibration()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            var otherStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            bool ok = typeof(PlanarAcquisitionStore).GetMethod("IsSnapshotStillRetained") != null
                && !store.IsSnapshotStillRetained(store.CaptureSnapshot());
            ok = store.AppendFrameGroup(Frame(0, 131072, 1000)) && ok;
            var old = store.CaptureSnapshot();
            double[] pair = new double[2];
            ok = ok && store.IsSnapshotStillRetained(old) && !otherStore.IsSnapshotStillRetained(old)
                && store.TryReadSynchronizedRaw(old, 0, pair) && pair[0] == 0 && pair[1] == 1000;
            store.AppendFrameGroup(Frame(131072, 1, 1000));
            var current = store.CaptureSnapshot();
            var aggregate = store.QueryExactRange(0, 0, 131072, null);
            ok = ok && current.FirstValidG == 65536
                && !store.IsSnapshotStillRetained(old) && store.IsSnapshotStillRetained(current)
                && !store.TryReadSynchronizedRaw(old, 0, pair) && double.IsNaN(pair[0])
                && store.TryReadSynchronizedRaw(old, 65536, pair)
                && aggregate.HasGap && aggregate.ValidCount == 65537;
            store.Reset(true);
            store.AppendFrameGroup(Frame(0, 1, 1000));
            ok = ok && !store.IsSnapshotStillRetained(current) && !store.TryReadSynchronizedRaw(old, 0, pair);

            var narrow = new PlanarAcquisitionStore(1, SampleCodeFormat.Int8, 65536, null);
            ChannelLinearMap map = ChannelLinearMap.Identity(16);
            map.Slope = 0.5; map.Intercept = 3;
            var frame = new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1,
                Format = SampleCodeFormat.Int8, Int16Planes = new short[][] { new short[] { -512, 768 } },
                LinearMaps = new ChannelLinearMap[] { map }
            };
            narrow.AppendFrameGroup(frame);
            var malformed = new PlanarFrameGroup
            {
                FirstSampleIndex = 2, SampleCount = 1, SampleRateHz = 1, Format = SampleCodeFormat.Int8,
                Int16Planes = new short[][] { new short[] { 513 } }, LinearMaps = new ChannelLinearMap[] { map }
            };
            ok = ok && !narrow.AppendFrameGroup(malformed) && narrow.PublishedG == 2;
            malformed.Int16ContainsSignedByteCodes = true;
            ok = ok && !narrow.AppendFrameGroup(malformed) && narrow.PublishedG == 2;
            double raw = 0.0;
            ok = ok && narrow.TryReadRawSample(0, 1, out raw) && raw == 3
                && narrow.GetHardwareMap(0).MapValue(raw) == 387;
            var narrowSnapshot = narrow.CaptureSnapshot();
            frame.FirstSampleIndex = 2;
            frame.LinearMaps[0].Slope = 1.0;
            narrow.AppendFrameGroup(frame);
            ok = ok && narrow.CalibrationTransitions == 1 && narrow.FirstValidG == 2
                && !narrow.TryReadSynchronizedRaw(narrowSnapshot, 1, new double[1])
                && narrow.TryReadRawSample(0, 3, out raw) && narrow.GetHardwareMap(0).MapValue(raw) == 771;

            var wide = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            map.Slope = 2; map.Intercept = 1;
            wide.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = 1, SampleRateHz = 1, Format = SampleCodeFormat.Int16,
                Int8Planes = new sbyte[][] { new sbyte[] { -7 } }, LinearMaps = new ChannelLinearMap[] { map }
            });
            ok = ok && wide.TryReadRawSample(0, 0, out raw) && raw == -1792
                && wide.GetHardwareMap(0).MapValue(raw) == -13;
            var oldWide = wide.CaptureSnapshot();
            map.Slope = 3;
            wide.SetHardwareMap(0, map);
            ok = ok && wide.CalibrationTransitions == 1 && wide.FirstValidG == 1
                && !wide.TryReadSynchronizedRaw(oldWide, 0, new double[1]);
            SelfTestHost.Check(ok, "page eviction, atomic multichannel snapshots, reset and code-format calibration remain consistent");
        }

        private static void CheckConcurrentSnapshots()
        {
            var source = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
            source.Open();
            var req = new AcquisitionRequest { SampleRateHz = 10000000000.0 };
            req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
            source.Configure(req);
            var session = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
            source.Start();
            Exception error = null;
            int done = 0;
            var firstPublished = new ManualResetEventSlim(false);
            var observedCheckpoint = new AutoResetEvent(false);
            int checkpoint = 0;
            long checkpointPublished = 0;
            var writer = new Thread(delegate()
            {
                try
                {
                    for (int n = 0; n < 2000; n++)
                    {
                        if (n > 0 && n % 50 == 0) source.InjectWireGap(17);
                        source.PushBurst(1024);
                        if (n == 0 || n == 200 || n == 600 || n == 1999)
                        {
                            // Ensure the reader sees retained data at several
                            // phases, including after gap injection and ring
                            // wraps. Otherwise a fast writer can invalidate all
                            // snapshots before the reader gets its first lock.
                            Volatile.Write(ref checkpointPublished, session.Store.PublishedG);
                            Volatile.Write(ref checkpoint, checkpoint + 1);
                            if (n == 0) firstPublished.Set();
                            if (!observedCheckpoint.WaitOne(10000))
                                throw new InvalidOperationException("reader did not observe checkpoint");
                        }
                    }
                }
                catch (Exception ex) { error = ex; }
                finally { Volatile.Write(ref done, 1); }
            });
            writer.IsBackground = true; writer.Start();
            bool ok = true; long checks = 0;
            int observed = 0;
            var values = new double[2];
            bool ready = firstPublished.Wait(10000);
            try
            {
                while (ready && Volatile.Read(ref done) == 0)
                {
                    var snap = session.Store.CaptureSnapshot();
                    if (!snap.IsSeeded || snap.PublishedG <= snap.FirstValidG) continue;
                    long g = snap.PublishedG - 1;
                    if (session.Store.TryReadSynchronizedRaw(snap, g, values))
                    {
                        checks++;
                        if (values[0] != SyntheticCounterDevice.ExpectedCounterInt16(g, 0)
                            || values[1] != SyntheticCounterDevice.ExpectedCounterInt16(g, 1)) ok = false;
                        int phase = Volatile.Read(ref checkpoint);
                        if (phase > observed && snap.PublishedG >= Volatile.Read(ref checkpointPublished))
                        {
                            observed = phase;
                            observedCheckpoint.Set();
                        }
                    }
                }
            }
            finally { observedCheckpoint.Set(); }
            bool joined = writer.Join(10000);
            long missing = session.Store.Gaps.TotalMissingSamples;
            long faults = session.FaultCount, rejected = session.RejectedFrames;
            ok = ok && ready && joined && error == null && checks >= 4 && observed == 4 && faults == 0
                && rejected == 0 && missing == 39 * 17;
            // Do not dispose resources still owned by a timed-out writer.
            if (joined)
            {
                session.Dispose(); source.Dispose();
                firstPublished.Dispose(); observedCheckpoint.Dispose();
            }
            SelfTestHost.Check(ok, "concurrent synchronized reads never mix channels across wraps and injected gaps",
                "ready=" + ready + " joined=" + joined + " checks=" + checks + " checkpoints=" + observed + " missing=" + missing
                + " faults=" + faults + " rejected=" + rejected + " error=" + (error == null ? "none" : error.Message));
        }

        private static void CheckAuditAxisBoundsAndDisplay()
        {
            bool ok = true;
            foreach (double rate in new[] { 1024.0, 1000000.0, 3000000.0 })
            {
                foreach (bool useBreak in new[] { false, true })
                {
                    var axis = new SharedTimeAxis(); axis.Seed(0, 1.0 / rate);
                    if (useBreak) axis.Break(997, 1.0 / (rate * 1.7));
                    var snap = axis.GetSnapshot();
                    var times = new double[4097];
                    for (int i = 0; i < times.Length; i++) times[i] = snap.SecondsAt(i);
                    for (int g = 1; g < 4095 && ok; g++)
                    {
                        foreach (double t in new[] { times[g],
                            BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(times[g]) - 1),
                            BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(times[g]) + 1),
                            (times[g - 1] + times[g]) * 0.5, (times[g] + times[g + 1]) * 0.5 })
                        {
                            long expectedAfter = 0, expectedBefore = times.Length - 1;
                            while (expectedAfter < times.Length && times[expectedAfter] < t) expectedAfter++;
                            while (expectedBefore >= 0 && times[expectedBefore] > t) expectedBefore--;
                            long after, before;
                            if (!snap.TryGetIndexAtOrAfterSeconds(t, out after)
                                || !snap.TryGetIndexAtOrBeforeSeconds(t, out before)
                                || after != expectedAfter || before != expectedBefore)
                            { ok = false; break; }
                        }
                    }
                }
            }
            var random = new Random(91761);
            for (int k = 0; k < 32 && ok; k++)
            {
                long first = random.Next(0, 300);
                double rate = Math.Pow(10, -1 + random.NextDouble() * 10);
                var varied = new SharedTimeAxis(); varied.Seed(first, 1.0 / rate);
                varied.Break(first + 31, 1.0 / (rate * 1.37));
                varied.Break(first + 89, 1.0 / (rate * 0.73));
                varied.Break(first + 199, 1.0 / (rate * 2.13));
                var snap = varied.GetSnapshot(); var values = new double[257];
                for (int i = 0; i < values.Length; i++) values[i] = snap.SecondsAt(first + i);
                for (int g = 1; g < 255 && ok; g++)
                {
                    foreach (double t in new[] { values[g], (values[g] + values[g + 1]) * .5 })
                    {
                        int lo = 0, hi = values.Length - 1;
                        while (lo < values.Length && values[lo] < t) lo++;
                        while (hi >= 0 && values[hi] > t) hi--;
                        long a, b;
                        if (!snap.TryGetIndexAtOrAfterSeconds(t, out a) || !snap.TryGetIndexAtOrBeforeSeconds(t, out b)
                            || a != first + lo || b != first + hi) { ok = false; break; }
                    }
                }
            }
            var plateauAxis = new SharedTimeAxis(); plateauAxis.Seed(9007199254740992L, 0.000001);
            var plateau = plateauAxis.GetSnapshot(); double equal = plateau.SecondsAt(9007199254740992L);
            long low, high;
            ok = ok && plateau.TryGetIndexAtOrAfterSeconds(equal, out low)
                && plateau.TryGetIndexAtOrBeforeSeconds(equal, out high)
                && low <= high && plateau.SecondsAt(low) == equal && plateau.SecondsAt(high) == equal
                && plateau.SecondsAt(low - 1) < equal && plateau.SecondsAt(high + 1) > equal;
            SelfTestHost.Check(ok, "axis inverse uses forward bounds across non-binary rates, breaks, and representable plateaus");

            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            var frame = Frame(0, 128, 1000000); frame.Int16Planes[0][31] = 1000;
            store.AppendFrameGroup(frame);
            var s = store.CaptureSnapshot();
            double[][] x = { new double[1], new double[1] }, mn = { new double[1], new double[1] }, mx = { new double[1], new double[1] };
            bool[][] has = { new bool[1], new bool[1] }, gap = { new bool[1], new bool[1] }; int[] filled = new int[2];
            bool impulse = store.TryFoldSynchronizedDisplayBuckets(s, 31, 31, s.TimeAxis.SecondsAt(31),
                s.TimeAxis.SecondsAt(32) - s.TimeAxis.SecondsAt(31),
                new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, null,
                1, x, mn, mx, has, gap, filled) && filled[0] == 1 && has[0][0] && mx[0][0] == 1000;
            SelfTestHost.Check(impulse, "forward-bound inverse retains the impulse exactly on the bucket's inclusive left edge");
        }

        private static void CheckAuditDenseDisplayAndBandwidth()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            var frame = Frame(0, 8192, 1000000);
            for (int i = 0; i < frame.SampleCount; i++)
            { frame.Int16Planes[0][i] = (short)(i % 2 == 0 ? 100 : -100); frame.Int16Planes[1][i] = (short)-frame.Int16Planes[0][i]; }
            store.AppendFrameGroup(frame);
            var maps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            var builder = new PlanarDisplayFrameBuilder(store, 2048, 256);
            PlanarDisplayFrameBuilder.FrameMode mathMode;
            int mathCount = 0;
            double[] mathX, mathY, mathMin = null, mathMax = null;
            bool[] mathHas = null, mathGap = null; string mathError;
            bool exactMath = builder.TryBuildWithProcessing(0, .0001, maps, null, null, AcquireMode.Sample, 1, 1, 1)
                && builder.TryEvaluateMath("CH1-CH2", new[] { 0, 1 }, out mathMode, out mathCount,
                    out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError)
                && mathCount > 1 && mathY[0] == 200 && mathY[1] == -200;
            SelfTestHost.Check(exactMath, "opposed-channel point math retains synchronized plus/minus 200");
            var mathBuilder = new PlanarDisplayFrameBuilder(store, 65536, 256);
            bool denseMath = mathBuilder.TryBuildWithProcessing(0, .004096, maps, null, null, AcquireMode.Sample, 1, 1, 1)
                && mathBuilder.TryEvaluateMathBuckets("CH1-CH2", new[] { 0, 1 }, 0, .004096, 256,
                    out mathMode, out mathCount, out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError)
                && mathMode == PlanarDisplayFrameBuilder.FrameMode.Envelope && mathCount == 256;
            if (denseMath)
                for (int i = 0; i < mathCount; i++)
                    denseMath &= mathHas[i] && !mathGap[i] && mathMin[i] == -200 && mathMax[i] == 200;
            SelfTestHost.Check(denseMath, "dense synchronized Math is evaluated before bucket reduction and preserves plus/minus 200");
            bool sincMath = mathBuilder.TryBuildWithProcessing(0, .004096, maps, null, null, AcquireMode.Sample, 1, 1, 4)
                && mathBuilder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                && mathBuilder.TryEvaluateMathBuckets("CH1-CH2", new[] { 0, 1 }, 0, .004096, 256,
                    out mathMode, out mathCount, out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError)
                && mathMode == PlanarDisplayFrameBuilder.FrameMode.Envelope && mathCount == 256;
            if (sincMath) sincMath = mathHas[50] && mathMin[50] < -190 && mathMax[50] > 190;
            SelfTestHost.Check(sincMath, "dense sinc Math evaluates aligned samples before bucket reduction");
            var g0 = new double[4096]; var g1 = new double[4096];
            for (int i = 0; i < g0.Length; i++) { g0[i] = (i % 2 == 0 ? 100 : -100); g1[i] = -g0[i]; }
            g0[1000] = double.NaN;
            var gapStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Float64, 65536, null);
            gapStore.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = g0.Length,
                SampleRateHz = 1000000, Format = SampleCodeFormat.Float64, Float64Planes = new[] { g0, g1 } });
            var gapBuilder = new PlanarDisplayFrameBuilder(gapStore, 65536, 256);
            bool gapMath = gapBuilder.TryBuild(0, .004096, new[] { ChannelLinearMap.Identity(64), ChannelLinearMap.Identity(64) })
                && gapBuilder.TryEvaluateMathBuckets("CH1-CH2", new[] { 0, 1 }, 0, .004096, 256,
                    out mathMode, out mathCount, out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError)
                && mathMode == PlanarDisplayFrameBuilder.FrameMode.Envelope && mathGap[62] && !mathHas[62]
                && mathHas[61] && mathMin[61] == -200 && mathMax[61] == 200;
            SelfTestHost.Check(gapMath, "dense Math buckets reject a non-finite gap without bridging adjacent values");
            g1[1500] = double.NaN;
            var unequalGapStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Float64, 65536, null);
            unequalGapStore.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = g0.Length,
                SampleRateHz = 1000000, Format = SampleCodeFormat.Float64, Float64Planes = new[] { g0, g1 } });
            var unequalGapBuilder = new PlanarDisplayFrameBuilder(unequalGapStore, 65536, 256);
            bool gapAlignment = unequalGapBuilder.TryBuildWithProcessing(0, .004096,
                    new[] { ChannelLinearMap.Identity(64), ChannelLinearMap.Identity(64) }, null, null, AcquireMode.Sample, 1, 1, 4)
                && unequalGapBuilder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                && unequalGapBuilder.HasPerChannelPoints
                && !unequalGapBuilder.TryEvaluateMath("CH1-CH2", new[] { 0, 1 }, out mathMode, out mathCount,
                    out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError)
                && mathError != null;
            SelfTestHost.Check(gapAlignment, "sinc gaps on different planes never pair equal-count but differently timed samples");
            bool peakRefused = mathBuilder.TryBuildWithProcessing(0, .0001, maps, null, null, AcquireMode.PeakDetect, 1, 1, 1)
                && mathBuilder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                && !mathBuilder.TryEvaluateMath("CH1-CH2", new[] { 0, 1 }, out mathMode, out mathCount,
                    out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError)
                && mathError != null;
            SelfTestHost.Check(peakRefused, "Math refuses per-channel peak-sorted points that lost simultaneity");
            var sourceEnv = new double[100];
            for (int i = 0; i < sourceEnv.Length; i++) sourceEnv[i] = i % 2 == 0 ? 100 : -100;
            var expectedEnv = new double[100]; int expectedEnvCount;
            PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(sourceEnv, sourceEnv.Length,
                AcquireMode.Envelope, 1, 4, expectedEnv, out expectedEnvCount);
            bool processedEnv = mathBuilder.TryBuildWithProcessing(0, .0001, maps, null, null, AcquireMode.Envelope, 1, 4, 1)
                && mathBuilder.LastBuildRoute == PlanarDisplayFrameBuilder.BuildRoute.ProcessedPoints
                && mathBuilder.Count == expectedEnvCount;
            for (int i = 0; processedEnv && i < expectedEnvCount; i++) processedEnv &= mathBuilder.Values[0][i] == expectedEnv[i];
            processedEnv &= !mathBuilder.TryEvaluateMath("CH1-CH2", new[] { 0, 1 }, out mathMode, out mathCount,
                out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError) && mathError != null;
            SelfTestHost.Check(processedEnv, "bounded Envelope uses actual rolling conditioning and refuses uncorrelated extrema Math");
            bool skewRefused = builder.TryBuild(0, .0001, maps, new[] { 0.0, .000001 })
                && builder.HasPerChannelPoints
                && !builder.TryEvaluateMath("CH1-CH2", new[] { 0, 1 }, out mathMode, out mathCount,
                    out mathX, out mathY, out mathMin, out mathMax, out mathHas, out mathGap, out mathError)
                && mathError != null;
            SelfTestHost.Check(skewRefused, "math refuses independently skewed or truncated point arrays rather than pairing array offsets");
            bool dense = false;
            try { dense = builder.TryBuildWithProcessing(0, .004096, maps, null, null, AcquireMode.Sample, 1, 1, 4)
                && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope && builder.Filled[0] > 0 && builder.Filled[1] > 0; }
            catch (Exception) { dense = false; }
            bool mathRefused = !builder.TryEvaluateMath("CH1-CH2", new[] { 0, 1 },
                out mathMode, out mathCount, out mathX, out mathY, out mathMin, out mathMax,
                out mathHas, out mathGap, out mathError)
                && mathMode == PlanarDisplayFrameBuilder.FrameMode.Empty && mathError != null;
            SelfTestHost.Check(mathRefused, "opposed-channel envelope math refuses uncorrelated extrema rather than falsely drawing zero");
            bool hires = false, mixed = true;
            try { hires = builder.TryBuildWithProcessing(0, .008192, maps, null, null, AcquireMode.HighRes, 1, 1, 1)
                && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope && builder.Filled[0] > 0; }
            catch (Exception) { hires = false; }
            foreach (double[] skew in new[] { new[] { 0.0, .0038 }, new[] { .0038, 0.0 } })
            {
                try { mixed &= builder.TryBuildWithProcessing(0, .004096, maps, null, skew, AcquireMode.Sample, 1, 1, 4)
                    && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope && builder.Filled[0] > 0 && builder.Filled[1] > 0; }
                catch (Exception) { mixed = false; }
            }
            SelfTestHost.Check(dense && hires && mixed, "dense sinc and HighRes fold once and preserve mixed dense/short planes",
                "sinc=" + dense + " highres=" + hires + " mixed=" + mixed);
            bool routes = builder.TryBuild(0, .0001, maps, null)
                && builder.LastBuildRoute == PlanarDisplayFrameBuilder.BuildRoute.RawPoints
                && builder.TryBuild(0, .004096, maps, null)
                && builder.LastBuildRoute == PlanarDisplayFrameBuilder.BuildRoute.RawPyramid
                && builder.TryBuildWithProcessing(0, .0001, maps, null, null, AcquireMode.HighRes, 1, 1, 1)
                && builder.LastBuildRoute == PlanarDisplayFrameBuilder.BuildRoute.ProcessedPoints
                && builder.TryBuildWithProcessing(0, .004096, maps, null, null, AcquireMode.Sample, 1, 1, 4)
                && builder.LastBuildRoute == PlanarDisplayFrameBuilder.BuildRoute.ProcessedBuckets;
            var largeStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            largeStore.AppendFrameGroup(Frame(0, 40000, 1000000));
            var largeBuilder = new PlanarDisplayFrameBuilder(largeStore, 2048, 256);
            routes &= largeBuilder.TryBuildWithProcessing(0, .04, maps, null, null, AcquireMode.Envelope, 1, 2, 1)
                && largeBuilder.LastBuildRoute == PlanarDisplayFrameBuilder.BuildRoute.ProcessedPyramid;
            SelfTestHost.Check(routes, "display build route diagnostic identifies points, raw pyramid, processed buckets and fallback pyramid");

            var channel = new ScopeChannel(); channel.SetSampleRate(30000000);
            channel.Configure(1, ChannelCoupling.DC, true, false);
            double[] input = { 100, -100, 100, -100 }, expected = (double[])input.Clone();
            channel.Process(input);
            bool low = true; for (int i = 0; i < input.Length; i++) low &= input[i] == expected[i];
            channel.SetSampleRate(80000000); channel.Reset();
            input = (double[])expected.Clone(); channel.Process(input);
            bool high = Math.Abs(input[0] - 100 * (1 - Math.Exp(-2 * Math.PI * ScopeChannel.BwLimitHz / 80000000))) < 1e-10;
            channel.Configure(1, ChannelCoupling.GND, true, false);
            input = new[] { 100.0, -100.0 }; channel.Process(input);
            bool ground = input[0] == 0 && input[1] == 0;
            SelfTestHost.Check(low && high && ground, "legacy BW processing matches advertised Nyquist policy and GND is zero",
                "low=" + low + " high=" + high + " ground=" + ground);
        }

        private static void CheckSynchronizedFolds()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 1024, 1024));
            var snap = store.CaptureSnapshot();
            const int count = 16;
            double[][] x = { new double[count], new double[count] };
            double[][] min = { new double[count], new double[count] };
            double[][] max = { new double[count], new double[count] };
            bool[][] has = { new bool[count], new bool[count] };
            bool[][] gap = { new bool[count], new bool[count] };
            int[] filled = new int[2];
            var maps = new ChannelLinearMap[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            bool ok = store.TryFoldSynchronizedDisplayBuckets(snap, 0, 1023, 0, 1, maps, null,
                count, x, min, max, has, gap, filled) && filled[0] == count && filled[1] == count;
            for (int i = 0; i < count; i++)
                ok = ok && has[0][i] && has[1][i] && !gap[0][i] && !gap[1][i]
                    && min[1][i] - min[0][i] == 1000 && max[1][i] - max[0][i] == 1000
                    && min[0][i] == i * 64 && max[0][i] == i * 64 + 63;
            store.AppendFrameGroup(Frame(1024, 131072, 1024));
            bool stale = store.TryFoldSynchronizedDisplayBuckets(snap, 0, 1023, 0, 1, maps, null,
                count, x, min, max, has, gap, filled);
            ok = ok && !stale && filled[0] == 0 && filled[1] == 0;
            for (int i = 0; i < count; i++) ok = ok && !has[0][i] && !has[1][i];

            store.Reset(true);
            store.AppendFrameGroup(Frame(0, 1, 1));
            snap = store.CaptureSnapshot();
            bool low = store.TryFoldSynchronizedDisplayBuckets(snap, 0, 0, 0, 1, maps, null,
                count, x, min, max, has, gap, filled);
            ok = ok && low && filled[0] > 0 && filled[1] > 0;
            SelfTestHost.Check(ok, "synchronized multi-channel folds reject evicted snapshots and publish one sample at 1 Hz");
        }

        private static void CheckSynchronizedFoldOracle()
        {
            // Compare the direct multi-channel pyramid fold against an
            // independent per-sample scan, including an index hole, a clock
            // rate seam, skew and a negative calibration slope.
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 300, 1000));
            store.AppendFrameGroup(Frame(320, 230, 1000));
            store.AppendFrameGroup(Frame(550, 450, 2000));
            var snap = store.CaptureSnapshot();
            const int count = 53;
            double[][] x = { new double[count], new double[count] };
            double[][] min = { new double[count], new double[count] };
            double[][] max = { new double[count], new double[count] };
            bool[][] has = { new bool[count], new bool[count] };
            bool[][] gap = { new bool[count], new bool[count] };
            int[] filled = new int[2];
            var maps = new ChannelLinearMap[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            maps[1].Slope = -2.0; maps[1].Intercept = 3.0;
            double[] skew = { 0.0, 0.00015 };
            var random = new Random(84219);
            bool ok = true;
            for (int test = 0; test < 100 && ok; test++)
            {
                double left = -0.1 + random.NextDouble() * 0.8;
                double width = 0.001 + random.NextDouble() * 0.8;
                if (!store.TryFoldSynchronizedDisplayBuckets(snap, 0, 999, left, width, maps, skew,
                    count, x, min, max, has, gap, filled)) { ok = false; break; }
                for (int ch = 0; ch < 2 && ok; ch++)
                {
                    int found = 0;
                    for (int b = 0; b < count && ok; b++)
                    {
                        double t0 = left + b * (width / count);
                        double t1 = t0 + width / count;
                        long a = 0, after = 0;
                        bool resolvable = snap.TimeAxis.TryGetIndexAtOrAfterSeconds(t0 - skew[ch], out a)
                            && snap.TimeAxis.TryGetIndexAtOrAfterSeconds(t1 - skew[ch], out after);
                        if (!resolvable) { ok = !has[ch][b] && !gap[ch][b]; continue; }
                        long first = Math.Max(0, a), last = Math.Min(999, after - 1);
                        bool missing = false, valid = false;
                        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                        for (long g = first; g <= last; g++)
                        {
                            double raw;
                            if (!store.TryReadRawSample(ch, g, out raw)) { missing = true; continue; }
                            double y = maps[ch].MapValue(raw);
                            lo = Math.Min(lo, y); hi = Math.Max(hi, y); valid = true;
                        }
                        bool expected = valid && !missing;
                        ok = has[ch][b] == expected && gap[ch][b] == missing;
                        if (expected) { found++; ok = ok && min[ch][b] == lo && max[ch][b] == hi; }
                    }
                    ok = ok && filled[ch] == found;
                }
            }
            SelfTestHost.Check(ok, "direct synchronized envelopes match scalar samples through holes, clock seams, skew and inverted calibration");
        }

        private static void CheckPlanarDisplayFrameBuilder()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            var map0 = ChannelLinearMap.Identity(16); map0.Slope = 0.5; map0.Intercept = 2;
            var map1 = ChannelLinearMap.Identity(16); map1.Slope = -2; map1.Intercept = 3;
            var frame = Frame(0, 10, 1000); frame.LinearMaps = new ChannelLinearMap[] { map0, map1 };
            frame.SampleIndexEstimated = true; store.AppendFrameGroup(frame);
            frame = Frame(12, 20, 1000); frame.LinearMaps = new ChannelLinearMap[] { map0, map1 };
            store.AppendFrameGroup(frame);
            var builder = new PlanarDisplayFrameBuilder(store, 8, 4);
            bool ok = builder.TryBuild(0.008, 0.014) && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                && builder.Count == 6 && builder.FirstIndex == 8 && builder.EndIndexExclusive == 14
                && !builder.BeforeRetainedRange && !builder.AfterPublishedRange && builder.Snapshot.SampleIndexEstimated;
            for (int i = 0; i < 6 && ok; i++)
            {
                long g = 8 + i;
                ok = Math.Abs(builder.Times[i] - g / 1000.0) < 1e-14;
                if (g == 10 || g == 11)
                    ok = ok && double.IsNaN(builder.Values[0][i]) && double.IsNaN(builder.Values[1][i]);
                else
                    ok = ok && builder.Values[0][i] == map0.MapValue(g)
                        && builder.Values[1][i] == map1.MapValue(1000 + g);
            }
            ok = ok && builder.TryBuild(0, 0.032) && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope
                && builder.Count == 4 && builder.BucketHas[0][0] && builder.BucketGap[0][1]
                && !builder.BucketHas[0][1] && builder.BucketHas[0][2]
                && builder.BucketMin[0][0] == 2 && builder.BucketMax[0][0] == 5.5
                && builder.BucketMin[1][0] == map1.MapValue(1007) && builder.BucketMax[1][0] == map1.MapValue(1000);
            ok = ok && builder.TryBuild(-1, 1) && builder.BeforeRetainedRange && builder.AfterPublishedRange
                && builder.FirstIndex == 0 && builder.EndIndexExclusive == 32;
            ok = ok && builder.TryBuild(5, 6) && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Empty
                && builder.AfterPublishedRange && builder.Count == 0 && !builder.TryBuild(0, double.NaN)
                && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Empty && builder.Count == 0;
            store.Reset(true);
            ok = ok && !builder.TryBuild(0, 1) && builder.Count == 0;
            store.AppendFrameGroup(Frame(0, 10, 1000));
            store.AppendFrameGroup(Frame(10, 10, 2000));
            ok = ok && builder.TryBuild(0.008, 0.012) && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                && builder.FirstIndex == 8 && builder.EndIndexExclusive == 14 && builder.Count == 6
                && Math.Abs(builder.Times[2] - 0.010) < 1e-14
                && Math.Abs(builder.Times[3] - 0.0105) < 1e-14;
            store.Reset(true);
            long huge = 9007199254740992L;
            store.AppendFrameGroup(Frame(huge, 4, 1));
            ok = ok && !builder.TryBuild((double)huge, (double)huge + 4)
                && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Empty && builder.Count == 0;
            store.Reset(true);
            const long hugeTimeIndex = 100000000L;
            const double slowRate = 1e-300;
            store.AppendFrameGroup(Frame(hugeTimeIndex, 64, slowRate));
            double leftExtreme = hugeTimeIndex / slowRate, rightExtreme = (hugeTimeIndex + 64) / slowRate;
            ok = ok && builder.TryBuild(leftExtreme, rightExtreme)
                && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope;
            for (int i = 0; i < builder.Count && ok; i++)
                ok = !double.IsNaN(builder.BucketX[0][i]) && !double.IsInfinity(builder.BucketX[0][i])
                    && builder.BucketX[0][i] >= leftExtreme && builder.BucketX[0][i] <= rightExtreme;
            SelfTestHost.Check(ok, "direct display frame selects points/envelopes, freezes calibrated channels, preserves gaps and clears failure state");
        }

        private static void CheckConcurrentPlanarDisplayFrames()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            var builder = new PlanarDisplayFrameBuilder(store, 1024, 32);
            var maps = new ChannelLinearMap[2];
            store.AppendFrameGroup(Frame(0, 1024, 1024));
            var stale = store.CaptureSnapshotWithHardwareMaps(maps);
            store.SetHardwareMap(0, new ChannelLinearMap { Slope = 2, IsValid = true, Unit = "V" });
            double[] times = new double[1]; double[][] values = { new double[1], new double[1] };
            bool ok = !store.IsSnapshotStillRetained(stale)
                && !store.TryCopySynchronizedDisplayPoints(stale, 0, 1, maps, times, values)
                && double.IsNaN(values[0][0]);
            store.Reset(true);
            store.SetHardwareMap(0, ChannelLinearMap.Identity(16));
            int done = 0, phase = 0; Exception error = null;
            var observed = new AutoResetEvent(false);
            var writer = new Thread(delegate()
            {
                try
                {
                    for (int i = 0; i < 300; i++)
                    {
                        store.AppendFrameGroup(Frame(i * 1024L, 1024, 1024));
                        // Give the reader a bounded opportunity after eviction,
                        // without relying on the scheduler to interleave it
                        // during the writer's very short run. Between these
                        // rendezvous writer and reader still run concurrently.
                        if (i == 140 || i == 270)
                        {
                            Volatile.Write(ref phase, i == 140 ? 1 : 2);
                            if (!observed.WaitOne(5000)) throw new TimeoutException("reader did not observe writer phase");
                        }
                    }
                }
                catch (Exception ex) { error = ex; }
                finally { Volatile.Write(ref done, 1); }
            });
            writer.Start();
            int checkedFrames = 0, observedPhase = 0;
            do
            {
                var snap = store.CaptureSnapshot();
                if (!snap.IsSeeded || snap.PublishedG <= snap.FirstValidG) continue;
                long end = snap.PublishedG;
                double right = end / 1024.0;
                if (!builder.TryBuild(right - 0.5, right) || builder.Mode != PlanarDisplayFrameBuilder.FrameMode.Points) continue;
                checkedFrames++;
                for (int i = 0; i < builder.Count && ok; i++)
                {
                    long g = (long)Math.Round(builder.Times[i] * 1024);
                    ok = builder.Values[0][i] == (short)g && builder.Values[1][i] == (short)(g + 1000);
                }
                int currentPhase = Volatile.Read(ref phase);
                long expectedEnd = currentPhase == 1 ? 141L * 1024 : 271L * 1024;
                if (currentPhase > observedPhase && builder.Snapshot.FirstValidG > 0
                    && builder.Snapshot.PublishedG >= expectedEnd)
                {
                    observedPhase = currentPhase;
                    observed.Set();
                }
            } while (Volatile.Read(ref done) == 0);
            bool joined = writer.Join(10000);
            if (joined) observed.Dispose(); // a timed-out writer may still be using it
            SelfTestHost.Check(ok && joined && error == null && checkedFrames > 0 && observedPhase == 2,
                "direct point frames reject retired calibration snapshots and remain channel-coherent during eviction",
                "coherent=" + ok + " joined=" + joined + " frames=" + checkedFrames + " phase=" + observedPhase + " error=" + error);
        }

        private static void CheckDirectDisplaySettings()
        {
            var channel = new ScopeChannel(); long revision;
            bool ok = channel.TryCapturePassthroughSettings(out revision)
                && channel.IsUnchangedPassthroughSettings(revision);
            channel.SetSampleRate(2000000);
            channel.SetCalibrationProvenance(true, "test");
            ok = ok && channel.IsUnchangedPassthroughSettings(revision);
            channel.Configure(10, ChannelCoupling.DC, false, false);
            ok = ok && !channel.IsUnchangedPassthroughSettings(revision)
                && !channel.TryCapturePassthroughSettings(out revision);
            channel.Configure(1, ChannelCoupling.DC, false, false);
            long restored = 0;
            ok = ok && channel.TryCapturePassthroughSettings(out restored) && restored != revision;
            channel.Configure(1, ChannelCoupling.AC, false, false);
            channel.Configure(1, ChannelCoupling.DC, false, false);
            ok = ok && !channel.IsUnchangedPassthroughSettings(restored);
            SelfTestHost.Check(ok, "direct display settings freeze passthrough and detect even reverted value-changing edits");
        }

        private static void CheckSynchronizedDisplayPoints()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 4, 4));
            store.AppendFrameGroup(Frame(6, 2, 2)); // gap and a clock seam
            var snap = store.CaptureSnapshot();
            var maps = new ChannelLinearMap[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            maps[1].Slope = -2; maps[1].Intercept = 3;
            var x = new double[8];
            var y = new double[][] { new double[8], new double[8] };
            bool ok = store.TryCopySynchronizedDisplayPoints(snap, 0, 8, maps, x, y);
            for (int i = 0; i < 8; i++)
            {
                double expectedTime = i < 6 ? i / 4.0 : 1.5 + (i - 6) / 2.0;
                ok = ok && Math.Abs(x[i] - expectedTime) < 1e-12;
                if (i == 4 || i == 5) ok = ok && double.IsNaN(y[0][i]) && double.IsNaN(y[1][i]);
                else ok = ok && y[0][i] == i && y[1][i] == -2 * (1000 + i) + 3;
            }
            store.AppendFrameGroup(Frame(8, 131072, 2));
            ok = ok && !store.TryCopySynchronizedDisplayPoints(snap, 0, 8, maps, x, y);
            for (int i = 0; i < 8; i++) ok = ok && double.IsNaN(x[i]) && double.IsNaN(y[0][i]) && double.IsNaN(y[1][i]);
            store.Reset(true);
            ok = ok && !store.TryCopySynchronizedDisplayPoints(snap, 0, 8, maps, x, y);
            store.AppendFrameGroup(Frame(0, 1, 1));
            snap = store.CaptureSnapshot();
            ok = ok && store.TryCopySynchronizedDisplayPoints(snap, 0, 1, maps, x, y)
                && x[0] == 0 && y[0][0] == 0 && y[1][0] == -1997;
            ChannelLinearMap changed = ChannelLinearMap.Identity(16); changed.Slope = 2;
            store.SetHardwareMap(0, changed);
            ok = ok && !store.TryCopySynchronizedDisplayPoints(snap, 0, 1, maps, x, y)
                && double.IsNaN(x[0]) && double.IsNaN(y[0][0]) && double.IsNaN(y[1][0]);
            store.Reset(true);
            const long beyondExactDouble = 9007199254740992L;
            store.AppendFrameGroup(Frame(beyondExactDouble, 2, 1));
            snap = store.CaptureSnapshot();
            ok = ok && !store.TryCopySynchronizedDisplayPoints(snap, beyondExactDouble, 2, maps, x, y)
                && double.IsNaN(x[0]) && double.IsNaN(x[1]) && double.IsNaN(y[0][0]);
            bool aliasRejected = false, excessiveRejected = false;
            try { store.TryCopySynchronizedDisplayPoints(snap, 0, 8, maps, x, new double[][] { x, y[1] }); }
            catch (ArgumentException) { aliasRejected = true; }
            try { store.TryCopySynchronizedDisplayPoints(snap, 0, PlanarAcquisitionStore.MaxSynchronizedDisplayPoints + 1, maps, x, y); }
            catch (ArgumentOutOfRangeException) { excessiveRejected = true; }
            ok = ok && aliasRejected && excessiveRejected;
            SelfTestHost.Check(ok, "point-mode display copy synchronizes channels, preserves gaps and rate seams, and rejects stale buffers");
        }

        private static void CheckConcurrentDisplayPoints()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 128, 1000));
            var readStarted = new ManualResetEvent(false);
            int done = 0; Exception failure = null;
            var writer = new Thread(delegate()
            {
                try
                {
                    if (!readStarted.WaitOne(5000)) throw new Exception("reader did not start");
                    for (int i = 1; i <= 200; i++)
                    {
                        if (!store.AppendFrameGroup(Frame(i * 128L, 128, 1000))) throw new Exception("append rejected");
                        Thread.Yield();
                    }
                }
                catch (Exception ex) { failure = ex; }
                finally { Volatile.Write(ref done, 1); }
            });
            writer.IsBackground = true; writer.Start();
            var maps = new ChannelLinearMap[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            var times = new double[64]; var values = new double[][] { new double[64], new double[64] };
            int reads = 0; bool ok = true;
            readStarted.Set();
            do
            {
                var snap = store.CaptureSnapshot();
                long start = snap.PublishedG - 64;
                if (store.TryCopySynchronizedDisplayPoints(snap, start, 64, maps, times, values))
                {
                    reads++;
                    for (int i = 0; i < 64; i++)
                        if (values[0][i] != start + i || values[1][i] != 1000 + start + i
                            || Math.Abs(times[i] - (start + i) / 1000.0) > 1e-9) ok = false;
                }
            } while (Volatile.Read(ref done) == 0);
            bool joined = writer.Join(5000);
            ok = ok && joined && failure == null && reads > 0;
            if (joined) readStarted.Dispose();
            SelfTestHost.Check(ok, "concurrent point-mode copies use one frozen boundary across channels");
        }

        private static void CheckSynchronizedPairSnapshot()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 4, 1000));
            store.AppendFrameGroup(Frame(6, 4, 1000));
            var snap = store.CaptureSnapshot();
            var map = ChannelLinearMap.Identity(16);
            double[] xs = new double[4], ys = new double[4];
            int count; double rate;
            bool ok = store.TrySnapshotSynchronizedPair(snap, 0, 1, 10, 4, map, map, xs, ys, out count, out rate)
                && count == 4 && rate == 1000 && xs[0] == 0 && ys[0] == 1000
                && xs[1] == 3 && ys[1] == 1003 && double.IsNaN(xs[2]) && double.IsNaN(ys[2])
                && xs[3] == 9 && ys[3] == 1009;
            ok = ok && store.TrySnapshotSynchronizedPairThrough(snap, 0, 1, 4, 4, 4, map, map, xs, ys, out count, out rate)
                && count == 4 && xs[0] == 0 && xs[3] == 3 && ys[3] == 1003
                && !store.TrySnapshotSynchronizedPairThrough(snap, 0, 1, 11, 4, 4, map, map, xs, ys, out count, out rate)
                && count == 0;
            ok = ok && store.TrySnapshotSynchronizedPairThrough(snap, 1, 0, 10, 10, 4, map, map, xs, ys, out count, out rate)
                && count == 4 && xs[0] == 1000 && ys[0] == 0 && double.IsNaN(xs[2]) && double.IsNaN(ys[2]);
            store.AppendFrameGroup(Frame(10, 6, 2000));
            var next = store.CaptureSnapshot();
            ok = ok && store.TrySnapshotSynchronizedPair(next, 0, 1, 100, 4, map, map, xs, ys, out count, out rate)
                && count == 3 && rate == 2000 && xs[0] == 10 && xs[1] == 12 && xs[2] == 14;
            ok = ok && store.TrySnapshotSynchronizedPairThrough(next, 0, 1, 4, 4, 4, map, map, xs, ys, out count, out rate)
                && count == 4 && rate == 1000 && xs[3] == 3;
            // A later publish does not move the frozen head, but a different
            // owner, eviction, or reset must invalidate the captured boundary.
            ok = ok && store.TrySnapshotSynchronizedPair(snap, 0, 1, 10, 4, map, map, xs, ys, out count, out rate)
                && xs[3] == 9;
            var other = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            ok = ok && !other.TrySnapshotSynchronizedPair(snap, 0, 1, 10, 4, map, map, xs, ys, out count, out rate);
            store.AppendFrameGroup(Frame(16, 131072, 2000));
            ok = ok && !store.TrySnapshotSynchronizedPair(snap, 0, 1, 10, 4, map, map, xs, ys, out count, out rate)
                && count == 0;
            var floating = new PlanarAcquisitionStore(2, SampleCodeFormat.Float64, 65536, null);
            floating.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = 6, SampleRateHz = 10, Format = SampleCodeFormat.Float64,
                Float64Planes = new double[][] { new double[] { 0, double.NaN, 2, 3, 4, 5 }, new double[] { 10, 11, 12, 13, 14, 15 } }
            });
            var negative = ChannelLinearMap.Identity(64); negative.Slope = -2; negative.Intercept = 1;
            ok = ok && floating.TrySnapshotSynchronizedPair(floating.CaptureSnapshot(), 0, 1, 6, 3,
                negative, map, xs, ys, out count, out rate) && count == 3
                && xs[0] == 1 && ys[0] == 10 && double.IsNaN(xs[1]) && double.IsNaN(ys[1])
                && xs[2] == -7 && ys[2] == 14;
            var fields = typeof(PlanarStoreSnapshot).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            foreach (var field in fields) ok = ok && field.IsInitOnly;

            // Estimated-index planar pair & symmetric boxcar phase downsampling tests
            var estStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Float64, 65536, null);
            const double estFs = 8000.0, estF = 50.0;
            int estLen = 4096;
            var est0 = new double[estLen];
            var est1 = new double[estLen];
            for (int i = 0; i < estLen; i++)
            {
                double ang = 2.0 * Math.PI * estF * i / estFs;
                est0[i] = Math.Cos(ang + Math.PI / 6.0);
                est1[i] = Math.Cos(ang);
            }
            estStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = estLen, SampleRateHz = estFs,
                SampleIndexEstimated = true, Format = SampleCodeFormat.Float64,
                Float64Planes = new double[][] { est0, est1 }
            });
            var estSnap = estStore.CaptureSnapshot();
            var idMap = ChannelLinearMap.Identity(64);
            var bxX = new double[512]; var bxY = new double[512];
            int bxCount = 0; double bxRate = 0.0;
            ok = ok && !estStore.TrySnapshotSynchronizedPairThrough(estSnap, 0, 1, estLen, 512, 512,
                    idMap, idMap, bxX, bxY, out bxCount, out bxRate)
                && estStore.TrySnapshotSynchronizedPairThrough(estSnap, 0, 1, estLen, 512, 512,
                    idMap, idMap, bxX, bxY, out bxCount, out bxRate, true)
                && bxCount == 512 && bxRate == estFs
                && estStore.TrySnapshotSynchronizedBoxcarPairThrough(estSnap, 0, 1, estLen, 8, 512,
                    idMap, idMap, bxX, bxY, out bxCount, out bxRate, true)
                && bxCount == 512 && Math.Abs(bxRate - 1000.0) < 1e-9;
            var bxPhase = ScopePhaseDifference.EstimateAuto(bxX, bxY, bxCount, bxRate, estF, estF);
            ok = ok && bxPhase.Valid && Math.Abs(bxPhase.Degrees - 30.0) < 0.1;

            SelfTestHost.Check(ok, "XY snapshot uses one immutable boundary, does not bridge gaps, clips to newest rate, and preserves zero phase skew on boxcar downsampling");
        }

        /// <summary>
        /// R697. A phase that ROTATES across the window must be REFUSED and
        /// must SAY SO IN THE TYPE. Before this test, Estimate() returned an
        /// invalid result whose IsDynamic was still false, so the quick-phase
        /// badge could not distinguish "no phase available" from "the phase is
        /// moving" -- and it smoothed the PREVIOUS angle through the refusal,
        /// which is the one thing a moving reference must never be shown as.
        ///
        /// The oracle is arithmetic, not a golden number: two tones offset by
        /// df rotate by exactly 360*df*span degrees across a window of span
        /// seconds, so the drift this test demands is the drift physics
        /// demands. Two cases bracket the 20-degree rule from both sides.
        /// </summary>
        private static void CheckPhaseDriftIsNamedOnRefusal()
        {
            const double fs = 2_500_000.0;   // the bench grid in the reviewed run
            const int n = 65536;             // QuickPhaseMaxSamples
            double span = n / fs;            // 26.2144 ms
            double phase0 = 35.0 * Math.PI / 180.0;

            // --- case 1: 6 Hz apart -> 56.6 deg of drift -> MUST be named ----
            {
                double f1 = 100_000.0, f2 = 100_006.0;
                var a = new double[n]; var b = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    a[i] = Math.Sin(2.0 * Math.PI * f1 * t);
                    b[i] = Math.Sin(2.0 * Math.PI * f2 * t + phase0);
                }
                // NOTE on which entry point this exercises. Estimate() is the
                // COMMON-FREQUENCY model: it fits one shared tone and, if the
                // relative phase rotates across its two halves, refuses outright
                // (drift > 20 deg). That refusal is the path whose IsDynamic was
                // left false -- the defect R697 fixes.
                //
                // EstimateAuto() does NOT take this path for a 6 Hz offset: the
                // counters are 0.157 cycle apart, above its own 0.08 gate, so it
                // fits each tone separately and returns a VALID dynamic result
                // with a df. Both behaviours are correct and they are different
                // facts; the test pins each on its own entry point rather than
                // asking one to prove the other.
                var r = ScopePhaseDifference.Estimate(a, b, n, fs, (f1 + f2) * 0.5, double.NaN);
                // The 20-degree REFUSAL rule is measured between the window's
                // two halves; the PUBLISHED PhaseDriftDegrees is the equivalent
                // full-window rotation (both entry points use one definition).
                // The oracle states both, so the test can tell which quantity
                // each assertion is about.
                double halfWindowDrift = 360.0 * Math.Abs(f1 - f2) * span * 0.5;
                double expectedDrift = halfWindowDrift * 2.0;
                SelfTestHost.Check(halfWindowDrift > 20.0 && expectedDrift < 180.0,
                    "phase drift oracle: the 6 Hz case really does exceed the 20 deg rule",
                    halfWindowDrift.ToString("0.##", CultureInfo.InvariantCulture)
                        + " deg half-window, " + expectedDrift.ToString("0.##", CultureInfo.InvariantCulture)
                        + " deg full");
                SelfTestHost.Check(!r.Valid && r.IsDynamic,
                    "phase drift: Estimate REFUSES a rotating pair **and** flags it dynamic, not silently invalid",
                    "Valid=" + r.Valid + " IsDynamic=" + r.IsDynamic + " reason=" + r.Reason);
                // 28.3 deg for df=6 -- above the rule, and below the half-cycle
                // wrap, so this is the clause that catches a refusal which
                // forgets to carry its own evidence.
                // 56.6 deg full-window for df=6 -- the clause that catches a
                // refusal which forgets to carry its own evidence.
                SelfTestHost.Check(r.PhaseDriftDegrees > 40.0 && r.PhaseDriftDegrees < 180.0,
                    "phase drift: the refusal carries HOW FAR it rotated (the evidence, not just the verdict)",
                    r.PhaseDriftDegrees.ToString("0.##", CultureInfo.InvariantCulture) + " deg");

                // And the auto path, on the same record, must reach the OTHER
                // honest answer: resolvable df -> a valid dynamic reading with a
                // reported df, never a standing angle.
                var auto = ScopePhaseDifference.EstimateAuto(a, b, n, fs, f1, f2);
                // df is SIGNED (first minus second); the SPACING between the
                // two tones is its magnitude. Asserting `df - 6` would fail on a
                // perfectly correct -6, so the test asks for the magnitude and
                // then checks the sign separately -- the sign carries real
                // meaning here (which channel leads), so it is worth one clause.
                double df = auto.FirstFrequencyHz - auto.SecondFrequencyHz;
                SelfTestHost.Check(auto.Valid && auto.IsDynamic && Math.Abs(Math.Abs(df) - 6.0) < 1.0,
                    "phase drift: EstimateAuto resolves the same 6 Hz as a VALID dynamic beat with its df",
                    "Valid=" + auto.Valid + " dynamic=" + auto.IsDynamic
                        + " df=" + df.ToString("0.###", CultureInfo.InvariantCulture));
                SelfTestHost.Check(auto.Valid && df < 0.0,
                    "phase drift: and df keeps its SIGN (first minus second), not just a spacing",
                    "df=" + df.ToString("0.###", CultureInfo.InvariantCulture));
            }

            // --- case 2: identical frequencies -> a standing phase, NO drift --
            {
                var a = new double[n]; var b = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    a[i] = Math.Sin(2.0 * Math.PI * 100_000.0 * t);
                    b[i] = Math.Sin(2.0 * Math.PI * 100_000.0 * t + phase0);
                }
                // Estimate here, EstimateAuto below: comparing two calls to the
                // SAME function would compare nothing.
                var r = ScopePhaseDifference.Estimate(a, b, n, fs, 100_000.0, double.NaN);
                SelfTestHost.Check(r.Valid && !r.IsDynamic,
                    "phase drift: equal frequencies stay a standing phase, not a dynamic refusal",
                    "Valid=" + r.Valid + " IsDynamic=" + r.IsDynamic + " reason=" + r.Reason);
                // SIGN, deliberately: Degrees is phase(first) - phase(second),
                // and phase0 sits on the SECOND channel here, so the record's
                // angle is -35, not +35. I wrote +35 first and the suite said so.
                // The sign is worth an assertion rather than a magnitude: it is
                // how a caller learns WHICH channel leads, and a test that only
                // checks |angle| would accept a swapped pair.
                SelfTestHost.Check(r.Valid && Math.Abs(r.Degrees + 35.0) < 0.05,
                    "phase drift: and that standing phase is the angle the record actually has (-35 deg: the offset is on the second channel)",
                    r.Degrees.ToString("0.####", CultureInfo.InvariantCulture) + " deg");
                SelfTestHost.Check(r.PhaseDriftDegrees < 1.0,
                    "phase drift: a standing phase reports a drift near zero, so the field is comparable",
                    r.PhaseDriftDegrees.ToString("0.####", CultureInfo.InvariantCulture) + " deg");
                // The two entry points must speak the SAME language about the
                // same record: one field, one meaning. Estimate measures drift
                // between two halves; EstimateAuto measures it across the whole
                // window; both now publish the FULL-window rotation, so on this
                // standing-phase record both must report the same near-zero.
                // (Asserting only that Estimate is near zero would pass even if
                // EstimateAuto reported a half-window figure elsewhere.)
                var auto0 = ScopePhaseDifference.EstimateAuto(a, b, n, fs, 100_000.0, 100_000.0);
                SelfTestHost.Check(auto0.Valid && !auto0.IsDynamic
                        && Math.Abs(auto0.PhaseDriftDegrees - r.PhaseDriftDegrees) < 0.5,
                    "phase drift: Estimate and EstimateAuto publish ONE definition of drift, not two",
                    "Estimate=" + r.PhaseDriftDegrees.ToString("0.###", CultureInfo.InvariantCulture)
                        + " EstimateAuto=" + auto0.PhaseDriftDegrees.ToString("0.###", CultureInfo.InvariantCulture));
            }

            // --- case 3: sub-resolution offset -> steady in-window, NOT dynamic
            {
                // 1 Hz is 9.4 deg across this window: below the 20-degree rule,
                // so it is correctly called steady IN WINDOW even though the
                // long-term phase moves 360 deg/s. This pins the honest limit
                // instead of pretending one window can resolve a slow beat.
                double f1 = 100_000.0, f2 = 100_001.0;
                var a = new double[n]; var b = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    a[i] = Math.Sin(2.0 * Math.PI * f1 * t);
                    b[i] = Math.Sin(2.0 * Math.PI * f2 * t);
                }
                var r = ScopePhaseDifference.EstimateAuto(a, b, n, fs, f1, f2);
                double halfWindowDrift = 360.0 * 1.0 * span * 0.5;
                SelfTestHost.Check(halfWindowDrift < 20.0,
                    "phase drift oracle: the 1 Hz case really is below the 20 deg rule",
                    halfWindowDrift.ToString("0.##", CultureInfo.InvariantCulture) + " deg half-window");
                SelfTestHost.Check(!r.IsDynamic,
                    "phase drift: a sub-resolution offset is never sold as a measured beat",
                    "IsDynamic=" + r.IsDynamic + " drift="
                        + r.PhaseDriftDegrees.ToString("0.##", CultureInfo.InvariantCulture));
                // The honest limit, stated as an assertion: inside this window a
                // 1 Hz offset is NOT resolvable, so the beat rate is not claimed
                // even though the long-term phase really does move 360 deg/s.
                // Freedom from a false df claim is worth pinning.
                // Explicit parentheses: `A && B || C` binds as `(A && B) || C`,
                // which is not what this assertion means.
                bool noInventedBeat = !r.IsDynamic
                    || (r.Valid && double.IsNaN(r.FirstFrequencyHz - r.SecondFrequencyHz));
                SelfTestHost.Check(noInventedBeat,
                    "phase drift: and it never invents a beat rate it cannot resolve in one window",
                    "df=" + (r.FirstFrequencyHz - r.SecondFrequencyHz)
                        .ToString("0.###", CultureInfo.InvariantCulture));
            }
        }

        private static void CheckPlanarCursor()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 4, 4));
            store.AppendFrameGroup(Frame(6, 4, 4));
            var snap = store.CaptureSnapshot();
            var map = ChannelLinearMap.Identity(16);
            double value;
            bool ok = store.TryReadCalibratedAtTime(snap, 0, 0.375, 0, map, out value) && value == 1.5
                && store.TryReadCalibratedAtTime(snap, 1, 0.5, 0.125, map, out value) && value == 1001.5
                && !store.TryReadCalibratedAtTime(snap, 0, 0.875, 0, map, out value)
                && !store.TryReadCalibratedAtTime(snap, 0, 1.0, 0, map, out value)
                && !store.TryReadCalibratedAtTime(snap, 0, 4.0, 0, map, out value)
                && !store.TryReadCalibratedAtTime(snap, 0, 1e20, 1e20, map, out value);
            store.AppendFrameGroup(Frame(10, 4, 8));
            var next = store.CaptureSnapshot();
            double between = (next.TimeAxis.SecondsAt(9) + next.TimeAxis.SecondsAt(10)) / 2;
            ok = ok && store.TryReadCalibratedAtTime(next, 0, between, 0, map, out value)
                && value == 9.5;
            store.Reset(true);
            ok = ok && !store.TryReadCalibratedAtTime(snap, 0, 0, 0, map, out value);
            var huge = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            huge.AppendFrameGroup(Frame(9007199254740992L, 4, 4));
            var hugeSnap = huge.CaptureSnapshot();
            ok = ok && !huge.TryReadCalibratedAtTime(hugeSnap, 0,
                hugeSnap.TimeAxis.SecondsAt(hugeSnap.FirstValidG), 0, map, out value);
            SelfTestHost.Check(ok, "cursor interpolation uses real adjacent samples, refuses gaps and unreliable boundaries");
        }

        private static void CheckEstimatedIndexProvenance()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-estimated-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                var source = new FrameTestDevice();
                var live = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
                var rec = new DeepRecordStream(path, 2, 1000, 1000);
                live.AttachDeepRecorder(rec, null);
                var first = Frame(0, 4, 1000); first.ChannelIds = new string[] { "CH1", "CH2" };
                source.Emit(first);
                var exact = live.Store.CaptureSnapshot();
                var estimated = Frame(4, 4, 1000); estimated.SampleIndexEstimated = true;
                estimated.ChannelIds = new string[] { "CH1", "CH2" };
                source.Emit(estimated);
                var after = Frame(8, 4, 1000); after.ChannelIds = new string[] { "CH1", "CH2" };
                source.Emit(after);
                var marked = live.Store.CaptureSnapshot();
                double[] xs = new double[4], ys = new double[4];
                int count; double rate;
                var map = ChannelLinearMap.Identity(16);
                ok = !exact.SampleIndexEstimated && marked.SampleIndexEstimated && live.Store.SampleIndexEstimated
                    && live.Store.EstimatedIndexFrames == 1 && live.RecorderUnindexedChunks == 4
                    && live.RecorderRejectedChunks == 4 && live.FaultCount == 0
                    && !live.Store.TrySnapshotSynchronizedPair(exact, 0, 1, 4, 4, map, map, xs, ys, out count, out rate);
                live.Dispose();
                bool closed = rec.Close();
                long read = DeepRecordStream.ReadAllChunks(path, null);
                ok = ok && closed && read == 8;
                rec.Dispose();
                live.Store.Reset(false);
                ok = ok && live.Store.SampleIndexEstimated;
                live.Store.Reset(true);
                ok = ok && !live.Store.SampleIndexEstimated && live.Store.EstimatedIndexFrames == 0;
                var secondSource = new FrameTestDevice();
                var second = new PlanarLiveSession(secondSource, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
                var invalid = Frame(0, 4, 1000); invalid.SampleIndexEstimated = true; // missing IDs, rejected
                secondSource.Emit(invalid);
                var valid = Frame(4, 4, 1000); valid.ChannelIds = new string[] { "CH1", "CH2" };
                secondSource.Emit(valid);
                ok = ok && second.RejectedFrames == 1 && second.IngestedFrames == 1
                    && second.Store.CaptureSnapshot().SampleIndexEstimated && second.SampleIndexEstimated;
                second.Store.Reset(true);
                valid.FirstSampleIndex = 0;
                secondSource.Emit(valid);
                ok = ok && second.IngestedFrames == 2 && second.Store.CaptureSnapshot().SampleIndexEstimated;
                second.Dispose();
            }
            finally { try { File.Delete(path); } catch (IOException) { ok = false; } }
            SelfTestHost.Check(ok, "estimated wire positions remain marked and are withheld from exact-index recording and XY");
        }

        private static void CheckIndependentClockRefusal()
        {
            var source = new FrameTestDevice();
            var live = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
            var first = Frame(0, 4, 1000); first.ChannelIds = new string[] { "CH1", "CH2" };
            source.Emit(first);
            source.IndependentClocks = true;
            var independent = Frame(4, 4, 1000); independent.ChannelIds = first.ChannelIds;
            source.Emit(independent);
            source.IndependentClocks = false;
            var resumed = Frame(8, 4, 1000); resumed.ChannelIds = first.ChannelIds;
            source.Emit(resumed);
            bool ok = live.IngestedFrames == 2 && live.RejectedFrames == 1
                && live.ClockDomainRejectedFrames == 1 && live.FaultCount == 0
                && live.Store.Gaps.TotalMissingSamples == 4 && live.Store.PublishedG == 12;
            live.Dispose();
            SelfTestHost.Check(ok, "distinct ADC clock domains are rejected without publishing and recovery exposes a gap");
        }

        private static void CheckSessionDisposeInFlight()
        {
            var source = new FrameTestDevice();
            var live = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var detached = new ManualResetEvent(false))
            using (var started1 = new ManualResetEvent(false))
            using (var started2 = new ManualResetEvent(false))
            using (var disposed1 = new ManualResetEvent(false))
            using (var disposed2 = new ManualResetEvent(false))
            {
                Exception emitError = null, detachError = null, disposeError1 = null, disposeError2 = null;
                live.Store.TestBeforePublication = delegate
                {
                    entered.Set();
                    if (!release.WaitOne(5000)) throw new InvalidOperationException("test callback timed out");
                };
                var frame = Frame(0, 4, 1000); frame.ChannelIds = new string[] { "CH1", "CH2" };
                var emit = new Thread(delegate() { try { source.Emit(frame); } catch (Exception ex) { emitError = ex; } });
                var detach = new Thread(delegate() { try { live.RequestDetach(); } catch (Exception ex) { detachError = ex; } finally { detached.Set(); } });
                var close1 = new Thread(delegate() { started1.Set(); try { live.Dispose(); } catch (Exception ex) { disposeError1 = ex; } finally { disposed1.Set(); } });
                var close2 = new Thread(delegate() { started2.Set(); try { live.Dispose(); } catch (Exception ex) { disposeError2 = ex; } finally { disposed2.Set(); } });
                emit.IsBackground = detach.IsBackground = close1.IsBackground = close2.IsBackground = true;
                emit.Start();
                bool enteredCallback = entered.WaitOne(5000);
                if (enteredCallback) detach.Start();
                bool detachedWithoutDrain = enteredCallback && detached.WaitOne(1000);
                if (detachedWithoutDrain) { close1.Start(); close2.Start(); }
                bool closing = detachedWithoutDrain && started1.WaitOne(5000) && started2.WaitOne(5000);
                bool returnedEarly = closing && (disposed1.WaitOne(100) || disposed2.WaitOne(100));
                release.Set();
                bool joinedEmit = emit.Join(5000);
                bool joinedDetach = !enteredCallback || detach.Join(5000);
                bool joinedClose = !closing || (close1.Join(5000) && close2.Join(5000));
                long published = live.Store.PublishedG;
                source.Emit(frame);
                bool ok = enteredCallback && detachedWithoutDrain && closing && !returnedEarly && joinedEmit
                    && joinedDetach && joinedClose && emitError == null && detachError == null
                    && disposeError1 == null && disposeError2 == null && published == 4
                    && live.Store.PublishedG == published && live.IngestedFrames == 1;
                SelfTestHost.Check(ok, "planar detach is non-draining while all concurrent disposals wait for in-flight callbacks");
                if (!closing) live.Dispose();
            }
        }

        private static void CheckSessionFaultContainment()
        {
            var source = new FrameTestDevice();
            var live = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
            live.Store.TestBeforePublication = delegate { throw new InvalidOperationException("injected"); };
            var frame = Frame(0, 4, 1000); frame.ChannelIds = new string[] { "CH1", "CH2" };
            source.Emit(frame);
            live.Store.TestBeforePublication = null;
            source.Emit(frame);
            source.Emit(frame);
            bool ok = live.FaultCount == 1 && live.LastFault != null && live.Store.IsFaulted
                && live.RejectedFrames == 2 && live.IngestedFrames == 0 && !live.Store.IsSeeded;
            live.Dispose();
            SelfTestHost.Check(ok, "poisoned session reports the first fault and rejects later frames without repeated exceptions");
        }

        private static void CheckFaultContainmentAndClockCapacity()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(Frame(0, 64, 1000));
            var old = store.CaptureSnapshot();
            store.TestBeforePublication = delegate { throw new InvalidOperationException("injected write failure"); };
            bool failed = false, blocked = false, requiresClockReset = false;
            try { store.AppendFrameGroup(Frame(64, 64, 1000)); } catch (InvalidOperationException) { failed = true; }
            var after = store.CaptureSnapshot();
            double[] pair = new double[2];
            double[] copy = new double[1];
            double[][] fx = { new double[2], new double[2] };
            double[][] fmin = { new double[2], new double[2] };
            double[][] fmax = { new double[2], new double[2] };
            bool[][] fhas = { new bool[] { true, true }, new bool[] { true, true } };
            bool[][] fgap = { new bool[2], new bool[2] };
            int[] filled = { 2, 2 };
            var maps = new ChannelLinearMap[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            bool foldRefused = !store.TryFoldSynchronizedDisplayBuckets(old, 0, 63, 0, 0.064, maps, null,
                2, fx, fmin, fmax, fhas, fgap, filled)
                && filled[0] == 0 && filled[1] == 0 && !fhas[0][0] && !fhas[1][1];
            double cursorValue, pairRate; int pairCount;
            double[] xs = new double[2], ys = new double[2];
            bool safe = foldRefused && failed && store.IsFaulted && store.LastWriteFault != null && !after.IsSeeded
                && !store.TryReadCalibratedAtTime(old, 0, 0, 0, maps[0], out cursorValue)
                && !store.TrySnapshotSynchronizedPairThrough(old, 0, 1, 2, 2, 2, maps[0], maps[1], xs, ys, out pairCount, out pairRate)
                && !store.TryReadSynchronizedRaw(old, 0, pair)
                && !store.QueryExactRange(0, 0, 63, null).HasValid
                && store.CopyCalibratedWindow(0, 0, 1, ChannelLinearMap.Identity(16), copy, 0) == 0
                && double.IsNaN(copy[0]);
            try { store.AppendFrameGroup(Frame(128, 64, 1000)); } catch (InvalidOperationException) { blocked = true; }
            try { store.Reset(false); } catch (InvalidOperationException) { requiresClockReset = true; }
            store.TestBeforePublication = null;
            store.Reset(true);
            bool recovered = store.AppendFrameGroup(Frame(0, 64, 1000)) && !store.IsFaulted
                && !store.TryReadSynchronizedRaw(old, 0, pair);
            SelfTestHost.Check(safe && blocked && requiresClockReset && recovered,
                "partial write fault invalidates all views and requires an explicit full reset before recovery");

            var axis = new Enf.OcsFFT.Core.Signals.SharedTimeAxis();
            axis.Seed(0, 1.0);
            for (int i = 1; i < Enf.OcsFFT.Core.Signals.SharedTimeAxis.MaxBreaks; i++)
                axis.Break(i, (i & 1) == 0 ? 1.0 : 0.5);
            int last = Enf.OcsFFT.Core.Signals.SharedTimeAxis.MaxBreaks - 1;
            var clocked = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, axis);
            bool initial = clocked.AppendFrameGroup(Frame(last, 1, 2));
            bool rejected = !clocked.AppendFrameGroup(Frame(last + 1, 1, 1));
            bool unchanged = clocked.PublishedG == last + 1 && clocked.SampleRateHz == 2
                && clocked.RateTransitionsRejected == 1 && !clocked.IsFaulted;
            bool resumed = clocked.AppendFrameGroup(Frame(last + 2, 1, 2));
            double raw;
            bool gap = clocked.Gaps.TotalMissingSamples == 1
                && !clocked.TryReadRawSample(0, last + 1, out raw)
                && clocked.TryReadRawSample(0, last + 2, out raw);
            var preseeded = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, axis);
            bool seedRejected = !preseeded.AppendFrameGroup(Frame(last + 3, 1, 1))
                && !preseeded.IsSeeded && preseeded.RateTransitionsRejected == 1;
            bool sameRate = preseeded.AppendFrameGroup(Frame(last + 3, 1, 2));
            var futureAxis = new Enf.OcsFFT.Core.Signals.SharedTimeAxis();
            futureAxis.Seed(100, 0.5); futureAxis.Break(200, 1.0);
            var future = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, futureAxis);
            bool futureRejected = !future.AppendFrameGroup(Frame(150, 1, 2)) && !future.IsSeeded;
            var tiny = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            bool tinyRejected = !tiny.AppendFrameGroup(Frame(0, 1, double.Epsilon))
                && !tiny.IsSeeded && tiny.RateTransitionsRejected == 1;
            var nearAxis = new Enf.OcsFFT.Core.Signals.SharedTimeAxis();
            nearAxis.Seed(0, 1.0 / 1000.0);
            var nearStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, nearAxis);
            bool nearAccepted = nearStore.AppendFrameGroup(Frame(20, 1, 1000.0 * (1.0 + 1e-12)))
                && nearStore.RateTransitionsAccepted == 0 && nearAxis.GetSnapshot().Count == 1;
            var farAxis = new Enf.OcsFFT.Core.Signals.SharedTimeAxis();
            farAxis.Seed(0, 1.0 / 1000.0);
            var farStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, farAxis);
            bool farAccepted = farStore.AppendFrameGroup(Frame(20, 1, 1000.0 * (1.0 + 1e-6)))
                && farStore.RateTransitionsAccepted == 1 && farAxis.GetSnapshot().Count == 2
                && farAxis.GetSnapshot().LatestBreakIndex == 20;
            SelfTestHost.Check(nearAccepted && farAccepted,
                "preseeded clock ignores rounding-only rate jitter but records a real first-frame rate seam");
            SelfTestHost.Check(initial && rejected && unchanged && resumed && gap && seedRejected && sameRate
                && futureRejected && tinyRejected,
                "clock-break capacity refuses a rate seam without false timing and resumes with an explicit gap");
        }

        private static void CheckHighRateFilterWarmup()
        {
            const int length = 10000;
            const double rate = 10000000000.0;
            double[] values = new double[length];
            for (int i = 0; i < length; i++) values[i] = i < 7900 ? 1.0 : -1.0;
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
            store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = length, SampleRateHz = rate,
                Format = SampleCodeFormat.Float64, Float64Planes = new double[][] { values }
            });
            double[] result = new double[256]; bool warmed;
            PlanarConditioningTracker.ReadConditionedWindow(store, 0, 8192, result.Length,
                ChannelLinearMap.Identity(64), true, rate, result, 0, out warmed);
            double alpha = 1.0 - Math.Exp(-2.0 * Math.PI * Enf.OcsFFT.Core.Signals.ScopeChannel.BwLimitHz / rate);
            double oracle = values[0];
            for (int i = 1; i <= 8192; i++) oracle += alpha * (values[i] - oracle);
            bool insufficient;
            PlanarConditioningTracker.ReadConditionedWindow(store, 0, 10, result.Length,
                ChannelLinearMap.Identity(64), true, rate, new double[256], 0, out insufficient);
            var unavailable = PlanarWindowMeasurements.MeasureWindow(store, 0, 10, 265, ChannelLinearMap.Identity(64), true);
            SelfTestHost.Check(warmed && Math.Abs(result[0] - oracle) < 1e-4 && !insufficient
                && unavailable.ConditionedWindowUnavailable
                && unavailable.UnavailableReason == PlanarMeasurementUnavailableReason.FilterWarmup
                && unavailable.RawWindowSamples == 256 && double.IsNaN(unavailable.Rms),
                "bandwidth filter warmup scales with sample rate and insufficient history is reported");
        }

        private static void CheckRandomGapRanges()
        {
            Random random = new Random(80081);
            bool correct = true;
            for (int trial = 0; trial < 8 && correct; trial++)
            {
                PlanarAcquisitionStore store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
                bool[] valid = new bool[32768];
                int end = 0;
                for (int f = 0; f < 80; f++)
                {
                    int gap = f == 0 ? 0 : random.Next(0, 50);
                    int count = random.Next(1, 128);
                    int start = end + gap;
                    if (!store.AppendFrameGroup(Frame(start, count, 1000000.0))) correct = false;
                    for (int i = start; i < start + count; i++) valid[i] = true;
                    end = start + count;
                }
                for (int query = 0; query < 200 && correct; query++)
                {
                    int first = random.Next(end);
                    int last = random.Next(first, end);
                    long count = 0;
                    double sum = 0, sumSq = 0;
                    double min = double.PositiveInfinity, max = double.NegativeInfinity;
                    bool gap = false;
                    for (int i = first; i <= last; i++)
                    {
                        if (!valid[i]) { gap = true; continue; }
                        count++;
                        sum += i;
                        sumSq += (double)i * i;
                        if (i < min) min = i;
                        if (i > max) max = i;
                    }
                    PyramidAggregate result = store.QueryExactRange(0, first, last, null);
                    correct = result.ValidCount == count && result.HasValid == (count > 0)
                        && result.HasGap == gap && result.SumRaw == sum && result.SumSqRaw == sumSq
                        && (count == 0 || (result.MinRaw == min && result.MaxRaw == max));
                }
            }
            SelfTestHost.Check(correct, "planar aggregate matches scalar oracle across random frame and gap boundaries");
        }

        private static PlanarFrameGroup PulseFrame(long start, int count, double rate)
        {
            short[] values = new short[count];
            for (int i = 0; i < count; i++) values[i] = (short)(i % 100 < 50 ? -1000 : 1000);
            return new PlanarFrameGroup
            {
                FirstSampleIndex = start, SampleCount = count, SampleRateHz = rate,
                Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { values }
            };
        }

        private static void CheckMeasurementHonesty()
        {
            ChannelLinearMap map = ChannelLinearMap.Identity(16);
            PlanarAcquisitionStore continuous = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            continuous.AppendFrameGroup(PulseFrame(0, 300, 1000));
            PlanarMeasurementSnapshot normal = PlanarWindowMeasurements.MeasureWindow(continuous, 0, 0, 299, map, false);
            bool timing = normal.HasData && Math.Abs(normal.FrequencyHz - 10.0) < 0.001;

            PlanarAcquisitionStore broken = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            broken.AppendFrameGroup(PulseFrame(0, 100, 1000));
            broken.AppendFrameGroup(PulseFrame(200, 100, 1000));
            PlanarMeasurementSnapshot gap = PlanarWindowMeasurements.MeasureWindow(broken, 0, 0, 299, map, false);
            ChannelLinearMap ground = map;
            ground.IsGnd = true;
            PlanarMeasurementSnapshot gnd = PlanarWindowMeasurements.MeasureWindow(broken, 0, 0, 299, ground, false);
            var completeGap = gap.ForCompleteWindow();
            var entirelyMissing = PlanarWindowMeasurements.MeasureWindow(broken, 0, 100, 199, map, false).ForCompleteWindow();
            SelfTestHost.Check(!entirelyMissing.HasData && entirelyMissing.HasDiscontinuity
                && entirelyMissing.ConditionedWindowUnavailable && entirelyMissing.RawWindowSamples == 100
                && entirelyMissing.UnavailableReason == PlanarMeasurementUnavailableReason.DiscontinuousWindow
                && double.IsNaN(entirelyMissing.Mean),
                "planar entirely missing measurement retains the gap reason and requested span");
            timing = timing && gap.HasDiscontinuity && double.IsNaN(gap.FrequencyHz)
                && completeGap.ConditionedWindowUnavailable
                && completeGap.UnavailableReason == PlanarMeasurementUnavailableReason.DiscontinuousWindow
                && double.IsNaN(completeGap.Mean) && double.IsNaN(completeGap.Vpp)
                && double.IsNaN(completeGap.Rms) && completeGap.RiseEdgeCount == 0
                && !double.IsNaN(gap.Mean)
                && gnd.HasDiscontinuity && gnd.ValidSamples == 200 && gnd.Mean == 0.0;

            PlanarAcquisitionStore rateChanged = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            rateChanged.AppendFrameGroup(PulseFrame(0, 100, 1000));
            rateChanged.AppendFrameGroup(PulseFrame(100, 100, 2000));
            PlanarMeasurementSnapshot seam = PlanarWindowMeasurements.MeasureWindow(rateChanged, 0, 0, 199, map, false);
            timing = timing && double.IsNaN(seam.FrequencyHz);
            rateChanged.AppendFrameGroup(PulseFrame(200, 300, 4000));
            PlanarMeasurementSnapshot historical = PlanarWindowMeasurements.MeasureWindow(rateChanged, 0, 0, 199, map, false);
            PlanarMeasurementSnapshot historicalFirst = PlanarWindowMeasurements.MeasureWindow(rateChanged, 0, 0, 99, map, false);
            timing = timing && double.IsNaN(historical.FrequencyHz)
                && historical.SampleRateHz == 2000 && historicalFirst.SampleRateHz == 1000;
            var floatStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
            double[] floatPulse = new double[201];
            for (int i = 0; i < floatPulse.Length; i++) floatPulse[i] = i % 100 < 50 ? -1.0 : 1.0;
            floatPulse[100] = double.NaN;
            floatStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = floatPulse.Length, SampleRateHz = 1000,
                Format = SampleCodeFormat.Float64, Float64Planes = new double[][] { floatPulse }
            });
            PlanarMeasurementSnapshot nonFinite = PlanarWindowMeasurements.MeasureWindow(floatStore, 0, 0, 200, map, false);
            timing = timing && nonFinite.HasDiscontinuity && double.IsNaN(nonFinite.FrequencyHz);
            SelfTestHost.Check(timing, "planar timing never counts a cycle across gaps, non-finite samples or rate changes; ground retains gaps");

            PlanarAcquisitionStore highRate = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 131072, null);
            highRate.AppendFrameGroup(PulseFrame(0, 70000, 100000000));
            PlanarMeasurementSnapshot longBw = PlanarWindowMeasurements.MeasureWindow(highRate, 0, 0, 69999, map, true);
            PlanarMeasurementSnapshot shortBw = PlanarWindowMeasurements.MeasureWindow(highRate, 0, 1024, 2047, map, true);
            PlanarMeasurementSnapshot raw = PlanarWindowMeasurements.MeasureWindow(highRate, 0, 1024, 2047, map, false);
            bool bw = longBw.HasData && longBw.ConditionedWindowUnavailable && double.IsNaN(longBw.Rms)
                && shortBw.HasData && !shortBw.ConditionedWindowUnavailable && shortBw.Rms < raw.Rms;
            var mixedRate = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            mixedRate.AppendFrameGroup(PulseFrame(0, 100, 100000000));
            mixedRate.AppendFrameGroup(PulseFrame(100, 100, 1000));
            PlanarMeasurementSnapshot mixed = PlanarWindowMeasurements.MeasureWindow(mixedRate, 0, 0, 199, map, true);
            bw = bw && mixed.ConditionedWindowUnavailable && double.IsNaN(mixed.Rms);
            SelfTestHost.Check(bw, "BW-limited moments use conditioned samples or explicitly report unavailable long and mixed-rate windows");
        }

        private static void CheckRailCodeMetrics()
        {
            const int N = 192;
            const int WindowStart = 5;
            const int WindowEnd = 150;
            const long ExpectedValid = WindowEnd - WindowStart + 1;
            const double Fs = 1000.0;

            sbyte[] signed8 = new sbyte[N];
            signed8[10] = sbyte.MinValue;
            signed8[70] = sbyte.MaxValue;
            signed8[130] = sbyte.MinValue;
            signed8[150] = sbyte.MaxValue;
            signed8[11] = -127; // one code above the negative endpoint
            signed8[71] = 126;  // one code below the positive endpoint
            var i8Store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int8, 65536, null);
            bool ok = i8Store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int8, IsRawAdcCodeData = true, ResolutionBits = 8,
                Int8Planes = new sbyte[][] { signed8 }
            });
            PlanarMeasurementSnapshot i8 = PlanarWindowMeasurements.MeasureWindow(i8Store, 0,
                WindowStart, WindowEnd, ChannelLinearMap.Identity(8), false);
            ok = ok && i8.HasData && i8.ValidSamples == ExpectedValid
                && i8.RailCodeStatsAvailable && i8.RailCodeHitCount == 4
                && i8.RailCodeLowHitCount == 2 && i8.RailCodeHighHitCount == 2
                && i8.RailCodeValidSamples == ExpectedValid
                && i8.RailCodeSaturated && Math.Abs(i8.RailCodeHitFraction - 4.0 / ExpectedValid) < 1e-12;

            // FmtPackedRaw is offset-binary on the wire, but the transport
            // normalizes it to signed left-aligned I16 before the Store. For an
            // 8-bit code its endpoints are -32768/+32512, not -128/+127.
            short[] packed8Signed = new short[N];
            packed8Signed[10] = short.MinValue;
            packed8Signed[70] = 32512;
            packed8Signed[130] = short.MinValue;
            packed8Signed[150] = 32512;
            packed8Signed[11] = -32512;
            packed8Signed[71] = 32256;
            var packed8Store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            ok = packed8Store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 8,
                Int16Planes = new short[][] { packed8Signed }
            }) && ok;
            PlanarMeasurementSnapshot packed8 = PlanarWindowMeasurements.MeasureWindow(packed8Store, 0,
                WindowStart, WindowEnd, ChannelLinearMap.Identity(8), false);
            ok = ok && packed8.HasData && packed8.ValidSamples == ExpectedValid
                && packed8.RailCodeStatsAvailable && packed8.RailCodeValidSamples == ExpectedValid
                && packed8.RailCodeHitCount == 4;

            // The live compatibility path stores signed I8 codes left-aligned
            // in Int16 pages. Provenance must survive that normalization, and
            // only -128/+127 (stored as -32768/+32512) are endpoint hits.
            short[] normalizedI8Codes = new short[] { -128, -127, 126, 127 };
            var normalizedByteStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            bool normalizedAccepted = normalizedByteStore.AppendNormalizedByteFrame(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = normalizedI8Codes.Length, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int8, IsRawAdcCodeData = true, ResolutionBits = 8,
                ChannelIds = new string[] { "CH1" },
                LinearMaps = new ChannelLinearMap[] { ChannelLinearMap.Identity(8) },
                Int16ContainsSignedByteCodes = true,
                Int16Planes = new short[][] { normalizedI8Codes }
            });
            PlanarMeasurementSnapshot normalizedI8 = PlanarWindowMeasurements.MeasureWindow(
                normalizedByteStore, 0, 0, normalizedI8Codes.Length - 1, ChannelLinearMap.Identity(8), false);
            double normalizedLow, normalizedHigh;
            bool normalizedLowRead = normalizedByteStore.TryReadRawSample(0, 0, out normalizedLow);
            bool normalizedHighRead = normalizedByteStore.TryReadRawSample(0, 3, out normalizedHigh);
            bool normalizedCodesRead = normalizedLowRead && normalizedHighRead;
            ok = ok && normalizedAccepted && normalizedCodesRead && normalizedLow == short.MinValue
                && normalizedHigh == 32512 && normalizedI8.RailCodeStatsAvailable
                && normalizedI8.RailCodeHitCount == 2 && normalizedI8.RailCodeValidSamples == 4;

            // Resolution 12 has positive endpoint 32752 in the signed left-
            // aligned domain; nearby codes must not be reported as endpoint hits.
            short[] packed12Signed = new short[N];
            packed12Signed[10] = short.MinValue;
            packed12Signed[70] = 32752;
            packed12Signed[11] = -32752;
            packed12Signed[71] = 32736;
            var packed12Store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            ok = packed12Store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 12,
                Int16Planes = new short[][] { packed12Signed }
            }) && ok;
            PlanarMeasurementSnapshot packed12 = PlanarWindowMeasurements.MeasureWindow(packed12Store, 0,
                WindowStart, WindowEnd, ChannelLinearMap.Identity(12), false);
            ok = ok && packed12.HasData && packed12.ValidSamples == ExpectedValid
                && packed12.RailCodeStatsAvailable && packed12.RailCodeValidSamples == ExpectedValid
                && packed12.RailCodeHitCount == 2
                && packed12.RailCodeLowHitCount == 1 && packed12.RailCodeHighHitCount == 1;

            short[] aggregateLike = new short[N];
            aggregateLike[10] = short.MinValue;
            aggregateLike[70] = short.MaxValue;
            var nonRawStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            ok = nonRawStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, ResolutionBits = 16,
                Int16Planes = new short[][] { aggregateLike }
            }) && ok;
            PlanarMeasurementSnapshot nonRaw = PlanarWindowMeasurements.MeasureWindow(nonRawStore, 0,
                WindowStart, WindowEnd, ChannelLinearMap.Identity(16), false);
            ok = ok && nonRaw.HasData && !nonRaw.RailCodeStatsAvailable
                && nonRaw.RailCodeHitCount == 0 && double.IsNaN(nonRaw.RailCodeHitFraction);

            var unknownResolutionStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            ok = unknownResolutionStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 9,
                Int16Planes = new short[][] { aggregateLike }
            }) && ok;
            PlanarMeasurementSnapshot unknownResolution = PlanarWindowMeasurements.MeasureWindow(
                unknownResolutionStore, 0, WindowStart, WindowEnd, ChannelLinearMap.Identity(9), false);
            ok = ok && !unknownResolution.RailCodeStatsAvailable
                && unknownResolution.RailCodeHitCount == 0;

            var splitStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            short[] splitA = new short[30];
            short[] splitB = new short[34];
            splitA[3] = short.MinValue;
            splitB[0] = short.MaxValue;
            splitB[33] = short.MinValue;
            bool splitAccepted = splitStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = splitA.Length, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 16,
                Int16Planes = new short[][] { splitA }
            });
            splitAccepted = splitStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = splitA.Length, SampleCount = splitB.Length, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 16,
                Int16Planes = new short[][] { splitB }
            }) && splitAccepted;
            PyramidAggregate splitBucket;
            bool splitRead = splitStore.GetPyramid(0).TryReadBucket(0, 0, out splitBucket);
            PlanarMeasurementSnapshot split = PlanarWindowMeasurements.MeasureWindow(splitStore, 0,
                0, 63, ChannelLinearMap.Identity(16), false);
            ok = ok && splitAccepted && splitRead && splitBucket.ValidCount == 64
                && splitBucket.RailCodeStatsAvailable && splitBucket.RailCodeHitCount == 3
                && split.RailCodeStatsAvailable && split.RailCodeValidSamples == 64
                && split.RailCodeHitCount == 3;

            var partialStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            short[] beforeGap = new short[100];
            beforeGap[1] = short.MinValue;
            beforeGap[70] = short.MaxValue;
            bool partialAccepted = partialStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = beforeGap.Length, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 16,
                Int16Planes = new short[][] { beforeGap }
            });
            short[] afterGap = new short[128];
            partialAccepted = partialStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 128, SampleCount = afterGap.Length, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 16,
                Int16Planes = new short[][] { afterGap }
            }) && partialAccepted;
            PyramidAggregate partialBucket, partialParent;
            bool partialRead = partialStore.GetPyramid(0).TryReadBucket(0, 1, out partialBucket);
            bool parentRead = partialStore.GetPyramid(0).TryReadBucket(1, 0, out partialParent);
            ok = ok && partialAccepted && partialRead && parentRead
                && partialBucket.HasGap && partialBucket.ValidCount == 36
                && partialBucket.RailCodeStatsAvailable && partialBucket.RailCodeHitCount == 1
                && partialParent.HasGap && partialParent.ValidCount == 228
                && partialParent.RailCodeStatsAvailable && partialParent.RailCodeHitCount == 2;

            var changedProfile = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            short[] oldProfile = new short[30];
            oldProfile[5] = short.MinValue;
            bool profileAccepted = changedProfile.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = oldProfile.Length, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 16,
                Int16Planes = new short[][] { oldProfile }
            });
            short[] newProfile = new short[34];
            newProfile[0] = short.MinValue;
            newProfile[33] = 32752;
            profileAccepted = changedProfile.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 30, SampleCount = newProfile.Length, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 12,
                Int16Planes = new short[][] { newProfile }
            }) && profileAccepted;
            PlanarMeasurementSnapshot afterProfileChange = PlanarWindowMeasurements.MeasureWindow(
                changedProfile, 0, 0, 63, ChannelLinearMap.Identity(12), false);
            ok = ok && profileAccepted && changedProfile.FirstValidG == 30
                && afterProfileChange.HasData && afterProfileChange.RawWindowSamples == 34
                && afterProfileChange.RailCodeStatsAvailable && afterProfileChange.RailCodeValidSamples == 34
                && afterProfileChange.RailCodeHitCount == 2;

            var generic = new SimdEnvelopePyramid(SampleCodeFormat.Int16, SimdEnvelopePyramid.L0Size);
            short[] genericCodes = new short[SimdEnvelopePyramid.L0Size];
            genericCodes[0] = short.MinValue;
            genericCodes[1] = short.MaxValue;
            generic.IngestAlignedInt16Blocks(0, genericCodes, 0, 1);
            PyramidAggregate genericBucket;
            bool genericRead = generic.TryReadBucket(0, 0, out genericBucket);
            var generic8 = new SimdEnvelopePyramid(SampleCodeFormat.Int8, SimdEnvelopePyramid.L0Size);
            sbyte[] genericCodes8 = new sbyte[SimdEnvelopePyramid.L0Size];
            genericCodes8[0] = sbyte.MinValue;
            genericCodes8[1] = sbyte.MaxValue;
            generic8.IngestAlignedInt8Blocks(0, genericCodes8, 0, 1);
            PyramidAggregate genericBucket8;
            bool generic8Read = generic8.TryReadBucket(0, 0, out genericBucket8);
            ok = ok && genericRead && !genericBucket.RailCodeStatsAvailable
                && genericBucket.RailCodeHitCount == 0
                && generic8Read && !genericBucket8.RailCodeStatsAvailable
                && genericBucket8.RailCodeHitCount == 0;

            SelfTestHost.Check(ok,
                "Fast Metrics rail-code counts are RAW-only and format/resolution-aware, survive split/partial/parent bucket ingest, retire changed profiles, and fail closed for provenance-free pyramid calls");
        }

        private static void CheckPlanarMeasurementBoundaries()
        {
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            var map = ChannelLinearMap.Identity(16);
            bool ok = store.AppendFrameGroup(PulseFrame(0, 300, 1000));
            var boundary = store.CaptureSnapshot();
            store.AppendFrameGroup(PulseFrame(300, 300, 2000));
            PlanarMeasurementSnapshot result;
            ok = PlanarWindowMeasurements.TryMeasureWindow(store, boundary, 0, 0, 299, map, false, out result)
                && result.HasData && result.ValidSamples == 300 && result.SampleRateHz == 1000
                && Math.Abs(result.FrequencyHz - 10) < 0.001 && ok;
            ok = !PlanarWindowMeasurements.TryMeasureWindow(store, boundary, 0, 0, 300, map, false, out result)
                && !result.HasData && double.IsNaN(result.FrequencyHz) && ok;
            var other = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            other.AppendFrameGroup(PulseFrame(0, 300, 1000));
            ok = !PlanarWindowMeasurements.TryMeasureWindow(other, boundary, 0, 0, 299, map, false, out result)
                && !result.HasData && ok;
            store.AppendFrameGroup(PulseFrame(600, 131072, 2000));
            ok = !PlanarWindowMeasurements.TryMeasureWindow(store, boundary, 0, 0, 299, map, false, out result)
                && !result.HasData && ok;
            var beforeMapChange = store.CaptureSnapshot();
            long mappedStart = beforeMapChange.PublishedG - 300;
            var changedMap = map; changedMap.Slope = 2;
            store.SetHardwareMap(0, changedMap);
            ok = !PlanarWindowMeasurements.TryMeasureWindow(store, beforeMapChange, 0, mappedStart,
                mappedStart + 299, map, false, out result) && !result.HasData && ok;
            store.AppendFrameGroup(PulseFrame(beforeMapChange.PublishedG, 300, 2000));
            var beforeReset = store.CaptureSnapshot();
            long start = beforeReset.PublishedG - 300;
            store.Reset(true);
            store.AppendFrameGroup(PulseFrame(start, 300, 2000));
            ok = !PlanarWindowMeasurements.TryMeasureWindow(store, beforeReset, 0, start, start + 299, map, false, out result)
                && !result.HasData && ok;
            var beforeFault = store.CaptureSnapshot();
            store.TestBeforePublication = delegate { throw new InvalidOperationException("injected"); };
            try { store.AppendFrameGroup(PulseFrame(start + 300, 1, 2000)); }
            catch (InvalidOperationException) { }
            store.TestBeforePublication = null;
            ok = !PlanarWindowMeasurements.TryMeasureWindow(store, beforeFault, 0, start, start + 299, map, false, out result)
                && !result.HasData && ok;
            var racing = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            racing.AppendFrameGroup(PulseFrame(0, 300, 1000));
            var racingBoundary = racing.CaptureSnapshot();
            bool writerDone = false;
            Exception writerFault = null;
            using (var readFinished = new ManualResetEvent(false))
            using (var resetFinished = new ManualResetEvent(false))
            {
                var writer = new Thread(delegate()
                {
                    try
                    {
                        if (!readFinished.WaitOne(5000)) throw new InvalidOperationException("measurement test timed out");
                        racing.Reset(true);
                        racing.AppendFrameGroup(PulseFrame(0, 300, 2000));
                    }
                    catch (Exception ex) { writerFault = ex; }
                    finally { resetFinished.Set(); }
                });
                writer.IsBackground = true;
                writer.Start();
                bool accepted = PlanarWindowMeasurements.TryMeasureWindowCore(racing, racingBoundary, 0, 0, 299,
                    map, false, delegate { readFinished.Set(); writerDone = resetFinished.WaitOne(5000); }, out result);
                bool joined = writer.Join(5000);
                ok = ok && writerDone && joined && writerFault == null && !accepted
                    && !result.HasData && double.IsNaN(result.FrequencyHz);
            }
            // Public UI-facing wrapper reports an exhausted retained range
            // distinctly instead of an unexplained empty (or fabricated zero).
            var missedRange = PlanarWindowMeasurements.MeasureWindow(racing, 0, -100, -1, map, false);
            SelfTestHost.Check(!missedRange.HasData && missedRange.ConditionedWindowUnavailable
                && missedRange.UnavailableReason == PlanarMeasurementUnavailableReason.SnapshotChanged
                && !missedRange.HasDiscontinuity && double.IsNaN(missedRange.Vpp),
                "planar public measurement reports retired snapshot without claiming a data gap or returning zero");
            var reentrantStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            reentrantStore.AppendFrameGroup(PulseFrame(0, 600, 1000));
            var reentrantBoundary = reentrantStore.CaptureSnapshot();
            PlanarMeasurementSnapshot outerSnap, innerSnap = default(PlanarMeasurementSnapshot);
            bool reentrantOk = PlanarWindowMeasurements.TryMeasureWindowCore(reentrantStore, reentrantBoundary, 0, 0, 599,
                map, false, delegate { innerSnap = PlanarWindowMeasurements.MeasureWindow(reentrantStore, 0, 0, 299, map, false); }, out outerSnap);
            SelfTestHost.Check(ok && reentrantOk && outerSnap.HasData && innerSnap.HasData
                && Math.Abs(outerSnap.FrequencyHz - 10.0) < 0.001
                && Math.Abs(innerSnap.FrequencyHz - 10.0) < 0.001,
                "planar measurement boundary rejects foreign, out-of-range, evicted, reset and faulted views, including reset and re-entrant read during validation");
        }

        private static PlanarFrameGroup TwoPlaneMeasurementFrame(long start, int count, double rate)
        {
            var first = new short[count];
            var second = new short[count];
            for (int i = 0; i < count; i++)
            {
                short value = ((start + i) % 10L) < 5L ? (short)-1000 : (short)1000;
                first[i] = value;
                second[i] = (short)-value;
            }
            return new PlanarFrameGroup
            {
                FirstSampleIndex = start,
                SampleCount = count,
                SampleRateHz = rate,
                Format = SampleCodeFormat.Int16,
                ChannelIds = new[] { "CH1", "CH2" },
                Int16Planes = new[] { first, second }
            };
        }

        private static void CheckSynchronizedMeasurementWindows()
        {
            // Characterize the old one-plane API: ingress after CH1 moves the
            // independently selected CH2 tail. The batch below must freeze G first.
            bool perPlaneMismatch = false;
            var independentDevice = new FrameTestDevice();
            using (var independent = new PlanarLiveSession(independentDevice, SampleCodeFormat.Int16,
                new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
            {
                independentDevice.Emit(TwoPlaneMeasurementFrame(0, 100, 1000.0));
                bool appended = false;
                independent.TestAfterMeasurementPlane = delegate(int plane)
                {
                    if (plane == 0 && !appended)
                    {
                        appended = true;
                        independentDevice.Emit(TwoPlaneMeasurementFrame(100, 50, 1000.0));
                    }
                };
                var first = independent.MeasurePlane(0, 0.05, new ScopeChannel());
                var second = independent.MeasurePlane(1, 0.05, new ScopeChannel());
                independent.TestAfterMeasurementPlane = null;
                perPlaneMismatch = appended && first.WindowStartG == 50 && first.WindowEndG == 99
                    && second.WindowStartG == 100 && second.WindowEndG == 149;
            }

            var synchronizedDevice = new FrameTestDevice();
            using (var synchronized = new PlanarLiveSession(synchronizedDevice, SampleCodeFormat.Int16,
                new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
            {
                synchronizedDevice.Emit(TwoPlaneMeasurementFrame(0, 100, 1000.0));
                bool appended = false;
                synchronized.TestAfterMeasurementPlane = delegate(int plane)
                {
                    if (plane == 0 && !appended)
                    {
                        appended = true;
                        synchronizedDevice.Emit(TwoPlaneMeasurementFrame(100, 50, 1000.0));
                    }
                };
                var results = new PlanarMeasurementSnapshot[2];
                bool measured = synchronized.TryMeasurePlanes(new[] { 0, 1 },
                    new[] { new ScopeChannel(), new ScopeChannel() }, 2, 0.05,
                    AcquireMode.Sample, 1, 1, results);
                synchronized.TestAfterMeasurementPlane = null;
                SelfTestHost.Check(perPlaneMismatch && appended && measured
                    && results[0].HasData && results[1].HasData
                    && results[0].WindowStartG == 50 && results[0].WindowEndG == 99
                    && results[1].WindowStartG == results[0].WindowStartG
                    && results[1].WindowEndG == results[0].WindowEndG,
                    "fast multi-channel measurements share one retained G window despite samples arriving between planes");
            }
        }

        private static PlanarFrameGroup ThreePlaneMeasurementFrame(long start, int count, double rate)
        {
            var first = new short[count];
            var second = new short[count];
            var third = new short[count];
            for (int i = 0; i < count; i++)
            {
                long t = start + i;
                first[i] = ((t % 10) < 5) ? (short)-1000 : (short)1000;
                second[i] = ((t % 14) < 7) ? (short)-1500 : (short)1500;
                third[i] = ((t % 20) < 10) ? (short)-500 : (short)500;
            }
            return new PlanarFrameGroup
            {
                FirstSampleIndex = start,
                SampleCount = count,
                SampleRateHz = rate,
                Format = SampleCodeFormat.Int16,
                ChannelIds = new[] { "CH1", "CH2", "CH3" },
                Int16Planes = new[] { first, second, third }
            };
        }

        private static bool RailHitForNormalizedCodes(sbyte[] codes, out bool low, out bool high, out bool clipped, out bool hasData)
        {
            var device = new FrameTestDevice();
            using (var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null,
                new string[] { "CH1" }, true))
            {
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = codes.Length, SampleRateHz = 1000.0,
                    Format = SampleCodeFormat.Int8, IsRawAdcCodeData = true, ResolutionBits = 8,
                    ChannelIds = new string[] { "CH1" },
                    LinearMaps = new ChannelLinearMap[] { ChannelLinearMap.Identity(8) },
                    Int8Planes = new sbyte[][] { codes }
                });
                PlanarMeasurementSnapshot snap = session.MeasurePlane(0, 0.05, new ScopeChannel());
                low = snap.RailHitLow; high = snap.RailHitHigh; clipped = snap.IsClipped; hasData = snap.HasData;
                return session.Store.HasCodeRails;
            }
        }

        private static void CheckRailHitDetection()
        {
            const int N = 300;
            const double Fs = 1000.0;
            bool ok = true;

            // Test 1 (Task 6): normalized store, samples include -32768 -> RailHitLow.
            // MeasurePlane measures the trailing 50 ms window only, so the rail
            // sample must sit at the newest edge of the capture, not at index 10.
            sbyte[] withMin = new sbyte[N];
            for (int i = 0; i < N; i++) withMin[i] = (sbyte)((i % 201) - 100);
            withMin[N - 1] = sbyte.MinValue;
            bool minHasRails = RailHitForNormalizedCodes(withMin, out bool low1, out bool high1, out bool clip1, out bool data1);
            ok = minHasRails && data1 && low1 && !high1 && clip1 && ok;

            // Test 2 (Task 6): normalized store, samples include +32512 (127<<8) -> RailHitHigh.
            sbyte[] withMax = new sbyte[N];
            for (int i = 0; i < N; i++) withMax[i] = (sbyte)((i % 201) - 100);
            withMax[N - 1] = sbyte.MaxValue;
            bool maxHasRails = RailHitForNormalizedCodes(withMax, out bool low2, out bool high2, out bool clip2, out bool data2);
            ok = maxHasRails && data2 && !low2 && high2 && clip2 && ok;

            // Test 3 (Task 6): normalized store, every stored code strictly inside the rails.
            sbyte[] clean = new sbyte[N];
            for (int i = 0; i < N; i++) clean[i] = (sbyte)((i % 201) - 100);
            bool cleanHasRails = RailHitForNormalizedCodes(clean, out bool low3, out bool high3, out bool clip3, out bool data3);
            ok = cleanHasRails && data3 && !low3 && !high3 && !clip3 && ok;

            // Test 4 (Task 6): raw Int16 store, sample exactly 32767 -> RailHitHigh.
            short[] rawMax = new short[N];
            for (int i = 0; i < N; i++) rawMax[i] = (short)((i % 200) - 100);
            rawMax[10] = short.MaxValue;
            var rawMaxStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            ok = rawMaxStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { rawMax }
            }) && ok;
            PlanarMeasurementSnapshot rawMaxSnap = PlanarWindowMeasurements.MeasureWindow(rawMaxStore, 0, 0, N - 1, ChannelLinearMap.Identity(16), false);
            ok = rawMaxStore.HasCodeRails && rawMaxStore.CodeRailHigh == 32767.0
                && rawMaxSnap.HasData && !rawMaxSnap.RailHitLow && rawMaxSnap.RailHitHigh && rawMaxSnap.IsClipped && ok;

            // Test 5 (Task 6): raw Int16 store, 32512 is NOT the rail (32767 is) -> no hit.
            short[] packedMid = new short[N];
            for (int i = 0; i < N; i++) packedMid[i] = (short)((i % 200) - 100);
            packedMid[10] = 32512;
            var packedMidStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            ok = packedMidStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { packedMid }
            }) && ok;
            PlanarMeasurementSnapshot packedMidSnap = PlanarWindowMeasurements.MeasureWindow(packedMidStore, 0, 0, N - 1, ChannelLinearMap.Identity(16), false);
            ok = packedMidStore.HasCodeRails && !packedMidSnap.RailHitHigh && !packedMidSnap.IsClipped
                && !packedMidSnap.RailHitLow && ok;

            // Test 6 (Task 6): Float64 store has no rails at any magnitude -> all false.
            double[] floatData = new double[N];
            for (int i = 0; i < N; i++) floatData[i] = (i % 2 == 0) ? -1.0e300 : 1.0e300;
            var floatStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
            ok = floatStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Float64, Float64Planes = new double[][] { floatData }
            }) && ok;
            PlanarMeasurementSnapshot floatSnap = PlanarWindowMeasurements.MeasureWindow(floatStore, 0, 0, N - 1, ChannelLinearMap.Identity(16), false);
            ok = !floatStore.HasCodeRails && floatSnap.HasData
                && !floatSnap.RailHitLow && !floatSnap.RailHitHigh && !floatSnap.IsClipped && ok;

            // The incomplete-window path must not clear the rail facts (physical facts of the window).
            var discontinuous = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            short[] clippedGap = new short[100];
            for (int i = 0; i < 100; i++) clippedGap[i] = (short)((i % 200) - 100);
            clippedGap[10] = short.MaxValue;
            discontinuous.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = 100, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { clippedGap }
            });
            discontinuous.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 150, SampleCount = 150, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, Int16Planes = new short[][] { new short[150] }
            });
            PlanarMeasurementSnapshot incomplete = PlanarWindowMeasurements.MeasureWindow(discontinuous, 0, 0, N - 1, ChannelLinearMap.Identity(16), false)
                .ForCompleteWindow();
            ok = incomplete.ConditionedWindowUnavailable && incomplete.RailHitHigh && incomplete.IsClipped && ok;

            SelfTestHost.Check(ok, "rail-hit detection: normalized Int8-in-Int16 rails (-32768/+32512), raw Int16 rails (+/-32767), Float64 has none (Task 6)");
        }

        private static void CheckMeasurementBatchTask9()
        {
            const double Fs = 1000.0;
            var scopes = new[] { new ScopeChannel(), new ScopeChannel(), new ScopeChannel() };
            var planeIds = new[] { 0, 1, 2 };

            // Task 9 / Test 1: 100 consecutive batches; every plane sees one identical G window.
            bool sharedWindow = true, allHaveData = true;
            var sharingDevice = new FrameTestDevice();
            using (var sharing = new PlanarLiveSession(sharingDevice, SampleCodeFormat.Int16,
                planeIds, 65536, null, new[] { "CH1", "CH2", "CH3" }))
            {
                sharingDevice.Emit(ThreePlaneMeasurementFrame(0, 300, Fs));
                for (int iter = 0; iter < 100 && sharedWindow && allHaveData; iter++)
                {
                    var results = new PlanarMeasurementSnapshot[3];
                    bool measured = sharing.TryMeasurePlanes(planeIds, scopes, 3, 0.05,
                        AcquireMode.Sample, 1, 1, results);
                    if (!measured) sharedWindow = false;
                    if (results[0].WindowStartG != results[1].WindowStartG
                        || results[1].WindowStartG != results[2].WindowStartG) sharedWindow = false;
                    if (results[0].WindowEndG != results[1].WindowEndG
                        || results[1].WindowEndG != results[2].WindowEndG) sharedWindow = false;
                    if (results[0].RawWindowSamples != results[1].RawWindowSamples
                        || results[1].RawWindowSamples != results[2].RawWindowSamples) sharedWindow = false;
                    if (!results[0].HasData || !results[1].HasData || !results[2].HasData) allHaveData = false;
                }
            }
            SelfTestHost.Check(sharedWindow && allHaveData,
                "measurement batch shares one retained G window across all three planes (100 iterations, Task 9 test 1)");

            // Task 9 / Tests 2-4: store reset injected after plane 0, plane 1, plane 2.
            for (int poisonPlane = 0; poisonPlane <= 2; poisonPlane++)
            {
                var device = new FrameTestDevice();
                using (var session = new PlanarLiveSession(device, SampleCodeFormat.Int16,
                    planeIds, 65536, null, new[] { "CH1", "CH2", "CH3" }))
                {
                    device.Emit(ThreePlaneMeasurementFrame(0, 300, Fs));
                    int injectAt = poisonPlane;
                    session.TestAfterMeasurementPlane = delegate(int plane)
                    {
                        if (plane == injectAt) session.Store.Reset(true);
                    };
                    var results = new PlanarMeasurementSnapshot[3];
                    bool measured = session.TryMeasurePlanes(planeIds, scopes, 3, 0.05,
                        AcquireMode.Sample, 1, 1, results);
                    session.TestAfterMeasurementPlane = null;
                    bool noneHaveData = true, allSnapshotChanged = true;
                    for (int i = 0; i < 3; i++)
                    {
                        if (results[i].HasData) noneHaveData = false;
                        if (results[i].UnavailableReason != PlanarMeasurementUnavailableReason.SnapshotChanged)
                            allSnapshotChanged = false;
                    }
                    SelfTestHost.Check(!measured && noneHaveData && allSnapshotChanged,
                        "measurement batch rejects every plane when the store resets after plane "
                        + injectAt.ToString(CultureInfo.InvariantCulture)
                        + " (no half-published batch, Task 9 test " + (injectAt + 2).ToString(CultureInfo.InvariantCulture) + ")");
                }
            }
        }

        private static void CheckRawDiagnosticGapLedger()
        {
            var clean = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            clean.AppendFrameGroup(PulseFrame(0, 1024, 1000));
            string good = PlanarRawMetricsDiagnostic.Format(clean);
            var missing = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            missing.AppendFrameGroup(PulseFrame(0, 1024, 1000));
            missing.AppendFrameGroup(PulseFrame(1030, 20, 1000));
            // The old aligned-only fold dropped the final partial bucket,
            // so this real gap is outside what it calls gap=no.
            var raw = missing.GetPyramid(0).QueryAlignedL0Span(0, 1050 >> 6);
            string bad = PlanarRawMetricsDiagnostic.Format(missing);
            bool ok = good.Contains("gap=no") && good.Contains(" n=1024")
                && good.Contains(" mean=") && !good.Contains("unavailable")
                && !raw.HasGap && bad.Contains("unavailable(discontinuous)")
                && bad.Contains("gap=yes") && !bad.Contains(" mean=") && !bad.Contains(" freq=");
            SelfTestHost.Check(ok, "raw drain diagnostic consults GapLedger rather than falsely reporting gap=no");
        }

        private static void CheckProcessedMeasurementAvailability()
        {
            var map = ChannelLinearMap.Identity(16);
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 262144, null);
            store.AppendFrameGroup(PulseFrame(0, 200000, 3000000));
            bool reasons = true, oracle = true, extended = true;
            foreach (AcquireMode mode in new[] { AcquireMode.HighRes, AcquireMode.Average })
            {
                var large = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 149999, map, false, mode, 1, 8);
                var over = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 196608, map, false, mode, 1, 8);
                var boundary = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 196607, map, false, mode, 1, 8);
                var shortWindow = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 499, map, false, mode, 1, 8);
                reasons &= over.HasData && over.ConditionedWindowUnavailable
                    && over.UnavailableReason == PlanarMeasurementUnavailableReason.ProcessedWindowTooLarge
                    && over.RawWindowSamples == 196609 && double.IsNaN(over.Rms)
                    && boundary.HasData && !boundary.ConditionedWindowUnavailable && boundary.RawWindowSamples == 196608
                    && shortWindow.HasData && !shortWindow.ConditionedWindowUnavailable
                    && shortWindow.UnavailableReason == PlanarMeasurementUnavailableReason.None
                    && shortWindow.RawWindowSamples == 500;
                short[] largeCodes = PulseFrame(0, 150000, 3000000).Int16Planes[0];
                var largeRaw = new double[largeCodes.Length];
                for (int i = 0; i < largeRaw.Length; i++) largeRaw[i] = largeCodes[i];
                var largeResult = new double[largeRaw.Length]; int largeCount;
                int largeValid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                    largeRaw, largeRaw.Length, mode, 1, 8, largeResult, out largeCount);
                double largeMin = double.PositiveInfinity, largeMax = double.NegativeInfinity, largeSum = 0, largeSq = 0;
                for (int i = 0; i < largeCount; i++)
                {
                    largeMin = Math.Min(largeMin, largeResult[i]); largeMax = Math.Max(largeMax, largeResult[i]);
                    largeSum += largeResult[i]; largeSq += largeResult[i] * largeResult[i];
                }
                extended &= large.HasData && !large.ConditionedWindowUnavailable && largeValid == largeCount
                    && large.ValidSamples == largeValid && large.RawWindowSamples == 150000
                    && Math.Abs(large.Min - largeMin) < 1e-9 && Math.Abs(large.Max - largeMax) < 1e-9
                    && Math.Abs(large.Mean - largeSum / largeCount) < 1e-9
                    && Math.Abs(large.Rms - Math.Sqrt(largeSq / largeCount)) < 1e-9
                    && Math.Abs(large.FrequencyHz - 30000) < 0.1;
                // Independent moments over the same explicitly processed window.
                short[] codes = PulseFrame(0, 500, 3000000).Int16Planes[0];
                var raw = new double[500];
                for (int i = 0; i < raw.Length; i++) raw[i] = codes[i];
                var result = new double[500]; int n;
                int valid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(raw, raw.Length, mode, 1, 8, result, out n);
                double min = double.PositiveInfinity, max = double.NegativeInfinity, sum = 0, sumSq = 0;
                for (int i = 0; i < n; i++)
                {
                    min = Math.Min(min, result[i]); max = Math.Max(max, result[i]);
                    sum += result[i]; sumSq += result[i] * result[i];
                }
                oracle &= valid == n && n > 0 && shortWindow.ValidSamples == n
                    && Math.Abs(shortWindow.Min - min) < 1e-9 && Math.Abs(shortWindow.Max - max) < 1e-9
                    && Math.Abs(shortWindow.Mean - sum / n) < 1e-9
                    && Math.Abs(shortWindow.Rms - Math.Sqrt(sumSq / n)) < 1e-9
                    && Math.Abs(shortWindow.SampleRateHz - (mode == AcquireMode.HighRes ? 1500000 : 3000000)) < 1e-9;
            }
            bool extremaBoundary = true, envelopeTiming = true;
            foreach (AcquireMode extrema in new[] { AcquireMode.PeakDetect, AcquireMode.Envelope })
            foreach (int length in new[] { 65535, 65536, 65537, 150000, 196608, 196609 })
            {
                var snap = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, length - 1,
                    map, false, extrema, 1, 8);
                if (length > 196608)
                {
                    extremaBoundary &= snap.HasData && snap.ConditionedWindowUnavailable
                        && snap.UnavailableReason == PlanarMeasurementUnavailableReason.ProcessedWindowTooLarge
                        && snap.RawWindowSamples == length && double.IsNaN(snap.Mean) && double.IsNaN(snap.Rms);
                }
                else
                {
                    var codes = PulseFrame(0, length, 3000000).Int16Planes[0];
                    var input = new double[length]; var output = new double[length];
                    for (int i = 0; i < length; i++) input[i] = codes[i];
                    int n; int valid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                        input, length, extrema, 1, 8, output, out n);
                    double sum = 0, sumSq = 0, min = double.PositiveInfinity, max = double.NegativeInfinity;
                    for (int i = 0; i < n; i++)
                    {
                        sum += output[i]; sumSq += output[i] * output[i];
                        min = Math.Min(min, output[i]); max = Math.Max(max, output[i]);
                    }
                    extremaBoundary &= snap.HasData && !snap.ConditionedWindowUnavailable
                        && snap.ValidSamples == valid && valid == n && n > 0
                        && Math.Abs(snap.Min - min) < 1e-9 && Math.Abs(snap.Max - max) < 1e-9
                        && Math.Abs(snap.Mean - sum / n) < 1e-9
                        && Math.Abs(snap.Rms - Math.Sqrt(sumSq / n)) < 1e-9;
                    if (extrema == AcquireMode.Envelope)
                        envelopeTiming &= double.IsNaN(snap.FrequencyHz) && double.IsNaN(snap.DutyCyclePercent)
                            && double.IsNaN(snap.RiseTimeSeconds) && snap.RiseEdgeCount == 0 && snap.FallEdgeCount == 0;
                }
            }
            SelfTestHost.Check(extremaBoundary, "unfiltered undecimated peak and envelope windows match processed moments through 196608 and reject 196609");
            SelfTestHost.Check(envelopeTiming, "envelope extrema transitions are not reported as source timing");
            var tooShort = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 0, map, false, AcquireMode.HighRes, 1, 1);
            reasons &= !tooShort.HasData && tooShort.UnavailableReason == PlanarMeasurementUnavailableReason.NoValidProcessedSamples
                && tooShort.RawWindowSamples == 1;
            var mixed = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            mixed.AppendFrameGroup(PulseFrame(0, 100, 1000));
            mixed.AppendFrameGroup(PulseFrame(100, 100, 2000));
            var seam = PlanarWindowMeasurements.MeasureWindow(mixed, 0, 0, 199, map, false, AcquireMode.Average, 1, 8);
            reasons &= seam.ConditionedWindowUnavailable && seam.UnavailableReason == PlanarMeasurementUnavailableReason.RateTransition;
            var bw = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 131072, null);
            bw.AppendFrameGroup(PulseFrame(0, 70000, 100000000));
            var bwLarge = PlanarWindowMeasurements.MeasureWindow(bw, 0, 0, 69999, map, true);
            reasons &= bwLarge.ConditionedWindowUnavailable && bwLarge.UnavailableReason == PlanarMeasurementUnavailableReason.BandwidthWindowTooLarge;
            foreach (AcquireMode mode in new[] { AcquireMode.PeakDetect, AcquireMode.Envelope })
            {
                var filtered = PlanarWindowMeasurements.MeasureWindow(bw, 0, 0, 69999, map, true, mode, 1, 8);
                reasons &= filtered.ConditionedWindowUnavailable
                    && filtered.UnavailableReason == PlanarMeasurementUnavailableReason.BandwidthWindowTooLarge;
            }
            SelfTestHost.Check(reasons, "processed measurement availability distinguishes oversize, rate seam, bandwidth and no output");
            SelfTestHost.Check(oracle, "short HighRes and Average measurement moments use their processed window and rate");
            SelfTestHost.Check(extended, "150k unfiltered HighRes and Average moments and timing match whole-window processing");

            // Chunk edges must not reset the Average state or join across a
            // missing sample. Compare against one uninterrupted whole-window
            // application of the existing processor, including non-finites.
            var floatStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 262144, null);
            var data = new double[150000];
            for (int i = 0; i < data.Length; i++) data[i] = Math.Sin(i * 0.01) + (i % 37) * 0.001;
            data[4095] = double.NaN; data[4096] = double.PositiveInfinity;
            data[65535] = double.NaN; data[data.Length - 1] = double.NaN;
            floatStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = data.Length, SampleRateHz = 3000000,
                Format = SampleCodeFormat.Float64, Float64Planes = new[] { data }
            });
            bool gapParity = true;
            foreach (AcquireMode mode in new[] { AcquireMode.HighRes, AcquireMode.Average })
            {
                var actual = PlanarWindowMeasurements.MeasureWindow(floatStore, 0, 0, data.Length - 1,
                    ChannelLinearMap.Identity(64), false, mode, 1, 8);
                var expected = new double[data.Length]; int len;
                int valid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(data, data.Length, mode, 1, 8, expected, out len);
                double min = double.PositiveInfinity, max = double.NegativeInfinity, sum = 0, sq = 0;
                for (int i = 0; i < len; i++)
                {
                    double v = expected[i]; if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    min = Math.Min(min, v); max = Math.Max(max, v); sum += v; sq += v * v;
                }
                gapParity &= actual.HasData && actual.HasDiscontinuity && !actual.ConditionedWindowUnavailable
                    && actual.ValidSamples == valid && Math.Abs(actual.Min - min) < 1e-12
                    && Math.Abs(actual.Max - max) < 1e-12 && Math.Abs(actual.Mean - sum / valid) < 1e-12
                    && Math.Abs(actual.Rms - Math.Sqrt(sq / valid)) < 1e-12 && double.IsNaN(actual.FrequencyHz);
            }
            SelfTestHost.Check(gapParity, "large chunked measurements preserve nonfinite seams and whole-window processing state");

            var missing = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 262144, null);
            missing.AppendFrameGroup(PulseFrame(0, 4095, 3000000));
            missing.AppendFrameGroup(PulseFrame(4097, 150000 - 4097, 3000000));
            var rawWithGap = new double[150000];
            missing.CopyCalibratedWindow(0, 0, rawWithGap.Length, map, rawWithGap, 0);
            bool ledgerParity = double.IsNaN(rawWithGap[4095]) && double.IsNaN(rawWithGap[4096]);
            foreach (AcquireMode mode in new[] { AcquireMode.HighRes, AcquireMode.Average })
            {
                var actual = PlanarWindowMeasurements.MeasureWindow(missing, 0, 0, 149999, map, false, mode, 1, 8);
                var processed = new double[rawWithGap.Length]; int len;
                int valid = PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(rawWithGap, rawWithGap.Length,
                    mode, 1, 8, processed, out len);
                double sum = 0, sq = 0;
                for (int i = 0; i < len; i++)
                {
                    double v = processed[i]; if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    sum += v; sq += v * v;
                }
                ledgerParity &= actual.HasDiscontinuity && !actual.ConditionedWindowUnavailable
                    && actual.ValidSamples == valid && Math.Abs(actual.Mean - sum / valid) < 1e-9
                    && Math.Abs(actual.Rms - Math.Sqrt(sq / valid)) < 1e-9 && Math.Abs(actual.FrequencyHz - 30000) < 0.1;
            }
            SelfTestHost.Check(ledgerParity, "large chunked measurement preserves a ledger gap across the copy boundary");
            bool extremaGapsRejected = true;
            foreach (AcquireMode mode in new[] { AcquireMode.PeakDetect, AcquireMode.Envelope })
            {
                var rawGap = PlanarWindowMeasurements.MeasureWindow(missing, 0, 0, 149999, map, false, mode, 1, 8);
                var complete = rawGap.ForCompleteWindow();
                extremaGapsRejected &= rawGap.HasDiscontinuity && !rawGap.ConditionedWindowUnavailable
                    && complete.ConditionedWindowUnavailable
                    && complete.UnavailableReason == PlanarMeasurementUnavailableReason.DiscontinuousWindow
                    && double.IsNaN(complete.Mean) && double.IsNaN(complete.FrequencyHz);
                var decimated = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 149999, map, false, mode, 2, 8);
                extremaGapsRejected &= decimated.ConditionedWindowUnavailable
                    && decimated.UnavailableReason == PlanarMeasurementUnavailableReason.ProcessedWindowTooLarge;
            }
            SelfTestHost.Check(extremaGapsRejected, "large extrema windows retain discontinuity suppression and decimation cap");
            var longSeam = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 262144, null);
            longSeam.AppendFrameGroup(PulseFrame(0, 75000, 3000000));
            longSeam.AppendFrameGroup(PulseFrame(75000, 75000, 2000000));
            bool seamRejected = true;
            foreach (AcquireMode mode in new[] { AcquireMode.HighRes, AcquireMode.Average, AcquireMode.PeakDetect, AcquireMode.Envelope })
            {
                var s = PlanarWindowMeasurements.MeasureWindow(longSeam, 0, 0, 149999, map, false, mode, 1, 8);
                seamRejected &= s.ConditionedWindowUnavailable && s.UnavailableReason == PlanarMeasurementUnavailableReason.RateTransition;
            }
            SelfTestHost.Check(seamRejected, "large processed measurement refuses a rate transition");

            var frozen = store.CaptureSnapshot();
            PlanarMeasurementSnapshot rejected;
            bool accepted = PlanarWindowMeasurements.TryMeasureWindowCore(store, frozen, 0, 0, 149999,
                map, false, AcquireMode.Average, 1, 8,
                delegate { store.AppendFrameGroup(PulseFrame(200000, 262144, 3000000)); }, out rejected);
            SelfTestHost.Check(!accepted && !rejected.HasData,
                "large chunked measurement refuses a window evicted before final validation");
        }

        private static void CheckPlanarMeasurementTimingFreshness()
        {
            var map = ChannelLinearMap.Identity(16);
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 131072, null);
            var frame = PulseFrame(0, 1000, 1000);
            for (int i = 350; i < frame.SampleCount; i++) frame.Int16Planes[0][i] = 1000;
            store.AppendFrameGroup(frame);
            var stopped = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 999, map, false);
            bool ok = stopped.HasData && double.IsNaN(stopped.FrequencyHz) && double.IsNaN(stopped.DutyCyclePercent);
            store.Reset(true);
            frame = PulseFrame(0, 70000, 1000);
            for (int i = 350; i < frame.SampleCount; i++) frame.Int16Planes[0][i] = 1000;
            store.AppendFrameGroup(frame);
            var stoppedLong = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 69999, map, false);
            ok = ok && stoppedLong.HasData && double.IsNaN(stoppedLong.FrequencyHz)
                && double.IsNaN(stoppedLong.DutyCyclePercent);
            store.Reset(true);
            frame = PulseFrame(0, 8192, 1000);
            for (int i = 0; i < frame.SampleCount; i++)
            {
                int period = i < 1200 ? 4 : 20;
                frame.Int16Planes[0][i] = (short)(i % period < period / 2 ? -1000 : 1000);
            }
            store.AppendFrameGroup(frame);
            var changed = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, 8191, map, false);
            ok = ok && changed.HasData && Math.Abs(changed.FrequencyHz - 50) < 0.01;
            SelfTestHost.Check(ok, "planar timing follows recent cycles and refuses stale short and long bursts");
        }

        private static void CheckFastMetricsParityAndEdges()
        {
            const int N = 4096; // exact 64 L0 buckets (64 samples each)
            const double Fs = 100000.0;
            short[] codes16 = new short[N];
            sbyte[] codes8 = new sbyte[N];
            double[] legacyIn = new double[N];
            for (int i = 0; i < N; i++)
            {
                // Ramp-edged trapezoid (10%..90% transitions over 8 samples, 128-sample period => 32 cycles)
                int phase = i % 128;
                short val;
                if (phase < 8) val = (short)(-1000 + phase * 250);
                else if (phase < 64) val = 1000;
                else if (phase < 72) val = (short)(1000 - (phase - 64) * 250);
                else val = -1000;
                codes16[i] = val;
                codes8[i] = (sbyte)(val / 10);
                legacyIn[i] = val;
            }

            var pyr16 = new SimdEnvelopePyramid(SampleCodeFormat.Int16, 65536);
            pyr16.IngestAlignedInt16Blocks(0, codes16, 0, N / 64);
            var fm16 = new FastWindowMetrics();
            fm16.Add(pyr16.QueryAlignedL0Span(0, N / 64));
            fm16.AddZeroCrossings(FastWindowMetrics.CountZeroCrossingsInt16(codes16));
            var legacy = new RunningMeasurements();
            legacy.Add(legacyIn);

            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0,
                SampleCount = N,
                SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16,
                Int16Planes = new short[][] { codes16 }
            });
            var map = ChannelLinearMap.Identity(16);
            var snap = PlanarWindowMeasurements.MeasureWindow(store, 0, 0, N - 1, map, false);
            long zc8 = FastWindowMetrics.CountZeroCrossingsInt8(codes8);

            bool ok = fm16.HasValid && fm16.ValidCount == N
                && Math.Abs(fm16.MinRaw - legacy.Min) < 1e-9
                && Math.Abs(fm16.MaxRaw - legacy.Max) < 1e-9
                && Math.Abs(fm16.VppRaw - legacy.Vpp) < 1e-9
                && Math.Abs(fm16.MeanRaw - legacy.Mean) < 1e-6
                && Math.Abs(fm16.RmsRaw - legacy.Rms) < 1e-6
                && fm16.ZeroCrossings == zc8 && zc8 > 0
                && snap.HasData && snap.ValidSamples == N
                && Math.Abs(snap.FrequencyHz - (Fs / 128.0)) < 0.05
                && Math.Abs(snap.DutyCyclePercent - 50.0) < 0.5
                && snap.RiseEdgeCount >= 30 && snap.FallEdgeCount >= 30
                && snap.RiseTimeSeconds > 0.0 && snap.FallTimeSeconds > 0.0;
            SelfTestHost.Check(ok,
                "FastWindowMetrics and PlanarWindowMeasurements match legacy statistics, zero-crossings and 10-90 edge counts");
        }

        private static void CheckPlanarStreamTaps()
        {
            bool ok = true;
            foreach (SampleCodeFormat format in new[] { SampleCodeFormat.Int8, SampleCodeFormat.Int16, SampleCodeFormat.Float64 })
            {
                var device = new SyntheticCounterDevice(format, SyntheticWaveformKind.MonotonicCounter, false);
                device.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                device.Configure(req);
                var session = new PlanarLiveSession(device, format, new int[] { 0, 1 }, 65536, null,
                    new string[] { "CH1", "CH2" });
                var left = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var right = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                device.Start();
                device.PushBurst(16);
                device.InjectWireGap(3);
                device.PushBurst(16);
                long i0, i1, i2, i3;
                double[] a = left.GenerateWireSegment(100, out i0), b = left.GenerateWireSegment(100, out i1);
                double[] c = right.GenerateWireSegment(100, out i2), d = right.GenerateWireSegment(100, out i3);
                ok = ok && i0 == 0 && i1 == 19 && i2 == 0 && i3 == 19
                    && a.Length == 16 && b.Length == 16 && c.Length == 16 && d.Length == 16
                    && left.GapCount == 1 && left.GapSamples == 3
                    && right.GapCount == 1 && right.GapSamples == 3
                    && left.IsFromDevice(device) && object.ReferenceEquals(left.WireClockIdentity, right.WireClockIdentity)
                    && session.RejectedFrames == 0 && session.FaultCount == 0;
                ChannelLinearMap map0 = session.Store.GetHardwareMap(0);
                for (int i = 0; i < a.Length; i++)
                {
                    double raw = 0.0;
                    ok = ok && session.Store.TryReadRawSample(0, i, out raw)
                        && Math.Abs(a[i] - map0.MapValue(raw)) < 1e-12;
                }
                for (int i = 0; i < b.Length; i++)
                {
                    double raw = 0.0;
                    ok = ok && session.Store.TryReadRawSample(0, 19L + i, out raw)
                        && Math.Abs(b[i] - map0.MapValue(raw)) < 1e-12;
                }
                device.Stop(); session.Dispose(); device.Dispose();
            }
            var source = new FrameTestDevice();
            var uncertain = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null);
            var tap = new PlanarChannelStreamSource(uncertain, source, 0, "CH1", 1000);
            var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 1, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, ChannelIds = new string[] { "CH1" },
                Int16Planes = new short[][] { new short[] { 7 } } };
            source.Emit(frame);
            frame.FirstSampleIndex = 1; frame.SampleIndexEstimated = true; source.Emit(frame);
            frame.FirstSampleIndex = 2; frame.SampleIndexEstimated = false; source.Emit(frame);
            long uncertainStart; double[] uncertainSamples = tap.GenerateWireSegment(3, out uncertainStart);
            ok = ok && uncertain.IngestedFrames == 3 && uncertainStart == 0 && uncertainSamples.Length == 3
                && uncertain.Store.EstimatedIndexFrames >= 1 && uncertain.SampleIndexEstimated
                && tap.IndexIntegrityAnomaly && !tap.WireIndexVerified && tap.WireIndexApproximatelyVerified;
            uncertain.Dispose();
            SelfTestHost.Check(ok, "planar stream taps match direct calibrated samples and preserve shared clock and wire gaps; uncertain indices remain visible and marked");
        }

        private static void CheckPlanarOversizedFrameRetention()
        {
            var source = new FrameTestDevice();
            var session = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0, 1 }, 262144, null);
            var tap = new PlanarChannelStreamSource(session, source, 0, "CH1", 1000);
            int largeCount = PlanarAcquisitionStore.MaxSynchronizedDisplayPoints + 1;
            var prefix = Frame(0, 2, 1000); prefix.ChannelIds = new string[] { "CH1", "CH2" }; source.Emit(prefix);
            var large = Frame(2, largeCount, 1000); large.ChannelIds = new string[] { "CH1", "CH2" }; source.Emit(large);
            var suffix = Frame(2L + largeCount, 2, 1000); suffix.ChannelIds = new string[] { "CH1", "CH2" }; source.Emit(suffix);
            long startA;
            double[] all = tap.GenerateWireSegment(largeCount + 4, out startA);
            double rawFirst, rawLast;
            bool retained = session.Store.TryReadRawSample(0, 2, out rawFirst) && rawFirst == 2
                && session.Store.TryReadRawSample(1, 1L + largeCount, out rawLast)
                && rawLast == (short)(1001 + largeCount);
            bool ok = retained && session.Store.TotalAppendedSamplesPerChannel == (long)largeCount + 4
                && session.RejectedFrames == 0 && session.FaultCount == 0
                && startA == 0 && all.Length == largeCount + 4 && tap.GapCount == 0;
            session.Dispose();
            SelfTestHost.Check(ok, "oversized planar frames are stored cleanly without artificial copy limits while planar stream stays intact");
        }

        private sealed class PlanarPairedTestTrigger : IPairedStreamTrigger
        {
            private double _data;
            public void SetData(double data) { _data = data; }
            public void Reset() { _data = double.NaN; }
            public long Feed(long index, double sample)
            { return sample == 1 && _data == 11 ? index : -1; }
        }

        private static void CheckPlanarAdvancedTriggerScanner()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var scanner = new PlanarAdvancedTriggerScanner(session,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, -1, 2);
                bool ok = scanner.Step() == PlanarAdvancedTriggerStep.Searching;
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 5, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -3, -2, -1, 0 }, new short[] { 10, 11, 12, 13, 14 } }
                };
                device.Emit(frame);
                ok &= scanner.Step() == PlanarAdvancedTriggerStep.Searching;
                ok &= scanner.Step() == PlanarAdvancedTriggerStep.Searching;
                ok &= scanner.Step() == PlanarAdvancedTriggerStep.WaitingForPost;
                frame.FirstSampleIndex = 5; frame.SampleCount = 3;
                frame.Int16Planes = new[] { new short[] { 1, 2, 3 }, new short[] { 15, 16, 17 } };
                device.Emit(frame);
                ok &= scanner.Step() == PlanarAdvancedTriggerStep.Captured;
                var capture = scanner.Capture;
                ok &= capture != null && capture.TriggerG == 4 && capture.TriggerIndexInWindow == 2
                    && capture.Examined == 5 && capture.SampleRateHz == 1000 && !capture.Estimated
                    && scanner.CursorG == 7;
                if (capture != null)
                {
                    double[] first = { -2, -1, 0, 1, 2 }; double[] second = { 12, 13, 14, 15, 16 };
                    ok &= SamplesMatch(capture.WindowsByPlane[0], first) && SamplesMatch(capture.WindowsByPlane[1], second);
                }
                SelfTestHost.Check(ok, "bounded planar advanced trigger waits for post and returns aligned calibrated planes");
            }
            finally { session.Dispose(); device.Dispose(); }

            var pairedDevice = new FrameTestDevice();
            var pairedSession = new PlanarLiveSession(pairedDevice, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var paired = new PlanarAdvancedTriggerScanner(pairedSession, new PlanarPairedTestTrigger(),
                    0, 1, 1, 2, 1000, -1, 4);
                pairedDevice.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 0, 0, 1, 1 }, new short[] { 10, 10, 11, 11 } }
                });
                bool ok = paired.Step() == PlanarAdvancedTriggerStep.Captured && paired.Capture != null
                    && paired.Capture.TriggerG == 2 && paired.CursorG == 4
                    && SamplesMatch(paired.Capture.WindowsByPlane[1], new double[] { 10, 11, 11 });
                SelfTestHost.Check(ok, "bounded planar paired trigger feeds synchronized data before clock");
            }
            finally { pairedSession.Dispose(); pairedDevice.Dispose(); }

            var gapDevice = new FrameTestDevice();
            var gapSession = new PlanarLiveSession(gapDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var scan = new PlanarAdvancedTriggerScanner(gapSession,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 2, 1000, -1, 2);
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -4, -4, -4 } }
                };
                gapDevice.Emit(frame); frame.FirstSampleIndex = 8; gapDevice.Emit(frame);
                bool ok = scan.Step() == PlanarAdvancedTriggerStep.Searching
                    && scan.Step() == PlanarAdvancedTriggerStep.Searching;
                bool refused = false, retired = false; long skipped = -1; int gapEvents = -1;
                try { scan.Step(); } catch (WireCaptureDiscontinuityException ex)
                { refused = true; skipped = ex.SkippedGridPositions; gapEvents = ex.SkippedGapEvents; }
                try { scan.Step(); } catch (InvalidOperationException) { retired = true; }
                ok &= refused && retired && scan.CursorG == 8 && skipped == 4 && gapEvents == 1;
                SelfTestHost.Check(ok, "planar advanced trigger rejects gaps and retires the failed scanner");
            }
            finally { gapSession.Dispose(); gapDevice.Dispose(); }

            bool transitionsOk = true;
            for (int scenario = 0; scenario < 4; scenario++)
            {
                var dev = new FrameTestDevice();
                var live = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                    new[] { "CH1" });
                try
                {
                    var scan = new PlanarAdvancedTriggerScanner(live,
                        new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 1, 2, 1000, -1, 4);
                    var frame = new PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { -4, -4, -4, -4 } }
                    };
                    dev.Emit(frame);
                    transitionsOk &= scan.Step() == PlanarAdvancedTriggerStep.Searching;
                    if (scenario == 0) live.Store.Reset(true);
                    else
                    {
                        frame.FirstSampleIndex = 4;
                        if (scenario == 1)
                        {
                            ChannelLinearMap changed = ChannelLinearMap.Identity(16);
                            changed.Slope = 2;
                            frame.LinearMaps = new[] { changed };
                        }
                        else if (scenario == 2) frame.SampleRateHz = 2000;
                        else frame.Format = SampleCodeFormat.Float64;
                        dev.Emit(frame);
                    }
                    bool refused = false;
                    try { scan.Step(); } catch (InvalidOperationException) { refused = true; }
                    transitionsOk &= refused;
                }
                finally { live.Dispose(); dev.Dispose(); }
            }
            SelfTestHost.Check(transitionsOk,
                "bounded planar advanced trigger refuses generation, calibration, rate and ingress changes");

            var floatDevice = new FrameTestDevice();
            var floatSession = new PlanarLiveSession(floatDevice, SampleCodeFormat.Float64, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var scan = new PlanarAdvancedTriggerScanner(floatSession,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 1, 2, 1000, -1, 4);
                floatDevice.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Float64Planes = new[] { new double[] { -2, double.NaN, 0, 1 } }
                });
                bool refused = false;
                try { scan.Step(); } catch (InvalidOperationException) { refused = true; }
                SelfTestHost.Check(refused, "bounded planar advanced trigger refuses non-finite scan samples");
            }
            finally { floatSession.Dispose(); floatDevice.Dispose(); }

            var estimateDevice = new FrameTestDevice();
            var estimateSession = new PlanarLiveSession(estimateDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var scan = new PlanarAdvancedTriggerScanner(estimateSession,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 1, 2, 1000, -1, 4);
                estimateDevice.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000, SampleIndexEstimated = true,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -2, -1, 0, 1 } }
                });
                SelfTestHost.Check(scan.Step() == PlanarAdvancedTriggerStep.Captured && scan.Capture.Estimated,
                    "bounded planar advanced trigger preserves estimated index provenance");
            }
            finally { estimateSession.Dispose(); estimateDevice.Dispose(); }
        }

        private static void CheckLargePlanarAdvancedTrigger()
        {
            const int n = 70000;
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 262144, null,
                new[] { "CH1", "CH2" });
            try
            {
                short[] signal = new short[n], companion = new short[n];
                for (int i = 0; i < n; i++)
                {
                    signal[i] = (short)(i < 35000 ? -1 : 0);
                    companion[i] = (short)(i % 2000 - 1000);
                }
                var scan = new PlanarAdvancedTriggerScanner(session,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 35000, 35000, 1000, -1, 4096);
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = n, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { signal, companion }
                });
                PlanarAdvancedTriggerStep status = PlanarAdvancedTriggerStep.Searching;
                for (int i = 0; i < 30 && status == PlanarAdvancedTriggerStep.Searching; i++) status = scan.Step();
                bool ok = status == PlanarAdvancedTriggerStep.Captured && scan.Capture != null
                    && scan.Capture.TriggerG == 35000 && scan.Capture.TriggerIndexInWindow == 35000
                    && scan.Examined == 35001 && scan.CursorG == n;
                if (ok)
                    for (int i = 0; i < n; i++)
                        ok &= scan.Capture.WindowsByPlane[0][i] == signal[i]
                            && scan.Capture.WindowsByPlane[1][i] == companion[i];
                SelfTestHost.Check(ok, "planar advanced trigger captures a multi-chunk window larger than 65536 samples");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarAdvancedTriggerRunner()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var sources = new[] { a, b };
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -3, -2, -1, 0, 1, 2, 3 },
                        new short[] { 10, 11, 12, 13, 14, 15, 16, 17 } }
                });
                var noCapture = PlanarAdvancedTriggerRunner.Capture(session, sources,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, 2, delegate { return true; });
                bool ok = noCapture == null && a.EmitWireIndex == 0 && b.EmitWireIndex == 0;
                int checks = 0;
                var partial = PlanarAdvancedTriggerRunner.Capture(session, sources,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, 2,
                    delegate { checks++; return checks >= 2; });
                ok &= partial == null && a.EmitWireIndex == 2 && b.EmitWireIndex == 2;
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var diag = new PlanarAdvancedTriggerDiagnostics();
                var capture = PlanarAdvancedTriggerRunner.Capture(session, sources,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, 2,
                    delegate { return DateTime.UtcNow.Ticks > deadline; }, diag);
                bool diagOk = diag.Outcome == "captured" && diag.InitialCursorG == 2 && diag.InitialPublishedG == 8
                    && diag.Steps == 2 && diag.ReadCalls == 2 && diag.Examined == 3
                    && diag.HasKnownLag && diag.MaxKnownLagSamples == 6 && diag.LastReadCursorG == 4
                    && diag.LastPublishedG == 8 && diag.LastSkippedSamples == 0
                    && diag.FirstStepDelayMs >= 0 && diag.TotalMs >= diag.FirstStepDelayMs && diag.MaxStepMs >= 0;
                SelfTestHost.Check(diagOk, "planar trigger diagnostics describe a captured scan without changing cursor behavior");
                ok &= capture != null && capture.TriggerG == 4 && capture.Examined == 3
                    && capture.TriggerIndexInWindow == 2 && a.EmitWireIndex == 7 && b.EmitWireIndex == 7
                    && SamplesMatch(capture.WindowsByPlane[0], new double[] { -2, -1, 0, 1, 2 })
                    && SamplesMatch(capture.WindowsByPlane[1], new double[] { 12, 13, 14, 15, 16 });
                b.SyncCursorTo(8);
                bool mismatch = false;
                try { PlanarAdvancedTriggerRunner.Capture(session, sources,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, 2, delegate { return true; }); }
                catch (ArgumentException) { mismatch = true; }
                ok &= mismatch && a.EmitWireIndex == 7 && b.EmitWireIndex == 8;
                SelfTestHost.Check(ok, "planar advanced runner advances aligned cursors, cancels cleanly and refuses mismatch");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarTriggerPacedRearm()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var sources = new[] { a, b };
                a.SyncCursorTo(0); b.SyncCursorTo(0);
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[8], new short[8] }
                });
                long blind = PlanarAdvancedTriggerRunner.RearmAtPublishedTail(session, sources, 1000, session.Store.CaptureSnapshot());
                bool ok = blind == 8 && a.CursorGOrUninitialized == 8 && b.CursorGOrUninitialized == 8
                    && PlanarAdvancedTriggerRunner.RearmAtPublishedTail(session, sources, 1000, session.Store.CaptureSnapshot()) == 0;
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 8, SampleCount = 5, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -2, -1, 0, 1, 2 }, new short[] { 1, 2, 3, 4, 5 } }
                });
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var cap = PlanarAdvancedTriggerRunner.Capture(session, sources,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, 4,
                    delegate { return DateTime.UtcNow.Ticks > deadline; });
                ok &= cap != null && cap.TriggerG == 10 && a.CursorGOrUninitialized == 13 && b.CursorGOrUninitialized == 13;
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 15, SampleCount = 2, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[2], new short[2] }
                });
                bool gapRefused = false;
                try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(session, sources, 1000, session.Store.CaptureSnapshot()); }
                catch (InvalidOperationException) { gapRefused = true; }
                ok &= gapRefused && a.CursorGOrUninitialized == 13 && b.CursorGOrUninitialized == 13;
                b.SyncCursorTo(14);
                bool mismatchRefused = false;
                try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(session, sources, 1000, session.Store.CaptureSnapshot()); }
                catch (InvalidOperationException) { mismatchRefused = true; }
                ok &= mismatchRefused && a.CursorGOrUninitialized == 13 && b.CursorGOrUninitialized == 14;
                SelfTestHost.Check(ok, "paced planar re-arm accounts blind samples, re-captures, and refuses gap or cursor mismatch");
            }
            finally { session.Dispose(); device.Dispose(); }

            var slowDevice = new FrameTestDevice();
            var slowSession = new PlanarLiveSession(slowDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(slowSession, slowDevice, 0, "CH1", 1000);
                source.SyncCursorTo(0);
                slowDevice.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 131073, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[131073] }
                });
                bool refused = false;
                try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(slowSession, new[] { source }, 1000, slowSession.Store.CaptureSnapshot()); }
                catch (InvalidOperationException) { refused = true; }
                SelfTestHost.Check(refused && source.CursorGOrUninitialized == 0,
                    "paced planar re-arm refuses an evicted unread interval without silently advancing");
                var oldBoundary = slowSession.Store.CaptureSnapshot();
                slowSession.Store.Reset(true);
                slowDevice.Emit(new PlanarFrameGroup {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[8] } });
                bool resetRefused = false;
                try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(slowSession, new[] { source }, 1000, oldBoundary); }
                catch (InvalidOperationException) { resetRefused = true; }
                SelfTestHost.Check(resetRefused && source.CursorGOrUninitialized == 0,
                    "paced planar re-arm refuses a reset even when indices overlap the old generation");
                var otherStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                bool foreignRefused = false, defaultRefused = false;
                try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(slowSession, new[] { source }, 1000, otherStore.CaptureSnapshot()); }
                catch (InvalidOperationException) { foreignRefused = true; }
                try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(slowSession, new[] { source }, 1000, default(PlanarStoreSnapshot)); }
                catch (InvalidOperationException) { defaultRefused = true; }
                SelfTestHost.Check(foreignRefused && defaultRefused && source.CursorGOrUninitialized == 0,
                    "paced planar re-arm refuses foreign and default snapshot tokens");
            }
            finally { slowSession.Dispose(); slowDevice.Dispose(); }

            // Model 40 ms of 3 MS/s production between small captures. The
            // test is deterministic and not a wall-clock throughput test.
            var fastDevice = new FrameTestDevice();
            var fastSession = new PlanarLiveSession(fastDevice, SampleCodeFormat.Int16, new[] { 0, 1, 2 }, 1048576, null,
                new[] { "CH1", "CH2", "CH3" });
            try
            {
                var sources = new[] {
                    new PlanarChannelStreamSource(fastSession, fastDevice, 0, "CH1", 3000000),
                    new PlanarChannelStreamSource(fastSession, fastDevice, 1, "CH2", 3000000),
                    new PlanarChannelStreamSource(fastSession, fastDevice, 2, "CH3", 3000000) };
                long index = 0, totalBlind = 0;
                bool repeated = true;
                for (int iteration = 0; iteration < 12; iteration++)
                {
                    short[] wave = new short[400];
                    for (int i = 0; i < wave.Length; i++) wave[i] = (short)(i < 200 ? -1 : 0);
                    fastDevice.Emit(new PlanarFrameGroup {
                        FirstSampleIndex = index, SampleCount = wave.Length, SampleRateHz = 3000000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { wave, wave, wave } });
                    index += wave.Length;
                    long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                    var capture = PlanarAdvancedTriggerRunner.Capture(fastSession, sources,
                        new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 150, 150, 3000000, 4096,
                        delegate { return DateTime.UtcNow.Ticks > deadline; });
                    if (capture == null) { repeated = false; break; }
                    short[] idle = new short[120000];
                    fastDevice.Emit(new PlanarFrameGroup {
                        FirstSampleIndex = index, SampleCount = idle.Length, SampleRateHz = 3000000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { idle, idle, idle } });
                    index += idle.Length;
                    long expectedBlind = index - sources[0].CursorGOrUninitialized;
                    long blind = PlanarAdvancedTriggerRunner.RearmAtPublishedTail(fastSession, sources, 3000000, fastSession.Store.CaptureSnapshot());
                    totalBlind += blind;
                    repeated &= blind == expectedBlind && blind >= 120000
                        && sources[0].CursorGOrUninitialized == index && sources[1].CursorGOrUninitialized == index
                        && sources[2].CursorGOrUninitialized == index;
                }
                SelfTestHost.Check(repeated && totalBlind >= 12L * 120000,
                    "paced planar trigger repeats small 3M captures with explicitly counted dead time");
            }
            finally { fastSession.Dispose(); fastDevice.Dispose(); }
        }

        private sealed class RecordingTrigger : IStreamTrigger
        {
            public readonly List<double> Values = new List<double>();
            private readonly long _fireAt;
            public RecordingTrigger(long fireAt) { _fireAt = fireAt; }
            public void Reset() { }
            public long Feed(long index, double value)
            {
                Values.Add(value);
                return index == _fireAt ? index : -1;
            }
        }

        private sealed class RecordingPairedTrigger : IPairedStreamTrigger
        {
            public readonly List<double> Clock = new List<double>();
            public readonly List<double> Data = new List<double>();
            private double _pending;
            public void Reset() { }
            public void SetData(double data) { _pending = data; }
            public long Feed(long index, double sample)
            {
                Clock.Add(sample); Data.Add(_pending);
                return index == 150 ? index : -1;
            }
        }

        private static void CheckPlanarAcPacedRearm()
        {
            const int n = 400, tail = 120000;
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1, 2 }, 1048576, null,
                new[] { "CH1", "CH2", "CH3" });
            try
            {
                var sources = new[] {
                    new PlanarChannelStreamSource(session, device, 0, "CH1", 3000000),
                    new PlanarChannelStreamSource(session, device, 1, "CH2", 3000000),
                    new PlanarChannelStreamSource(session, device, 2, "CH3", 3000000) };
                short[] head = new short[n], following = new short[tail];
                for (int i = 0; i < n; i++) head[i] = (short)(300 + (i % 60 < 30 ? -100 : 100));
                for (int i = 0; i < tail; i++) following[i] = (short)(300 + ((i + n) % 60 < 30 ? -100 : 100));
                var expected = new RecordingTrigger(150);
                var oracle = new AcCoupledStreamTrigger(expected, 3000000);
                for (int i = 0; i < n; i++) oracle.Feed(i, head[i]);
                for (int i = 0; i < tail; i++) oracle.Feed(i + n, following[i]);
                var seen = new RecordingTrigger(150);
                var trigger = new AcCoupledStreamTrigger(seen, 3000000);
                var boundary = session.Store.CaptureSnapshot();
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = n, SampleRateHz = 3000000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { head, head, head } });
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var capture = PlanarAdvancedTriggerRunner.Capture(session, sources, trigger, 0, -1, 150, 150,
                    3000000, 4096, delegate { return DateTime.UtcNow.Ticks > deadline; });
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = n, SampleCount = tail, SampleRateHz = 3000000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { following, following, following } });
                long matches;
                long fed = PlanarAdvancedTriggerRunner.FeedPacedRearm(session, sources, trigger, 0, -1,
                    capture, 3000000, boundary, null, out matches);
                bool equal = capture != null && fed == n + tail - capture.Examined && matches == 0
                    && seen.Values.Count == expected.Values.Count && sources[0].CursorGOrUninitialized == n + tail
                    && sources[1].CursorGOrUninitialized == n + tail && sources[2].CursorGOrUninitialized == n + tail;
                if (equal) for (int i = 0; i < seen.Values.Count; i++)
                    if (Math.Abs(seen.Values[i] - expected.Values[i]) > 1e-12) { equal = false; break; }
                SelfTestHost.Check(equal, "AC paced re-arm feeds post and 120k tail continuously like uninterrupted AC oracle");
                bool repeated = true; long grid = n + tail;
                for (int iteration = 0; iteration < 10; iteration++)
                {
                    var nextBoundary = session.Store.CaptureSnapshot();
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = grid, SampleCount = n, SampleRateHz = 3000000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { head, head, head } });
                    grid += n;
                    deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                    var next = PlanarAdvancedTriggerRunner.Capture(session, sources, trigger, 0, -1, 150, 150,
                        3000000, 4096, delegate { return DateTime.UtcNow.Ticks > deadline; });
                    if (next == null) { repeated = false; break; }
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = grid, SampleCount = tail, SampleRateHz = 3000000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { following, following, following } });
                    grid += tail;
                    long decisions;
                    long fedAgain = PlanarAdvancedTriggerRunner.FeedPacedRearm(session, sources, trigger, 0, -1,
                        next, 3000000, nextBoundary, null, out decisions);
                    repeated &= fedAgain == n + tail - next.Examined && sources[0].CursorGOrUninitialized == grid
                        && sources[1].CursorGOrUninitialized == grid && sources[2].CursorGOrUninitialized == grid;
                }
                SelfTestHost.Check(repeated && grid > 1048576,
                    "AC paced re-arm repeats 3M small captures across retention wrap without cursor backlog");
            }
            finally { session.Dispose(); device.Dispose(); }

            var gapDevice = new FrameTestDevice();
            var gapSession = new PlanarLiveSession(gapDevice, SampleCodeFormat.Int16, new[] { 0 }, 262144, null, new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(gapSession, gapDevice, 0, "CH1", 1000);
                var sources = new[] { source };
                var trigger = new AcCoupledStreamTrigger(new RecordingTrigger(150), 1000);
                var boundary = gapSession.Store.CaptureSnapshot();
                gapDevice.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = n, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[n] } });
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var capture = PlanarAdvancedTriggerRunner.Capture(gapSession, sources, trigger, 0, -1, 150, 150,
                    1000, 4096, delegate { return DateTime.UtcNow.Ticks > deadline; });
                gapDevice.Emit(new PlanarFrameGroup { FirstSampleIndex = 405, SampleCount = 10, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[10] } });
                bool refused = false; long observed;
                try { PlanarAdvancedTriggerRunner.FeedPacedRearm(gapSession, sources, trigger, 0, -1,
                    capture, 1000, boundary, null, out observed); }
                catch (WireCaptureDiscontinuityException) { refused = true; }
                SelfTestHost.Check(refused, "AC paced re-arm classifies a known gap before feeding as a recoverable discontinuity");
                bool badRate = false, foreign = false;
                try { PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(gapSession, sources, capture, 999, boundary); }
                catch (ArgumentException) { badRate = true; }
                var foreignStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                try { PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(gapSession, sources, capture, 1000, foreignStore.CaptureSnapshot()); }
                catch (InvalidOperationException) { foreign = true; }
                SelfTestHost.Check(badRate && foreign && source.NextWireIndex == 300,
                    "gap recovery refuses a rate or store identity mismatch before moving the cursor");
                long skipped = PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(gapSession, sources, capture, 1000, boundary);
                bool recovered = skipped == 115 && source.NextWireIndex == 415;
                // A brand-new trigger and scanner start at the recovery frontier;
                // no pre-trigger sample may come from before that frontier.
                gapDevice.Emit(new PlanarFrameGroup { FirstSampleIndex = 415, SampleCount = 400, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[400] } });
                var fresh = new AcCoupledStreamTrigger(new RecordingTrigger(150), 1000);
                var next = PlanarAdvancedTriggerRunner.Capture(gapSession, sources, fresh, 0, -1, 150, 150,
                    1000, 4096, delegate { return DateTime.UtcNow.Ticks > deadline; });
                recovered &= next != null && next.TriggerG - next.TriggerIndexInWindow >= 415;
                SelfTestHost.Check(recovered, "gap recovery skips an explicitly unmonitored interval and captures only fresh prehistory");
            }
            finally { gapSession.Dispose(); gapDevice.Dispose(); }

            var pairDevice = new FrameTestDevice();
            var pairSession = new PlanarLiveSession(pairDevice, SampleCodeFormat.Int16, new[] { 0, 1 }, 262144, null,
                new[] { "CH1", "CH2" });
            try
            {
                var sources = new[] { new PlanarChannelStreamSource(pairSession, pairDevice, 0, "CH1", 1000),
                    new PlanarChannelStreamSource(pairSession, pairDevice, 1, "CH2", 1000) };
                var clock = new short[6000]; var data = new short[6000];
                for (int i = 0; i < clock.Length; i++) { clock[i] = (short)(i % 77 - 25); data[i] = (short)(200 - i % 59); }
                var oracleRecording = new RecordingPairedTrigger();
                var oracle = new AcCoupledPairedStreamTrigger(oracleRecording, true, true, 1000);
                for (int i = 0; i < clock.Length; i++) { oracle.SetData(data[i]); oracle.Feed(i, clock[i]); }
                var recording = new RecordingPairedTrigger();
                var trigger = new AcCoupledPairedStreamTrigger(recording, true, true, 1000);
                var boundary = pairSession.Store.CaptureSnapshot();
                pairDevice.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = clock.Length, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { clock, data } });
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var capture = PlanarAdvancedTriggerRunner.Capture(pairSession, sources, trigger, 0, 1, 150, 150,
                    1000, 4096, delegate { return DateTime.UtcNow.Ticks > deadline; });
                long decisions;
                long fed = PlanarAdvancedTriggerRunner.FeedPacedRearm(pairSession, sources, trigger, 0, 1,
                    capture, 1000, boundary, null, out decisions);
                bool ok = fed == clock.Length - capture.Examined && decisions == 0
                    && recording.Clock.Count == oracleRecording.Clock.Count && recording.Data.Count == oracleRecording.Data.Count;
                if (ok) for (int i = 0; i < recording.Clock.Count; i++)
                    if (Math.Abs(recording.Clock[i] - oracleRecording.Clock[i]) > 1e-12
                        || Math.Abs(recording.Data[i] - oracleRecording.Data[i]) > 1e-12) { ok = false; break; }
                SelfTestHost.Check(ok, "paired AC paced re-arm preserves aligned clock and data filter state across blocks");
            }
            finally { pairSession.Dispose(); pairDevice.Dispose(); }
        }

        private static void CheckPlanarGapRecoveryPaired()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var sources = new[] { new PlanarChannelStreamSource(session, device, 0, "CH1", 1000),
                    new PlanarChannelStreamSource(session, device, 1, "CH2", 1000) };
                var boundary = session.Store.CaptureSnapshot();
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 400, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[400], new short[400] } });
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var capture = PlanarAdvancedTriggerRunner.Capture(session, sources,
                    new AcCoupledStreamTrigger(new RecordingTrigger(150), 1000), 0, -1, 150, 150,
                    1000, 4096, delegate { return DateTime.UtcNow.Ticks > deadline; });
                bool noGap = false;
                try { PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(session, sources, capture, 1000, boundary); }
                catch (InvalidOperationException) { noGap = true; }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 405, SampleCount = 10, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[10], new short[10] } });
                bool dcGap = false;
                try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(session, sources, 1000, boundary); }
                catch (WireCaptureDiscontinuityException) { dcGap = true; }
                var reversed = new[] { sources[1], sources[0] };
                bool wrongOrder = false;
                try { PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(session, reversed, capture, 1000, boundary); }
                catch (InvalidOperationException) { wrongOrder = true; }
                long skipped = PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(session, sources, capture, 1000, boundary);
                bool repeated = false;
                try { PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(session, sources, capture, 1000, boundary); }
                catch (InvalidOperationException) { repeated = true; }
                SelfTestHost.Check(noGap && dcGap && wrongOrder && repeated && skipped == 115
                    && sources[0].NextWireIndex == 415 && sources[1].NextWireIndex == 415,
                    "paired gap recovery refuses absent gap, wrong plane order and reused capture; advances both sources together");
                session.Store.Reset(true);
                bool reset = false;
                try { PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(session, sources, capture, 1000, boundary); }
                catch (InvalidOperationException) { reset = true; }
                SelfTestHost.Check(reset, "gap recovery refuses a reset store generation");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarGapRecoveryRepeated()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1, 2 }, 262144, null,
                new[] { "CH1", "CH2", "CH3" });
            try
            {
                var sources = new[] { new PlanarChannelStreamSource(session, device, 0, "CH1", 3000000),
                    new PlanarChannelStreamSource(session, device, 1, "CH2", 3000000),
                    new PlanarChannelStreamSource(session, device, 2, "CH3", 3000000) };
                long start = 0;
                bool ok = true;
                for (int round = 0; round < 100; round++)
                {
                    var boundary = session.Store.CaptureSnapshot();
                    var values = new[] { new short[400], new short[400], new short[400] };
                    for (int p = 0; p < 3; p++)
                        for (int i = 0; i < 400; i++) values[p][i] = (short)(round + p * 100);
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 400, SampleRateHz = 3000000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = values });
                    var trigger = new AcCoupledStreamTrigger(new RecordingTrigger(150), 3000000);
                    long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                    var capture = PlanarAdvancedTriggerRunner.Capture(session, sources, trigger, 0, -1,
                        150, 150, 3000000, 4096, delegate { return DateTime.UtcNow.Ticks > deadline; });
                    if (capture == null || capture.TriggerG - capture.TriggerIndexInWindow < start) { ok = false; break; }
                    for (int p = 0; p < 3; p++)
                        for (int i = 0; i < capture.WindowsByPlane[p].Length; i++)
                            if (capture.WindowsByPlane[p][i] != round + p * 100) ok = false;
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = start + 405, SampleCount = 10,
                        SampleRateHz = 3000000, Format = SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2", "CH3" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[10], new short[10], new short[10] } });
                    bool gap = false; long observed;
                    try { PlanarAdvancedTriggerRunner.FeedPacedRearm(session, sources, trigger, 0, -1, capture,
                        3000000, boundary, null, out observed); }
                    catch (WireCaptureDiscontinuityException) { gap = true; }
                    long skipped = PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(session, sources, capture, 3000000, boundary);
                    ok &= gap && skipped == 115;
                    start += 415;
                    for (int p = 0; p < 3; p++) ok &= sources[p].NextWireIndex == start;
                    if (!ok) break;
                }
                SelfTestHost.Check(ok, "three-plane simulated 3M paced re-arm recovers 100 gaps with fresh non-crossing captures");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarOutputRateEstimate()
        {
            var counter = new PlanarOutputRateEstimate();
            bool ok = counter.Add(3, 3, 2) == 0 && counter.Add(3, 3, 2) == 3
                && counter.Add(300, 3, 2) == 150;
            // Discard an incomplete group on a shape change; never reinterpret
            // the previous mode's remainder as a sample in the new mode.
            ok &= counter.Add(3, 3, 2) == 0 && counter.Add(3, 3, 1) == 3;
            ok &= counter.Add(2, 1, 3) == 0 && counter.Add(1, 1, 3) == 1;
            counter.Reset();
            ok &= counter.Add(2, 1, 3) == 0 && counter.Add(1, 1, 3) == 1;
            // This is exactly how the direct consumer increments each plane:
            // the aggregate estimate must be used once, not independently
            // floored for every tick.
            counter.Reset();
            long perPlane = 0;
            for (int i = 0; i < 9; i++) perPlane += counter.Add(3, 3, 4) / 3;
            ok &= perPlane == 2;
            perPlane += counter.Add(3, 3, 2) / 3; // shape change retires carry
            perPlane += counter.Add(3, 3, 2) / 3;
            ok &= perPlane == 3;
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.HighRes,
                AcquireMode.PeakDetect, AcquireMode.Envelope, AcquireMode.Average })
            {
                counter.Reset();
                long ratio = PlanarConditioningTracker.RawSamplesPerOutputSample(mode, 4);
                long expected = mode == AcquireMode.HighRes ? 375 : 750;
                ok &= counter.Add(3000, 3, ratio) == expected;
            }
            bool refused = false;
            try { counter.Add(-1, 1, 1); } catch (ArgumentOutOfRangeException) { refused = true; }
            SelfTestHost.Check(ok && refused, "planar processed-rate estimate carries fractional groups and resets across shape changes");
        }

        private static void CheckPlanarIngressProgress()
        {
            var watch = new PlanarIngressProgressMonitor();
            object first = new object(), second = new object();
            double age;
            bool ok = !watch.Observe(first, 0, 0, 3000000, out age)
                && !watch.Observe(first, 10, 1000, 3000000, out age)
                && !watch.Observe(first, 10, 3999, 3000000, out age)
                && watch.Observe(first, 10, 4000, 3000000, out age) && age == 3.0
                && !watch.Observe(first, 11, 4100, 3000000, out age)
                && !watch.Observe(second, 0, 9000, 3000000, out age)
                && !watch.Observe(null, 0, 13000, 3000000, out age)
                && !watch.Observe(second, 1, 14000, 3000000, out age);
            // At slow rates the threshold grows with the 8192-sample
            // conservative batch allowance, avoiding a 3 s false alarm.
            ok &= !watch.Observe(second, 1, 18000, 1000, out age)
                && watch.Observe(second, 1, 22192, 1000, out age)
                && !watch.Observe(second, 0, 22200, 1000, out age)
                && !watch.Observe(second, 0, 100, 1000, out age);
            SelfTestHost.Check(ok, "planar ingress progress detects stalls and resets on data, session, stop, counter or clock changes");
        }

        private static void CheckPlanarConsumerProgress()
        {
            var monitor = new PlanarConsumerProgressMonitor();
            object a = new object(), b = new object(); double age;
            bool ok = !monitor.Observe(a, 1, 10, 0, 3000, out age)
                && !monitor.Observe(a, 2, 10, 1000, 3000, out age)
                && !monitor.Observe(a, 3, 10, 2999, 3000, out age)
                && monitor.Observe(a, 4, 10, 3000, 3000, out age) && age == 3.0
                && !monitor.Observe(a, 5, 11, 3100, 3000, out age)
                && !monitor.Observe(a, 5, 11, 8000, 3000, out age) // ingress outage
                && !monitor.Observe(a, 6, 11, 8100, 3000, out age) // grace after resume
                && !monitor.Observe(a, 7, 11, 10000, 3000, out age)
                && monitor.Observe(a, 8, 11, 11100, 3000, out age)
                && !monitor.Observe(null, 0, 0, 11200, 3000, out age)
                && !monitor.Observe(b, 1, 0, 12000, 3000, out age)
                && !monitor.Observe(b, 0, 0, 12100, 3000, out age)
                && !monitor.Observe(b, 1, 0, 1, 3000, out age);
            SelfTestHost.Check(ok, "consumer progress distinguishes active ingress, resume, new owner and clock resets");
        }

        private static void CheckPlanarPersistenceBudget()
        {
            // Task 8: the formula itself is unchanged; the counters only observe it.
            PlanarPersistenceBudget.ResetCounters();
            int budget = PlanarPersistenceBudget.OutputBudget(3000000, 3);
            SelfTestHost.Check(budget == 65536
                && PlanarPersistenceBudget.OutputBudget(1638400, 3) == 65536
                && PlanarPersistenceBudget.OutputBudget(100000, 3) == 131072 / 3
                && PlanarPersistenceBudget.OutputBudget(0, 3) == 131072 / 3
                && PlanarPersistenceBudget.OutputBudget(-1, 3) == 131072 / 3
                && PlanarPersistenceBudget.OutputBudget(10000, 3) == 131072 / 3,
                "persistence budget behavior is unchanged (Task 8: exact ceiling values)");
            // Task 8: the saturation counter ticks exactly when the rate ceiling binds.
            PlanarPersistenceBudget.ResetCounters();
            int saturated = PlanarPersistenceBudget.OutputBudget(3000000, 3);
            long satTicks = PlanarPersistenceBudget.BudgetSaturatedTicks;
            int baseOnly = PlanarPersistenceBudget.OutputBudget(100000, 3);
            long baseTicks = PlanarPersistenceBudget.BudgetSaturatedTicks;
            SelfTestHost.Check(saturated == 65536 && satTicks == 1 && baseOnly == 131072 / 3 && baseTicks == 1,
                "persistence budget saturation counter increments only when the rate ceiling binds (Task 8)");
            // Task 8: ResetCounters clears all four counters for a per-run budget.
            PlanarPersistenceBudget.ResetCounters();
            SelfTestHost.Check(PlanarPersistenceBudget.BudgetSaturatedTicks == 0
                && PlanarPersistenceBudget.WindowCapHitTicks == 0
                && PlanarPersistenceBudget.CarryCapHitTicks == 0
                && PlanarPersistenceBudget.TruncatedOutputSamples == 0,
                "persistence budget counters reset per run (Task 8)");
            bool ok = true;
            AcquireMode[] modes = { AcquireMode.Sample, AcquireMode.PeakDetect,
                AcquireMode.Envelope, AcquireMode.HighRes, AcquireMode.Average };
            foreach (var mode in modes)
            foreach (int decim in new[] { 1, 2, 7 })
            foreach (int window in new[] { 7, 600, 80000 })
            {
                int carry = window > 100 ? 89 : 3;
                int capacity = window + 144000 + 1024;
                int take = PlanarPersistenceBudget.RawReadLimit(budget, window, carry, capacity,
                    0, mode, decim, 65536);
                if (take == 0) { ok = false; continue; }
                double[] src = new double[take], dst = new double[take];
                for (int i = 0; i < take; i++) src[i] = Math.Sin(i * 0.01);
                int outCount;
                PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(src, take, mode, decim, 4, dst, out outCount);
                long windows = Math.Min(256L, Math.Max(1L, budget / (long)window));
                ok &= outCount <= budget && outCount + carry <= capacity
                    && outCount + carry <= windows * window + window - 1L;
                int next = PlanarPersistenceBudget.RawReadLimit(budget, window, carry + outCount,
                    capacity, outCount, mode, decim, 65536);
                ok &= next >= 0 && next <= 65536;
            }
            ok &= PlanarPersistenceBudget.RawReadLimit(budget, 600, 0, 100000,
                budget, AcquireMode.Sample, 1, 65536) == 0;
            ok &= PlanarPersistenceBudget.RawReadLimit(budget, 600, 100, 100,
                0, AcquireMode.Sample, 1, 65536) == 0;
            SelfTestHost.Check(ok, "persistence reads fit bounded paint and carry for all acquire groups");
            ok = PlanarPersistenceBudget.MustDrainBeforeDiscontinuity(3, false, 600, 600)
                && PlanarPersistenceBudget.MustDrainBeforeDiscontinuity(0, true, 1200, 600)
                && !PlanarPersistenceBudget.MustDrainBeforeDiscontinuity(3, false, 599, 600)
                && !PlanarPersistenceBudget.MustDrainBeforeDiscontinuity(0, false, 1200, 600);
            SelfTestHost.Check(ok, "persistence preserves complete windows before gaps or eviction");

            var seamStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            var identity = ChannelLinearMap.Identity(16);
            seamStore.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 6,
                SampleRateHz = 1000, Format = SampleCodeFormat.Int16, LinearMaps = new[] { identity },
                Int16Planes = new[] { new short[] { 1, 2, 3, 4, 5, 6 } } });
            seamStore.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 9, SampleCount = 3,
                SampleRateHz = 1000, Format = SampleCodeFormat.Int16, LinearMaps = new[] { identity },
                Int16Planes = new[] { new short[] { 7, 8, 9 } } });
            var seamCarry = new ScopeAcquisition.DeepRing(20); var sample = new double[8];
            long cursor = 0, start, skipped, published, remaining; int gaps; bool overflow, hole, rateEnd, estimated; double rate;
            int pre = seamStore.TryCopyNextContiguousCalibratedSegment(0, ref cursor, sample, 8,
                out start, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out published, out remaining);
            seamCarry.AddRange(sample, 0, pre);
            long beforeGap = cursor;
            int post = seamStore.TryCopyNextContiguousCalibratedSegment(0, ref cursor, sample, 8,
                out start, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out published, out remaining);
            ok = pre == 6 && post == 3 && skipped == 3 && start == 9
                && PlanarPersistenceBudget.MustDrainBeforeDiscontinuity(skipped, overflow, seamCarry.Count, 3);
            cursor = beforeGap; // same retry policy as UI; discard post-gap scratch
            var preWindow = new double[3]; seamCarry.CopyHead(preWindow); seamCarry.RemoveHead(3);
            ok &= preWindow[0] == 1 && preWindow[2] == 3;
            seamCarry.CopyHead(preWindow); seamCarry.RemoveHead(3);
            ok &= preWindow[0] == 4 && preWindow[2] == 6;
            post = seamStore.TryCopyNextContiguousCalibratedSegment(0, ref cursor, sample, 8,
                out start, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out published, out remaining);
            ok &= post == 3 && start == 9 && skipped == 3 && sample[0] == 7 && sample[2] == 9;
            SelfTestHost.Check(ok, "persistence gap retry preserves two complete pre-gap windows and post-gap data");

            // Deterministic scheduling model, not WPF or hardware throughput.
            // At 3M/ch and 60 ticks/sec, exactly 50k/ch arrives per tick.
            long pending = 0, paintedTotal = 0;
            int carried = 0;
            for (int tick = 0; tick < 600; tick++)
            {
                pending += 50000;
                long fed = 0;
                for (int pass = 0; pass < 4; pass++)
                {
                    int limit = PlanarPersistenceBudget.RawReadLimit(budget, 600, carried,
                        145624, fed, AcquireMode.Sample, 1, 65536);
                    int take = (int)Math.Min(pending, limit);
                    if (take <= 0) break;
                    pending -= take; fed += take; carried += take;
                }
                int painted = (int)Math.Min(256L, Math.Min((long)carried / 600, budget / 600));
                carried -= painted * 600; paintedTotal += painted * 600;
                if (carried >= 600) ok = false;
            }
            ok &= pending == 0 && paintedTotal + carried == 30000000;
            SelfTestHost.Check(ok, "persistence scheduling model avoids self-inflicted drops at nominal 3M with 60 ticks/s");

            var ring = new ScopeAcquisition.DeepRing(4);
            double[] scratch = { -9, 1, 2, 3, 4, 5, 6, -9 };
            ring.AddRange(scratch, 1, 3); // [1,2,3]
            ring.RemoveHead(2);          // [3]
            ring.AddRange(scratch, 4, 2); // [3,4,5], wraps
            double[] got = new double[3]; ring.CopyHead(got);
            ok = got[0] == 3 && got[1] == 4 && got[2] == 5 && ring.DroppedSamples == 0;
            ring.AddRange(scratch, 1, 6); // oversized, keep [3,4,5,6]
            got = new double[4]; ring.CopyHead(got);
            ok &= got[0] == 3 && got[1] == 4 && got[2] == 5 && got[3] == 6
                && ring.TotalAppended == 11 && ring.DroppedSamples == 5;
            bool bad = false;
            try { ring.AddRange(scratch, 7, 2); } catch (ArgumentOutOfRangeException) { bad = true; }
            scratch[3] = 99; // copy ownership: ring must not follow scratch mutation
            ok &= bad && ring[0] == 3;
            SelfTestHost.Check(ok, "persistence scratch-range ring copy owns bytes across wrap and oversized append");

            var rng = new Random(7321); var model = new System.Collections.Generic.List<double>();
            ring = new ScopeAcquisition.DeepRing(7); long offered = 0, overwritten = 0;
            ok = true;
            for (int iteration = 0; iteration < 1000; iteration++)
            {
                if (rng.Next(4) == 0)
                {
                    int remove = rng.Next(12);
                    ring.RemoveHead(remove); model.RemoveRange(0, Math.Min(remove, model.Count));
                }
                else
                {
                    var values = new double[16];
                    for (int i = 0; i < values.Length; i++) values[i] = iteration * 100 + i;
                    int offset = rng.Next(8), count = rng.Next(9);
                    ring.AddRange(values, offset, count); offered += count;
                    for (int i = 0; i < count; i++)
                    {
                        if (model.Count == 7) { model.RemoveAt(0); overwritten++; }
                        model.Add(values[offset + i]);
                    }
                }
                var actual = new double[model.Count]; ring.CopyHead(actual);
                ok &= ring.Count == model.Count && ring.TotalAppended == offered && ring.DroppedSamples == overwritten;
                for (int i = 0; i < actual.Length; i++) ok &= actual[i] == model[i];
            }
            SelfTestHost.Check(ok, "range ring matches independent queue model across randomized wraps, drains and overflows");
        }

        private static void CheckPlanarAdvancedTriggerParity()
        {
            short[] signal = { -4, -3, -2, -1, -2, -1, 0, 1, 2, 3, 4, 3, 2, 1, 0, -1, -2, -3 };
            short[] companion = { 10, 10, 10, 10, 10, 10, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21 };
            bool all = true;
            foreach (int chunk in new[] { 2, 3, 5, 8 })
            foreach (bool paired in new[] { false, true })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                    new[] { "CH1", "CH2" });
                try
                {
                    var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                    var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                    device.Emit(new PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = signal.Length, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { signal, companion }
                    });
                    IStreamTrigger directTrigger = paired ? (IStreamTrigger)new PlanarPairedTestTrigger()
                        : new WindowTrigger(-0.5, 0.5, WindowEvent.Enter);
                    IStreamTrigger oldTrigger = paired ? (IStreamTrigger)new PlanarPairedTestTrigger()
                        : new WindowTrigger(-0.5, 0.5, WindowEvent.Enter);
                    var scanner = new PlanarAdvancedTriggerScanner(session, directTrigger, 0, paired ? 1 : -1,
                        3, 4, 1000, -1, chunk);
                    PlanarAdvancedTriggerStep status = PlanarAdvancedTriggerStep.Searching;
                    for (int i = 0; i < signal.Length && status == PlanarAdvancedTriggerStep.Searching; i++)
                        status = scanner.Step();
                    long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                    var legacy = TriggeredAcquisition.CaptureMultiAdvanced(new ISampleSource[] { a, b }, 0,
                        oldTrigger, 3, 4, chunk, delegate { return DateTime.UtcNow.Ticks > deadline; },
                        paired ? 1 : -1, true);
                    long expected = paired ? 7 : 6;
                    bool ok = status == PlanarAdvancedTriggerStep.Captured && scanner.Capture != null
                        && scanner.Capture.TriggerG == expected && scanner.Capture.TriggerIndexInWindow == 3
                        && scanner.Capture.Examined == expected + 1 && scanner.CursorG == expected + 4
                        && legacy.Triggered && legacy.TriggerAbsoluteIndex == expected
                        && legacy.TriggerIndexInWindow == 3 && legacy.Examined == expected + 1;
                    if (ok)
                    {
                        for (int i = 0; i < 7; i++)
                            ok &= scanner.Capture.WindowsByPlane[0][i] == signal[(int)expected - 3 + i]
                                && scanner.Capture.WindowsByPlane[1][i] == companion[(int)expected - 3 + i]
                                && scanner.Capture.WindowsByPlane[0][i] == legacy.Windows[0][i]
                                && scanner.Capture.WindowsByPlane[1][i] == legacy.Windows[1][i];
                    }
                    all &= ok;
                }
                finally { session.Dispose(); device.Dispose(); }
            }
            SelfTestHost.Check(all, "bounded planar advanced and paired scans match legacy and hand-indexed windows across chunk sizes");
        }

        private static void CheckPlanarAdvancedPendingFailures()
        {
            bool all = true;
            foreach (bool evict in new[] { false, true })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                    new[] { "CH1" });
                try
                {
                    var scan = new PlanarAdvancedTriggerScanner(session,
                        new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, -1, 8);
                    var frame = new PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 5, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { -4, -3, -2, -1, 0 } }
                    };
                    device.Emit(frame);
                    bool ok = scan.Step() == PlanarAdvancedTriggerStep.WaitingForPost && scan.Capture == null;
                    frame.FirstSampleIndex = evict ? 5 : 8;
                    // The store rounds to at least two pages; fill its actual
                    // capacity so the pending pre-window really is evicted.
                    frame.SampleCount = evict ? checked((int)session.Store.RetentionCapacitySamples) : 4;
                    frame.Int16Planes = new[] { new short[frame.SampleCount] };
                    device.Emit(frame);
                    bool refused = false, retired = false, recoverable = false;
                    try { scan.Step(); }
                    catch (WireCaptureDiscontinuityException) { refused = true; recoverable = true; }
                    catch (InvalidOperationException) { refused = true; }
                    try { scan.Step(); } catch (InvalidOperationException) { retired = true; }
                    all &= ok && refused && retired && recoverable == !evict && scan.Capture == null;
                }
                finally { session.Dispose(); device.Dispose(); }
            }
            SelfTestHost.Check(all, "pending planar advanced window rejects later gap or eviction without publishing capture");
        }

        private static void CheckPlanarAdvancedIrrecoverableFailures()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var scan = new PlanarAdvancedTriggerScanner(session,
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 2, 3, 1000, -1, 2);
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -4, -4, -4 } }
                };
                device.Emit(frame);
                bool ok = scan.Step() == PlanarAdvancedTriggerStep.Searching;
                frame.FirstSampleIndex = 4;
                frame.SampleCount = checked((int)session.Store.RetentionCapacitySamples);
                frame.Int16Planes = new[] { new short[frame.SampleCount] };
                device.Emit(frame);
                bool fatal = false;
                try { scan.Step(); }
                catch (WireCaptureDiscontinuityException) { }
                catch (InvalidOperationException) { fatal = true; }
                SelfTestHost.Check(ok && fatal && scan.Capture == null,
                    "planar advanced scan overrun is fatal rather than a silent retry");
            }
            finally { session.Dispose(); device.Dispose(); }

            var estimateDevice = new FrameTestDevice();
            var estimateSession = new PlanarLiveSession(estimateDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            bool previousPolicy = TriggeredAcquisition.AllowApproximateTrigger;
            try
            {
                var source = new PlanarChannelStreamSource(estimateSession, estimateDevice, 0, "CH1", 1000);
                estimateDevice.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000, SampleIndexEstimated = true,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -2, -1, 0, 1 } }
                });
                TriggeredAcquisition.AllowApproximateTrigger = false;
                bool fatal = false;
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                try { PlanarAdvancedTriggerRunner.Capture(estimateSession, new[] { source },
                    new WindowTrigger(-0.5, 0.5, WindowEvent.Enter), 0, -1, 1, 2, 1000, 4,
                    delegate { return DateTime.UtcNow.Ticks > deadline; }); }
                catch (WireCaptureDiscontinuityException) { }
                catch (InvalidOperationException) { fatal = true; }
                SelfTestHost.Check(fatal && source.EmitWireIndex == 0,
                    "strict planar advanced trigger rejects estimated index without retry or consumption");
            }
            finally
            {
                TriggeredAcquisition.AllowApproximateTrigger = previousPolicy;
                estimateSession.Dispose(); estimateDevice.Dispose();
            }
        }

        private static void CheckTriggerEvictionBeforeFirstScan()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                // Source exists before ingress. Never reading it must not turn
                // a later retained-first substitution into a clean start.
                var source = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -4, -4, -4 } }
                };
                device.Emit(frame);
                int capacity = checked((int)session.Store.RetentionCapacitySamples);
                short[] tail = new short[capacity];
                for (int i = 0; i < tail.Length; i++) tail[i] = -1;
                tail[PlanarAcquisitionStore.PageSamples - 4 + 10] = 1;
                frame.FirstSampleIndex = 4; frame.SampleCount = capacity;
                frame.Int16Planes = new[] { tail }; device.Emit(frame);
                bool ok = source.CursorGOrUninitialized == -1 && source.EmitWireIndex > 0;
                long search = -1, trigger; double rate; bool estimated, overflow;
                session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                    0, 0, 0, 2, 2, 4096, new ChannelLinearMap[1], new[] { new double[4] },
                    out trigger, out rate, out estimated, out overflow, true);
                bool fatal = false;
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var diagnostics = new PlanarAdvancedTriggerDiagnostics();
                try { PlanarAdvancedTriggerRunner.Capture(session, new[] { source },
                    new EdgeStreamTrigger(0, TriggerEdge.Rising), 0, -1, 2, 2, 1000, 4096,
                    delegate { return DateTime.UtcNow.Ticks > deadline; }, diagnostics); }
                catch (WireCaptureDiscontinuityException) { }
                catch (InvalidOperationException) { fatal = true; }
                SelfTestHost.Check(ok && overflow && fatal,
                    "planar edge and advanced triggers report eviction before the first scan");
                SelfTestHost.Check(diagnostics.Outcome == "fault" && diagnostics.Steps == 1
                    && diagnostics.ReadCalls == 1 && diagnostics.Examined == 0
                    && diagnostics.InitialCursorG == -1 && diagnostics.LastReadCursorG == -1
                    && diagnostics.LastSkippedSamples > 0 && diagnostics.LastPublishedG > diagnostics.LastSkippedSamples
                    && !diagnostics.HasKnownLag && diagnostics.FirstStepDelayMs >= 0,
                    "trigger diagnostics preserve unknown initial lag and report eviction before the first scan");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckTriggerDiagnosticsMidScanEviction()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -1, -1, -1, -1, -1, -1, -1, -1 } }
                };
                device.Emit(frame);
                int calls = 0;
                var diag = new PlanarAdvancedTriggerDiagnostics();
                bool fatal = false;
                try
                {
                    PlanarAdvancedTriggerRunner.Capture(session, new[] { source },
                        new EdgeStreamTrigger(0, TriggerEdge.Rising), 0, -1, 2, 2, 1000, 2,
                        delegate
                        {
                            if (++calls == 3)
                            {
                                frame.FirstSampleIndex = 8;
                                frame.SampleCount = checked((int)session.Store.RetentionCapacitySamples);
                                frame.Int16Planes = new[] { new short[frame.SampleCount] };
                                device.Emit(frame);
                            }
                            return calls > 5;
                        }, diag);
                }
                catch (InvalidOperationException) { fatal = true; }
                SelfTestHost.Check(fatal && diag.Outcome == "fault" && diag.Steps == 2 && diag.ReadCalls == 2
                    && diag.Examined == 2 && diag.LastReadCursorG == 2 && diag.LastSkippedSamples > 0
                    && diag.HasKnownLag && diag.MaxKnownLagSamples == diag.LastPublishedG - 2,
                    "trigger diagnostics distinguish eviction after scan progress from unknown startup lag");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarCaptureWindowPrimitive()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var values = new[] { new double[4], new double[4] };
                double rate; bool estimated;
                bool ok = session.Store.TryCopyPlanarCaptureWindow(0, 4, values, out rate, out estimated)
                    == PlanarCaptureWindowStatus.WaitingForData;
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3, 4 }, new short[] { 11, 12, 13, 14 } }
                };
                device.Emit(frame);
                ok &= session.Store.TryCopyPlanarCaptureWindow(0, 4, values, out rate, out estimated)
                    == PlanarCaptureWindowStatus.Success && rate == 1000 && !estimated
                    && values[0][0] == 1 && values[1][3] == 14;
                ok &= session.Store.TryCopyPlanarCaptureWindow(2, 4, values, out rate, out estimated)
                    == PlanarCaptureWindowStatus.WaitingForData;
                frame.FirstSampleIndex = 4; frame.SampleRateHz = 2000;
                device.Emit(frame);
                ok &= session.Store.TryCopyPlanarCaptureWindow(2, 4, values, out rate, out estimated)
                    == PlanarCaptureWindowStatus.RateBoundary;
                frame.FirstSampleIndex = 10;
                device.Emit(frame);
                ok &= session.Store.TryCopyPlanarCaptureWindow(7, 4, values, out rate, out estimated)
                    == PlanarCaptureWindowStatus.Gap;
                bool aliasRefused = false;
                try { session.Store.TryCopyPlanarCaptureWindow(10, 4, new[] { values[0], values[0] }, out rate, out estimated); }
                catch (ArgumentException) { aliasRefused = true; }
                var changedMap = ChannelLinearMap.Identity(16); changedMap.Slope = 2;
                session.Store.SetHardwareMap(0, changedMap);
                ok &= aliasRefused && session.Store.TryCopyPlanarCaptureWindow(0, 4, values, out rate, out estimated)
                    == PlanarCaptureWindowStatus.Evicted;
                SelfTestHost.Check(ok, "planar capture copy reports wait, gap, rate seam, eviction and aliased outputs explicitly");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckChunkedPlanarCaptureWindow()
        {
            const int n = 70000;
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 262144, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new short[n]; var b = new short[n];
                for (int i = 0; i < n; i++) { a[i] = (short)(i % 2000 - 1000); b[i] = (short)(1000 - i % 2000); }
                var outputs = new[] { new double[n], new double[n] };
                double rate; bool estimated;
                bool ok = session.Store.TryCopyPlanarCaptureWindowChunked(0, n, outputs, 12345, out rate, out estimated)
                    == PlanarCaptureWindowStatus.WaitingForData;
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = n, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { a, b }
                };
                device.Emit(frame);
                ok &= session.Store.TryCopyPlanarCaptureWindowChunked(0, n, outputs, 12345, out rate, out estimated)
                    == PlanarCaptureWindowStatus.Success && rate == 1000 && !estimated;
                for (int i = 0; i < n; i++) ok &= outputs[0][i] == a[i] && outputs[1][i] == b[i];
                frame.FirstSampleIndex = n; frame.SampleCount = 100; frame.SampleRateHz = 2000;
                frame.Int16Planes = new[] { new short[100], new short[100] }; device.Emit(frame);
                frame.FirstSampleIndex = n + 105; frame.SampleIndexEstimated = true; device.Emit(frame);
                ok &= session.Store.TryCopyPlanarCaptureWindowChunked(n - 10, 20, outputs, 7, out rate, out estimated)
                    == PlanarCaptureWindowStatus.RateBoundary && rate == 0 && !estimated;
                ok &= session.Store.TryCopyPlanarCaptureWindowChunked(n + 95, 20, outputs, 7, out rate, out estimated)
                    == PlanarCaptureWindowStatus.Gap && rate == 0 && !estimated;
                ok &= session.Store.TryCopyPlanarCaptureWindowChunked(n + 105, 20, outputs, 7, out rate, out estimated)
                    == PlanarCaptureWindowStatus.Success && rate == 2000 && estimated;
                bool alias = false, chunk = false, tooLarge = false;
                try { session.Store.TryCopyPlanarCaptureWindowChunked(0, 1, new[] { outputs[0], outputs[0] }, 1, out rate, out estimated); }
                catch (ArgumentException) { alias = true; }
                try { session.Store.TryCopyPlanarCaptureWindowChunked(0, 1, outputs, 0, out rate, out estimated); }
                catch (ArgumentOutOfRangeException) { chunk = true; }
                try { session.Store.TryCopyPlanarCaptureWindowChunked(0, checked((int)session.Store.RetentionCapacitySamples + 1), outputs, 1, out rate, out estimated); }
                catch (ArgumentOutOfRangeException) { tooLarge = true; }
                frame.FirstSampleIndex = n + 205;
                frame.SampleCount = checked((int)session.Store.RetentionCapacitySamples);
                frame.Int16Planes = new[] { new short[frame.SampleCount], new short[frame.SampleCount] };
                device.Emit(frame);
                ok &= alias && chunk && tooLarge
                    && session.Store.TryCopyPlanarCaptureWindowChunked(0, n, outputs, 12345, out rate, out estimated)
                        == PlanarCaptureWindowStatus.Evicted;
                SelfTestHost.Check(ok, "chunked planar capture copies large aligned windows and refuses seam, gap, eviction and alias");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckChunkedPlanarCaptureInterleavings()
        {
            const int n = 70000;
            bool all = true;
            for (int scenario = 0; scenario < 5; scenario++)
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 262144, null,
                    new[] { "CH1" });
                try
                {
                    var frame = new PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = n, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[n] }
                    };
                    device.Emit(frame);
                    bool injected = false;
                    int which = scenario;
                    session.Store.TestAfterCaptureCopyChunk = delegate(int offset)
                    {
                        // Exercise the final retention/generation check after
                        // the last chunk as well as intermediate checks.
                        if (injected || (which == 0 && offset != n)) return;
                        injected = true;
                        if (which == 0)
                        {
                            session.Store.Reset(true);
                            device.Emit(frame);
                        }
                        else if (which == 1)
                        {
                            ChannelLinearMap changed = ChannelLinearMap.Identity(16); changed.Slope = 2;
                            session.Store.SetHardwareMap(0, changed);
                        }
                        else
                        {
                            int count = which == 2 ? checked((int)session.Store.RetentionCapacitySamples) : 1;
                            if (which == 3) session.Store.TestBeforePublication = delegate { throw new InvalidOperationException("injected writer fault"); };
                            device.Emit(new PlanarFrameGroup
                            {
                                FirstSampleIndex = n, SampleCount = count, SampleRateHz = which == 4 ? 2000 : 1000,
                                SampleIndexEstimated = which == 4, Format = SampleCodeFormat.Int16,
                                ChannelIds = new[] { "CH1" }, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                                Int16Planes = new[] { new short[count] }
                            });
                        }
                    };
                    double rate; bool estimated;
                    var status = session.Store.TryCopyPlanarCaptureWindowChunked(0, n, new[] { new double[n] },
                        16384, out rate, out estimated);
                    PlanarCaptureWindowStatus expected = scenario == 0 ? PlanarCaptureWindowStatus.GenerationChanged
                        : scenario == 1 || scenario == 2 ? PlanarCaptureWindowStatus.Evicted
                        : scenario == 3 ? PlanarCaptureWindowStatus.StoreFaulted : PlanarCaptureWindowStatus.Success;
                    all &= injected && status == expected && (scenario == 4 ? rate == 1000 && estimated : rate == 0 && !estimated);
                }
                finally
                {
                    session.Store.TestAfterCaptureCopyChunk = null;
                    session.Store.TestBeforePublication = null;
                    session.Dispose(); device.Dispose();
                }
            }
            SelfTestHost.Check(all, "chunked planar capture rejects mid-copy reset, calibration, eviction and fault; retains original rate epoch");
        }

        private static double[] RollingBlockExpected(AcquireMode mode, double offset)
        {
            var output = new List<double>();
            foreach (int start in new[] { 0, 23 })
            {
                var input = new double[6];
                for (int i = 0; i < input.Length; i++) input[i] = (start + 3 * i + 1 + offset) * 2 + 3;
                if (mode == AcquireMode.HighRes)
                    for (int i = 0; i < input.Length; i += 2) output.Add((input[i] + input[i + 1]) / 2);
                else if (mode == AcquireMode.Average)
                {
                    double value = input[0]; output.Add(value);
                    for (int i = 1; i < input.Length; i++)
                    {
                        value += (input[i] - value) * 0.4; output.Add(value);
                    }
                }
                else if (mode == AcquireMode.Envelope)
                    for (int i = 0; i < input.Length; i += 2)
                    {
                        output.Add(input[Math.Max(0, i + 2 - 4)]); output.Add(input[i + 1]);
                    }
                else output.AddRange(input);
            }
            return output.ToArray();
        }

        private static void CheckPlanarRollingDecimatorScratch()
        {
            const int n = 4096, warm = 4, measured = 36;
            var channels = new[] { new ScopeChannel(), new ScopeChannel() };
            foreach (var channel in channels) channel.Configure(1, ChannelCoupling.DC, false, false, 1, 0);
            var processor = new PlanarRollingProcessor(channels);
            var blocks = new PlanarSynchronizedBlock[warm + measured + 2];
            long raw = 0;
            for (int k = 0; k < blocks.Length; k++)
            {
                int length = k == warm + measured ? 3 : n;
                var a = new double[length]; var b = new double[length];
                for (int i = 0; i < length; i++) { a[i] = raw + i; b[i] = 100000 + raw + i; }
                blocks[k] = new PlanarSynchronizedBlock(new[] { a, b }, raw, 0, 0, false, false, false, 3000);
                raw += length;
            }
            bool correct = true, reused = true, isolated = true;
            long outputIndex = 0;
            double[][] small = null, large = null;
            Action<PlanarProcessedBlock> verify = delegate(PlanarProcessedBlock result)
            {
                int length = result.AcquiredPlanes[0].Length;
                isolated &= !object.ReferenceEquals(result.AcquiredPlanes[0], result.AcquiredPlanes[1])
                    && result.AcquiredPlanes[1].Length == length;
                for (int i = 0; i < length; i++, outputIndex++)
                {
                    double expected = 3 * outputIndex + 1;
                    correct &= result.AcquiredPlanes[0][i] == expected
                        && result.AcquiredPlanes[1][i] == 100000 + expected;
                }
                if (length == 1365 || length == 1366)
                {
                    double[][] saved = length == 1365 ? small : large;
                    if (saved == null)
                    {
                        saved = new[] { result.AcquiredPlanes[0], result.AcquiredPlanes[1] };
                        if (length == 1365) small = saved; else large = saved;
                    }
                    else reused &= object.ReferenceEquals(saved[0], result.AcquiredPlanes[0])
                        && object.ReferenceEquals(saved[1], result.AcquiredPlanes[1]);
                }
            };
            for (int k = 0; k < warm; k++) verify(processor.Process(blocks[k], AcquireMode.Sample, 3, 4, 1000, false));
            bool bothWarm = small != null && large != null;
            long begin = GC.GetAllocatedBytesForCurrentThread();
            for (int k = warm; k < warm + measured; k++)
                verify(processor.Process(blocks[k], AcquireMode.Sample, 3, 4, 1000, false));
            long allocated = GC.GetAllocatedBytesForCurrentThread() - begin;
            // A short tail does not evict either steady-state size; exact
            // lengths and carry still follow the same scalar sequence.
            verify(processor.Process(blocks[warm + measured], AcquireMode.Sample, 3, 4, 1000, false));
            verify(processor.Process(blocks[warm + measured + 1], AcquireMode.Sample, 3, 4, 1000, false));
            long avoidedPayload = (long)measured * 2 * (n / 3) * sizeof(double);
            Console.WriteLine("  decimator scratch allocation (current thread): bytes=" + allocated
                + " avoided-payload=" + avoidedPayload + " outputs=" + outputIndex);
            SelfTestHost.Check(correct && reused && isolated && bothWarm && allocated < avoidedPayload / 10,
                "planar decimator reuses both carry-dependent sizes across slices and short tails",
                "correct=" + correct + " reuse=" + reused + " isolated=" + isolated + " warm=" + bothWarm
                + " allocation=" + allocated + " payload=" + avoidedPayload);

            var changed = new PlanarRollingProcessor(new[] { new ScopeChannel() });
            var firstRaw = new[] { 0.0, 1, 2, 3, 4, 5 };
            var first = changed.Process(new PlanarSynchronizedBlock(new[] { firstRaw }, 0, 0, 0,
                false, false, false, 3000), AcquireMode.Sample, 3, 4, 1000, false);
            double[] borrowed = first.AcquiredPlanes[0], owned = (double[])borrowed.Clone();
            var afterGap = changed.Process(new PlanarSynchronizedBlock(new[] { new[] { 9.0, 10, 11, 12, 13, 14 } },
                9, 3, 1, false, false, false, 3000), AcquireMode.Sample, 3, 4, 1000, false);
            bool gapOk = afterGap.SeamBefore && object.ReferenceEquals(borrowed, afterGap.AcquiredPlanes[0])
                && SamplesMatch(owned, new[] { 1.0, 4 }) && SamplesMatch(borrowed, new[] { 10.0, 13 })
                && SamplesMatch(firstRaw, new[] { 0.0, 1, 2, 3, 4, 5 });
            var geometry = changed.Process(new PlanarSynchronizedBlock(new[] { new[] { 15.0, 16, 17, 18 } },
                15, 0, 0, false, false, false, 3000), AcquireMode.Sample, 2, 4, 1500, false);
            bool geometryOk = geometry.SeamBefore && object.ReferenceEquals(borrowed, geometry.AcquiredPlanes[0])
                && SamplesMatch(geometry.AcquiredPlanes[0], new[] { 15.5, 17.5 });
            SelfTestHost.Check(gapOk && geometryOk,
                "borrowed decimator buffers overwrite across gap and geometry while owned copies stay stable");
        }

        private static void CheckPlanarRollingProcessor()
        {
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
                AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            {
                var c0 = new ScopeChannel(); var c1 = new ScopeChannel();
                c0.Configure(1, ChannelCoupling.DC, false, false, 2, 3);
                c1.Configure(1, ChannelCoupling.DC, false, false, 2, 3);
                var processor = new PlanarRollingProcessor(new[] { c0, c1 });
                var actual0 = new List<double>(); var actual1 = new List<double>();
                bool metadata = true;
                int[][] sections = { new[] { 2, 3, 1, 7, 6 }, new[] { 1, 1, 7, 3, 8 } };
                for (int segment = 0; segment < 2; segment++)
                {
                    int position = segment == 0 ? 0 : 23;
                    for (int k = 0; k < sections[segment].Length; k++)
                    {
                        int n = sections[segment][k];
                        var a = new double[n]; var b = new double[n];
                        for (int j = 0; j < n; j++) { a[j] = position + j; b[j] = 100 + position + j; }
                        bool firstAfterGap = segment == 1 && k == 0;
                        bool endBeforeGap = segment == 0 && k == sections[segment].Length - 1;
                        var raw = new PlanarSynchronizedBlock(new[] { a, b }, position,
                            firstAfterGap ? 4 : 0, firstAfterGap ? 1 : 0, false, endBeforeGap, false, 3000);
                        var result = processor.Process(raw, mode, 3, 4, 1000);
                        actual0.AddRange(result.AcquiredPlanes[0]); actual1.AddRange(result.AcquiredPlanes[1]);
                        metadata &= result.SeamBefore == firstAfterGap && result.GapAfter == endBeforeGap
                            && result.FrontEndRateHz == 1000
                            && result.AcquiredRateHz == (mode == AcquireMode.HighRes ? 500 : 1000)
                            && result.ObservedFrontEnds[0] != null
                            && result.ObservedFrontEnds[0].ProcessingSampleRateHz == 1000;
                        position += n;
                    }
                }
                bool ok = metadata && SamplesMatch(actual0.ToArray(), RollingBlockExpected(mode, 0))
                    && SamplesMatch(actual1.ToArray(), RollingBlockExpected(mode, 100));
                SelfTestHost.Check(ok, "planar block processor " + mode + " preserves odd-block carry, two planes and gap state");
            }

            // Independent scalar model of decimation -> AC -> BW -> invert.
            // This checks the real stateful order and clock, not just affine data.
            var filteredChannel = new ScopeChannel();
            filteredChannel.Configure(1, ChannelCoupling.AC, true, true, 2, 3);
            var filtered = new PlanarRollingProcessor(new[] { filteredChannel });
            var filteredOutput = new List<double>();
            int cursor = 0;
            foreach (int n in new[] { 7, 11, 12 })
            {
                var values = new double[n];
                for (int i = 0; i < n; i++) values[i] = ((cursor + i) % 11) - 5;
                var block = new PlanarSynchronizedBlock(new[] { values }, cursor, 0, 0, false, false, false, 300e6);
                filteredOutput.AddRange(filtered.Process(block, AcquireMode.Sample, 3, 4, 100e6).AcquiredPlanes[0]);
                cursor += n;
            }
            double high = 0, prev = 0, low = 0;
            double hp = Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz / 100e6);
            double lp = 1 - Math.Exp(-2 * Math.PI * ScopeChannel.BwLimitHz / 100e6);
            bool filterOk = filteredOutput.Count == 10;
            for (int i = 0; i < 10 && filterOk; i++)
            {
                double avg = (((3 * i) % 11 - 5) + ((3 * i + 1) % 11 - 5) + ((3 * i + 2) % 11 - 5)) / 3.0;
                double v = avg * 2 + 3;
                high = hp * (high + v - prev); prev = v; low += lp * (high - low);
                filterOk &= Math.Abs(filteredOutput[i] + low) < 1e-10;
            }
            SelfTestHost.Check(filterOk, "planar block processor applies stateful AC and BW after D=3 at the front-end clock");

            // The N control has no effect on Sample, PeakDetect or HighRes.
            // Edit it while a D=3 group is partial: no fabricated seam or
            // lost inputs. In Average/Envelope it must retire the old state.
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
                AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            {
                var depthEdit = new PlanarRollingProcessor(new[] { new ScopeChannel() });
                var a = new PlanarSynchronizedBlock(new[] { new[] { 1.0, 2.0 } }, 0, 0, 0, false, false, false, 3000);
                var b = new PlanarSynchronizedBlock(new[] { new[] { 3.0, 4.0, 5.0, 6.0 } }, 2, 0, 0, false, false, false, 3000);
                var before = depthEdit.Process(a, mode, 3, 4, 1000);
                var after = depthEdit.Process(b, mode, 3, 8, 1000);
                bool depthMatters = mode == AcquireMode.Average || mode == AcquireMode.Envelope;
                double[] expectedConditioned = depthMatters ? new[] { 4.0 } : new[] { 2.0, 5.0 };
                double[] expectedAcquired = mode == AcquireMode.HighRes ? new[] { 3.5 }
                    : mode == AcquireMode.Envelope ? new double[0]
                    : depthMatters ? new[] { 4.0 } : new[] { 2.0, 5.0 };
                SelfTestHost.Check(!before.SeamBefore && after.SeamBefore == depthMatters
                    && SamplesMatch(after.ConditionedPlanes[0], expectedConditioned)
                    && SamplesMatch(after.AcquiredPlanes[0], expectedAcquired),
                    "planar rolling depth edit preserves or resets carry appropriately in " + mode);
            }

            var geometry = new PlanarRollingProcessor(new[] { new ScopeChannel() });
            var first = new PlanarSynchronizedBlock(new[] { new[] { 1.0, 3.0 } }, 0, 0, 0, false, false, false, 1000);
            var second = new PlanarSynchronizedBlock(new[] { new[] { 5.0, 7.0 } }, 2, 0, 0, false, false, false, 1000);
            var initial = geometry.Process(first, AcquireMode.Sample, 1, 4, 1000);
            var changed = geometry.Process(second, AcquireMode.HighRes, 1, 4, 1000);
            bool geometryOk = !initial.SeamBefore && changed.SeamBefore && changed.AcquiredRateHz == 500
                && SamplesMatch(changed.AcquiredPlanes[0], new[] { 6.0 });
            bool backwardRefused = false, badRateRefused = false;
            try { geometry.Process(second, AcquireMode.Sample, 1, 4, 1000); } catch (InvalidOperationException) { backwardRefused = true; }
            var future = new PlanarSynchronizedBlock(new[] { new[] { 9.0 } }, 4, 0, 0, false, false, false, 1000);
            var rateCheck = new PlanarRollingProcessor(new[] { new ScopeChannel() });
            try { rateCheck.Process(future, AcquireMode.Sample, 2, 4, 1000); } catch (InvalidOperationException) { badRateRefused = true; }
            SelfTestHost.Check(geometryOk && backwardRefused && badRateRefused,
                "planar block processor resets on geometry changes and refuses backward or mismatched clocks");

            // Validation failures retire the processor just like an exception
            // after one plane has been processed. No caller may retry into a
            // possibly ambiguous stream, even when the fault was discovered
            // before the first plane was touched.
            foreach (string fault in new[] { "nonfinite", "rate", "shape", "backward" })
            {
                var retired = new PlanarRollingProcessor(new[] { new ScopeChannel(), new ScopeChannel() });
                var seed = new PlanarSynchronizedBlock(new[] { new[] { 1.0 }, new[] { 2.0 } },
                    0, 0, 0, false, false, false, 1000);
                retired.Process(seed, AcquireMode.Sample, 1, 4, 1000);
                var good = new PlanarSynchronizedBlock(new[] { new[] { 3.0 }, new[] { 4.0 } },
                    1, 0, 0, false, false, false, 1000);
                PlanarSynchronizedBlock invalid = fault == "nonfinite"
                    ? new PlanarSynchronizedBlock(new[] { new[] { double.NaN }, new[] { 4.0 } }, 1, 0, 0, false, false, false, 1000)
                    : fault == "rate"
                    ? new PlanarSynchronizedBlock(new[] { new[] { 3.0 }, new[] { 4.0 } }, 1, 0, 0, false, false, false, 500)
                    : fault == "shape"
                    ? new PlanarSynchronizedBlock(new[] { new[] { 3.0 }, new double[0] }, 1, 0, 0, false, false, false, 1000)
                    : seed;
                bool rejected = false, retryRefused = false, resetRefused = false;
                try { retired.Process(invalid, AcquireMode.Sample, 1, 4, 1000); }
                catch (ArgumentException) { rejected = true; }
                catch (InvalidOperationException) { rejected = true; }
                try { retired.Process(good, AcquireMode.Sample, 1, 4, 1000); }
                catch (InvalidOperationException ex) { retryRefused = ex.Message.Contains("retired"); }
                try { retired.ResetAveragingModes(); }
                catch (InvalidOperationException ex) { resetRefused = ex.Message.Contains("retired"); }
                SelfTestHost.Check(rejected && retryRefused && resetRefused,
                    "planar processor retires after " + fault + " validation failure");
            }
        }

        private static void CheckPlanarLiveReadOnlyTap()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 1, 3 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var tap = session.CreateReadOnlyTap(41);
                var readerA = tap.CreateReader();
                var readerB = tap.CreateReader();
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3, 4 }, new short[] { 11, 12, 13, 14 } }
                };
                device.Emit(frame);
                frame.FirstSampleIndex = 8;
                frame.SampleIndexEstimated = true;
                frame.Int16Planes = new[] { new short[] { 8, 9, 10, 11 }, new short[] { 18, 19, 20, 21 } };
                device.Emit(frame);

                var edgeReader = tap.CreateReader();
                PlanarLiveReadBlock edgeEmpty;
                PlanarLiveReadStatus edgeEmptyStatus = edgeReader.TryRead(8, out edgeEmpty);
                bool startsAtLiveEdge = edgeEmptyStatus == PlanarLiveReadStatus.NoData
                    && edgeEmpty.SampleCount == 0 && edgeEmpty.PublishedSampleIndex == 12;
                long publishedBeforeRead = session.Store.PublishedG;
                long framesBeforeRead = session.IngestedFrames;
                PlanarLiveReadBlock firstA, firstB;
                PlanarLiveReadStatus firstStatusA = readerA.TryRead(8, out firstA);
                PlanarLiveReadStatus firstStatusB = readerB.TryRead(8, out firstB);
                double[] copied = new double[4];
                firstA.CopyPlaneTo(0, copied, 0);
                copied[0] = 9999.0;
                double storedValue;
                bool copyIsolated = session.Store.TryReadCalibratedSample(0, 0,
                    ChannelLinearMap.Identity(16), out storedValue) && storedValue == 1.0
                    && firstA.GetSample(0, 0) == 1.0;
                // Store index uncertainty is sticky for the whole run. Because the
                // second (estimated-index) frame was already ingested before this
                // delayed read, even this earlier block must retain the run-wide
                // uncertainty flag instead of being presented as exact.
                bool firstOk = firstStatusA == PlanarLiveReadStatus.Data
                    && firstStatusB == PlanarLiveReadStatus.Data
                    && firstA.RunId == 41 && firstA.SampleCount == 4 && firstA.StartSampleIndex == 0
                    && firstA.SampleRateHz == 1000 && firstA.GapAfter && !firstA.Overflowed
                    && firstA.SampleIndexEstimated && !firstA.ScopeFrontEndApplied
                    && firstA.GetScopeChannelForPlane(0) == 1 && firstA.GetScopeChannelForPlane(1) == 3
                    && firstA.GetHardwareMapForPlane(0).IsValid
                    && firstA.GetSample(0, 3) == 4 && firstA.GetSample(1, 0) == 11
                    && firstB.GetSample(0, 0) == 1 && copyIsolated;

                PlanarLiveReadBlock secondA, secondB;
                PlanarLiveReadStatus secondStatusA = readerA.TryRead(8, out secondA);
                PlanarLiveReadStatus secondStatusB = readerB.TryRead(8, out secondB);
                bool gapOk = secondStatusA == PlanarLiveReadStatus.Data
                    && secondStatusB == PlanarLiveReadStatus.Data
                    && secondA.StartSampleIndex == 8 && secondA.SampleCount == 4
                    && secondA.SkippedSamples == 4 && secondA.SkippedGapEvents == 1
                    && !secondA.Overflowed && secondA.SampleIndexEstimated
                    && secondB.StartSampleIndex == 8 && secondB.SkippedSamples == 4;
                bool noReadSideEffects = session.Store.PublishedG == publishedBeforeRead
                    && session.IngestedFrames == framesBeforeRead;

                frame.FirstSampleIndex = 12;
                frame.SampleRateHz = 2000;
                frame.SampleIndexEstimated = false;
                frame.Int16Planes = new[] { new short[] { 12, 13, 14, 15 }, new short[] { 22, 23, 24, 25 } };
                device.Emit(frame);
                long beforeRateRead = session.Store.PublishedG;
                long framesBeforeRateRead = session.IngestedFrames;
                PlanarLiveReadBlock rateBlock, edgeRateBlock;
                PlanarLiveReadStatus rateStatus = readerA.TryRead(8, out rateBlock);
                PlanarLiveReadStatus edgeRateStatus = edgeReader.TryRead(8, out edgeRateBlock);
                bool rateOk = rateStatus == PlanarLiveReadStatus.Data
                    && rateBlock.StartSampleIndex == 12 && rateBlock.SampleRateHz == 2000
                    && rateBlock.AcceptedRateTransitions > 0
                    && edgeRateStatus == PlanarLiveReadStatus.Data
                    && edgeRateBlock.StartSampleIndex == 12 && edgeRateBlock.SampleRateHz == 2000;
                noReadSideEffects &= session.Store.PublishedG == beforeRateRead
                    && session.IngestedFrames == framesBeforeRateRead;

                long beforeRetire = session.Store.PublishedG;
                tap.Retire();
                PlanarLiveReadBlock retiredBlock;
                bool retiredReader = readerA.TryRead(8, out retiredBlock) == PlanarLiveReadStatus.Retired
                    && retiredBlock == null && session.Store.PublishedG == beforeRetire && !session.IsDisposed;

                frame.FirstSampleIndex = 16;
                frame.SampleRateHz = 2000;
                frame.LinearMaps = new[] { ChangedMap(ChannelLinearMap.Identity(16), 2.0), ChannelLinearMap.Identity(16) };
                frame.Int16Planes = new[] { new short[] { 16, 17, 18, 19 }, new short[] { 26, 27, 28, 29 } };
                device.Emit(frame);
                var calibrationTap = session.CreateReadOnlyTap(42);
                var calibrationReader = calibrationTap.CreateReader();
                frame.FirstSampleIndex = 20;
                frame.LinearMaps = new[] { ChangedMap(ChannelLinearMap.Identity(16), 3.0), ChannelLinearMap.Identity(16) };
                frame.Int16Planes = new[] { new short[] { 20, 21, 22, 23 }, new short[] { 30, 31, 32, 33 } };
                device.Emit(frame);
                PlanarLiveReadBlock changedBlock;
                bool calibrationRetired = calibrationReader.TryRead(8, out changedBlock)
                    == PlanarLiveReadStatus.ConfigurationChanged && changedBlock == null
                    && calibrationTap.IsRetired;

                SelfTestHost.Check(firstOk && gapOk && rateOk && startsAtLiveEdge && noReadSideEffects
                    && retiredReader && calibrationRetired,
                    "read-only planar tap gives independent immutable synchronized blocks, reports gap/overflow/index/rate metadata, and never owns Scope lifecycle",
                    "first=" + firstOk + ", gap=" + gapOk + ", rate=" + rateOk
                    + ", liveEdge=" + startsAtLiveEdge + ", noReadSideEffects=" + noReadSideEffects
                    + ", retired=" + retiredReader + ", calibrationRetired=" + calibrationRetired
                    + ", firstIndexEstimated=" + firstA.SampleIndexEstimated
                    + ", edgePublished=" + (edgeEmpty == null ? "null" : edgeEmpty.PublishedSampleIndex.ToString(CultureInfo.InvariantCulture)));
                readerA.Dispose(); readerB.Dispose(); edgeReader.Dispose(); calibrationReader.Dispose();
                tap.Retire(); calibrationTap.Retire();
            }
            finally { session.Dispose(); device.Dispose(); }

            var overrunDevice = new FrameTestDevice();
            var overrunSession = new PlanarLiveSession(overrunDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var reader = overrunSession.CreateReadOnlyTap(43).CreateReader();
                var overrunFrame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[4] }
                };
                overrunDevice.Emit(overrunFrame);
                overrunFrame.FirstSampleIndex = 4;
                overrunFrame.SampleCount = checked((int)overrunSession.Store.RetentionCapacitySamples);
                overrunFrame.Int16Planes = new[] { new short[overrunFrame.SampleCount] };
                overrunDevice.Emit(overrunFrame);
                PlanarLiveReadBlock overrun;
                PlanarLiveReadStatus overrunStatus = reader.TryRead(8, out overrun);
                bool overflowOk = overrunStatus == PlanarLiveReadStatus.Data && overrun.Overflowed
                    && overrun.StartSampleIndex == overrunSession.Store.CaptureSnapshot().FirstValidG
                    && overrun.SkippedSamples == overrun.StartSampleIndex && overrun.SampleCount == 8;
                SelfTestHost.Check(overflowOk, "read-only planar tap reports retained-store overflow without advancing a Scope source cursor");
                reader.Dispose();
            }
            finally { overrunSession.Dispose(); overrunDevice.Dispose(); }
        }

        private static void CheckPowerStreamProcessor()
        {
            var processor = new PowerStreamProcessor(new PowerStreamConfiguration(0, 1, 1.0, 1.0));
            ChannelLinearMap[] maps = { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            PlanarLiveReadBlock first = new PlanarLiveReadBlock(71, 3, 0, 0,
                0, 4, 0, 0, false, false, false, 1000.0, 3, 4, 5,
                new[] { new[] { 2.0, 2.0, 2.0, 2.0 }, new[] { 1.0, 1.0, 1.0, 1.0 } },
                new[] { 0, 1 }, maps);
            PowerStreamSnapshot a = processor.Process(first);
            bool firstExact = a.Status == PowerStreamBlockStatus.Data && a.SegmentBoundary
                && a.RunId == 71 && a.StoreGeneration == 3 && a.CurrentScopeChannel == 1
                && a.VoltageScopeChannel == 0 && a.CurrentHardwareMap.IsValid
                && a.VoltageHardwareMap.IsValid && a.RejectedIngressFrames == 3
                && a.ClockDomainRejectedFrames == 4 && a.IngressFaultCount == 5
                && a.SegmentSampleCount == 4 && a.SampleRateHz == 1000.0
                && Math.Abs(a.VoltageRmsV - 2.0) < 1e-12
                && Math.Abs(a.CurrentRmsA - 1.0) < 1e-12
                && Math.Abs(a.ActivePowerW - 2.0) < 1e-12
                && Math.Abs(a.ApparentPowerVA - 2.0) < 1e-12
                && Math.Abs(a.TruePowerFactor - 1.0) < 1e-12
                && Math.Abs(a.ChargeCoulombs - 0.004) < 1e-12
                && Math.Abs(a.EnergyJoules - 0.008) < 1e-12;

            PlanarLiveReadBlock second = new PlanarLiveReadBlock(71, 3, 0, 0,
                4, 8, 0, 0, false, false, false, 1000.0, 0, 0, 0,
                new[] { new[] { 2.0, 2.0, 2.0, 2.0 }, new[] { 1.0, 1.0, 1.0, 1.0 } },
                new[] { 0, 1 }, maps);
            PowerStreamSnapshot b = processor.Process(second);
            bool accumulatesContiguous = b.Status == PowerStreamBlockStatus.Data && !b.SegmentBoundary
                && b.SegmentSampleCount == 8 && Math.Abs(b.ChargeCoulombs - 0.008) < 1e-12
                && Math.Abs(b.EnergyJoules - 0.016) < 1e-12;

            PlanarLiveReadBlock gap = new PlanarLiveReadBlock(71, 3, 0, 0,
                10, 14, 2, 1, false, false, false, 1000.0, 0, 0, 0,
                new[] { new[] { 3.0, 3.0, 3.0, 3.0 }, new[] { 2.0, 2.0, 2.0, 2.0 } },
                new[] { 0, 1 }, maps);
            PowerStreamSnapshot c = processor.Process(gap);
            bool gapStartsNewSegment = c.Status == PowerStreamBlockStatus.Data && c.SegmentBoundary
                && c.GapDetected && c.SkippedSamples == 2 && c.SkippedGapEvents == 1
                && c.SegmentSampleCount == 4 && Math.Abs(c.EnergyJoules - 0.024) < 1e-12;

            PlanarLiveReadBlock rate = new PlanarLiveReadBlock(71, 3, 0, 1,
                14, 18, 0, 0, false, false, false, 2000.0, 0, 0, 0,
                new[] { new[] { 4.0, 4.0, 4.0, 4.0 }, new[] { 1.0, 1.0, 1.0, 1.0 } },
                new[] { 0, 1 }, maps);
            PowerStreamSnapshot d = processor.Process(rate);
            bool rateStartsNewSegment = d.Status == PowerStreamBlockStatus.Data && d.SegmentBoundary
                && d.SampleRateHz == 2000.0 && d.SegmentSampleCount == 4
                && Math.Abs(d.EnergyJoules - 0.008) < 1e-12;

            var currentOnly = new PowerStreamProcessor(new PowerStreamConfiguration(-1, 1, 1.0, 2.0));
            PlanarLiveReadBlock currentOnlyBlock = new PlanarLiveReadBlock(72, 1, 0, 0,
                0, 2, 0, 0, false, false, false, 500.0, 0, 0, 0,
                new[] { new[] { 2.0, 4.0 } }, new[] { 1 }, new[] { ChannelLinearMap.Identity(16) });
            PowerStreamSnapshot currentMetrics = currentOnly.Process(currentOnlyBlock);
            bool currentOnlyWorks = currentMetrics.Status == PowerStreamBlockStatus.Data
                && !currentMetrics.HasVoltage && double.IsNaN(currentMetrics.ActivePowerW)
                && Math.Abs(currentMetrics.CurrentRmsA - Math.Sqrt(40.0)) < 1e-12
                && Math.Abs(currentMetrics.ChargeCoulombs - 0.024) < 1e-12;

            SelfTestHost.Check(firstExact && accumulatesContiguous && gapStartsNewSegment
                && rateStartsNewSegment && currentOnlyWorks,
                "Aetherion live scalar processor computes bounded RMS/P/Q-independent power, charge and energy, and resets at gaps/rate epochs");
        }

        private static void CheckPowerLaboratoryStreamProcessor()
        {
            ChannelLinearMap[] maps2 = { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            var profileBands = new[]
            {
                new PowerBand("sleep", -0.5, 0.5),
                new PowerBand("active", 1.0, 3.0)
            };
            var profileProcessor = new PowerStreamProcessor(new PowerStreamConfiguration(
                -1, 1, 1.0, 1.0, 3.3, profileBands));
            var profileBlock = new PlanarLiveReadBlock(90, 2, 0, 0,
                0, 4, 0, 0, false, false, false, 1000.0, 0, 0, 0,
                new[] { new[] { 0.0, 0.2, 2.0, 2.0 } }, new[] { 1 },
                new[] { ChannelLinearMap.Identity(16) });
            PowerStreamSnapshot profile = profileProcessor.Process(profileBlock);
            bool profileExact = profile.HasData && profile.ProfileSummary != null
                && profile.ProfileSummary.StateCount == 3
                && profile.ProfileSummary.TotalSampleCount == 4
                && profile.ProfileSummary.TotalSegmentCount == 2
                && profile.ProfileSummary.GetState(0).Name == "sleep"
                && profile.ProfileSummary.GetState(0).SampleCount == 2
                && profile.ProfileSummary.GetState(0).SegmentCount == 1
                && profile.ProfileSummary.GetState(1).Name == "active"
                && profile.ProfileSummary.GetState(1).SampleCount == 2
                && profile.ProfileSummary.GetState(1).SegmentCount == 1
                && profile.ProfileSummary.UnclassifiedSampleCount == 0
                && profile.HasEnergy && profile.EnergyEstimatedFromConfiguredSupply
                && Math.Abs(profile.EnergyJoules - 0.01386) < 1e-12
                && PowerProfileStreamCompare.Compare(profile.ProfileSummary,
                    profile.ProfileSummary, 20.0).OverallPassed;

            const int n = 256;
            const double fs = 1024.0;
            var acConfig = PowerLaboratoryStreamConfiguration.ForAcPower(0, 1,
                1.0, 1.0, n, 5);
            var acProcessor = new PowerLaboratoryStreamProcessor(acConfig);
            double[] volts = new double[n], amps = new double[n];
            for (int i = 0; i < n; i++)
            {
                double phase = 2.0 * Math.PI * 64.0 * i / fs;
                volts[i] = Math.Sqrt(2.0) * 230.0 * Math.Sin(phase);
                amps[i] = Math.Sqrt(2.0) * 2.0 * Math.Sin(phase - Math.PI / 6.0);
            }
            PlanarLiveReadBlock acFirst = new PlanarLiveReadBlock(91, 4, 0, 0,
                0, 128, 0, 0, false, false, false, fs, 0, 0, 0,
                new[] { Slice(volts, 0, 128), Slice(amps, 0, 128) }, new[] { 0, 1 }, maps2);
            PlanarLiveReadBlock acSecond = new PlanarLiveReadBlock(91, 4, 0, 0,
                128, 256, 0, 0, false, false, false, fs, 0, 0, 0,
                new[] { Slice(volts, 128, 128), Slice(amps, 128, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot acPartial = acProcessor.Process(acFirst);
            PowerLaboratoryStreamSnapshot ac = acProcessor.Process(acSecond);
            double[] acPreview = ac.HasData ? ac.CopyDisplaySignal(0) : new double[0];
            bool acPreviewIsolated = acPreview.Length == n
                && Math.Abs(acPreview[1] - volts[1]) < 1e-12;
            if (acPreview.Length > 1) acPreview[1] = 0.0;
            acPreviewIsolated &= ac.HasData
                && Math.Abs(ac.CopyDisplaySignal(0)[1] - volts[1]) < 1e-12;
            bool acExact = acPartial.Status == PowerLaboratoryStreamStatus.NoData
                && ac.HasData && ac.AcMetrics != null && ac.AcMetrics.SampleCount == n
                && ac.DisplaySignalCount == 2 && ac.DisplaySampleCount == n
                && ac.DisplayStartSampleIndex == 0 && acPreviewIsolated
                && Math.Abs(ac.CopyDisplaySignal(1)[1] - amps[1]) < 1e-12
                && Math.Abs(ac.AcMetrics.Vrms - 230.0) < 1e-8
                && Math.Abs(ac.AcMetrics.Irms - 2.0) < 1e-8
                && Math.Abs(ac.AcMetrics.ActiveW - 230.0 * 2.0 * Math.Cos(Math.PI / 6.0)) < 1e-7
                && ac.WindowStartSampleIndex == 0 && ac.WindowEndSampleIndex == n
                && ac.SegmentBoundary;

            PlanarLiveReadBlock acGapPart = new PlanarLiveReadBlock(91, 4, 0, 0,
                512, 640, 2, 1, false, false, false, fs, 0, 0, 0,
                new[] { Slice(volts, 0, 128), Slice(amps, 0, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot afterGapPart = acProcessor.Process(acGapPart);
            PlanarLiveReadBlock acGapTail = new PlanarLiveReadBlock(91, 4, 0, 0,
                640, 768, 0, 0, false, false, false, fs, 0, 0, 0,
                new[] { Slice(volts, 128, 128), Slice(amps, 128, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot afterGap = acProcessor.Process(acGapTail);
            bool gapDoesNotJoin = afterGapPart.Status == PowerLaboratoryStreamStatus.NoData
                && afterGapPart.GapDetected && afterGap.HasData && afterGap.GapDetected
                && afterGap.WindowStartSampleIndex == 512 && afterGap.WindowEndSampleIndex == 512 + n;
            PlanarLiveReadBlock ratePart = new PlanarLiveReadBlock(91, 4, 0, 1,
                768, 896, 0, 0, false, false, false, 2048.0, 0, 0, 0,
                new[] { Slice(volts, 0, 128), Slice(amps, 0, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot ratePartial = acProcessor.Process(ratePart);
            PlanarLiveReadBlock rateTail = new PlanarLiveReadBlock(91, 4, 0, 1,
                896, 1024, 0, 0, false, false, true, 2048.0, 0, 0, 0,
                new[] { Slice(volts, 128, 128), Slice(amps, 128, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot rateWindow = acProcessor.Process(rateTail);
            bool rateReset = ratePartial.Status == PowerLaboratoryStreamStatus.NoData
                && ratePartial.SegmentBoundary && rateWindow.HasData
                && rateWindow.SegmentBoundary && !rateWindow.GapDetected
                && rateWindow.SampleRateHz == 2048.0 && rateWindow.SampleIndexEstimated
                && rateWindow.WindowStartSampleIndex == 768;

            PlanarLiveReadBlock overflowPart = new PlanarLiveReadBlock(91, 4, 0, 1,
                1200, 1328, 176, 1, true, false, false, 2048.0, 0, 0, 0,
                new[] { Slice(volts, 0, 128), Slice(amps, 0, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot overflowPartial = acProcessor.Process(overflowPart);
            PlanarLiveReadBlock overflowTail = new PlanarLiveReadBlock(91, 4, 0, 1,
                1328, 1456, 0, 0, false, false, false, 2048.0, 0, 0, 0,
                new[] { Slice(volts, 128, 128), Slice(amps, 128, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot overflowWindow = acProcessor.Process(overflowTail);
            bool overflowReset = overflowPartial.Status == PowerLaboratoryStreamStatus.NoData
                && overflowPartial.GapDetected && overflowWindow.HasData
                && overflowWindow.SegmentBoundary && overflowWindow.GapDetected
                && overflowWindow.WindowStartSampleIndex == 1200;
            PlanarLiveReadBlock restartPart = new PlanarLiveReadBlock(95, 4, 0, 1,
                1456, 1584, 0, 0, false, false, false, 2048.0, 0, 0, 0,
                new[] { Slice(volts, 0, 128), Slice(amps, 0, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot restartPartial = acProcessor.Process(restartPart);
            PlanarLiveReadBlock restartTail = new PlanarLiveReadBlock(95, 4, 0, 1,
                1584, 1712, 0, 0, false, false, false, 2048.0, 0, 0, 0,
                new[] { Slice(volts, 128, 128), Slice(amps, 128, 128) }, new[] { 0, 1 }, maps2);
            PowerLaboratoryStreamSnapshot restartWindow = acProcessor.Process(restartTail);
            bool restartReset = restartPartial.Status == PowerLaboratoryStreamStatus.NoData
                && restartPartial.SegmentBoundary && restartWindow.HasData
                && restartWindow.RunId == 95 && restartWindow.SegmentBoundary
                && restartWindow.WindowStartSampleIndex == 1456;

            var soakProcessor = new PowerLaboratoryStreamProcessor(acConfig);
            PowerLaboratoryStreamSnapshot soak = null;
            int maxBuffered = 0, completedWindows = 0;
            for (int i = 0; i < 2048; i++)
            {
                double phase = 2.0 * Math.PI * 64.0 * i / fs;
                PlanarLiveReadBlock sampleBlock = new PlanarLiveReadBlock(94, 7, 0, 0,
                    i, i + 1, 0, 0, false, false, false, fs, 0, 0, 0,
                    new[] { new[] { Math.Sqrt(2.0) * 230.0 * Math.Sin(phase) },
                        new[] { Math.Sqrt(2.0) * 2.0 * Math.Sin(phase) } },
                    new[] { 0, 1 }, maps2);
                soak = soakProcessor.Process(sampleBlock);
                if (soak.BufferedSampleCount > maxBuffered) maxBuffered = soak.BufferedSampleCount;
                if (soak.HasData) completedWindows++;
            }
            bool boundedSoak = soak != null && maxBuffered < n
                && completedWindows == 8 && soak.WindowSequence == 8
                && soak.WindowStartSampleIndex == 1792 && soak.WindowEndSampleIndex == 2048;

            var phaseChannels = new[] { 0, 1, 2, 3, 4, 5, 6, 7 };
            var polyConfig = PowerLaboratoryStreamConfiguration.ForPolyphaseEfficiency(
                0, 1, 2, 3, 4, 5, 6, 7, 1.0, 1.0, 1.0, 1.0, n, 4);
            var polyProcessor = new PowerLaboratoryStreamProcessor(polyConfig);
            double[][] poly = new double[8][];
            for (int p = 0; p < poly.Length; p++) poly[p] = new double[n];
            for (int i = 0; i < n; i++)
            {
                double phase = 2.0 * Math.PI * 64.0 * i / fs;
                poly[0][i] = Math.Sqrt(2.0) * 230.0 * Math.Sin(phase);
                poly[1][i] = Math.Sqrt(2.0) * 2.0 * Math.Sin(phase);
                poly[2][i] = Math.Sqrt(2.0) * 230.0 * Math.Sin(phase);
                poly[3][i] = Math.Sqrt(2.0) * 230.0 * Math.Sin(phase - 2.0 * Math.PI / 3.0);
                poly[4][i] = Math.Sqrt(2.0) * 230.0 * Math.Sin(phase + 2.0 * Math.PI / 3.0);
                poly[5][i] = Math.Sqrt(2.0) * 2.0 * Math.Sin(phase);
                poly[6][i] = Math.Sqrt(2.0) * 2.0 * Math.Sin(phase - 2.0 * Math.PI / 3.0);
                poly[7][i] = Math.Sqrt(2.0) * 2.0 * Math.Sin(phase + 2.0 * Math.PI / 3.0);
            }
            ChannelLinearMap[] maps8 = new ChannelLinearMap[8];
            for (int p = 0; p < maps8.Length; p++) maps8[p] = ChannelLinearMap.Identity(16);
            PlanarLiveReadBlock polyBlock = new PlanarLiveReadBlock(92, 5, 0, 0,
                0, n, 0, 0, false, false, false, fs, 0, 0, 0,
                poly, phaseChannels, maps8);
            PowerLaboratoryStreamSnapshot polySnapshot = polyProcessor.Process(polyBlock);
            bool polyExact = polySnapshot.HasData && polySnapshot.PolyphaseMetrics != null
                && polySnapshot.Efficiency != null
                && polySnapshot.DisplaySignalCount == 8
                && polySnapshot.DisplaySampleCount == n
                && Math.Abs(polySnapshot.CopyDisplaySignal(2)[1] - poly[2][1]) < 1e-12
                && Math.Abs(polySnapshot.CopyDisplaySignal(7)[1] - poly[7][1]) < 1e-12
                && Math.Abs(polySnapshot.PolyphaseMetrics.TotalActiveW - 3.0 * 230.0 * 2.0) < 1e-5
                && Math.Abs(polySnapshot.Efficiency.PoutW - polySnapshot.PolyphaseMetrics.TotalActiveW) < 1e-9
                && polySnapshot.Efficiency.Mode.IndexOf("3V3I", StringComparison.Ordinal) >= 0;

            double[][] lineLine = new double[8][];
            lineLine[0] = (double[])poly[0].Clone();
            lineLine[1] = (double[])poly[1].Clone();
            lineLine[2] = new double[n];
            lineLine[3] = new double[n];
            lineLine[4] = new double[n];
            lineLine[5] = (double[])poly[5].Clone();
            lineLine[6] = (double[])poly[6].Clone();
            lineLine[7] = (double[])poly[7].Clone();
            for (int i = 0; i < n; i++)
            {
                lineLine[2][i] = poly[2][i] - poly[3][i];
                lineLine[3][i] = poly[3][i] - poly[4][i];
                lineLine[4][i] = poly[4][i] - poly[2][i];
            }
            var lineConfig = PowerLaboratoryStreamConfiguration.ForPolyphaseEfficiency(
                0, 1, 2, 3, 4, 5, 6, 7,
                PowerPolyphaseTopology.ThreePhaseThreeWireLineLine,
                1.0, 1.0, 1.0, 1.0, n, 4);
            var lineProcessor = new PowerLaboratoryStreamProcessor(lineConfig);
            PlanarLiveReadBlock lineBlock = new PlanarLiveReadBlock(96, 5, 0, 0,
                0, n, 0, 0, false, false, false, fs, 0, 0, 0,
                lineLine, phaseChannels, maps8);
            PowerLaboratoryStreamSnapshot lineSnapshot = lineProcessor.Process(lineBlock);
            bool lineLineExact = lineSnapshot.HasData && lineSnapshot.PolyphaseMetrics != null
                && lineSnapshot.Efficiency != null
                && Math.Abs(lineSnapshot.PolyphaseMetrics.PerPhase[0].Vrms - 230.0) < 1e-7
                && Math.Abs(lineSnapshot.PolyphaseMetrics.TotalActiveW - 3.0 * 230.0 * 2.0) < 1e-5
                && Math.Abs(lineSnapshot.Efficiency.PoutW - lineSnapshot.PolyphaseMetrics.TotalActiveW) < 1e-9;

            double[][] badLineLine = (double[][])lineLine.Clone();
            badLineLine[4] = (double[])lineLine[4].Clone();
            for (int i = 0; i < n; i++) badLineLine[4][i] += 100.0;
            var badLineProcessor = new PowerLaboratoryStreamProcessor(lineConfig);
            PlanarLiveReadBlock badLineBlock = new PlanarLiveReadBlock(97, 5, 0, 0,
                0, n, 0, 0, false, false, false, fs, 0, 0, 0,
                badLineLine, phaseChannels, maps8);
            PowerLaboratoryStreamSnapshot badLineSnapshot = badLineProcessor.Process(badLineBlock);
            bool lineClosureRejected = badLineSnapshot.Status == PowerLaboratoryStreamStatus.AnalysisRejected
                && badLineSnapshot.Message.IndexOf("5% RMS closure", StringComparison.Ordinal) >= 0;
            double[][] badCurrentLine = (double[][])lineLine.Clone();
            badCurrentLine[7] = (double[])lineLine[7].Clone();
            for (int i = 0; i < n; i++) badCurrentLine[7][i] += 1.0;
            var badCurrentProcessor = new PowerLaboratoryStreamProcessor(lineConfig);
            PlanarLiveReadBlock badCurrentBlock = new PlanarLiveReadBlock(98, 5, 0, 0,
                0, n, 0, 0, false, false, false, fs, 0, 0, 0,
                badCurrentLine, phaseChannels, maps8);
            PowerLaboratoryStreamSnapshot badCurrentSnapshot = badCurrentProcessor.Process(badCurrentBlock);
            bool currentClosureRejected = badCurrentSnapshot.Status == PowerLaboratoryStreamStatus.AnalysisRejected
                && badCurrentSnapshot.Message.IndexOf("line currents fail the 5% RMS closure", StringComparison.Ordinal) >= 0;

            const int motorN = 1024;
            const double motorFs = 4096.0;
            var motorConfig = PowerLaboratoryStreamConfiguration.ForMotor(
                0, 1, 2, 3, 4, 1.0, 1.0, 1.0, 1.0, 1.0,
                0.2, 0.8, 1, new[] { 1, 2 }, motorN, 256, 128, 4);
            var motorProcessor = new PowerLaboratoryStreamProcessor(motorConfig);
            double[][] motor = new double[5][];
            for (int p = 0; p < motor.Length; p++) motor[p] = new double[motorN];
            for (int i = 0; i < motorN; i++)
            {
                double electricPhase = 2.0 * Math.PI * 64.0 * i / motorFs;
                motor[0][i] = Math.Sqrt(2.0) * 230.0 * Math.Sin(electricPhase);
                motor[1][i] = Math.Sqrt(2.0) * 2.0 * Math.Sin(electricPhase);
                motor[2][i] = i % 128 < 64 ? 0.0 : 1.0;
                motor[3][i] = 1.0;
                motor[4][i] = Math.Sin(2.0 * Math.PI * 32.0 * i / motorFs);
            }
            ChannelLinearMap[] maps5 = new ChannelLinearMap[5];
            int[] motorChannels = new[] { 0, 1, 2, 3, 4 };
            for (int p = 0; p < maps5.Length; p++) maps5[p] = ChannelLinearMap.Identity(16);
            PlanarLiveReadBlock motorBlock = new PlanarLiveReadBlock(93, 6, 0, 0,
                0, motorN, 0, 0, false, false, false, motorFs, 0, 0, 0,
                motor, motorChannels, maps5);
            PowerLaboratoryStreamSnapshot motorSnapshot = motorProcessor.Process(motorBlock);
            bool motorExact = motorSnapshot.HasData && motorSnapshot.MotorRpm != null
                && motorSnapshot.MotorElectricalMetrics != null
                && motorSnapshot.MotorOrders != null && motorSnapshot.MotorWaterfall != null
                && motorSnapshot.DisplaySignalCount == 5
                && motorSnapshot.DisplaySampleCount == motorN
                && motorSnapshot.DisplayStartSampleIndex == 0
                && Math.Abs(motorSnapshot.CopyDisplaySignal(2)[17] - motor[2][17]) < 1e-12
                && Math.Abs(motorSnapshot.CopyDisplaySignal(3)[17] - motor[3][17]) < 1e-12
                && Math.Abs(motorSnapshot.CopyDisplaySignal(4)[17] - motor[4][17]) < 1e-12
                && Math.Abs(motorSnapshot.MotorRpm.MeanRpm - 1920.0) < 1e-9
                && Math.Abs(motorSnapshot.MeanTorqueNm - 1.0) < 1e-12
                && Math.Abs(motorSnapshot.MechanicalPowerW - 64.0 * Math.PI) < 1e-8
                && motorSnapshot.HasMotorEfficiency
                && motorSnapshot.MotorWaterfall.Blocks.Count > 0;

            SelfTestHost.Check(profileExact && acExact && gapDoesNotJoin && rateReset
                && overflowReset && restartReset && boundedSoak && polyExact
                && lineLineExact && lineClosureRejected && currentClosureRejected && motorExact,
                "Aetherion live profile bands, AC harmonics, 3V3I polyphase topologies and synchronized motor windows are incremental, bounded and reject invalid closure across gaps, overflow and rate epochs",
                "profile=" + profileExact + ", AC=" + acExact + ", gap=" + gapDoesNotJoin
                    + ", rate=" + rateReset + ", overflow=" + overflowReset
                    + ", restart=" + restartReset + ", boundedSoak=" + boundedSoak
                    + ", poly4w=" + polyExact + ", poly3w=" + lineLineExact
                    + ", voltageClosure=" + lineClosureRejected
                    + ", currentClosure=" + currentClosureRejected + ", motor=" + motorExact
                    + ", AC status=" + ac.Status + ", motor note=" + motorSnapshot.Message);
        }

        private static double[] Slice(double[] source, int start, int count)
        {
            var result = new double[count];
            Array.Copy(source, start, result, 0, count);
            return result;
        }

        private static ChannelLinearMap ChangedMap(ChannelLinearMap map, double slope)
        {
            map.Slope = slope;
            return map;
        }

        private static void CheckPlanarSynchronizedReader()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                var before = session.Store.CaptureSnapshot();
                var otherStore = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
                var otherBefore = otherStore.CaptureSnapshot();
                otherStore.Reset(true);
                bool generationComparison = before.HasSameStoreGeneration(session.Store.CaptureSnapshot())
                    && !before.HasSameStoreGeneration(otherStore.CaptureSnapshot())
                    && !otherBefore.HasSameStoreGeneration(otherStore.CaptureSnapshot())
                    && !default(PlanarStoreSnapshot).HasSameStoreGeneration(default(PlanarStoreSnapshot));
                SelfTestHost.Check(generationComparison, "planar snapshot generation comparison rejects resets, different stores and default values");
                bool emptyParity = CompareOwnedSynchronizedCopies(session.Store, -1, new[] { 8 });
                var empty = reader.Read(8);
                bool ok = emptyParity && empty.Count == 0 && empty.StartG == -1 && a.CursorGOrUninitialized == -1;
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 0, 1, 2, 3 }, new short[] { 10, 11, 12, 13 } }
                };
                device.Emit(frame); frame.FirstSampleIndex = 8; frame.SampleIndexEstimated = true;
                frame.Int16Planes = new[] { new short[] { 8, 9, 10, 11 }, new short[] { 18, 19, 20, 21 } };
                device.Emit(frame);
                var first = reader.Read(8); var second = reader.Read(8); var dry = reader.Read(8);
                ok &= first.Count == 4 && first.StartG == 0 && first.GapAfter && first.SkippedSamples == 0
                    && first.SampleRateHz == 1000 && first.Estimated
                    && SamplesMatch(first.Planes[0], new double[] { 0, 1, 2, 3 })
                    && SamplesMatch(first.Planes[1], new double[] { 10, 11, 12, 13 });
                ok &= second.Count == 4 && second.StartG == 8 && second.SkippedSamples == 4
                    && second.SkippedGapEvents == 1 && !second.Overflowed && second.Estimated
                    && SamplesMatch(second.Planes[0], new double[] { 8, 9, 10, 11 })
                    && SamplesMatch(second.Planes[1], new double[] { 18, 19, 20, 21 })
                    && dry.Count == 0 && a.EmitWireIndex == 12 && b.EmitWireIndex == 12
                    && a.SamplesEmitted == 8 && b.SamplesEmitted == 8
                    && a.GapCount == 1 && b.GapCount == 1 && a.GapSamples == 4 && b.GapSamples == 4;
                frame.FirstSampleIndex = 12; frame.SampleRateHz = 2000; device.Emit(frame);
                bool changed = false, retired = false;
                try { reader.Read(8); } catch (InvalidOperationException) { changed = true; }
                try { reader.Read(8); } catch (InvalidOperationException) { retired = true; }
                SelfTestHost.Check(ok && changed && retired,
                    "synchronized planar reader preserves aligned blocks, gap accounting, estimated provenance and rate refusal");
            }
            finally { session.Dispose(); device.Dispose(); }

            var floatDevice = new FrameTestDevice();
            var floatSession = new PlanarLiveSession(floatDevice, SampleCodeFormat.Float64, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(floatSession, floatDevice, 0, "CH1", 1000);
                var reader = new PlanarSynchronizedReader(floatSession, new[] { source }, 1000);
                floatDevice.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Float64Planes = new[] { new double[] { 1, double.NaN } }
                });
                bool invalid = false;
                try { reader.Read(4); } catch (InvalidOperationException) { invalid = true; }
                SelfTestHost.Check(invalid && source.CursorGOrUninitialized == -1,
                    "synchronized planar reader rejects invalid data before advancing source cursors");
            }
            finally { floatSession.Dispose(); floatDevice.Dispose(); }

            var overrunDevice = new FrameTestDevice();
            var overrunSession = new PlanarLiveSession(overrunDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(overrunSession, overrunDevice, 0, "CH1", 1000);
                var reader = new PlanarSynchronizedReader(overrunSession, new[] { source }, 1000);
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[4] }
                };
                overrunDevice.Emit(frame);
                frame.FirstSampleIndex = 4;
                frame.SampleCount = checked((int)overrunSession.Store.RetentionCapacitySamples);
                frame.Int16Planes = new[] { new short[frame.SampleCount] };
                overrunDevice.Emit(frame);
                bool exactParity = CompareOwnedSynchronizedCopies(overrunSession.Store, -1, new[] { 8, 8 })
                    && CompareOwnedSynchronizedCopies(overrunSession.Store, 0, new[] { 8 });
                var block = reader.Read(8);
                bool ok = exactParity && block.Overflowed && block.StartG == overrunSession.Store.FirstValidG
                    && block.SkippedSamples == block.StartG && block.SkippedSamples > 0
                    && block.Count == 8 && source.EmitWireIndex == block.StartG + 8
                    && source.SamplesEmitted == 8 && source.GapSamples == block.SkippedSamples
                    && source.OverflowDroppedSamples == block.SkippedSamples;
                SelfTestHost.Check(ok, "synchronized planar reader reports and accounts for pre-read retention overrun");
            }
            finally { overrunSession.Dispose(); overrunDevice.Dispose(); }
        }

        private static void CheckPlanarOwnedExactShortReads()
        {
            const int max = PlanarAcquisitionStore.MaxSynchronizedDisplayPoints, iterations = 20;
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                var warm = reader.Read(max);
                bool ok = warm.Count == 0 && warm.StartG == -1 && a.CursorGOrUninitialized == -1;
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int k = 0; k < iterations; k++)
                {
                    var dry = reader.Read(max);
                    ok &= dry.Count == 0 && dry.Planes[0].Length == 0 && dry.Planes[1].Length == 0
                        && dry.StartG == -1 && dry.SampleRateHz == 0 && !dry.Overflowed;
                }
                long dryBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                PlanarSynchronizedBlock retained = null;
                long shortBytes = 0;
                for (int k = 0; k < iterations; k++)
                {
                    device.Emit(new PlanarFrameGroup
                    {
                        FirstSampleIndex = 3L * k, SampleCount = 3, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { (short)k, (short)(k + 1), (short)(k + 2) },
                            new short[] { (short)(100 + k), (short)(101 + k), (short)(102 + k) } }
                    });
                    before = GC.GetAllocatedBytesForCurrentThread();
                    var block = reader.Read(max);
                    shortBytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    ok &= block.Count == 3 && block.StartG == 3L * k && block.SampleRateHz == 1000
                        && !block.Overflowed && !block.GapAfter && block.SkippedSamples == 0
                        && block.Planes[0].Length == 3 && block.Planes[1].Length == 3
                        && block.Planes[0][0] == k && block.Planes[1][2] == 102 + k
                        && !object.ReferenceEquals(block.Planes[0], block.Planes[1]);
                    if (k == 0) retained = block;
                }
                ok &= retained != null && retained.Planes[0][0] == 0 && retained.Planes[1][2] == 102
                    && a.EmitWireIndex == 3L * iterations && b.EmitWireIndex == 3L * iterations
                    && a.SamplesEmitted == 3L * iterations && b.SamplesEmitted == 3L * iterations;
                // The large aggregate takes a bounded first copy; a short
                // post-gap result must preserve exactly the same metadata.
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 3L * iterations + 4, SampleCount = 3, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 30, 31, 32 }, new short[] { 130, 131, 132 } }
                });
                var aggregate = reader.ReadContiguous(max + 8192);
                ok &= aggregate.Count == 3 && aggregate.StartG == 3L * iterations + 4
                    && aggregate.SkippedSamples == 4 && aggregate.SkippedGapEvents == 1 && !aggregate.Overflowed
                    && aggregate.Planes[0][0] == 30 && aggregate.Planes[1][2] == 132
                    && a.EmitWireIndex == 3L * iterations + 7 && b.EmitWireIndex == 3L * iterations + 7;
                before = GC.GetAllocatedBytesForCurrentThread();
                for (int k = 0; k < iterations; k++) ok &= reader.ReadContiguous(max + 8192).Count == 0;
                long aggregateDryBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                // Payload the former eager full-size planes necessarily
                // allocated, not an end-to-end throughput measurement.
                long eagerPayload = (long)iterations * 2 * max * sizeof(double);
                ok &= dryBytes < eagerPayload / 10 && shortBytes < eagerPayload / 10 && aggregateDryBytes < eagerPayload / 10;
                Console.WriteLine("  exact owned short-read allocation (current thread): dry=" + dryBytes
                    + " short=" + shortBytes + " aggregate-dry=" + aggregateDryBytes + " former-eager-payload=" + eagerPayload);
                SelfTestHost.Check(ok, "owned planar reader allocates for actual short/dry data and preserves retained blocks");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckOwnedReadInterleavings()
        {
            foreach (string scenario in new[] { "append", "gap", "eviction", "reset-short", "dry" })
            {
                var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
                Action<long, int, short> append = delegate(long first, int length, short value)
                {
                    var left = new short[length]; var right = new short[length];
                    for (int i = 0; i < length; i++) { left[i] = value; right[i] = (short)(value + 100); }
                    if (!store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = length,
                        SampleRateHz = 1000, Format = SampleCodeFormat.Int16,
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { left, right } })) throw new InvalidOperationException("test append failed");
                };
                if (scenario != "dry") append(0, 4, 1);
                object gate = typeof(PlanarAcquisitionStore).GetField("_writeGate",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(store);
                bool invoked = false, unlocked = false;
                Action inject = delegate
                {
                    invoked = true; unlocked = !System.Threading.Monitor.IsEntered(gate);
                    if (scenario == "append") append(4, 4, 2);
                    else if (scenario == "gap") append(7, 4, 2);
                    else if (scenario == "eviction") append(4, 131072, 3);
                    else if (scenario == "reset-short") { store.Reset(true); append(10, 2, 4); }
                    else append(0, 4, 5);
                };
                long cursor = scenario == "eviction" ? 0 : -1, wire, skipped, published; int gaps;
                bool overflow, hole, estimated; double rate; double[][] data;
                int count = store.CopySynchronizedContiguousSegmentOwned(ref cursor, 8, out data,
                    out wire, out skipped, out gaps, out overflow, out hole, out rate, out estimated, out published, inject);
                bool expected = scenario == "dry" ? count == 0 && cursor == -1 && data[0].Length == 0
                    : scenario == "append" ? count == 4 && cursor == 4 && wire == 0 && !hole && data[0][0] == 1
                    : scenario == "gap" ? count == 4 && cursor == 4 && wire == 0 && hole && data[1][3] == 101
                    : scenario == "eviction" ? count == 4 && cursor == 65540 && wire == 65536 && overflow && skipped == 65536 && data[0][0] == 3
                    : count == 2 && cursor == 12 && wire == 10 && data[0][0] == 4 && data[1][1] == 104;
                bool shape = data.Length == 2 && data[0].Length == count && data[1].Length == count;
                if (scenario == "dry")
                {
                    int later = store.CopySynchronizedContiguousSegmentOwned(ref cursor, 8, out data,
                        out wire, out skipped, out gaps, out overflow, out hole, out rate, out estimated, out published);
                    shape &= later == 4 && wire == 0 && data[0][0] == 5 && cursor == 4;
                }
                SelfTestHost.Check(invoked && unlocked && expected && shape,
                    "owned planar rechecks " + scenario + " after unlocked allocation plan",
                    "count=" + count + " cursor=" + cursor + " wire=" + wire + " skipped=" + skipped
                        + " overflow=" + overflow + " hole=" + hole + " published=" + published);
            }

            foreach (string scenario in new[] { "rate", "calibration", "reset", "fault" })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                    new[] { "CH1", "CH2" });
                try
                {
                    var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                    var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                    var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                    var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { 1, 2, 3, 4 }, new short[] { 11, 12, 13, 14 } } };
                    device.Emit(frame);
                    bool injected = false;
                    session.Store.TestAfterOwnedReadPlan = delegate
                    {
                        injected = true; session.Store.TestAfterOwnedReadPlan = null;
                        if (scenario == "reset") session.Store.Reset(true);
                        else if (scenario == "calibration")
                        {
                            var map = ChannelLinearMap.Identity(16); map.Slope = 2;
                            session.Store.SetHardwareMap(0, map);
                        }
                        else
                        {
                            frame.FirstSampleIndex = 4; frame.SampleRateHz = scenario == "rate" ? 2000 : 1000;
                            if (scenario == "fault") session.Store.TestBeforePublication = delegate { throw new InvalidOperationException("test writer fault"); };
                            device.Emit(frame);
                        }
                    };
                    bool refused = false, retired = false;
                    try { reader.Read(8); } catch (InvalidOperationException) { refused = true; }
                    try { reader.Read(8); } catch (InvalidOperationException ex) { retired = ex.Message.Contains("retired"); }
                    SelfTestHost.Check(injected && refused && retired && a.CursorGOrUninitialized == -1
                        && b.CursorGOrUninitialized == -1,
                        "owned reader retires on " + scenario + " between plan and copy without cursor publication");
                }
                finally
                {
                    session.Store.TestAfterOwnedReadPlan = null;
                    session.Store.TestBeforePublication = null;
                    session.Dispose(); device.Dispose();
                }
            }
        }

        private static void CheckOwnedReadWriterProgress()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            var startWriter = new System.Threading.ManualResetEventSlim(false);
            var writerDone = new System.Threading.ManualResetEventSlim(false);
            System.Threading.Thread writer = null;
            try
            {
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3, 4 }, new short[] { 11, 12, 13, 14 } } };
                device.Emit(frame);
                var next = new PlanarFrameGroup { FirstSampleIndex = 4, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 5, 6, 7, 8 }, new short[] { 15, 16, 17, 18 } } };
                Exception writerError = null; bool completedInside = false;
                writer = new System.Threading.Thread(delegate()
                {
                    try { startWriter.Wait(); device.Emit(next); }
                    catch (Exception ex) { writerError = ex; }
                    finally { writerDone.Set(); }
                });
                writer.IsBackground = true; writer.Start();
                session.Store.TestAfterOwnedReadPlan = delegate
                {
                    session.Store.TestAfterOwnedReadPlan = null;
                    startWriter.Set();
                    completedInside = writerDone.Wait(3000);
                };
                var first = reader.Read(8);
                bool joined = writer.Join(3000);
                var second = reader.Read(8);
                bool ok = completedInside && joined && writerError == null && session.FaultCount == 0
                    && first.Count == 4 && first.StartG == 0 && first.Planes[0][3] == 4 && first.Planes[1][3] == 14
                    && second.Count == 4 && second.StartG == 4 && second.Planes[0][0] == 5 && second.Planes[1][3] == 18
                    && a.EmitWireIndex == 8 && b.EmitWireIndex == 8;
                SelfTestHost.Check(ok, "concurrent planar writer progresses during owned-read allocation handoff");
            }
            finally
            {
                session.Store.TestAfterOwnedReadPlan = null;
                startWriter.Set();
                if (writer != null) writer.Join();
                session.Dispose(); device.Dispose(); startWriter.Dispose(); writerDone.Dispose();
            }
        }

        private static void CheckOwnedStoreFormats()
        {
            foreach (SampleCodeFormat format in new[] { SampleCodeFormat.Int8, SampleCodeFormat.Int16, SampleCodeFormat.Float64 })
            {
                var store = new PlanarAcquisitionStore(2, format, 65536, null);
                var mapA = ChannelLinearMap.Identity(16); var mapB = ChannelLinearMap.Identity(16);
                mapA.Slope = 0.5; mapA.Intercept = -3; mapB.Slope = -2; mapB.Intercept = 7;
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 10, SampleCount = 4, SampleRateHz = 1000, Format = format,
                    SampleIndexEstimated = true, LinearMaps = new[] { mapA, mapB },
                    Int8Planes = new[] { new sbyte[] { -5, 0, 3, 8 }, new sbyte[] { 5, 1, -3, -8 } },
                    Int16Planes = new[] { new short[] { -5, 0, 3, 8 }, new short[] { 5, 1, -3, -8 } },
                    Float64Planes = new[] { new double[] { -5, 0, 3, 8 }, new double[] { 5, 1, -3, -8 } }
                };
                bool appended = store.AppendFrameGroup(frame);
                bool ok = appended && CompareOwnedSynchronizedCopies(store, -1, new[] { 1, 2, 8, 8 })
                    && CompareOwnedSynchronizedCopies(store, 0, new[] { 8 })
                    && CompareOwnedSynchronizedCopies(store, 14, new[] { 8 });
                SelfTestHost.Check(ok, "exact owned store copy matches calibrated " + format + " supplied-buffer output");
            }
        }

        private static void CheckPlanarBorrowedReader()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                Action<int, int> emit = delegate(int start, int count)
                {
                    var x = new short[count]; var y = new short[count];
                    for (int i = 0; i < count; i++) { x[i] = (short)(start + i); y[i] = (short)(100 + start + i); }
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = count, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { x, y } });
                };
                emit(0, 10); emit(12, 8);
                double[] scratch0 = null, scratch1 = null; PlanarSynchronizedBlock snapshot = null;
                bool first = false, reuse = false, shortGap = false, afterGap = false, reentrant = false;
                reader.ConsumeNext(4, delegate(PlanarSynchronizedBlock block)
                {
                    scratch0 = block.Planes[0]; scratch1 = block.Planes[1];
                    snapshot = block.CopyOwned();
                    first = block.StartG == 0 && block.Count == 4 && block.Planes[1][3] == 103;
                    bool readRejected = false, aggregateRejected = false, consumeRejected = false;
                    try { reader.Read(1); } catch (InvalidOperationException) { readRejected = true; }
                    try { reader.ReadContiguous(1); } catch (InvalidOperationException) { aggregateRejected = true; }
                    try { reader.ConsumeNext(1, delegate(PlanarSynchronizedBlock ignored) { }); }
                    catch (InvalidOperationException) { consumeRejected = true; }
                    reentrant = readRejected && aggregateRejected && consumeRejected;
                    block.Planes[0][0] = -999; // Writable, never modifies the store.
                });
                reader.ConsumeNext(4, delegate(PlanarSynchronizedBlock block)
                {
                    reuse = object.ReferenceEquals(scratch0, block.Planes[0])
                        && object.ReferenceEquals(scratch1, block.Planes[1])
                        && block.StartG == 4 && block.Planes[0][0] == 4 && block.Planes[1][3] == 107;
                });
                reader.ConsumeNext(4, delegate(PlanarSynchronizedBlock block)
                {
                    shortGap = block.Count == 2 && block.Planes[1].Length == 2 && block.GapAfter
                        && block.StartG == 8 && block.Planes[0][1] == 9;
                });
                reader.ConsumeNext(4, delegate(PlanarSynchronizedBlock block)
                {
                    afterGap = object.ReferenceEquals(scratch0, block.Planes[0])
                        && object.ReferenceEquals(scratch1, block.Planes[1]) && block.StartG == 12
                        && block.SkippedSamples == 2 && block.SkippedGapEvents == 1
                        && block.Planes[0][0] == 12 && block.Planes[1][3] == 115;
                });
                PlanarSynchronizedBlock owned = reader.Read(4);
                emit(20, 4);
                reader.ConsumeNext(4, delegate(PlanarSynchronizedBlock block)
                {
                    block.Planes[0][0] = -111;
                });
                bool retained = snapshot != null && snapshot.Planes[0][0] == 0 && snapshot.Planes[1][3] == 103
                    && owned.StartG == 16 && owned.Planes[0][0] == 16 && owned.Planes[1][3] == 119;
                SelfTestHost.Check(first && reuse && shortGap && afterGap && reentrant && retained
                    && a.EmitWireIndex == 24 && b.EmitWireIndex == 24,
                    "borrowed planar blocks reuse full buffers, preserve gap and owned copies, reject reentry");
                emit(24, 4);
                bool callbackFault = false, retired = false, aggregateRetired = false, callbackRetired = false;
                try { reader.ConsumeNext(4, delegate(PlanarSynchronizedBlock block) { throw new ArgumentException("consumer failed"); }); }
                catch (ArgumentException) { callbackFault = true; }
                try { reader.Read(1); } catch (InvalidOperationException ex) { retired = ex.Message.Contains("retired"); }
                try { reader.ReadContiguous(1); } catch (InvalidOperationException ex) { aggregateRetired = ex.Message.Contains("retired"); }
                try { reader.ConsumeNext(1, delegate(PlanarSynchronizedBlock block) { }); }
                catch (InvalidOperationException ex) { callbackRetired = ex.Message.Contains("retired"); }
                SelfTestHost.Check(callbackFault && retired && aggregateRetired && callbackRetired
                    && a.EmitWireIndex == 28 && b.EmitWireIndex == 28,
                    "borrowed planar consumer failure retires reader after cursor advance");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarBorrowedShortReads()
        {
            const int max = 4096, iterations = 20;
            var device = new FrameTestDevice();
            var ownedSession = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            var borrowedSession = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var oa = new PlanarChannelStreamSource(ownedSession, device, 0, "CH1", 1000);
                var ob = new PlanarChannelStreamSource(ownedSession, device, 1, "CH2", 1000);
                var ba = new PlanarChannelStreamSource(borrowedSession, device, 0, "CH1", 1000);
                var bb = new PlanarChannelStreamSource(borrowedSession, device, 1, "CH2", 1000);
                var owned = new PlanarSynchronizedReader(ownedSession, new[] { oa, ob }, 1000);
                var borrowed = new PlanarSynchronizedReader(borrowedSession, new[] { ba, bb }, 1000);
                int index = 0; bool values = true; PlanarSynchronizedBlock snapshot = null;
                Action<PlanarSynchronizedBlock> consume = delegate(PlanarSynchronizedBlock block)
                {
                    values &= block.StartG == 3L * index && block.Count == 3 && !block.GapAfter
                        && block.Planes[0].Length == 3 && block.Planes[1].Length == 3
                        && block.Planes[0][0] == index && block.Planes[1][2] == 102 + index;
                    if (index == 0) snapshot = block.CopyOwned();
                    index++;
                };
                long ownedBytes = 0, borrowedBytes = 0;
                for (int k = 0; k <= iterations; k++)
                {
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = 3L * k, SampleCount = 3, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { (short)k, (short)(k + 1), (short)(k + 2) },
                            new short[] { (short)(100 + k), (short)(101 + k), (short)(102 + k) } } });
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var block = owned.Read(max);
                    long ownedDelta = GC.GetAllocatedBytesForCurrentThread() - before;
                    values &= block.Count == 3 && block.StartG == 3L * k && block.Planes[1][2] == 102 + k;
                    before = GC.GetAllocatedBytesForCurrentThread();
                    borrowed.ConsumeNext(max, consume);
                    long borrowedDelta = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (k > 0) { ownedBytes += ownedDelta; borrowedBytes += borrowedDelta; }
                }
                long end = 3L * (iterations + 1);
                bool retained = snapshot != null && snapshot.Planes[0][0] == 0 && snapshot.Planes[1][2] == 102;
                bool aligned = oa.EmitWireIndex == end && ob.EmitWireIndex == end
                    && ba.EmitWireIndex == end && bb.EmitWireIndex == end;
                long payload = (long)iterations * 2 * 3 * sizeof(double);
                Console.WriteLine("  borrowed short-read allocation (current thread): owned=" + ownedBytes
                    + " borrowed=" + borrowedBytes + " output-payload=" + payload);
                SelfTestHost.Check(values && retained && aligned && index == iterations + 1
                    && ownedBytes - borrowedBytes >= payload / 2,
                    "borrowed reader reuses one exact short size without mutating owned snapshots");

                // A different length replaces the short cache; a gap and
                // then a full block must still preserve metadata and data.
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = end + 2, SampleCount = 5, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 5, 6, 7, 8, 9 }, new short[] { 15, 16, 17, 18, 19 } } });
                bool gap = false;
                borrowed.ConsumeNext(max, delegate(PlanarSynchronizedBlock block)
                {
                    gap = block.StartG == end + 2 && block.Count == 5 && block.SkippedSamples == 2
                        && block.SkippedGapEvents == 1 && block.Planes[0][0] == 5 && block.Planes[1][4] == 19;
                });
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = end + 7, SampleCount = max, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[max], new short[max] } });
                bool full = false;
                borrowed.ConsumeNext(max, delegate(PlanarSynchronizedBlock block)
                { full = block.Count == max && block.StartG == end + 7 && block.Planes[0][0] == 0; });
                SelfTestHost.Check(gap && full && retained && ba.EmitWireIndex == end + 7 + max
                    && bb.EmitWireIndex == end + 7 + max,
                    "borrowed short-size replacement keeps gap metadata and full-size scratch");
            }
            finally { ownedSession.Dispose(); borrowedSession.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarRollingReadParity()
        {
            var oldDevice = new FrameTestDevice();
            var newDevice = new FrameTestDevice();
            var oldSession = new PlanarLiveSession(oldDevice, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            var newSession = new PlanarLiveSession(newDevice, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var oldA = new PlanarChannelStreamSource(oldSession, oldDevice, 0, "CH1", 1000);
                var oldB = new PlanarChannelStreamSource(oldSession, oldDevice, 1, "CH2", 1000);
                var newA = new PlanarChannelStreamSource(newSession, newDevice, 0, "CH1", 1000);
                var newB = new PlanarChannelStreamSource(newSession, newDevice, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(newSession, new[] { newA, newB }, 1000);
                ChannelLinearMap aMap = ChannelLinearMap.Identity(16), bMap = ChannelLinearMap.Identity(16);
                aMap.Slope = 0.5; aMap.Intercept = 1; bMap.Slope = 2; bMap.Intercept = -3;
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 7, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { aMap, bMap },
                    Int16Planes = new[] { new short[] { 0, 1, 2, 3, 4, 5, 6 },
                        new short[] { 10, 11, 12, 13, 14, 15, 16 } }
                };
                oldDevice.Emit(frame); newDevice.Emit(frame);
                frame.FirstSampleIndex = 10; frame.SampleCount = 8;
                frame.Int16Planes = new[] { new short[] { 20, 21, 22, 23, 24, 25, 26, 27 },
                    new short[] { 30, 31, 32, 33, 34, 35, 36, 37 } };
                oldDevice.Emit(frame); newDevice.Emit(frame);
                bool ok = true, sawBeforeGap = false, sawGapBoundary = false, sawGapSkip = false;
                foreach (int size in new[] { 1, 3, 4, 2, 7, 3 })
                {
                    var block = reader.Read(size);
                    var left = new double[size]; var right = new double[size];
                    long startA, startB; bool holeA, holeB;
                    int countA = oldA.GenerateIntoSegments(left, size, out startA, out holeA);
                    int countB = oldB.GenerateIntoSegments(right, size, out startB, out holeB);
                    ok &= block.Count == countA && countA == countB && holeA == holeB && block.GapAfter == holeA;
                    if (countA > 0)
                    {
                        ok &= block.StartG == startA && startA == startB;
                        for (int i = 0; i < countA; i++)
                            ok &= block.Planes[0][i] == left[i] && block.Planes[1][i] == right[i];
                        if (startA == 0) sawBeforeGap = !holeA && countA == 1;
                        if (startA == 4) sawGapBoundary = holeA && countA == 3;
                        if (startA == 10) sawGapSkip = block.SkippedSamples == 3 && block.SkippedGapEvents == 1;
                    }
                }
                ok &= sawBeforeGap && sawGapBoundary && sawGapSkip
                    && oldA.EmitWireIndex == 18 && oldB.EmitWireIndex == 18
                    && newA.EmitWireIndex == 18 && newB.EmitWireIndex == 18
                    && oldA.SamplesEmitted == 15 && newA.SamplesEmitted == 15
                    && oldA.GapSamples == 3 && oldB.GapSamples == 3
                    && newA.GapSamples == 3 && newB.GapSamples == 3;
                SelfTestHost.Check(ok, "rolling synchronized reads match calibrated per-channel reads and flag only the actual gap boundary");
            }
            finally { oldSession.Dispose(); newSession.Dispose(); oldDevice.Dispose(); newDevice.Dispose(); }
        }

        private static void CheckLargeSynchronizedRead()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                const int n = 70000;
                var left = new short[n]; var right = new short[n];
                for (int i = 0; i < n; i++) { left[i] = (short)(i % 1000); right[i] = (short)(-i % 1000); }
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = n, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { left, right }
                });
                device.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = n + 10, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3, 4 }, new short[] { 11, 12, 13, 14 } }
                });
                var first = reader.ReadContiguous(n + 16);
                bool ok = first.Count == n && first.StartG == 0 && first.GapAfter
                    && first.Planes[0][65535] == left[65535] && first.Planes[1][65536] == right[65536]
                    && first.Planes[0][n - 1] == left[n - 1]
                    && a.EmitWireIndex == n && b.EmitWireIndex == n;
                var second = reader.ReadContiguous(70000);
                ok &= second.Count == 4 && second.StartG == n + 10 && second.SkippedSamples == 10
                    && second.SkippedGapEvents == 1 && second.Planes[0][0] == 1 && second.Planes[1][3] == 14
                    && a.EmitWireIndex == n + 14 && b.EmitWireIndex == n + 14
                    && a.SamplesEmitted == n + 4 && b.SamplesEmitted == n + 4;
                bool rejected = false;
                try { reader.ReadContiguous(int.MaxValue); } catch (ArgumentOutOfRangeException) { rejected = true; }
                ok &= rejected && a.EmitWireIndex == n + 14 && b.EmitWireIndex == n + 14;
                SelfTestHost.Check(ok, "large synchronized read spans bounded copies, stops at a gap, and respects its payload budget");
            }
            finally { session.Dispose(); device.Dispose(); }

            var raceDevice = new FrameTestDevice();
            var raceSession = new PlanarLiveSession(raceDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null,
                new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(raceSession, raceDevice, 0, "CH1", 1000);
                var reader = new PlanarSynchronizedReader(raceSession, new[] { source }, 1000);
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 65536, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[65536] }
                };
                raceDevice.Emit(frame);
                bool fault = false, retired = false;
                try
                {
                    reader.ReadContiguous(65540, delegate(int part)
                    {
                        if (part != 0) return;
                        frame.FirstSampleIndex = 65546; frame.SampleCount = 4;
                        frame.Int16Planes = new[] { new short[] { 1, 2, 3, 4 } };
                        raceDevice.Emit(frame);
                    });
                }
                catch (InvalidOperationException) { fault = true; }
                try { reader.Read(1); } catch (InvalidOperationException) { retired = true; }
                SelfTestHost.Check(fault && retired && source.EmitWireIndex == 65550
                    && source.GapSamples == 10 && source.SamplesEmitted == 65540,
                    "large synchronized read refuses a gap that arrives between copies and retires without rollback");
            }
            finally { raceSession.Dispose(); raceDevice.Dispose(); }
        }

        private static void CheckAggregateOwnedAssembly()
        {
            const int chunk = PlanarAcquisitionStore.MaxSynchronizedDisplayPoints;
            // Some older runtimes omit large-object-heap allocations from the
            // thread counter. Calibrate before treating it as an oracle.
            long probeBefore = GC.GetAllocatedBytesForCurrentThread();
            var allocationProbe = new double[chunk];
            long probeBytes = GC.GetAllocatedBytesForCurrentThread() - probeBefore;
            GC.KeepAlive(allocationProbe);
            bool countsLargeArrays = probeBytes >= (long)chunk * sizeof(double);
            foreach (string scenario in new[] { "full", "one-dry", "two-dry", "second-short-gap", "third-short", "third-gap", "later-estimated" })
            {
                int samples = scenario == "full" ? 10 * chunk
                    : scenario == "later-estimated" ? 4 * chunk
                    : scenario == "two-dry" ? 2 * chunk
                    : scenario == "one-dry" ? chunk
                    : scenario == "second-short-gap" ? chunk + 17 : 3 * chunk + 17;
                int request = scenario == "full" ? samples : 6 * chunk;
                bool gap = scenario == "second-short-gap" || scenario == "third-gap";
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 1048576, null,
                    new[] { "CH1", "CH2" });
                try
                {
                    var left = new short[samples]; var right = new short[samples];
                    for (int i = 0; i < samples; i++) { left[i] = (short)(i % 1000); right[i] = (short)(-i % 1000); }
                    var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                    var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                    var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = samples, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { left, right } });
                    if (gap) device.Emit(new PlanarFrameGroup { FirstSampleIndex = samples + 5, SampleCount = 3, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { 7, 8, 9 }, new short[] { 17, 18, 19 } } });
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var block = reader.ReadContiguous(request, scenario == "later-estimated"
                        ? (Action<int>)delegate(int part) { if (part == 1) session.Store.MarkSampleIndexEstimated(); }
                        : null);
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    bool ok = block.Count == samples && block.StartG == 0 && block.GapAfter == gap
                        && !block.Overflowed && block.SkippedSamples == 0 && block.SkippedGapEvents == 0
                        && block.Estimated == (scenario == "later-estimated") && block.SampleRateHz == 1000 && a.EmitWireIndex == samples
                        && b.EmitWireIndex == samples && block.Planes[0].Length == samples
                        && block.Planes[1].Length == samples && !object.ReferenceEquals(block.Planes[0], block.Planes[1]);
                    for (int i = 0; i < Math.Min(samples, block.Count); i++) ok &= block.Planes[0][i] == left[i] && block.Planes[1][i] == right[i];
                    if (scenario == "full")
                    {
                        long payload = (long)samples * 2 * sizeof(double);
                        // This upper bound is about allocations on this thread,
                        // not live-set, GC pauses or end-to-end throughput.
                        if (countsLargeArrays) ok &= allocated >= payload && allocated < payload * 3 / 2;
                        Console.WriteLine("  aggregate full-read allocation (current thread): "
                            + (countsLargeArrays ? "bytes=" + allocated : "unavailable: large arrays omitted by runtime")
                            + " result-payload=" + payload + " prior-chunks-plus-result=" + (2 * payload));
                    }
                    if (scenario == "one-dry" && countsLargeArrays)
                        ok &= allocated >= (long)chunk * 2 * sizeof(double)
                            && allocated < (long)chunk * 2 * sizeof(double) * 2;
                    if (scenario == "two-dry" && countsLargeArrays)
                        ok &= allocated >= (long)samples * 2 * sizeof(double) * 2
                            && allocated < (long)samples * 2 * sizeof(double) * 2 + 65536;
                    if (gap)
                    {
                        var tail = reader.ReadContiguous(request);
                        ok &= tail.Count == 3 && tail.StartG == samples + 5 && tail.SkippedSamples == 5
                            && tail.SkippedGapEvents == 1 && tail.Planes[1][2] == 19;
                    }
                    else
                    {
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = samples, SampleCount = 3, SampleRateHz = 1000,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                            Int16Planes = new[] { new short[] { 7, 8, 9 }, new short[] { 17, 18, 19 } } });
                        reader.ConsumeNext(3, delegate(PlanarSynchronizedBlock tail) { ok &= tail.Count == 3 && tail.Planes[1][2] == 19; });
                    }
                    // Returned arrays must remain owned even after scratch reuse.
                    for (int i = 0; i < Math.Min(samples, block.Count); i++) ok &= block.Planes[0][i] == left[i] && block.Planes[1][i] == right[i];
                    SelfTestHost.Check(ok, "owned aggregate assembly preserves " + scenario + " metadata, contents and lifetime",
                        "count=" + block.Count + " gap=" + block.GapAfter + " bytes=" + allocated);
                }
                finally { session.Dispose(); device.Dispose(); }
            }

            var growingDevice = new FrameTestDevice();
            var growingSession = new PlanarLiveSession(growingDevice, SampleCodeFormat.Int16, new[] { 0, 1 }, 1048576, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(growingSession, growingDevice, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(growingSession, growingDevice, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(growingSession, new[] { a, b }, 1000);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 3 * chunk, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[3 * chunk], new short[3 * chunk] } };
                growingDevice.Emit(frame);
                bool injected = false;
                var block = reader.ReadContiguous(6 * chunk, delegate(int part)
                {
                    if (part != 2) return;
                    injected = true; int extra = 2 * chunk + 17;
                    var left = new short[extra]; var right = new short[extra];
                    for (int i = 0; i < extra; i++) { left[i] = 7; right[i] = 17; }
                    frame.FirstSampleIndex = 3 * chunk; frame.SampleCount = extra;
                    frame.Int16Planes = new[] { left, right }; growingDevice.Emit(frame);
                });
                bool ok = injected && block.Count == 5 * chunk + 17 && block.StartG == 0 && !block.GapAfter
                    && !block.Overflowed && a.EmitWireIndex == block.Count && b.EmitWireIndex == block.Count;
                for (int i = 0; i < block.Count; i++)
                    ok &= block.Planes[0][i] == (i < 3 * chunk ? 0 : 7)
                        && block.Planes[1][i] == (i < 3 * chunk ? 0 : 17);
                SelfTestHost.Check(ok, "aggregate grows after concurrent append and trims its exact owned result");
            }
            finally { growingSession.Dispose(); growingDevice.Dispose(); }

            var dryDevice = new FrameTestDevice();
            var drySession = new PlanarLiveSession(dryDevice, SampleCodeFormat.Int16, new[] { 0, 1 }, 524288, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new PlanarChannelStreamSource(drySession, dryDevice, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(drySession, dryDevice, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(drySession, new[] { a, b }, 1000);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 2 * chunk, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[2 * chunk], new short[2 * chunk] } };
                dryDevice.Emit(frame);
                int plans = 0;
                drySession.Store.TestAfterOwnedReadPlan = delegate
                {
                    if (++plans != 3) return;
                    drySession.Store.TestAfterOwnedReadPlan = null;
                    frame.FirstSampleIndex = 2 * chunk; frame.SampleCount = 3;
                    frame.Int16Planes = new[] { new short[] { 1, 2, 3 }, new short[] { 11, 12, 13 } };
                    dryDevice.Emit(frame);
                };
                var first = reader.ReadContiguous(4 * chunk);
                var next = reader.Read(3);
                SelfTestHost.Check(plans == 3 && first.Count == 2 * chunk && first.Planes[0].Length == 2 * chunk
                    && next.Count == 3 && next.StartG == 2 * chunk && next.Planes[1][2] == 13
                    && a.EmitWireIndex == 2 * chunk + 3 && b.EmitWireIndex == 2 * chunk + 3,
                    "aggregate dry hint permits append after planning on the next read");
            }
            finally { drySession.Store.TestAfterOwnedReadPlan = null; drySession.Dispose(); dryDevice.Dispose(); }

            foreach (string scenario in new[] { "gap", "eviction", "rate", "calibration", "reset", "fault" })
            {
                var dev = new FrameTestDevice();
                var live = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                    new[] { "CH1", "CH2" });
                try
                {
                    var a = new PlanarChannelStreamSource(live, dev, 0, "CH1", 1000);
                    var b = new PlanarChannelStreamSource(live, dev, 1, "CH2", 1000);
                    var reader = new PlanarSynchronizedReader(live, new[] { a, b }, 1000);
                    var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 2 * chunk, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[2 * chunk], new short[2 * chunk] } };
                    dev.Emit(frame);
                    bool injected = false, refused = false, retired = false;
                    try
                    {
                        reader.ReadContiguous(4 * chunk, delegate(int part)
                        {
                            if (part != 1) return;
                            injected = true;
                            if (scenario == "reset") live.Store.Reset(true);
                            else if (scenario == "calibration")
                            {
                                var map = ChannelLinearMap.Identity(16); map.Slope = 2;
                                live.Store.SetHardwareMap(0, map);
                            }
                            else
                            {
                                int length = scenario == "eviction" ? 2 * chunk + 1 : 4;
                                frame.FirstSampleIndex = 2L * chunk + (scenario == "gap" ? 9 : 0);
                                frame.SampleCount = length; frame.SampleRateHz = scenario == "rate" ? 2000 : 1000;
                                frame.Int16Planes = new[] { new short[length], new short[length] };
                                if (scenario == "fault") live.Store.TestBeforePublication = delegate { throw new InvalidOperationException("test writer fault"); };
                                dev.Emit(frame);
                            }
                        });
                    }
                    catch (InvalidOperationException) { refused = true; }
                    try { reader.Read(1); } catch (InvalidOperationException ex) { retired = ex.Message.Contains("retired"); }
                    bool aligned = a.EmitWireIndex == b.EmitWireIndex && a.SamplesEmitted == b.SamplesEmitted;
                    bool noRollback = a.EmitWireIndex >= 2 * chunk;
                    if (scenario != "gap" && scenario != "eviction") noRollback &= a.EmitWireIndex == 2 * chunk;
                    SelfTestHost.Check(injected && refused && retired && aligned && noRollback,
                        "aggregate rejects " + scenario + " after two chunks without cursor rollback");
                }
                finally { live.Store.TestBeforePublication = null; live.Dispose(); dev.Dispose(); }
            }

            var raceDevice = new FrameTestDevice();
            var raceSession = new PlanarLiveSession(raceDevice, SampleCodeFormat.Int16, new[] { 0 }, 524288, null,
                new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(raceSession, raceDevice, 0, "CH1", 1000);
                var reader = new PlanarSynchronizedReader(raceSession, new[] { source }, 1000);
                raceDevice.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 3 * chunk, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[3 * chunk] } });
                bool rejected = false, retired = false;
                try
                {
                    reader.ReadContiguous(3 * chunk, delegate(int part)
                    {
                        if (part == 2) reader.Read(1);
                    });
                }
                catch (InvalidOperationException) { rejected = true; }
                try { reader.Read(1); } catch (InvalidOperationException ex) { retired = ex.Message.Contains("retired"); }
                SelfTestHost.Check(rejected && retired && source.EmitWireIndex == 3 * chunk,
                    "aggregate test seam refuses reentry before borrowed scratch can be overwritten");
            }
            finally { raceSession.Dispose(); raceDevice.Dispose(); }
        }

        // Independent assembly oracle: preserve the earlier list-and-flatten
        // behavior to compare values, cursors and every metadata field.
        private static PlanarSynchronizedBlock ReferenceAggregate(PlanarSynchronizedReader reader, int count)
        {
            var parts = new List<PlanarSynchronizedBlock>();
            PlanarSynchronizedBlock first = null, last = null;
            int total = 0; bool estimated = false;
            while (total < count)
            {
                int request = Math.Min(PlanarAcquisitionStore.MaxSynchronizedDisplayPoints, count - total);
                var part = reader.Read(request);
                if (first == null) first = part;
                else if (part.Overflowed || part.SkippedSamples > 0 || part.SkippedGapEvents > 0
                    || (part.Count > 0 && part.StartG != first.StartG + total))
                    throw new InvalidOperationException("reference aggregate discontinuity");
                estimated |= part.Estimated; last = part;
                if (part.Count == 0) break;
                parts.Add(part); total += part.Count;
                if (part.Count < request || part.GapAfter) break;
            }
            if (parts.Count == 0) return first;
            if (parts.Count == 1) return new PlanarSynchronizedBlock(first.Planes, first.StartG,
                first.SkippedSamples, first.SkippedGapEvents, first.Overflowed, last.GapAfter, estimated, first.SampleRateHz);
            var planes = new double[first.Planes.Length][];
            for (int p = 0; p < planes.Length; p++)
            {
                planes[p] = new double[total]; int offset = 0;
                foreach (var part in parts) { Array.Copy(part.Planes[p], 0, planes[p], offset, part.Count); offset += part.Count; }
            }
            return new PlanarSynchronizedBlock(planes, first.StartG, first.SkippedSamples, first.SkippedGapEvents,
                first.Overflowed, last.GapAfter, estimated, first.SampleRateHz);
        }

        private static void CheckAggregateReferenceParity()
        {
            int chunk = PlanarAcquisitionStore.MaxSynchronizedDisplayPoints;
            foreach (int length in new[] { chunk, chunk + 1, 2 * chunk, 2 * chunk + 9, 5 * chunk + 33 })
            {
                var devA = new FrameTestDevice(); var devB = new FrameTestDevice();
                var liveA = new PlanarLiveSession(devA, SampleCodeFormat.Int16, new[] { 0, 1 }, 1048576, null, new[] { "CH1", "CH2" });
                var liveB = new PlanarLiveSession(devB, SampleCodeFormat.Int16, new[] { 0, 1 }, 1048576, null, new[] { "CH1", "CH2" });
                try
                {
                    var a0 = new PlanarChannelStreamSource(liveA, devA, 0, "CH1", 1000);
                    var a1 = new PlanarChannelStreamSource(liveA, devA, 1, "CH2", 1000);
                    var b0 = new PlanarChannelStreamSource(liveB, devB, 0, "CH1", 1000);
                    var b1 = new PlanarChannelStreamSource(liveB, devB, 1, "CH2", 1000);
                    var reader = new PlanarSynchronizedReader(liveA, new[] { a0, a1 }, 1000);
                    var reference = new PlanarSynchronizedReader(liveB, new[] { b0, b1 }, 1000);
                    var left = new short[length]; var right = new short[length];
                    for (int i = 0; i < length; i++) { left[i] = (short)(i % 2039); right[i] = (short)(-i % 2027); }
                    var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = length, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { left, right } };
                    devA.Emit(frame); devB.Emit(frame);
                    frame = new PlanarFrameGroup { FirstSampleIndex = length + 7, SampleCount = 4, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { 1, 2, 3, 4 }, new short[] { 11, 12, 13, 14 } } };
                    devA.Emit(frame); devB.Emit(frame);
                    bool ok = true;
                    for (int call = 0; call < 3; call++)
                    {
                        var actual = reader.ReadContiguous(6 * chunk);
                        var expected = ReferenceAggregate(reference, 6 * chunk);
                        ok &= actual.Count == expected.Count && actual.StartG == expected.StartG
                            && actual.SkippedSamples == expected.SkippedSamples && actual.SkippedGapEvents == expected.SkippedGapEvents
                            && actual.Overflowed == expected.Overflowed && actual.GapAfter == expected.GapAfter
                            && actual.Estimated == expected.Estimated && actual.SampleRateHz == expected.SampleRateHz
                            && a0.EmitWireIndex == b0.EmitWireIndex && a1.EmitWireIndex == b1.EmitWireIndex
                            && a0.SamplesEmitted == b0.SamplesEmitted && a1.SamplesEmitted == b1.SamplesEmitted
                            && a0.GapSamples == b0.GapSamples && a1.GapSamples == b1.GapSamples;
                        for (int p = 0; p < 2; p++)
                            for (int i = 0; i < Math.Min(actual.Count, expected.Count); i++) ok &= actual.Planes[p][i] == expected.Planes[p][i];
                    }
                    SelfTestHost.Check(ok, "aggregate reference parity across gap and dry tail, length=" + length);
                }
                finally { liveA.Dispose(); liveB.Dispose(); devA.Dispose(); devB.Dispose(); }
            }
        }

        private static void CheckSinglePlaneRateEpochReads()
        {
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            var map = ChannelLinearMap.Identity(16);
            Action<long, short[], double> append = delegate(long start, short[] data, double hz)
            {
                if (!store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = data.Length,
                    SampleRateHz = hz, Format = SampleCodeFormat.Int16, LinearMaps = new[] { map }, Int16Planes = new[] { data } }))
                    throw new InvalidOperationException("rate fixture append failed");
            };
            append(0, new short[] { 1, 2, 3, 4, 5 }, 1000);
            append(5, new short[] { 6, 7, 8, 9 }, 2000);
            append(11, new short[] { 10, 11, 12 }, 4000);
            var values = new double[20]; long cursor = -1, startG, skipped, published, remaining;
            int gaps; bool overflow, hole, estimated; double rate;
            int first = store.TryCopyNextContiguousCalibratedSegment(0, ref cursor, values, values.Length,
                out startG, out skipped, out gaps, out overflow, out hole, out rate, out estimated, out published, out remaining);
            bool ok = first == 5 && startG == 0 && cursor == 5 && rate == 1000 && !hole && remaining == 9
                && skipped == 0 && gaps == 0 && values[0] == 1 && values[4] == 5;
            int second = store.TryCopyNextContiguousCalibratedSegment(0, ref cursor, values, values.Length,
                out startG, out skipped, out gaps, out overflow, out hole, out rate, out estimated, out published, out remaining);
            ok &= second == 4 && startG == 5 && cursor == 9 && rate == 2000 && hole && remaining == 5
                && skipped == 0 && gaps == 0 && values[0] == 6 && values[3] == 9;
            int third = store.TryCopyNextContiguousCalibratedSegment(0, ref cursor, values, values.Length,
                out startG, out skipped, out gaps, out overflow, out hole, out rate, out estimated, out published, out remaining);
            ok &= third == 3 && startG == 11 && cursor == 14 && rate == 4000 && !hole && remaining == 0
                && skipped == 2 && gaps == 1 && values[0] == 10 && values[2] == 12;
            SelfTestHost.Check(ok, "single-plane copies stop at rate epochs and report the copied epoch rate",
                "counts=" + first + "/" + second + "/" + third + " final cursor=" + cursor + " rate=" + rate);

            var coincident = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            Action<long, double, short[]> add = delegate(long start, double hz, short[] data)
            {
                if (!coincident.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = data.Length,
                    SampleRateHz = hz, Format = SampleCodeFormat.Int16, LinearMaps = new[] { map }, Int16Planes = new[] { data } }))
                    throw new InvalidOperationException("coincident boundary fixture append failed");
            };
            add(0, 1000, new short[] { 1, 2, 3 });
            add(5, 2000, new short[] { 4, 5 });
            cursor = 0; bool rateEnd;
            int exact = coincident.TryCopyNextContiguousCalibratedSegment(0, ref cursor, values, 3,
                out startG, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out published, out remaining);
            bool edgeOk = exact == 3 && cursor == 3 && hole && rate == 1000;
            int after = coincident.TryCopyNextContiguousCalibratedSegment(0, ref cursor, values, 2,
                out startG, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out published, out remaining);
            edgeOk &= after == 2 && startG == 5 && skipped == 2 && gaps == 1 && rate == 2000 && cursor == 7;
            int dry = coincident.TryCopyNextContiguousCalibratedSegment(0, ref cursor, values, 2,
                out startG, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out published, out remaining);
            edgeOk &= dry == 0 && cursor == 7 && !hole && !rateEnd && remaining == 0;
            SelfTestHost.Check(edgeOk, "single-plane exact gap and dry boundaries retain gap semantics across rate change");
        }

        private static void CheckSinglePlaneRateParityAndSource()
        {
            foreach (SampleCodeFormat format in new[] { SampleCodeFormat.Int8, SampleCodeFormat.Int16, SampleCodeFormat.Float64 })
            {
                var store = new PlanarAcquisitionStore(1, format, 65536, null);
                var map = ChannelLinearMap.Identity(16); map.Slope = 0.5; map.Intercept = 2;
                long next = 0;
                for (int frameIndex = 0; frameIndex < 18; frameIndex++)
                {
                    if (frameIndex > 0 && frameIndex % 4 == 0) next += 3;
                    int length = 1 + (frameIndex * 7) % 13;
                    var group = new PlanarFrameGroup { FirstSampleIndex = next, SampleCount = length,
                        SampleRateHz = 1000 * (1 + frameIndex / 3), Format = format, LinearMaps = new[] { map },
                        SampleIndexEstimated = frameIndex == 15 };
                    if (format == SampleCodeFormat.Int8)
                    {
                        var a = new sbyte[length]; for (int i = 0; i < length; i++) a[i] = (sbyte)((next + i) % 100);
                        group.Int8Planes = new[] { a };
                    }
                    else if (format == SampleCodeFormat.Int16)
                    {
                        var a = new short[length]; for (int i = 0; i < length; i++) a[i] = (short)((next + i) % 1000);
                        group.Int16Planes = new[] { a };
                    }
                    else
                    {
                        var a = new double[length]; for (int i = 0; i < length; i++) a[i] = (next + i) * 0.125;
                        group.Float64Planes = new[] { a };
                    }
                    if (!store.AppendFrameGroup(group)) throw new InvalidOperationException("rate parity append failed");
                    next += length;
                }
                var snapshot = store.CaptureSnapshot(); long cursor = -1, syncCursor = -1;
                var aBuf = new double[19]; var bBuf = new[] { new double[19] };
                bool ok = true; int boundaries = 0, holes = 0;
                for (int i = 0; i < 200; i++)
                {
                    int max = 1 + i * 11 % 19;
                    long aStart, aSkip, aPub, remaining, bStart, bSkip, bPub;
                    int aGaps, bGaps; bool aOverflow, aHole, aRateEnd, aEstimated, bOverflow, bHole, bEstimated;
                    double aRate, bRate;
                    int aCount = store.TryCopyNextContiguousCalibratedSegment(0, ref cursor, aBuf, max,
                        out aStart, out aSkip, out aGaps, out aOverflow, out aHole, out aRateEnd,
                        out aRate, out aEstimated, out aPub, out remaining);
                    int bCount = store.TryCopySynchronizedContiguousSegment(ref syncCursor, bBuf, max,
                        out bStart, out bSkip, out bGaps, out bOverflow, out bHole, out bRate, out bEstimated, out bPub);
                    ok &= aCount == bCount && cursor == syncCursor && aSkip == bSkip && aGaps == bGaps
                        && aOverflow == bOverflow && aHole == bHole && aEstimated == bEstimated && aPub == bPub
                        && remaining == Math.Max(0, aPub - cursor);
                    if (aCount > 0)
                    {
                        TimeAxisBreak segment; long rateEnd;
                        ok &= snapshot.TimeAxis.TryGetSegmentSpanAt(aStart, out segment, out rateEnd)
                            && aStart == bStart && Math.Abs(aRate - bRate) < 1e-8
                            && aRateEnd == (rateEnd != long.MaxValue && cursor == rateEnd);
                        for (int j = 0; j < aCount; j++) ok &= aBuf[j] == bBuf[0][j];
                        if (aRateEnd) boundaries++;
                        if (aHole) holes++;
                    }
                    else break;
                }
                SelfTestHost.Check(ok && cursor == next && boundaries > 0 && holes > 0,
                    "single-plane rate/gap/estimated parity with synchronized path for " + format,
                    "cursor=" + cursor + " expected=" + next + " boundaries=" + boundaries + " holes=" + holes);
            }

            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var source = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var group = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 3, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[] { 1, 2, 3 } } };
                device.Emit(group);
                group.FirstSampleIndex = 3; group.SampleRateHz = 2000; group.Int16Planes = new[] { new short[] { 4, 5, 6 } };
                device.Emit(group);
                group.FirstSampleIndex = 8; group.Int16Planes = new[] { new short[] { 7, 8, 9 } };
                device.Emit(group);
                long start; bool gapEnd, rateEnd; double rate; var buffer = new double[10];
                int n1 = source.GenerateIntoRateSegment(buffer, 10, out start, out gapEnd, out rateEnd, out rate);
                bool ok = n1 == 3 && start == 0 && !gapEnd && rateEnd && rate == 1000
                    && source.SampleRateHz == 2000 && source.IndexIntegrityAnomaly && !source.WireIndexApproximatelyVerified;
                int n2 = source.GenerateIntoRateSegment(buffer, 10, out start, out gapEnd, out rateEnd, out rate);
                ok &= n2 == 3 && start == 3 && gapEnd && !rateEnd && rate == 2000;
                int n3 = source.GenerateIntoRateSegment(buffer, 10, out start, out gapEnd, out rateEnd, out rate);
                ok &= n3 == 3 && start == 8 && !gapEnd && !rateEnd && rate == 2000
                    && source.EmitWireIndex == 11 && source.SamplesEmitted == 9 && source.GapSamples == 2 && source.GapCount == 1;
                source.Reset();
                ok &= source.WireIndexApproximatelyVerified && source.EmitWireIndex == 11;
                SelfTestHost.Check(ok, "planar source exposes historical block rate and separate gap/rate flags");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckDirectProcessingGroupBoundaries()
        {
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
                AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            foreach (int d in new[] { 1, 3, 4 })
            {
                // Three decimated values: the pair modes cannot consume the
                // third value until another one arrives, even when their
                // output rate remains rawRate / D (unlike HighRes).
                int rawCount = 3 * d;
                long step = PlanarConditioningTracker.RawSamplesPerProcessingGroup(mode, d);
                int usable = rawCount / (int)step * (int)step;
                var raw = new double[rawCount];
                for (int i = 0; i < raw.Length; i++) raw[i] = i + 1;
                var output = new double[rawCount]; int outCount;
                PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(raw, usable, mode, d, 4, output, out outCount);
                long outputSpan = PlanarConditioningTracker.RawSamplesPerOutputSample(mode, d);
                bool ok = outCount * outputSpan == usable && rawCount - usable < step;
                SelfTestHost.Check(ok, "direct " + mode + " D=" + d + " consumes only whole processing groups",
                    "usable=" + usable + " output=" + outCount + " output span=" + outputSpan + " step=" + step);
                long aligned = 2L * outputSpan;
                bool grid = PlanarConditioningTracker.ExactOutputGridIndexOrUnknown(aligned, mode, d) == 2
                    && PlanarConditioningTracker.ExactOutputGridIndexOrUnknown(-1, mode, d) == -1
                    && (outputSpan == 1 || PlanarConditioningTracker.ExactOutputGridIndexOrUnknown(aligned + 1, mode, d) == -1);
                SelfTestHost.Check(grid, "direct " + mode + " D=" + d + " only names an exactly aligned output grid");
            }
            SelfTestHost.Check(PlanarConditioningTracker.RawSamplesPerOutputSample(AcquireMode.HighRes, int.MaxValue) == 2L * int.MaxValue
                && PlanarConditioningTracker.RawSamplesPerProcessingGroup(AcquireMode.PeakDetect, int.MaxValue) == 2L * int.MaxValue,
                "direct rate and processing geometry widen before multiplication");

            foreach (AcquireMode mode in new[] { AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Envelope })
            foreach (int d in new[] { 1, 3 })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                Action<long, int> append = delegate(long start, int count)
                {
                    var a = new short[count]; for (int i = 0; i < count; i++) a[i] = (short)(start + i + 1);
                    if (!store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = count,
                        SampleRateHz = 1000, Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { a } })) throw new InvalidOperationException("group fixture append failed");
                };
                var raw = new double[32]; var output = new double[32];
                long cursor = -1, startG, skipped, pub, remaining; int gaps;
                bool overflow, hole, rateEnd, estimated; double rate;
                append(0, 3 * d);
                int first = store.TryCopyNextContiguousCalibratedSegment(0, ref cursor, raw, raw.Length,
                    out startG, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out pub, out remaining);
                int span = (int)PlanarConditioningTracker.RawSamplesPerProcessingGroup(mode, d);
                int usable = first / span * span, n1;
                if (!hole && !rateEnd && first > usable) cursor = startG + usable;
                PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(raw, usable, mode, d, 4, output, out n1);
                bool ok = first == 3 * d && cursor == 2 * d && raw[0] == 1;
                append(3 * d, d);
                int second = store.TryCopyNextContiguousCalibratedSegment(0, ref cursor, raw, raw.Length,
                    out startG, out skipped, out gaps, out overflow, out hole, out rateEnd, out rate, out estimated, out pub, out remaining);
                int n2;
                PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(raw, second, mode, d, 4, output, out n2);
                ok &= second == 2 * d && startG == 2 * d && cursor == 4 * d && raw[0] == 2 * d + 1
                    && n1 == (mode == AcquireMode.HighRes ? 1 : 2) && n2 == n1;
                SelfTestHost.Check(ok, "store and direct " + mode + " D=" + d + " retain a partial pair until append");
            }
        }

        private static void CheckConditionedWindowFiniteCountIsNotLength()
        {
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
            var map = ChannelLinearMap.Identity(16);
            var values = new[] { 1.0, double.NaN, 3.0, 4.0, double.PositiveInfinity, 6.0 };
            if (!store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = values.Length,
                SampleRateHz = 1000, Format = SampleCodeFormat.Float64, LinearMaps = new[] { map },
                Float64Planes = new[] { values } })) throw new InvalidOperationException("nonfinite fixture append failed");
            var raw = new double[6]; bool warmed;
            int finite = PlanarConditioningTracker.ReadConditionedWindow(store, 0, 0, 6, map, false, 1000, raw, 0, out warmed);
            var output = new double[6]; int count;
            PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(raw, raw.Length, AcquireMode.Sample, 1, 1, output, out count);
            bool ok = finite == 4 && warmed && count == 6 && output[0] == 1 && double.IsNaN(output[1])
                && output[2] == 3 && output[3] == 4 && double.IsNaN(output[4]) && output[5] == 6;
            var mapPlot = new PersistenceMap(6, 10, 0, 10);
            mapPlot.AddWindow(output);
            ok &= mapPlot.TotalHits == 4 && mapPlot.DroppedSamples == 2;
            SelfTestHost.Check(ok, "conditioned finite count is not a prefix: preserve NaNs and the valid suffix");
        }

        private static void CheckSynchronizedTriggerReadEpochs()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 0, 1, 2, 3 }, new short[] { 10, 11, 12, 13 } }
                };
                device.Emit(frame);
                frame.FirstSampleIndex = 4; frame.SampleRateHz = 2000;
                frame.Int16Planes = new[] { new short[] { 4, 5, 6, 7 }, new short[] { 14, 15, 16, 17 } };
                device.Emit(frame);
                frame.FirstSampleIndex = 12; frame.SampleIndexEstimated = true;
                frame.Int16Planes = new[] { new short[] { 12, 13, 14, 15 }, new short[] { 22, 23, 24, 25 } };
                device.Emit(frame);
                bool exactParity = CompareOwnedSynchronizedCopies(session.Store, -1, new[] { 8, 8, 8, 8 })
                    && CompareOwnedSynchronizedCopies(session.Store, 6, new[] { 1, 8, 8 })
                    && CompareOwnedSynchronizedCopies(session.Store, 9, new[] { 8, 8 })
                    && CompareOwnedSynchronizedCopies(session.Store, 16, new[] { 8 });
                SelfTestHost.Check(exactParity, "exact owned store copies match supplied-buffer metadata across rate boundaries, gaps and empty tails");
                var values = new[] { new double[8], new double[8] };
                long cursor = 0, start, missing, published; int gaps; bool overflow, hole, estimated; double rate;
                int first = session.Store.TryCopySynchronizedContiguousSegment(ref cursor, values, 8,
                    out start, out missing, out gaps, out overflow, out hole, out rate, out estimated, out published);
                bool ok = first == 4 && start == 0 && cursor == 4 && rate == 1000 && !hole && !overflow
                    && values[0][3] == 3 && values[1][3] == 13;
                int second = session.Store.TryCopySynchronizedContiguousSegment(ref cursor, values, 8,
                    out start, out missing, out gaps, out overflow, out hole, out rate, out estimated, out published);
                ok &= second == 4 && start == 4 && cursor == 8 && rate == 2000 && hole && !overflow
                    && values[0][3] == 7 && values[1][3] == 17;
                int third = session.Store.TryCopySynchronizedContiguousSegment(ref cursor, values, 8,
                    out start, out missing, out gaps, out overflow, out hole, out rate, out estimated, out published);
                ok &= third == 4 && start == 12 && cursor == 16 && rate == 2000 && !hole && !overflow
                    && missing == 4 && gaps == 1 && values[0][0] == 12 && values[1][0] == 22;
                long aliasCursor = 0;
                int aliased = session.Store.TryCopySynchronizedContiguousSegment(ref aliasCursor,
                    new[] { values[0], values[0] }, 8, out start, out missing, out gaps, out overflow,
                    out hole, out rate, out estimated, out published);
                ok &= aliased == 0 && aliasCursor == 0;
                SelfTestHost.Check(ok, "synchronized planar segments preserve rate epochs, gaps and distinct plane buffers");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        // Compare the new exact-owned path with the pre-existing public
        // destination-buffer primitive using independent logical cursors.
        private static bool CompareOwnedSynchronizedCopies(PlanarAcquisitionStore store, long initial, int[] requests)
        {
            long a = initial, b = initial;
            foreach (int size in requests)
            {
                var reference = new double[store.ChannelCount][];
                for (int p = 0; p < reference.Length; p++) reference[p] = new double[size];
                long startA, startB, skipA, skipB, pubA, pubB;
                int gapsA, gapsB; bool overflowA, overflowB, holeA, holeB, estimateA, estimateB;
                double rateA, rateB; double[][] exact;
                int countA = store.TryCopySynchronizedContiguousSegment(ref a, reference, size,
                    out startA, out skipA, out gapsA, out overflowA, out holeA, out rateA, out estimateA, out pubA);
                int countB = store.CopySynchronizedContiguousSegmentOwned(ref b, size, out exact,
                    out startB, out skipB, out gapsB, out overflowB, out holeB, out rateB, out estimateB, out pubB);
                if (countA != countB || a != b || startA != startB || skipA != skipB || gapsA != gapsB
                    || overflowA != overflowB || holeA != holeB || rateA != rateB || estimateA != estimateB
                    || pubA != pubB || exact.Length != reference.Length) return false;
                for (int p = 0; p < exact.Length; p++)
                {
                    if (exact[p].Length != countA) return false;
                    if (countA > 0 && p > 0 && object.ReferenceEquals(exact[p], exact[p - 1])) return false;
                    for (int i = 0; i < countA; i++)
                        if (exact[p][i] != reference[p][i]) return false;
                }
            }
            return true;
        }

        private static void CheckDirectPlanarEdgeHighIndex()
        {
            long first = long.MaxValue - 10;
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            bool ok = store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = first, SampleCount = 10, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                Int16Planes = new[] { new short[] { -4, -3, -2, -1, 1, 2, 3, 4, 5, 6 } }
            });
            long search = -1, trigger; double rate; bool estimated, overflow;
            var output = new[] { new double[5] };
            int hit = store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                0, 0, 0, 2, 3, 4096, new ChannelLinearMap[1], output,
                out trigger, out rate, out estimated, out overflow, true);
            ok &= hit == 1 && trigger == first + 4 && rate == 1000 && !overflow
                && SamplesMatch(output[0], new double[] { -2, -1, 1, 2, 3 });

            var gapStore = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            ok &= gapStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = first, SampleCount = 4, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                Int16Planes = new[] { new short[] { -4, -3, -2, -1 } }
            });
            ok &= gapStore.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = long.MaxValue - 2, SampleCount = 1, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                Int16Planes = new[] { new short[] { 1 } }
            });
            search = -1;
            int gapScan = gapStore.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                0, 0, 0, 3, 1, 4096, new ChannelLinearMap[1], new[] { new double[4] },
                out trigger, out rate, out estimated, out overflow, true);
            ok &= gapScan == 0 && search == long.MaxValue;
            SelfTestHost.Check(ok, "direct planar edge scans high device indices without wrapping page, scan or gap bounds");
        }

        private static void CheckDirectPlanarEdgeRateBoundary()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null,
                new string[] { "CH1" });
            try
            {
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -3, -1, 1, 2, 3, 4, -1 } }
                };
                device.Emit(frame);
                frame.FirstSampleIndex = 8; frame.SampleRateHz = 2000;
                frame.Int16Planes = new[] { new short[] { 1, 2, 3, 1, -1, 1, 2, 3 } };
                device.Emit(frame);
                long search = -1, trigger; double rate; bool estimated, overflow;
                var maps = new ChannelLinearMap[1]; var windows = new double[][] { new double[4] };
                int first = session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                    0, 0, 0, 2, 2, 128, maps, windows, out trigger, out rate, out estimated, out overflow, true);
                bool ok = first == 1 && trigger == 3 && Math.Abs(rate - 1000) < 1e-9;
                int second = session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                    0, 0, 0, 2, 2, 128, maps, windows, out trigger, out rate, out estimated, out overflow, true);
                ok &= second == 1 && trigger == 13 && Math.Abs(rate - 2000) < 1e-9
                    && session.Store.RateTransitionsAccepted == 1;
                SelfTestHost.Check(ok, "direct planar edge refuses a window across a rate break and reports its own segment rate");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckDirectPlanarEdgeParity()
        {
            short[] signal = { -4, -3, -2, -1, -2, -1, 0, 1, 2, 3, 4, 3, 2, 1, 0, -1, -2, -3 };
            short[] companion = { 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27 };
            bool all = true;
            foreach (int chunk in new[] { 2, 3, 5 })
            foreach (TriggerEdge edge in new[] { TriggerEdge.Rising, TriggerEdge.Falling, TriggerEdge.Both })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null,
                    new string[] { "CH1", "CH2" });
                try
                {
                    var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                    var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                    device.Emit(new PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = signal.Length, SampleRateHz = 1000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new string[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { signal, companion }
                    });
                    int edgeMode = edge == TriggerEdge.Falling ? 1 : (edge == TriggerEdge.Both ? 2 : 0);
                    long search = -1, trigger = -1; double rate; bool estimated, overflow;
                    var windows = new double[][] { new double[7], new double[7] };
                    int scan = 0;
                    for (int i = 0; i < signal.Length && scan == 0; i++)
                        scan = session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                            0.5, 0, edgeMode, 3, 4, chunk, new ChannelLinearMap[2], windows,
                            out trigger, out rate, out estimated, out overflow, true);
                    long expected = edge == TriggerEdge.Falling ? 14 : 7;
                    bool ok = scan == 1 && trigger == expected;
                    for (int i = 0; i < 7 && ok; i++)
                        ok &= windows[0][i] == signal[(int)expected - 3 + i]
                            && windows[1][i] == companion[(int)expected - 3 + i];
                    long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                    var legacy = TriggeredAcquisition.CaptureMulti(new ISampleSource[] { a, b }, 0,
                        0.5, edge, 3, 4, chunk, delegate { return DateTime.UtcNow.Ticks > deadline; }, true);
                    ok &= legacy.Triggered && legacy.TriggerIndexInWindow == 3 && legacy.TriggerAbsoluteIndex == expected
                        && legacy.Windows[0].Length == 7 && legacy.Windows[1].Length == 7;
                    if (ok)
                        for (int i = 0; i < 7; i++) ok &= legacy.Windows[0][i] == windows[0][i] && legacy.Windows[1][i] == windows[1][i];
                    all &= ok;
                }
                finally { session.Dispose(); device.Dispose(); }
            }
            SelfTestHost.Check(all, "direct planar edge scan matches deterministic oracle and indexed legacy capture across chunk boundaries");
        }

        private static void CheckDirectPlanarTriggerCurrentMap()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null,
                new string[] { "CH1" });
            try
            {
                var map = ChannelLinearMap.Identity(16); map.Slope = 0.1;
                var frame = new PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 11, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new string[] { "CH1" },
                    LinearMaps = new ChannelLinearMap[] { map },
                    Int16Planes = new short[][] { new short[] { -4, -3, -2, -1, 0, 1, 2, 3, 4, 5, 6 } }
                };
                var outMaps = new ChannelLinearMap[1];
                var windows = new double[][] { new double[4] };
                long search = -1, trigger; double rate; bool estimated, overflow;
                int before = session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                    0.15, 0, 0, 2, 2, 128, outMaps, windows, out trigger, out rate, out estimated, out overflow, true);
                device.Emit(frame);
                search = -1;
                int first = session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                    0.15, 0, 0, 2, 2, 128, outMaps, windows, out trigger, out rate, out estimated, out overflow, true);
                bool ok = before == 0 && first == 1 && trigger == 6 && Math.Abs(windows[0][2] - 0.2) < 1e-12;
                search = -1;
                int explicitMap = session.Store.TryScanEdgeTriggerWindow(0, ref search, ChannelLinearMap.Identity(16),
                    0.15, 0, 0, 2, 2, 128, outMaps, windows, out trigger, out rate, out estimated, out overflow);
                ok &= explicitMap == 1 && trigger == 5;
                map.Slope = 0.2; frame.FirstSampleIndex = 11; frame.LinearMaps[0] = map;
                device.Emit(frame);
                search = -1;
                int second = session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                    0.15, 0, 0, 2, 2, 128, outMaps, windows, out trigger, out rate, out estimated, out overflow, true);
                ok &= second == 1 && trigger == 16 && session.Store.CalibrationTransitions == 1
                    && Math.Abs(windows[0][2] - 0.2) < 1e-12;
                search = 7; // retired by the calibration transition at index 11
                int afterRetire = session.Store.TryScanEdgeTriggerWindow(0, ref search, default(ChannelLinearMap),
                    0.15, 0, 0, 2, 2, 128, outMaps, windows, out trigger, out rate, out estimated, out overflow, true);
                ok &= afterRetire == 1 && overflow && trigger == 16;
                SelfTestHost.Check(ok, "direct planar trigger scans with current calibration and reports retired search positions");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarTriggered()
        {
            bool ok = true;
            foreach (SampleCodeFormat format in new[] { SampleCodeFormat.Int8, SampleCodeFormat.Int16, SampleCodeFormat.Float64 })
            {
                var device = new SyntheticCounterDevice(format, SyntheticWaveformKind.Sine, false);
                device.SignalFrequencyHz = 25; device.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                device.Configure(req);
                var session = new PlanarLiveSession(device, format, new int[] { 0, 1 }, 65536, null,
                    new string[] { "CH1", "CH2" });
                var p0 = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var p1 = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                device.Start(); device.PushBurst(256); device.Stop();
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(3).Ticks;
                Func<bool> cancel = delegate { return DateTime.UtcNow.Ticks > deadline; };
                var planar = TriggeredAcquisition.CaptureMulti(new ISampleSource[] { p0, p1 }, 0,
                    0.2, TriggerEdge.Rising, 8, 16, 8, cancel, true);
                ok = ok && planar.Triggered && planar.VerifiedWirePair
                    && planar.Windows[0] != null && planar.Windows[1] != null
                    && planar.Windows[0].Length == 24 && planar.Windows[1].Length == 24
                    && planar.TriggerAbsoluteIndex >= 8 && planar.TriggerAbsoluteIndex < 256;
                if (ok)
                {
                    long winStart = planar.TriggerAbsoluteIndex - planar.TriggerIndexInWindow;
                    for (int ch = 0; ch < 2; ch++)
                    {
                        ChannelLinearMap map = session.Store.GetHardwareMap(ch);
                        for (int i = 0; i < planar.Windows[ch].Length; i++)
                        {
                            double raw;
                            ok = ok && session.Store.TryReadRawSample(ch, winStart + i, out raw)
                                && Math.Abs(planar.Windows[ch][i] - map.MapValue(raw)) < 1e-12;
                        }
                    }
                }
                session.Dispose(); device.Dispose();
            }
            SelfTestHost.Check(ok, "planar-backed indexed taps match store calibrated two-channel triggered captures");
        }

        private static void CheckMixedWidthPlanar()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null,
                new string[] { "CH1" }, true);
            var tap = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
            var smallMap = ChannelLinearMap.Identity(8); smallMap.Slope = 0.25; smallMap.Intercept = 2;
            var wideMap = smallMap; wideMap.Slope /= 256;
            var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int8, ChannelIds = new string[] { "CH1" },
                LinearMaps = new ChannelLinearMap[] { smallMap }, Int16ContainsSignedByteCodes = true,
                Int16Planes = new short[][] { new short[] { -2, 3 } } };
            device.Emit(frame);
            frame.FirstSampleIndex = 2; frame.Format = SampleCodeFormat.Int16;
            frame.Int16Planes = new short[][] { new short[] { -512, 768 } };
            frame.LinearMaps = new ChannelLinearMap[] { wideMap }; device.Emit(frame);
            frame.FirstSampleIndex = 4; frame.Format = SampleCodeFormat.Int8; frame.SampleCount = 1;
            frame.Int16ContainsSignedByteCodes = true; frame.Int16Planes = new short[][] { new short[] { 128 } };
            frame.LinearMaps = new ChannelLinearMap[] { smallMap }; device.Emit(frame);
            frame.FirstSampleIndex = 5; frame.Int16ContainsSignedByteCodes = false;
            frame.Int16Planes = new short[][] { new short[] { -512 } }; frame.LinearMaps = new ChannelLinearMap[] { wideMap };
            device.Emit(frame);
            long first, next; var a = tap.GenerateWireSegment(10, out first); var b = tap.GenerateWireSegment(10, out next);
            bool ok = first == 0 && next == 5 && a.Length == 4 && b.Length == 1 && tap.GapSamples == 1
                && a[0] == 1.5 && a[1] == 2.75 && a[2] == 1.5 && a[3] == 2.75 && b[0] == 1.5
                && session.RejectedFrames == 1
                && session.Store.CalibrationTransitions == 0 && session.FaultCount == 0
                && tap.IndexIntegrityAnomaly;
            session.Dispose();
            SelfTestHost.Check(ok, "mixed 8/16-bit frames normalize losslessly and malformed byte codes remain gaps");
        }

        private static void CheckNormalizedByteRecording()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-byte-normalized-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null,
                    new string[] { "CH1" }, true);
                var tap = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var rec = new DeepRecordStream(path, 1, 1000, 100, true);
                session.AttachDeepRecorder(rec, null);
                var map = ChannelLinearMap.Identity(8); map.Slope = 0.25; map.Intercept = 2;
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    SampleIndexEstimated = true, Format = SampleCodeFormat.Int8, ChannelIds = new string[] { "CH1" },
                    LinearMaps = new ChannelLinearMap[] { map },
                    Int8Planes = new sbyte[][] { new sbyte[] { -128, -1, 0, 127 } },
                    Int16Planes = new short[][] { new short[] { 99, 99, 99, 99 } } };
                device.Emit(frame);
                frame.FirstSampleIndex = 4; frame.Int8Planes = null; frame.Int16ContainsSignedByteCodes = true;
                frame.Int16Planes = new short[][] { new short[] { -128, -1, 0, 127 } }; device.Emit(frame);
                frame.FirstSampleIndex = 8; frame.Int16ContainsSignedByteCodes = false;
                frame.Int16Planes = new short[][] { new short[] { -32768, -256, 0, 32512 } };
                map.Slope /= 256; frame.LinearMaps[0] = map; device.Emit(frame);
                frame.FirstSampleIndex = 12; frame.Int16Planes = new short[][] { new short[] { -32767, -256, 0, 32512 } };
                device.Emit(frame);
                long first;
                double[] samples = tap.GenerateWireSegment(32, out first);
                session.Dispose();
                ok = rec.Close() && rec.WrittenSamples == 12 && rec.Holes == 0 && first == 0 && samples.Length == 12
                    && session.IngestedFrames == 3 && session.RejectedFrames == 1 && session.FaultCount == 0
                    && session.Store.CalibrationTransitions == 0;
                double[] expected = { -30, 1.75, 2, 33.75 };
                for (int i = 0; i < samples.Length; i++) ok = ok && samples[i] == expected[i % 4];
                long read = 0;
                DeepRecordStream.ReadApproximateChunks(path, delegate(int ch, long start, double[] values, int count)
                {
                    if (ch != 0 || start != read) ok = false;
                    for (int i = 0; i < count; i++) { if (values[i] != expected[(int)(read % 4)]) ok = false; read++; }
                });
                ok = ok && read == 12;
                rec.Dispose(); device.Dispose();
            }
            finally { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { ok = false; } }
            SelfTestHost.Check(ok, "byte normalization writes store pages directly and keeps tap and raw recorder calibration and precedence");
        }

        private static bool SamplesMatch(double[] a, double[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (double.IsNaN(a[i]) && double.IsNaN(b[i])) continue;
                if (double.IsNaN(a[i]) || double.IsNaN(b[i]) || Math.Abs(a[i] - b[i]) > 1e-12) return false;
            }
            return true;
        }

        private static void CheckPlanarConditioning()
        {
            bool ok = true;
            foreach (ChannelCoupling coupling in new[] { ChannelCoupling.DC, ChannelCoupling.AC, ChannelCoupling.GND })
            foreach (bool bw in new[] { false, true })
            {
                var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.Sine, false);
                device.SignalFrequencyHz = 1000000; device.Open();
                var request = new AcquisitionRequest { SampleRateHz = 100000000 };
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" }); device.Configure(request);
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null);
                var planar = new PlanarChannelStreamSource(session, device, 0, "CH1", 100000000);
                var pc = new ScopeChannel(); var lc = new ScopeChannel();
                pc.Configure(10, coupling, bw, true, 2, 0.3); lc.Configure(10, coupling, bw, true, 2, 0.3);
                pc.SetSampleRate(100000000); lc.SetSampleRate(100000000);
                var pp = new ScopeAcquisition.StreamPairs(); var lp = new ScopeAcquisition.StreamPairs();
                var pa = new ScopeAcquisition.StreamAverager(4); var la = new ScopeAcquisition.StreamAverager(4);
                var pe = new ScopeAcquisition.StreamEnvelope(4); var le = new ScopeAcquisition.StreamEnvelope(4);
                device.Start();
                long offset = 0;
                foreach (int n in new[] { 63, 67, 71 })
                {
                    device.PushBurst(n);
                    ChannelLinearMap map0 = session.Store.GetHardwareMap(0);
                    long ip;
                    double[] a = planar.GenerateWireSegment(n, out ip);
                    var b = new double[n];
                    for (int i = 0; i < n; i++)
                    {
                        double raw;
                        if (!session.Store.TryReadRawSample(0, offset + i, out raw))
                        {
                            ok = false;
                            break;
                        }
                        b[i] = map0.MapValue(raw);
                    }
                    a = pc.Process(a); b = lc.Process(b);
                    ok = ok && ip == offset && a.Length == n && SamplesMatch(a, b)
                        && SamplesMatch(pp.Process(a, AcquireMode.HighRes), lp.Process(b, AcquireMode.HighRes))
                        && SamplesMatch(pa.Process(a), la.Process(b)) && SamplesMatch(pe.Process(a), le.Process(b));
                    offset += n;
                }
                device.Stop(); session.Dispose(); device.Dispose();
            }
            SelfTestHost.Check(ok, "planar-backed stream values preserve existing DC/AC/GND, BW, invert and streaming acquisition processing");
        }

        private static void CheckConditioningEpochIsolation()
        {
            foreach (double rate in new[] { 1000.0, 100000.0 })
            foreach (string scenario in new[] { "reset-same", "reset-long", "store-swap", "plane-swap", "calibration", "rate-boundary", "gap" })
            {
                var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
                var other = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
                var tracker = new PlanarConditioningTracker();
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                Action<PlanarAcquisitionStore, long, int, short, short, double, ChannelLinearMap[]> append =
                    delegate(PlanarAcquisitionStore target, long start, int length, short left, short right, double hz, ChannelLinearMap[] maps)
                {
                    var a = new short[length]; var b = new short[length];
                    for (int i = 0; i < length; i++) { a[i] = left; b[i] = right; }
                    if (!target.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = length,
                        SampleRateHz = hz, Format = SampleCodeFormat.Int16, LinearMaps = maps, Int16Planes = new[] { a, b } }))
                        throw new InvalidOperationException("conditioning fixture append failed");
                };
                var maps0 = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
                append(store, 0, 8, 100, 200, rate, maps0);
                var initial = tracker.UpdateAndGetDisplayMap(store, 0, channel);
                bool ok = initial.IsValid && Math.Abs(tracker.DcBaselinePreInvert - 100) < 1e-8;
                var targetStore = store; int plane = 0; double expected = 200;
                if (scenario == "reset-same" || scenario == "reset-long")
                {
                    store.Reset(true);
                    append(store, 0, scenario == "reset-long" ? 16 : 8, 200, 300, rate, maps0);
                }
                else if (scenario == "store-swap")
                {
                    append(other, 0, 8, 200, 300, rate, maps0); targetStore = other;
                }
                else if (scenario == "plane-swap") plane = 1;
                else if (scenario == "calibration")
                {
                    var nextMap = ChannelLinearMap.Identity(16); nextMap.Slope = 2;
                    store.SetHardwareMap(0, nextMap);
                    append(store, 8, 8, 200, 300, rate, null); expected = 400;
                }
                else if (scenario == "rate-boundary") append(store, 8, 8, 200, 300, rate * 2, maps0);
                else append(store, 11, 8, 200, 300, rate, maps0);
                var actual = tracker.UpdateAndGetDisplayMap(targetStore, plane, channel);
                ok &= actual.IsValid && Math.Abs(tracker.DcBaselinePreInvert - expected) < 1e-8
                    && Math.Abs(actual.MapValue(200)) < 1e-8;
                SelfTestHost.Check(ok, "direct AC baseline isolates " + scenario + " at rate " + rate,
                    "baseline=" + tracker.DcBaselinePreInvert + " expected=" + expected + " mapped=" + actual.MapValue(200));
            }
        }

        private static void CheckConditioningFrontendBoundary()
        {
            foreach (double sampleRate in new[] { 1000.0, 100000.0 })
            foreach (bool frozen in new[] { false, true })
            foreach (string change in new[] { "probe", "scale", "offset", "channel", "dc-ac", "gnd-ac" })
            foreach (bool append in new[] { false, true })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                Action<long, short> emit = delegate(long first, short value) { var data = new short[64];
                    for (int i = 0; i < data.Length; i++) data[i] = value;
                    store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 64, SampleRateHz = sampleRate,
                        Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } }); };
                emit(0, 100); var tracker = new PlanarConditioningTracker(); var channel = new ScopeChannel();
                channel.Configure(1, ChannelCoupling.AC, false, false);
                Func<PlanarConditioningTracker, ScopeChannel, ChannelLinearMap> read = delegate(PlanarConditioningTracker t, ScopeChannel ch) {
                    if (!frozen) return t.UpdateAndGetDisplayMap(store, 0, ch);
                    ChannelLinearMap hw; long cal, rates;
                    var boundary = store.CaptureConditioningBoundary(0, out hw, out cal, out rates);
                    return t.UpdateAndGetDisplayMapAtBoundary(store, 0, ch, boundary, cal, rates, boundary.PublishedG, sampleRate); };
                bool initialValid = read(tracker, channel).IsValid;
                if (change == "probe") channel.Configure(10, ChannelCoupling.AC, false, false);
                else if (change == "scale") channel.Configure(1, ChannelCoupling.AC, false, false, 3, 0);
                else if (change == "offset") channel.Configure(1, ChannelCoupling.AC, false, false, 1, 37);
                else if (change == "channel") { channel = new ScopeChannel(); channel.Configure(10, ChannelCoupling.AC, false, false); }
                else
                {
                    channel.Configure(1, change == "dc-ac" ? ChannelCoupling.DC : ChannelCoupling.GND, false, false);
                    read(tracker, channel); channel.Configure(1, ChannelCoupling.AC, false, false);
                }
                if (append) emit(64, 200);
                var map = read(tracker, channel);
                // Independent two-constant oracle. At both chosen rates the
                // entire 128-sample lookback is retained; the high-rate
                // approximation uses two 64-sample block means.
                double gain = change == "probe" || change == "channel" ? 10 : change == "scale" ? 3 : 1;
                double offset = change == "offset" ? 37 : 0;
                double baseline = 100 * gain + offset;
                if (append) baseline = (200 * gain + offset) - 100 * gain * Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz * 64 / sampleRate);
                double a = map.MapValue(100), b = 100 * gain + offset - baseline;
                bool ok = initialValid && map.IsValid && Math.Abs(a - b) < 1e-8
                    && Math.Abs(tracker.DcBaselinePreInvert - baseline) < 1e-8;
                SelfTestHost.Check(ok, "Direct AC frontend epoch " + change + " frozen=" + frozen + " append=" + append + " fs=" + sampleRate,
                    "actual=" + a + " expected=" + b + " baseline=" + tracker.DcBaselinePreInvert + "/" + baseline);
            }
        }

        // Regression for the 2026-12-09 bench (3 MS/s rolling run, retention
        // past the first second): eviction advances the store's retention
        // frontier continuously once the ring fills. A conditioning boundary
        // captured an instant earlier must not be invalidated merely because
        // that frontier moved — his report showed CH2/CH3 (checked later in
        // each pass) intermittently refused while CH1 (checked first) never
        // was. Identity is what conditioning depends on; the read horizon is
        // validated per read and for the final window.
        // WO-G: the low/high rail split must survive buckets, parents and
        // the window snapshot — his CH3 sits on the LOW endpoint of a
        // unipolar 0..Vref digitizer (2026-12-09), and the split is what
        // tells that apart from an upper-rail excess.
        private static void CheckRailSplitCounts()
        {
            const int N = 256;
            const double Fs = 1000.0;
            var data = new short[N];
            data[3] = short.MinValue;    // low rail
            data[100] = short.MinValue;  // low rail
            data[17] = short.MaxValue;   // high rail
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            bool ok = store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = N, SampleRateHz = Fs,
                Format = SampleCodeFormat.Int16, IsRawAdcCodeData = true, ResolutionBits = 16,
                Int16Planes = new short[][] { data }
            });
            PyramidAggregate bucket, parent;
            bool read = store.GetPyramid(0).TryReadBucket(0, 0, out bucket);
            bool parentRead = store.GetPyramid(0).TryReadBucket(1, 0, out parent);
            PlanarMeasurementSnapshot snap = PlanarWindowMeasurements.MeasureWindow(
                store, 0, 0, N - 1, ChannelLinearMap.Identity(16), false);
            ok = ok && read && parentRead
                && bucket.ValidCount == 64 && bucket.RailCodeLowHitCount == 1 && bucket.RailCodeHighHitCount == 1
                && parent.ValidCount == N && parent.RailCodeLowHitCount == 2 && parent.RailCodeHighHitCount == 1
                && snap.RailCodeStatsAvailable && snap.RailCodeHitCount == 3
                && snap.RailCodeLowHitCount == 2 && snap.RailCodeHighHitCount == 1
                && Math.Abs(snap.RailCodeLowHitFraction - 2.0 / N) < 1e-12
                && Math.Abs(snap.RailCodeHighHitFraction - 1.0 / N) < 1e-12;
            SelfTestHost.Check(ok, "rail-code low/high split propagates through buckets, parents and window snapshots",
                "bucketLow=" + bucket.RailCodeLowHitCount + " bucketHigh=" + bucket.RailCodeHighHitCount
                + " parentLow=" + parent.RailCodeLowHitCount + " parentHigh=" + parent.RailCodeHighHitCount
                + " snapLow=" + snap.RailCodeLowHitCount + " snapHigh=" + snap.RailCodeHighHitCount);
        }

        private static void CheckConditioningEvictionFrontier()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 1024, null);
            Action<long, short> emit = delegate(long first, short value) { var data = new short[64];
                for (int i = 0; i < data.Length; i++) data[i] = value;
                store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 64, SampleRateHz = 1000000,
                    Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { data, data } }); };
            long g = 0;
            for (int k = 0; k < 32; k++) { emit(g, 100); g += 64; }   // 2048 samples > 1024 retained
            ChannelLinearMap hw; long cal, rates;
            var boundary = store.CaptureConditioningBoundary(0, out hw, out cal, out rates);
            emit(g, 100);   // one more frame evicts past the boundary's oldest retained index
            var tracker = new PlanarConditioningTracker();
            var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
            var map = tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, channel, boundary, cal, rates,
                boundary.PublishedG, 1000000.0);
            SelfTestHost.Check(map.IsValid, "eviction of indices before the read horizon does not refuse conditioning",
                "boundaryFirstValid=" + boundary.FirstValidG + " storeFirstValid=" + store.FirstValidG
                + " boundaryPublished=" + boundary.PublishedG);
        }

        private static void CheckConditioningPostAcChanges()
        {
            foreach (string change in new[] { "invert", "bandwidth", "sample-rate", "provenance" })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                Action<long, short> emit = delegate(long first, short value) { var data = new short[8];
                    for (int i = 0; i < 8; i++) data[i] = value;
                    store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 8, SampleRateHz = 100000,
                        Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } }); };
                emit(0, 0); var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                var tracker = new PlanarConditioningTracker(); tracker.UpdateAndGetDisplayMap(store, 0, channel);
                emit(8, 100); tracker.UpdateAndGetDisplayMap(store, 0, channel); double baseline = tracker.DcBaselinePreInvert;
                if (change == "invert") channel.Configure(1, ChannelCoupling.AC, false, true);
                else if (change == "bandwidth") channel.Configure(1, ChannelCoupling.AC, true, false);
                else if (change == "sample-rate") channel.SetSampleRate(200000);
                else channel.SetCalibrationProvenance(true, "fixture");
                var after = tracker.UpdateAndGetDisplayMap(store, 0, channel);
                SelfTestHost.Check(after.IsValid && tracker.DcBaselinePreInvert == baseline && baseline > 0 && baseline < 10,
                    "Direct AC baseline survives post-AC/no-op " + change,
                    "before=" + baseline + " after=" + tracker.DcBaselinePreInvert);
            }
        }

        private static void CheckConditioningStreamingTransitionContract()
        {
            // ScopeChannel retains its real recursive capacitor on Configure;
            // the direct-window tracker intentionally cannot reproduce that
            // timeline and rebuilds a bounded historical approximation.
            var ch = new ScopeChannel(); ch.SetSampleRate(1000);
            ch.Configure(1, ChannelCoupling.AC, false, false);
            ch.Process(new double[] { 100 });
            var saved = ch.CaptureFilterState();
            ch.Configure(1, ChannelCoupling.DC, false, false);
            ch.Process(new double[] { 200 });
            ch.Configure(1, ChannelCoupling.AC, false, false);
            double actual = ch.Process(new double[] { 100 })[0];
            ch.RestoreFilterState(saved);
            double expected = ch.Process(new double[] { 100 })[0];
            SelfTestHost.Check(Math.Abs(actual - expected) < 1e-12 && actual > 0,
                "streaming coupling changes retain ScopeChannel capacitor state");
        }

        private static void CheckConditioningOverflowRecovery()
        {
            foreach (double sampleRate in new[] { 1000.0, 100000.0 })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
                var data = new double[64];
                for (int i = 0; i < data.Length; i++) data[i] = sampleRate < 64000 && i == 0 ? -1e308 : 1e308;
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = data.Length, SampleRateHz = sampleRate,
                    Format = SampleCodeFormat.Float64, LinearMaps = new[] { ChannelLinearMap.Identity(64) }, Float64Planes = new[] { data } };
                store.AppendFrameGroup(frame); var ch = new ScopeChannel(); ch.Configure(1, ChannelCoupling.AC, false, false);
                var tracker = new PlanarConditioningTracker(); var failed = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                store.Reset(true); for (int i = 0; i < data.Length; i++) data[i] = 10;
                store.AppendFrameGroup(frame); var recovered = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                SelfTestHost.Check(!failed.IsValid && recovered.IsValid && Math.Abs(recovered.MapValue(10)) < 1e-8,
                    "direct AC arithmetic overflow fails closed and recovers fs=" + sampleRate,
                    "overflow valid=" + failed.IsValid + " recovery=" + recovered.MapValue(10));
            }
        }

        private static void CheckConditioningNullAndMapOverflow()
        {
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            var data = new short[64]; for (int i = 0; i < data.Length; i++) data[i] = 100;
            store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = data.Length, SampleRateHz = 100000,
                Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } });
            var ch = new ScopeChannel(); ch.Configure(1, ChannelCoupling.AC, false, false);
            var tracker = new PlanarConditioningTracker(); tracker.UpdateAndGetDisplayMap(store, 0, ch);
            var raw = tracker.UpdateAndGetDisplayMap(store, 0, null);
            ch.Configure(10, ChannelCoupling.AC, false, false);
            var again = tracker.UpdateAndGetDisplayMap(store, 0, ch);
            SelfTestHost.Check(raw.IsValid && raw.MapValue(100) == 100 && again.IsValid && Math.Abs(again.MapValue(100)) < 1e-8,
                "direct conditioning clears stale channel identity across null");

            foreach (var coupling in new[] { ChannelCoupling.DC, ChannelCoupling.AC })
            {
                ch.Configure(1000, coupling, false, false, 1e308, 0);
                var invalid = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                ch.Configure(1, coupling, false, false);
                var recovered = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                SelfTestHost.Check(!invalid.IsValid && recovered.IsValid,
                    "direct frontend composition overflow rejected and recovered coupling=" + coupling);
            }
        }

        private static void CheckConditioningNonFiniteSuffix()
        {
            foreach (double frameRate in new[] { 1200.0, 100000.0 })
            foreach (bool frozen in new[] { false, true })
            foreach (int hole in new[] { 0, 17, 63, 64, 95, 126, 127 })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
                var data = new double[128];
                for (int i = 0; i < data.Length; i++) data[i] = i < 64 ? 100 + i % 3 : 200 + i % 7;
                data[hole] = double.NaN;
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = data.Length, SampleRateHz = frameRate,
                    Format = SampleCodeFormat.Float64, LinearMaps = new[] { ChannelLinearMap.Identity(64) }, Float64Planes = new[] { data } };
                store.AppendFrameGroup(frame);
                var ch = new ScopeChannel(); ch.Configure(1, ChannelCoupling.AC, false, false);
                var tracker = new PlanarConditioningTracker();
                Func<ChannelLinearMap> read = delegate {
                    if (!frozen) return tracker.UpdateAndGetDisplayMap(store, 0, ch);
                    ChannelLinearMap hw; long cal, transitions;
                    var boundary = store.CaptureConditioningBoundary(0, out hw, out cal, out transitions);
                    return tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, ch, boundary, cal, transitions, boundary.PublishedG, frameRate);
                };
                var map = read();
                bool initialized = false; double oracle = 0;
                int start = (int)Math.Max(0, 128 - Math.Max(64, Math.Ceiling(5 * frameRate / (2 * Math.PI * ScopeChannel.AcCornerHz))));
                if (frameRate < 64000)
                {
                    double alpha = 1 - Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz / frameRate);
                    for (int i = start; i < data.Length; i++)
                    {
                        if (double.IsNaN(data[i])) { initialized = false; continue; }
                        if (!initialized) { oracle = data[i]; initialized = true; }
                        else oracle += alpha * (data[i] - oracle);
                    }
                }
                else
                {
                    // Independent 64-sample aggregate oracle: after the last
                    // gap in each block, seed from the finite suffix mean.
                    for (int block = start; block < data.Length; block += 64)
                    {
                        int end = Math.Min(block + 64, data.Length), suffix = block;
                        for (int i = block; i < end; i++) if (double.IsNaN(data[i])) { suffix = i + 1; initialized = false; }
                        if (suffix == end) continue;
                        double sum = 0; for (int i = suffix; i < end; i++) sum += data[i];
                        double mean = sum / (end - suffix);
                        if (!initialized) { oracle = mean; initialized = true; }
                        else { double decay = Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz * (end - suffix) / frameRate); oracle = decay * oracle + (1 - decay) * mean; }
                    }
                }
                bool ok = initialized ? map.IsValid && Math.Abs(tracker.DcBaselinePreInvert - oracle) < 1e-8
                    && Math.Abs(map.MapValue(250) - (250 - oracle)) < 1e-8 : !map.IsValid;
                // A finite later chunk must reseed rather than inherit a pre-gap baseline.
                var next = new double[64]; for (int i = 0; i < next.Length; i++) next[i] = 300;
                frame.FirstSampleIndex = 128; frame.SampleCount = next.Length; frame.Float64Planes = new[] { next };
                store.AppendFrameGroup(frame); var recovered = read();
                if (hole == 127) ok &= recovered.IsValid && Math.Abs(recovered.MapValue(300)) < 1e-8;
                SelfTestHost.Check(ok, "direct AC finite suffix after hole=" + hole + " frozen=" + frozen + " fs=" + frameRate,
                    "initialValid=" + map.IsValid + " oracle=" + oracle + " recovered=" + recovered.IsValid);
            }
        }

        private static void CheckConditioningRandomGapOracle()
        {
            var random = new Random(910673);
            foreach (double frameRate in new[] { 1200.0, 100000.0, 1000000.0, 1000000000.0 })
            {
                bool ok = true; int badTrial = -1;
                for (int trial = 0; trial < 24; trial++)
                {
                    int length = 257 + random.Next(256); var data = new double[length];
                    for (int i = 0; i < length; i++)
                    {
                        int draw = random.Next(19);
                        data[i] = draw == 0 ? double.NaN : draw == 1 ? double.PositiveInfinity : random.Next(-1000, 1001) / 10.0;
                    }
                    if (trial % 8 == 0) data[length - 1] = double.NegativeInfinity;
                    var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
                    store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = length, SampleRateHz = frameRate,
                        Format = SampleCodeFormat.Float64, LinearMaps = new[] { ChannelLinearMap.Identity(64) }, Float64Planes = new[] { data } });
                    var ch = new ScopeChannel(); ch.Configure(10, ChannelCoupling.AC, false, false, 2, 3);
                    var tracker = new PlanarConditioningTracker(); var result = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                    int start = (int)Math.Max(0, length - Math.Max(64, Math.Ceiling(5 * frameRate / (2 * Math.PI * ScopeChannel.AcCornerHz))));
                    bool initialized = false; double expected = 0;
                    if (frameRate < 64000)
                    {
                        double alpha = 1 - Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz / frameRate);
                        for (int i = start; i < length; i++)
                        {
                            if (double.IsNaN(data[i]) || double.IsInfinity(data[i])) { initialized = false; continue; }
                            double x = 20 * data[i] + 3;
                            if (!initialized) { expected = x; initialized = true; } else expected += alpha * (x - expected);
                        }
                    }
                    else
                    {
                        double target = Math.Max(64.0, Math.Max(frameRate * 0.00025, (length - start) / 512.0));
                        int step = 64; while (step < target) step *= 2;
                        for (int block = start; block < length; block += step)
                        {
                            int end = Math.Min(block + step, length), suffix = block;
                            for (int i = block; i < end; i++)
                                if (double.IsNaN(data[i]) || double.IsInfinity(data[i])) { suffix = i + 1; initialized = false; }
                            if (suffix == end) continue;
                            double sum = 0; for (int i = suffix; i < end; i++) sum += data[i];
                            double mean = 20 * (sum / (end - suffix)) + 3;
                            if (!initialized) { initialized = true; expected = mean; }
                            else { double decay = Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz * (end - suffix) / frameRate); expected = decay * expected + (1 - decay) * mean; }
                        }
                    }
                    bool matched = initialized ? result.IsValid && Math.Abs(tracker.DcBaselinePreInvert - expected) < 1e-7 : !result.IsValid;
                    var repeated = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                    matched &= repeated.IsValid == initialized && (!initialized || Math.Abs(tracker.DcBaselinePreInvert - expected) < 1e-7);
                    if (!matched) { ok = false; badTrial = trial; break; }
                }
                SelfTestHost.Check(ok, "direct AC random multi-gap suffix oracle fs=" + frameRate, "first failing trial=" + badTrial);
            }
        }

        private static void CheckConditioningGapTapIntegration()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Float64, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                var a = new double[128]; var b = new double[128];
                for (int i = 0; i < a.Length; i++) a[i] = b[i] = i < 64 ? 100 : 200;
                a[80] = b[80] = double.NaN;
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = a.Length, SampleRateHz = 100000,
                    Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(64), ChannelLinearMap.Identity(64) }, Float64Planes = new[] { a, b } });
                var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                foreach (var channel in channels) channel.Configure(1, ChannelCoupling.AC, false, false);
                var fft = new PlanarFftTap(session, channels, 2); var values = new double[16]; PlanarFftSnapshotInfo info;
                bool one = fft.TrySnapshotLatest(0, values, out info) && info.Copied == 16;
                for (int i = 0; i < info.Copied; i++) one &= Math.Abs(values[i]) < 1e-8;
                var pair = new[] { new double[16], new double[16] }; int count, mask; long end; double rate; string reason;
                bool multi = fft.TrySnapshotSynchronizedTail(16, pair, out count, out mask, out end, out rate, out reason)
                    && count == 16 && mask == 3 && end == 128;
                if (multi) for (int p = 0; p < 2; p++) for (int i = 0; i < count; i++) multi &= Math.Abs(pair[p][i]) < 1e-8;
                var stft = new PlanarStftTap(session, channels, 2); PlanarStftHeadInfo head; stft.TryGetHead(out head);
                PlanarStftReadResult read; bool stream = stft.TryReadNewAtEnd(0, 96, 128, 100000, head.Generation, values,
                    true, head.ProcessingRevision, null, out read) && read.Copied == 16 && read.NextG == 112;
                if (stream) for (int i = 0; i < read.Copied; i++) stream &= Math.Abs(values[i]) < 1e-8;
                SelfTestHost.Check(one && multi && stream,
                    "FFT, MSO and STFT use the finite AC suffix after an in-block NaN",
                    "fft=" + one + " mso=" + multi + " stft=" + stream + " reason=" + reason);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckConditioningLargeGapSuffixAndAppend()
        {
            const int length = 131072; const double frameRate = 1000000000.0;
            var data = new double[length]; for (int i = 0; i < length; i++) data[i] = i > 130000 ? 300 : 100;
            data[1] = double.NaN; data[65536] = double.PositiveInfinity; data[130000] = double.NaN;
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 262144, null);
            var group = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = length, SampleRateHz = frameRate,
                Format = SampleCodeFormat.Float64, LinearMaps = new[] { ChannelLinearMap.Identity(64) }, Float64Planes = new[] { data } };
            store.AppendFrameGroup(group); var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
            var tracker = new PlanarConditioningTracker(); var first = tracker.UpdateAndGetDisplayMap(store, 0, channel);
            bool ok = first.IsValid && Math.Abs(first.MapValue(300)) < 1e-8;
            var next = new double[64]; for (int i = 0; i < next.Length; i++) next[i] = 400;
            next[31] = double.NaN; group.FirstSampleIndex = length; group.SampleCount = next.Length; group.Float64Planes = new[] { next };
            store.AppendFrameGroup(group); var appended = tracker.UpdateAndGetDisplayMap(store, 0, channel);
            ok &= appended.IsValid && Math.Abs(appended.MapValue(400)) < 1e-8;
            SelfTestHost.Check(ok, "direct AC finds last nonfinite in a large block and reseeds on appended gap");
        }

        private static void CheckConditioningGapValidationInterleavings()
        {
            foreach (string kind in new[] { "append", "reset", "eviction", "frontend" })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Float64, 65536, null);
                var data = new double[128]; for (int i = 0; i < data.Length; i++) data[i] = i < 64 ? 100 : 200;
                data[80] = double.NaN;
                var group = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 128, SampleRateHz = 100000,
                    Format = SampleCodeFormat.Float64, LinearMaps = new[] { ChannelLinearMap.Identity(64) }, Float64Planes = new[] { data } };
                store.AppendFrameGroup(group); var ch = new ScopeChannel(); ch.Configure(1, ChannelCoupling.AC, false, false);
                var tracker = new PlanarConditioningTracker(); bool injected = false;
                tracker.TestBeforeConditioningValidation = delegate {
                    tracker.TestBeforeConditioningValidation = null; injected = true;
                    if (kind == "frontend") ch.Configure(10, ChannelCoupling.AC, false, false);
                    else if (kind == "reset") store.Reset(true);
                    else
                    {
                        int n = kind == "append" ? 64 : checked((int)store.RetentionCapacitySamples + 64);
                        var next = new double[n]; for (int i = 0; i < n; i++) next[i] = 500;
                        store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 128, SampleCount = n, SampleRateHz = 100000,
                            Format = SampleCodeFormat.Float64, LinearMaps = new[] { ChannelLinearMap.Identity(64) }, Float64Planes = new[] { next } });
                    }
                };
                var observed = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                // Eviction no longer refuses conditioning (identity-only boundary,
                // 2026-12 Fast Metrics Wait fix): the whole seed history can be
                // evicted mid-call and the map stays valid, because the AC suffix
                // re-seeds from retained data and the read horizon is re-validated
                // per read. The map composed before the injection remains valid.
                bool ok = injected && ((kind == "append" || kind == "eviction")
                    ? observed.IsValid && Math.Abs(observed.MapValue(200)) < 1e-8
                    : !observed.IsValid);
                if (kind == "reset") store.AppendFrameGroup(group);
                var retry = tracker.UpdateAndGetDisplayMap(store, 0, ch);
                ok &= retry.IsValid;
                if (kind == "frontend") ok &= Math.Abs(retry.MapValue(200)) < 1e-8;
                if (kind == "eviction") ok &= Math.Abs(retry.MapValue(500)) < 1e-8;
                if (kind == "append")
                {
                    double expected = 500 - 300 * Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz * 64 / 100000);
                    ok &= Math.Abs(tracker.DcBaselinePreInvert - expected) < 1e-8;
                }
                SelfTestHost.Check(ok, "AC in-block gap validation survives " + kind + " interleaving",
                    "observed=" + observed.IsValid + " retry=" + retry.IsValid);
            }
        }

        private static void CheckConditioningValidationInterleavings()
        {
            foreach (double rate in new[] { 1000.0, 100000.0 })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                var tracker = new PlanarConditioningTracker();
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = rate,
                    Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 100, 100, 100, 100, 100, 100, 100, 100 } } };
                store.AppendFrameGroup(frame);
                tracker.UpdateAndGetDisplayMap(store, 0, channel);
                frame.FirstSampleIndex = 8; frame.Int16Planes = new[] { new short[] { 200, 200, 200, 200, 200, 200, 200, 200 } };
                store.AppendFrameGroup(frame);
                var map = tracker.UpdateAndGetDisplayMap(store, 0, channel);
                double expected = 200 - 100 * Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz * 8 / rate);
                double again = tracker.UpdateAndGetDisplayMap(store, 0, channel).MapValue(200);
                SelfTestHost.Check(map.IsValid && Math.Abs(tracker.DcBaselinePreInvert - expected) < 1e-7
                    && Math.Abs(map.MapValue(200) - again) < 1e-10,
                    "direct AC continuous baseline advances once at rate " + rate);
            }

            foreach (string scenario in new[] { "append", "reset", "calibration", "rate", "eviction", "fault", "configuration", "unseeded-append", "throw" })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                var tracker = new PlanarConditioningTracker();
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 100, 100, 100, 100, 100, 100, 100, 100 } } };
                if (scenario != "unseeded-append") store.AppendFrameGroup(frame);
                bool injected = false;
                tracker.TestBeforeConditioningValidation = delegate
                {
                    tracker.TestBeforeConditioningValidation = null; injected = true;
                    if (scenario == "throw") throw new InvalidOperationException("test validation exception");
                    if (scenario == "reset") store.Reset(true);
                    else if (scenario == "calibration")
                    {
                        var changed = ChannelLinearMap.Identity(16); changed.Slope = 2; store.SetHardwareMap(0, changed);
                    }
                    else if (scenario == "configuration") channel.Configure(10, ChannelCoupling.AC, false, false);
                    else
                    {
                        frame.FirstSampleIndex = scenario == "unseeded-append" ? 0 : 8;
                        frame.SampleRateHz = scenario == "rate" ? 2000 : 1000;
                        frame.SampleCount = scenario == "eviction" ? 131073 : 8;
                        var data = new short[frame.SampleCount];
                        for (int i = 0; i < data.Length; i++) data[i] = 200;
                        frame.Int16Planes = new[] { data };
                        if (scenario == "fault") store.TestBeforePublication = delegate { throw new InvalidOperationException("test fault"); };
                        try { store.AppendFrameGroup(frame); } catch (InvalidOperationException) { if (scenario != "fault") throw; }
                        finally { store.TestBeforePublication = null; }
                    }
                };
                ChannelLinearMap observed = default(ChannelLinearMap); bool threw = false;
                try { observed = tracker.UpdateAndGetDisplayMap(store, 0, channel); }
                catch (InvalidOperationException) { threw = true; }
                // Eviction joins the "identity intact" family after the
                // 2026-12 conditioning boundary change (was: eviction refused).
                bool ok = injected && ((scenario == "append" || scenario == "eviction") ? observed.IsValid && !threw
                    : scenario == "throw" ? threw : !observed.IsValid && !threw);
                if (scenario == "append")
                {
                    double expected = 200 - 100 * Math.Exp(-2 * Math.PI * ScopeChannel.AcCornerHz * 8 / 1000);
                    var next = tracker.UpdateAndGetDisplayMap(store, 0, channel);
                    ok &= next.IsValid && Math.Abs(tracker.DcBaselinePreInvert - expected) < 1e-8;
                }
                else
                {
                    // Eviction does not reset conditioning: the baseline advanced
                    // over the seed block (100) before the injected append landed and
                    // survives intact; the retained suffix re-seeds on the next read.
                    ok &= scenario == "eviction" ? tracker.DcBaselinePreInvert == 100.0 : tracker.DcBaselinePreInvert == 0;
                    if (scenario == "reset" || scenario == "fault")
                    {
                        store.Reset(true); frame.FirstSampleIndex = 0; frame.SampleCount = 8; frame.SampleRateHz = 1000;
                        frame.LinearMaps = new[] { ChannelLinearMap.Identity(16) };
                        frame.Int16Planes = new[] { new short[] { 200, 200, 200, 200, 200, 200, 200, 200 } };
                        store.AppendFrameGroup(frame);
                    }
                    else if (scenario == "calibration")
                    {
                        frame.FirstSampleIndex = 8; frame.LinearMaps = null;
                        frame.Int16Planes = new[] { new short[] { 200, 200, 200, 200, 200, 200, 200, 200 } };
                        store.AppendFrameGroup(frame);
                    }
                    double expected = scenario == "configuration" ? 1000 : scenario == "calibration" ? 400
                        : scenario == "throw" ? 100 : 200;
                    var retry = tracker.UpdateAndGetDisplayMap(store, 0, channel);
                    ok &= retry.IsValid && Math.Abs(tracker.DcBaselinePreInvert - expected) < 1e-8;
                }
                SelfTestHost.Check(ok, "direct conditioning validates " + scenario + " interleaving and recovers",
                    "valid=" + observed.IsValid + " baseline=" + tracker.DcBaselinePreInvert);
            }
        }

        private static void CheckConditioningConcurrentReaders()
        {
            bool all = true;
            for (int iteration = 0; iteration < 8; iteration++)
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                var tracker = new PlanarConditioningTracker();
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                var map = ChannelLinearMap.Identity(16);
                store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, LinearMaps = new[] { map },
                    Int16Planes = new[] { new short[] { 100, 100, 100, 100, 100, 100, 100, 100 } } });
                var entered = new ManualResetEventSlim(false); var changed = new ManualResetEventSlim(false);
                Exception firstError = null, secondError = null, writerError = null;
                ChannelLinearMap first = default(ChannelLinearMap), second = default(ChannelLinearMap);
                tracker.TestBeforeConditioningValidation = delegate
                {
                    tracker.TestBeforeConditioningValidation = null;
                    entered.Set();
                    if (!changed.Wait(5000)) throw new InvalidOperationException("conditioning writer timed out");
                };
                var reader1 = new Thread(delegate() { try { first = tracker.UpdateAndGetDisplayMap(store, 0, channel); } catch (Exception ex) { firstError = ex; } });
                var reader2 = new Thread(delegate() { try { if (!entered.Wait(5000)) throw new InvalidOperationException("conditioning reader timed out");
                    second = tracker.UpdateAndGetDisplayMap(store, 0, channel); } catch (Exception ex) { secondError = ex; } });
                var writer = new Thread(delegate()
                {
                    try
                    {
                        if (!entered.Wait(5000)) throw new InvalidOperationException("conditioning writer timed out");
                        var nextMap = ChannelLinearMap.Identity(16); nextMap.Slope = 2;
                        if (!store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 8, SampleCount = 8, SampleRateHz = 1000,
                            Format = SampleCodeFormat.Int16, LinearMaps = new[] { nextMap },
                            Int16Planes = new[] { new short[] { 200, 200, 200, 200, 200, 200, 200, 200 } } }))
                            throw new InvalidOperationException("conditioning writer append rejected");
                    }
                    catch (Exception ex) { writerError = ex; }
                    finally { changed.Set(); }
                });
                reader1.IsBackground = reader2.IsBackground = writer.IsBackground = true;
                reader1.Start(); reader2.Start(); writer.Start();
                bool joined1 = reader1.Join(10000), joined2 = reader2.Join(10000), joinedWriter = writer.Join(10000);
                all &= joined1 && joined2 && joinedWriter && firstError == null && secondError == null && writerError == null
                    && !first.IsValid && second.IsValid && Math.Abs(second.MapValue(200)) < 1e-8
                    && Math.Abs(tracker.DcBaselinePreInvert - 400) < 1e-8;
                if (joined1 && joined2 && joinedWriter) { entered.Dispose(); changed.Dispose(); }
            }
            SelfTestHost.Check(all, "concurrent conditioning readers serialize state while writer advances calibration");
        }

        private static void CheckSessionAndFftConditioningEpochs()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                var tap = new PlanarFftTap(session, new[] { channel }, 1);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 32, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[32] } };
                for (int i = 0; i < 32; i++) frame.Int16Planes[0][i] = 100;
                device.Emit(frame);
                var buf = new double[32]; PlanarFftSnapshotInfo info;
                bool ok = session.UpdateConditioningMap(0, channel).MapValue(100) == 0
                    && tap.TrySnapshotLatest(0, buf, out info);
                for (int i = 0; i < buf.Length; i++) ok &= Math.Abs(buf[i]) < 1e-8;
                session.Store.Reset(true);
                for (int i = 0; i < 32; i++) frame.Int16Planes[0][i] = 200;
                device.Emit(frame);
                ok &= session.UpdateConditioningMap(0, channel).MapValue(200) == 0
                    && tap.TrySnapshotLatest(0, buf, out info);
                for (int i = 0; i < buf.Length; i++) ok &= Math.Abs(buf[i]) < 1e-8;
                var changed = ChannelLinearMap.Identity(16); changed.Slope = 2;
                frame.FirstSampleIndex = 32; frame.LinearMaps = new[] { changed };
                for (int i = 0; i < 32; i++) frame.Int16Planes[0][i] = 300;
                device.Emit(frame);
                ok &= session.UpdateConditioningMap(0, channel).MapValue(300) == 0
                    && tap.TrySnapshotLatest(0, buf, out info);
                for (int i = 0; i < buf.Length; i++) ok &= Math.Abs(buf[i]) < 1e-8;
                var measurement = session.MeasurePlane(0, 1, channel);
                ok &= measurement.HasData && Math.Abs(measurement.Mean) < 1e-8;
                SelfTestHost.Check(ok, "session measurement and FFT discard AC baseline across reset and calibration");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarRecording()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-planar-live-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
                device.Open(); var req = new AcquisitionRequest { SampleRateHz = 1000 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req.Channels.Add(new ChannelRequest { ChannelId = "CH2" }); device.Configure(req);
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
                var rec = new DeepRecordStream(path, 2, 1000, 1024);
                session.AttachDeepRecorder(rec, null);
                device.Start(); device.PushBurst(16); device.InjectWireGap(4); device.PushBurst(16); device.Stop();
                session.Dispose();
                ok = rec.Close() && rec.WrittenSamples == 64 && session.RecorderRejectedChunks == 0;
                long chunks = 0, seen = 0;
                long read = DeepRecordStream.ReadAllChunks(path, delegate(int ch, long first, double[] values, int count)
                {
                    chunks++; seen += count;
                    if (ch < 0 || ch > 1 || (first != 0 && first != 20) || count != 16) ok = false;
                    for (int i = 0; i < count; i++)
                    {
                        double expected = SyntheticCounterDevice.ExpectedCounterInt16(first + i, ch) * (1.65 / 32768.0);
                        if (Math.Abs(values[i] - expected) > 1e-12) ok = false;
                    }
                });
                ok = ok && read == 64 && seen == 64 && chunks == 4;
                rec.Dispose(); device.Dispose();
            }
            finally { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { ok = false; } }
            SelfTestHost.Check(ok, "planar session deep recorder replays calibrated multichannel samples and indexed gaps");
        }

        private static void CheckPlanarRecordingRejectedTail()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-planar-tail-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null);
                var tap = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var rec = new DeepRecordStream(path, 1, 1000, 1024);
                session.AttachDeepRecorder(rec, null);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new string[] { "CH1" },
                    Int16Planes = new short[][] { new short[] { 3, 4 } } };
                device.Emit(frame);
                frame.FirstSampleIndex = 2; frame.SampleIndexEstimated = true; device.Emit(frame);
                long displayStart; double[] displayed = tap.GenerateWireSegment(4, out displayStart);
                session.Dispose();
                ok = tap.IndexIntegrityAnomaly && !tap.WireIndexVerified && tap.WireIndexApproximatelyVerified
                    && session.RecorderUnindexedChunks == 1
                    && session.RecorderRejectedChunks == 1 && rec.Close()
                    && displayStart == 0 && displayed.Length == 4;
                long read = DeepRecordStream.ReadAllChunks(path, delegate(int ch, long first, double[] values, int count)
                { if (ch != 0 || first != 0 || count != 2) ok = false; });
                ok = ok && read == 2;
                rec.Dispose();
            }
            finally { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { ok = false; } }
            SelfTestHost.Check(ok, "estimated final planar frame displays but is withheld from exact-index recording and marks it incomplete");
        }

        private static void CheckApproximateRecordingRoundTrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-approx-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            string exactPath = Path.Combine(Path.GetTempPath(), "enf-exact-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null);
                var exactSession = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null);
                var rec = new DeepRecordStream(path, 1, 1000, 100, true);
                var exact = new DeepRecordStream(exactPath, 1, 1000, 100);
                session.AttachDeepRecorder(rec, null);
                exactSession.AttachDeepRecorder(exact, null);
                var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new string[] { "CH1" },
                    Int16Planes = new short[][] { new short[] { 3, 4 } } };
                device.Emit(frame);
                frame.FirstSampleIndex = 2; frame.SampleIndexEstimated = true; device.Emit(frame);
                frame.FirstSampleIndex = 7; device.Emit(frame);
                session.Dispose(); exactSession.Dispose();
                ok = rec.Close() && exact.Close() && rec.WrittenSamples == 6 && rec.Holes == 1
                    && exact.WrittenSamples == 2 && exactSession.RecorderUnindexedChunks == 2;
                long total = 0; bool foundGap = false; double sum = 0;
                long read = DeepRecordStream.ReadApproximateChunks(path, delegate(int ch, long first, double[] values, int count)
                {
                    if (ch != 0) ok = false;
                    if (first == 7) foundGap = true;
                    total += count;
                    for (int i = 0; i < count; i++) sum += values[i];
                });
                bool exactReadRefused = false, approximateReadRefused = false;
                try { DeepRecordStream.ReadAllChunks(path, null); } catch (InvalidDataException) { exactReadRefused = true; }
                try { DeepRecordStream.ReadApproximateChunks(exactPath, null); } catch (InvalidDataException) { approximateReadRefused = true; }
                string header = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, DeepRecordStream.HeaderBytes);
                ok = ok && rec.ApproximateIndices && read == 6 && total == 6 && sum == 21 && foundGap
                    && exactReadRefused && approximateReadRefused && header.Contains("ENFDEEP2")
                    && header.Contains("estimated_or_unknown") && header.Contains("completeness unverified");
                rec.Dispose(); exact.Dispose();
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); if (File.Exists(exactPath)) File.Delete(exactPath); }
                catch (IOException) { ok = false; }
            }
            SelfTestHost.Check(ok, "approximate recording retains estimated frames and gaps; exact readers fail closed");
        }

        private static void CheckApproximateRecordTail()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-tail-preview-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                var rec = new DeepRecordStream(path, 2, 1000, 100, true);
                rec.Append(0, 0, new double[] { 0, 1, 2 }, 3);
                rec.Append(1, 0, new double[] { 10, 11 }, 2);
                rec.Append(0, 6, new double[] { 6, 7, 8, 9 }, 4);
                rec.Append(1, 2, new double[] { 12, 13, 14, 15 }, 4);
                ok = rec.Close();
                var tail = ApproximateRecordTail.Load(path, 5, CancellationToken.None);
                ok = ok && tail.TotalSamples == 13 && tail.Channels.Length == 2 && tail.Channels[0].TotalSamples == 7
                    && tail.Channels[0].Segments.Length == 2 && tail.Channels[0].Segments[0].StartIndex == 2
                    && tail.Channels[0].Segments[0].Count == 1 && tail.Channels[0].Segments[0].Values[tail.Channels[0].Segments[0].Offset] == 2
                    && tail.Channels[0].Segments[1].StartIndex == 6 && tail.Channels[0].Segments[1].Count == 4
                    && tail.Channels[1].TotalSamples == 6 && tail.Channels[1].Segments[0].StartIndex == 1;
                var canceled = new CancellationTokenSource(); canceled.Cancel();
                bool refused = false;
                try { ApproximateRecordTail.Load(path, 5, canceled.Token); } catch (OperationCanceledException) { refused = true; }
                ok = ok && refused; canceled.Dispose(); rec.Dispose();
                rec = new DeepRecordStream(path, 1, 1000, 100, true);
                rec.Append(0, 5, new double[] { 1, 2 }, 2); rec.Append(0, 6, new double[] { 3 }, 1); rec.Close();
                refused = false;
                try { ApproximateRecordTail.Load(path, 5, CancellationToken.None); } catch (InvalidDataException) { refused = true; }
                ok = ok && refused; rec.Dispose();
            }
            finally { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { ok = false; } }
            SelfTestHost.Check(ok, "approximate file preview keeps a bounded gap-preserving suffix and refuses overlap or cancellation");
        }

        private static void CheckApproximateRawPlanarRecorder()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-raw-approx-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null);
                var rec = new DeepRecordStream(path, 2, 1000, 100, true);
                session.AttachDeepRecorder(rec, null);
                var frame = Frame(0, 4, 1000); frame.ChannelIds = new string[] { "CH1", "CH2" };
                frame.SampleIndexEstimated = true; device.Emit(frame);
                frame.FirstSampleIndex = 6; device.Emit(frame);
                session.Dispose();
                ok = rec.Close() && rec.WrittenSamples == 16 && rec.Holes == 2
                    && session.RecorderUnindexedChunks == 0 && session.RecorderRejectedChunks == 0;
                long n0 = 0, n1 = 0; bool gap = false;
                long total = DeepRecordStream.ReadApproximateChunks(path, delegate(int ch, long first, double[] values, int count)
                {
                    if (ch == 0) n0 += count; else if (ch == 1) n1 += count; else ok = false;
                    if (first == 6) gap = true;
                });
                ok = ok && total == 16 && n0 == 8 && n1 == 8 && gap;
                rec.Dispose();
            }
            finally { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { ok = false; } }
            SelfTestHost.Check(ok, "raw planar ENFDEEP2 accepts estimated frames on both channels without using the exact reader");
        }

        private static void CheckPlanarSessionFaultIsolation()
        {
            var source = new FrameTestDevice();
            var session = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0 }, 131072, null);
            var tap = new PlanarChannelStreamSource(session, source, 0, "CH1", 1000);
            var frame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 65537, SampleRateHz = 1000,
                Format = SampleCodeFormat.Int16, ChannelIds = new string[] { "CH1" },
                Int16Planes = new short[][] { new short[65537] } };
            source.Emit(frame);
            long firstG;
            double[] read = tap.GenerateWireSegment(65537, out firstG);
            bool ok = session.IngestedFrames == 1 && session.FaultCount == 0
                && !tap.IndexIntegrityAnomaly && firstG == 0 && read.Length == 65537;
            session.Dispose();

            source = new FrameTestDevice();
            session = new PlanarLiveSession(source, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null);
            tap = new PlanarChannelStreamSource(session, source, 0, "CH1", 1000);
            var badRateFrame = new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = double.PositiveInfinity,
                Format = SampleCodeFormat.Int16, ChannelIds = new string[] { "CH1" },
                Int16Planes = new short[][] { new short[] { 12, 13 } } };
            source.Emit(badRateFrame);
            ok = ok && session.RejectedFrames >= 1 && session.FaultCount == 0;
            session.Dispose();
            SelfTestHost.Check(ok, "oversized planar frames and invalid sample rates are isolated cleanly without session faults");
        }

        private static void CheckDrainStageProfiler()
        {
            long clock = 0;
            var profiler = new DrainStageProfiler(2, 2, delegate { clock += 10; return clock; }, 1000);
            bool ok = true;
            for (int i = 0; i < 3; i++)
            {
                for (int ch = 0; ch < 2; ch++)
                {
                    bool sampled = profiler.Begin(ch, 100 + ch);
                    ok = ok && sampled == (i != 1);
                    if (sampled) for (int stage = 0; stage < DrainStageProfiler.StageCount; stage++) profiler.Mark(stage);
                }
            }
            profiler.MeasurementLock(System.Diagnostics.Stopwatch.Frequency / 100,
                System.Diagnostics.Stopwatch.Frequency / 50);
            profiler.NotePlanarBlockUnprofiled(64);
            profiler.NotePlanarBlockUnprofiled(32);
            string report = profiler.Report();
            ok = ok && report.Contains("measurement_lock_wait_ms=10.00")
                && report.Contains("measurement_lock_held_ms=20.00")
                && report.Contains("CH1 chunks=3 sampled=2 sampled_samples=200")
                && report.Contains("CH2 chunks=3 sampled=2 sampled_samples=202")
                && report.Contains("setup_ms=20.00") && report.Contains("deep_and_tick_ms=20.00")
                && report.Contains("synchronized blocks not stage-profiled=2 input_samples_per_plane=96")
                && report.Contains("not CPU time");
            SelfTestHost.Check(ok, "drain stage profiling samples each channel and reports sampled wall time rather than CPU time");
        }

        private static void CheckSegmentExtremaOracle()
        {
            // Independent, sample-level oracle for the segmented retention
            // law; exercise wrap, ties, empty segments, resize and reset.
            var random = new Random(73192);
            var meter = new RunningMeasurements();
            var retained = new List<double>();
            long total = 0, firstSegment = 0, window = 12000;
            meter.SetRecordWindow(window);
            bool ok = true;
            for (int batch = 0; batch < 1100 && ok; batch++)
            {
                if (batch == 550)
                {
                    meter.ResetRecord(); retained.Clear(); total = firstSegment = 0;
                }
                if (batch % 77 == 0)
                {
                    window = new long[] { 8193, 12000, 25000, 9000 }[(batch / 77) % 4];
                    meter.SetRecordWindow(window);
                }
                int count = random.Next(1, 1800);
                var input = new double[count];
                for (int i = 0; i < count; i++)
                {
                    int n = random.Next(20);
                    input[i] = batch % 29 == 0 || n == 0 ? double.NaN :
                        n == 1 ? double.PositiveInfinity : n == 2 ? -0.0 :
                        n == 3 ? 0.0 : (double)(n % 7 - 3);
                    retained.Add(input[i]);
                }
                long wait, held;
                if (batch % 2 == 0) meter.AddProfiled(input, out wait, out held);
                else meter.Add(input);
                total += count;
                // A closed summary expires only once its end is outside W.
                while ((firstSegment + 1) * 1024 <= total &&
                       (firstSegment + 1) * 1024 <= total - window)
                {
                    retained.RemoveRange(0, 1024);
                    firstSegment++;
                }
                bool has = false; double min = 0, max = 0; long finite = 0;
                foreach (double v in retained)
                {
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    if (!has) { min = max = v; has = true; }
                    else { if (v < min) min = v; if (v > max) max = v; }
                    finite++;
                }
                ok = meter.Count == finite &&
                    BitConverter.DoubleToInt64Bits(meter.Min) == BitConverter.DoubleToInt64Bits(min) &&
                    BitConverter.DoubleToInt64Bits(meter.Max) == BitConverter.DoubleToInt64Bits(max);
            }
            // Equal signed zeros must retain the oldest segment's sign until
            // that segment expires, then reveal the new oldest sign.
            meter.Reset(); meter.SetRecordWindow(8193);
            var negative = new double[1024]; var positive = new double[1024];
            for (int i = 0; i < negative.Length; i++) negative[i] = -0.0;
            meter.Add(negative);
            for (int i = 0; i < 9; i++) meter.Add(positive);
            ok = ok && BitConverter.DoubleToInt64Bits(meter.Min) == 0
                && BitConverter.DoubleToInt64Bits(meter.Max) == 0;
            meter.ResetRecord(); meter.Add(negative); meter.Add(positive);
            ok = ok && BitConverter.DoubleToInt64Bits(meter.Min) == BitConverter.DoubleToInt64Bits(-0.0)
                && BitConverter.DoubleToInt64Bits(meter.Max) == BitConverter.DoubleToInt64Bits(-0.0);
            meter.SetRecordWindow(4000); meter.Add(positive);
            ok = ok && meter.Count == positive.Length && meter.Min == 0 && meter.Max == 0;
            meter.SetRecordWindow(12000); meter.Add(negative);
            ok = ok && meter.Count == positive.Length + negative.Length && meter.Min == 0 && meter.Max == 0;
            SelfTestHost.Check(ok, "segmented extrema match an independent sample oracle through wrapping, resize, nonfinite values and reset");
        }

        private static void CheckExactExtremaOracle()
        {
            var random = new Random(8381);
            var meter = new RunningMeasurements();
            double[] buffer = new double[65];
            long total = 0; int live = 0;
            meter.SetRecordWindow(buffer.Length);
            bool ok = true;
            for (int batch = 0; batch < 1400 && ok; batch++)
            {
                if (batch % 91 == 0)
                {
                    int size = new int[] { 1, 63, 64, 65, 4000, 8192, 128 }[(batch / 91) % 7];
                    var next = new double[size];
                    int keep = Math.Min(live, size);
                    int oldest = live == buffer.Length ? (int)(total % buffer.Length) : 0;
                    for (int i = 0; i < keep; i++)
                        next[i] = buffer[(oldest + live - keep + i) % buffer.Length];
                    meter.SetRecordWindow(size);
                    buffer = next; live = keep; total = keep;
                }
                if (batch % 233 == 0)
                {
                    meter.ResetRecord(); total = 0; live = 0;
                }
                var samples = new double[random.Next(1, 140)];
                for (int i = 0; i < samples.Length; i++)
                {
                    int n = random.Next(12);
                    double v = batch % 41 < 4 ? (n % 2 == 0 ? -0.0 : 0.0) :
                        n == 0 ? double.NaN : n == 1 ? double.NegativeInfinity : n % 5 - 2;
                    samples[i] = v;
                    buffer[(int)(total % buffer.Length)] = double.IsInfinity(v) ? double.NaN : v;
                    total++; live = (int)Math.Min(total, buffer.Length);
                }
                meter.Add(samples);
                bool has = false; double min = 0, max = 0; long count = 0;
                for (int i = 0; i < live; i++)
                {
                    double v = buffer[i];
                    if (double.IsNaN(v)) continue;
                    if (!has) { min = max = v; has = true; }
                    else { if (v < min) min = v; if (v > max) max = v; }
                    count++;
                }
                ok = meter.Count == count &&
                    BitConverter.DoubleToInt64Bits(meter.Min) == BitConverter.DoubleToInt64Bits(min) &&
                    BitConverter.DoubleToInt64Bits(meter.Max) == BitConverter.DoubleToInt64Bits(max);
            }
            SelfTestHost.Check(ok, "exact window cached extrema match physical-slot oracle through wrap, signed zero, resize and reset");
        }

        private static void CheckProfiledMeasurementParity()
        {
            var ordinary = new RunningMeasurements();
            var profiled = new RunningMeasurements();
            ordinary.SetRecordWindow(17000); profiled.SetRecordWindow(17000);
            var random = new Random(337);
            bool ok = true;
            for (int j = 0; j < 100; j++)
            {
                var chunk = new double[1000];
                for (int i = 0; i < chunk.Length; i++)
                    chunk[i] = random.Next(200) == 0 ? double.NaN : Math.Sin((i + j * 1000) * 0.1);
                ordinary.Add(chunk);
                long wait, held;
                profiled.AddProfiled(chunk, out wait, out held);
                RunningMeasurementSnapshot a = ordinary.Snapshot(2000000), b = profiled.Snapshot(2000000);
                ok = ok && wait >= 0 && held >= 0 && a.Count == b.Count && a.Min == b.Min && a.Max == b.Max
                    && a.Mean == b.Mean && a.Rms == b.Rms && a.Vpp == b.Vpp && a.FrequencyHz == b.FrequencyHz;
            }
            SelfTestHost.Check(ok, "sampled lock profiling leaves measurement and edge results unchanged");
        }

        private static void CheckSyntheticSession()
        {
            bool ok = true;
            var device = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
            device.Open();
            var req = new AcquisitionRequest { SampleRateHz = 1000000 };
            req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            req.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
            device.Configure(req);
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 2 }, 65536, null,
                new string[] { "CH1", "CH3" });
            var wrongOrder = new PlanarLiveSession(device, SampleCodeFormat.Int16, new int[] { 0, 2 }, 65536, null,
                new string[] { "CH3", "CH1" });
            device.Start();
            device.PushBurst(1);
            device.InjectWireGap(3);
            device.PushBurst(63);
            long published;
            ok = session.ConsumeNewSampleDelta(out published) == 67 && published == 67
                && wrongOrder.RejectedFrames == 2 && !wrongOrder.Store.IsSeeded;
            wrongOrder.Dispose();

            Exception workerError = null;
            Thread a = new Thread(delegate()
            {
                try { for (int i = 0; i < 100; i++) device.PushBurst(128); }
                catch (Exception ex) { workerError = ex; }
            });
            Thread b = new Thread(delegate()
            {
                try { for (int i = 0; i < 100; i++) device.PushBurst(128); }
                catch (Exception ex) { workerError = ex; }
            });
            a.IsBackground = b.IsBackground = true;
            a.Start(); b.Start();
            bool joinedA = a.Join(10000);
            bool joinedB = b.Join(10000);
            bool joined = joinedA && joinedB;
            ok = ok && joined && workerError == null && session.IngestedFrames == 202
                && session.RejectedFrames == 0 && session.FaultCount == 0;
            if (joined)
            {
                for (long g = 4; g < device.NextSampleIndex && ok; g++)
                {
                    double x, y;
                    ok = session.Store.TryReadRawSample(0, g, out x)
                        && session.Store.TryReadRawSample(1, g, out y)
                        && x == SyntheticCounterDevice.ExpectedCounterInt16(g, 0)
                        && y == SyntheticCounterDevice.ExpectedCounterInt16(g, 1);
                }
            }
            session.Dispose();
            long frozen = session.Store.PublishedG;
            if (joined) device.PushBurst(1);
            ok = ok && session.Store.PublishedG == frozen;
            device.Dispose();
            double[] nominalRates = { 1.0, 250000000.0, 1000000000.0, 12500000000.0 };
            for (int r = 0; r < nominalRates.Length; r++)
            {
                var source = new SyntheticCounterDevice(SampleCodeFormat.Int8, SyntheticWaveformKind.MonotonicCounter, false);
                source.Open();
                var config = new AcquisitionRequest { SampleRateHz = nominalRates[r] };
                config.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                config.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                source.Configure(config);
                var live = new PlanarLiveSession(source, SampleCodeFormat.Int8, new int[] { 0, 1 }, 65536, null);
                source.Start();
                source.PushBurst(1);
                double one;
                ok = ok && live.Store.PublishedG == 1 && live.Store.TryReadRawSample(1, 0, out one)
                    && one == SyntheticCounterDevice.ExpectedCounterInt8(0, 1);
                source.InjectWireGap(2);
                source.PushBurst(64);
                double after;
                ok = ok && live.Store.Gaps.TotalMissingSamples == 2
                    && live.Store.TryReadRawSample(0, 3, out after)
                    && after == SyntheticCounterDevice.ExpectedCounterInt8(3, 0);
                live.Dispose();
                source.Dispose();
            }
            SelfTestHost.Check(ok, "synthetic sessions preserve plane order, single samples, gaps, parallel bursts and disposal");
        }

        private static void CheckSyntheticHighRateAndLimits()
        {
            bool ok = true;
            bool debtOverflowRejected = false;
            try { SyntheticCounterDevice.AccumulatePacedDebt(double.MaxValue, 1.0, double.MaxValue); }
            catch (InvalidOperationException) { debtOverflowRejected = true; }
            ok = debtOverflowRejected && SyntheticCounterDevice.AccumulatePacedDebt(10, 0.5, 20) == 20;
            var source = new SyntheticCounterDevice(SampleCodeFormat.Int8, SyntheticWaveformKind.MonotonicCounter, false);
            source.Open();
            var req = new AcquisitionRequest { SampleRateHz = 12500000000.0 };
            req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            ok = ok && req.Validate(source.Capabilities) == null;
            req.SampleRateHz = double.NaN;
            ok = ok && req.Validate(source.Capabilities) != null;
            req.SampleRateHz = double.PositiveInfinity;
            ok = ok && req.Validate(source.Capabilities) != null;
            req.SampleRateHz = 12500000000.0;
            source.Configure(req);
            source.Start();
            source.InjectWireGap(long.MaxValue);
            bool rejectedBurst = false, rejectedGap = false;
            try { source.PushBurst(1); } catch (InvalidOperationException) { rejectedBurst = true; }
            try { source.InjectWireGap(1); } catch (InvalidOperationException) { rejectedGap = true; }
            ok = ok && rejectedBurst && rejectedGap && source.NextSampleIndex == long.MaxValue;
            source.Dispose();
            bool storeRejected = false, pyramidRejected = false;
            try { new PlanarAcquisitionStore(1, SampleCodeFormat.Int8, long.MaxValue, null); }
            catch (ArgumentOutOfRangeException) { storeRejected = true; }
            try { new SimdEnvelopePyramid(SampleCodeFormat.Int8, long.MaxValue); }
            catch (ArgumentOutOfRangeException) { pyramidRejected = true; }
            ok = ok && storeRejected && pyramidRejected;

            // A delayed consumer creates a debt larger than Int32.MaxValue. The
            // next burst must still be emitted, with the debt made observable.
            var paced = new SyntheticCounterDevice(SampleCodeFormat.Int8, SyntheticWaveformKind.MonotonicCounter, true);
            var gotSecond = new ManualResetEvent(false);
            int frames = 0;
            Exception fault = null;
            paced.PlanarDataAvailable += delegate(object sender, PlanarFrameEventArgs args)
            {
                int n = Interlocked.Increment(ref frames);
                if (n == 1) Thread.Sleep(100);
                if (n == 2) gotSecond.Set();
            };
            paced.Error += delegate(object sender, DeviceErrorEventArgs args) { fault = args.Exception; };
            paced.Open();
            var pacedRequest = new AcquisitionRequest { SampleRateHz = 100000000000.0 };
            pacedRequest.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            paced.Configure(pacedRequest);
            paced.Start();
            bool completed = gotSecond.WaitOne(5000);
            paced.Stop();
            ok = ok && completed && frames >= 2 && fault == null && paced.PacedBacklogSamples > int.MaxValue;
            paced.Dispose();
            gotSecond.Dispose();
            SelfTestHost.Check(ok, "synthetic nominal rates above 2 GS/s, paced debt, index overflow and retention limits");
        }

        private static void CheckSyntheticRetirement()
        {
            var source = new SyntheticCounterDevice(SampleCodeFormat.Int8, SyntheticWaveformKind.MonotonicCounter, true);
            var entered = new ManualResetEvent(false);
            var release = new ManualResetEvent(false);
            int callbacks = 0;
            source.PlanarDataAvailable += delegate
            {
                if (Interlocked.Increment(ref callbacks) == 1) { entered.Set(); release.WaitOne(); }
            };
            source.Open();
            var req = new AcquisitionRequest { SampleRateHz = 10000 };
            req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            source.Configure(req); source.Start();
            bool sawCallback = entered.WaitOne(5000);
            bool timedOut = false, refused = false;
            if (sawCallback)
            {
                try { source.Stop(); } catch (TimeoutException) { timedOut = true; }
                try { source.Configure(req); } catch (InvalidOperationException) { refused = true; }
            }
            release.Set();
            bool retired = SpinWait.SpinUntil(delegate { return source.State == DeviceState.Idle; }, 5000);
            if (retired) { source.Configure(req); source.Start(); source.Stop(); }
            source.Dispose(); entered.Dispose(); release.Dispose();
            SelfTestHost.Check(sawCallback && timedOut && refused && retired,
                "synthetic stop retains a blocked callback's ownership and refuses restart until it exits");
        }

        private sealed class FrameTestDevice : IPlanarAcquisitionDevice, IDeviceChannelClockDomains
        {
            private readonly object _sharedClock = new object();
            private readonly object _otherClock = new object();
            public bool IndependentClocks;
            public object ClockIdentityForChannel(string channelId)
            { return IndependentClocks && channelId == "CH2" ? _otherClock : _sharedClock; }
            public bool SupportsPlanarFrames { get { return true; } }
            public DeviceCapabilities Capabilities { get { return null; } }
            public DeviceState State { get { return DeviceState.Streaming; } }
            public event EventHandler<PlanarFrameEventArgs> PlanarDataAvailable;
            public event EventHandler<DeviceDataEventArgs> DataAvailable;
            public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
            public event EventHandler Completed { add { } remove { } }
            public void Open() { }
            public void Close() { }
            public void Configure(AcquisitionRequest request) { }
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }
            public void Emit(PlanarFrameGroup frame)
            {
                EventHandler<PlanarFrameEventArgs> handler = PlanarDataAvailable;
                if (handler != null) handler(this, new PlanarFrameEventArgs(frame));
            }
            public void EmitLegacyPair(long start, int count, bool estimated)
            {
                var frame = new DeviceFrame { FirstSampleIndex = start, SampleRateHz = 1000,
                    SampleIndexEstimated = estimated };
                for (int ch = 0; ch < 2; ch++)
                {
                    double[] values = new double[count];
                    for (int i = 0; i < count; i++) values[i] = start + i + 1000 * ch;
                    frame.Channels.Add(new DeviceChannelData { ChannelId = "CH" + (ch + 1), Analog = values, Unit = "V" });
                }
                EventHandler<DeviceDataEventArgs> handler = DataAvailable;
                if (handler != null) handler(this, new DeviceDataEventArgs(frame));
            }
            public void EmitLegacy(long start, bool estimated, params double[] values)
            {
                var frame = new DeviceFrame { FirstSampleIndex = start, SampleRateHz = 1000,
                    SampleIndexEstimated = estimated };
                frame.Channels.Add(new DeviceChannelData { ChannelId = "CH1", Analog = values, Unit = "V" });
                EventHandler<DeviceDataEventArgs> handler = DataAvailable;
                if (handler != null) handler(this, new DeviceDataEventArgs(frame));
            }
        }

        private static void CheckSessionRecordFormats()
        {
            bool ok = true;
            for (int mode = 0; mode < 3; mode++)
            {
                string path = Path.Combine(Path.GetTempPath(), "enf-planar-session-" + Guid.NewGuid().ToString("N") + ".enfdeep");
                try
                {
                    SampleCodeFormat format = mode == 0 ? SampleCodeFormat.Int8
                        : mode == 1 ? SampleCodeFormat.Int16 : SampleCodeFormat.Float64;
                    var source = new FrameTestDevice();
                    var live = new PlanarLiveSession(source, format, new int[] { 0 }, 65536, null);
                    var recorder = new DeepRecordStream(path, 1, 1000, 1024);
                    live.AttachDeepRecorder(recorder, null);
                    ChannelLinearMap map = ChannelLinearMap.Identity(16); map.Slope = 2; map.Intercept = 1;
                    var frame = new PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1000, Format = format,
                        ChannelIds = new string[] { "CH1" }, LinearMaps = new ChannelLinearMap[] { map }
                    };
                    if (mode == 0) frame.Int16Planes = new short[][] { new short[] { -512, 768 } };
                    else if (mode == 1) frame.Int8Planes = new sbyte[][] { new sbyte[] { -2, 3 } };
                    else frame.Float64Planes = new double[][] { new double[] { -2, 3 } };
                    source.Emit(frame);
                    ok = ok && live.FaultCount == 0 && live.RecorderRejectedChunks == 0 && recorder.Close();
                    double[] values = new double[2];
                    long read = DeepRecordStream.ReadAllChunks(path, delegate(int ch, long start, double[] data, int count)
                    { for (int i = 0; i < count; i++) values[(int)start + i] = data[i]; });
                    ok = ok && read == 2 && values[0] == (mode == 0 ? -1023 : -3)
                        && values[1] == (mode == 0 ? 1537 : 7);
                    frame.FirstSampleIndex = 2;
                    source.Emit(frame);
                    ok = ok && live.RecorderRejectedChunks == 1 && live.FaultCount == 0;
                    live.Dispose(); recorder.Dispose();
                }
                finally { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { ok = false; } }
            }
            SelfTestHost.Check(ok, "session recordings preserve affine calibration for all source encodings and expose recorder refusal");
        }

        private static void CheckSessionRecordInvalidAndGround()
        {
            bool ok = true;
            for (int mode = 0; mode < 3; mode++)
            for (int ground = 0; ground < 2; ground++)
            {
                string path = Path.Combine(Path.GetTempPath(), "enf-map-" + Guid.NewGuid().ToString("N") + ".enfdeep");
                try
                {
                    SampleCodeFormat format = mode == 0 ? SampleCodeFormat.Int8
                        : mode == 1 ? SampleCodeFormat.Int16 : SampleCodeFormat.Float64;
                    var source = new FrameTestDevice();
                    var live = new PlanarLiveSession(source, format, new int[] { 0 }, 65536, null);
                    var recorder = new DeepRecordStream(path, 1, 1000, 1024);
                    live.AttachDeepRecorder(recorder, null);
                    ChannelLinearMap map = ChannelLinearMap.Identity(16);
                    map.IsValid = ground != 0; map.IsGnd = ground != 0;
                    var frame = new PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1000, Format = format,
                        ChannelIds = new string[] { "CH1" }, LinearMaps = new ChannelLinearMap[] { map }
                    };
                    if (mode == 0) frame.Int8Planes = new sbyte[][] { new sbyte[] { -2, 3 } };
                    else if (mode == 1) frame.Int16Planes = new short[][] { new short[] { -2, 3 } };
                    else frame.Float64Planes = new double[][] { new double[] { -2, 3 } };
                    source.Emit(frame);
                    bool closed = recorder.Close();
                    int countRead = 0; bool valuesOk = true;
                    DeepRecordStream.ReadAllChunks(path, delegate(int ch, long start, double[] data, int count)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            valuesOk = valuesOk && (ground == 0 ? double.IsNaN(data[i]) : data[i] == 0.0);
                            countRead++;
                        }
                    });
                    ok = ok && closed && live.FaultCount == 0 && live.RecorderRejectedChunks == 0
                        && countRead == 2 && valuesOk;
                    live.Dispose(); recorder.Dispose();
                }
                finally { try { File.Delete(path); } catch (IOException) { ok = false; } }
            }
            SelfTestHost.Check(ok, "recorded invalid and ground maps replay as unavailable and zero across all codecs");
        }

        private static void CheckConcurrentRecorderClose()
        {
            bool ok = true;
            for (int fail = 0; fail < 2; fail++)
            {
                string path = Path.Combine(Path.GetTempPath(), "enf-close-" + Guid.NewGuid().ToString("N") + ".enfdeep");
                var reached = new ManualResetEvent(false);
                var release = new ManualResetEvent(false);
                var secondStarted = new ManualResetEvent(false);
                var secondDone = new ManualResetEvent(false);
                DeepRecordStream recorder = null;
                Thread first = null, second = null;
                bool firstResult = true, secondResult = true, reentrant = true;
                try
                {
                    recorder = new DeepRecordStream(path, 1, 1000, 1024);
                    ok = recorder.Append(0, 0, new double[] { 1, 2 }, 2) && ok;
                    int injectFailure = fail;
                    recorder.TestBeforeCloseTail = delegate
                    {
                        reentrant = recorder.Close();
                        reached.Set();
                        if (!release.WaitOne(5000)) throw new IOException("test close wait timed out");
                        if (injectFailure != 0) throw new IOException("injected tail failure");
                    };
                    first = new Thread(delegate() { firstResult = recorder.Close(); });
                    second = new Thread(delegate() { secondStarted.Set(); secondResult = recorder.Close(); secondDone.Set(); });
                    first.IsBackground = true; second.IsBackground = true;
                    first.Start();
                    bool entered = reached.WaitOne(5000);
                    if (entered) second.Start();
                    bool started = entered && secondStarted.WaitOne(5000);
                    bool returnedEarly = started && secondDone.WaitOne(150);
                    release.Set();
                    bool completed = first.Join(5000) && (!started || second.Join(5000));
                    ok = ok && entered && started && !returnedEarly && completed && !reentrant
                        && firstResult == (fail == 0) && secondResult == firstResult
                        && recorder.Close() == firstResult && (fail == 0 || recorder.WriteFaults > 0);
                }
                finally
                {
                    release.Set();
                    if (first != null && first.IsAlive) first.Join(5000);
                    if (second != null && second.IsAlive) second.Join(5000);
                    if (recorder != null) recorder.Dispose();
                    reached.Dispose(); release.Dispose(); secondStarted.Dispose(); secondDone.Dispose();
                    try { File.Delete(path); } catch (IOException) { ok = false; }
                }
            }
            SelfTestHost.Check(ok, "concurrent recorder close waits for finalization and returns the same success or tail fault");
        }

        private static void CheckDeepRecordRoundTrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "enf-planar-" + Guid.NewGuid().ToString("N") + ".enfdeep");
            bool ok = true;
            try
            {
                sbyte[] small = { -128, -1, 0, 127 };
                short[] wide = { short.MinValue, -1, 0, short.MaxValue };
                double[] doubles = new double[10000];
                for (int i = 0; i < doubles.Length; i++) doubles[i] = i * 0.125;
                using (var recorder = new DeepRecordStream(path, 3, 1000, 20000))
                {
                    ok = recorder.AppendRawInt8(0, 20, small, 0, small.Length, 0.5, 1.0)
                        && recorder.AppendRawInt16(1, 40, wide, 0, wide.Length, 0.25, -2.0)
                        && recorder.Append(2, 60, doubles, doubles.Length) && recorder.Close();
                }
                long[] seen = new long[3];
                long total = DeepRecordStream.ReadAllChunks(path, delegate(int ch, long start, double[] data, int count)
                {
                    if (ch < 0 || ch >= 3) { ok = false; return; }
                    long origin = ch == 0 ? 20 : ch == 1 ? 40 : 60;
                    if (start != origin + seen[ch]) ok = false;
                    for (int i = 0; i < count; i++)
                    {
                        int index = (int)(seen[ch] + i);
                        double expected = ch == 0 ? small[index] * 0.5 + 1.0
                            : ch == 1 ? wide[index] * 0.25 - 2.0 : doubles[index];
                        if (data[i] != expected) ok = false;
                    }
                    seen[ch] += count;
                });
                ok = ok && total == 10008 && seen[0] == 4 && seen[1] == 4 && seen[2] == 10000;

                // A forged count must be rejected before attempting a giant allocation.
                byte[] malformed = new byte[DeepRecordStream.HeaderBytes + DeepRecordStream.ChunkHeaderBytes];
                byte[] magic = System.Text.Encoding.ASCII.GetBytes(DeepRecordStream.Magic);
                Array.Copy(magic, malformed, magic.Length);
                int h = DeepRecordStream.HeaderBytes;
                malformed[h + 4] = 0xff; malformed[h + 5] = 0xff;
                malformed[h + 6] = 0xff; malformed[h + 7] = 0x7f;
                File.WriteAllBytes(path, malformed);
                bool refused = false;
                try { DeepRecordStream.ReadAllChunks(path, null); }
                catch (EndOfStreamException) { refused = true; }
                ok = ok && refused;
            }
            finally
            {
                try { File.Delete(path); } catch (IOException) { }
            }
            SelfTestHost.Check(ok, "deep raw and Float64 chunks round-trip in bounded slices; malformed lengths are rejected");
        }

        private static void CheckLargeGapRange()
        {
            var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            store.AppendFrameGroup(PulseFrame(0, 32, 1000000));
            GapLedgerSnapshot oldGaps = store.Gaps.GetSnapshot();
            store.AppendFrameGroup(PulseFrame(100000, 32, 1000000));
            PyramidAggregate aggregate = store.QueryExactRange(0, 0, 100031, oldGaps);
            PyramidAggregate hole = store.QueryExactRange(0, 32, 99999, null);
            bool ok = aggregate.HasGap && aggregate.ValidCount == 64 && aggregate.SumRaw == -64000
                && hole.HasGap && !hole.HasValid && hole.ValidCount == 0;
            SelfTestHost.Check(ok, "aggregate skips a large gap without scanning absent pyramid buckets");
        }

        private sealed class FaultingTraceSource : IScopeDataTraceSource
        {
            public void SampleScopeDataTrace(ScopeDataTrace trace) { throw new InvalidOperationException("test sampler fault"); }
        }

        private static void CheckScopeDataTrace()
        {
            var trace = ScopeDataTrace.CreateForTest();
            var other = ScopeDataTrace.CreateForTest();
            var workers = new Thread[4];
            for (int t = 0; t < workers.Length; t++)
            {
                workers[t] = new Thread(delegate()
                {
                    for (int i = 0; i < 5000; i++) trace.Record(ScopeDataTraceSite.FrameIn, i, 1, 0);
                });
                workers[t].Start();
            }
            foreach (var worker in workers) worker.Join();
            trace.Record(ScopeDataTraceSite.GapObserved, 12, 16, 0);
            string before = trace.Snapshot("periodic");
            bool ok = trace.Id != other.Id && before.Contains("FrameIn=20000,")
                && before.Contains("GapObserved=1,") && before.Contains(",12,16,0")
                && other.Snapshot("periodic").Contains("FrameIn=0,-1,0,0,0")
                && before.Contains("snapshot=non_atomic");
            trace.Dispose();
            trace.Record(ScopeDataTraceSite.FrameIn, 1, 1, 1);
            ok &= trace.Snapshot("end").Contains("FrameIn=20000,");
            trace.Dispose(); other.Dispose();
            SelfTestHost.Check(ok, "scope trace counters are bounded, concurrent, isolated per session and stop accepting records on dispose");

            var events = ScopeDataTrace.CreateForTest();
            for (int i = 0; i < ScopeDataTrace.EventCapacity + 44; i++) events.Record(ScopeDataTraceSite.GapObserved, i, i + 1, 0);
            string batch = events.DrainEvents();
            bool history = batch != null && batch.Contains("overwritten_total=44")
                && batch.Contains("event=45,") && batch.Contains("event=" + (ScopeDataTrace.EventCapacity + 44) + ",")
                && !batch.Contains("event=44,") && events.DrainEvents() == null
                && events.Snapshot("periodic").Contains("event_overwritten=44");
            events.Dispose();
            SelfTestHost.Check(history, "scope trace anomaly history is ordered, bounded, drained once and reports overwrite");

            var concurrentEvents = ScopeDataTrace.CreateForTest();
            var writers = new Thread[4];
            for (int t = 0; t < writers.Length; t++)
            {
                writers[t] = new Thread(delegate()
                {
                    for (int i = 0; i < 5000; i++) concurrentEvents.Record(ScopeDataTraceSite.GapObserved, i, i + 1, 0);
                });
                writers[t].Start();
            }
            foreach (var writer in writers) writer.Join();
            string eventSnap = concurrentEvents.Snapshot("periodic");
            long dropped = long.Parse(eventSnap.Split(new[] { "event_contended=" }, StringSplitOptions.None)[1].Split(' ')[0]);
            long overwritten = long.Parse(eventSnap.Split(new[] { "event_overwritten=" }, StringSplitOptions.None)[1].Split(' ')[0]);
            string concurrentBatch = concurrentEvents.DrainEvents();
            long retained = Math.Min((long)ScopeDataTrace.EventCapacity, 20000L - dropped);
            int batchCount = concurrentBatch == null ? 0 : concurrentBatch.Split(new[] { " event=" }, StringSplitOptions.None).Length - 1;
            bool concurrentOk = eventSnap.Contains("GapObserved=20000,") && dropped >= 0 && dropped <= 20000
                && overwritten == Math.Max(0L, 20000L - dropped - ScopeDataTrace.EventCapacity) && batchCount == retained;
            concurrentEvents.Dispose();
            SelfTestHost.Check(concurrentOk, "scope trace accounts for overwritten and contended event records under concurrent writers");

            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                bool enabled = ScopeDataTrace.IsEnabled;
                bool wiring = enabled == (session.Trace != null);
                var frame = Frame(0, 4, 1000); frame.ChannelIds = new[] { "CH1", "CH2" }; device.Emit(frame);
                frame = Frame(8, 4, 1000); frame.ChannelIds = new[] { "CH1", "CH2" }; device.Emit(frame);
                var a = new PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                var reader = new PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                reader.Read(8);
                session.MeasurePlane(0, 0.01, new ScopeChannel());
                frame.ChannelIds = new[] { "bad", "CH2" }; device.Emit(frame);
                if (enabled && session.Trace != null)
                {
                    string report = session.Trace.Snapshot("periodic");
                    wiring &= report.Contains("FrameIn=3,") && report.Contains("FrameAccepted=2,")
                        && report.Contains("GapObserved=1,") && report.Contains("RejectOrder=1,")
                        && report.Contains("SyncRead=1,") && report.Contains("MeasurePlane0=1,");
                }
                SelfTestHost.Check(wiring, "scope trace opt-in wires ingress, gap, rejection, synchronized read and per-plane measurement");
            }
            finally { session.Dispose(); device.Dispose(); }

            if (ScopeDataTrace.IsEnabled)
            {
                var faulting = ScopeDataTrace.TryCreateFromEnvironment(new FaultingTraceSource());
                bool isolated = faulting != null && SpinWait.SpinUntil(delegate
                {
                    return !faulting.Snapshot("periodic").Contains("DeviceSampleException=0,");
                }, 3000);
                if (faulting != null) faulting.Dispose();
                SelfTestHost.Check(isolated, "scope trace timer isolates and records optional sampler exceptions");
            }
        }

        private static void CheckGapSnapshotPublication()
        {
            var ledger = new GapLedger();
            ledger.RecordGap(10, 20);
            GapLedgerSnapshot first = ledger.GetSnapshot();
            bool ok = object.ReferenceEquals(first, ledger.GetSnapshot()) && first.Count == 1
                && first.TotalGapEvents == 1 && first.TotalMissingSamples == 10;
            ledger.PruneBefore(20);
            ledger.RecordGap(30, 35);
            ledger.RecordGap(40, 45);
            GapLedgerSnapshot second = ledger.GetSnapshot();
            ok = ok && first.Count == 1 && first[0].StartG == 10 && first[0].EndG == 20
                && first.TotalGapEvents == 1 && first.TotalMissingSamples == 10
                && second.Count == 2 && second[0].StartG == 30 && second[1].EndG == 45
                && second.TotalGapEvents == 3 && second.TotalMissingSamples == 20;
            ledger.Reset();
            GapLedgerSnapshot reset = ledger.GetSnapshot();
            ok = ok && reset.Count == 0 && reset.TotalGapEvents == 0 && second.Count == 2;
            ledger.RecordGap(50, 52);
            GapLedgerSnapshot afterReset = ledger.GetSnapshot();
            ok = ok && afterReset.Count == 1 && afterReset[0].StartG == 50
                && afterReset.TotalGapEvents == 1 && afterReset.TotalMissingSamples == 2;
            SelfTestHost.Check(ok, "lazy gap snapshots preserve immutable prior versions, prune, totals and reset");
        }

        private static void CheckGapCapacity()
        {
            PlanarAcquisitionStore store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
            bool ok = store.AppendFrameGroup(Frame(0, 1, 1.0));
            for (int i = 1; i <= GapLedger.MaxRetainedIntervals + 1; i++)
            {
                if (!store.AppendFrameGroup(Frame(i * 2L, 1, 1.0))) ok = false;
            }
            double value;
            ok = ok && store.FirstValidG == 2 && !store.TryReadRawSample(0, 0, out value)
                && store.TryReadRawSample(0, 2, out value) && value == 2.0
                && !store.TryReadRawSample(0, 3, out value)
                && store.Gaps.RetainedIntervalCount == GapLedger.MaxRetainedIntervals;
            SelfTestHost.Check(ok, "gap ledger capacity retires old data rather than inventing missing samples");
        }

        private static void CheckPublicationAndGaps()
        {
            double[] rates = { 1.0, 1000000.0, 250000000.0, 1000000000.0 };
            bool continuity = true;
            foreach (double rate in rates)
            {
                PlanarAcquisitionStore store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 65536, null);
                continuity = continuity && store.AppendFrameGroup(Frame(0, 1, rate)) && store.PublishedG == 1;
                double a, b;
                continuity = continuity && store.TryReadRawSample(0, 0, out a) && a == 0.0
                    && store.TryReadRawSample(1, 0, out b) && b == 1000.0;
                continuity = continuity && store.AppendFrameGroup(Frame(1, 9, rate));
                continuity = continuity && store.AppendFrameGroup(Frame(20, 172, rate));
                PyramidAggregate all = store.QueryExactRange(0, 0, 191, null);
                long expectedSum = 191L * 192L / 2L - 145L;
                continuity = continuity && all.HasGap && all.ValidCount == 182 && all.SumRaw == expectedSum
                    && store.Gaps.GetSnapshot().CountMissingInclusive(0, 191) == 10;
                continuity = continuity && !store.TryReadRawSample(0, 10, out a);
                PlanarFrameGroup incomplete = Frame(192, 8, rate);
                incomplete.Int16Planes[1] = new short[2];
                continuity = continuity && !store.AppendFrameGroup(incomplete) && store.PublishedG == 192;
                continuity = continuity && store.AppendFrameGroup(Frame(192, 8, rate)) && store.PublishedG == 200;
            }
            SelfTestHost.Check(continuity, "planar publication, multi-channel samples, gaps and incomplete-frame rejection at nominal rates");
        }

        private static void CheckPlanarStandaloneOverviewAndRetainedBounds()
        {
            const int requestedRetention = 65536;
            const double rate = 10000.0;
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, requestedRetention, null);
            long cap = store.RetentionCapacitySamples;
            bool ok = true;
            long firstG = 0, pubG = 0; double firstSec = 0, lastSec = 0, dt = 0;
            ok = ok && !store.TryGetRetainedTimeBounds(out firstG, out pubG, out firstSec, out lastSec, out dt);

            const int blocks = 40; // 40 * 4096 = 163840 > 131072 actual 2-page ring capacity
            for (int blk = 0; blk < blocks; blk++)
            {
                long g0 = blk * 4096L;
                var ch0 = new short[4096];
                var ch1 = new short[4096];
                for (int i = 0; i < 4096; i++)
                {
                    ch0[i] = (short)((g0 + i == 112345L) ? 30000 : ((i & 1) == 0 ? 500 : -500));
                    ch1[i] = (short)((g0 + i == 154321L) ? -30000 : 100);
                }
                ok = ok && store.AppendFrameGroup(new PlanarFrameGroup
                {
                    FirstSampleIndex = g0, SampleCount = 4096, SampleRateHz = rate,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new string[] { "CH1", "CH2" },
                    Int16Planes = new short[][] { ch0, ch1 }
                });
            }

            long totalSamples = blocks * 4096L;
            bool gotBounds = store.TryGetRetainedTimeBounds(out firstG, out pubG, out firstSec, out lastSec, out dt);
            long expectedFloor = store.FirstValidG;
            // Ring pages retire whole 65536-sample pages on wrap: entering page 2 evicts page 0 -> FirstValidG == 65536
            ok = ok && gotBounds && expectedFloor == 65536L && firstG == expectedFloor && pubG == totalSamples
                && Math.Abs(firstSec - firstG / rate) < 1e-12
                && Math.Abs(lastSec - (pubG - 1L) / rate) < 1e-12
                && Math.Abs(dt - 1.0 / rate) < 1e-15;

            var maps = new ChannelLinearMap[]
            {
                ChannelLinearMap.Identity(16),
                ChannelLinearMap.Identity(16)
            };
            var builder = new PlanarDisplayFrameBuilder(store, 2048, 320);
            bool builtWin = builder.TryBuild(lastSec - 0.5, lastSec + 0.5 / rate, maps);
            ok = ok && builtWin
                && builder.LastAttemptCount >= 1
                && Math.Abs(builder.StoreFirstValidSeconds - firstSec) < 1e-12
                && Math.Abs(builder.StorePublishedLastSeconds - lastSec) < 1e-12;

            bool builtOv1 = builder.TryBuildOverview(maps);
            int ovCount = builder.OverviewBucketCount;
            double[] ovRef0 = builder.OverviewMin[0];
            ok = ok && builtOv1 && ovCount == PlanarDisplayFrameBuilder.MaxOverviewBuckets
                && Math.Abs(builder.OverviewMinSeconds - firstSec) < 1e-12
                && Math.Abs(builder.OverviewMaxSeconds - lastSec) < 1e-12;

            bool sawCh1NegSpike = false;
            for (int b = 0; b < ovCount; b++)
            {
                if (builder.OverviewHas[1][b] && builder.OverviewMin[1][b] <= -29999.0)
                    sawCh1NegSpike = true;
            }
            ok = ok && sawCh1NegSpike;

            // Second overview call reuses identical preallocated buffers (zero LOH churn)
            bool builtOv2 = builder.TryBuildOverview(maps);
            ok = ok && builtOv2 && object.ReferenceEquals(ovRef0, builder.OverviewMin[0]);
            SelfTestHost.Check(ok, "M5 standalone retained bounds, retry tracking and zero-LOH 320-bucket overview",
                "cap=" + cap + " firstG=" + firstG + " pubG=" + pubG + " gotBounds=" + gotBounds
                + " builtWin=" + builtWin + " builtOv1=" + builtOv1 + " ovCount=" + ovCount
                + " sawSpike=" + sawCh1NegSpike + " builtOv2=" + builtOv2);
        }

        private static void CheckSynchronizedChannelAlignedSkip()
        {
            var cursors = new long[] { 100L, 100L, 102L };
            var buffered = new int[] { 2000, 2000, 1998 };
            var skipNone = StreamDrain.EvaluateSynchronizedSkip(cursors, buffered, 3, 2500, 500);
            var skipExcess = StreamDrain.EvaluateSynchronizedSkip(cursors, buffered, 3, 1000, 400);
            var skipAsym = StreamDrain.EvaluateSynchronizedSkip(cursors, new int[] { 2000, 2000, 1996 }, 3, 1000, 400);
            bool ok = !skipNone.ShouldSkip && skipExcess.ShouldSkip
                && skipExcess.TargetWireIndex == 1700L && skipExcess.SkippedSamples == 1600L
                && skipAsym.ShouldSkip && skipAsym.TargetWireIndex == 1698L && skipAsym.SkippedSamples == 1598L;

            var highCursors = new long[] { long.MaxValue - 5000L, long.MaxValue - 5000L };
            var highBuffered = new int[] { 5000, 5000 };
            var skipSafe = StreamDrain.EvaluateSynchronizedSkip(highCursors, highBuffered, 2, 1000, 200);
            ok = ok && skipSafe.ShouldSkip && skipSafe.TargetWireIndex == long.MaxValue - 200L;
            var satSkip = StreamDrain.EvaluateSynchronizedSkip(
                new long[] { long.MaxValue - 10L, long.MaxValue - 10L }, highBuffered, 2, 1000, 200);
            ok = ok && !satSkip.ShouldSkip;

            var dev = new FrameTestDevice();
            var session = new PlanarLiveSession(dev, SampleCodeFormat.Float64, new int[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            var stage1 = new PlanarChannelStreamSource(session, dev, 0, "CH1", 1000);
            var stage2 = new PlanarChannelStreamSource(session, dev, 1, "CH2", 1000);

            var a0 = new double[1200]; var b0 = new double[1200];
            for (int i = 0; i < 1200; i++) { a0[i] = i; b0[i] = 1000 + i; }
            var a1 = new double[800]; var b1 = new double[800];
            for (int i = 0; i < 800; i++) { a1[i] = 1200 + i; b1[i] = 2200 + i; }
            dev.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 1200, SampleRateHz = 1000,
                Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1", "CH2" }, Float64Planes = new[] { a0, b0 } });
            dev.Emit(new PlanarFrameGroup { FirstSampleIndex = 1200, SampleCount = 800, SampleRateHz = 1000,
                Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1", "CH2" }, Float64Planes = new[] { a1, b1 } });

            double[] c1 = stage1.Generate(100);
            double[] c2 = stage2.Generate(120);
            ok = ok && c1.Length == 100 && c2.Length == 120
                && stage1.EmitWireIndex == 100L && stage2.EmitWireIndex == 120L;

            var cCursors = new long[] { stage1.EmitWireIndex, stage2.EmitWireIndex };
            var cBuf = new int[] { stage1.BufferedCount, stage2.BufferedCount };
            var d = StreamDrain.EvaluateSynchronizedSkip(cCursors, cBuf, 2, 1000, 300);
            ok = ok && d.ShouldSkip && d.TargetWireIndex == 1700L;

            stage1.SyncCursorTo(d.TargetWireIndex);
            stage2.SyncCursorTo(d.TargetWireIndex);
            ok = ok && stage1.EmitWireIndex == 1700L && stage2.EmitWireIndex == 1700L
                && stage1.OverflowDroppedSamples == 0 && stage2.OverflowDroppedSamples == 0;

            double[] post1 = stage1.Generate(10);
            double[] post2 = stage2.Generate(10);
            ok = ok && post1.Length == 10 && post2.Length == 10
                && Math.Abs(post1[0] - 1700.0) < 1e-12
                && Math.Abs(post2[0] - 2700.0) < 1e-12;

            session.Dispose();
            SelfTestHost.Check(ok, "M3 synchronized channel-aligned skip advances multi-channel planar wire cursors together with zero overflow inflation");
        }

        private static void CheckPlanarFftTapContiguousConditionedAndGapSafe()
        {
            var dev = new FrameTestDevice();
            using (var session = new PlanarLiveSession(
                dev, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
            {
                var sc0 = new ScopeChannel();
                sc0.Configure(10.0, ChannelCoupling.DC, false, true, 2.0, -1.5);
                var sc1 = new ScopeChannel();
                sc1.Configure(1.0, ChannelCoupling.AC, false, false, 1.0, 0.0);
                var channels = new[] { sc0, sc1 };
                var fftTap = new PlanarFftTap(session, channels, 2);

                const int N0 = 4096;
                const double Fs1 = 100000.0;
                var ch0Init = new short[N0];
                var ch1Init = new short[N0];
                for (int i = 0; i < N0; i++)
                {
                    ch0Init[i] = (short)((i % 64) - 32);
                    ch1Init[i] = (short)(3000 + (short)Math.Round(1000.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / Fs1)));
                }
                var maps = new[]
                {
                    new ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" },
                    new ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" }
                };

                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0,
                    SampleCount = N0,
                    SampleRateHz = Fs1,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0Init, ch1Init },
                    LinearMaps = maps
                });

                long curG = 0L, curEpoch = 0L;
                bool curOk = fftTap.TryGetCursor(0, out curG, out curEpoch);
                var buf0 = new double[N0];
                var buf1 = new double[N0];
                PlanarFftSnapshotInfo info0, info1;
                bool read0 = fftTap.TrySnapshotLatest(0, buf0, out info0);
                bool read1 = fftTap.TrySnapshotLatest(1, buf1, out info1);
                double expected0First = -(ch0Init[0] * 0.001 * 10.0 * 2.0 - 1.5);
                double expected0Last = -(ch0Init[N0 - 1] * 0.001 * 10.0 * 2.0 - 1.5);
                double mean1 = 0.0;
                for (int i = 0; i < N0; i++) mean1 += buf1[i];
                mean1 /= N0;

                bool ok1 = curOk && curG == N0 && read0 && read1
                    && info0.Copied == N0 && info0.EndPublishedG == N0
                    && Math.Abs(info0.SampleRateHz - Fs1) < 1e-6
                    && info0.LastHoleMissingSamples == 0
                    && info0.ObservedFrontEnd != null && info0.ObservedFrontEnd.Invert
                    && Math.Abs(buf0[0] - expected0First) < 1e-9
                    && Math.Abs(buf0[N0 - 1] - expected0Last) < 1e-9
                    && Math.Abs(mean1) < 0.25; // AC removed +3.0 V DC bias cleanly

                // Inject a 500-sample wire gap [4096..4596): TrySnapshotLatest MUST clamp to the 1024-sample post-gap tail
                const int NPostGap = 1024;
                var ch0Gap = new short[NPostGap];
                var ch1Gap = new short[NPostGap];
                for (int i = 0; i < NPostGap; i++)
                {
                    ch0Gap[i] = (short)(100 + i);
                    ch1Gap[i] = (short)Math.Round(1000.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / Fs1));
                }
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 4596,
                    SampleCount = NPostGap,
                    SampleRateHz = Fs1,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0Gap, ch1Gap },
                    LinearMaps = maps
                });
                PlanarFftSnapshotInfo infoGap;
                bool readGap = fftTap.TrySnapshotLatest(0, buf0, out infoGap);
                double expGapFirst = -(ch0Gap[0] * 0.001 * 10.0 * 2.0 - 1.5);
                double expGapLast = -(ch0Gap[NPostGap - 1] * 0.001 * 10.0 * 2.0 - 1.5);
                bool ok2 = readGap && infoGap.Copied == NPostGap && infoGap.EndPublishedG == 5620
                    && infoGap.LastHoleMissingSamples == 500 && infoGap.LastHoleSeq == 4596
                    && Math.Abs(buf0[0] - expGapFirst) < 1e-9
                    && Math.Abs(buf0[NPostGap - 1] - expGapLast) < 1e-9;

                // Emit a rate transition at 5620 (200 kS/s): snapshot must NEVER bridge 100 kS/s and 200 kS/s segments
                const int NRate2 = 512;
                const double Fs2 = 200000.0;
                var ch0Rate2 = new short[NRate2];
                var ch1Rate2 = new short[NRate2];
                for (int i = 0; i < NRate2; i++) ch0Rate2[i] = (short)(500 + i);
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 5620,
                    SampleCount = NRate2,
                    SampleRateHz = Fs2,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0Rate2, ch1Rate2 },
                    LinearMaps = maps
                });
                PlanarFftSnapshotInfo infoRate;
                bool readRate = fftTap.TrySnapshotLatest(0, buf0, out infoRate);
                bool epochBefore = fftTap.IsEpochCurrent(0, infoRate.EpochToken);
                sc0.Configure(1.0, ChannelCoupling.DC, false, false, 1.0, 0.0);
                bool epochAfterEdit = fftTap.IsEpochCurrent(0, infoRate.EpochToken);
                long newCurG = 0L, newCurEpoch = 0L;
                bool curAfterEdit = fftTap.TryGetCursor(0, out newCurG, out newCurEpoch);
                bool ok3 = readRate && infoRate.Copied == NRate2 && infoRate.EndPublishedG == 6132
                    && Math.Abs(infoRate.SampleRateHz - Fs2) < 1e-6
                    && epochBefore && !epochAfterEdit && curAfterEdit && newCurEpoch != infoRate.EpochToken;

                SelfTestHost.Check(ok1 && ok2 && ok3,
                    "M1 PlanarFftTap reads conditioned contiguous tails directly from planar storage and never stitches across gaps, rate breaks, or front-end edits");
            }
        }

        private static void CheckPlanarTapFrontEndInputRate()
        {
            var dev = new FrameTestDevice();
            var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new short[128]; var b = new short[128];
                for (int i = 0; i < a.Length; i++) { a[i] = (short)i; b[i] = (short)(100 + i); }
                dev.Emit(new PlanarFrameGroup {
                    FirstSampleIndex = 0, SampleCount = a.Length, SampleRateHz = 1000,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { a, b }
                });
                var ch0 = new ScopeChannel(); var ch1 = new ScopeChannel();
                ch0.SetSampleRate(500); ch1.SetSampleRate(500);
                long rev0 = ch0.BeginFrontEndObservation(), rev1 = ch1.BeginFrontEndObservation();
                var fft = new PlanarFftTap(session, new[] { ch0, ch1 }, 2);
                fft.SetAcquisitionProcessing(AcquireMode.HighRes, 2, 1);
                var buf = new double[32]; PlanarFftSnapshotInfo info;
                bool fftOk = fft.TrySnapshotLatest(0, buf, out info) && info.Copied == 32
                    && info.SampleRateHz == 250 && info.ObservedFrontEnd != null
                    && info.ObservedFrontEnd.ProcessingSampleRateHz == 500
                    && Math.Abs(buf[0] - 1.5) < 1e-12 && Math.Abs(buf[31] - 125.5) < 1e-12
                    && ch0.BeginFrontEndObservation() == rev0;
                var mso = new[] { new double[16], new double[16] };
                int copied, mask; long end; double rate; string refusal;
                bool msoOk = fft.TrySnapshotSynchronizedTail(16, mso, out copied, out mask, out end, out rate, out refusal)
                    && copied == 16 && mask == 3 && end == 128 && rate == 250 && refusal == null
                    && Math.Abs(mso[0][0] - 65.5) < 1e-12 && Math.Abs(mso[1][0] - 165.5) < 1e-12
                    && ch0.BeginFrontEndObservation() == rev0 && ch1.BeginFrontEndObservation() == rev1;
                var stft = new PlanarStftTap(session, new[] { ch0, ch1 }, 2);
                stft.SetAcquisitionProcessing(AcquireMode.HighRes, 2, 1);
                PlanarStftHeadInfo head; PlanarStftReadResult result;
                bool stftOk = stft.TryGetHead(out head) && head.SampleRateHz == 250
                    && stft.TryReadNew(1, 0, 250, head.Generation, buf, out result)
                    && result.Copied == 32 && result.NextG == 128 && result.SampleRateHz == 250
                    && Math.Abs(buf[0] - 101.5) < 1e-12 && Math.Abs(buf[31] - 225.5) < 1e-12
                    && ch1.BeginFrontEndObservation() == rev1;
                SelfTestHost.Check(fftOk && msoOk && stftOk,
                    "planar FFT, synchronized MSO and STFT keep the pre-HighRes front-end clock while publishing the acquired rate",
                    "fft=" + fftOk + " mso=" + msoOk + " stft=" + stftOk);
            }
            finally { session.Dispose(); dev.Dispose(); }
        }

        private static void CheckPlanarStftTapContiguousGapsRateBreaksAndWrapLag()
        {
            var dev = new FrameTestDevice();
            using (var session = new PlanarLiveSession(
                dev, SampleCodeFormat.Int16, new int[] { 0, 1 }, 8192, null, new[] { "CH1", "CH2" }))
            {
                var sc0 = new ScopeChannel();
                sc0.Configure(10.0, ChannelCoupling.DC, false, true, 2.0, -1.5);
                var sc1 = new ScopeChannel();
                sc1.Configure(1.0, ChannelCoupling.AC, false, false, 1.0, 0.0);
                var channels = new[] { sc0, sc1 };
                var stftTap = new PlanarStftTap(session, channels, 2);

                const int N0 = 4096;
                const double Fs1 = 100000.0;
                var ch0Init = new short[N0];
                var ch1Init = new short[N0];
                for (int i = 0; i < N0; i++)
                {
                    ch0Init[i] = (short)((i % 64) - 32);
                    ch1Init[i] = (short)(3000 + (short)Math.Round(1000.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / Fs1)));
                }
                var maps = new[]
                {
                    new ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" },
                    new ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" }
                };

                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0,
                    SampleCount = N0,
                    SampleRateHz = Fs1,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0Init, ch1Init },
                    LinearMaps = maps
                });

                PlanarStftHeadInfo head;
                bool headOk = stftTap.TryGetHead(out head);
                var buf = new double[4096];
                PlanarStftReadResult r1;
                bool read1 = stftTap.TryReadNew(0, 0L, head.SampleRateHz, head.Generation, buf, out r1);
                double exp0First = -(ch0Init[0] * 0.001 * 10.0 * 2.0 - 1.5);
                double exp0Last = -(ch0Init[N0 - 1] * 0.001 * 10.0 * 2.0 - 1.5);
                bool ok1 = headOk && head.IsValid && head.PublishedG == N0
                    && Math.Abs(head.SampleRateHz - Fs1) < 1e-6
                    && read1 && r1.Copied == N0 && r1.GapMissing == 0 && r1.SkippedFromOldest == 0
                    && r1.NextG == N0 && !r1.RateMismatch
                    && Math.Abs(buf[0] - exp0First) < 1e-9
                    && Math.Abs(buf[N0 - 1] - exp0Last) < 1e-9;

                // Emit post-gap block [4596..5620) leaving a 500-sample wire gap [4096..4596),
                // then read from cursor 3000 so pre-gap tail [3000..4096) + 500 gap arrive together in order
                const int NPostGap = 1024;
                var ch0Gap = new short[NPostGap];
                var ch1Gap = new short[NPostGap];
                for (int i = 0; i < NPostGap; i++) ch0Gap[i] = (short)(200 + i);
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 4596,
                    SampleCount = NPostGap,
                    SampleRateHz = Fs1,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0Gap, ch1Gap },
                    LinearMaps = maps
                });
                PlanarStftReadResult rGapPre, rGapPost;
                bool readGapPre = stftTap.TryReadNew(0, 3000L, Fs1, head.Generation, buf, out rGapPre);
                bool readGapPost = stftTap.TryReadNew(0, rGapPre.NextG, Fs1, head.Generation, buf, out rGapPost);
                bool ok2 = readGapPre && rGapPre.Copied == 1096 && rGapPre.GapMissing == 500 && rGapPre.NextG == 4596
                    && readGapPost && rGapPost.Copied == NPostGap && rGapPost.GapMissing == 0 && rGapPost.NextG == 5620;

                // Emit rate break at 5620 -> 200 kS/s and check TryGetSegmentSpanAt + clamp + RateMismatch
                const int NRate2 = 512;
                const double Fs2 = 200000.0;
                var ch0Rate2 = new short[NRate2];
                var ch1Rate2 = new short[NRate2];
                for (int i = 0; i < NRate2; i++) ch0Rate2[i] = (short)(700 + i);
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 5620,
                    SampleCount = NRate2,
                    SampleRateHz = Fs2,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0Rate2, ch1Rate2 },
                    LinearMaps = maps
                });
                var snapAxis = session.Store.CaptureSnapshot();
                TimeAxisBreak seg1;
                long nextSegStart;
                bool gotSpan = snapAxis.TimeAxis.TryGetSegmentSpanAt(5000L, out seg1, out nextSegStart);

                PlanarStftReadResult rPreRate, rAtRate, rNewRate;
                bool readPreRate = stftTap.TryReadNew(0, 5000L, Fs1, head.Generation, buf, out rPreRate);
                bool readAtRate = stftTap.TryReadNew(0, rPreRate.NextG, Fs1, head.Generation, buf, out rAtRate);
                PlanarStftHeadInfo head2;
                bool head2Ok = stftTap.TryGetHead(out head2);
                bool readNewRate = stftTap.TryReadNew(0, 5620L, Fs2, head2.Generation, buf, out rNewRate);
                bool ok3 = gotSpan && nextSegStart == 5620L
                    && seg1.SecondsPerSample > 0.0
                    && Math.Abs((1.0 / seg1.SecondsPerSample) - Fs1) < 1e-6
                    && readPreRate && rPreRate.Copied == 620 && rPreRate.NextG == 5620L && !rPreRate.RateMismatch
                    && readAtRate && rAtRate.RateMismatch
                    && head2Ok && Math.Abs(head2.SampleRateHz - Fs2) < 1e-6
                    && readNewRate && rNewRate.Copied == NRate2 && rNewRate.NextG == 6132L;

                // Overflow / wrap beyond 2-page (131,072-sample) minimum retention tracks
                // SkippedFromOldest + TotalLagSamples, and front-end change updates conditioning cleanly
                const int WrapChunk = 32768;
                const int WrapRounds = 4; // 4 * 32768 = 131072 -> PublishedG = 137204 > 131072
                var bigBuf = new short[WrapChunk];
                long emitCursor = 6132L;
                for (int w = 0; w < WrapRounds; w++)
                {
                    dev.Emit(new PlanarFrameGroup
                    {
                        FirstSampleIndex = emitCursor,
                        SampleCount = WrapChunk,
                        SampleRateHz = Fs2,
                        Format = SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2" },
                        Int16Planes = new[] { bigBuf, bigBuf },
                        LinearMaps = maps
                    });
                    emitCursor += WrapChunk;
                }
                PlanarStftReadResult rWrap;
                bool readWrap = stftTap.TryReadNew(0, 0L, Fs2, head2.Generation, buf, out rWrap);
                sc0.Configure(1.0, ChannelCoupling.DC, false, false, 2.0, 0.5);
                var ch0Gain = new short[256];
                var ch1Gain = new short[256];
                for (int i = 0; i < 256; i++) ch0Gain[i] = 1000;
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = emitCursor,
                    SampleCount = 256,
                    SampleRateHz = Fs2,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0Gain, ch1Gain },
                    LinearMaps = maps
                });
                PlanarStftHeadInfo head3;
                bool head3Ok = stftTap.TryGetHead(out head3);
                PlanarStftReadResult rGain;
                bool readGain = stftTap.TryReadNew(0, emitCursor, Fs2, head3.Generation, buf, out rGain);
                double expGain = 1000 * 0.001 * 1.0 * 2.0 + 0.5; // slope 0.001 * probe 1.0 * scale 2.0 + offset 0.5
                bool ok4 = readWrap && rWrap.SkippedFromOldest > 0 && stftTap.TotalLagSamples == rWrap.SkippedFromOldest
                    && head3Ok && head3.Generation == head2.Generation
                    && readGain && rGain.Copied == 256 && Math.Abs(buf[0] - expGain) < 1e-9;

                SelfTestHost.Check(ok1 && ok2 && ok3 && ok4,
                    "Option B PlanarStftTap streams contiguous conditioned slices, gap boundaries, rate-break clamps, and wrap-lag accounting directly from planar storage");
            }
        }

        private static void CheckStftPartialRateBoundaryProgress()
        {
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect,
                AcquireMode.HighRes, AcquireMode.Envelope })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.DC, false, false);
                    var tap = new PlanarStftTap(session, new[] { channel }, 1); tap.SetAcquisitionProcessing(mode, 3, 2);
                    int group = (int)PlanarConditioningTracker.RawSamplesPerProcessingGroup(mode, 3);
                    Action<long, int, double> append = delegate(long first, int n, double rate)
                    {
                        var data = new short[n]; for (int i = 0; i < n; i++) data[i] = (short)(first + i + 1);
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = n, SampleRateHz = rate,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } });
                    };
                    append(0, group + 1, 1200);
                    PlanarStftHeadInfo head; tap.TryGetHead(out head);
                    var buffer = new double[20]; PlanarStftReadResult dry, frozen, first, second, newRate, onlyTail;
                    double oldRate = PlanarConditioningTracker.EffectiveProcessedRateHz(1200, mode, 3);
                    bool beforeAppend = tap.TryReadNew(0, group, oldRate, head.Generation, buffer, out dry);
                    append(group + 1, 2 * group, 2400);
                    bool frozenRead = tap.TryReadNewAtEnd(0, group, group + 1, oldRate, head.Generation, buffer, out frozen);
                    bool a = tap.TryReadNew(0, 0, oldRate, head.Generation, buffer, out first);
                    bool b = tap.TryReadNew(0, first.NextG, oldRate, head.Generation, buffer, out second);
                    bool c = tap.TryReadNew(0, group + 1,
                        PlanarConditioningTracker.EffectiveProcessedRateHz(2400, mode, 3), head.Generation, buffer, out newRate);
                    bool tailRead = tap.TryReadNew(0, group, oldRate, head.Generation, buffer, out onlyTail);
                    long rawSpacing = PlanarConditioningTracker.RawSamplesPerOutputSample(mode, 3);
                    bool ok = head.RawSamplesPerOutput == rawSpacing
                        && PlanarStftTap.RawSpanForOutputSamples(10, rawSpacing) == 10 * rawSpacing
                        && beforeAppend && dry.NextG == group && dry.Copied == 0 && !dry.RateBoundaryReached
                        && frozenRead && frozen.NextG == group + 1 && frozen.RateBoundaryReached && frozen.DiscardedRawSamples == 1
                        && a && first.Copied > 0 && first.NextG == group + 1 && first.RateBoundaryReached
                        && first.DiscardedRawSamples == 1 && first.GapMissing == 0
                        && b && second.RateMismatch && second.NextG == group + 1
                        && c && !newRate.RateMismatch && newRate.Copied > 0 && newRate.NextG == 3 * group + 1
                        && tailRead && onlyTail.Copied == 0 && onlyTail.RateBoundaryReached
                        && onlyTail.DiscardedRawSamples == 1 && onlyTail.NextG == group + 1;
                    SelfTestHost.Check(ok, "STFT " + mode + " advances a partial old-rate group to the seam",
                        "dry=" + dry.NextG + " frozen=" + frozen.NextG + " first=" + first.Copied + "/" + first.NextG
                        + " second=" + second.Copied + "/" + second.NextG + " mismatch=" + second.RateMismatch);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckStftRetentionAndSeamAccounting()
        {
            bool overflow = PlanarStftTap.RawSpanForOutputSamples(long.MaxValue, 2) == long.MaxValue
                && PlanarStftTap.RawSpanForOutputSamples(5, 3) == 15;
            bool badSpan = false;
            try { PlanarStftTap.RawSpanForOutputSamples(1, 0); } catch (ArgumentOutOfRangeException) { badSpan = true; }
            SelfTestHost.Check(overflow && badSpan, "STFT output-to-raw sizing saturates and rejects invalid ratios");
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.DC, false, false);
                var tap = new PlanarStftTap(session, new[] { channel }, 1);
                tap.SetAcquisitionProcessing(AcquireMode.Sample, 3, 1);
                var map = new[] { ChannelLinearMap.Identity(16) };
                Action<long, int> emit = delegate(long first, int n)
                {
                    var data = new short[n]; for (int i = 0; i < n; i++) data[i] = (short)((first + i) % 100);
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = n, SampleRateHz = 1200,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" }, LinearMaps = map, Int16Planes = new[] { data } });
                };
                emit(0, 65536); emit(65536, 65536); emit(131072, 103);
                PlanarStftHeadInfo head; tap.TryGetHead(out head);
                var buffer = new double[16]; PlanarStftReadResult partial, bounded, withData, alreadyPast;
                long oldest = head.FirstValidG;
                bool a = tap.TryReadNewAtEnd(0, 0, oldest + 1, 400, head.Generation, buffer, out partial);
                bool b = tap.TryReadNewAtEnd(0, 0, oldest / 2, 400, head.Generation, buffer, out bounded);
                bool c = tap.TryReadNewAtEnd(0, 0, oldest + 6, 400, head.Generation, buffer, out withData);
                bool d = tap.TryReadNewAtEnd(0, oldest + 10, oldest + 5, 400, head.Generation, buffer, out alreadyPast);
                long outputSkip = oldest / 3 + (oldest % 3 == 0 ? 0 : 1);
                long boundedRaw = oldest / 2;
                long boundedOut = boundedRaw / 3 + (boundedRaw % 3 == 0 ? 0 : 1);
                bool ok = oldest > 0 && a && partial.Copied == 0 && partial.ReadStartG == oldest
                    && partial.NextG == oldest && partial.SkippedRawSamples == oldest && partial.SkippedFromOldest == outputSkip
                    && b && bounded.Copied == 0 && bounded.NextG == boundedRaw && bounded.ReadStartG == boundedRaw
                    && bounded.SkippedRawSamples == boundedRaw && bounded.SkippedFromOldest == boundedOut
                    && c && withData.Copied == 2 && withData.ReadStartG == oldest && withData.NextG == oldest + 6
                    && withData.SkippedRawSamples == oldest && withData.SkippedFromOldest == outputSkip
                    && d && alreadyPast.NextG == oldest + 10 && alreadyPast.SkippedRawSamples == 0
                    && tap.TotalLagSamples == oldest * 2 + boundedRaw;
                SelfTestHost.Check(ok, "STFT retained head distinguishes raw cursor from rounded output loss and respects frozen end",
                    "oldest=" + oldest + " partial=" + partial.NextG + "/" + partial.SkippedFromOldest
                    + " bounded=" + bounded.NextG + " copied=" + withData.Copied + " lag=" + tap.TotalLagSamples);
            }
            finally { session.Dispose(); device.Dispose(); }

            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Envelope })
            {
                device = new FrameTestDevice();
                session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.DC, false, false);
                    var tap = new PlanarStftTap(session, new[] { channel }, 1); tap.SetAcquisitionProcessing(mode, 3, 2);
                    int group = (int)PlanarConditioningTracker.RawSamplesPerProcessingGroup(mode, 3);
                    Action<long, int, double> emit = delegate(long first, int n, double hz)
                    {
                        var data = new short[n];
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = n, SampleRateHz = hz,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } });
                    };
                    emit(0, group + 1, 1200); emit(group + 3, 2 * group, 2400);
                    var buffer = new double[20]; PlanarStftReadResult r, tail, next;
                    double oldRate = PlanarConditioningTracker.EffectiveProcessedRateHz(1200, mode, 3);
                    bool a = tap.TryReadNew(0, 0, oldRate, 0, buffer, out r);
                    bool b = tap.TryReadNew(0, group, oldRate, 0, buffer, out tail);
                    bool c = tap.TryReadNew(0, r.NextG, oldRate, 0, buffer, out next);
                    bool ok = a && r.Copied > 0 && r.GapMissing == 1 && r.DiscardedRawSamples == 1
                        && r.RateBoundaryReached && r.NextG == group + 3
                        && b && tail.Copied == 0 && tail.GapMissing == 1 && tail.DiscardedRawSamples == 1
                        && tail.NextG == group + 3 && tail.RateBoundaryReached
                        && c && next.RateMismatch && next.NextG == group + 3;
                    SelfTestHost.Check(ok, "STFT " + mode + " reports distinct raw tail, physical gap and rate seam",
                        "copy=" + r.Copied + " gap=" + r.GapMissing + " tail=" + r.DiscardedRawSamples + " next=" + r.NextG);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckStftBoundaryValidationInterleavings()
        {
            foreach (string scenario in new[] { "copied", "rate-tail", "gap-tail", "inside-gap" })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.DC, false, false);
                    var tap = new PlanarStftTap(session, new[] { channel }, 1);
                    tap.SetAcquisitionProcessing(AcquireMode.Sample, 3, 1);
                    Action<long, int, double> emit = delegate(long start, int n, double rate)
                    {
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = n, SampleRateHz = rate,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[n] } });
                    };
                    emit(0, 4, 1200);
                    if (scenario == "rate-tail" || scenario == "copied") emit(4, 6, 2400);
                    else emit(7, 6, 1200);
                    PlanarStftHeadInfo head; tap.TryGetHead(out head);
                    bool injected = false;
                    tap.TestBeforeReadValidation = delegate { tap.TestBeforeReadValidation = null; injected = true; session.Store.Reset(true); };
                    long cursor = scenario == "copied" ? 0 : scenario == "inside-gap" ? 4 : 3;
                    PlanarStftReadResult result;
                    bool read = tap.TryReadNewAtEnd(0, cursor, -1L, 400, head.Generation, new double[16], true, out result);
                    bool ok = injected && !read && result.RateMismatch && result.Generation != head.Generation
                        && tap.TotalLagSamples == 0;
                    SelfTestHost.Check(ok, "STFT rejects reset during " + scenario + " before publishing cursor",
                        "injected=" + injected + " read=" + read + " mismatch=" + result.RateMismatch);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckPlanarFftProcessingAndMsoInterleavings()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                var a = new short[32]; var b = new short[32];
                for (int i = 0; i < a.Length; i++) { a[i] = (short)i; b[i] = (short)(1000 + i); }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 32, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a, b } });
                var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                var tap = new PlanarFftTap(session, channels, 2);
                bool injected = false;
                tap.TestBeforeFftValidation = delegate { tap.TestBeforeFftValidation = null; injected = true;
                    tap.SetAcquisitionProcessing(AcquireMode.PeakDetect, 1, 1); };
                PlanarFftSnapshotInfo info;
                bool read = tap.TrySnapshotLatest(0, new double[16], out info);
                SelfTestHost.Check(injected && !read, "FFT rejects a same-rate processing switch during snapshot",
                    "injected=" + injected + " read=" + read + " copied=" + info.Copied);

                tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 1);
                var arrays = new[] { new double[16], new double[16] };
                int count, mask; long end; double rate; string reason;
                bool changedProcessing = false;
                tap.TestAfterMsoPlane = delegate(int p) { if (p == 0) { tap.TestAfterMsoPlane = null;
                    changedProcessing = true; tap.SetAcquisitionProcessing(AcquireMode.PeakDetect, 1, 1); } };
                bool mso = tap.TrySnapshotSynchronizedTail(16, arrays, out count, out mask, out end, out rate, out reason);
                SelfTestHost.Check(changedProcessing && !mso, "MSO rejects processing switch between planes",
                    "injected=" + changedProcessing + " read=" + mso + " count=" + count);

                tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 1);
                bool changedFrontend = false;
                tap.TestAfterMsoPlane = delegate(int p) { if (p == 0) { tap.TestAfterMsoPlane = null;
                    changedFrontend = true; channels[0].Configure(10, ChannelCoupling.DC, false, false); } };
                bool mixed = tap.TrySnapshotSynchronizedTail(16, arrays, out count, out mask, out end, out rate, out reason);
                bool coherent = !mixed || (count == 16 && Math.Abs(arrays[0][0] - 160) < 1e-9);
                SelfTestHost.Check(changedFrontend && coherent, "MSO rejects or retries a prior plane's changed frontend",
                    "injected=" + changedFrontend + " read=" + mixed + " first=" + arrays[0][0]);

                channels[0].Configure(1, ChannelCoupling.DC, false, false);
                bool changedCalibration = false;
                tap.TestAfterMsoPlane = delegate(int p) { if (p == 0) { tap.TestAfterMsoPlane = null;
                    changedCalibration = true; var map = ChannelLinearMap.Identity(16); map.Slope = 2;
                    session.Store.SetHardwareMap(0, map); } };
                bool calRead = tap.TrySnapshotSynchronizedTail(16, arrays, out count, out mask, out end, out rate, out reason);
                bool calCoherent = !calRead || (count == 16 && Math.Abs(arrays[0][0] - 32) < 1e-9);
                SelfTestHost.Check(changedCalibration && calCoherent, "MSO rejects or retries calibration changed between planes",
                    "injected=" + changedCalibration + " read=" + calRead + " first=" + arrays[0][0]);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarMsoRateTransitionDuringRead()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                Action<long, int, double, short> emit = delegate(long first, int n, double frameRate, short value)
                {
                    var a = new short[n]; var b = new short[n];
                    for (int i = 0; i < n; i++) a[i] = b[i] = value;
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = n, SampleRateHz = frameRate,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a, b } });
                };
                emit(0, 64, 1200, 100);
                var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                foreach (var channel in channels) channel.Configure(1, ChannelCoupling.AC, false, false);
                var tap = new PlanarFftTap(session, channels, 2); bool injected = false;
                tap.TestAfterMsoPlane = delegate(int plane) { if (plane == 0) { tap.TestAfterMsoPlane = null;
                    injected = true; emit(64, 64, 2400, 1000); } };
                var arrays = new[] { new double[16], new double[16] };
                int count, mask; long end; double rate; string reason;
                bool read = tap.TrySnapshotSynchronizedTail(16, arrays, out count, out mask, out end, out rate, out reason);
                bool coherent = read && count == 16 && end == 128 && rate == 2400;
                if (read) for (int i = 0; i < count; i++) coherent &= Math.Abs(arrays[0][i] - arrays[1][i]) < 1e-7;
                SelfTestHost.Check(injected && coherent, "MSO cannot mix conditioning after a rate transition between planes",
                    "injected=" + injected + " read=" + read + " end=" + end + " fs=" + rate
                    + " values=" + arrays[0][0] + "/" + arrays[1][0] + " reason=" + reason);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarMsoContinuousAppendDuringRead()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                Action<long, short> emit = delegate(long first, short value) {
                    var a = new short[64]; var b = new short[64]; for (int i = 0; i < 64; i++) a[i] = b[i] = value;
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 64, SampleRateHz = 1200,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a, b } }); };
                emit(0, 100); var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                foreach (var channel in channels) channel.Configure(1, ChannelCoupling.AC, false, false);
                var tap = new PlanarFftTap(session, channels, 2); bool injected = false;
                tap.TestAfterMsoPlane = delegate(int p) { if (p == 0) { tap.TestAfterMsoPlane = null; injected = true; emit(64, 1000); } };
                var buffers = new[] { new double[16], new double[16] }; int count, mask; long end; double rate; string reason;
                bool read = tap.TrySnapshotSynchronizedTail(16, buffers, out count, out mask, out end, out rate, out reason);
                bool coherent = read && count == 16 && end == 64 && rate == 1200;
                if (read) for (int i = 0; i < count; i++) coherent &= Math.Abs(buffers[0][i] - buffers[1][i]) < 1e-7;
                SelfTestHost.Check(injected && coherent, "MSO preserves a frozen AC boundary during continuous same-rate append",
                    "read=" + read + " end=" + end + " values=" + buffers[0][0] + "/" + buffers[1][0] + " reason=" + reason);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarFftHistoricalAcBoundary()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                Action<long, short> emit = delegate(long start, short value) {
                    var data = new short[64]; for (int i = 0; i < data.Length; i++) data[i] = value;
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = 1200,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } }); };
                emit(0, 100); emit(64, 1000); var channel = new ScopeChannel();
                channel.Configure(1, ChannelCoupling.AC, false, false);
                var tap = new PlanarFftTap(session, new[] { channel }, 1); var buf = new double[16];
                PlanarFftSnapshotInfo current, old;
                bool fresh = tap.TrySnapshotLatest(0, buf, out current);
                bool historical = tap.TrySnapshotAtEnd(0, buf, 64, out old);
                bool coherent = historical && old.Copied == 16 && old.EndPublishedG == 64;
                for (int i = 0; i < old.Copied; i++) coherent &= Math.Abs(buf[i]) < 1e-7;
                SelfTestHost.Check(fresh && coherent, "FFT historical tail does not use a later AC baseline",
                    "latest=" + fresh + " historical=" + historical + " first=" + buf[0] + " copied=" + old.Copied);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarMsoFrozenProcessingMatrix()
        {
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            foreach (int d in new[] { 1, 2, 3 })
            foreach (double rawRate in new[] { 1200.0, 100000.0 })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
                try
                {
                    Action<long, short> emit = delegate(long first, short value) { var a = new short[128]; var b = new short[128];
                        for (int i = 0; i < a.Length; i++) a[i] = b[i] = (short)(value + i % 7);
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = a.Length, SampleRateHz = rawRate,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a, b } }); };
                    emit(0, 100); var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                    foreach (var channel in channels) channel.Configure(1, ChannelCoupling.AC, false, false);
                    var tap = new PlanarFftTap(session, channels, 2); tap.SetAcquisitionProcessing(mode, d, 4);
                    bool injected = false; tap.TestAfterMsoPlane = delegate(int p) { if (p == 0) {
                        tap.TestAfterMsoPlane = null; injected = true; emit(128, 1000); } };
                    var arrays = new[] { new double[16], new double[16] }; int count, mask; long end; double rate; string reason;
                    bool read = tap.TrySnapshotSynchronizedTail(16, arrays, out count, out mask, out end, out rate, out reason);
                    bool ok = injected && read && count > 0 && mask == 3 && end == 128
                        && Math.Abs(rate - PlanarConditioningTracker.EffectiveProcessedRateHz(rawRate, mode, d)) < rawRate * 1e-12;
                    for (int i = 0; i < count; i++) ok &= Math.Abs(arrays[0][i] - arrays[1][i]) < 1e-7;
                    SelfTestHost.Check(ok, "MSO frozen AC boundary under append in " + mode + " D=" + d + " fs=" + rawRate,
                        "read=" + read + " count=" + count + " end=" + end + " first=" + arrays[0][0] + "/" + arrays[1][0] + " reason=" + reason);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckPlanarFrozenHighRateBaselineOracle()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                Action<long, int> emit = delegate(long first, int bias) { var a = new short[128]; var b = new short[128];
                    for (int i = 0; i < 128; i++) a[i] = b[i] = (short)(bias + i % 7);
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 128, SampleRateHz = 100000,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a, b } }); };
                emit(0, 100); var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                foreach (var channel in channels) channel.Configure(1, ChannelCoupling.AC, false, false);
                var tap = new PlanarFftTap(session, channels, 2); bool injected = false;
                tap.TestAfterMsoPlane = delegate(int p) { if (p == 0) { tap.TestAfterMsoPlane = null; injected = true; emit(128, 1000); } };
                var buffers = new[] { new double[16], new double[16] }; int count, mask; long end; double rate; string reason;
                bool read = tap.TrySnapshotSynchronizedTail(16, buffers, out count, out mask, out end, out rate, out reason);
                double firstMean = 0, secondMean = 0;
                for (int i = 0; i < 64; i++) { firstMean += 100 + i % 7; secondMean += 100 + (i + 64) % 7; }
                firstMean /= 64; secondMean /= 64;
                double decay = Math.Exp(-2.0 * Math.PI * ScopeChannel.AcCornerHz * 64 / 100000.0);
                double expectedBaseline = decay * firstMean + (1 - decay) * secondMean;
                bool ok = injected && read && count == 16 && mask == 3 && end == 128;
                for (int i = 0; i < count; i++)
                {
                    double expected = 100 + (112 + i) % 7 - expectedBaseline;
                    ok &= Math.Abs(buffers[0][i] - expected) < 1e-8 && Math.Abs(buffers[1][i] - expected) < 1e-8;
                }
                SelfTestHost.Check(ok, "MSO high-rate frozen AC baseline matches independent two-block oracle",
                    "read=" + read + " end=" + end + " baseline=" + expectedBaseline + " first=" + buffers[0][0]);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarMsoConcurrentAcAppend()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            Thread writer = null; var ready = new ManualResetEvent(false);
            try
            {
                Action<long, int> emit = delegate(long first, int seq) {
                    var a = new short[64]; var b = new short[64];
                    for (int i = 0; i < 64; i++) a[i] = b[i] = (short)((seq * 17 + i * 3) % 2000 - 1000);
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 64, SampleRateHz = 1200,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a, b } }); };
                emit(0, 0); var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                foreach (var channel in channels) channel.Configure(1, ChannelCoupling.AC, false, false);
                var tap = new PlanarFftTap(session, channels, 2);
                Exception error = null; bool joined = false; int bad = 0, reads = 0, refused = 0;
                writer = new Thread(delegate() { try { ready.WaitOne(); for (int i = 1; i <= 600; i++) {
                    emit(i * 64L, i); if (i % 4 == 0) Thread.Yield(); } } catch (Exception ex) { error = ex; } });
                writer.IsBackground = true; writer.Start(); ready.Set();
                for (int i = 0; i < 1000; i++)
                {
                    var arrays = new[] { new double[16], new double[16] }; int count, mask; long end; double rate; string reason;
                    bool ok = tap.TrySnapshotSynchronizedTail(16, arrays, out count, out mask, out end, out rate, out reason);
                    if (!ok) { refused++; continue; } reads++;
                    if (count != 16 || mask != 3 || rate != 1200) bad++;
                    else for (int j = 0; j < count; j++) if (Math.Abs(arrays[0][j] - arrays[1][j]) > 1e-7) { bad++; break; }
                }
                joined = writer.Join(10000);
                var final = new[] { new double[16], new double[16] }; int finalCount, finalMask; long finalEnd; double finalRate; string finalReason;
                bool finalOk = joined && tap.TrySnapshotSynchronizedTail(16, final, out finalCount, out finalMask, out finalEnd, out finalRate, out finalReason);
                SelfTestHost.Check(joined && error == null && reads > 0 && bad == 0 && finalOk,
                    "MSO AC channels remain synchronized during concurrent continuous ingress",
                    "reads=" + reads + " refused=" + refused + " bad=" + bad + " joined=" + joined + " error=" + error);
            }
            finally
            {
                ready.Set();
                if (writer == null || writer.Join(1000)) { ready.Dispose(); session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckFrozenConditioningBoundaryValidation()
        {
            foreach (string change in new[] { "append", "rate", "calibration", "reset", "frontend" })
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                Action<long, short, double> emit = delegate(long start, short value, double rate) { var a = new short[64];
                    for (int i = 0; i < a.Length; i++) a[i] = value;
                    store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 64, SampleRateHz = rate,
                        Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a } }); };
                emit(0, 100, 1200); var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                var tracker = new PlanarConditioningTracker(); ChannelLinearMap hw; long calibration, rates;
                PlanarStoreSnapshot boundary = store.CaptureConditioningBoundary(0, out hw, out calibration, out rates);
                bool injected = false;
                tracker.TestBeforeConditioningValidation = delegate { tracker.TestBeforeConditioningValidation = null; injected = true;
                    if (change == "append") emit(64, 1000, 1200);
                    else if (change == "rate") emit(64, 1000, 2400);
                    else if (change == "calibration") { var map = ChannelLinearMap.Identity(16); map.Slope = 2; store.SetHardwareMap(0, map); }
                    else if (change == "reset") store.Reset(true);
                    else channel.Configure(10, ChannelCoupling.AC, false, false);
                };
                var mapResult = tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, channel, boundary, calibration, rates, 64, 1200);
                bool ok = injected && (change == "append" ? mapResult.IsValid && Math.Abs(mapResult.MapValue(100)) < 1e-7
                    : !mapResult.IsValid && tracker.DcBaselinePreInvert == 0);
                SelfTestHost.Check(ok, "Frozen AC conditioner validates " + change + " during computation", "injected=" + injected + " valid=" + mapResult.IsValid);
            }
            {
                var store = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
                store.AppendFrameGroup(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[8] } });
                var tracker = new PlanarConditioningTracker(); var channel = new ScopeChannel(); ChannelLinearMap hw; long cal, rates;
                var boundary = store.CaptureConditioningBoundary(0, out hw, out cal, out rates);
                bool rejected = !tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, channel, boundary, cal, rates, 0, 1200).IsValid
                    && !tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, channel, boundary, cal, rates, 9, 1200).IsValid
                    && !tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, channel, boundary, cal, rates, 8, double.NaN).IsValid
                    && !tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, channel, boundary, cal + 1, rates, 8, 1200).IsValid
                    && tracker.UpdateAndGetDisplayMapAtBoundary(store, 0, channel, boundary, cal, rates, 8, 1200).IsValid;
                SelfTestHost.Check(rejected, "Frozen conditioning rejects invalid end, rate and epoch without poisoning valid retry");
            }
        }

        private static void CheckPlanarMsoUnequalBuffersAndNonfinite()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Float64, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                var a = new double[32]; var b = new double[32];
                for (int i = 0; i < a.Length; i++) { a[i] = i; b[i] = 1000 + i; }
                Action emit = delegate { device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 32, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Float64Planes = new[] { a, b } }); };
                emit();
                var tap = new PlanarFftTap(session, new[] { new ScopeChannel(), new ScopeChannel() }, 2);
                tap.SetAcquisitionProcessing(AcquireMode.Sample, 2, 1);
                var arrays = new[] { new double[8], new double[4] };
                int count, mask; long end; double rate; string reason;
                bool ok = tap.TrySnapshotSynchronizedTail(8, arrays, out count, out mask, out end, out rate, out reason);
                bool aligned = ok && count == 4 && mask == 3 && end == 32;
                for (int i = 0; i < count; i++) aligned &= Math.Abs(arrays[1][i] - arrays[0][i] - 1000) < 1e-9;
                SelfTestHost.Check(aligned, "processed MSO unequal buffer capacities return the same suffix in every plane",
                    "read=" + ok + " count=" + count + " first=" + arrays[0][0] + "/" + arrays[1][0]);
                session.Store.Reset(true); a[28] = double.NaN; emit();
                arrays = new[] { new double[8], new double[8] };
                bool nonfinite = tap.TrySnapshotSynchronizedTail(8, arrays, out count, out mask, out end, out rate, out reason);
                SelfTestHost.Check(!nonfinite, "processed MSO refuses a nonfinite sample rather than declaring a complete tail",
                    "accepted=" + nonfinite + " count=" + count);
                PlanarFftSnapshotInfo fftInfo;
                bool fftNonfinite = tap.TrySnapshotLatest(0, new double[8], out fftInfo);
                SelfTestHost.Check(!fftNonfinite, "FFT refuses a partially nonfinite processed tail",
                    "accepted=" + fftNonfinite + " count=" + fftInfo.Copied);
                foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
                {
                    bool refusedAll = true;
                    foreach (int d in new[] { 1, 2, 3 })
                    {
                        session.Store.Reset(true); a[28] = double.PositiveInfinity; emit();
                        tap.SetAcquisitionProcessing(mode, d, 3);
                        var slots = new[] { new double[8], new double[8] };
                        bool accepted = tap.TrySnapshotSynchronizedTail(8, slots, out count, out mask, out end, out rate, out reason);
                        PlanarFftSnapshotInfo invalidInfo;
                        bool fftAccepted = tap.TrySnapshotLatest(0, new double[8], out invalidInfo);
                        refusedAll &= !accepted && count == 0 && mask == 0 && !fftAccepted && invalidInfo.Copied == 0;
                    }
                    SelfTestHost.Check(refusedAll, "FFT and MSO refuse nonfinite tails in " + mode + " for D=1/2/3");
                }
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarMsoCapacityAndModeMatrix()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Float64, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                var a = new double[128]; var b = new double[128];
                for (int i = 0; i < a.Length; i++) { a[i] = i; b[i] = 1000 + i; }
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 128, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) }, Float64Planes = new[] { a, b } });
                var tap = new PlanarFftTap(session, new[] { new ScopeChannel(), new ScopeChannel() }, 2);
                foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
                foreach (int d in new[] { 1, 2, 3 })
                {
                    tap.SetAcquisitionProcessing(mode, d, 4);
                    bool all = true; string detail = "";
                    foreach (int shorter in new[] { 4, 5, 8 })
                    {
                        var arrays = new[] { new double[11], new double[shorter] };
                        int count, mask; long end; double rate; string reason;
                        bool ok = tap.TrySnapshotSynchronizedTail(11, arrays, out count, out mask, out end, out rate, out reason);
                        int expected = (mode == AcquireMode.PeakDetect || mode == AcquireMode.Envelope) ? shorter - shorter % 2 : shorter;
                        all &= ok && count == expected && mask == 3 && end == 128
                            && Math.Abs(rate - PlanarConditioningTracker.EffectiveProcessedRateHz(1200, mode, d)) < 1e-9;
                        for (int i = 0; i < count; i++) all &= Math.Abs(arrays[1][i] - arrays[0][i] - 1000) < 1e-8;
                        if (!ok || count != expected) detail += " cap=" + shorter + " count=" + count + " reason=" + reason;
                    }
                    SelfTestHost.Check(all, "MSO equal suffix across " + mode + " D=" + d + " with odd and unequal buffers", detail);
                }
                int copied, channelMask; long endG; double fs; string refusal;
                var same = new double[8];
                bool alias = tap.TrySnapshotSynchronizedTail(8, new[] { same, same }, out copied, out channelMask, out endG, out fs, out refusal);
                bool empty = tap.TrySnapshotSynchronizedTail(8, new[] { new double[8], new double[0] }, out copied, out channelMask, out endG, out fs, out refusal);
                tap.SetAcquisitionProcessing(AcquireMode.PeakDetect, 1, 1);
                bool tooSmall = tap.TrySnapshotSynchronizedTail(8, new[] { new double[8], new double[1] }, out copied, out channelMask, out endG, out fs, out refusal);
                SelfTestHost.Check(!alias && !empty && !tooSmall, "MSO refuses aliased, empty and incomplete pair buffers");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarFftConfigEpochs()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 32, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[32] } });
                var channel = new ScopeChannel();
                var tap = new PlanarFftTap(session, new[] { channel }, 1);
                var buf = new double[16]; PlanarFftSnapshotInfo first, after, fresh;
                bool got = tap.TrySnapshotLatest(0, buf, out first);
                long end, initialToken, unchangedToken;
                bool cursor = tap.TryGetCursor(0, out end, out initialToken);
                tap.SetAcquisitionProcessing(AcquireMode.Sample, 0, 0);
                bool noop = tap.TryGetCursor(0, out end, out unchangedToken);
                tap.TestBeforeFftValidation = delegate { tap.TestBeforeFftValidation = null;
                    tap.SetAcquisitionProcessing(AcquireMode.PeakDetect, 1, 1);
                    tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 1); };
                bool aba = tap.TrySnapshotLatest(0, buf, out after);
                bool stale = tap.IsEpochCurrent(0, first.EpochToken);
                bool freshOk = tap.TrySnapshotLatest(0, buf, out fresh);
                SelfTestHost.Check(got && cursor && noop && initialToken == unchangedToken && !aba
                    && after.RetryOrEvicted && !stale && freshOk && fresh.EpochToken != first.EpochToken
                    && tap.IsEpochCurrent(0, fresh.EpochToken),
                    "FFT processing epoch detects ABA and keeps normalized no-op stable");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarFftEpochCollision()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                Action emit = delegate { device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[8] } }); };
                var channel = new ScopeChannel(); var tap = new PlanarFftTap(session, new[] { channel }, 1);
                emit(); long end, oldToken, newToken;
                bool before = tap.TryGetCursor(0, out end, out oldToken);
                session.Store.Reset(true); session.Store.Reset(true); emit();
                for (int i = 0; i < 397; i++) channel.Configure(i % 2 == 0 ? 10 : 1, ChannelCoupling.DC, false, false);
                bool after = tap.TryGetCursor(0, out end, out newToken);
                SelfTestHost.Check(before && after && oldToken != newToken && !tap.IsEpochCurrent(0, oldToken),
                    "FFT epoch rejects colliding generation/frontend revisions", "old=" + oldToken + " new=" + newToken);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarFftEpochOwnershipAndTransitions()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                Action<long, double, ChannelLinearMap> emit = delegate(long start, double rate, ChannelLinearMap map)
                {
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 8, SampleRateHz = rate,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { map, ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[8], new short[8] } });
                };
                var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                var first = new PlanarFftTap(session, channels, 2); var second = new PlanarFftTap(session, channels, 2);
                emit(0, 1200, ChannelLinearMap.Identity(16));
                long end, t0, t1, other, rateToken, calToken;
                bool a = first.TryGetCursor(0, out end, out t0);
                bool b = first.TryGetCursor(1, out end, out t1);
                bool c = second.TryGetCursor(0, out end, out other);
                bool isolated = a && b && c && t0 != t1 && t0 != other && !second.IsEpochCurrent(0, t0)
                    && !first.IsEpochCurrent(1, t0) && first.IsEpochCurrent(0, t0);
                emit(8, 2400, ChannelLinearMap.Identity(16));
                bool rateOld = first.IsEpochCurrent(0, t0);
                bool rateCursor = first.TryGetCursor(0, out end, out rateToken);
                var map2 = ChannelLinearMap.Identity(16); map2.Slope = 2;
                session.Store.SetHardwareMap(0, map2);
                bool calOld = first.IsEpochCurrent(0, rateToken);
                emit(16, 2400, map2);
                bool calCursor = first.TryGetCursor(0, out end, out calToken);
                SelfTestHost.Check(isolated && !rateOld && rateCursor && !calOld && calCursor
                    && rateToken != calToken && first.IsEpochCurrent(0, calToken),
                    "FFT opaque epoch tokens isolate tap/plane and retire on rate or calibration transitions");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarFftDelayedEpochObservation()
        {
            foreach (string path in new[] { "cursor", "current", "snapshot" })
            foreach (string change in new[] { "frontend", "processing", "calibration", "rate", "reset" })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    Action<long, double> emit = delegate(long start, double rate) { device.Emit(new PlanarFrameGroup {
                        FirstSampleIndex = start, SampleCount = 16, SampleRateHz = rate, Format = SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1" }, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[16] } }); };
                    emit(0, 1200); var channel = new ScopeChannel();
                    var tap = new PlanarFftTap(session, new[] { channel }, 1); long end, initial;
                    bool initialOk = tap.TryGetCursor(0, out end, out initial);
                    bool injected = false, freshOk = false; long freshToken = 0;
                    tap.TestBeforeEpochObservation = delegate {
                        tap.TestBeforeEpochObservation = null; injected = true;
                        if (change == "frontend") channel.Configure(10, ChannelCoupling.DC, false, false);
                        else if (change == "processing") tap.SetAcquisitionProcessing(AcquireMode.PeakDetect, 1, 1);
                        else if (change == "calibration") { var map = ChannelLinearMap.Identity(16); map.Slope = 2; session.Store.SetHardwareMap(0, map); emit(16, 1200); }
                        else if (change == "rate") emit(16, 2400);
                        else { session.Store.Reset(true); emit(0, 1200); }
                        long newEnd; freshOk = tap.TryGetCursor(0, out newEnd, out freshToken);
                    };
                    bool staleOk; long staleEnd = -1, staleToken = -1; PlanarFftSnapshotInfo info = default(PlanarFftSnapshotInfo);
                    if (path == "cursor") staleOk = tap.TryGetCursor(0, out staleEnd, out staleToken);
                    else if (path == "current") staleOk = tap.IsEpochCurrent(0, initial);
                    else staleOk = tap.TrySnapshotLatest(0, new double[8], out info);
                    bool freshStillCurrent = freshOk && tap.IsEpochCurrent(0, freshToken);
                    long observed; bool cursorOk = tap.TryGetCursor(0, out end, out observed);
                    bool cleanRefusal = path != "cursor" || (staleEnd == 0 && staleToken == 0);
                    bool snapshotRefusal = path != "snapshot" || (info.Copied == 0 && info.RetryOrEvicted);
                    SelfTestHost.Check(initialOk && injected && freshOk && freshToken != initial && !staleOk
                        && cleanRefusal && snapshotRefusal && freshStillCurrent && cursorOk && observed == freshToken,
                        "FFT delayed " + path + " cannot retire newer " + change + " epoch",
                        "initial=" + initialOk + " injected=" + injected + " fresh=" + freshOk + " stale=" + staleOk
                        + " freshStill=" + freshStillCurrent + " fresh=" + freshToken + " observed=" + observed);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckPlanarFftEpochEvictionContract()
        {
            foreach (string path in new[] { "cursor", "current", "snapshot", "snapshot-evicted", "before-validation" })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    Action<long, int> emit = delegate(long first, int count) { device.Emit(new PlanarFrameGroup {
                        FirstSampleIndex = first, SampleCount = count, SampleRateHz = 1200, Format = SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1" }, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[count] } }); };
                    emit(0, 65536); emit(65536, 65536);
                    var tap = new PlanarFftTap(session, new[] { new ScopeChannel() }, 1);
                    PlanarFftSnapshotInfo warm; bool warmed = tap.TrySnapshotLatest(0, new double[8], out warm);
                    long end, token; bool seeded = tap.TryGetCursor(0, out end, out token) && warmed; int injected = 0;
                    Action hook = delegate { injected++; emit(131072 + (injected - 1) * 8, 8); };
                    if (path == "before-validation") tap.TestBeforeFftValidation = hook;
                    else tap.TestBeforeEpochObservation = delegate { tap.TestBeforeEpochObservation = null; hook(); };
                    bool ok; PlanarFftSnapshotInfo info = default(PlanarFftSnapshotInfo); long resultToken = 0;
                    if (path == "cursor") ok = tap.TryGetCursor(0, out end, out resultToken);
                    else if (path == "current") ok = tap.IsEpochCurrent(0, token);
                    else ok = tap.TrySnapshotAtEnd(0, new double[8], path == "snapshot-evicted" ? 8 : 65544, out info);
                    tap.TestBeforeFftValidation = null;
                    bool expected = path == "snapshot-evicted" ? !ok && info.RetryOrEvicted : ok;
                    bool tokenStable = tap.IsEpochCurrent(0, token) && (path != "cursor" || resultToken == token)
                        && ((path != "snapshot" && path != "before-validation") || info.EpochToken == token);
                    SelfTestHost.Check(seeded && injected == 1 && expected && tokenStable && session.Store.CaptureSnapshot().FirstValidG > 0,
                        "FFT " + path + " distinguishes unrelated eviction from evicted copied range",
                        "ok=" + ok + " retry=" + info.RetryOrEvicted + " injections=" + injected + " token=" + tokenStable);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckPlanarFftEpochThreadInterleaving()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            var entered = new ManualResetEvent(false); var release = new ManualResetEvent(false);
            Thread worker = null;
            try
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 32, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[32] } });
                var channel = new ScopeChannel(); var tap = new PlanarFftTap(session, new[] { channel }, 1);
                long end, original; bool seed = tap.TryGetCursor(0, out end, out original);
                bool timedOut = false, oldAccepted = false; long oldToken = 0; Exception error = null;
                tap.TestBeforeEpochObservation = delegate { tap.TestBeforeEpochObservation = null;
                    entered.Set(); if (!release.WaitOne(5000)) timedOut = true; };
                worker = new Thread(delegate() { try { long oldEnd; oldAccepted = tap.TryGetCursor(0, out oldEnd, out oldToken); }
                    catch (Exception ex) { error = ex; } });
                worker.IsBackground = true; worker.Start(); bool ready = entered.WaitOne(5000);
                channel.Configure(10, ChannelCoupling.DC, false, false);
                long fresh; bool freshOk = tap.TryGetCursor(0, out end, out fresh);
                release.Set(); bool joined = worker.Join(5000);
                bool current = joined && tap.IsEpochCurrent(0, fresh);
                SelfTestHost.Check(seed && ready && freshOk && fresh != original && joined && !timedOut
                    && error == null && !oldAccepted && oldToken == 0 && current,
                    "FFT delayed observer on another thread cannot replace current epoch",
                    "ready=" + ready + " joined=" + joined + " old=" + oldAccepted + " current=" + current + " error=" + error);
            }
            finally
            {
                release.Set();
                if (worker == null || worker.Join(5000)) { entered.Dispose(); release.Dispose(); session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckPlanarTapChannelArrayOwnership()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var samples = new short[16]; for (int i = 0; i < samples.Length; i++) samples[i] = 1;
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 16, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { samples } });
                var original = new ScopeChannel(); original.SetSampleRate(1200); original.Configure(10, ChannelCoupling.DC, false, false);
                var replacement = new ScopeChannel(); replacement.SetSampleRate(1200); replacement.Configure(100, ChannelCoupling.DC, false, false);
                var sourceArray = new[] { original }; var fft = new PlanarFftTap(session, sourceArray, 1);
                var stft = new PlanarStftTap(session, sourceArray, 1); PlanarStftHeadInfo head; stft.TryGetHead(out head);
                var data = new double[8]; PlanarFftSnapshotInfo fftFirst, fftSecond; PlanarStftReadResult stftFirst, stftSecond;
                bool a = fft.TrySnapshotLatest(0, data, out fftFirst) && Math.Abs(data[0] - 10) < 1e-9;
                bool b = stft.TryReadNewAtEnd(0, 0, 16, 1200, head.Generation, data, true, head.ProcessingRevision, null, out stftFirst)
                    && Math.Abs(data[0] - 10) < 1e-9;
                sourceArray[0] = replacement;
                bool c = fft.TrySnapshotLatest(0, data, out fftSecond) && Math.Abs(data[0] - 10) < 1e-9
                    && fftSecond.EpochToken == fftFirst.EpochToken && fft.IsEpochCurrent(0, fftFirst.EpochToken);
                bool d = stft.TryReadNewAtEnd(0, stftFirst.NextG, 16, 1200, head.Generation, data,
                    true, head.ProcessingRevision, stftFirst.ChannelEpoch, out stftSecond) && Math.Abs(data[0] - 10) < 1e-9
                    && stftFirst.ChannelEpoch.Equals(stftSecond.ChannelEpoch);
                SelfTestHost.Check(a && b && c && d, "FFT/STFT own channel-slot array and ignore caller slot replacement",
                    "initial=" + a + "/" + b + " after=" + c + "/" + d + " last=" + data[0]);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckPlanarFftConcurrentProcessing()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var data = new short[256]; for (int i = 0; i < data.Length; i++) data[i] = (short)i;
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = data.Length, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } });
                var tap = new PlanarFftTap(session, new[] { new ScopeChannel() }, 1);
                var start = new ManualResetEventSlim(false); Exception writerError = null;
                var writer = new Thread(delegate() { try { start.Wait(); for (int i = 0; i < 5000; i++) {
                    tap.SetAcquisitionProcessing(AcquireMode.HighRes, 3, 1);
                    tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 1);
                } } catch (Exception ex) { writerError = ex; } });
                writer.Start(); start.Set(); int good = 0, bad = 0, refused = 0;
                var buf = new double[16];
                for (int i = 0; i < 3000; i++)
                {
                    PlanarFftSnapshotInfo info;
                    if (!tap.TrySnapshotLatest(0, buf, out info)) { refused++; continue; }
                    bool sample = Math.Abs(info.SampleRateHz - 1200) < 1e-9 && Math.Abs(buf[0] - 240) < 1e-9;
                    bool high = Math.Abs(info.SampleRateHz - 200) < 1e-9 && Math.Abs(buf[0] - 162.5) < 1e-9;
                    if (info.Copied == 16 && (sample || high)) good++; else bad++;
                }
                writer.Join(); start.Dispose();
                PlanarFftSnapshotInfo finalInfo; bool finalRead = tap.TrySnapshotLatest(0, buf, out finalInfo);
                SelfTestHost.Check(bad == 0 && writerError == null && finalRead && finalInfo.Copied == 16,
                    "FFT concurrent snapshots use whole processing configurations or refuse",
                    "good=" + good + " refused=" + refused + " bad=" + bad + " error=" + writerError);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftProcessingEpochInterleaving()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.DC, false, false);
                var tap = new PlanarStftTap(session, new[] { channel }, 1);
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[8] } });
                PlanarStftHeadInfo head; tap.TryGetHead(out head);
                bool injected = false;
                tap.TestBeforeReadValidation = delegate { tap.TestBeforeReadValidation = null; injected = true;
                    tap.SetAcquisitionProcessing(AcquireMode.PeakDetect, 1, 1); };
                PlanarStftReadResult result;
                bool read = tap.TryReadNewAtEnd(0, 0, -1, head.SampleRateHz, head.Generation, new double[8], true, out result);
                PlanarStftHeadInfo peak; tap.TryGetHead(out peak);
                PlanarStftReadResult stale;
                bool staleRead = tap.TryReadNewAtEnd(0, 0, -1, head.SampleRateHz, head.Generation,
                    new double[8], true, head.ProcessingRevision, out stale);
                tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 1);
                PlanarStftHeadInfo back; tap.TryGetHead(out back);
                PlanarStftReadResult aba;
                bool abaRead = tap.TryReadNewAtEnd(0, 0, -1, head.SampleRateHz, head.Generation,
                    new double[8], true, head.ProcessingRevision, out aba);
                tap.SetAcquisitionProcessing(AcquireMode.Sample, 0, 0); // normalizes to unchanged 1/1
                PlanarStftHeadInfo unchanged; tap.TryGetHead(out unchanged);
                PlanarStftReadResult fresh;
                tap.TestBeforeReadValidation = delegate { tap.TestBeforeReadValidation = null;
                    tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 1); };
                bool freshRead = tap.TryReadNewAtEnd(0, 0, -1, back.SampleRateHz, back.Generation,
                    new double[8], true, back.ProcessingRevision, out fresh);
                tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 2);
                PlanarStftHeadInfo average; tap.TryGetHead(out average);
                PlanarStftReadResult avgStale;
                bool avgStaleRead = tap.TryReadNewAtEnd(0, 0, -1, back.SampleRateHz, back.Generation,
                    new double[8], true, back.ProcessingRevision, out avgStale);
                SelfTestHost.Check(injected && !read && result.ProcessingMismatch
                    && head.ProcessingRevision == 0 && peak.ProcessingRevision == 1
                    && back.ProcessingRevision == 2 && unchanged.ProcessingRevision == 2
                    && peak.SampleRateHz == head.SampleRateHz && !staleRead && stale.ProcessingMismatch
                    && !abaRead && aba.ProcessingMismatch && freshRead && fresh.Copied == 8
                    && average.ProcessingRevision == 3 && !avgStaleRead && avgStale.ProcessingMismatch,
                    "STFT detects same-rate processing changes, stale zero revision, ABA, average and normalized no-op",
                    "injected=" + injected + " read=" + read + " copied=" + result.Copied
                    + " revisions=" + head.ProcessingRevision + "/" + peak.ProcessingRevision + "/" + back.ProcessingRevision);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftProcessingEpochBoundaryPaths()
        {
            foreach (string scenario in new[] { "copied", "rate-tail", "gap-tail", "inside-gap" })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.DC, false, false);
                    var tap = new PlanarStftTap(session, new[] { channel }, 1);
                    tap.SetAcquisitionProcessing(AcquireMode.Sample, 3, 1);
                    Action<long, int, double> emit = delegate(long start, int n, double rate)
                    {
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = n, SampleRateHz = rate,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[n] } });
                    };
                    emit(0, 4, 1200);
                    if (scenario == "rate-tail" || scenario == "copied") emit(4, 6, 2400);
                    else emit(7, 6, 1200);
                    PlanarStftHeadInfo head; tap.TryGetHead(out head);
                    bool injected = false;
                    tap.TestBeforeReadValidation = delegate { tap.TestBeforeReadValidation = null; injected = true;
                        tap.SetAcquisitionProcessing(AcquireMode.PeakDetect, 3, 1); };
                    long cursor = scenario == "copied" ? 0 : scenario == "inside-gap" ? 4 : 3;
                    PlanarStftReadResult result;
                    bool read = tap.TryReadNewAtEnd(0, cursor, -1, 400, head.Generation,
                        new double[16], true, head.ProcessingRevision, out result);
                    SelfTestHost.Check(injected && !read && result.ProcessingMismatch && tap.TotalLagSamples == 0,
                        "STFT rejects processing switch during " + scenario + " before cursor publication",
                        "injected=" + injected + " read=" + read + " mismatch=" + result.ProcessingMismatch);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckStftConcurrentProcessingHeads()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var tap = new PlanarStftTap(session, new[] { new ScopeChannel() }, 1);
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[8] } });
                var start = new ManualResetEventSlim(false);
                Exception writerError = null;
                var writer = new Thread(delegate()
                {
                    try { start.Wait(); for (int i = 0; i < 10000; i++) {
                        tap.SetAcquisitionProcessing(AcquireMode.HighRes, 3, 1);
                        tap.SetAcquisitionProcessing(AcquireMode.Sample, 1, 1);
                    } } catch (Exception ex) { writerError = ex; }
                });
                writer.Start(); start.Set();
                int bad = 0; long last = -1;
                for (int i = 0; i < 10000; i++)
                {
                    PlanarStftHeadInfo h;
                    if (!tap.TryGetHead(out h) || h.ProcessingRevision < last
                        || !((h.SampleRateHz == 1200 && h.RawSamplesPerOutput == 1)
                            || (h.SampleRateHz == 200 && h.RawSamplesPerOutput == 6))) bad++;
                    last = h.ProcessingRevision;
                }
                writer.Join(); start.Dispose();
                SelfTestHost.Check(bad == 0 && writerError == null,
                    "STFT concurrent heads observe whole processing configurations and monotonic revisions",
                    "bad=" + bad + " error=" + writerError);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftFrontendSeamDoesNotJoin()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                Action<long> emit = delegate(long start) { device.Emit(new PlanarFrameGroup {
                    FirstSampleIndex = start, SampleCount = 8, SampleRateHz = 1200, Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1" }, LinearMaps = new[] { ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 1, 1, 1, 1, 1, 1, 1 } } }); };
                var channel = new ScopeChannel(); var tap = new PlanarStftTap(session, new[] { channel }, 1);
                emit(0); PlanarStftHeadInfo head; tap.TryGetHead(out head);
                var data = new double[8]; PlanarStftReadResult first, second;
                bool firstOk = tap.TryReadNewAtEnd(0, 0, -1, head.SampleRateHz, head.Generation,
                    data, true, head.ProcessingRevision, out first);
                var streamer = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1200);
                if (firstOk) streamer.Feed(data, 0, first.Copied);
                channel.Configure(10, ChannelCoupling.DC, false, false); emit(8);
                bool secondOk = tap.TryReadNewAtEnd(0, first.NextG, -1, head.SampleRateHz, head.Generation,
                    data, true, head.ProcessingRevision, first.ChannelEpoch, out second);
                if (secondOk) streamer.Feed(data, 0, second.Copied);
                SelfTestHost.Check(firstOk && first.HasChannelEpoch && !secondOk && second.ConditioningMismatch
                    && !tap.IsChannelEpochCurrent(0, first.ChannelEpoch) && streamer.FramesEmitted == 1,
                    "STFT does not join frames across changed frontend with same rate and processing",
                    "first=" + firstOk + " second=" + secondOk + " frames=" + streamer.FramesEmitted);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftChannelEpochContract()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                var maps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
                Action<long, double> emit = delegate(long start, double rate) { device.Emit(new PlanarFrameGroup {
                    FirstSampleIndex = start, SampleCount = 16, SampleRateHz = rate, Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" }, LinearMaps = maps,
                    Int16Planes = new[] { new short[16], new short[16] } }); };
                var channels = new[] { new ScopeChannel(), new ScopeChannel() };
                var tap = new PlanarStftTap(session, channels, 2);
                var otherTap = new PlanarStftTap(session, channels, 2); emit(0, 1200);
                PlanarStftHeadInfo head; tap.TryGetHead(out head);
                var buf = new double[8]; PlanarStftReadResult first, same, crossChannel, crossTap;
                bool a = tap.TryReadNewAtEnd(0, 0, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                bool b = tap.TryReadNewAtEnd(0, first.NextG, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out same);
                bool c = tap.TryReadNewAtEnd(1, 0, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out crossChannel);
                bool d = otherTap.TryReadNewAtEnd(0, 0, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out crossTap);
                channels[1].Configure(10, ChannelCoupling.DC, false, false);
                bool unrelated = tap.IsChannelEpochCurrent(0, first.ChannelEpoch);
                var changedMap = ChannelLinearMap.Identity(16); changedMap.Slope = 2;
                session.Store.SetHardwareMap(0, changedMap); maps[0] = changedMap;
                bool staleCal = tap.IsChannelEpochCurrent(0, first.ChannelEpoch);
                PlanarStftReadResult oldRead;
                bool oldAccepted = tap.TryReadNewAtEnd(0, first.NextG, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out oldRead);
                emit(16, 1200);
                PlanarStftReadResult fresh;
                bool freshRead = tap.TryReadNewAtEnd(0, 16, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, null, out fresh);
                bool currentFresh = freshRead && tap.IsChannelEpochCurrent(0, fresh.ChannelEpoch);
                emit(32, 2400);
                bool staleRate = tap.IsChannelEpochCurrent(0, fresh.ChannelEpoch);
                SelfTestHost.Check(a && first.HasChannelEpoch && b && same.HasChannelEpoch
                    && first.ChannelEpoch.Equals(same.ChannelEpoch) && !c && crossChannel.ConditioningMismatch
                    && !d && crossTap.ConditioningMismatch && unrelated && !staleCal
                    && !oldAccepted && oldRead.ConditioningMismatch && currentFresh && !staleRate,
                    "STFT channel epoch isolates tap/plane and detects frontend, calibration and rate transitions");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftChannelEpochGapInterleavings()
        {
            foreach (string scenario in new[] { "copied", "gap-tail", "inside-gap" })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    Action<long, int> emit = delegate(long start, int n) { device.Emit(new PlanarFrameGroup {
                        FirstSampleIndex = start, SampleCount = n, SampleRateHz = 1200, Format = SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1" }, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[n] } }); };
                    var channel = new ScopeChannel(); var tap = new PlanarStftTap(session, new[] { channel }, 1);
                    tap.SetAcquisitionProcessing(AcquireMode.Sample, 3, 1); emit(0, 3);
                    PlanarStftHeadInfo head; tap.TryGetHead(out head); var buf = new double[8];
                    PlanarStftReadResult first, result;
                    bool initial = tap.TryReadNewAtEnd(0, 0, -1, 400, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                    emit(3, scenario == "copied" ? 3 : 1);
                    if (scenario != "copied") emit(7, 6);
                    bool injected = false;
                    tap.TestBeforeReadValidation = delegate { tap.TestBeforeReadValidation = null; injected = true;
                        channel.Configure(10, ChannelCoupling.DC, false, false); };
                    long cursor = scenario == "inside-gap" ? 4 : 3;
                    bool read = tap.TryReadNewAtEnd(0, cursor, -1, 400, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out result);
                    SelfTestHost.Check(initial && first.HasChannelEpoch && injected && !read && result.ConditioningMismatch
                        && tap.TotalLagSamples == 0, "STFT rejects changed frontend during " + scenario + " before cursor commit",
                        "initial=" + initial + " injected=" + injected + " read=" + read + " mismatch=" + result.ConditioningMismatch);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckStftEpochRetainedRangeOnEviction()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                Action<long, int> emit = delegate(long start, int n) { device.Emit(new PlanarFrameGroup {
                    FirstSampleIndex = start, SampleCount = n, SampleRateHz = 1200, Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1" }, LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[n] } }); };
                emit(0, 65536); emit(65536, 65536);
                var tap = new PlanarStftTap(session, new[] { new ScopeChannel() }, 1);
                PlanarStftHeadInfo head; tap.TryGetHead(out head); PlanarStftReadResult first, second;
                var buf = new double[8];
                bool a = tap.TryReadNewAtEnd(0, 32768, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                bool injected = false;
                tap.TestBeforeReadValidation = delegate { tap.TestBeforeReadValidation = null; injected = true; emit(131072, 8); };
                bool b = tap.TryReadNewAtEnd(0, first.NextG, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out second);
                SelfTestHost.Check(a && injected && b && second.Copied == 8 && second.ChannelEpoch.Equals(first.ChannelEpoch)
                    && tap.IsChannelEpochCurrent(0, first.ChannelEpoch) && session.Store.CaptureSnapshot().FirstValidG > 0,
                    "STFT preserves channel epoch when unrelated oldest pages are evicted during a retained read",
                    "first=" + a + " injected=" + injected + " second=" + b + " copied=" + second.Copied
                    + " mismatch=" + second.ConditioningMismatch + " retry=" + second.RetryOrEvicted
                    + " valid=" + session.Store.CaptureSnapshot().FirstValidG);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftEpochContinuousFeedParity()
        {
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    var raw = new short[120]; for (int i = 0; i < raw.Length; i++) raw[i] = (short)(Math.Sin(i * .13) * 1000);
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = raw.Length, SampleRateHz = 1200,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { raw } });
                    var tap = new PlanarStftTap(session, new[] { new ScopeChannel() }, 1);
                    tap.SetAcquisitionProcessing(mode, 3, 4);
                    PlanarStftHeadInfo head; tap.TryGetHead(out head);
                    var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, head.SampleRateHz);
                    var reference = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, head.SampleRateHz);
                    var rows = new List<double[]>(); var all = new List<double>();
                    var buf = new double[6]; PlanarStftChannelEpoch? epoch = null; long cursor = 0; bool ok = true;
                    while (cursor < head.PublishedG)
                    {
                        PlanarStftReadResult r;
                        if (!tap.TryReadNewAtEnd(0, cursor, head.PublishedG, head.SampleRateHz, head.Generation, buf,
                            true, head.ProcessingRevision, epoch, out r) || r.Copied <= 0 || !r.HasChannelEpoch || r.NextG <= cursor)
                        { ok = false; break; }
                        epoch = r.ChannelEpoch;
                        for (int i = 0; i < r.Copied; i++) all.Add(buf[i]);
                        rows.AddRange(stream.Feed(buf, 0, r.Copied)); cursor = r.NextG;
                    }
                    var expectedRows = reference.Feed(all.ToArray(), 0, all.Count);
                    ok &= epoch.HasValue && tap.IsChannelEpochCurrent(0, epoch.Value) && rows.Count == expectedRows.Count
                        && rows.Count > 0 && stream.SamplesConsumed == all.Count;
                    for (int r = 0; r < Math.Min(rows.Count, expectedRows.Count); r++)
                        for (int k = 0; k < rows[r].Length; k++) ok &= rows[r][k] == expectedRows[r][k];
                    SelfTestHost.Check(ok, "STFT stable channel epoch preserves chunked streamer parity in " + mode);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckStftFrozenAcConditioning()
        {
            foreach (bool historicalRate in new[] { false, true })
            foreach (double rawRate in new[] { 1200.0, 100000.0 })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    Action<long, short, double> emit = delegate(long first, short value, double rate) {
                        var data = new short[64]; for (int i = 0; i < data.Length; i++) data[i] = value;
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 64, SampleRateHz = rate,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } }); };
                    emit(0, 100, rawRate); if (historicalRate) emit(64, 1000, 2 * rawRate);
                    var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                    var tap = new PlanarStftTap(session, new[] { channel }, 1);
                    PlanarStftHeadInfo head; tap.TryGetHead(out head); var buf = new double[16];
                    PlanarStftReadResult first, second;
                    bool a = tap.TryReadNewAtEnd(0, 0, 64, rawRate, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                    bool values = a && first.Copied == 16;
                    for (int i = 0; i < first.Copied; i++) values &= Math.Abs(buf[i]) < 1e-7;
                    if (!historicalRate) emit(64, 1000, rawRate);
                    bool b = tap.TryReadNewAtEnd(0, first.NextG, 64, rawRate, head.Generation, buf,
                        true, head.ProcessingRevision, first.ChannelEpoch, out second);
                    values &= b && second.Copied == 16 && first.ChannelEpoch.Equals(second.ChannelEpoch);
                    for (int i = 0; i < second.Copied; i++) values &= Math.Abs(buf[i]) < 1e-7;
                    SelfTestHost.Check(values, "STFT frozen AC conditioning ignores future " + (historicalRate ? "rate segment" : "same-rate samples") + " at " + rawRate,
                        "first=" + a + " second=" + b + " sample=" + buf[0]);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckStftFrozenAcProcessingMatrix()
        {
            foreach (AcquireMode mode in new[] { AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope })
            foreach (int d in new[] { 1, 2, 3 })
            foreach (bool rateChange in new[] { false, true })
            {
                var device = new FrameTestDevice();
                var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    Action<long, short, double> emit = delegate(long start, short value, double hz) {
                        var data = new short[256]; for (int i = 0; i < data.Length; i++) data[i] = value;
                        device.Emit(new PlanarFrameGroup { FirstSampleIndex = start, SampleCount = 256, SampleRateHz = hz,
                            Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                            LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { data } }); };
                    emit(0, 100, 1200); if (rateChange) emit(256, 1000, 2400);
                    var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                    var tap = new PlanarStftTap(session, new[] { channel }, 1); tap.SetAcquisitionProcessing(mode, d, 4);
                    PlanarStftHeadInfo head; tap.TryGetHead(out head); double fs = PlanarConditioningTracker.EffectiveProcessedRateHz(1200, mode, d);
                    var buf = new double[8]; PlanarStftReadResult first, second;
                    bool a = tap.TryReadNewAtEnd(0, 0, 256, fs, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                    bool ok = a && first.Copied > 0; for (int i = 0; i < first.Copied; i++) ok &= Math.Abs(buf[i]) < 1e-7;
                    if (!rateChange) emit(256, 1000, 1200);
                    bool b = tap.TryReadNewAtEnd(0, first.NextG, 256, fs, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out second);
                    ok &= b && second.Copied > 0 && first.ChannelEpoch.Equals(second.ChannelEpoch);
                    for (int i = 0; i < second.Copied; i++) ok &= Math.Abs(buf[i]) < 1e-7;
                    SelfTestHost.Check(ok, "STFT frozen AC " + mode + " D=" + d + " futureRate=" + rateChange,
                        "first=" + a + " second=" + b + " firstValue=" + buf[0]);
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void CheckStftAcGapBoundary()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                Action<long, short> emit = delegate(long first, short value) { var a = new short[64];
                    for (int i = 0; i < a.Length; i++) a[i] = value;
                    device.Emit(new PlanarFrameGroup { FirstSampleIndex = first, SampleCount = 64, SampleRateHz = 1200,
                        Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                        LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a } }); };
                emit(0, 100); emit(72, 1000);
                var channel = new ScopeChannel(); channel.Configure(1, ChannelCoupling.AC, false, false);
                var tap = new PlanarStftTap(session, new[] { channel }, 1);
                PlanarStftHeadInfo head; tap.TryGetHead(out head); var buf = new double[64]; PlanarStftReadResult first, second;
                bool a = tap.TryReadNewAtEnd(0, 0, 136, 1200, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                bool ok = a && first.Copied == 64 && first.GapMissing == 8 && first.NextG == 72;
                for (int i = 0; i < first.Copied; i++) ok &= Math.Abs(buf[i]) < 1e-7;
                bool b = tap.TryReadNewAtEnd(0, first.NextG, 136, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out second);
                ok &= b && second.Copied == 64 && second.NextG == 136;
                for (int i = 0; i < second.Copied; i++) ok &= Math.Abs(buf[i]) < 1e-7;
                SelfTestHost.Check(ok, "STFT AC conditioner freezes each side of a wire gap without joining future baseline",
                    "first=" + a + " gap=" + first.GapMissing + " second=" + b + " value=" + buf[0]);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftFrontendAba()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 24, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[24] } });
                var channel = new ScopeChannel(); var tap = new PlanarStftTap(session, new[] { channel }, 1);
                PlanarStftHeadInfo head; tap.TryGetHead(out head);
                var buf = new double[8]; PlanarStftReadResult first, after, noOp;
                bool a = tap.TryReadNewAtEnd(0, 0, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                channel.Configure(1, ChannelCoupling.DC, false, false);
                bool b = tap.TryReadNewAtEnd(0, 8, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out noOp);
                channel.Configure(10, ChannelCoupling.DC, false, false); channel.Configure(1, ChannelCoupling.DC, false, false);
                bool c = tap.TryReadNewAtEnd(0, 16, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, first.ChannelEpoch, out after);
                SelfTestHost.Check(a && b && first.ChannelEpoch.Equals(noOp.ChannelEpoch) && !c && after.ConditioningMismatch
                    && !tap.IsChannelEpochCurrent(0, first.ChannelEpoch), "STFT channel epoch keeps no-op and rejects frontend ABA");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftCalibrationReadInterleaving()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = 24, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Int16Planes = new[] { new short[24] } });
                var tap = new PlanarStftTap(session, new[] { new ScopeChannel() }, 1);
                PlanarStftHeadInfo head; tap.TryGetHead(out head); var buf = new double[8];
                PlanarStftReadResult first, second;
                bool initial = tap.TryReadNewAtEnd(0, 0, -1, 1200, head.Generation, buf, true, head.ProcessingRevision, null, out first);
                bool injected = false;
                tap.TestBeforeReadValidation = delegate { tap.TestBeforeReadValidation = null; injected = true;
                    var map = ChannelLinearMap.Identity(16); map.Slope = 2; session.Store.SetHardwareMap(0, map); };
                bool read = tap.TryReadNewAtEnd(0, first.NextG, -1, 1200, head.Generation, buf,
                    true, head.ProcessingRevision, first.ChannelEpoch, out second);
                SelfTestHost.Check(initial && injected && !read && second.ConditioningMismatch
                    && !tap.IsChannelEpochCurrent(0, first.ChannelEpoch),
                    "STFT refuses calibration changed after copy before commit",
                    "initial=" + initial + " injected=" + injected + " read=" + read + " mismatch=" + second.ConditioningMismatch);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftEpochNonfiniteHole()
        {
            var device = new FrameTestDevice();
            var session = new PlanarLiveSession(device, SampleCodeFormat.Float64, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var source = new double[24]; for (int i = 0; i < source.Length; i++) source[i] = Math.Sin(i);
                source[10] = double.NaN;
                device.Emit(new PlanarFrameGroup { FirstSampleIndex = 0, SampleCount = source.Length, SampleRateHz = 1200,
                    Format = SampleCodeFormat.Float64, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { ChannelLinearMap.Identity(16) }, Float64Planes = new[] { source } });
                var tap = new PlanarStftTap(session, new[] { new ScopeChannel() }, 1);
                PlanarStftHeadInfo head; tap.TryGetHead(out head);
                var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 8, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1200);
                var buf = new double[8]; PlanarStftChannelEpoch? epoch = null; long cursor = 0;
                var rows = new List<double[]>(); bool ok = true;
                for (int i = 0; i < 3; i++)
                {
                    PlanarStftReadResult r;
                    bool read = tap.TryReadNewAtEnd(0, cursor, head.PublishedG, 1200, head.Generation, buf,
                        true, head.ProcessingRevision, epoch, out r);
                    if (!read || r.Copied != 8 || !r.HasChannelEpoch) { ok = false; break; }
                    epoch = r.ChannelEpoch; cursor = r.NextG; rows.AddRange(stream.Feed(buf, 0, r.Copied));
                }
                ok &= cursor == 24 && rows.Count == 3 && stream.NonFiniteFrames == 1 && stream.SamplesConsumed == 24;
                if (rows.Count == 3)
                    for (int k = 0; k < rows[1].Length; k++)
                        ok &= !double.IsNaN(rows[0][k]) && double.IsNaN(rows[1][k]) && !double.IsNaN(rows[2][k]);
                SelfTestHost.Check(ok, "STFT preserves nonfinite hole and valid suffix under one channel epoch");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void CheckStftFailureAtomicity()
        {
            foreach (string kind in new[] { "null-list-budget", "range-list-budget", "overflow-list-budget", "null-sink-budget", "range-sink-budget", "overflow-sink", "overflow-sink-budget", "negative-offset", "negative-count", "empty-past-end", "wrong-row", "null-callback", "negative-budget" })
            {
                var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var reference = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var input = new double[64]; for (int i = 0; i < input.Length; i++) input[i] = Math.Sin(i);
                stream.Feed(input, 0, 7); reference.Feed(input, 0, 7);
                bool threw = false;
                try
                {
                    if (kind == "null-list-budget") stream.Feed(null, 0, 64, 0);
                    else if (kind == "range-list-budget") stream.Feed(input, 20, 64, 0);
                    else if (kind == "overflow-list-budget") stream.Feed(input, int.MaxValue, 64, 0);
                    else if (kind == "null-sink-budget") stream.FeedFrames(null, 0, 64, 0, new double[5], delegate { });
                    else if (kind == "range-sink-budget") stream.FeedFrames(input, 20, 64, 0, new double[5], delegate { });
                    else if (kind == "overflow-sink") stream.FeedFrames(input, int.MaxValue, 64, new double[5], delegate { });
                    else if (kind == "overflow-sink-budget") stream.FeedFrames(input, int.MaxValue, 64, 0, new double[5], delegate { });
                    else if (kind == "negative-offset") stream.Feed(input, -1, 3);
                    else if (kind == "negative-count") stream.Feed(input, 0, -1, 0);
                    else if (kind == "empty-past-end") stream.Feed(input, input.Length + 1, 0, 0);
                    else if (kind == "wrong-row") stream.FeedFrames(input, 0, 64, 0, new double[4], delegate { });
                    else if (kind == "null-callback") stream.FeedFrames(input, 0, 64, 0, new double[5], null);
                    else stream.Feed(input, 0, 64, -1);
                }
                catch (Exception ex) { threw = ex is ArgumentException; }
                bool unchanged = stream.SamplesConsumed == reference.SamplesConsumed && stream.FramesEmitted == reference.FramesEmitted
                    && stream.FastForwardedFrames == 0;
                var rows = stream.Feed(input, 7, 9); var expected = reference.Feed(input, 7, 9);
                bool same = rows.Count == expected.Count && stream.FramesEmitted == reference.FramesEmitted;
                for (int r = 0; r < Math.Min(rows.Count, expected.Count); r++)
                    for (int k = 0; k < rows[r].Length; k++) same &= rows[r][k] == expected[r][k];
                SelfTestHost.Check(threw && unchanged && same, "STFT invalid feed preserves staged data: " + kind,
                    "threw=" + threw + " unchanged=" + unchanged + " parity=" + same);
            }
        }

        private static void CheckStftGapOverflow()
        {
            foreach (long gap in new[] { long.MaxValue, long.MaxValue - 1, long.MaxValue - 7 })
            {
                var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var reference = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var input = new double[16]; for (int i = 0; i < input.Length; i++) input[i] = Math.Sin(i);
                stream.Feed(input, 0, 7); reference.Feed(input, 0, 7);
                bool threw = false; try { stream.SkipGap(gap); } catch (OverflowException) { threw = true; }
                bool unchanged = stream.SamplesConsumed == 7 && stream.FramesEmitted == 0;
                var rows = stream.Feed(input, 7, 9); var expected = reference.Feed(input, 7, 9);
                bool same = rows.Count == expected.Count;
                for (int r = 0; r < Math.Min(rows.Count, expected.Count); r++)
                    for (int k = 0; k < rows[r].Length; k++) same &= rows[r][k] == expected[r][k];
                SelfTestHost.Check(threw && unchanged && same, "STFT gap overflow is rejected before state mutation: " + gap,
                    "threw=" + threw + " unchanged=" + unchanged + " parity=" + same);
            }
        }

        private static void CheckStftSinkFailureRetirement()
        {
            foreach (bool nonfinite in new[] { false, true })
            foreach (bool budgeted in new[] { false, true })
            {
                var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var input = new double[24]; for (int i = 0; i < input.Length; i++) input[i] = Math.Sin(i);
                if (nonfinite) input[budgeted ? 14 : 10] = double.NaN;
                int callbacks = 0; bool threw = false, rejected = false, gapRejected = false, sinkRejected = false, reset = false;
                var injected = new InvalidOperationException("injected sink fault");
                Action<double[], long> callback = delegate(double[] row, long index)
                    { callbacks++; if (callbacks == 2) throw injected; };
                try { if (budgeted) stream.FeedFrames(input, 0, input.Length, 3, new double[5], callback);
                      else stream.FeedFrames(input, 0, input.Length, new double[5], callback); }
                catch (InvalidOperationException ex) { threw = object.ReferenceEquals(ex, injected); }
                try { stream.Feed(input, 0, 8); } catch (InvalidOperationException) { rejected = true; }
                try { stream.Gap(1); } catch (InvalidOperationException) { gapRejected = true; }
                try { stream.FeedFrames(input, 0, 8, new double[5], delegate { }); } catch (InvalidOperationException) { sinkRejected = true; }
                try { stream.Reset(); reset = stream.Feed(input, 0, 8).Count == 1 && stream.FramesEmitted == 1; } catch { }
                SelfTestHost.Check(threw && callbacks == 2 && rejected && gapRejected && sinkRejected && reset,
                    "STFT sink fault retires partially consumed state until reset: " + (nonfinite ? "nonfinite" : "finite") + " budget=" + budgeted,
                    "threw=" + threw + " callbacks=" + callbacks + " rejected=" + rejected + " gap=" + gapRejected + " sink=" + sinkRejected + " reset=" + reset);
            }
        }

        private static void CheckStftSinkAliasing()
        {
            foreach (bool budgeted in new[] { false, true })
            {
                var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var source = new double[] { 1, 2, 3, 4, 5, 6, 7 }; stream.Feed(source, 0, 7);
                var shared = new double[] { 8, 9, 10, 11, 12 }; var before = (double[])shared.Clone();
                bool threw = false;
                try { if (budgeted) stream.FeedFrames(shared, 0, 5, 10, shared, delegate { });
                      else stream.FeedFrames(shared, 0, 5, shared, delegate { }); }
                catch (ArgumentException) { threw = true; }
                bool unchanged = stream.SamplesConsumed == 7 && stream.FramesEmitted == 0;
                for (int i = 0; i < shared.Length; i++) unchanged &= shared[i] == before[i];
                var rows = stream.Feed(shared, 0, 5);
                SelfTestHost.Check(threw && unchanged && rows.Count == 2,
                    "STFT rejects sample/row-buffer alias before consuming: budget=" + budgeted,
                    "threw=" + threw + " unchanged=" + unchanged + " rows=" + rows.Count);
            }
        }

        private static void CheckStftExclusiveOperation()
        {
            var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
            var entered = new ManualResetEvent(false); var release = new ManualResetEvent(false);
            Exception workerFault = null; bool timedOut = false;
            var worker = new Thread(delegate() {
                try { stream.FeedFrames(new double[8], 0, 8, new double[5], delegate {
                    entered.Set(); if (!release.WaitOne(5000)) timedOut = true; }); }
                catch (Exception ex) { workerFault = ex; }
            });
            worker.IsBackground = true; worker.Start(); bool ready = entered.WaitOne(5000);
            bool feed = false, gap = false, reset = false;
            try { stream.Feed(new double[8], 0, 8); } catch (InvalidOperationException) { feed = true; }
            try { stream.SkipGap(1); } catch (InvalidOperationException) { gap = true; }
            try { stream.Reset(); } catch (InvalidOperationException) { reset = true; }
            release.Set(); bool joined = worker.Join(5000);
            bool usable = false; try { usable = stream.Feed(new double[4], 0, 4).Count == 1; } catch { }
            if (joined) { entered.Dispose(); release.Dispose(); }
            SelfTestHost.Check(ready && joined && !timedOut && workerFault == null && feed && gap && reset && usable,
                "STFT rejects concurrent feed/gap/reset without poisoning active stream",
                "ready=" + ready + " joined=" + joined + " feed=" + feed + " gap=" + gap + " reset=" + reset + " usable=" + usable);
            var reentrant = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
            int refused = 0;
            reentrant.FeedFrames(new double[8], 0, 8, new double[5], delegate {
                try { reentrant.Feed(new double[1], 0, 1); } catch (InvalidOperationException) { refused++; }
                try { reentrant.SkipGap(1); } catch (InvalidOperationException) { refused++; }
                try { reentrant.Reset(); } catch (InvalidOperationException) { refused++; }
            });
            SelfTestHost.Check(refused == 3 && reentrant.FramesEmitted == 1 && reentrant.SamplesConsumed == 8,
                "STFT rejects reentrant callback operations while preserving outer feed");
        }

        private static void CheckStftNearLongLimit()
        {
            var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
            long near = long.MaxValue - 7; long blank = stream.SkipGap(near);
            bool aligned = stream.SamplesConsumed == near && blank == (near + 1) / 4;
            bool rejected = false;
            try { stream.Feed(new double[8], 0, 8, 0); } catch (OverflowException) { rejected = true; }
            bool unchanged = stream.SamplesConsumed == near && stream.FramesEmitted == blank && stream.FastForwardedFrames == 0;
            bool tail = false;
            try { stream.Feed(new double[7], 0, 7); tail = stream.SamplesConsumed == long.MaxValue; } catch { }
            bool finalGap = false; try { stream.SkipGap(1); } catch (OverflowException) { finalGap = true; }
            SelfTestHost.Check(aligned && rejected && unchanged && tail && finalGap,
                "STFT near-Int64 position rejects overflow without damaging valid tail",
                "aligned=" + aligned + " rejected=" + rejected + " unchanged=" + unchanged + " tail=" + tail + " gap=" + finalGap);
        }

        private static void CheckStftFiniteMagnitudeOverflow()
        {
            foreach (bool sink in new[] { false, true })
            {
                var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var input = new double[] { 0, 1e200, -1e200, 1e200, -1e200, 1e200, -1e200, 0 };
                var rows = new List<double[]>();
                if (sink) stream.FeedFrames(input, 0, 8, new double[5], delegate(double[] row, long idx) { rows.Add((double[])row.Clone()); });
                else rows = stream.Feed(input, 0, 8);
                bool finite = rows.Count == 1;
                long floored = 0;
                foreach (double[] row in rows) foreach (double v in row)
                { finite &= !double.IsNaN(v) && !double.IsInfinity(v); if (v == Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.DbFloor) floored++; }
                long invalid = stream.InvalidAmplitudeCells;
                bool diagnostic = stream.NonFiniteFrames == 0 && invalid > 0 && invalid <= floored;
                stream.Reset();
                SelfTestHost.Check(finite && diagnostic && stream.InvalidAmplitudeCells == 0,
                    "STFT counts and floors overflowed amplitudes from finite samples: sink=" + sink,
                    "finite=" + finite + " invalid=" + invalid + " floor=" + floored);
            }
        }

        private static void CheckStftFailureAndGapParityMatrix()
        {
            var random = new Random(72113); bool ok = true; int operations = 0;
            for (int trial = 0; trial < 100 && ok; trial++)
            {
                int hop = 1 + random.Next(8);
                var list = new Enf.OcsFFT.Core.Fft.StftStreamer(8, hop, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var sink = new Enf.OcsFFT.Core.Fft.StftStreamer(8, hop, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                for (int step = 0; step < 30 && ok; step++)
                {
                    int n = random.Next(0, 25), budget = random.Next(0, 6);
                    var input = new double[n]; for (int i = 0; i < n; i++) input[i] = random.NextDouble() * 2 - 1;
                    if (step % 3 == 0)
                    {
                        long beforeL = list.SamplesConsumed, beforeS = sink.SamplesConsumed;
                        long framesL = list.FramesEmitted, framesS = sink.FramesEmitted;
                        bool refusedL = false, refusedS = false;
                        try { list.Feed(input, int.MaxValue, 20, 0); } catch (ArgumentOutOfRangeException) { refusedL = true; }
                        try { sink.FeedFrames(input, int.MaxValue, 20, 0, new double[5], delegate { }); } catch (ArgumentOutOfRangeException) { refusedS = true; }
                        ok &= refusedL && refusedS && list.SamplesConsumed == beforeL && sink.SamplesConsumed == beforeS
                            && list.FramesEmitted == framesL && sink.FramesEmitted == framesS;
                    }
                    if (step % 7 == 0)
                    {
                        long gap = random.Next(1, 30);
                        long a = list.SkipGap(gap); long b = sink.SkipGap(gap); ok &= a == b;
                    }
                    var expected = list.Feed(input, 0, n, budget);
                    var actual = new List<double[]>(); var indexes = new List<long>();
                    int emitted = sink.FeedFrames(input, 0, n, budget, new double[5], delegate(double[] row, long idx)
                    { actual.Add((double[])row.Clone()); indexes.Add(idx); });
                    ok &= emitted == expected.Count && actual.Count == expected.Count
                        && sink.SamplesConsumed == list.SamplesConsumed && sink.FramesEmitted == list.FramesEmitted
                        && sink.FastForwardedFrames == list.FastForwardedFrames;
                    for (int r = 0; r < Math.Min(actual.Count, expected.Count); r++)
                    {
                        ok &= indexes[r] == sink.FramesEmitted - actual.Count + r;
                        for (int k = 0; k < actual[r].Length; k++) ok &= actual[r][k] == expected[r][k];
                    }
                    operations++;
                }
            }
            SelfTestHost.Check(ok && operations == 3000, "STFT failure, budget and gap parity matrix (3000 steps)", "operations=" + operations);
        }

        private static void CheckStftIndependentGridOracle()
        {
            const int n = 8; var random = new Random(48301); bool ok = true; int steps = 0;
            for (int trial = 0; trial < 80 && ok; trial++)
            {
                int hop = random.Next(1, n + 1);
                var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(n, hop, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                var timeline = new List<double?>(); long nextIndex = 0; long expectedFast = 0;
                for (int step = 0; step < 40 && ok; step++)
                {
                    if (step % 6 == 0)
                    {
                        int gap = random.Next(1, 15);
                        for (int i = 0; i < gap; i++) timeline.Add(null);
                        long nextStart = ((timeline.Count + hop - 1) / hop) * hop;
                        long next = Math.Max(nextIndex, nextStart / hop);
                        long actualBlank = stream.SkipGap(gap);
                        ok &= actualBlank == next - nextIndex; nextIndex = next;
                    }
                    int count = random.Next(0, 20), budget = random.Next(0, 5);
                    var input = new double[count];
                    for (int i = 0; i < count; i++) { input[i] = random.NextDouble() * 2 - 1; timeline.Add(input[i]); }
                    long available = timeline.Count >= nextIndex * hop + n
                        ? (timeline.Count - (nextIndex * hop + n)) / hop + 1 : 0;
                    long skip = Math.Max(0, available - budget); nextIndex += skip; expectedFast += skip;
                    var expectedRows = new List<double[]>(); var expectedIndexes = new List<long>();
                    long emit = available - skip;
                    for (long f = 0; f < emit; f++)
                    {
                        var window = new double[n]; int start = (int)(nextIndex * hop);
                        for (int i = 0; i < n; i++)
                        {
                            if (!timeline[start + i].HasValue) ok = false;
                            window[i] = timeline[start + i].GetValueOrDefault();
                        }
                        var one = new Enf.OcsFFT.Core.Fft.StftStreamer(n, hop, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
                        var rows = one.Feed(window, 0, n);
                        ok &= rows.Count == 1; if (rows.Count == 1) expectedRows.Add(rows[0]);
                        expectedIndexes.Add(nextIndex++);
                    }
                    var actualRows = new List<double[]>(); var actualIndexes = new List<long>();
                    stream.FeedFrames(input, 0, count, budget, new double[5], delegate(double[] row, long idx)
                    { actualRows.Add((double[])row.Clone()); actualIndexes.Add(idx); });
                    ok &= stream.SamplesConsumed == timeline.Count && stream.FramesEmitted == nextIndex
                        && stream.FastForwardedFrames == expectedFast && actualRows.Count == expectedRows.Count;
                    for (int r = 0; r < Math.Min(actualRows.Count, expectedRows.Count); r++)
                    {
                        ok &= actualIndexes[r] == expectedIndexes[r];
                        for (int k = 0; k < actualRows[r].Length; k++) ok &= actualRows[r][k] == expectedRows[r][k];
                    }
                    steps++;
                }
            }
            SelfTestHost.Check(ok && steps == 3200, "STFT independent absolute-grid oracle for gap and budget (3200 steps)", "steps=" + steps);
        }

        private static void IgnoreStftRow(double[] row, long index) { }

        private static void CheckStftSinkSteadyAllocation()
        {
            var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(128, 32, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 48000);
            var input = new double[128]; var row = new double[stream.Bins];
            Action<double[], long> sink = IgnoreStftRow;
            for (int i = 0; i < 20; i++) stream.FeedFrames(input, 0, input.Length, 4, row, sink);
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) stream.FeedFrames(input, 0, input.Length, 4, row, sink);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            SelfTestHost.Check(allocated == 0 && stream.RowsAllocated == 0,
                "STFT guarded sink feed has zero current-thread steady allocations over 200 calls", "bytes=" + allocated);
        }

        private static void CheckStftHugeGapMaterialization()
        {
            var stream = new Enf.OcsFFT.Core.Fft.StftStreamer(8, 4, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 1000);
            long gap = long.MaxValue - 7;
            var rows = stream.Gap(gap);
            bool ok = rows.Count == Enf.OcsFFT.Core.Fft.StftStreamer.BlankRowCap
                && stream.SamplesConsumed == gap && stream.FramesEmitted == gap / 4;
            foreach (var row in rows) foreach (var v in row) ok &= double.IsNaN(v);
            bool overflow = false;
            try { stream.Gap(8); } catch (OverflowException) { overflow = true; }
            ok &= overflow && stream.SamplesConsumed == gap && stream.FramesEmitted == gap / 4;
            stream.Reset(); ok &= stream.SamplesConsumed == 0 && stream.FramesEmitted == 0;
            SelfTestHost.Check(ok, "STFT huge gap caps physical rows while retaining full grid and atomic overflow rejection");
        }

        private static void CheckStftBudgetedFeedFramesZeroAllocParity()
        {
            const int N = 128, Hop = 32;
            const double Fs = 48000.0;
            var listStreamer = new Enf.OcsFFT.Core.Fft.StftStreamer(N, Hop, Enf.OcsFFT.Core.Fft.WindowKind.Hann, Fs, default(Enf.OcsFFT.Core.Fft.WindowParams), true);
            var sinkStreamer = new Enf.OcsFFT.Core.Fft.StftStreamer(N, Hop, Enf.OcsFFT.Core.Fft.WindowKind.Hann, Fs, default(Enf.OcsFFT.Core.Fft.WindowParams), true);
            var sig = new double[2048];
            for (int i = 0; i < sig.Length; i++)
                sig[i] = Math.Sin(2.0 * Math.PI * 1000.0 * i / Fs) + 0.25 * Math.Cos(2.0 * Math.PI * 3000.0 * i / Fs);

            var listRows1 = listStreamer.Feed(sig, 0, sig.Length, 10);
            var sinkRows1 = new List<double[]>();
            var sinkIdx1 = new List<long>();
            var work = new double[sinkStreamer.Bins];
            int emitted1 = sinkStreamer.FeedFrames(sig, 0, sig.Length, 10, work, delegate(double[] row, long idx)
            {
                var copy = new double[row.Length];
                Array.Copy(row, copy, row.Length);
                sinkRows1.Add(copy);
                sinkIdx1.Add(idx);
            });

            var listRows2 = listStreamer.Feed(sig, 0, 512, 8);
            var sinkRows2 = new List<double[]>();
            int emitted2 = sinkStreamer.FeedFrames(sig, 0, 512, 8, work, delegate(double[] row, long idx)
            {
                var copy = new double[row.Length];
                Array.Copy(row, copy, row.Length);
                sinkRows2.Add(copy);
            });

            bool ok = sinkStreamer.RowsAllocated == 0
                && emitted1 == listRows1.Count && emitted2 == listRows2.Count
                && sinkStreamer.FramesEmitted == listStreamer.FramesEmitted
                && listRows1.Count == 10 && sinkIdx1.Count == 10;
            for (int r = 0; ok && r < listRows1.Count; r++)
                for (int b = 0; b < listStreamer.Bins; b++)
                    if (Math.Abs(listRows1[r][b] - sinkRows1[r][b]) > 1e-12) { ok = false; break; }
            for (int r = 0; ok && r < listRows2.Count; r++)
                for (int b = 0; b < listStreamer.Bins; b++)
                    if (Math.Abs(listRows2[r][b] - sinkRows2[r][b]) > 1e-12) { ok = false; break; }

            SelfTestHost.Check(ok, "StftStreamer budgeted FeedFrames matches Feed bin-for-bin with zero streamer row allocations");
        }

        private static void CheckM6PyramidCompletenessAndContinuousTailCopy()
        {
            var store = new PlanarAcquisitionStore(2, SampleCodeFormat.Int16, 131072, null);
            var maps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
            const int Chunk = 16384;
            var p0 = new short[Chunk];
            var p1 = new short[Chunk];
            for (int i = 0; i < Chunk; i++) { p0[i] = (short)(i % 300); p1[i] = (short)(-(i % 300)); }

            // Emit 4 continuous blocks (65,536 samples) -> gap of 128 samples -> 2 blocks at new rate -> 1 more block
            long cursor = 0;
            for (int k = 0; k < 4; k++)
            {
                store.AppendFrameGroup(new PlanarFrameGroup
                {
                    FirstSampleIndex = cursor, SampleCount = Chunk, SampleRateHz = 1000000.0,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { p0, p1 }, LinearMaps = maps
                });
                cursor += Chunk;
            }
            cursor += 128; // deliberate wire gap recorded in GapLedger
            store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = cursor, SampleCount = Chunk, SampleRateHz = 1000000.0,
                Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                Int16Planes = new[] { p0, p1 }, LinearMaps = maps
            });
            cursor += Chunk;
            store.AppendFrameGroup(new PlanarFrameGroup
            {
                FirstSampleIndex = cursor, SampleCount = 2048, SampleRateHz = 2000000.0,
                Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                Int16Planes = new[] { p0, p1 }, LinearMaps = maps
            });

            PyramidCompletenessReport bounded = store.AuditPyramidCompleteness(256);
            PyramidCompletenessReport exhaustive = store.AuditPyramidCompleteness(0);
            var tail = new double[4096];
            bool crossRateRefused = !store.TryCopyLatestContinuousCalibrated(0, maps[0], tail, 4096);
            var tailOkBuf = new double[1024];
            bool postRateOk = store.TryCopyLatestContinuousCalibrated(0, maps[0], tailOkBuf, 1024)
                && Math.Abs(tailOkBuf[1023] - maps[0].MapValue(p0[2047])) < 1e-12;

            SelfTestHost.Check(
                bounded.IsComplete && exhaustive.IsComplete
                && exhaustive.CompleteLevelsCount == SimdEnvelopePyramid.LevelCount
                && exhaustive.GapMissingSamples == 128L
                && crossRateRefused && postRateOk,
                "M6 10-level pyramid completeness audit validates GapLedger coverage and TryCopyLatestContinuousCalibrated enforces continuity across gaps and rate seams");
        }

        private static void CheckPlanarDisplayFrameBuilderSkewAndExactEndFftTap()
        {
            const double Fs = 100000.0;
            var dev = new FrameTestDevice();
            using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
            {
                var maps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
                int n = 4096;
                var a = new short[n];
                var b = new short[n];
                for (int i = 0; i < n; i++)
                {
                    a[i] = (short)(i == 1000 ? 3000 : 100);
                    b[i] = (short)(i == 2000 ? -3000 : -100);
                }
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0L, SampleCount = n, SampleRateHz = Fs,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { a, b }, LinearMaps = maps
                });

                var builder = new PlanarDisplayFrameBuilder(session.Store, 256, 128);
                double[] skews = { 0.002, -0.001 }; // CH0 shifted +2 ms, CH1 shifted -1 ms
                // Sample 1000 raw t = 0.010s -> screen t = 0.012s; Sample 2000 raw t = 0.020s -> screen t = 0.019s
                bool envBuilt = builder.TryBuild(0.011, 0.021, maps, skews)
                    && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Envelope;
                double ch0Peak = double.NegativeInfinity, ch1Trough = double.PositiveInfinity;
                for (int i = 0; i < builder.Count; i++)
                {
                    if (builder.BucketHas[0][i] && builder.BucketMax[0][i] > ch0Peak) ch0Peak = builder.BucketMax[0][i];
                    if (builder.BucketHas[1][i] && builder.BucketMin[1][i] < ch1Trough) ch1Trough = builder.BucketMin[1][i];
                }
                bool ptsBuilt = builder.TryBuild(0.0115, 0.0125, maps, skews)
                    && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                    && builder.HasPerChannelPoints
                    && builder.ChannelPointCounts[0] == 100
                    && Math.Abs(builder.ChannelPointTimes[0][50] - 0.012) < 1e-12
                    && Math.Abs(builder.Values[0][50] - maps[0].MapValue(3000)) < 1e-9
                    && builder.LineSkews[0] == skews[0];
                PlanarStoreSnapshot snap = session.Store.CaptureSnapshot();
                double c0 = 0.0, c1 = 0.0;
                bool cursorsOk = session.Store.TryReadCalibratedAtTime(snap, 0, 0.012, skews[0], maps[0], out c0)
                    && session.Store.TryReadCalibratedAtTime(snap, 1, 0.019, skews[1], maps[1], out c1)
                    && Math.Abs(c0 - maps[0].MapValue(3000)) < 1e-9
                    && Math.Abs(c1 - maps[1].MapValue(-3000)) < 1e-9;

                var sc0 = new Enf.OcsFFT.Core.Signals.ScopeChannel();
                var sc1 = new Enf.OcsFFT.Core.Signals.ScopeChannel();
                var fftTap = new PlanarFftTap(session, new[] { sc0, sc1 }, 2);
                var buf0 = new double[1024];
                var buf1 = new double[1024];
                PlanarFftSnapshotInfo info0 = default(PlanarFftSnapshotInfo), info1 = default(PlanarFftSnapshotInfo);
                bool tap0 = fftTap.TrySnapshotLatest(0, buf0, out info0);
                // Emit more samples BEFORE reading CH1 at info0.EndPublishedG
                var tailA = new short[512];
                var tailB = new short[512];
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = n, SampleCount = 512, SampleRateHz = Fs,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { tailA, tailB }, LinearMaps = maps
                });
                bool tap1 = tap0 && fftTap.TrySnapshotAtEnd(1, buf1, info0.EndPublishedG, out info1)
                    && info1.EndPublishedG == info0.EndPublishedG
                    && info1.Copied == 1024
                    && Math.Abs(buf1[1023] - maps[1].MapValue(b[n - 1])) < 1e-9;

                SelfTestHost.Check(
                    envBuilt && ptsBuilt && cursorsOk && tap1
                    && Math.Abs(ch0Peak - maps[0].MapValue(3000)) < 1e-9
                    && Math.Abs(ch1Trough - maps[1].MapValue(-3000)) < 1e-9,
                    "PlanarDisplayFrameBuilder per-channel lineSkews align Points/Envelope/Cursor and PlanarFftTap.TrySnapshotAtEnd freezes exact cross-channel endG across later writes");
            }
        }

        private static void CheckPlanarStftSharedEndAndSynchronizedMsoTap()
        {
            const double Fs = 1000000.0;
            var dev = new FrameTestDevice();
            using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] { 0, 1, 2 }, 65536, null, new[] { "CH1", "CH2", "CH3" }))
            {
                var maps = new[]
                {
                    ChannelLinearMap.Identity(16),
                    ChannelLinearMap.Identity(16),
                    ChannelLinearMap.Identity(16)
                };
                var a0 = new short[2048];
                var b0 = new short[2048];
                var c0 = new short[2048];
                for (int i = 0; i < 2048; i++)
                {
                    a0[i] = (short)(i + 10);
                    b0[i] = (short)(i + 20);
                    c0[i] = (short)(i + 30);
                }
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0L, SampleCount = 2048, SampleRateHz = Fs,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                    Int16Planes = new[] { a0, b0, c0 }, LinearMaps = maps
                });

                var scs = new[] { new ScopeChannel(), new ScopeChannel(), new ScopeChannel() };
                var stftTap = new PlanarStftTap(session, scs, 3);
                PlanarStftHeadInfo head;
                bool gotHead = stftTap.TryGetHead(out head);

                // Emit a subsequent batch AFTER freezing head.PublishedG (2048) to simulate
                // CH2/CH3 draining later on a live stream. Shared-end cap must clamp all 3 to 2048.
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 2048L, SampleCount = 1024, SampleRateHz = Fs,
                    Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                    Int16Planes = new[] { new short[1024], new short[1024], new short[1024] }, LinearMaps = maps
                });

                var d0 = new double[4096];
                var d1 = new double[4096];
                var d2 = new double[4096];
                PlanarStftReadResult r0, r1, r2;
                bool okStft = gotHead && head.PublishedG == 2048L
                    && stftTap.TryReadNewAtEnd(0, 0L, head.PublishedG, Fs, head.Generation, d0, out r0)
                    && stftTap.TryReadNewAtEnd(1, 0L, head.PublishedG, Fs, head.Generation, d1, out r1)
                    && stftTap.TryReadNewAtEnd(2, 0L, head.PublishedG, Fs, head.Generation, d2, out r2)
                    && r0.Copied == 2048 && r1.Copied == 2048 && r2.Copied == 2048
                    && r0.NextG == 2048L && r1.NextG == 2048L && r2.NextG == 2048L
                    && Math.Abs(d0[2047] - maps[0].MapValue(a0[2047])) < 1e-9
                    && Math.Abs(d1[2047] - maps[1].MapValue(b0[2047])) < 1e-9
                    && Math.Abs(d2[2047] - maps[2].MapValue(c0[2047])) < 1e-9;

                // Lockstep 3-channel MSO snapshot across single common snapshot
                var fftTap = new PlanarFftTap(session, scs, 3);
                var msoBufs = new[] { new double[512], new double[512], new double[512] };
                int copied = 0, chMask = 0;
                long endG = 0L;
                double msoFs = 0.0;
                string refusal = null;
                bool okMso = fftTap.TrySnapshotSynchronizedTail(512, msoBufs,
                    out copied, out chMask, out endG, out msoFs, out refusal)
                    && copied == 512 && chMask == 0x7 && endG == 3072L
                    && Math.Abs(msoFs - Fs) < 1e-6 && refusal == null;

                SelfTestHost.Check(okStft && okMso,
                    "PlanarStftTap.TryReadNewAtEnd bounds all channels to one PublishedG and PlanarFftTap.TrySnapshotSynchronizedTail captures lockstep MSO frames");
            }
        }

        private static void CheckRateEpochLogLastFirstSample()
        {
            var log = new Enf.OcsFFT.Core.Capture.RateEpochLog(1000000.0, 0L);
            long e2 = log.Advance(2000000.0, 500000L);
            bool threw = false;
            try { log.Advance(3000000.0, 100L); }
            catch (ArgumentException) { threw = true; }
            bool ok = log.Epoch == e2 && log.LastFirstSample == 500000L && log.RateHz == 2000000.0 && threw;
            SelfTestHost.Check(ok, "RateEpochLog.LastFirstSample tracks epoch boundaries cleanly and guards backward sample advances");
        }

        private static void CheckDirectPlanarProcessingModesAndMath()
        {
            var dev = new FrameTestDevice();
            using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
            {
                const double fs = 100000.0;
                const int n = 2048;
                var ch0 = new short[n];
                var ch1 = new short[n];
                for (int i = 0; i < n; i++)
                {
                    ch0[i] = (short)Math.Round(1000.0 * Math.Sin(2.0 * Math.PI * 500.0 * i / fs) + 500.0);
                    ch1[i] = (short)Math.Round(1000.0 * Math.Sin(2.0 * Math.PI * 500.0 * i / fs));
                }
                var maps = new[]
                {
                    new ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" },
                    new ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" }
                };
                dev.Emit(new PlanarFrameGroup
                {
                    FirstSampleIndex = 0,
                    SampleCount = n,
                    SampleRateHz = fs,
                    Format = SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" },
                    Int16Planes = new[] { ch0, ch1 },
                    LinearMaps = maps
                });

                var builder = new PlanarDisplayFrameBuilder(session.Store, 2048, 256);
                double left = 0.002;
                double right = 0.010; // 800 raw samples

                bool okHr = builder.TryBuildWithProcessing(left, right, null, new[] { false, false }, null,
                    AcquireMode.HighRes, 2, 1, 1)
                    && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                    && Math.Abs(builder.EffectiveSampleRateHz - (fs / 4.0)) < 1e-6
                    && builder.Count > 150 && builder.Count <= 220;

                bool okPk = builder.TryBuildWithProcessing(left, right, null, new[] { false, false }, null,
                    AcquireMode.PeakDetect, 4, 1, 1)
                    && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                    && Math.Abs(builder.EffectiveSampleRateHz - (fs / 4.0)) < 1e-6
                    && builder.Count > 150 && builder.Count <= 220;

                bool okAvg = builder.TryBuildWithProcessing(left, right, null, new[] { true, false }, null,
                    AcquireMode.Average, 2, 8, 1)
                    && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                    && Math.Abs(builder.EffectiveSampleRateHz - (fs / 2.0)) < 1e-6
                    && builder.Count > 300;

                bool okSinc = builder.TryBuildWithProcessing(0.002, 0.004, null, new[] { false, false }, null,
                    AcquireMode.Sample, 1, 1, 4)
                    && builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                    && builder.Count > 700;

                // Evaluate CH1 - CH2 on Sinc points: expected ~ +0.5 V DC difference
                PlanarDisplayFrameBuilder.FrameMode mathMode;
                int mathCount;
                double[] mathX, mathY, mathMin, mathMax;
                bool[] mathHas, mathGap;
                string mathErr;
                bool okMathPts = builder.TryEvaluateMath("CH1 - CH2", new[] { 0, 1 },
                    out mathMode, out mathCount, out mathX, out mathY, out mathMin, out mathMax,
                    out mathHas, out mathGap, out mathErr)
                    && mathMode == PlanarDisplayFrameBuilder.FrameMode.Points
                    && mathCount == builder.Count && string.IsNullOrEmpty(mathErr);
                if (okMathPts)
                {
                    int mid = mathCount / 2;
                    okMathPts = Math.Abs(mathY[mid] - 0.5) < 0.05;
                }

                // The bounded path applies Envelope conditioning, but each
                // channel's extrema still lose cross-channel simultaneity.
                bool okEnv = builder.TryBuildWithProcessing(0.0, 0.020, null, new[] { false, false }, null,
                    AcquireMode.Envelope, 1, 4, 1)
                    && builder.LastBuildRoute == PlanarDisplayFrameBuilder.BuildRoute.ProcessedPoints
                    && builder.Count > 16;
                bool okMathEnv = okEnv && !builder.TryEvaluateMath("CH1 - CH2", new[] { 0, 1 },
                    out mathMode, out mathCount, out mathX, out mathY, out mathMin, out mathMax,
                    out mathHas, out mathGap, out mathErr)
                    && mathMode == PlanarDisplayFrameBuilder.FrameMode.Empty
                    && mathErr != null && mathErr.Contains("not synchronized samples");

                // PlanarFftTap / PlanarStftTap / PlanarWindowMeasurements under Decim=4 + HighRes
                var sc0 = new ScopeChannel();
                sc0.Configure(1.0, ChannelCoupling.DC, false, false, 1.0, 0.0);
                var sc1 = new ScopeChannel();
                sc1.Configure(1.0, ChannelCoupling.DC, false, false, 1.0, 0.0);
                var fftTap = new PlanarFftTap(session, new[] { sc0, sc1 }, 2);
                fftTap.SetAcquisitionProcessing(AcquireMode.HighRes, 4, 1);
                var fftBuf = new double[1024];
                PlanarFftSnapshotInfo fftInfo;
                bool okFft = fftTap.TrySnapshotLatest(0, fftBuf, out fftInfo)
                    && Math.Abs(fftInfo.SampleRateHz - (fs / 8.0)) < 1e-6
                    && fftInfo.Copied == 256;

                var stftTap = new PlanarStftTap(session, new[] { sc0, sc1 }, 2);
                stftTap.SetAcquisitionProcessing(AcquireMode.HighRes, 4, 1);
                PlanarStftHeadInfo stftHead;
                PlanarStftReadResult stftRead;
                bool okStft = stftTap.TryGetHead(out stftHead)
                    && Math.Abs(stftHead.SampleRateHz - (fs / 8.0)) < 1e-6
                    && stftTap.TryReadNew(0, 0L, stftHead.SampleRateHz, stftHead.Generation, fftBuf, out stftRead)
                    && stftRead.Copied == 256 && stftRead.NextG == 2048;

                PlanarMeasurementSnapshot meas = session.MeasurePlane(0, 0.020, sc0, AcquireMode.HighRes, 4, 1);
                bool okMeas = meas.HasData && Math.Abs(meas.SampleRateHz - (fs / 8.0)) < 1e-6
                    // The 20 ms window contains 2000 raw samples, not the
                    // full 2048-sample capture. HighRes after decimation by
                    // four produces 2000 / (4 * 2) = 250 valid outputs.
                    && Math.Abs(meas.Mean - 0.5) < 0.05 && meas.ValidSamples == 250;

                SelfTestHost.Check(okHr && okPk && okAvg && okSinc && okMathPts && okMathEnv && okFft && okStft && okMeas,
                    "direct planar display builder, Math evaluator, FFT/STFT taps, and measurements honor decimation, acquire modes, BW limit, and Sinc reconstruction",
                    "HighRes=" + okHr + " Peak=" + okPk + " Average=" + okAvg + " Sinc=" + okSinc
                    + " MathPoints=" + okMathPts + " MathEnvelope=" + okMathEnv + " FFT=" + okFft
                    + " STFT=" + okStft + " Measurement=" + okMeas + " measurementSamples=" + meas.ValidSamples
                    + " measurementRate=" + meas.SampleRateHz.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    + " measurementMean=" + meas.Mean.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }
}
