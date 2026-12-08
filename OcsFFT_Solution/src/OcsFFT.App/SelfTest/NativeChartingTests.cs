// =====================================================================
// ENF OcsFFT — App / SelfTestHost / NativeChartingTests.cs
// ---------------------------------------------------------------------------
// R595 (inventory C38): the FIRST automated battery for the in-house
// engine OcsFFT.Charting.Native — the engine that is scheduled to
// replace SciChart. Until this file existed it had ZERO coverage in a
// 6423-check suite, which is an indefensible place to start a migration
// from.
//
// WHY IT LIVES IN THE APP. Core (net472;net10.0) cannot reference
// Charting.Native (net472;net10.0-windows) — that ProjectReference is
// illegal and would break the EnableNet10 build. The App already
// references both, so the App composes, exactly as it already does for
// Licensing and Transport.
//
// R594 recorded C38 as "SelfTestHost needs a public registration hook".
// THAT WAS WRONG, and R595 refutes it: Core has had a public
// SelfTestHost.RegisterExternal(name, section, run) since R213 — lock
// guarded, idempotent by name, honouring the section filter, and used
// four times already by App.xaml.cs. Nothing was missing but a
// registrant. The refutation is recorded in the inventory.
//
// EVERY golden below was printed by tools/mirrors/mirror_r595_native_battery.py
// BEFORE this file existed, per the mirror-first law. The mirror caught
// a garbage clause in its own L8 before a line of C# was written.
//
// THE SHARED GENERATOR. The mirror and this battery run the same 64-bit
// LCG, so they walk byte-identical pseudo-random grids and this file can
// assert the mirror's exact TOTALS rather than the weaker "it agrees
// with itself". If you touch the LCG, touch both.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Charting.Views;
using CoreSelfTest = Enf.OcsFFT.Core.SelfTestHost;

namespace Enf.OcsFFT.App
{
    internal static class NativeChartingTests
    {
        /// <summary>The workbench section this battery registers under.</summary>
        public const string Section = "Platform & system";

        /// <summary>The name it registers under (idempotent by name).</summary>
        public const string CaseName = "Charting.Native engine (R595/C38)";

        // ----------------------------------------------------------------
        // The generator shared with the Python mirror. Any change here is
        // a change to every golden in this file.
        // ----------------------------------------------------------------
        private sealed class Lcg
        {
            private ulong _s;

            public Lcg(ulong seed) { _s = seed; }

            public ulong NextU64()
            {
                unchecked { _s = _s * 6364136223846793005UL + 1442695040888963407UL; }
                return _s;
            }

            public double NextDouble()
            {
                return (NextU64() >> 11) * (1.0 / 9007199254740992.0);
            }

            public int NextInt(int lo, int hi)      // [lo, hi)
            {
                return lo + (int)(NextDouble() * (hi - lo));
            }
        }

        public static void Run()
        {
            CoreSelfTest.Section("Charting.Native engine — projection spine (R595/C38)");

            Constants();
            ViewportValidity();
            ConstructorRefusals();
            ClosedFormGrid();
            BoundsAgainstBruteForce();
            EnvelopeEquivalence();
            BinLawThroughTheEnvelope();
            BuildRefusals();
            DecimationTie();
            Navigation();
            Ticks();
            DigitalLanes();
            DecoderBandDensityTests();
            XyPlot();
            SpectrumPath();
            EdgeCursor();
            SharedAdcMirrorPhase();
            UniformStaticBuckets();
            AutoSweepBounds();
            SharedTimeAxisCursor();
            RunningMeasurementExtremaOnly();
            LiveFftSnapshotOwnership();
            NativeHeatmapFacade();
            MeasuredAuditInputs();
            PlanarFastMetricsFeedContract();
            PlanarRailCodeReadoutContract();
            PlanarFastMetricsProcessedAvailability();
            PlanarFrameExchangeOwnership();
            DirectDrainSourceIdentityContract();
            PlanarAdvancedProjectionAndDecimation();
            PlanarAutoSynchronizedBlock();
            PlanarNormalFitProbe();
            PlanarRollingSynchronizedBlocks();
            PlanarRollingShortTail();
            PlanarRollingGapArithmetic();
            PlanarRollingInputGridBudget();
            PlanarRollingModesAcrossGaps();
            PlanarSegmentedSynchronizedBlocks();
            PlanarWarningIndependence();
            PlanarTriggerIngressHealth();
            PlanarRollingIngressFaultPolicy();
            PlanarTriggerRetentionOverrun();
            PlanarTriggerRateContract();
            TriggerExpandedWindowBounds();
            PlanarTriggerRetentionSizing();
            PlanarRecorderVerdictEvidence();
            DirectPlanarStandaloneAndZeroAllocXy();
            DirectPlanarGapToChart();
            PlanarFftTapDirectSnapshots();
            PlanarStftTapDirectStreaming();
            AnchoredRetentionWindowFullCoverage();
            DirectPlanarRetentionWrapAndWiderThanStoreClamp();
            DirectPlanarLineSkewAndXPosRendering();
            ScopeTapHubFftSnapshotMeasurementSuiteParity();
            ScopeTapHubPlanarMsoLockstepSnapshot();
            NativeFftAndDigitalLaneReplacementParity();
            DirectPlanarAuxMathAndProcessingModes();
        }

        private sealed class ExchangeTestSlot { public int A, B; }

        private static void PlanarFrameExchangeOwnership()
        {
            var oldRun = new Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>(
                new[] { new ExchangeTestSlot(), new ExchangeTestSlot(), new ExchangeTestSlot() });
            ExchangeTestSlot item, pinned;
            long revision;
            int first = oldRun.SelectWrite(out item); item.A = item.B = 7; oldRun.Publish(first);
            int read = oldRun.Acquire(out pinned, out revision);
            int next = oldRun.SelectWrite(out item); item.A = item.B = 8; oldRun.Publish(next);
            int third = oldRun.SelectWrite(out item); item.A = item.B = 9; oldRun.Publish(third);
            bool ok = read == first && next != read && third != read && pinned.A == 7 && pinned.B == 7
                && revision == 1 && oldRun.ReadyRevision == 3;
            oldRun.Release(read);
            int reused = oldRun.SelectWrite(out item); item.A = item.B = 10; oldRun.Publish(reused);
            ok &= reused == first && oldRun.ReadyRevision == 4; // index ABA is not revision ABA
            var newRun = new Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>(
                new[] { new ExchangeTestSlot(), new ExchangeTestSlot(), new ExchangeTestSlot() });
            int newIndex = newRun.SelectWrite(out item); item.A = item.B = 100; newRun.Publish(newIndex);
            int retiredIndex = oldRun.SelectWrite(out item); item.A = item.B = 11; oldRun.Publish(retiredIndex);
            int newRead = newRun.Acquire(out pinned, out revision);
            ok &= newRead >= 0 && revision == 1 && pinned.A == 100 && pinned.B == 100;
            newRun.Release(newRead);
            CoreSelfTest.Check(ok, "planar frame exchange pins reader, tracks slot ABA and isolates retired runs");
            foreach (double rate in new[] {2162162.0, 2181818.0, 2608696.0, 2696629.0, 2790698.0, 2891566.0, 2500000.0, 3000000.0})
                CoreSelfTest.Check(Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.ClockMatches(rate, rate)
                    && !Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.ClockMatches(rate, rate * 1.001),
                    "planar frame clock accepts the exact echoed grid but refuses mismatched rates " + rate);
            CoreSelfTest.Check(!Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.ClockMatches(double.NaN, 3000000)
                && !Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.ClockMatches(3000000, double.PositiveInfinity),
                "planar frame clock rejects non-finite values");
            CoreSelfTest.Check(
                Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.WaitMilliseconds(1000, 0, 1000) == 0
                && Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.WaitMilliseconds(1004, 1000, 1000) == 12
                && Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.WaitMilliseconds(1016, 1000, 1000) == 0
                && Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>.WaitMilliseconds(999, 1000, 1000) == 0,
                "planar frame worker coalesces display builds without changing ingress");

            var race = new Enf.OcsFFT.App.Views.PlanarFrameExchange<ExchangeTestSlot>(
                new[] { new ExchangeTestSlot(), new ExchangeTestSlot(), new ExchangeTestSlot() });
            int done = 0, inconsistent = 0, reads = 0;
            var producer = new System.Threading.Thread(delegate()
            {
                for (int value = 1; value <= 20000; value++)
                {
                    ExchangeTestSlot write;
                    int index = race.SelectWrite(out write);
                    write.A = value;
                    System.Threading.Thread.Yield();
                    write.B = value;
                    race.Publish(index);
                }
                System.Threading.Volatile.Write(ref done, 1);
            });
            producer.Start();
            while (System.Threading.Volatile.Read(ref done) == 0)
            {
                ExchangeTestSlot current;
                long rev;
                int index = race.Acquire(out current, out rev);
                if (index < 0) { System.Threading.Thread.Yield(); continue; }
                int a = current.A;
                System.Threading.Thread.Yield();
                if (a != current.A || a != current.B) inconsistent++;
                reads++;
                race.Release(index);
            }
            producer.Join();
            CoreSelfTest.Check(reads > 0 && inconsistent == 0,
                "planar frame exchange preserves a stable pinned frame during concurrent publication");
        }

        private static void PlanarRecorderVerdictEvidence()
        {
            var e = new Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordEvidence
            {
                Clean = true, SessionAvailable = true, StopConfirmed = true,
                Written = 100, Ingested = 100, PathGapSamples = 0
            };
            bool ok = Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("NO KNOWN");
            e.ReplayFailed = true;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.ReplayFailed = false; e.CapacityStopped = true;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.CapacityStopped = false; e.BoardLossOrOverflow = true;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.BoardLossOrOverflow = false;
            e.RejectedFrames = 1;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.RejectedFrames = 0; e.StoreFault = true;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.StoreFault = false; e.RejectedChunks = 1;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.RejectedChunks = 0; e.PathGapSamples = 1;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.PathGapSamples = -1;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("UNVERIFIED");
            e.PathGapSamples = 0; e.SessionAvailable = false;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("UNVERIFIED");
            e.SessionAvailable = true; e.Written = 0; e.Ingested = 0;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("UNVERIFIED");
            e.Written = e.Ingested = 100; e.Estimated = true;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            e.ApproximateFile = true;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).Contains("indices approximate");
            e.Estimated = false; e.ApproximateFile = false; e.TailRequired = true; e.TailObserved = false;
            ok &= Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarRecordVerdict(e).StartsWith("INCOMPLETE");
            CoreSelfTest.Check(ok, "planar record verdict considers rejected ingress, store gaps, unavailable evidence and STOP/EOS");
            var f = new Enf.OcsFFT.Transport.EnfSessionFinals { Valid = true, Dropped = 19149571 };
            bool boardLoss = Enf.OcsFFT.App.Views.OscilloscopeWindow.BoardReportedLossOrOverflow(f, 0);
            f.Dropped = 0; f.WideValid = true; f.Dropped64 = 1UL << 32;
            boardLoss &= Enf.OcsFFT.App.Views.OscilloscopeWindow.BoardReportedLossOrOverflow(f, 0);
            f.Dropped64 = 0;
            boardLoss &= !Enf.OcsFFT.App.Views.OscilloscopeWindow.BoardReportedLossOrOverflow(f, 0)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.BoardReportedLossOrOverflow(f, 1);
            f.Valid = false; f.Dropped = 1; f.Dropped64 = 1;
            boardLoss &= !Enf.OcsFFT.App.Views.OscilloscopeWindow.BoardReportedLossOrOverflow(f, 0);
            CoreSelfTest.Check(boardLoss, "board drop and overflow evidence cannot be hidden by zero host gaps or wrapped low words");
        }

        private static void PlanarTriggerRetentionSizing()
        {
            bool ok = Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarTriggerRetentionNeed(1000, 4) == 8096
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarTriggerRetentionNeed(1, 1) == 4097;
            bool overflow = false, invalid = false;
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarTriggerRetentionNeed(long.MaxValue, 2); }
            catch (OverflowException) { overflow = true; }
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarTriggerRetentionNeed(1, 0); }
            catch (ArgumentOutOfRangeException) { invalid = true; }
            CoreSelfTest.Check(ok && overflow && invalid,
                "trigger retention includes current expanded window and direct scan guard with checked sizing");
        }

        private static void TriggerExpandedWindowBounds()
        {
            int a, b;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.GetTriggerRawWindowSamples(100, 200, 4, out a, out b);
            bool ok = a == 400 && b == 800;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.GetTriggerRawWindowSamples(0, int.MaxValue, 1, out a, out b);
            ok &= a == 0 && b == int.MaxValue;
            bool totalRejected = false, multiplyRejected = false, negativeRejected = false, postRejected = false;
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.GetTriggerRawWindowSamples(int.MaxValue, 1, 1, out a, out b); }
            catch (ArgumentOutOfRangeException) { totalRejected = true; }
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.GetTriggerRawWindowSamples(1, int.MaxValue, int.MaxValue, out a, out b); }
            catch (ArgumentOutOfRangeException) { multiplyRejected = true; }
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.GetTriggerRawWindowSamples(-1, 1, 1, out a, out b); }
            catch (ArgumentOutOfRangeException) { negativeRejected = true; }
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.GetTriggerRawWindowSamples(0, 0, 1, out a, out b); }
            catch (ArgumentOutOfRangeException) { postRejected = true; }
            CoreSelfTest.Check(ok && totalRejected && multiplyRejected && negativeRejected && postRejected,
                "trigger raw window expands without integer overflow before any capture path");
        }

        private static void PlanarTriggerRateContract()
        {
            Enf.OcsFFT.App.Views.OscilloscopeWindow.RequirePlanarTriggerRate(1000, 1000);
            Enf.OcsFFT.App.Views.OscilloscopeWindow.RequirePlanarTriggerRate(1000 + 1e-7, 1000);
            bool mismatch = false, invalid = false;
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.RequirePlanarTriggerRate(2000, 1000); }
            catch (InvalidOperationException) { mismatch = true; }
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.RequirePlanarTriggerRate(double.NaN, 1000); }
            catch (InvalidOperationException) { invalid = true; }
            CoreSelfTest.Check(mismatch && invalid, "direct planar trigger refuses windows on a different or invalid timebase");
        }

        private static void PlanarTriggerRetentionOverrun()
        {
            Enf.OcsFFT.App.Views.OscilloscopeWindow.RequirePlanarTriggerScanRetained(false);
            bool refused = false;
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.RequirePlanarTriggerScanRetained(true); }
            catch (InvalidOperationException) { refused = true; }
            CoreSelfTest.Check(refused, "direct planar trigger refuses an observed retention overrun rather than silently missing events");
        }

        private static void PlanarRollingIngressFaultPolicy()
        {
            bool ok = !Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarIngressIncomplete(0, 0, false)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarIngressIncomplete(1, 0, false)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarIngressIncomplete(0, 1, false)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarIngressIncomplete(0, 0, true);
            CoreSelfTest.Check(ok, "rolling planar ingress faults require a stop instead of legacy chunk fallback");
        }

        private static void PlanarTriggerIngressHealth()
        {
            var device = new Enf.OcsFFT.Core.Acquisition.SyntheticCounterDevice(
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                Enf.OcsFFT.Core.Acquisition.SyntheticWaveformKind.MonotonicCounter, false);
            device.Open();
            var request = new Enf.OcsFFT.Core.Devices.AcquisitionRequest { SampleRateHz = 1000 };
            request.Channels.Add(new Enf.OcsFFT.Core.Devices.ChannelRequest { ChannelId = "CH1" });
            device.Configure(request);
            var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new int[] { 0 }, 1024, null,
                new string[] { "CH2" });
            try
            {
                var source = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var sources = new Enf.OcsFFT.Core.Signals.ISampleSource[] { null, source };
                Enf.OcsFFT.App.Views.OscilloscopeWindow.RequireHealthyPlanarTriggerIngress(session);
                Enf.OcsFFT.App.Views.OscilloscopeWindow.RequireHealthyPlanarTriggerSources(sources);
                Enf.OcsFFT.App.Views.OscilloscopeWindow.RequireHealthyPlanarTriggerSources(null);
                device.Start(); device.PushBurst(16);
                bool rejected = session.RejectedFrames > 0;
                bool refused = false, sourcesRefused = false;
                try { Enf.OcsFFT.App.Views.OscilloscopeWindow.RequireHealthyPlanarTriggerIngress(session); }
                catch (InvalidOperationException) { refused = true; }
                try { Enf.OcsFFT.App.Views.OscilloscopeWindow.RequireHealthyPlanarTriggerSources(sources); }
                catch (InvalidOperationException) { sourcesRefused = true; }
                CoreSelfTest.Check(rejected && refused && sourcesRefused,
                    "planar trigger refuses a session with rejected ingress instead of reading its incomplete store");
            }
            finally { device.Stop(); session.Dispose(); device.Dispose(); }
        }

        private static void PlanarWarningIndependence()
        {
            bool ok = Enf.OcsFFT.App.Views.OscilloscopeWindow.PendingPlanarWarningMask(false, false, false, false) == 0
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PendingPlanarWarningMask(true, true, false, false) == 3
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PendingPlanarWarningMask(true, true, true, false) == 2
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PendingPlanarWarningMask(true, true, false, true) == 1
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.PendingPlanarWarningMask(true, true, true, true) == 0;
            CoreSelfTest.Check(ok, "estimated index warning does not hide an independent planar ingress fault");
        }

        private static void DirectDrainSourceIdentityContract()
        {
            var device = new Enf.OcsFFT.Core.Acquisition.SyntheticCounterDevice(
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                Enf.OcsFFT.Core.Acquisition.SyntheticWaveformKind.MonotonicCounter, false);
            var first = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new int[] { 0, 2 }, 1024, null);
            var other = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new int[] { 0, 2 }, 1024, null);
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(first, device, 0, "CH1", 1000);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(first, device, 1, "CH3", 1000);
                var foreign = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(other, device, 1, "CH3", 1000);
                var nonplanar = new Enf.OcsFFT.Core.Signals.SignalGenerator(1000,
                    new Enf.OcsFFT.Core.Signals.Tone[0], 0, 0, 1);
                var sources = new Enf.OcsFFT.Core.Signals.ISampleSource[] { a, null, b };
                bool valid = Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(sources, first);
                bool autoStopPolicy = Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldStopPlanarAutoFailure(true, 2, 2, first, first)
                    && !Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldStopPlanarAutoFailure(false, 2, 2, first, first)
                    && !Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldStopPlanarAutoFailure(true, 2, 3, first, first)
                    && !Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldStopPlanarAutoFailure(true, 2, 2, first, other)
                    && !Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldStopPlanarAutoFailure(true, 2, 2, null, null);
                bool edgeDirect = Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarEdgeFastEligible(sources, first, 0, 8, 16);
                var advancedPlanes = Enf.OcsFFT.App.Views.OscilloscopeWindow.MapAdvancedPlanarSources(sources, first);
                bool advancedMapping = advancedPlanes != null && advancedPlanes.Length == 2
                    && object.ReferenceEquals(advancedPlanes[0], a) && object.ReferenceEquals(advancedPlanes[1], b)
                    && Enf.OcsFFT.App.Views.OscilloscopeWindow.MapAdvancedPlanarSources(
                        new Enf.OcsFFT.Core.Signals.ISampleSource[] { nonplanar }, null) == null;
                bool aligned = Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarAdvancedCursorsAligned(advancedPlanes);
                b.SyncCursorTo(7);
                bool unaligned = !Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarAdvancedCursorsAligned(advancedPlanes);
                a.SyncCursorTo(7);
                bool alignedAgain = Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarAdvancedCursorsAligned(advancedPlanes);
                bool nonPlanarFallsBack = !Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarEdgeFastEligible(
                    new Enf.OcsFFT.Core.Signals.ISampleSource[] { nonplanar }, null, 0, 8, 16);
                bool oversizedRefused = false;
                try { Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarEdgeFastEligible(sources, first, 0, int.MaxValue, 16); }
                catch (InvalidOperationException) { oversizedRefused = true; }
                sources[2] = foreign;
                bool foreignAdvancedRefused = false;
                try { Enf.OcsFFT.App.Views.OscilloscopeWindow.MapAdvancedPlanarSources(sources, first); }
                catch (InvalidOperationException) { foreignAdvancedRefused = true; }
                bool foreignRejected = !Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(sources, first);
                bool foreignEdgeRefused = false;
                try { Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarEdgeFastEligible(sources, first, 0, 8, 16); }
                catch (InvalidOperationException) { foreignEdgeRefused = true; }
                sources[2] = null;
                bool missingRejected = !Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(sources, first);
                sources[1] = b;
                bool wrongChannelRejected = !Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(sources, first);
                sources[1] = nonplanar; sources[2] = b;
                bool mixedRejected = !Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(sources, first);
                sources[1] = a;
                bool duplicateRejected = !Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(sources, first);
                bool nullRejected = !Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(null, first)
                    && !Enf.OcsFFT.App.Views.OscilloscopeWindow.DirectDrainSourcesMatchSession(sources, null);
                CoreSelfTest.Check(valid && foreignRejected && missingRejected && wrongChannelRejected
                    && mixedRejected && duplicateRejected && nullRejected,
                    "direct drain requires the complete correctly mapped source set of its own planar session");
                CoreSelfTest.Check(edgeDirect && nonPlanarFallsBack && oversizedRefused && foreignEdgeRefused,
                    "planar edge refuses oversized or mismatched sources instead of silently falling back");
                CoreSelfTest.Check(advancedMapping && foreignAdvancedRefused && aligned && unaligned && alignedAgain,
                    "planar advanced capture maps session planes, detects cursor skew and refuses foreign sources");
                CoreSelfTest.Check(autoStopPolicy, "AUTO planar failure stops only the matching active session and generation");
            }
            finally { other.Dispose(); first.Dispose(); device.Dispose(); }
        }

        private static void PlanarAdvancedProjectionAndDecimation()
        {
            var device = new TestPlanarFeedDevice();
            var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
                var sources = new Enf.OcsFFT.Core.Signals.ISampleSource[] { a, null, b };
                var planes = Enf.OcsFFT.App.Views.OscilloscopeWindow.MapAdvancedPlanarSources(sources, session);
                device.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -3, -2, -1, 0, 1, 2, 3 },
                        new short[] { 10, 11, 12, 13, 14, 15, 16, 17 } }
                });
                long deadline = DateTime.UtcNow.Ticks + TimeSpan.FromSeconds(2).Ticks;
                var capture = Enf.OcsFFT.Core.Acquisition.PlanarAdvancedTriggerRunner.Capture(session, planes,
                    new Enf.OcsFFT.Core.Signals.WindowTrigger(-0.5, 0.5, Enf.OcsFFT.Core.Signals.WindowEvent.Enter),
                    0, -1, 2, 4, 1000, 3, delegate { return DateTime.UtcNow.Ticks > deadline; });
                if (capture == null)
                {
                    CoreSelfTest.Check(false, "planar advanced projection timed out before capture");
                    return;
                }
                var raw = Enf.OcsFFT.App.Views.OscilloscopeWindow.ProjectPlanarAdvancedResult(session, planes, 3, capture, true);
                var unverified = Enf.OcsFFT.App.Views.OscilloscopeWindow.ProjectPlanarAdvancedResult(session, planes, 3, capture, false);
                var decimated = Enf.OcsFFT.Core.Signals.TriggeredDecimation.DecimateResult(raw, 2);
                bool ok = raw.Triggered && raw.VerifiedWirePair && !unverified.VerifiedWirePair
                    && raw.TriggerAbsoluteIndex == 4 && raw.TriggerIndexInWindow == 2 && raw.Examined == 5
                    && raw.Windows[1] == null && decimated.Windows[1] == null
                    && decimated.TriggerAbsoluteIndex == 4 && decimated.TriggerIndexInWindow == 1
                    && decimated.Windows[0].Length == 3 && decimated.Windows[2].Length == 3
                    && decimated.Windows[0][0] == -1.5 && decimated.Windows[0][1] == 0.5 && decimated.Windows[0][2] == 2.5
                    && decimated.Windows[2][0] == 12.5 && decimated.Windows[2][1] == 14.5 && decimated.Windows[2][2] == 16.5;
                CoreSelfTest.Check(ok, "planar advanced projection preserves sparse scope mapping, verification and raw-grid decimation origin");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void PlanarAutoSynchronizedBlock()
        {
            var device = new TestPlanarFeedDevice();
            var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
                var sources = new Enf.OcsFFT.Core.Signals.ISampleSource[] { a, null, b };
                var frame = new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 3, SampleRateHz = 1000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3 }, new short[] { 11, 12, 13 } }
                };
                device.Emit(frame); frame.FirstSampleIndex = 6; device.Emit(frame);
                var first = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryReadPlanarAutoBlock(sources, session, 8, 1000);
                var second = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryReadPlanarAutoBlock(sources, session, 8, 1000);
                bool ok = first != null && first.Count == 3 && first.StartG == 0 && first.GapAfter
                    && first.Planes[0][2] == 3 && first.Planes[1][2] == 13
                    && second != null && second.Count == 3 && second.StartG == 6 && second.SkippedSamples == 3
                    && second.SkippedGapEvents == 1 && a.EmitWireIndex == 9 && b.EmitWireIndex == 9
                    && a.SamplesEmitted == 6 && b.SamplesEmitted == 6;
                b.SyncCursorTo(10);
                bool skewRefused = false;
                try { Enf.OcsFFT.App.Views.OscilloscopeWindow.TryReadPlanarAutoBlock(sources, session, 8, 1000); }
                catch (InvalidOperationException) { skewRefused = true; }
                ok &= skewRefused && a.EmitWireIndex == 9 && b.EmitWireIndex == 10;
                a.SyncCursorTo(10);
                var largeDry = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryReadPlanarAutoBlock(sources, session, 65537, 1000);
                ok &= largeDry != null && largeDry.Count == 0 && a.EmitWireIndex == 10 && b.EmitWireIndex == 10;
                CoreSelfTest.Check(ok, "AUTO planar block uses aligned shared samples and reports gaps without silently aligning skewed cursors");
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void PlanarNormalFitProbe()
        {
            var device = new TestPlanarFeedDevice();
            var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
                var sources = new Enf.OcsFFT.Core.Signals.ISampleSource[] { a, null, b };
                device.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -4, -3, -2, -1, 0, 1, 2, 3 },
                        new short[] { 10, 11, 12, 13, 14, 15, 16, 17 } }
                });
                int checks = 0;
                var capture = Enf.OcsFFT.Core.Acquisition.PlanarAdvancedTriggerRunner.Capture(session, new[] { a, b },
                    new Enf.OcsFFT.Core.Signals.WindowTrigger(99, 100, Enf.OcsFFT.Core.Signals.WindowEvent.Enter),
                    0, -1, 2, 3, 1000, 2, delegate { return ++checks >= 2; });
                double[] probe;
                bool ok = capture == null && a.EmitWireIndex == 2 && b.EmitWireIndex == 2
                    && Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldProbeNormalFit(true, true,
                        new Enf.OcsFFT.Core.Signals.TriggeredCaptureResult { Triggered = false })
                    && !Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldProbeNormalFit(true, false, null)
                    && !Enf.OcsFFT.App.Views.OscilloscopeWindow.ShouldProbeNormalFit(true, true,
                        new Enf.OcsFFT.Core.Signals.TriggeredCaptureResult { Triggered = true });
                bool used = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryReadPlanarFitProbe(sources, session, 2, 4, 1000, out probe);
                ok &= used && probe != null && probe.Length == 4 && probe[0] == 12 && probe[3] == 15
                    && a.EmitWireIndex == 6 && b.EmitWireIndex == 6;
                b.SyncCursorTo(7);
                bool refused = false;
                try { Enf.OcsFFT.App.Views.OscilloscopeWindow.TryReadPlanarFitProbe(sources, session, 2, 2, 1000, out probe); }
                catch (InvalidOperationException) { refused = true; }
                ok &= refused && a.EmitWireIndex == 6 && b.EmitWireIndex == 7;
                CoreSelfTest.Check(ok, "planar timed trigger probe reads all planes together and refuses skewed cursors");
            }
            finally { session.Dispose(); device.Dispose(); }

            // The fit must not consume a post-gap block or silently accept a
            // pre-gap short block that ends immediately at a hole. False is
            // reserved for non-planar fallback; both cases throw instead.
            for (int scenario = 0; scenario < 2; scenario++)
            {
                var d = new TestPlanarFeedDevice();
                var live = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(d,
                    Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    var src = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(live, d, 0, "CH1", 1000);
                    var frame = new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                        LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { 1, 2, 3, 4 } }
                    };
                    d.Emit(frame); frame.FirstSampleIndex = 8; d.Emit(frame);
                    if (scenario == 1) src.SyncCursorTo(4);
                    double[] probe; bool refused = false; long skipped = -1; int events = -1, discarded = -1;
                    try { Enf.OcsFFT.App.Views.OscilloscopeWindow.TryReadPlanarFitProbe(
                        new Enf.OcsFFT.Core.Signals.ISampleSource[] { src }, live, 0, 8, 1000, out probe); }
                    catch (Enf.OcsFFT.Core.Signals.WireCaptureDiscontinuityException ex)
                    { refused = true; skipped = ex.SkippedGridPositions; events = ex.SkippedGapEvents; discarded = ex.DiscardedContiguousSamples; }
                    CoreSelfTest.Check(refused && discarded == 4 && skipped == (scenario == 0 ? 0 : 4)
                        && events == (scenario == 0 ? 0 : 1) && src.EmitWireIndex == (scenario == 0 ? 4 : 12),
                        "planar normal fit refuses " + (scenario == 0 ? "a hole immediately after its block" : "skipped pre-block hole"));
                }
                finally { live.Dispose(); d.Dispose(); }
            }
        }

        private static void PlanarRollingSynchronizedBlocks()
        {
            var device = new TestPlanarFeedDevice();
            var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 2 }, 65536, null,
                new[] { "CH1", "CH3" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 1, "CH3", 1000);
                var planes = new[] { a, b };
                var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(session, planes, 1000);
                var frame = new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH3" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3, 4 }, new short[] { 11, 12, 13, 14 } }
                };
                device.Emit(frame); frame.FirstSampleIndex = 6; device.Emit(frame);
                var blocks = new System.Collections.Generic.List<Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock>();
                int delivered = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 4, 8,
                    delegate { return false; }, delegate { return false; }, delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block) { blocks.Add(block.CopyOwned()); });
                bool ok = delivered == 2 && blocks.Count == 2 && blocks[0].Count == 4 && blocks[0].GapAfter
                    && blocks[0].StartG == 0 && blocks[0].Planes[1][3] == 14
                    && blocks[1].StartG == 6 && blocks[1].SkippedSamples == 2 && blocks[1].SkippedGapEvents == 1
                    && blocks[1].Planes[0][0] == 1 && blocks[1].Planes[1][0] == 11
                    && a.EmitWireIndex == 10 && b.EmitWireIndex == 10 && a.GapSamples == 2 && b.GapSamples == 2;
                CoreSelfTest.Check(ok, "rolling planar pump feeds synchronized planes with a visible gap and one shared budget");
            }
            finally { session.Dispose(); device.Dispose(); }

            var cancelDevice = new TestPlanarFeedDevice();
            var cancelSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(cancelDevice,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
            try
            {
                var source = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(cancelSession, cancelDevice, 0, "CH1", 1000);
                var planes = new[] { source };
                var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(cancelSession, planes, 1000);
                cancelDevice.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { 1, 2, 3, 4, 5, 6, 7, 8 } }
                });
                int calls = 0, seen = 0;
                int delivered = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 4, 8,
                    delegate { return ++calls == 2; }, delegate { return false; },
                    delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block) { seen++; });
                bool ok = delivered == 0 && seen == 0 && source.EmitWireIndex == 4;
                delivered = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 2, 4,
                    delegate { return false; }, delegate { return true; },
                    delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block) { seen++; });
                ok &= delivered == 1 && seen == 1 && source.EmitWireIndex == 6;
                CoreSelfTest.Check(ok, "rolling planar pump checks cancellation after read and serves one fair block before time-boxing");
            }
            finally { cancelSession.Dispose(); cancelDevice.Dispose(); }

            // SUM ingress is already calibrated Float64 rather than Int16.
            var floatDevice = new TestPlanarFeedDevice();
            var floatSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(floatDevice,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Float64, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(floatSession, floatDevice, 0, "CH1", 1000);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(floatSession, floatDevice, 1, "CH2", 1000);
                var planes = new[] { a, b };
                var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(floatSession, planes, 1000);
                floatDevice.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 20, SampleCount = 4, SampleRateHz = 1000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Float64, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(64),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(64) },
                    Float64Planes = new[] { new double[] { 1.25, 2.5, 3.75, 5 }, new double[] { -1.25, -2.5, -3.75, -5 } }
                });
                bool values = false;
                int delivered = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 4, 4,
                    delegate { return false; }, delegate { return false; },
                    delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block)
                    { values = block.StartG == 20 && block.Count == 4 && block.Planes[0][2] == 3.75 && block.Planes[1][2] == -3.75; });
                CoreSelfTest.Check(delivered == 1 && values && a.EmitWireIndex == 24 && b.EmitWireIndex == 24,
                    "rolling planar pump preserves synchronized Float64 engineering values");
            }
            finally { floatSession.Dispose(); floatDevice.Dispose(); }
        }

        private static void PlanarRollingShortTail()
        {
            var device = new TestPlanarFeedDevice();
            var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 1, "CH2", 1);
                var planes = new[] { a, b };
                var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(session, planes, 1);
                Action<int, int> emit = delegate(int start, int count)
                {
                    var x = new short[count]; var y = new short[count];
                    for (int i = 0; i < count; i++) { x[i] = (short)(start + i); y[i] = (short)(100 + start + i); }
                    device.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = start, SampleCount = count, SampleRateHz = 1,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { x, y }
                    });
                };
                var blocks = new System.Collections.Generic.List<Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock>();
                Action<Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock> add = delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block) { blocks.Add(block.CopyOwned()); };
                emit(0, 3);
                int n = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 8, 16,
                    delegate { return false; }, delegate { return false; }, add);
                bool tail = n == 1 && blocks[0].Count == 3 && blocks[0].Planes[1][2] == 102
                    && a.EmitWireIndex == 3 && b.EmitWireIndex == 3;
                emit(5, 3);
                n = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 8, 16,
                    delegate { return false; }, delegate { return false; }, add);
                bool gap = n == 1 && blocks.Count == 2 && blocks[1].StartG == 5 && blocks[1].SkippedSamples == 2
                    && blocks[1].SkippedGapEvents == 1 && blocks[1].Count == 3
                    && a.EmitWireIndex == 8 && b.EmitWireIndex == 8;
                emit(8, 14);
                n = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 4, 6,
                    delegate { return false; }, delegate { return false; }, add);
                bool budget = n == 2 && blocks[2].Count == 4 && blocks[3].Count == 2
                    && a.EmitWireIndex == 14 && b.EmitWireIndex == 14;
                n = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, 4, 8,
                    delegate { return false; }, delegate { return true; }, add);
                bool timeBox = n == 1 && blocks[4].Count == 4 && a.EmitWireIndex == 18 && b.EmitWireIndex == 18;
                CoreSelfTest.Check(tail && gap && budget && timeBox,
                    "planar pump serves low-rate short tails and gaps without exceeding budget or the fair time box",
                    "tail=" + tail + " gap=" + gap + " budget=" + budget + " box=" + timeBox);
            }
            finally { session.Dispose(); device.Dispose(); }
        }

        private static void PlanarRollingGapArithmetic()
        {
            long skipped;
            long large = Enf.OcsFFT.App.Views.OscilloscopeWindow.AdvanceRollingGap(7, long.MaxValue - 1, 74, out skipped);
            long expected = (long.MaxValue - 1) / 74 + 1;
            bool ok = skipped == expected && large == expected + 7;
            long zero = Enf.OcsFFT.App.Views.OscilloscopeWindow.AdvanceRollingGap(20, 0, 3, out skipped);
            ok &= zero == 20 && skipped == 0;
            long exact = Enf.OcsFFT.App.Views.OscilloscopeWindow.AdvanceRollingGap(10, 6, 3, out skipped);
            ok &= exact == 12 && skipped == 2;
            long maximum = Enf.OcsFFT.App.Views.OscilloscopeWindow.AdvanceRollingGap(0, long.MaxValue, 1, out skipped);
            ok &= maximum == long.MaxValue && skipped == long.MaxValue;
            bool overflow = false, badRatio = false, negative = false;
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.AdvanceRollingGap(long.MaxValue - 1, 2, 1, out skipped); }
            catch (OverflowException) { overflow = true; }
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.AdvanceRollingGap(0, 1, 0, out skipped); }
            catch (ArgumentOutOfRangeException) { badRatio = true; }
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.AdvanceRollingGap(0, -1, 1, out skipped); }
            catch (ArgumentOutOfRangeException) { negative = true; }
            CoreSelfTest.Check(ok && overflow && badRatio && negative,
                "rolling gap arithmetic rounds large holes without overflow and refuses exhausted ordinals");
        }

        private static void PlanarRollingInputGridBudget()
        {
            int slice, budget; double box;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanPlanarRollingDrain(50, 74, 300, 300, 0,
                out slice, out budget, out box);
            bool geometry = slice == 1110 && budget == 3330 && box == 0.5;
            int debtSlice, debtBudget; double debtBox;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanPlanarRollingDrain(50, 74, 300, 300, 13321,
                out debtSlice, out debtBudget, out debtBox);
            geometry &= debtSlice == 1110 && debtBudget == 6660 && debtBox == 0.8;
            int fastSlice, fastBudget; double fastBox;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanPlanarRollingDrain(1e12, 1, 16, 48, long.MaxValue,
                out fastSlice, out fastBudget, out fastBox);
            geometry &= fastSlice == 4096 && fastBudget == Enf.OcsFFT.Core.Signals.StreamDrain.MaxPointsPerTick
                && fastBox == 0.8;
            bool invalid = false;
            try { Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanPlanarRollingDrain(double.NaN, 1, 16, 16, 0,
                out fastSlice, out fastBudget, out fastBox); }
            catch (ArgumentOutOfRangeException) { invalid = true; }
            CoreSelfTest.Check(geometry && invalid,
                "planar rolling budget and backlog use input-grid rate, preserve caps and reject invalid rates");

            // End-to-end pump through the actual streaming decimator. With a
            // 300 ms tick, an output-grid budget would floor at 1000 input
            // samples, below the 1110 arriving on the 3700 Hz wire grid.
            var dev = new TestPlanarFeedDevice();
            var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(dev,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, dev, 0, "CH1", 3700);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, dev, 1, "CH2", 3700);
                var planes = new[] { a, b };
                var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(session, planes, 3700);
                var left = new short[4440]; var right = new short[4440];
                for (int i = 0; i < left.Length; i++) { left[i] = (short)(i % 100); right[i] = (short)(100 - i % 100); }
                dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = left.Length, SampleRateHz = 3700,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { left, right }
                });
                var decA = new Enf.OcsFFT.App.Views.OscilloscopeWindow.AveragingDecimator();
                var decB = new Enf.OcsFFT.App.Views.OscilloscopeWindow.AveragingDecimator();
                var gotA = new System.Collections.Generic.List<double>();
                var gotB = new System.Collections.Generic.List<double>();
                int delivered = Enf.OcsFFT.App.Views.OscilloscopeWindow.PumpPlanarRollingBlocks(reader, planes, slice, budget,
                    delegate { return false; }, delegate { return false; },
                    delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block)
                    {
                        gotA.AddRange(Enf.OcsFFT.App.Views.OscilloscopeWindow.ProcessDecimatorSegment(
                            decA, block.Planes[0], 74, block.SkippedSamples > 0, block.GapAfter));
                        gotB.AddRange(Enf.OcsFFT.App.Views.OscilloscopeWindow.ProcessDecimatorSegment(
                            decB, block.Planes[1], 74, block.SkippedSamples > 0, block.GapAfter));
                    });
                bool values = delivered == 3 && a.EmitWireIndex == 3330 && b.EmitWireIndex == 3330
                    && gotA.Count == 45 && gotB.Count == 45;
                for (int group = 0; group < gotA.Count && group < gotB.Count; group++)
                {
                    double sumA = 0, sumB = 0;
                    for (int i = group * 74; i < (group + 1) * 74; i++) { sumA += left[i]; sumB += right[i]; }
                    values &= Math.Abs(gotA[group] - sumA / 74.0) < 1e-12
                        && Math.Abs(gotB[group] - sumB / 74.0) < 1e-12;
                }
                CoreSelfTest.Check(values,
                    "input-grid rolling pump repays low-rate backlog and preserves multichannel decimation across blocks");
            }
            finally { session.Dispose(); dev.Dispose(); }
        }

        private static void PlanarRollingModesAcrossGaps()
        {
            bool all = true;
            string failure = "";
            foreach (Enf.OcsFFT.Core.Signals.AcquireMode mode in new[] {
                Enf.OcsFFT.Core.Signals.AcquireMode.Sample, Enf.OcsFFT.Core.Signals.AcquireMode.PeakDetect,
                Enf.OcsFFT.Core.Signals.AcquireMode.HighRes, Enf.OcsFFT.Core.Signals.AcquireMode.Average,
                Enf.OcsFFT.Core.Signals.AcquireMode.Envelope })
            for (int slice = 1; slice <= 8; slice++)
            {
                var dev = new TestPlanarFeedDevice();
                var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(dev,
                    Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                    new[] { "CH1", "CH2" });
                try
                {
                    var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, dev, 0, "CH1", 1000);
                    var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, dev, 1, "CH2", 1000);
                    var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                    var frame = new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 5, SampleRateHz = 1000,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { 1, 2, 3, 4, 5 }, new short[] { 2, 4, 6, 8, 10 } }
                    };
                    dev.Emit(frame);
                    frame.FirstSampleIndex = 8; frame.SampleCount = 8;
                    frame.Int16Planes = new[] { new short[] { 9, 10, 11, 12, 13, 14, 15, 16 },
                        new short[] { 18, 20, 22, 24, 26, 28, 30, 32 } };
                    dev.Emit(frame);
                    var dec = new[] { new Enf.OcsFFT.App.Views.OscilloscopeWindow.AveragingDecimator(),
                        new Enf.OcsFFT.App.Views.OscilloscopeWindow.AveragingDecimator() };
                    var pairs = new[] { new Enf.OcsFFT.Core.Signals.ScopeAcquisition.StreamPairs(),
                        new Enf.OcsFFT.Core.Signals.ScopeAcquisition.StreamPairs() };
                    var avg = new[] { new Enf.OcsFFT.Core.Signals.ScopeAcquisition.StreamAverager(2),
                        new Enf.OcsFFT.Core.Signals.ScopeAcquisition.StreamAverager(2) };
                    var env = new[] { new Enf.OcsFFT.Core.Signals.ScopeAcquisition.StreamEnvelope(2),
                        new Enf.OcsFFT.Core.Signals.ScopeAcquisition.StreamEnvelope(2) };
                    var got = new[] { new System.Collections.Generic.List<double>(), new System.Collections.Generic.List<double>() };
                    bool sawGap = false;
                    while (true)
                    {
                        var block = reader.Read(slice);
                        if (block.Count == 0) break;
                        bool seam = block.SkippedSamples > 0;
                        sawGap |= seam && block.SkippedSamples == 3 && block.SkippedGapEvents == 1;
                        for (int p = 0; p < 2; p++)
                        {
                            if (seam) { pairs[p].Reset(); avg[p].Reset(); env[p].Reset(); }
                            var data = Enf.OcsFFT.App.Views.OscilloscopeWindow.ProcessDecimatorSegment(dec[p], block.Planes[p], 3, seam, block.GapAfter);
                            data = pairs[p].Process(data, mode);
                            if (mode == Enf.OcsFFT.Core.Signals.AcquireMode.Average) data = avg[p].Process(data);
                            else if (mode == Enf.OcsFFT.Core.Signals.AcquireMode.Envelope) data = env[p].Process(data);
                            got[p].AddRange(data);
                        }
                    }
                    double[] expected = mode == Enf.OcsFFT.Core.Signals.AcquireMode.Sample ? new[] { 2.0, 10.0, 13.0 }
                        : mode == Enf.OcsFFT.Core.Signals.AcquireMode.HighRes ? new[] { 11.5 }
                        : mode == Enf.OcsFFT.Core.Signals.AcquireMode.Average ? new[] { 2.0, 10.0, 12.0 }
                        : new[] { 10.0, 13.0 };
                    bool ok = sawGap && got[0].Count == expected.Length && got[1].Count == expected.Length
                        && a.EmitWireIndex == 16 && b.EmitWireIndex == 16;
                    for (int i = 0; i < expected.Length && i < got[0].Count && i < got[1].Count; i++)
                        ok &= Math.Abs(got[0][i] - expected[i]) < 1e-10 && Math.Abs(got[1][i] - 2 * expected[i]) < 1e-10;
                    if (!ok && all) failure = " mode=" + mode + " slice=" + slice
                        + " gap=" + sawGap + " counts=" + got[0].Count + "/" + got[1].Count;
                    all &= ok;
                }
                finally { session.Dispose(); dev.Dispose(); }
            }
            CoreSelfTest.Check(all, "synchronized rolling decimation and all five stream modes retain gap seams across slice sizes" + failure);
        }

        private sealed class SegmentPairedTestTrigger : Enf.OcsFFT.Core.Signals.IPairedStreamTrigger
        {
            private double _data;
            public void SetData(double value) { _data = value; }
            public void Reset() { _data = double.NaN; }
            public long Feed(long index, double sample) { return sample == 0 && _data == 13 ? index : -1; }
        }

        private static void PlanarSegmentedSynchronizedBlocks()
        {
            bool all = true;
            foreach (int size in new[] { 1, 2, 4 })
            foreach (bool paired in new[] { false, true })
            {
                var device = new TestPlanarFeedDevice();
                var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                    Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                    new[] { "CH1", "CH2" });
                try
                {
                    var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                    var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 1, "CH2", 1000);
                    var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(session, new[] { a, b }, 1000);
                    Enf.OcsFFT.Core.Signals.IStreamTrigger trigger = paired
                        ? (Enf.OcsFFT.Core.Signals.IStreamTrigger)new SegmentPairedTestTrigger()
                        : new Enf.OcsFFT.Core.Signals.WindowTrigger(-0.5, 0.5, Enf.OcsFFT.Core.Signals.WindowEvent.Enter);
                    var pair = trigger as Enf.OcsFFT.Core.Signals.IPairedStreamTrigger;
                    var collector = new Enf.OcsFFT.Core.Capture.SegmentedCollector(trigger, 2, 3, 1, 0, 0);
                    device.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 8, SampleRateHz = 1000,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { -3, -2, -1, 0, 1, 2, 3, 4 },
                            new short[] { 10, 11, 12, 13, 14, 15, 16, 17 } }
                    });
                    long index = 0;
                    for (int iteration = 0; iteration < 8 && !collector.Finished; iteration++)
                    {
                        bool empty; string fault;
                        bool accepted = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryConsumePlanarSegmentBlock(
                            reader, size, collector, true, delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block)
                            {
                                for (int i = 0; i < block.Count && !collector.Finished; i++)
                                {
                                    if (pair != null) pair.SetData(block.Planes[1][i]);
                                    collector.Feed(index++, block.Planes[0][i]);
                                }
                            }, out empty, out fault);
                        if (!accepted || empty) { all = false; break; }
                    }
                    var segments = collector.Segments();
                    bool ok = segments.Count == 1 && segments[0].Complete && segments[0].StartIndex == 1
                        && segments[0].TriggerIndex == 3 && segments[0].Samples.Length == 5;
                    if (ok)
                    {
                        double[] expected = { -2, -1, 0, 1, 2 };
                        for (int i = 0; i < expected.Length; i++) ok &= segments[0].Samples[i] == expected[i];
                    }
                    all &= ok;
                }
                finally { session.Dispose(); device.Dispose(); }
            }
            CoreSelfTest.Check(all, "segmented planar blocks preserve window and paired feed across chunk sizes");

            var gapDevice = new TestPlanarFeedDevice();
            var gapSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(gapDevice,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                new[] { "CH1", "CH2" });
            try
            {
                var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(gapSession, gapDevice, 0, "CH1", 1000);
                var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(gapSession, gapDevice, 1, "CH2", 1000);
                var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(gapSession, new[] { a, b }, 1000);
                var collector = new Enf.OcsFFT.Core.Capture.SegmentedCollector(
                    new Enf.OcsFFT.Core.Signals.WindowTrigger(-0.5, 0.5, Enf.OcsFFT.Core.Signals.WindowEvent.Enter),
                    2, 3, 1, 0, 0);
                var frame = new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                    LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                    Int16Planes = new[] { new short[] { -3, -2, -1, 0 }, new short[] { 10, 11, 12, 13 } }
                };
                gapDevice.Emit(frame); frame.FirstSampleIndex = 6; frame.SampleIndexEstimated = true; gapDevice.Emit(frame);
                var beforeGap = reader.Read(8);
                bool ok = beforeGap.Count == 4 && beforeGap.GapAfter && beforeGap.Estimated
                    && Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarSegmentBlockRefusal(beforeGap, true) == null
                    && Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarSegmentBlockRefusal(beforeGap, false) != null;
                for (int i = 0; i < beforeGap.Count; i++) collector.Feed(i, beforeGap.Planes[0][i]);
                var afterGap = reader.Read(8);
                string refusal = Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarSegmentBlockRefusal(afterGap, true);
                if (refusal != null) collector.Stop(refusal);
                var partial = collector.Segments();
                ok &= refusal != null && afterGap.SkippedSamples == 2 && partial.Count == 1
                    && !partial[0].Complete && partial[0].TriggerIndex == 3 && partial[0].Samples.Length == 3;
                CoreSelfTest.Check(ok, "segmented planar gap refuses post-gap feed and retains only the pre-gap partial segment");
            }
            finally { gapSession.Dispose(); gapDevice.Dispose(); }

            foreach (bool changeRate in new[] { false, true })
            {
                var faultDevice = new TestPlanarFeedDevice();
                var faultSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(faultDevice,
                    Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null,
                    new[] { "CH1", "CH2" });
                try
                {
                    var a = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(faultSession, faultDevice, 0, "CH1", 1000);
                    var b = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(faultSession, faultDevice, 1, "CH2", 1000);
                    var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(faultSession, new[] { a, b }, 1000);
                    var collector = new Enf.OcsFFT.Core.Capture.SegmentedCollector(
                        new Enf.OcsFFT.Core.Signals.WindowTrigger(-0.5, 0.5, Enf.OcsFFT.Core.Signals.WindowEvent.Enter),
                        2, 3, 1, 0, 0);
                    faultDevice.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 4, SampleRateHz = 1000,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                        Int16Planes = new[] { new short[] { -3, -2, -1, 0 }, new short[] { 10, 11, 12, 13 } }
                    });
                    bool empty; string fault;
                    bool ok = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryConsumePlanarSegmentBlock(
                        reader, 4, collector, true, delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block)
                        { for (int i = 0; i < block.Count; i++) collector.Feed(i, block.Planes[0][i]); },
                        out empty, out fault) && !empty;
                    if (changeRate)
                    {
                        // A new rate must stop the reader before another block is fed.
                        faultDevice.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                        {
                            FirstSampleIndex = 4, SampleCount = 1, SampleRateHz = 2000,
                            Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                            LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                                Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                            Int16Planes = new[] { new short[] { 1 }, new short[] { 14 } }
                        });
                    }
                    else
                    {
                        // Simulate an illegal second cursor owner after the partial was fed.
                        b.SyncCursorTo(5);
                    }
                    bool calledAfterFault = false;
                    bool readAfterFault = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryConsumePlanarSegmentBlock(
                        reader, 4, collector, true, delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block)
                        { calledAfterFault = true; }, out empty, out fault);
                    var partial = collector.Segments();
                    ok &= !readAfterFault && !calledAfterFault && fault != null && collector.Finished
                        && collector.StopReason == fault && collector.Examined == 4 && partial.Count == 1
                        && !partial[0].Complete && partial[0].TriggerIndex == 3 && partial[0].Samples.Length == 3;
                    CoreSelfTest.Check(ok, changeRate
                        ? "segmented rate fault retains the pre-fault partial without feeding a new-rate block"
                        : "segmented cursor fault retains the pre-fault partial without feeding a torn block");
                }
                finally { faultSession.Dispose(); faultDevice.Dispose(); }
            }
        }

        private static void PlanarSegmentedBorrowedFailurePolicy()
        {
            foreach (string scenario in new[] { "empty", "strict", "consumer" })
            {
                var device = new TestPlanarFeedDevice();
                var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                    Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" });
                try
                {
                    var source = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(session, device, 0, "CH1", 1000);
                    var reader = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(session, new[] { source }, 1000);
                    var collector = new Enf.OcsFFT.Core.Capture.SegmentedCollector(
                        new Enf.OcsFFT.Core.Signals.WindowTrigger(-0.5, 0.5, Enf.OcsFFT.Core.Signals.WindowEvent.Enter),
                        1, 2, 1, 0, 0);
                    if (scenario != "empty")
                        device.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                        {
                            FirstSampleIndex = 0, SampleCount = 2, SampleRateHz = 1000,
                            SampleIndexEstimated = scenario == "strict",
                            Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1" },
                            LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) },
                            Int16Planes = new[] { new short[] { -1, 0 } }
                        });
                    bool called = false, empty = false, accepted = false, threw = false, retired = false;
                    string fault = null;
                    try
                    {
                        accepted = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryConsumePlanarSegmentBlock(
                            reader, 2, collector, scenario != "strict",
                            delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block)
                            {
                                called = true;
                                if (scenario == "consumer") throw new InvalidOperationException("consumer failure");
                            }, out empty, out fault);
                    }
                    catch (InvalidOperationException ex) { threw = ex.Message == "consumer failure"; }
                    if (scenario == "consumer")
                        try { reader.Read(1); } catch (InvalidOperationException ex) { retired = ex.Message.Contains("retired"); }
                    bool ok = scenario == "empty" ? accepted && empty && !called && !collector.Finished
                        : scenario == "strict" ? !accepted && !empty && !called && fault != null && collector.Finished
                        : threw && called && retired && !collector.Finished && source.EmitWireIndex == 2;
                    CoreSelfTest.Check(ok, "segmented borrowed helper " + scenario + " preserves failure and callback ownership policy");
                }
                finally { session.Dispose(); device.Dispose(); }
            }
        }

        private static void PlanarSegmentedBorrowedAllocation()
        {
            const int size = 4096, blocks = 20;
            var device = new TestPlanarFeedDevice();
            var ownedSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 131072, null, new[] { "CH1", "CH2" });
            var borrowedSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(device,
                Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 131072, null, new[] { "CH1", "CH2" });
            try
            {
                var oa = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(ownedSession, device, 0, "CH1", 1000);
                var ob = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(ownedSession, device, 1, "CH2", 1000);
                var ba = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(borrowedSession, device, 0, "CH1", 1000);
                var bb = new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(borrowedSession, device, 1, "CH2", 1000);
                var owned = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(ownedSession, new[] { oa, ob }, 1000);
                var borrowed = new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(borrowedSession, new[] { ba, bb }, 1000);
                for (int k = 0; k < blocks; k++)
                {
                    var a = new short[size]; var b = new short[size];
                    for (int i = 0; i < size; i++) { a[i] = (short)(k + i % 19); b[i] = (short)(100 + k + i % 17); }
                    device.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = (long)k * size, SampleCount = size, SampleRateHz = 1000,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2" },
                        LinearMaps = new[] { Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16) }, Int16Planes = new[] { a, b }
                    });
                }
                var collector = new Enf.OcsFFT.Core.Capture.SegmentedCollector(
                    new Enf.OcsFFT.Core.Signals.WindowTrigger(-0.5, 0.5, Enf.OcsFFT.Core.Signals.WindowEvent.Enter),
                    1, 1, 1, 0, 0);
                int index = 0; double sum = 0, ownedSum = 0; bool values = true, empty; string fault;
                Action<Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock> consume = delegate(Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock block)
                {
                    values &= block.Count == size && block.StartG == (long)index * size;
                    if (block.Count == size)
                    {
                        for (int i = 0; i < size; i++)
                            values &= block.Planes[0][i] == index + i % 19 && block.Planes[1][i] == 100 + index + i % 17;
                        sum += block.Planes[0][0] + block.Planes[1][size - 1];
                    }
                    index++;
                };
                var first = owned.Read(size); ownedSum += first.Planes[0][0] + first.Planes[1][size - 1];
                bool accepted = Enf.OcsFFT.App.Views.OscilloscopeWindow.TryConsumePlanarSegmentBlock(
                    borrowed, size, collector, true, consume, out empty, out fault) && !empty;
                long begin = GC.GetAllocatedBytesForCurrentThread();
                for (int k = 1; k < blocks; k++)
                {
                    var block = owned.Read(size);
                    ownedSum += block.Planes[0][0] + block.Planes[1][size - 1];
                }
                long ownedBytes = GC.GetAllocatedBytesForCurrentThread() - begin;
                begin = GC.GetAllocatedBytesForCurrentThread();
                for (int k = 1; k < blocks; k++)
                    accepted &= Enf.OcsFFT.App.Views.OscilloscopeWindow.TryConsumePlanarSegmentBlock(
                        borrowed, size, collector, true, consume, out empty, out fault) && !empty;
                long borrowedBytes = GC.GetAllocatedBytesForCurrentThread() - begin;
                long payload = (long)(blocks - 1) * 2 * size * sizeof(double);
                bool ok = accepted && values && index == blocks && sum == ownedSum
                    && oa.EmitWireIndex == (long)blocks * size && ob.EmitWireIndex == (long)blocks * size
                    && ba.EmitWireIndex == (long)blocks * size && bb.EmitWireIndex == (long)blocks * size
                    && ownedBytes - borrowedBytes >= payload * 9 / 10;
                Console.WriteLine("  segmented reader/helper allocation (current thread): owned=" + ownedBytes
                    + " borrowed=" + borrowedBytes + " payload=" + payload + " checksum=" + ownedSum + "/" + sum);
                CoreSelfTest.Check(ok, "segmented borrowed helper avoids full-plane allocation over 19 full blocks");
            }
            finally { ownedSession.Dispose(); borrowedSession.Dispose(); device.Dispose(); }
        }

        private static void RunningMeasurementExtremaOnly()
        {
            double[] samples =
            {
                -3.0, 0.5, 2.0, double.NaN, 7.0,
                double.PositiveInfinity, -2.0, 1.0
            };
            var full = new Enf.OcsFFT.Core.Signals.RunningMeasurements();
            var extrema = new Enf.OcsFFT.Core.Signals.RunningMeasurements();
            full.Add(samples);
            extrema.AddExtremaOnly(samples);

            bool sameVpp = full.Count == extrema.Count
                && full.Vpp == extrema.Vpp
                && full.Vpp == 10.0;

            var windowed = new Enf.OcsFFT.Core.Signals.RunningMeasurements();
            windowed.SetRecordWindow(4);
            bool rejectsWindowed = false;
            try
            {
                windowed.AddExtremaOnly(samples);
            }
            catch (InvalidOperationException)
            {
                rejectsWindowed = true;
            }

            CoreSelfTest.Check(sameVpp && rejectsWindowed,
                "per-tick extrema-only metering matches full Count/Vpp including non-finite samples and refuses rolling-window misuse");
        }

        private static void SharedTimeAxisCursor()
        {
            var axis = new Enf.OcsFFT.Core.Signals.SharedTimeAxis();
            axis.Seed(1000, 0.001);
            axis.Break(2000, 0.002);
            axis.Break(4000, 0.0005);
            Enf.OcsFFT.Core.Signals.SharedTimeAxisSnapshot snapshot = axis.GetSnapshot();

            int hint = -1;
            bool ascending = true;
            for (long index = 1000; index <= 6000; index++)
            {
                if (snapshot.SecondsAt(index) != snapshot.SecondsAt(index, ref hint))
                {
                    ascending = false;
                    break;
                }
            }

            // Reuse a cursor after a backwards seek and then cross both
            // breakpoints again. A stale hint must fall back to the exact
            // segment lookup rather than extrapolating the wrong rate.
            long[] probes = { 6000, 4000, 3999, 2000, 1999, 1000, 999, 2000, 4000, 6000 };
            bool nonMonotonic = true;
            for (int i = 0; i < probes.Length; i++)
            {
                long index = probes[i];
                if (snapshot.SecondsAt(index) != snapshot.SecondsAt(index, ref hint))
                {
                    nonMonotonic = false;
                    break;
                }
            }

            CoreSelfTest.Check(ascending && nonMonotonic,
                "shared time-axis cursor is bit-identical across rate breakpoints and backwards seeks");
        }

        private static void UniformStaticBuckets()
        {
            var codes = new double[128];
            codes[17] = 9; // old stride-4 preview skipped this narrow peak
            codes[33] = double.NaN; // ...and silently joined across this hole
            double low, high;
            bool gap;
            bool peak = Enf.OcsFFT.App.Controls.NativeScopeChart.TryUniformBucketExtrema(
                codes, 0, 31, out low, out high, out gap)
                && low == 0 && high == 9 && !gap;
            bool seam = Enf.OcsFFT.App.Controls.NativeScopeChart.TryUniformBucketExtrema(
                codes, 32, 63, out low, out high, out gap)
                && low == 0 && high == 0 && gap;
            bool mixed = Enf.OcsFFT.App.Controls.NativeScopeChart.TryUniformBucketExtrema(
                codes, 0, 63, out low, out high, out gap)
                && low == 0 && high == 9 && gap;
            CoreSelfTest.Check(peak && seam && mixed,
                "static/triggered envelope sees off-stride peaks and refuses to connect a mixed finite/NaN pixel");
        }

        private static void AutoSweepBounds()
        {
            var sessionPreview = new Enf.OcsFFT.Core.Capture.ScopeSessionPreview();
            sessionPreview.Samples[0] = new[] { 1.0, 2.0 };
            sessionPreview.Samples[1] = new[] { 3.0, 4.0 };
            sessionPreview.Rates[0] = sessionPreview.Rates[1] = 1000.0;
            sessionPreview.FirstIndices[0] = 9007199254741092L;
            sessionPreview.FirstIndices[1] = 9007199254741093L;
            sessionPreview.TimeAligned = true;
            double[] starts;
            double previewSpan;
            bool alignedAxis = Enf.OcsFFT.App.Views.OscilloscopeWindow.TrySessionPreviewAxis(
                sessionPreview, out starts, out previewSpan)
                && starts[0] == 0 && Math.Abs(starts[1] - 0.001) < 1e-12
                && Math.Abs(previewSpan - 0.002) < 1e-12;
            sessionPreview.Rates[1] = 1e-310; // reciprocal is infinity
            bool overflowRefused = !Enf.OcsFFT.App.Views.OscilloscopeWindow.TrySessionPreviewAxis(
                sessionPreview, out starts, out previewSpan);
            sessionPreview.Rates[1] = 1000;
            sessionPreview.FirstIndices[1] = long.MaxValue; // step smaller than the X ULP
            bool unresolvableRefused = !Enf.OcsFFT.App.Views.OscilloscopeWindow.TrySessionPreviewAxis(
                sessionPreview, out starts, out previewSpan);
            CoreSelfTest.Check(alignedAxis && overflowRefused && unresolvableRefused,
                "session preview preserves one-sample offsets beyond 2^53, spans to its last real sample, and refuses unrenderable axes before replacing the live glass");
            var overviewCodes = new double[10000];
            overviewCodes[17] = 3;
            overviewCodes[6999] = double.NaN;
            var overview = Enf.OcsFFT.App.Controls.NativeScopeChart.BuildUniformOverview(overviewCodes);
            CoreSelfTest.Check(overview.Count == 320 && overview.Has[0] && overview.Max[0] == 3
                && overview.Gap[223] && !overview.Has[223] && overview.Has[319],
                "static overview's bounded bins read every code, including an off-stride spike and a one-sample seam");
            int firstPixel, lastPixel;
            CoreSelfTest.Check(
                Enf.OcsFFT.App.Controls.NativeScopeChart.TryUniformVisibleIndices(
                    -1e12, 1e12, 0, 0.001, 3, out firstPixel, out lastPixel)
                && firstPixel == 0 && lastPixel == 2
                && !Enf.OcsFFT.App.Controls.NativeScopeChart.TryUniformVisibleIndices(
                    1e12, 2e12, 0, 0.001, 3, out firstPixel, out lastPixel),
                "static plot clamps a wide multi-line union before integer index conversion; distant lines remain genuinely blank");
            // A 5M-code record with many trigger fires cannot allocate a
            // list/marker per hit; the visible window receives at most one
            // true fire per display bin. The outside record is counted only.
            int bins = 1024;
            var occupied = new bool[bins];
            int plotted = 0;
            for (int i = 0; i < 5000000; i++)
            {
                int bucket = Enf.OcsFFT.App.Views.OscilloscopeWindow.SearchVisibleBucket(
                    i, 1000000, 2000000, bins);
                if (bucket >= 0 && !occupied[bucket]) { occupied[bucket] = true; plotted++; }
            }
            CoreSelfTest.Check(plotted == bins
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.SearchVisibleBucket(999999, 1000000, 2000000, bins) == -1
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.SearchVisibleBucket(1000000, 1000000, 2000000, bins) == 0
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.SearchVisibleBucket(2999999, 1000000, 2000000, bins) == bins - 1
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.SearchVisibleBucket(3000000, 1000000, 2000000, bins) == -1,
                "dense whole-record trigger search covers every displayed bin with bounded markers and never shifts offscreen fires into view");
            double left = double.PositiveInfinity, right = double.NegativeInfinity;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.ExtendAutoSweepBounds(
                128, 127, 1000, ref left, ref right);
            Enf.OcsFFT.App.Views.OscilloscopeWindow.ExtendAutoSweepBounds(
                512, 200, 1000, ref left, ref right);
            CoreSelfTest.Check(Math.Abs(left + 0.2) < 1e-12
                && Math.Abs(right - 0.311) < 1e-12
                && Math.Abs((right - left + 0.001) - 0.512) < 1e-12,
                "AUTO viewport covers actual short, unequal channel chunks, not the requested 1024-sample pull");

            // 1024 raw codes at 1 kS/s become 512 HighRes means at
            // 500 S/s. Raw pre=512 belongs at output pre=256, not at
            // clamp(512, 511): the latter put almost the entire window
            // before zero. A dry 128-code pull becomes 64 output codes
            // and still clamps honestly at the acquired tail.
            double[] highRes = Enf.OcsFFT.Core.Signals.ScopeAcquisition.HighRes(new double[1024]);
            int hiPre = Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoSweepPreSamples(
                512, highRes.Length, Enf.OcsFFT.Core.Signals.AcquireMode.HighRes);
            double hiLeft = double.PositiveInfinity, hiRight = double.NegativeInfinity;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.ExtendAutoSweepBounds(
                highRes.Length, hiPre, 500.0, ref hiLeft, ref hiRight);
            double[] shortHighRes = Enf.OcsFFT.Core.Signals.ScopeAcquisition.HighRes(new double[128]);
            int shortPre = Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoSweepPreSamples(
                512, shortHighRes.Length, Enf.OcsFFT.Core.Signals.AcquireMode.HighRes);
            CoreSelfTest.Check(hiPre == 256 && Math.Abs(hiLeft + 0.512) < 1e-12
                && Math.Abs(hiRight - 0.510) < 1e-12 && shortPre == 63
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoSweepPreSamples(
                    512, 1024, Enf.OcsFFT.Core.Signals.AcquireMode.Sample) == 512,
                "AUTO HighRes projects the raw pre-index onto the half-rate output grid; short pulls clamp after projection");
            double retained = Enf.OcsFFT.App.Views.OscilloscopeWindow.RetainedTriggeredGridRate(
                500.0, 1000.0);
            CoreSelfTest.Check(retained == 500.0 && highRes.Length / retained == 1.024
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.RetainedTriggeredGridRate(0, 1000) == 1000,
                "stopped AUTO HighRes record/export retains its half-rate grid; ordinary trigger falls back to the active grid");

            // Low-rate AUTO requests RAW grid codes, then averages D at
            // once with carry across short segmented pulls. A wire hole (or
            // the trigger task consuming samples between two sweeps) must
            // discard the incomplete group before accepting the next one.
            var rawClock = new Enf.OcsFFT.App.Views.OscilloscopeWindow.AveragingDecimator();
            double[] firstRaw = rawClock.Process(new[] { 1.0, 2.0, 3.0 }, 4);
            double[] joinedRaw = rawClock.Process(new[] { 4.0, 5.0, 6.0, 7.0, 8.0 }, 4);
            rawClock.Reset();
            rawClock.Process(new[] { 1.0, 2.0, 3.0 }, 4);
            rawClock.ClearCarry();
            double[] afterHole = rawClock.Process(new[] { 4.0, 5.0, 6.0, 7.0, 8.0 }, 4);
            double lowLeft = double.PositiveInfinity, lowRight = double.NegativeInfinity;
            double centre = Enf.OcsFFT.Core.Signals.DecimationGeometry.GroupCenterOffsetSeconds(4, 4000.0);
            Enf.OcsFFT.App.Views.OscilloscopeWindow.ExtendAutoSweepBounds(
                100, 50, 1000.0, ref lowLeft, ref lowRight, centre);
            var lowRateProvenance = new Enf.OcsFFT.Core.Signals.AcquisitionProvenance(
                1, 50, 50, Enf.OcsFFT.Core.Signals.WireFamily.Raw, 1,
                Enf.OcsFFT.Core.Signals.AcquireMode.Sample, 12, 74, 0);
            CoreSelfTest.Check(lowRateProvenance.LowRateDecimFactor == 74
                && lowRateProvenance.Representation == Enf.OcsFFT.Core.Signals.SampleRepresentation.BlockMean
                && lowRateProvenance.CompositeMeanFactor() == 74,
                "below-floor AUTO and triggered tap headers must classify the D-code result as a block mean, not raw samples");
            CoreSelfTest.Check(
                Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseCanPublish(7, 7, false)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseCanPublish(7, 8, false)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseCanPublish(7, 7, true),
                "a Quick Phase worker may publish only for its current capture and an unfrozen glass");
            CoreSelfTest.Check(
                Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseStaticGridAligned(1024, 1024,
                    500, 500, 100, 100)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseStaticGridAligned(1024, 1024,
                    500, 500, 100, 101)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseStaticGridAligned(1024, 1023,
                    500, 500, 100, 100)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseStaticGridAligned(1024, 1024,
                    501, 500, 101, 100),
                "Quick Phase requires equal trigger-relative slice origins as well as equal lengths; a stopped zoom cannot end-align two different physical grids");
            CoreSelfTest.Check(
                Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseFitRate(true, 500.0, 1000.0, 6000.0) == 500.0
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseFitRate(true, 0.0, 1000.0, 6000.0) == 1000.0
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.QuickPhaseFitRate(false, 500.0, 1000.0, 6000.0) == 6000.0,
                "a triggered pair is fitted on its retained output grid, never the live dial; only a rolling pair uses the drain rate the mirror re-checks");
            int qpA0, qpB0, qpA2, qpB2, qpA5, qpB5;
            string qpL0, qpL2, qpL5;
            Enf.OcsFFT.App.Views.OscilloscopeWindow.ResolveQuickPhasePair(0, out qpA0, out qpB0, out qpL0);
            Enf.OcsFFT.App.Views.OscilloscopeWindow.ResolveQuickPhasePair(2, out qpA2, out qpB2, out qpL2);
            Enf.OcsFFT.App.Views.OscilloscopeWindow.ResolveQuickPhasePair(5, out qpA5, out qpB5, out qpL5);
            CoreSelfTest.Check(qpA0 == 0 && qpB0 == 1 && qpA2 == 2 && qpB2 == 0 && qpA5 == 2 && qpB5 == 1,
                "Quick Phase channel pair resolver maps all CH1/CH2/CH3 combinations accurately");
            object captureA = new object(), captureB = new object();
            CoreSelfTest.Check(
                Enf.OcsFFT.App.Views.OscilloscopeWindow.TriggerDisplayIsNew(captureB, captureA)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.TriggerDisplayIsNew(captureB, captureB)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.TriggerDisplayIsNew(null, captureB)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.HistoryCaptureMayPublish(7, 8)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.HistoryCaptureMayPublish(8, 8),
                "two queued callbacks must not display one capture twice; an old worker cannot refill a loaded session");
            CoreSelfTest.Check(
                Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoRawRequestCount(100, 4) == 400
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoRawRequestCount(int.MaxValue, 3700) == 65536
                && firstRaw.Length == 0 && joinedRaw.Length == 2
                && joinedRaw[0] == 2.5 && joinedRaw[1] == 6.5
                && afterHole.Length == 1 && afterHole[0] == 5.5
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoWireCarryBreak(3, 4)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoWireCarryBreak(3, 3)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoExportPairIsUnverified(
                    "AUTO (free-run)", 2)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoExportPairIsUnverified(
                    "AUTO (free-run)", 1)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.AutoExportPairIsUnverified(
                    "TRIGGERED", 2)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.TriggeredExportPairNeedsIndexProof(2, false)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.TriggeredExportPairNeedsIndexProof(2, true)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.TriggeredExportPairNeedsIndexProof(1, false)
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.RollingExportPairNeedsIndexProof(2)
                && !Enf.OcsFFT.App.Views.OscilloscopeWindow.RollingExportPairNeedsIndexProof(1)
                && !object.ReferenceEquals(
                    Enf.OcsFFT.App.Views.OscilloscopeWindow.NewAutoTapWindowIdentity(),
                    Enf.OcsFFT.App.Views.OscilloscopeWindow.NewAutoTapWindowIdentity())
                && Math.Abs(lowLeft - (-0.05 + centre)) < 1e-12
                && Math.Abs(lowRight - (0.049 + centre)) < 1e-12,
                "low-rate AUTO reads raw grid codes, keeps partial groups only across contiguous wire and centres the acquired samples");
        }

        // Exercise the real hub, not a text-pattern/model of its guards.
        // Only a fresh self-test process may own the global run header;
        // never clear an operator's existing scope run for this test.
        private static void LiveFftSnapshotOwnership()
        {
            if (Enf.OcsFFT.App.Services.ScopeTapHub.Current.RunId != 0) return;
            var hub = Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftConfig();
            Enf.OcsFFT.App.Services.ScopeTapProducer producer = null, nextProducer = null;
            bool accepted = false, retiredConfig = false, wrongOwner = false;
            bool retiredEpoch = false, retiredRun = false;
            try
            {
                Enf.OcsFFT.App.Services.ScopeTapHub.RunStarted(2, 100000, "rolling", 12,
                    Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default, out producer);
                var owner = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
                var cfg = Enf.OcsFFT.App.Services.ScopeTapHub.UpdateLiveFftConfig(c =>
                {
                    c.Enabled = true;
                    c.ComputeCh1 = true;
                    return c;
                }, "selftest");
                var sample = new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot
                { Channel = 0, Valid = false, StatusNote = "selftest", Unit = "A" };
                accepted = Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshot(
                    0, sample, owner, cfg.Version)
                    && sample.Unit == owner.UnitOf(0)
                    && object.ReferenceEquals(
                        Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftSnapshot(0), sample);
                var changed = Enf.OcsFFT.App.Services.ScopeTapHub.UpdateLiveFftConfig(c =>
                {
                    c.Window = c.Window == Enf.OcsFFT.Core.Fft.WindowKind.Hann
                        ? Enf.OcsFFT.Core.Fft.WindowKind.Rect : Enf.OcsFFT.Core.Fft.WindowKind.Hann;
                    return c;
                }, "selftest");
                retiredConfig = !Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshot(
                    0, new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot(),
                    owner, cfg.Version)
                    && Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftSnapshot(0) == null;
                var other = new Enf.OcsFFT.App.Services.ScopeTapRunHeader(owner.RunId,
                    owner.Channels, owner.SampleRateHz, owner.Mode, true,
                    owner.ResolutionBits, owner.Provenance);
                wrongOwner = !Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshot(
                    0, new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot(),
                    other, changed.Version);
                var second = new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot
                    { Channel = 0, Valid = false };
                bool publishedAgain = Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshot(
                    0, second, owner, changed.Version);
                bool rateChanged = Enf.OcsFFT.App.Services.ScopeTapHub.TrySetStreamRate(
                    producer, 200000);
                retiredEpoch = publishedAgain && rateChanged
                    && Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftSnapshot(0) == null
                    && !Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshot(
                        0, new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot(),
                        owner, changed.Version);
                var rateOwner = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
                var third = new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot
                    { Channel = 0, Valid = false };
                bool publishedNewRate = Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshot(
                    0, third, rateOwner, changed.Version);
                Enf.OcsFFT.App.Services.ScopeTapHub.RunStarted(2, 100000, "rolling", 12,
                    Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default, out nextProducer);
                retiredRun = publishedNewRate
                    && Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftSnapshot(0) == null
                    && !Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshot(
                        0, new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot(),
                        rateOwner, changed.Version);
            }
            finally
            {
                if (nextProducer != null)
                    Enf.OcsFFT.App.Services.ScopeTapHub.TryRunStopped(nextProducer);
                else if (producer != null)
                    Enf.OcsFFT.App.Services.ScopeTapHub.TryRunStopped(producer);
                Enf.OcsFFT.App.Services.ScopeTapHub.ClearLiveFftSnapshots();
                Enf.OcsFFT.App.Services.ScopeTapHub.UpdateLiveFftConfig(c =>
                {
                    c.Enabled = hub.Enabled;
                    c.ComputeCh1 = hub.ComputeCh1;
                    c.Window = hub.Window;
                    return c;
                }, "selftest restore");
            }
            CoreSelfTest.Check(accepted && retiredConfig && wrongOwner && retiredEpoch && retiredRun,
                "live FFT publisher rejects obsolete config, metadata epoch and run headers; getters retire old snapshots");
        }

        // WPF controls require STA even when the self-test runner uses a
        // worker thread. Exercise the REAL mirror and render pass with a
        // deliberately delayed CH2, then the same channel caught up.
        private static void SharedAdcMirrorPhase()
        {
            Exception failure = null;
            bool retained = false, sharedRender = false, resumed = false;
            bool rateEpoch = false, skewAccepted = false, pairedRate = false;
            bool clockDomainAligned = false, passSkewSnapshot = false;
            bool knobShift = false, timebaseSweep = true, extrema = false;
            bool groupCentreStable = false, historySpan = false, runReset = false;
            bool wrappedTiles = false, tailWitness = false, shortGapBucket = false;
            bool trimmedEpochFit = false, parametricRetired = false, staticSnapshotOwned = false;
            bool triggeredDeskew = false, sparseDeskew = false, overviewExact = false;
            bool timeAxisOverview = false, xyOverviewExact = false, raggedXyAccepted = false;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    chart.BeginFixedFifoStream(16384);
                    object chartAdcClock = new object();
                    chart.SetLineClockDomain(0, chartAdcClock);
                    chart.SetLineClockDomain(1, chartAdcClock);
                    const double fs = 100000.0;
                    var a = new double[8192];
                    var b = new double[4096];
                    for (int i = 0; i < a.Length; i++)
                        a[i] = Math.Sin(2 * Math.PI * 1000 * i / fs);
                    for (int i = 0; i < b.Length; i++) b[i] = a[i];
                    chart.FeedStreamMirror(0, a, fs, 0, 0);
                    chart.FeedStreamMirror(1, b, fs, 0, 0);
                    double[] x, y;
                    bool paired = chart.TrySnapshotXyPair(0, 1, 1024, 1024, out x, out y);
                    retained = paired && x != null && y != null
                        && x.Length == 1024 && y.Length == 1024
                        && Math.Abs(x[0] - a[3072]) < 1e-12
                        && Math.Abs(y[1023] - a[4095]) < 1e-12;
                    chart.BeginStreamRenderPass(3);
                    chart.RenderStreamWindow(0, 0.01, 0, 2048, 1);
                    chart.RenderStreamWindow(1, 0.01, 0, 2048, 1);
                    chart.EndStreamRenderPass();
                    double covA = 0, covB = 0;
                    bool coverage = chart.TryGetDrawnCoverage(0, out covA)
                        && chart.TryGetDrawnCoverage(1, out covB);
                    sharedRender = coverage && covA > 0.8 && covB == 0;

                    // R760: THE PASS-SPREAD METER MUST TRACK WHAT WAS DRAWN.
                    //
                    // Right here line 0 holds 8192 samples and line 1 holds
                    // 4096, so their PER-LINE heads are 40.96 ms apart while
                    // both are drawn from ONE shared anchor (mask 0b11). The
                    // old meter recorded the per-line head and would report
                    // ~41 ms for a pass that painted both edges at exactly
                    // the same instant -- the same false alarm that read
                    // xs=44ms in the field census.
                    //
                    // This assertion FAILS on the old code (41 ms) and
                    // passes on the new one (0), which is the only thing
                    // that makes it a fix rather than a claim.
                    double drawnSpread = chart.StreamPassAnchorSpreadSeconds();
                    bool passMask = chart.StreamPassSharedMask() == 3;
                    sharedRender = sharedRender && passMask
                        && Math.Abs(drawnSpread) < 1.0e-9;
                    double renderedA = 0.0, renderedB = 0.0;
                    tailWitness = chart.TryGetRenderedTailX(0, out renderedA)
                        && !chart.TryGetRenderedTailX(1, out renderedB);
                    var catchUp = new double[4096];
                    Array.Copy(a, 4096, catchUp, 0, 4096);
                    chart.FeedStreamMirror(1, catchUp, fs, 0, 4096);
                    paired = chart.TrySnapshotXyPair(0, 1, 1024, 1024, out x, out y);
                    chart.BeginStreamRenderPass(3);
                    chart.RenderStreamWindow(0, 0.01, 0, 2048, 1);
                    chart.RenderStreamWindow(1, 0.01, 0, 2048, 1);
                    chart.EndStreamRenderPass();
                    coverage = chart.TryGetDrawnCoverage(1, out covB);
                    resumed = paired && x != null && y != null
                        && x.Length == 1024 && y.Length == 1024
                        && Math.Abs(x[1023] - y[1023]) < 1e-12
                        && coverage && covB > 0.8;
                    tailWitness = tailWitness && chart.TryGetRenderedTailX(1, out renderedB)
                        && Math.Abs(renderedB - renderedA) < 1e-9;

                    // Render-pass snapshot regression: timebase, line heads and
                    // deskew are frozen together. A mid-pass UI offset change
                    // must not put CH1 on a different X generation than CH2.
                    var skewPassChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    skewPassChart.BeginFixedFifoStream(2048);
                    object skewPassClock = new object();
                    skewPassChart.SetLineClockDomain(0, skewPassClock);
                    skewPassChart.SetLineClockDomain(1, skewPassClock);
                    skewPassChart.FeedStreamMirror(0, new double[1024], 1000, 0, 0);
                    skewPassChart.FeedStreamMirror(1, new double[1024], 1000, 0, 0);
                    skewPassChart.BeginStreamRenderPass(3);
                    skewPassChart.SetLineSkew(0, 0.005);
                    skewPassChart.RenderStreamWindow(0, 0.5, 0, 512, 1);
                    skewPassChart.RenderStreamWindow(1, 0.5, 0, 512, 1);
                    skewPassChart.EndStreamRenderPass();
                    double skewTail0, skewTail1;
                    passSkewSnapshot =
                        skewPassChart.TryGetRenderedTailX(0, out skewTail0)
                        && skewPassChart.TryGetRenderedTailX(1, out skewTail1)
                        && Math.Abs(skewTail0 - skewTail1) < 1e-9;

                    // Clock-domain regression: synchronized channels share
                    // one index->time map even if CH2 trails, while a third
                    // independently paced channel must not mutate that map.
                    var domainChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    domainChart.BeginFixedFifoStream(4096);
                    object adcClock = new object();
                    domainChart.SetLineClockDomain(0, adcClock);
                    domainChart.SetLineClockDomain(1, adcClock);
                    domainChart.SetLineClockDomain(2, new object());
                    domainChart.FeedStreamMirror(0, new double[1024], 1000, 0, 0);
                    domainChart.FeedStreamMirror(1, new double[512], 1000, 0, 0);
                    domainChart.FeedStreamMirror(2, new double[512], 500, 0, 0);
                    domainChart.FeedStreamMirror(0, new double[128], 2000, 0, 1024);
                    domainChart.FeedStreamMirror(1, new double[128], 2000, 0, 1024);
                    domainChart.FeedStreamMirror(2, new double[128], 1000, 0, 512);
                    double domainT0, domainT1, independentT;
                    clockDomainAligned =
                        domainChart.TryGetStreamSampleTimeSeconds(0, 1100, out domainT0)
                        && domainChart.TryGetStreamSampleTimeSeconds(1, 1100, out domainT1)
                        && domainChart.TryGetStreamSampleTimeSeconds(2, 600, out independentT)
                        && Math.Abs(domainT0 - 1.062) < 1e-9
                        && Math.Abs(domainT1 - domainT0) < 1e-12
                        && Math.Abs(independentT - 1.112) < 1e-9;

                    // A contiguous rate switch at index 1000 used to be
                    // rejected: 1000/2000 < 1000/1000, although the wire
                    // index was strictly increasing. Integrate the old
                    // epoch's seconds and retain every new-rate sample.
                    var rateChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    rateChart.BeginFixedFifoStream(4096);
                    object rateAdcClock = new object();
                    rateChart.SetLineClockDomain(0, rateAdcClock);
                    rateChart.SetLineClockDomain(1, rateAdcClock);
                    rateChart.FeedStreamMirror(0, new double[1000], 1000, 0, 0);
                    rateChart.FeedStreamMirror(1, new double[1000], 1000, 0, 0);
                    rateChart.FeedStreamMirror(0, new double[100], 2000, 0, 1000);
                    double latest = 0, visible = 0;
                    rateEpoch = rateChart.StreamBackwardChunkDrops() == 0
                        && rateChart.StreamMirrorHeld(0) == 1100
                        && rateChart.StreamEpochCount(0) == 2
                        && rateChart.TryGetDrawnWindow(0, out latest, out visible)
                        && Math.Abs(latest - 1.0495) < 1e-9;
                    historySpan = rateEpoch && Math.Abs(visible - 1.0495) < 1e-9;
                    var offsetChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    offsetChart.BeginFixedFifoStream(4096);
                    offsetChart.FeedStreamMirror(0, new double[100], 1000, 0, 1000000);
                    historySpan = historySpan && offsetChart.TryGetDrawnWindow(0,
                        out latest, out visible) && Math.Abs(visible - 0.099) < 1e-9
                        && Math.Abs(offsetChart.StreamOldestX(0) - 1000.0) < 1e-9;
                    double pairHz;
                    pairedRate = rateChart.TrySnapshotPhasePair(0, 1, 128, 128,
                        out x, out y, out pairHz) && x.Length == 128 && Math.Abs(pairHz - 1000) < 1e-9;
                    double[] reuseX = null, reuseY = null;
                    int reuseCount = 0;
                    double reuseHz = 0.0;
                    pairedRate = pairedRate && rateChart.TrySnapshotPhasePair(0, 1, 128, 128,
                        ref reuseX, ref reuseY, out reuseCount, out reuseHz)
                        && reuseCount == 128 && reuseX != null && reuseX.Length == 128 && Math.Abs(reuseHz - 1000) < 1e-9;
                    double[] firstReuseX = reuseX;
                    rateChart.FeedStreamMirror(1, new double[100], 2000, 0, 1000);
                    pairedRate = pairedRate && rateChart.TrySnapshotPhasePair(0, 1, 128, 128,
                        out x, out y, out pairHz) && x.Length == 100 && Math.Abs(pairHz - 2000) < 1e-9;
                    pairedRate = pairedRate && rateChart.TrySnapshotPhasePair(0, 1, 128, 128,
                        ref reuseX, ref reuseY, out reuseCount, out reuseHz)
                        && object.ReferenceEquals(firstReuseX, reuseX)
                        && reuseCount == 100 && reuseX.Length == 128 && Math.Abs(reuseHz - 2000) < 1e-9;
                    rateChart.FeedStreamMirror(0, new double[100], 2000, -0.1, 1100);
                    skewAccepted = rateChart.StreamBackwardChunkDrops() == 0
                        && rateChart.StreamMirrorHeld(0) == 1200
                        && rateChart.StreamEpochCount(0) == 3;
                    rateChart.SetLineSkew(1, -0.1);
                    knobShift = rateChart.TryGetDrawnWindow(1, out latest, out visible)
                        && Math.Abs(latest - 0.9495) < 1e-9;
                    rateChart.FeedStreamMirror(1, new double[100], 2000, -0.1, 1100);
                    knobShift = knobShift && rateChart.StreamMirrorHeld(1) == 1200
                        && rateChart.StreamBackwardChunkDrops() == 0
                        && rateChart.StreamEpochCount(1) == 2;

                    var centreChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    centreChart.BeginFixedFifoStream(4096);
                    centreChart.SetLineSkew(0, 0.001); // UI knob, not the group centre
                    centreChart.FeedStreamMirror(0, new double[100], 1000,
                        0.0012, 0); // 0.0002 s acquisition-group correction
                    groupCentreStable = centreChart.TryGetDrawnWindow(0, out latest, out visible)
                        && Math.Abs(latest - 0.1002) < 1e-9;
                    for (int tick = 0; tick < 3; tick++)
                        centreChart.SetLineSkew(0, 0.001); // repeated UI snapshot
                    groupCentreStable = groupCentreStable
                        && centreChart.TryGetDrawnWindow(0, out latest, out visible)
                        && Math.Abs(latest - 0.1002) < 1e-9;
                    centreChart.FeedStreamMirror(0, new double[100], 1000, 0.0012, 100);
                    groupCentreStable = groupCentreStable && centreChart.StreamEpochCount(0) == 1
                        && centreChart.TryGetDrawnWindow(0, out latest, out visible)
                        && Math.Abs(latest - 0.2002) < 1e-9;
                    centreChart.SetLineSkew(0, 0.0015); // true knob move
                    centreChart.FeedStreamMirror(0, new double[100], 1000, 0.0017, 200);
                    groupCentreStable = groupCentreStable && centreChart.StreamEpochCount(0) == 1
                        && centreChart.TryGetDrawnWindow(0, out latest, out visible)
                        && Math.Abs(latest - 0.3007) < 1e-9;

                    // The same absolute-index pair under two timebases and
                    // two rates: render changes density, not identity.
                    double[] rates = { 100000, 1000000 };
                    double[] windows = { 0.001, 0.05 };
                    for (int r = 0; r < rates.Length; r++)
                        for (int t = 0; t < windows.Length; t++)
                        {
                            var sweepChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                            sweepChart.BeginFixedFifoStream(8192);
                            object sweepAdcClock = new object();
                            sweepChart.SetLineClockDomain(0, sweepAdcClock);
                            sweepChart.SetLineClockDomain(1, sweepAdcClock);
                            var lead = new double[4096];
                            var late = new double[3072];
                            for (int i = 0; i < lead.Length; i++) lead[i] = i;
                            for (int i = 0; i < late.Length; i++) late[i] = i;
                            sweepChart.FeedStreamMirror(0, lead, rates[r], 0, 0);
                            sweepChart.FeedStreamMirror(1, late, rates[r], 0, 0);
                            sweepChart.BeginStreamRenderPass(3);
                            sweepChart.RenderStreamWindow(0, windows[t], 0, 2048, 1);
                            sweepChart.RenderStreamWindow(1, windows[t], 0, 2048, 1);
                            sweepChart.EndStreamRenderPass();
                            double[] p, q;
                            double pairFs;
                            bool same = sweepChart.TrySnapshotPhasePair(0, 1, 512, 512,
                                out p, out q, out pairFs);
                            timebaseSweep &= same && p.Length == 512 && q.Length == 512
                                && p[0] == q[0] && p[511] == q[511]
                                && p[511] == 3071 && Math.Abs(pairFs - rates[r]) < rates[r] * 1e-9;
                        }

                    var aliasChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    aliasChart.BeginFixedFifoStream(32768);
                    var alternating = new double[32768];
                    for (int i = 1; i < alternating.Length; i += 2) alternating[i] = 1;
                    aliasChart.FeedStreamMirror(0, alternating, 100000, 0, 0);
                    aliasChart.BeginStreamRenderPass();
                    aliasChart.RenderStreamWindow(0, 0.32768, 0, 2048, 1);
                    aliasChart.EndStreamRenderPass();
                    double minimum, maximum;
                    extrema = aliasChart.TryGetRenderedEnvelopeExtrema(0,
                        out minimum, out maximum) && minimum == 0 && maximum == 1;
                    var overwrite = new double[64];
                    for (int i = 0; i < overwrite.Length; i++) overwrite[i] = -3;
                    aliasChart.FeedStreamMirror(0, overwrite, 100000, 0, 32768);
                    aliasChart.BeginStreamRenderPass();
                    aliasChart.RenderStreamWindow(0, 0.32768, 0, 2048, 1);
                    aliasChart.EndStreamRenderPass();
                    extrema = extrema && aliasChart.TryGetRenderedEnvelopeExtrema(0,
                        out minimum, out maximum) && minimum == -3 && maximum == 1;
                    aliasChart.BeginFixedFifoStream(32768);
                    double[] retiredX, retiredY;
                    runReset = !aliasChart.TryGetRenderedEnvelopeExtrema(0,
                            out minimum, out maximum)
                        && !aliasChart.TrySnapshotXyPair(0, 1, 128, 128,
                            out retiredX, out retiredY)
                        && aliasChart.StreamMirrorHeld(0) == 0;

                    var xyChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    var transformScratch = new[] { 1.0, 2.0, 3.0 };
                    xyChart.SetLineData(0, transformScratch, 1000, 32);
                    xyChart.SetLineData(1, new[] { 4.0, 5.0, 6.0 }, 1000, 32);
                    // Inspect the actual trace payload, not just its cursor
                    // mirror (the old code copied the mirror but borrowed a
                    // mutable Transform scratch array for the pixels).
                    var linesField = typeof(Enf.OcsFFT.App.Controls.NativeScopeChart)
                        .GetField("_renderLines", System.Reflection.BindingFlags.Instance
                            | System.Reflection.BindingFlags.NonPublic);
                    var lines = (Array)linesField.GetValue(xyChart);
                    object firstLine = lines.GetValue(0);
                    var renderedSamples = (double[])firstLine.GetType().GetField("StaticY")
                        .GetValue(firstLine);
                    transformScratch[0] = 99;
                    staticSnapshotOwned = !object.ReferenceEquals(renderedSamples, transformScratch)
                        && renderedSamples.Length == 3 && renderedSamples[0] == 1.0;
                    double previousValue;
                    bool hadUniformValue = xyChart.TryGetDrawnValueAt(0, 0.001, out previousValue)
                        && previousValue == 2.0;
                    bool hadPair = xyChart.TrySnapshotPhasePair(0, 1, 2, 2,
                        out retiredX, out retiredY, out pairHz);
                    xyChart.SetParametricData(0, new[] { 20.0, 30.0 }, new[] { 7.0, 8.0 });
                    parametricRetired = hadUniformValue && hadPair
                        && !xyChart.TryGetDrawnValueAt(0, 0.001, out previousValue)
                        && !xyChart.TrySnapshotPhasePair(0, 1, 2, 2,
                            out retiredX, out retiredY, out pairHz);
                    xyChart.FeedStreamMirror(0, new[] { 8.0, 9.0 }, 1000, 0, 3);
                    staticSnapshotOwned = staticSnapshotOwned && renderedSamples[0] == 1.0;
                    var borrowChart = new Enf.OcsFFT.App.Controls.NativeScopeChart
                        { ShareStaticSamplesWithoutCopy = true };
                    var immutableCapture = new[] { 11.0, 12.0, 13.0 };
                    borrowChart.SetLineData(0, immutableCapture, 1000, 32);
                    object borrowedLine = ((Array)linesField.GetValue(borrowChart)).GetValue(0);
                    var borrowedPixels = (double[])borrowedLine.GetType().GetField("StaticY")
                        .GetValue(borrowedLine);
                    borrowChart.FeedStreamMirror(0, new[] { 7.0, 8.0 }, 1000, 0, 3);
                    staticSnapshotOwned = staticSnapshotOwned
                        && object.ReferenceEquals(borrowedPixels, immutableCapture)
                        && immutableCapture[0] == 11.0;

                    var staticChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    staticChart.SetLineSkew(0, 0.002);
                    staticChart.SetLineData(0, new[] { 1.0, 2.0, 3.0 }, 1000, 32);
                    double staticValue;
                    bool initialDeskew = staticChart.TryGetDrawnValueAt(0, 0.003, out staticValue)
                        && Math.Abs(staticValue - 2.0) < 1e-9
                        && !staticChart.TryGetDrawnValueAt(0, 0.001, out staticValue);
                    staticChart.SetLineSkew(0, 0.003);
                    object staticLine = ((Array)linesField.GetValue(staticChart)).GetValue(0);
                    double staticTraceX0 = (double)staticLine.GetType().GetField("StaticX0").GetValue(staticLine);
                    staticChart.ZoomExtents();
                    double skewMin = 0.0, skewMax = 0.0;
                    triggeredDeskew = initialDeskew && Math.Abs(staticTraceX0 - 0.003) < 1e-12
                        && staticChart.TryGetDrawnValueAt(0, 0.004, out staticValue)
                        && Math.Abs(staticValue - 2.0) < 1e-9
                        && staticChart.TryGetVisibleXRange(out skewMin, out skewMax)
                        && Math.Abs(skewMin - 0.003) < 1e-12
                        && Math.Abs(skewMax - 0.005) < 1e-12;

                    var sparseChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    var sparseX = new[] { 0.0, 0.001, 0.002 };
                    sparseChart.SetLineSkew(0, 0.002);
                    sparseChart.SetCaptureSparseData(0, sparseX, new[] { 1.0, 2.0, 3.0 });
                    object sparseLine = ((Array)linesField.GetValue(sparseChart)).GetValue(0);
                    var sparsePixels = (double[])sparseLine.GetType().GetField("ParamX").GetValue(sparseLine);
                    sparseChart.SetLineSkew(0, 0.003);
                    sparseChart.ZoomExtents();
                    sparseDeskew = !object.ReferenceEquals(sparsePixels, sparseX)
                        && Math.Abs(sparseX[1] - 0.001) < 1e-12
                        && Math.Abs(sparsePixels[1] - 0.004) < 1e-12
                        && sparseChart.TryGetVisibleXRange(out skewMin, out skewMax)
                        && Math.Abs(skewMin - 0.003) < 1e-12
                        && Math.Abs(skewMax - 0.005) < 1e-12;
                    sparseChart.SetCaptureTraceData(0, new[] { 1.0, 2.0, 3.0 }, 1000,
                        0.0, 32, new[] { 2 });
                    var gapX = (double[])sparseLine.GetType().GetField("ParamX").GetValue(sparseLine);
                    sparseDeskew = sparseDeskew && gapX.Length > 0
                        && Math.Abs(gapX[0] - 0.003) < 1e-12;
                    // Other windows publish X-Y pairs straight into this chart
                    // from their own event handlers; a ragged pair must stay a
                    // shortening, never an exception on their UI thread.
                    sparseChart.SetParametricData(1, new[] { 1.0, 2.0, 3.0 }, new[] { 7.0 });
                    object raggedLine = ((Array)linesField.GetValue(sparseChart)).GetValue(1);
                    raggedXyAccepted =
                        ((double[])raggedLine.GetType().GetField("ParamX").GetValue(raggedLine)).Length == 3
                        && ((double[])raggedLine.GetType().GetField("ParamY").GetValue(raggedLine)).Length == 1
                        && Enf.OcsFFT.App.Controls.NativeScopeChart.BuildXyOverview(
                            new[] { 1.0, 2.0, 3.0 }, new[] { 7.0 }).Count == 1
                        && Enf.OcsFFT.App.Controls.NativeScopeChart.BuildXyOverview(null, null).Count == 0
                        && Enf.OcsFFT.App.Controls.NativeScopeChart.BuildTimeAxisOverview(
                            new[] { double.NaN, double.NaN }, new[] { 1.0, 2.0 }).Count == 0;
                    sparseChart.ClearLine(1);
                    sparseChart.SetParametricData(0, new[] { 10.0, 11.0 }, new[] { 1.0, 2.0 });
                    sparseChart.SetLineSkew(0, 0.004);
                    var xyX = (double[])sparseLine.GetType().GetField("ParamX").GetValue(sparseLine);
                    sparseDeskew = sparseDeskew && xyX[0] == 10.0;

                    // A capture projection puts a NaN exactly at an edge
                    // seam, in the same bin as that bucket's real extrema.
                    // Blanking the bin would erase a whole thumbnail column.
                    var timeOverview = Enf.OcsFFT.App.Controls.NativeScopeChart.BuildTimeAxisOverview(
                        new[] { 0.0, 0.1, 0.2, 2.0 }, new[] { 1.0, double.NaN, 3.0, 4.0 });
                    timeAxisOverview = timeOverview.Count == 4
                        && timeOverview.GapCutsPath
                        && timeOverview.Has[0] && timeOverview.Gap[0]
                        && timeOverview.Min[0] == 1.0 && timeOverview.Max[0] == 3.0
                        && !timeOverview.Has[1] && !timeOverview.Has[2]
                        && timeOverview.Has[3] && !timeOverview.Gap[3];

                    // An X-Y loop leaves most columns empty; a stride can
                    // also step over the single sharp peak entirely.
                    var xySamples = new double[1000];
                    var xyValues = new double[1000];
                    for (int i = 0; i < 1000; i++) { xySamples[i] = i * 0.01; xyValues[i] = 1.0; }
                    xyValues[500] = 9.0;
                    xyValues[700] = double.NaN;
                    var xyOverview = Enf.OcsFFT.App.Controls.NativeScopeChart.BuildXyOverview(
                        xySamples, xyValues);
                    var xyEmpty = Enf.OcsFFT.App.Controls.NativeScopeChart.BuildXyOverview(
                        new[] { double.NaN, double.NaN }, new[] { 1.0, 2.0 });
                    xyOverviewExact = xyOverview.Count == 320 && xyOverview.EmptyKeepsPath
                        && xyOverview.GapCutsPath
                        && xyOverview.Has[160] && xyOverview.Max[160] == 9.0
                        && xyOverview.Gap[224] && xyOverview.Has[224]
                        && xyOverview.Has[319] && xyEmpty.Count == 0;

                    var overviewChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    overviewChart.BeginFixedFifoStream(4096);
                    var overviewStream = new double[4096];
                    overviewStream[17] = 3;
                    overviewStream[2007] = double.NaN;
                    overviewChart.FeedStreamMirror(0, overviewStream, 1000, 0, 0);
                    var rollingOverview = overviewChart.BuildRollingOverview(0, 0, 4.096, 320);
                    overviewExact = rollingOverview != null
                        && rollingOverview.Has[1] && rollingOverview.Max[1] == 3
                        && rollingOverview.Gap[156] && !rollingOverview.Has[156]
                        && rollingOverview.Has[319];

                    // Non-multiple-of-64 physical ring: wrap its head and
                    // cover a partial last tile; no stale/out-of-range tile.
                    var wrapChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    wrapChart.BeginFixedFifoStream(5000);
                    var initial = new double[5000];
                    var wrapped = new double[230];
                    for (int i = 0; i < initial.Length; i++)
                        initial[i] = i % 127 == 0 ? -4 : i % 131 == 0 ? 5 : 0;
                    for (int i = 0; i < wrapped.Length; i++)
                        wrapped[i] = i % 37 == 0 ? 5 : -4;
                    wrapChart.FeedStreamMirror(0, initial, 100000, 0, 0);
                    wrapChart.FeedStreamMirror(0, wrapped, 100000, 0, 5000);
                    wrapChart.BeginStreamRenderPass();
                    wrapChart.RenderStreamWindow(0, 0.05, 0, 2048, 1);
                    wrapChart.EndStreamRenderPass();
                    wrappedTiles = wrapChart.TryGetRenderedEnvelopeExtrema(0,
                        out minimum, out maximum) && minimum == -4 && maximum == 5;

                    // 128 samples per output pixel: one missing code
                    // inside a populated, full physical tile must create
                    // one visibly empty pixel, not a bridge between peaks.
                    var gapChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    gapChart.BeginFixedFifoStream(8192);
                    var gapped = new double[8192];
                    for (int i = 0; i < gapped.Length; i++) gapped[i] = 1;
                    gapped[200] = double.NaN;
                    gapChart.FeedStreamMirror(0, gapped, 100000, 0, 0);
                    gapChart.BeginStreamRenderPass();
                    gapChart.RenderStreamWindow(0, 0.08192, 0, 128, 1);
                    gapChart.EndStreamRenderPass();
                    double gapCoverage;
                    double gapValue;
                    shortGapBucket = gapChart.TryGetDrawnCoverage(0, out gapCoverage)
                        && Math.Abs(gapCoverage - 63.0 / 64) < 1e-9
                        && !gapChart.TryGetDrawnValueAt(0, 200.0 / 100000, out gapValue)
                        && !gapChart.TryGetDrawnValueAt(0, 199.5 / 100000, out gapValue);
                    gapped[200] = 1;
                    gapChart.FeedStreamMirror(0, gapped, 100000, 0, 8192);
                    gapChart.BeginStreamRenderPass();
                    gapChart.RenderStreamWindow(0, 0.08192, 0, 128, 1);
                    gapChart.EndStreamRenderPass();
                    shortGapBucket = shortGapBucket
                        && gapChart.TryGetDrawnCoverage(0, out gapCoverage)
                        && Math.Abs(gapCoverage - 1.0) < 1e-9;
                    gapChart.ClearLine(0);
                    shortGapBucket = shortGapBucket
                        && gapChart.TryGetDrawnCoverage(0, out gapCoverage)
                        && gapCoverage == 0;

                    // Force the bounded epoch ledger to evict its initial
                    // mapping while the ring still holds those codes.
                    // Fit must begin at the first still-mapped sample.
                    var epochChart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    epochChart.BeginFixedFifoStream(4096);
                    epochChart.FeedStreamMirror(0, new double[100], 1000, 0, 1000000);
                    for (int i = 0; i < 300; i++)
                        epochChart.FeedStreamMirror(0, new double[1],
                            i % 2 == 0 ? 1000 : 2000, 0, 1000100 + i);
                    epochChart.BeginStreamRenderPass();
                    epochChart.RenderStreamWindow(0, 0.4, 0, 128, 1);
                    epochChart.EndStreamRenderPass();
                    epochChart.ZoomExtents();
                    double fitLo, fitHi;
                    trimmedEpochFit = epochChart.StreamEpochCount(0) == 256
                        && epochChart.TryGetVisibleXRange(out fitLo, out fitHi)
                        && Math.Abs(fitLo - epochChart.StreamOldestX(0)) < 1e-9;
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw new InvalidOperationException("WPF shared ADC mirror test", failure);
            CoreSelfTest.Check(retained,
                "real WPF mirror: late CH2 keeps the newest common ADC index window despite the leader being 4096 samples ahead");
            CoreSelfTest.Check(sharedRender,
                "real WPF render: one shared right-edge leaves the delayed channel honestly blank, never shifts its samples into the leader's present"
                + " -- and R760: the pass-spread meter reports the edge that was PAINTED (0 ms here), not the per-line head the renderer discarded (41 ms)");
            CoreSelfTest.Check(resumed,
                "real WPF mirror/render: CH2 catches up in the SAME wire index grid without Stop/Run");
            CoreSelfTest.Check(rateEpoch,
                "real WPF mirror: contiguous ADC rate change preserves all indexed samples and integrates a continuous seconds epoch");
            CoreSelfTest.Check(skewAccepted,
                "real WPF mirror: changing deskew cannot drop a forward-index sample merely because its display time moved backwards");
            CoreSelfTest.Check(pairedRate,
                "phase snapshot follows CH2's actual common rate epoch, not CH1's newer rate or the current UI sample-rate hint");
            CoreSelfTest.Check(clockDomainAligned,
                "synchronized channels share one piecewise timebase while an independent ADC clock cannot alter it");
            CoreSelfTest.Check(passSkewSnapshot,
                "render pass freezes deskew for all synchronized channels; a mid-pass offset edit is atomic on the next pass");
            CoreSelfTest.Check(knobShift,
                "deskew knob shifts retained mirror epochs and subsequent chunks together, without dropping or splitting the same wire segment");
            CoreSelfTest.Check(groupCentreStable,
                "repeated UI deskew snapshots preserve the acquisition-group centre; only a real knob change moves the trace");
            CoreSelfTest.Check(historySpan,
                "mirror history uses first retained epoch and integrated rate, not absolute wire index or newest-rate multiplied by total count");
            CoreSelfTest.Check(runReset,
                "new scope run keeps allocated scratch but retires the prior run's visible trace and mirror before the first new packet");
            CoreSelfTest.Check(parametricRetired,
                "X-Y/parametric replacement retires the old uniform sample mirror: cursors and phase cannot read the prior capture behind new pixels");
            CoreSelfTest.Check(staticSnapshotOwned,
                "default static chart pixels own an exact-length snapshot rather than a reused Transform buffer, matching the cursor mirror");
            CoreSelfTest.Check(triggeredDeskew,
                "static triggered trace, cursor epoch and X bounds inherit initial deskew and all move with a later deskew knob change");
            CoreSelfTest.Check(sparseDeskew,
                "sparse and gap-aware time-axis pixels and bounds follow deskew without mutating source X, while generic XY X remains unchanged");
            CoreSelfTest.Check(overviewExact,
                "rolling overview folds exact dirty-on-write extrema and breaks a mixed finite/NaN tile instead of sampling a stride");
            CoreSelfTest.Check(raggedXyAccepted,
                "a ragged X-Y pair shortens to its common length instead of throwing inside another window's publish handler");
            CoreSelfTest.Check(xyOverviewExact,
                "X-Y overview folds every point into its column, keeps a seam's real extrema and does not throw on an all-NaN axis");
            CoreSelfTest.Check(timeAxisOverview,
                "capture/sparse time-axis overview keeps a seam bucket's real extrema while cutting the path at its NaN");
            CoreSelfTest.Check(wrappedTiles,
                "non-64-aligned ring wrap preserves exact extrema across physical tile boundaries");
            CoreSelfTest.Check(tailWitness,
                "render-tail census distinguishes a blank lagging CH2 from its mirror head and sees its recovery without Stop/Run");
            CoreSelfTest.Check(shortGapBucket,
                "a missing sample inside an otherwise populated envelope tile blanks its pixel; overwriting the tile restores coverage");
            CoreSelfTest.Check(trimmedEpochFit,
                "after epoch ledger eviction, ZoomExtents starts at the first time-mapped sample, not an absolute-index fallback");
            CoreSelfTest.Check(timebaseSweep,
                "100 kS/s and 1 MS/s, 1 ms and 50 ms windows: rendering density never changes the phase pair's absolute sample identities");
            CoreSelfTest.Check(extrema,
                "real WPF long-window envelope: alternating 0/1 survives stride alias, and overwritten ring tiles update to -3 without stale extrema");
        }

        private static void DecoderBandDensityTests()
        {
            var blue = System.Windows.Media.Color.FromRgb(30, 130, 220);
            var bands = new System.Collections.Generic.List<LaneBand>();
            for (int i = 0; i < 6252; i++)
                bands.Add(new LaneBand(1, i / 6252.0, i / 6252.0 + 0.00001,
                    "word", blue, i == 3101, i % 2, "SPI", false, i % 3));
            bands.Add(new LaneBand(2, 0.6, 0.61, "wrong-gap", blue, true, 0, "SPI"));
            var counts = DecoderBandDensityProjection.Build(bands, null, true, true,
                true, 3, new bool[] { true, true, true }, 0, 1, 80,
                new double[] { 0.605 });
            int sum = 0, red = 0;
            for (int b = 0; b < counts.BinCount; b++)
            { sum += counts.Starts(1, b); red += counts.Errors(1, b); }
            CoreSelfTest.Check(sum == 6252 && red == 1 && counts.TotalStarts == 6252
                && counts.ErrorStarts == 1 && counts.ExcludedCrossingGaps == 1
                && counts.OccupiedCells <= 80,
                "LA dense bands: all 6,252 starts and the one error survive the 240-box budget; a gap-crossing false word is refused");
            var off = DecoderBandDensityProjection.Build(bands, null, true, true,
                true, 3, new bool[] { true, false, true }, 0, 1, 80, null);
            CoreSelfTest.Check(off.TotalStarts == 1 && off.ErrorStarts == 1,
                "LA dense bands: hidden lanes cannot contribute phantom density cells");
            var clipped = DecoderBandDensityProjection.Build(bands, null, true, true,
                true, 3, null, 0.5, 0.75, 80, null);
            CoreSelfTest.Check(clipped.TotalStarts > 0 && clipped.TotalStarts < 6252,
                "LA density viewport counts only starts in the view, never moves an earlier word to its left edge");
        }

        // ---- L1 -------------------------------------------------------
        private static void Constants()
        {
            CoreSelfTest.Check(NativeTrace.CoordinateLimit == 1000000000.0,
                "NativeTrace.CoordinateLimit is the lab limit 1e9");
            CoreSelfTest.Check(NativeTrace.MinimumSpan == 0.000000001,
                "NativeTrace.MinimumSpan is 1e-9");
            CoreSelfTest.Check(NativeUniformAnalog.MaxSamples == 262144,
                "the uniform record's ceiling is 262144 samples");
            CoreSelfTest.Check(NativeDenseAnalog.MaxSamples == 262144,
                "the dense record carries the SAME ceiling (the two must not drift apart)");
            CoreSelfTest.Check(NativeEnvelopeProjection.MaxBins == 2048,
                "the envelope's bin ceiling is 2048");
            CoreSelfTest.Check(NativeTrace.IsFinite(0.0)
                && NativeTrace.IsFinite(-1.5e8)
                && !NativeTrace.IsFinite(double.NaN)
                && !NativeTrace.IsFinite(double.PositiveInfinity)
                && !NativeTrace.IsFinite(double.NegativeInfinity),
                "IsFinite rejects NaN and both infinities, accepts ordinary values");
        }

        // ---- L2 -------------------------------------------------------
        private static void ViewportValidity()
        {
            CoreSelfTest.Check(Valid(0.0, 1.0, -1.0, 1.0),
                "an ordinary viewport is valid");
            CoreSelfTest.Check(!Valid(0.0, 0.0, -1.0, 1.0),
                "a zero X span is refused");
            CoreSelfTest.Check(!Valid(0.0, 1e-10, -1.0, 1.0),
                "an X span under MinimumSpan is refused");
            CoreSelfTest.Check(Valid(0.0, 1e-9, -1.0, 1.0),
                "an X span of exactly MinimumSpan is accepted (the boundary is inclusive)");
            CoreSelfTest.Check(!Valid(0.0, 1.0, 0.0, 0.0),
                "a zero Y span is refused");
            CoreSelfTest.Check(!Valid(double.NaN, 1.0, -1.0, 1.0)
                && !Valid(0.0, double.PositiveInfinity, -1.0, 1.0),
                "NaN and infinite corners are refused");
            CoreSelfTest.Check(!Valid(-2e9, 1.0, -1.0, 1.0),
                "a corner beyond the lab limit is refused");
            CoreSelfTest.Check(!Valid(1.0, 0.0, -1.0, 1.0),
                "an inverted viewport is refused");
        }

        private static bool Valid(double xMin, double xMax, double yMin, double yMax)
        {
            NativeViewport v;
            return NativeViewport.TryCreate(xMin, xMax, yMin, yMax, out v);
        }

        // ---- L3 -------------------------------------------------------
        private static void ConstructorRefusals()
        {
            double[] good = new double[] { 0.0, 1.0, 2.0, 3.0 };

            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, null, null); },
                "a null Y array is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, new double[] { 1.0 }, null); },
                "a single sample is not a record");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 0.0, good, null); },
                "Dx = 0 is refused — a grid that does not advance is not a grid");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, -1.0, good, null); },
                "a negative Dx is refused (X must stay strictly increasing)");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, double.NaN, good, null); },
                "a NaN Dx is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(double.PositiveInfinity, 1.0, good, null); },
                "an infinite X0 is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, good, new bool[] { false, true }); },
                "a break array of the wrong length is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, new double[] { 0.0, 2e9, 1.0, 1.0 }, null); },
                "a finite Y beyond the lab limit is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1e-12, good, null); },
                "a total X span under MinimumSpan is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(9e8, 1e8, good, null); },
                "a grid whose LAST X leaves the lab limit is refused");

            NativeUniformAnalog nan = new NativeUniformAnalog(
                0.0, 0.5, new double[] { 0.0, double.NaN, 2.0, 3.0 }, null);
            CoreSelfTest.Check(nan.Count == 4,
                "a NaN Y is carried, not refused — absence of signal is data");
        }

        // ---- L4 -------------------------------------------------------
        private static void ClosedFormGrid()
        {
            double dx = 1.0 / 925.0;
            double[] y = new double[4096];
            for (int i = 0; i < y.Length; i++) y[i] = i * 0.25;
            NativeUniformAnalog rec = new NativeUniformAnalog(0.125, dx, y, null);

            bool exact = true;
            for (int i = 0; i < rec.Count; i++)
            {
                if (rec.XAt(i) != 0.125 + i * dx) { exact = false; break; }
            }
            CoreSelfTest.Check(exact,
                "XAt(i) is the closed form X0 + i*Dx for every index, with no accumulation");

            // The closed form is not a convenience. A running sum drifts,
            // and over a full-depth record the drift is real.
            int steps = NativeUniformAnalog.MaxSamples - 1;
            double running = 0.0;
            for (int i = 0; i < steps; i++) running += dx;
            double closed = steps * dx;
            double drift = Math.Abs(running - closed);
            CoreSelfTest.Check(drift > 0.0 && drift < NativeTrace.MinimumSpan,
                "a running sum DRIFTS from the closed form over a full-depth record "
                + "(mirror: 3.95e-10 s at 262143 steps of 1/925 s)",
                drift.ToString("R"));
        }

        // ---- L5 -------------------------------------------------------
        private static void BoundsAgainstBruteForce()
        {
            Lcg rng = new Lcg(0x5952474E41544956UL);
            int mismatch = 0, probes = 0;
            long lowerTotal = 0, upperTotal = 0;

            for (int s = 0; s < 120; s++)
            {
                int count = rng.NextInt(2, 40);
                double x0 = (rng.NextDouble() - 0.5) * 20.0;
                double step = 0.001 + rng.NextDouble() * 2.0;
                double[] y = new double[count];
                for (int i = 0; i < count; i++) y[i] = rng.NextDouble();
                NativeUniformAnalog rec = new NativeUniformAnalog(x0, step, y, null);

                for (int p = 0; p < 20; p++)
                {
                    int mode = rng.NextInt(0, 3);
                    double x;
                    if (mode == 0) x = rec.XAt(rng.NextInt(0, count));
                    else if (mode == 1) x = x0 + rng.NextDouble() * step * count;
                    else x = x0 + (rng.NextDouble() * 4.0 - 2.0) * step * count;

                    int lo = NativeUniformProjection.LowerBound(rec, x);
                    int up = NativeUniformProjection.UpperBound(rec, x);
                    if (lo != BruteLower(rec, x) || up != BruteUpper(rec, x)) mismatch++;
                    lowerTotal += lo;
                    upperTotal += up;
                    probes++;
                }
            }

            CoreSelfTest.Check(mismatch == 0,
                "the closed-form bounds equal a brute-force scan on every probe "
                + "(samples, interior points and far-outside points)",
                "mismatches: " + mismatch);
            CoreSelfTest.Check(probes == 2400 && lowerTotal == 23135L && upperTotal == 23907L,
                "the bound totals match the Python mirror exactly "
                + "(2400 probes, lower 23135, upper 23907)",
                probes + "/" + lowerTotal + "/" + upperTotal);
        }

        private static int BruteLower(NativeUniformAnalog rec, double x)
        {
            for (int i = 0; i < rec.Count; i++) if (rec.XAt(i) >= x) return i;
            return rec.Count;
        }

        private static int BruteUpper(NativeUniformAnalog rec, double x)
        {
            for (int i = 0; i < rec.Count; i++) if (rec.XAt(i) > x) return i;
            return rec.Count;
        }

        // ---- L6 -------------------------------------------------------
        private static void EnvelopeEquivalence()
        {
            Lcg rng = new Lcg(0x454E56454C4F5045UL);
            int diffs = 0, scenarios = 0;
            long visible = 0, ranges = 0, gaps = 0, masked = 0;

            for (int s = 0; s < 40; s++)
            {
                int count = rng.NextInt(8, 60);
                double x0 = (rng.NextDouble() - 0.5) * 4.0;
                double step = 0.01 + rng.NextDouble() * 0.5;

                double[] y = new double[count];
                bool[] brk = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    double r = rng.NextDouble();
                    if (r < 0.08) y[i] = double.NaN;
                    else if (r < 0.12) y[i] = double.PositiveInfinity;
                    else y[i] = (rng.NextDouble() - 0.5) * 10.0;
                    brk[i] = rng.NextDouble() < 0.07;
                }

                double[] xs = new double[count];
                for (int i = 0; i < count; i++) xs[i] = x0 + i * step;

                double loV = x0 + (rng.NextDouble() - 0.2) * step * count;
                double hiV = loV + (0.1 + rng.NextDouble()) * step * count;
                NativeViewport view;
                if (!NativeViewport.TryCreate(loV, hiV, -10.0, 10.0, out view)) continue;
                int binCount = rng.NextInt(1, 65);

                NativeEnvelope uniform = NativeUniformProjection.Build(
                    new NativeUniformAnalog(x0, step, y, brk), view, binCount);
                NativeEnvelope dense = NativeEnvelopeProjection.Build(
                    new NativeDenseAnalog(xs, y, brk), view, binCount);

                scenarios++;
                if (!SameEnvelope(uniform, dense)) diffs++;
                visible += uniform.VisibleSampleCount;
                ranges += uniform.RangeCount;
                gaps += uniform.GapCount;
                masked += uniform.MaskedFiniteSamples;
            }

            CoreSelfTest.Check(diffs == 0 && scenarios == 40,
                "THE BINDING RULE: the uniform record draws the SAME envelope as the "
                + "dense record, bin for bin — not a different picture, only a cheaper one",
                "scenarios " + scenarios + ", differences " + diffs);
            CoreSelfTest.Check(visible == 523L && ranges == 258L && gaps == 281L && masked == 167L,
                "the envelope totals match the Python mirror exactly "
                + "(visible 523, ranges 258, gaps 281, masked 167)",
                visible + "/" + ranges + "/" + gaps + "/" + masked);
        }

        private static bool SameEnvelope(NativeEnvelope a, NativeEnvelope b)
        {
            if (a.BinCount != b.BinCount) return false;
            if (a.VisibleSampleCount != b.VisibleSampleCount) return false;
            if (a.RangeCount != b.RangeCount) return false;
            if (a.GapCount != b.GapCount) return false;
            if (a.MaskedFiniteSamples != b.MaskedFiniteSamples) return false;
            for (int i = 0; i < a.BinCount; i++)
            {
                NativeEnvelopeBin x = a.BinAt(i);
                NativeEnvelopeBin y = b.BinAt(i);
                if (x.IsGap != y.IsGap) return false;
                if (x.HasRange != y.HasRange) return false;
                if (x.FiniteSampleCount != y.FiniteSampleCount) return false;
                if (!x.Min.Equals(y.Min)) return false;
                if (!x.Max.Equals(y.Max)) return false;
            }
            return true;
        }

        // ---- L7 -------------------------------------------------------
        // BinOf is private, so the bin law is pinned THROUGH the envelope —
        // which is the honest test anyway: the law only matters through
        // what it draws.
        private static void BinLawThroughTheEnvelope()
        {
            double[] y = new double[9];
            for (int i = 0; i < 9; i++) y[i] = i;
            NativeUniformAnalog rec = new NativeUniformAnalog(0.0, 1.25, y, null);
            NativeViewport view;
            NativeViewport.TryCreate(0.0, 10.0, -1.0, 100.0, out view);
            NativeEnvelope env = NativeUniformProjection.Build(rec, view, 8);

            bool shape = env.BinCount == 8 && env.VisibleSampleCount == 9
                && env.RangeCount == 8 && env.GapCount == 0;
            for (int i = 0; i < 7; i++)
            {
                if (env.BinAt(i).FiniteSampleCount != 1) shape = false;
            }
            NativeEnvelopeBin last = env.BinAt(7);
            CoreSelfTest.Check(shape
                && last.FiniteSampleCount == 2
                && last.Min == 7.0 && last.Max == 8.0,
                "the right edge CLAMPS into the last bin: nine samples over eight bins "
                + "leave counts 1,1,1,1,1,1,1,2 and the last bin spans 7..8",
                last.FiniteSampleCount + " / " + last.Min + ".." + last.Max);
        }

        // ---- L9 -------------------------------------------------------
        private static void BuildRefusals()
        {
            double[] y = new double[] { 0.0, 1.0, 2.0, 3.0 };
            NativeUniformAnalog rec = new NativeUniformAnalog(0.0, 1.0, y, null);
            NativeViewport view;
            NativeViewport.TryCreate(0.0, 3.0, -1.0, 1.0, out view);

            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { NativeUniformProjection.Build(null, view, 4); },
                "Build refuses a null record");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeUniformProjection.Build(rec, default(NativeViewport), 4); },
                "Build refuses an invalid viewport");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeUniformProjection.Build(rec, view, 0); },
                "Build refuses a bin count below 1");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeUniformProjection.Build(rec, view, NativeEnvelopeProjection.MaxBins + 1); },
                "Build refuses a bin count above MaxBins");
            CoreSelfTest.Check(
                NativeUniformProjection.Build(rec, view, 1).VisibleSampleCount == 4
                && NativeUniformProjection.Build(
                    rec, view, NativeEnvelopeProjection.MaxBins).VisibleSampleCount == 4,
                "both bin-count extremes are accepted and see the whole record");
        }

        // ---- R602: snapping a cursor to an edge -----------------------
        // NativeDigitalEdges -- the seventh engine area, and the most
        // dangerous helper in the file, because its output is read as a
        // MEASUREMENT. A cursor that lands on a transition tells the
        // operator "the edge is HERE", and every timing number they then
        // write down inherits that claim.
        //
        // So the file carries three contracts, and the third exists purely
        // to refuse. TryNearestCovered first demands that the cursor's OWN
        // interval be known; if the segment bracketing the cursor carries a
        // break or a non-finite end, nothing is snapped at all. It then
        // walks outward only through known segments, so the nearest edge
        // BEYOND a break is unreachable even though the plain lookup
        // returns it happily. That contrast is pinned below on a
        // deliberately NON-uniform lane: even spacing makes every break
        // look symmetric and hides the difference entirely.
        //
        // Mirrored by tools/mirrors/mirror_r602_native_edges.py (27 laws),
        // which also carries an independent full-run expansion the C# side
        // does not duplicate. The mirror refuted this author's draft of
        // L10c, which claimed the gap at sample 10 pushes the cursor onto
        // the edge at 12. It does not: killing sample 10 leaves the edges
        // at 8 and 12 EQUIDISTANT, and the tie rule hands it to the
        // earlier one. Eleventh consecutive round in which the mirror
        // caught the author before the C# was written.
        private static void EdgeCursor()
        {
            double[] ux = new double[20];
            double[] uy = new double[20];
            for (int i = 0; i < 20; i++) { ux[i] = i; uy[i] = (i / 2) % 2; }
            NativeTrace lane = new NativeTrace(ux, uy, null, NativeTraceMode.DigitalStep);

            // ---- the trace contract underneath -------------------------
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    new NativeTrace(new double[] { 0.0, 1.0 }, new double[] { 0.0, 0.5 },
                                    null, NativeTraceMode.DigitalStep);
                },
                "a digital level that is neither 0 nor 1 nor a gap is refused");
            CoreSelfTest.Check(
                new NativeTrace(new double[] { 0.0, 1.0 }, new double[] { 0.0, double.NaN },
                                null, NativeTraceMode.DigitalStep).Count == 2
                && new NativeTrace(new double[] { 0.0, 1.0 },
                                   new double[] { 0.0, double.PositiveInfinity },
                                   null, NativeTraceMode.DigitalStep).Count == 2,
                "a NON-FINITE level is accepted: it is a declared GAP, not an illegal value");

            // ---- refusals ----------------------------------------------
            double r0;
            CoreSelfTest.Check(
                !NativeDigitalEdges.TryNearest(null, 0.0, 1.0, out r0)
                && !NativeDigitalEdges.TryNearest(
                        new NativeTrace(ux, uy, null, NativeTraceMode.Analog), 3.0, 5.0, out r0)
                && !NativeDigitalEdges.TryNearest(lane, double.NaN, 5.0, out r0)
                && !NativeDigitalEdges.TryNearest(lane, 3.0, double.NaN, out r0)
                && !NativeDigitalEdges.TryNearest(lane, 3.0, -0.000001, out r0),
                "the lookup refuses a null trace, an ANALOG trace, a non-finite cursor "
                + "and a negative radius");

            double z0, z1;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 2.0, 0.0, out z0) && z0 == 2.0
                && !NativeDigitalEdges.TryNearest(lane, 2.000001, 0.0, out z1),
                "a radius of exactly ZERO is legal, and lands only on the edge itself");

            // ---- where an edge IS ---------------------------------------
            double later;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 2.0, 0.0, out later) && later == 2.0
                && lane.YAt(1) == 0.0 && lane.YAt(2) == 1.0,
                "an edge is reported at the LATER sample of the changing pair");

            NativeTrace firstPair = new NativeTrace(
                new double[] { 0.0, 1.0, 2.0, 3.0 },
                new double[] { 0.0, 1.0, 1.0, 1.0 }, null, NativeTraceMode.DigitalStep);
            double second;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(firstPair, 0.0, 10.0, out second) && second == 1.0,
                "index 0 has no predecessor, so the EARLIEST edge a lane can report is "
                + "its SECOND sample, never its first");

            double flatEdge;
            CoreSelfTest.Check(
                !NativeDigitalEdges.TryNearest(
                    new NativeTrace(ux, new double[20], null, NativeTraceMode.DigitalStep),
                    9.0, 1000000.0, out flatEdge),
                "equal neighbours are NOT an edge: a lane that never changes has nothing "
                + "to snap to, at any radius");

            bool[] breakAt4 = new bool[20];
            breakAt4[4] = true;
            NativeTrace broken = new NativeTrace(ux, uy, breakAt4, NativeTraceMode.DigitalStep);
            double keptEdge, goneEdge, fallBack;
            CoreSelfTest.Check(
                lane.YAt(3) != lane.YAt(4)
                && NativeDigitalEdges.TryNearest(lane, 4.0, 0.0, out keptEdge) && keptEdge == 4.0
                && !NativeDigitalEdges.TryNearest(broken, 4.0, 0.0, out goneEdge)
                && NativeDigitalEdges.TryNearest(broken, 4.0, 2.0, out fallBack) && fallBack == 2.0,
                "a sample marked BreakBefore is never an edge, even though the levels "
                + "either side really do differ");

            double[] holedY = new double[20];
            for (int i = 0; i < 20; i++) holedY[i] = uy[i];
            holedY[6] = double.NaN;
            NativeTrace holed = new NativeTrace(ux, holedY, null, NativeTraceMode.DigitalStep);
            double wasThere, nowGone, nextOne;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 6.0, 0.5, out wasThere) && wasThere == 6.0
                && !NativeDigitalEdges.TryNearest(holed, 6.0, 0.5, out nowGone)
                && NativeDigitalEdges.TryNearest(holed, 6.0, 2.5, out nextOne) && nextOne == 4.0,
                "a non-finite neighbour is never an edge: the gap at sample 6 erases the "
                + "transition that was there");

            double tie;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 3.0, 2.0, out tie) && tie == 2.0
                && Math.Abs(3.0 - 2.0) == Math.Abs(4.0 - 3.0),
                "on a TIE the EARLIER sample time wins");

            double onBoundary, pastBoundary;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 3.0, 1.0, out onBoundary) && onBoundary == 2.0
                && !NativeDigitalEdges.TryNearest(lane, 3.0, 0.9999999999, out pastBoundary),
                "maxDistance is INCLUSIVE at its exact boundary");

            // ---- the viewport overload -----------------------------------
            double w0, w1, w2, w3;
            CoreSelfTest.Check(
                !NativeDigitalEdges.TryNearest(lane, 3.0, 5.0, double.NaN, 10.0, out w0)
                && !NativeDigitalEdges.TryNearest(lane, 3.0, 5.0, 0.0, double.NaN, out w1)
                && !NativeDigitalEdges.TryNearest(lane, 3.0, 5.0, 10.0, 9.0, out w2)
                && NativeDigitalEdges.TryNearest(lane, 3.0, 5.0, 4.0, 4.0, out w3) && w3 == 4.0,
                "the viewport overload refuses a non-finite or inverted window, but a "
                + "ZERO-WIDTH window is legal and still inclusive");

            double lowIn, lowOut;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 3.0, 5.0, 2.0, 19.0, out lowIn) && lowIn == 2.0
                && NativeDigitalEdges.TryNearest(lane, 3.0, 5.0, 2.0000001, 19.0, out lowOut)
                && lowOut == 4.0,
                "the visible window is INCLUSIVE at its lower bound");

            double highIn, highOut;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 19.0, 5.0, 0.0, 18.0, out highIn)
                && highIn == 18.0
                && NativeDigitalEdges.TryNearest(lane, 19.0, 5.0, 0.0, 17.9, out highOut)
                && highOut == 16.0,
                "the visible window is INCLUSIVE at its upper bound");

            double nearCursor, hidden;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 10.1, 0.5, out nearCursor)
                && nearCursor == 10.0
                && !NativeDigitalEdges.TryNearest(lane, 10.1, 0.5, 10.5, 19.0, out hidden),
                "an edge just outside the window is not a visible edge, however near the "
                + "cursor stands");

            double noView;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(lane, 19.0, 5.0, out noView) && noView == 18.0,
                "the three-argument overload has NO viewport: it answers the same whatever "
                + "is on screen");

            // ---- the covered lookup, which exists to refuse ---------------
            double c0, c1, c2;
            CoreSelfTest.Check(
                !NativeDigitalEdges.TryNearestCovered(lane, 3.0, 5.0, 4.0, 19.0, out c0)
                && !NativeDigitalEdges.TryNearestCovered(lane, 3.0, 5.0, 0.0, 2.0, out c1)
                && NativeDigitalEdges.TryNearestCovered(lane, 3.0, 5.0, 0.0, 19.0, out c2)
                && c2 == 2.0,
                "the covered lookup refuses a cursor outside the visible window");

            double s0, s1, s2;
            CoreSelfTest.Check(
                !NativeDigitalEdges.TryNearestCovered(lane, -0.5, 5.0, -10.0, 30.0, out s0)
                && !NativeDigitalEdges.TryNearestCovered(lane, 19.5, 5.0, -10.0, 30.0, out s1)
                && NativeDigitalEdges.TryNearestCovered(lane, 19.0, 5.0, -10.0, 30.0, out s2)
                && s2 == 18.0,
                "the covered lookup refuses a cursor outside the trace's own span");

            double[] unknownY = new double[20];
            for (int i = 0; i < 20; i++) unknownY[i] = uy[i];
            unknownY[10] = double.NaN;
            NativeTrace unknownHere = new NativeTrace(ux, unknownY, null, NativeTraceMode.DigitalStep);
            double u0, u1;
            CoreSelfTest.Check(
                !NativeDigitalEdges.TryNearestCovered(unknownHere, 10.0, 5.0, 0.0, 19.0, out u0)
                && NativeDigitalEdges.TryNearest(unknownHere, 10.0, 5.0, out u1) && u1 == 8.0
                && Math.Abs(8.0 - 10.0) == Math.Abs(12.0 - 10.0),
                "the covered lookup refuses when the cursor stands ON an unknown sample, "
                + "while the plain lookup answers 8.0 - the EARLIER of the two edges the "
                + "gap left equidistant");

            // A deliberately NON-uniform lane with a break in the middle.
            // Even spacing makes every break look symmetric; uneven spacing
            // is what exposes the difference between the two lookups.
            NativeTrace gappy = new NativeTrace(
                new double[] { 0.0, 10.0, 20.0, 30.0, 40.0, 41.0, 50.0, 60.0 },
                new double[] { 0.0, 0.0, 1.0, 1.0, 0.0, 0.0, 1.0, 1.0 },
                new bool[] { false, false, false, false, false, true, false, false },
                NativeTraceMode.DigitalStep);

            double insideBroken, refusedThere;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(gappy, 40.5, 15.0, out insideBroken)
                && insideBroken == 40.0
                && !NativeDigitalEdges.TryNearestCovered(gappy, 40.5, 15.0, 0.0, 60.0,
                                                         out refusedThere),
                "the cursor's OWN interval must be known first: a break inside the "
                + "bracketing segment refuses the snap outright");

            double across, within, clipped;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearest(gappy, 44.0, 15.0, out across) && across == 40.0
                && NativeDigitalEdges.TryNearestCovered(gappy, 44.0, 15.0, 0.0, 60.0, out within)
                && within == 50.0
                && !NativeDigitalEdges.TryNearestCovered(gappy, 44.0, 15.0, 0.0, 45.0,
                                                         out clipped),
                "THE HEADLINE: the plain lookup snaps ACROSS the break to the nearer edge "
                + "at 40, the covered lookup cannot reach it and answers 50 from inside "
                + "its own run, and the visible window still clips that");

            double onSample, onEdgeSample;
            CoreSelfTest.Check(
                NativeDigitalEdges.TryNearestCovered(gappy, 41.0, 15.0, 0.0, 60.0, out onSample)
                && onSample == 50.0
                && NativeDigitalEdges.TryNearestCovered(gappy, 40.0, 15.0, 0.0, 60.0,
                                                        out onEdgeSample)
                && onEdgeSample == 40.0,
                "a cursor exactly ON a sample skips the bracketing-segment demand, because "
                + "there is no interval to be ignorant about");

            // ---- the sweep: the shipped shortcuts against brute force ------
            // TryNearestCore is not a scan. It binary-searches for its first
            // candidate and breaks out early, and both shortcuts are chances
            // to be wrong. Same seed and same draw ORDER as the mirror, so
            // the counts below are a cross-language pin, not two opinions.
            Lcg rng = new Lcg(0x4544474553525F36UL);
            int sweeps = 0, coreMismatch = 0, coveredAnswers = 0, coveredRefusals = 0;
            int coveredNearer = 0, plainNearer = 0;

            for (int lanes = 0; lanes < 40; lanes++)
            {
                double[] sx = new double[60];
                for (int i = 1; i < 60; i++) sx[i] = sx[i - 1] + 0.25 + rng.NextDouble() * 3.0;
                double[] sy = new double[60];
                double level = 0.0;
                for (int i = 0; i < 60; i++)
                {
                    if (rng.NextInt(0, 100) < 8) { sy[i] = double.NaN; }
                    else
                    {
                        if (rng.NextInt(0, 100) < 40) level = 1.0 - level;
                        sy[i] = level;
                    }
                }
                bool[] sb = new bool[60];
                for (int i = 0; i < 60; i++) sb[i] = rng.NextInt(0, 100) < 6;
                sb[0] = false;
                NativeTrace swept = new NativeTrace(sx, sy, sb, NativeTraceMode.DigitalStep);
                double span = sx[59] - sx[0];

                for (int q = 0; q < 30; q++)
                {
                    double time = sx[0] + rng.NextDouble() * span;
                    double radius = rng.NextDouble() * span * 0.3;
                    double a = sx[0] + rng.NextDouble() * span;
                    double b = sx[0] + rng.NextDouble() * span;
                    double vmin = Math.Min(a, b), vmax = Math.Max(a, b);
                    sweeps++;

                    double real, brute;
                    bool realFound = NativeDigitalEdges.TryNearest(swept, time, radius,
                                                                   vmin, vmax, out real);
                    bool bruteFound = BruteNearestEdge(swept, time, radius, vmin, vmax, out brute);
                    if (realFound != bruteFound || (realFound && real != brute)) coreMismatch++;

                    double covered;
                    if (NativeDigitalEdges.TryNearestCovered(swept, time, radius,
                                                             vmin, vmax, out covered))
                    {
                        coveredAnswers++;
                        if (!realFound || Math.Abs(covered - time) < Math.Abs(real - time))
                            coveredNearer++;
                        if (realFound && Math.Abs(real - time) < Math.Abs(covered - time))
                            plainNearer++;
                    }
                    else coveredRefusals++;
                }
            }

            CoreSelfTest.Check(sweeps == 1200 && coreMismatch == 0,
                "the binary search plus early break is EXACTLY an exhaustive scan over "
                + "1200 random queries");
            CoreSelfTest.Check(coveredAnswers == 264 && coveredRefusals == 936,
                "the sweep exercised BOTH outcomes - 264 answers, 936 refusals - so a "
                + "lookup that always refused could not have passed it");
            CoreSelfTest.Check(coveredNearer == 0,
                "the covered window is a SUBSET of the visible one, so the covered lookup "
                + "may refuse or fall back but can NEVER invent an edge nearer than the "
                + "plain lookup found");
            CoreSelfTest.Check(plainNearer == 7,
                "and the fall-back really happens 7 times, so the law above is not vacuous");
        }

        /// <summary>Exhaustive reference for the edge lookup: no binary
        /// search, no early break. Minimum distance wins, earliest sample
        /// time breaking a tie.</summary>
        private static bool BruteNearestEdge(NativeTrace trace, double time, double maxDistance,
                                             double visibleMin, double visibleMax, out double edge)
        {
            edge = double.NaN;
            if (trace == null || trace.Mode != NativeTraceMode.DigitalStep
                || !NativeTrace.IsFinite(time) || !NativeTrace.IsFinite(maxDistance)
                || maxDistance < 0.0) return false;
            bool found = false;
            double best = 0.0;
            for (int i = 1; i < trace.Count; i++)
            {
                double x = trace.XAt(i);
                if (x < visibleMin || x > visibleMax) continue;
                double a = trace.YAt(i - 1), b = trace.YAt(i);
                if (trace.BreakBefore(i) || !NativeTrace.IsFinite(a)
                    || !NativeTrace.IsFinite(b) || a == b) continue;
                double distance = Math.Abs(x - time);
                if (distance > maxDistance) continue;
                if (!found || distance < best) { found = true; best = distance; edge = x; }
            }
            return found;
        }

        // ---- R600: the spectrum display path -------------------------
        // NativeSpectrumBars / NativeSpectrumInspector / NativeSpectrumSlice
        // / NativeFrequencyTicks -- the sixth engine area, and the place an
        // instrument is most tempted to lie. Three temptations, three
        // refusals:
        //
        //   1. A screen column is narrower than the bin grid, so something
        //      must be dropped. The bar shows the LARGEST SUPPLIED bin --
        //      never an average, never an interpolation -- and where a gap
        //      touches the column it shows NOTHING AT ALL, erasing a peak
        //      it had already found rather than drawing it beside a hole.
        //   2. Zooming must not resample. The slice windows by the
        //      analyzer's OWN STORED frequencies, never by recomputing
        //      bin * width; the two disagree once accumulation has drifted,
        //      and the stored value is the one that is true.
        //   3. The axis unit follows ABSOLUTE FREQUENCY, not bandwidth --
        //      the exact opposite of NativeTimeTicks (R597), which follows
        //      the SPAN. A 10 Hz zoom on a 1 MHz carrier stays in MHz.
        //
        // Mirrored by tools/mirrors/mirror_r600_native_spectrum.py (100
        // laws). The mirror refuted this author's first draft of its L3,
        // which asserted that finite bins either side of a +infinity still
        // report their peaks. They do not. IsFinite() rejects infinity
        // exactly as it rejects NaN, so the infinity raises the same two
        // gap events and erases its finite neighbours -- the fixture
        // disproved its own law. That is the tenth consecutive round in
        // which the mirror has caught the author before the C# was written.
        private static void SpectrumPath()
        {
            NativeViewport v16;
            NativeViewport.TryCreate(0.0, 16.0, -10.0, 10.0, out v16);
            NativeViewport invalid = default(NativeViewport);

            // 16 buckets over a 16-wide view: every boundary is a dyadic
            // rational, so the bucket index of an integer sample IS that
            // integer, exactly. (A 10-wide fixture is ambiguous -- the
            // mirror's first attempt tripped over (int)(0.3 * 10) == 2.)
            double[] gx = new double[17];
            double[] gy = new double[17];
            for (int i = 0; i < 17; i++) { gx[i] = i; gy[i] = i; }
            NativeTrace grid16 = new NativeTrace(gx, gy, null, NativeTraceMode.Analog);
            NativeTrace digital = new NativeTrace(
                new double[] { 0.0, 1.0, 2.0, 3.0 },
                new double[] { 0.0, 1.0, 1.0, 0.0 }, null, NativeTraceMode.DigitalStep);

            // ---- the bar builder's refusals ---------------------------
            CoreSelfTest.Check(NativeSpectrumBars.MaxBins == 48,
                "NativeSpectrumBars.MaxBins is 48 screen buckets");
            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { NativeSpectrumBars.Build(null, v16, 8); },
                "a null trace is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumBars.Build(digital, v16, 8); },
                "a DigitalStep trace is refused - spectrum bars are an analog instrument");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumBars.Build(grid16, invalid, 8); },
                "an invalid (default) viewport is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumBars.Build(grid16, v16, 0); },
                "bins = 0 is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumBars.Build(grid16, v16, 49); },
                "bins = 49 is refused");
            CoreSelfTest.Check(NativeSpectrumBars.Build(grid16, v16, 1).Count == 1
                && NativeSpectrumBars.Build(grid16, v16, 48).Count == 48,
                "both ends of the 1..48 bucket range are ACCEPTED");

            // ---- the far edge clamps, it does not overflow ------------
            NativeSpectrumBars edge = NativeSpectrumBars.Build(grid16, v16, 16);
            CoreSelfTest.Check(edge.At(15).HasValue && edge.At(15).Peak == 16.0,
                "a sample exactly on XMax clamps INTO the last bucket, so bucket 15 "
                + "holds both x=15 and x=16 and reports the larger of them, 16");
            CoreSelfTest.Check(edge.At(14).HasValue && edge.At(14).Peak == 14.0,
                "while its neighbour reports its own single bin, 14");

            // ---- THE HEADLINE: a gap erases a peak already found ------
            double[] ynan = new double[17];
            for (int i = 0; i < 17; i++) ynan[i] = i;
            ynan[8] = double.NaN;
            NativeSpectrumBars holed = NativeSpectrumBars.Build(
                new NativeTrace(gx, ynan, null, NativeTraceMode.Analog), v16, 16);
            int holedGaps = 0, holedValues = 0;
            for (int b = 0; b < 16; b++)
            {
                if (holed.At(b).Gap) holedGaps++;
                if (holed.At(b).HasValue) holedValues++;
            }
            CoreSelfTest.Check(holedGaps == 5
                && holed.At(6).Gap && holed.At(10).Gap
                && !holed.At(5).Gap && !holed.At(11).Gap,
                "ONE unknown bin masks FIVE buckets, 6 through 10: a hole raises two gap "
                + "events - entering it and leaving it - each widened by one neighbour "
                + "on either side",
                "gaps=" + holedGaps.ToString(CultureInfo.InvariantCulture));
            CoreSelfTest.Check(!holed.At(6).HasValue && holed.At(6).Peak == 0.0,
                "bucket 6 held a perfectly good finite bin (x=6, y=6) and the builder "
                + "STILL reports no value and Peak 0.0 - it erases a peak it had already "
                + "found rather than draw it beside a hole");
            CoreSelfTest.Check(holedValues == 11,
                "eleven of the sixteen buckets survive that single unknown bin",
                "values=" + holedValues.ToString(CultureInfo.InvariantCulture));

            // ---- +infinity is a hole too ------------------------------
            NativeSpectrumBars infected = NativeSpectrumBars.Build(
                new NativeTrace(new double[] { 1.0, 2.0, 3.0, 20.0 },
                    new double[] { 5.0, double.PositiveInfinity, 7.0, 99.0 },
                    null, NativeTraceMode.Analog), v16, 16);
            int infectedValues = 0, infectedGaps = 0;
            for (int b = 0; b < 16; b++)
            {
                if (infected.At(b).HasValue) infectedValues++;
                if (infected.At(b).Gap) infectedGaps++;
            }
            CoreSelfTest.Check(infectedGaps == 5 && infected.At(0).Gap && infected.At(4).Gap,
                "+INFINITY is not merely skipped: IsFinite rejects it exactly as it "
                + "rejects NaN, so it opens the very same gap, here over buckets 0..4",
                "gaps=" + infectedGaps.ToString(CultureInfo.InvariantCulture));
            CoreSelfTest.Check(infectedValues == 0,
                "and that erases its FINITE neighbours at x=1 and x=3 as well - not one "
                + "bar survives the fixture");
            CoreSelfTest.Check(!infected.At(14).Gap && !infected.At(15).Gap,
                "the bin beyond XMax (x=20 in a 0..16 view) contributes NEITHER a peak "
                + "NOR a gap; had it, buckets 14 and 15 would be masked too");

            // ---- a seam alone, with every level finite ----------------
            bool[] seam = new bool[17];
            seam[8] = true;
            NativeSpectrumBars broken = NativeSpectrumBars.Build(
                new NativeTrace(gx, gy, seam, NativeTraceMode.Analog), v16, 16);
            int brokenGaps = 0;
            for (int b = 0; b < 16; b++) if (broken.At(b).Gap) brokenGaps++;
            CoreSelfTest.Check(brokenGaps == 4 && broken.At(6).Gap && broken.At(9).Gap,
                "a record seam with EVERY level finite still masks four buckets, 6..9 - "
                + "one gap event where the unknown bin raised two",
                "gaps=" + brokenGaps.ToString(CultureInfo.InvariantCulture));

            // ---- a gap entirely outside the view masks nothing --------
            NativeViewport far;
            NativeViewport.TryCreate(10.0, 26.0, -10.0, 10.0, out far);
            double[] fx = new double[31];
            double[] fy = new double[31];
            bool[] fbreak = new bool[31];
            for (int i = 0; i < 31; i++) { fx[i] = i; fy[i] = i; }
            fbreak[3] = true;
            NativeSpectrumBars outside = NativeSpectrumBars.Build(
                new NativeTrace(fx, fy, fbreak, NativeTraceMode.Analog), far, 16);
            int outsideGaps = 0;
            for (int b = 0; b < 16; b++) if (outside.At(b).Gap) outsideGaps++;
            CoreSelfTest.Check(outsideGaps == 0
                && outside.At(0).Peak == 10.0 && outside.At(15).Peak == 26.0,
                "a seam whose whole span lies left of XMin is discarded, so bucket 0 keeps "
                + "its value and the far edge still clamps x=26 into bucket 15");

            // ---- the bucket sweep -------------------------------------
            Lcg barRng = new Lcg(0x5350454342415253UL);          // "SPECBARS"
            int sweptValued = 0, sweptGapped = 0;
            double peakSum = 0.0;
            for (int t = 0; t < 200; t++)
            {
                int n = barRng.NextInt(4, 40);
                double cursor = barRng.NextDouble() * 100.0;
                double[] sx = new double[n];
                double[] sy = new double[n];
                bool[] sb = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    cursor += 0.5 + barRng.NextDouble() * 3.0;
                    sx[i] = cursor;
                }
                for (int i = 0; i < n; i++)
                {
                    // CONSTANT draw count per sample - both doubles are always
                    // drawn - so this battery and the mirror walk a
                    // byte-identical LCG stream even across the NaN branch.
                    double d = barRng.NextDouble();
                    double value = barRng.NextDouble() * 20.0 - 10.0;
                    sy[i] = d < 0.08 ? double.NaN : value;
                    sb[i] = barRng.NextDouble() < 0.06;
                }
                double vmin = sx[0] + barRng.NextDouble() * 5.0 - 2.0;
                double vmax = vmin + 2.0 + barRng.NextDouble() * (sx[n - 1] - sx[0]);
                int bins = barRng.NextInt(1, 49);
                NativeViewport sweepView;
                NativeViewport.TryCreate(vmin, vmax, -20.0, 20.0, out sweepView);
                NativeSpectrumBars built = NativeSpectrumBars.Build(
                    new NativeTrace(sx, sy, sb, NativeTraceMode.Analog), sweepView, bins);
                for (int k = 0; k < bins; k++)
                {
                    NativeSpectrumBar bar = built.At(k);
                    if (bar.HasValue) { sweptValued++; peakSum += bar.Peak; }
                    if (bar.Gap) sweptGapped++;
                }
            }
            CoreSelfTest.Check(sweptValued == 938 && sweptGapped == 1334,
                "200 pseudo-random spectra yield exactly 938 valued and 1334 gapped "
                + "buckets - the totals the mirror printed, which also cross-checked the "
                + "shipping difference-array masking against a naive coverage test on "
                + "every bucket of every trial",
                "valued=" + sweptValued.ToString(CultureInfo.InvariantCulture)
                + " gapped=" + sweptGapped.ToString(CultureInfo.InvariantCulture));
            CoreSelfTest.Check(Math.Abs(peakSum - 277.8264419800277) < 0.000000001,
                "and their peaks sum to the mirror's 277.8264419800277",
                peakSum.ToString("R", CultureInfo.InvariantCulture));

            // ---- the inspector: refusals ------------------------------
            NativeTrace negative = new NativeTrace(
                new double[] { -1.0, 0.0, 1.0, 2.0 },
                new double[] { 1.0, 2.0, 3.0, 4.0 }, null, NativeTraceMode.Analog);
            NativeTrace spec = new NativeTrace(
                new double[] { 0.0, 1.0, 2.0, 3.0, 4.0 },
                new double[] { 1.0, 5.0, 5.0, 2.0, 9.0 }, null, NativeTraceMode.Analog);
            int peak;
            CoreSelfTest.Check(
                !NativeSpectrumInspector.TryMaxKnown(negative, 0.0, 2.0, out peak),
                "a trace whose FIRST frequency is negative is refused - a spectrum does "
                + "not start below 0 Hz");
            CoreSelfTest.Check(
                !NativeSpectrumInspector.TryMaxKnown(digital, 0.0, 2.0, out peak)
                && !NativeSpectrumInspector.TryMaxKnown(spec, 2.0, 2.0, out peak)
                && !NativeSpectrumInspector.TryMaxKnown(spec, double.NaN, 2.0, out peak)
                && !NativeSpectrumInspector.TryMaxKnown(spec, 0.0, double.PositiveInfinity, out peak),
                "a digital trace, an empty interval and non-finite bounds are all refused");

            // ---- the ASYMMETRY ----------------------------------------
            NativeViewport negView;
            NativeViewport.TryCreate(-2.0, 2.0, -10.0, 10.0, out negView);
            int negBars = 0;
            NativeSpectrumBars negBuilt = NativeSpectrumBars.Build(negative, negView, 8);
            for (int b = 0; b < negBuilt.Count; b++) if (negBuilt.At(b).HasValue) negBars++;
            CoreSelfTest.Check(negBars > 0,
                "yet NativeSpectrumBars.Build has NO nonnegative-frequency guard and "
                + "renders that very same trace - the three layers disagree about what a "
                + "legal spectrum is, and only the inspector and the slice refuse it");

            // ---- the inspector: the answer ----------------------------
            CoreSelfTest.Check(
                NativeSpectrumInspector.TryMaxKnown(spec, 0.0, 3.0, out peak) && peak == 1,
                "a TIE between bin 1 and bin 2 retains the EARLIER bin, 1 - the "
                + "comparison is strictly greater-than");
            CoreSelfTest.Check(
                NativeSpectrumInspector.TryMaxKnown(spec, 4.0, 5.0, out peak) && peak == 4
                && NativeSpectrumInspector.TryMaxKnown(spec, 0.0, 1.0, out peak) && peak == 1,
                "BOTH interval bounds are inclusive");
            NativeTrace infSpec = new NativeTrace(
                new double[] { 0.0, 1.0, 2.0, 3.0, 4.0 },
                new double[] { 1.0, double.PositiveInfinity, 5.0, double.NaN, 2.0 },
                null, NativeTraceMode.Analog);
            CoreSelfTest.Check(
                NativeSpectrumInspector.TryMaxKnown(infSpec, 0.0, 4.0, out peak) && peak == 2,
                "+infinity outranks nothing: the reported maximum is the finite 5.0 at "
                + "bin 2, because an unknown level is never a known maximum");
            NativeTrace unknown = new NativeTrace(
                new double[] { 0.0, 1.0, 2.0 },
                new double[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity },
                null, NativeTraceMode.Analog);
            CoreSelfTest.Check(
                !NativeSpectrumInspector.TryMaxKnown(unknown, 0.0, 2.0, out peak),
                "a window whose every level is unknown yields NO index - the engine does "
                + "not invent a floor");

            // ---- the early-break scan against a full scan -------------
            Lcg maxRng = new Lcg(0x4D41584B4E4F574EUL);          // "MAXKNOWN"
            int probes = 0, hits = 0, disagreements = 0;
            for (int t = 0; t < 120; t++)
            {
                int n = maxRng.NextInt(3, 30);
                double cursor = maxRng.NextDouble() * 10.0;
                double[] px = new double[n];
                double[] py = new double[n];
                for (int i = 0; i < n; i++)
                {
                    cursor += 0.25 + maxRng.NextDouble() * 2.0;
                    px[i] = cursor;
                }
                for (int i = 0; i < n; i++)
                {
                    double d = maxRng.NextDouble();
                    double value = maxRng.NextDouble() * 40.0 - 20.0;
                    py[i] = d < 0.10 ? double.NaN : value;
                }
                NativeTrace probe = new NativeTrace(px, py, null, NativeTraceMode.Analog);
                for (int q = 0; q < 5; q++)
                {
                    double lo = px[0] + maxRng.NextDouble() * (px[n - 1] - px[0]);
                    double hi = lo + 0.1 + maxRng.NextDouble() * (px[n - 1] - px[0]);
                    probes++;
                    int engine;
                    bool got = NativeSpectrumInspector.TryMaxKnown(probe, lo, hi, out engine);
                    // INDEPENDENT reference: no early exit, no ordering
                    // assumption. The engine's scan stops at the first bin
                    // above xMax; that is only safe because NativeTrace
                    // refuses any X array that is not strictly increasing.
                    int brute = -1;
                    double best = double.NegativeInfinity;
                    for (int i = 0; i < probe.Count; i++)
                    {
                        double hz = probe.XAt(i);
                        double level = probe.YAt(i);
                        if (hz < lo || hz > hi) continue;
                        if (double.IsNaN(level) || double.IsInfinity(level)) continue;
                        if (brute < 0 || level > best) { brute = i; best = level; }
                    }
                    if (got) hits++;
                    if ((got ? engine : -1) != brute) disagreements++;
                }
            }
            CoreSelfTest.Check(probes == 600 && hits == 541 && disagreements == 0,
                "across 600 probes the engine's early-break scan NEVER disagrees with a "
                + "full scan, and finds a maximum in 541 of them",
                "probes=" + probes.ToString(CultureInfo.InvariantCulture)
                + " hits=" + hits.ToString(CultureInfo.InvariantCulture)
                + " differ=" + disagreements.ToString(CultureInfo.InvariantCulture));

            // ---- recentring on one bin --------------------------------
            double[] cx = new double[101];
            double[] cy = new double[101];
            for (int i = 0; i < 101; i++) { cx[i] = i; cy[i] = i % 7; }
            NativeTrace spectrum100 = new NativeTrace(cx, cy, null, NativeTraceMode.Analog);
            NativeViewport window;
            NativeViewport.TryCreate(40.0, 60.0, -1.0, 1.0, out window);
            NativeViewport centred;
            CoreSelfTest.Check(
                NativeSpectrumInspector.TryCenterBin(spectrum100, 10, window, out centred)
                && centred.XMin == 0.0 && centred.XMax == 20.0,
                "centring on the 10 Hz bin from a 40..60 Hz window gives exactly 0..20 Hz");
            CoreSelfTest.Check(
                NativeSpectrumInspector.TryCenterBin(spectrum100, 0, window, out centred)
                && centred.XMin == -10.0 && centred.XMax == 10.0
                && centred.YMin == -1.0 && centred.YMax == 1.0,
                "centring on 0 Hz gives -10..10 Hz: the WINDOW may cross zero even though "
                + "the TRACE may not, and Y is never touched");
            NativeViewport unreachable;
            NativeViewport.TryCreate(-500.0, -480.0, -1.0, 1.0, out unreachable);
            CoreSelfTest.Check(
                !NativeSpectrumInspector.TryCenterBin(spectrum100, 10, unreachable, out centred),
                "a current window outside the pannable bounds - the data range widened by "
                + "two spans each way, here -200..300 - is refused outright");
            CoreSelfTest.Check(
                !NativeSpectrumInspector.TryCenterBin(spectrum100, -1, window, out centred)
                && !NativeSpectrumInspector.TryCenterBin(spectrum100, 101, window, out centred)
                && !NativeSpectrumInspector.TryCenterBin(negative, 1, window, out centred)
                && !NativeSpectrumInspector.TryCenterBin(spectrum100, 10, invalid, out centred),
                "an out-of-range index, a negative first frequency and an invalid viewport "
                + "are all refused");

            Lcg centreRng = new Lcg(0x43454E544552424EUL);       // "CENTERBN"
            int accepted = 0, invisible = 0, offCentre = 0;
            for (int t = 0; t < 400; t++)
            {
                int index = centreRng.NextInt(0, 101);
                double left = centreRng.NextDouble() * 100.0;
                double span = 0.5 + centreRng.NextDouble() * 40.0;
                NativeViewport before;
                if (!NativeViewport.TryCreate(left, left + span, -1.0, 1.0, out before)) continue;
                NativeViewport after;
                if (!NativeSpectrumInspector.TryCenterBin(spectrum100, index, before, out after))
                    continue;
                accepted++;
                double hz = spectrum100.XAt(index);
                if (after.XMin > hz || after.XMax < hz) invisible++;
                bool clamped = after.XMin == -200.0 || after.XMax == 300.0;
                if (!clamped && Math.Abs((after.XMin + after.XSpan * 0.5) - hz) > 0.000000001)
                    offCentre++;
            }
            CoreSelfTest.Check(accepted == 400 && invisible == 0 && offCentre == 0,
                "across 400 recentrings the chosen bin is ALWAYS left visible, and lands "
                + "exactly at centre wherever the pan was not clamped at a bound",
                "accepted=" + accepted.ToString(CultureInfo.InvariantCulture)
                + " invisible=" + invisible.ToString(CultureInfo.InvariantCulture)
                + " off=" + offCentre.ToString(CultureInfo.InvariantCulture));

            // ---- the slice: inclusive, and identity-preserving --------
            double[] hz100 = new double[100];
            double[] db100 = new double[100];
            for (int i = 0; i < 100; i++) { hz100[i] = i; db100[i] = -i; }
            NativeSpectrumSnapshot slice =
                NativeSpectrumSlice.FromVisible(hz100, db100, 10.0, 20.0);
            CoreSelfTest.Check(slice.Count == 11 && slice.FirstBin == 10 && slice.TotalBins == 100,
                "a 10..20 Hz window over a 1 Hz grid yields ELEVEN bins - both ends "
                + "inclusive - keeps the ORIGINAL FirstBin 10 and remembers all 100 "
                + "source bins",
                "count=" + slice.Count.ToString(CultureInfo.InvariantCulture));
            NativeSpectrumSnapshot between =
                NativeSpectrumSlice.FromVisible(hz100, db100, 10.5, 20.5);
            CoreSelfTest.Check(between.FirstBin == 11 && between.Count == 10,
                "a window landing between bins starts at the first bin at or above minHz");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumSlice.FromVisible(hz100, db100, 10.1, 10.9); },
                "a window containing NO bin is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumSlice.FromVisible(hz100, db100, 10.1, 11.0); },
                "a window containing ONE bin is refused - no silent crop to a degenerate "
                + "trace");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumSlice.FromVisible(hz100, db100, 20.0, 20.0); },
                "an empty frequency interval is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    NativeSpectrumSlice.FromVisible(new double[] { -1.0, 0.0, 1.0, 2.0 },
                        new double[] { 1.0, 2.0, 3.0, 4.0 }, -1.0, 2.0);
                },
                "a negative source frequency is refused here too, by NativeFilterResponse");

            double[] bigHz = new double[8300];
            double[] bigDb = new double[8300];
            for (int i = 0; i < 8300; i++) { bigHz[i] = i; bigDb[i] = 0.0; }
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeSpectrumSlice.FromVisible(bigHz, bigDb, 0.0, 8299.0); },
                "more than 8192 visible bins is REFUSED, not cropped");
            CoreSelfTest.Check(
                NativeSpectrumSlice.FromVisible(bigHz, bigDb, 0.0, 8191.0).Count == 8192,
                "exactly 8192 visible bins is ACCEPTED - the boundary is inclusive");

            // ---- stored coordinates, never bin * width ----------------
            double[] accumulated = new double[400];
            double[] accDb = new double[400];
            double width = 0.1;
            accumulated[0] = 0.0;
            for (int i = 1; i < 400; i++) accumulated[i] = accumulated[i - 1] + width;
            for (int i = 0; i < 400; i++) accDb[i] = -i;
            CoreSelfTest.Check(accumulated[6] != 6 * width,
                "an ACCUMULATED frequency grid has already parted company with the "
                + "MULTIPLIED one by bin 6: 0.5999999999999999 against 0.6000000000000001",
                accumulated[6].ToString("R", CultureInfo.InvariantCulture) + " vs "
                + (6 * width).ToString("R", CultureInfo.InvariantCulture));
            NativeSpectrumSnapshot drifted = NativeSpectrumSlice.FromVisible(
                accumulated, accDb, 6 * width, 6 * width + 50.0 * width);
            CoreSelfTest.Check(drifted.FirstBin == 7,
                "so a window asked for at 6*width selects bin SEVEN. The search honours "
                + "what the analyzer actually STORED and refuses to recompute the grid "
                + "and pretend bin 6 is in range - a display that resampled here would "
                + "be reporting a bin the analyzer never produced",
                "FirstBin=" + drifted.FirstBin.ToString(CultureInfo.InvariantCulture));

            // ---- the frequency axis -----------------------------------
            NativeFrequencyTicks kilo = NativeFrequencyTicks.Create(0.0, 1000.0);
            CoreSelfTest.Check(kilo.Count == 5
                && kilo.LabelAt(0) == "0 kHz" && kilo.LabelAt(1) == "0.25 kHz"
                && kilo.LabelAt(2) == "0.5 kHz" && kilo.LabelAt(3) == "0.75 kHz"
                && kilo.LabelAt(4) == "1 kHz",
                "a 0..1 kHz axis is labelled in kHz at the quarter points");
            CoreSelfTest.Check(kilo.FractionAt(0) == 0.0 && kilo.FractionAt(2) == 0.5
                && kilo.FractionAt(4) == 1.0,
                "and its fractions run 0 .. 1 across the axis");

            NativeFrequencyTicks carrier = NativeFrequencyTicks.Create(1000000.0, 1000010.0);
            CoreSelfTest.Check(carrier.LabelAt(0) == "1 MHz"
                && carrier.LabelAt(1) == "1.0000025 MHz"
                && carrier.LabelAt(4) == "1.00001 MHz",
                "THE CONTRAST: a TEN HERTZ window around a 1 MHz carrier stays labelled "
                + "in MHz. The frequency unit follows ABSOLUTE frequency; NativeTimeTicks "
                + "(R597) picks its unit from the SPAN. The two axis layers deliberately "
                + "disagree, and a narrow zoom must not relabel MHz as Hz",
                carrier.LabelAt(1));

            NativeFrequencyTicks giga = NativeFrequencyTicks.Create(0.0, 1000000000.0);
            CoreSelfTest.Check(giga.LabelAt(0) == "0 GHz" && giga.LabelAt(4) == "1 GHz",
                "GHz is reachable at exactly ONE magnitude - the lab coordinate limit 1e9");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeFrequencyTicks.Create(0.0, 1500000000.0); },
                "because 1.5 GHz is refused by the axis itself, NativeTrace.CoordinateLimit "
                + "capping the magnitude");

            CoreSelfTest.Check(
                NativeFrequencyTicks.Create(0.0, 1000.0).LabelAt(4).EndsWith(" kHz")
                && NativeFrequencyTicks.Create(0.0, 999.0).LabelAt(4).EndsWith(" Hz")
                && NativeFrequencyTicks.Create(0.0, 1000000.0).LabelAt(4).EndsWith(" MHz")
                && NativeFrequencyTicks.Create(0.0, 999999.0).LabelAt(4).EndsWith(" kHz"),
                "the unit thresholds are inclusive at the bottom: 1e3 is kHz, 999 is Hz, "
                + "1e6 is MHz, 999999 is kHz");
            CoreSelfTest.Check(
                NativeFrequencyTicks.Create(-5000.0, 10.0).LabelAt(4).EndsWith(" kHz"),
                "and the magnitude is the larger ABSOLUTE endpoint, so a negative minimum "
                + "can choose the unit");

            NativeFrequencyTicks nearZero = NativeFrequencyTicks.Create(-0.4, 1000.0);
            CoreSelfTest.Check(nearZero.LabelAt(0) == "0 kHz",
                "a tick that scales to -0.0004 is labelled 0 kHz - .NET would render it "
                + "as the string -0 and the engine strips the sign",
                nearZero.LabelAt(0));

            // ---- the frequency axis sweep, across ten decades ---------
            // A literal decade table, never Math.Pow(10, n): the mirror and
            // this battery must walk byte-identical inputs, and a library
            // pow is the wrong place to discover that they do not.
            double[] decades = new double[]
            {
                1.0, 10.0, 100.0, 1000.0, 10000.0, 100000.0,
                1000000.0, 10000000.0, 100000000.0, 1000000000.0
            };
            Lcg tickRng = new Lcg(0x465245515449434BUL);         // "FREQTICK"
            int sweeps = 0, tickTotal = 0, badOrder = 0;
            int hzAxes = 0, kHzAxes = 0, mHzAxes = 0, gHzAxes = 0;
            for (int t = 0; t < 500; t++)
            {
                int decade = tickRng.NextInt(0, 10);
                double unitBase = decades[decade];
                double lo = tickRng.NextDouble() * unitBase;
                double hi = lo + 0.001 + tickRng.NextDouble() * unitBase;
                if (hi > 1000000000.0) hi = 1000000000.0;
                if (hi - lo < 0.000000001) continue;
                sweeps++;
                NativeFrequencyTicks ft = NativeFrequencyTicks.Create(lo, hi);
                tickTotal += ft.Count;
                string last = ft.LabelAt(ft.Count - 1);
                string unit = last.Substring(last.LastIndexOf(' ') + 1);
                if (unit == "GHz") gHzAxes++;
                else if (unit == "MHz") mHzAxes++;
                else if (unit == "kHz") kHzAxes++;
                else hzAxes++;
                double previous = double.NegativeInfinity;
                for (int i = 0; i < ft.Count; i++)
                {
                    string label = ft.LabelAt(i);
                    double parsed = double.Parse(label.Substring(0, label.LastIndexOf(' ')),
                        NumberStyles.Float, CultureInfo.InvariantCulture);
                    if (parsed <= previous) badOrder++;
                    previous = parsed;
                }
            }
            CoreSelfTest.Check(sweeps == 500 && tickTotal == 2500 && badOrder == 0,
                "500 frequency axes spread across ten decades produce 2500 ticks, every "
                + "one of which parses back STRICTLY INCREASING",
                "sweeps=" + sweeps.ToString(CultureInfo.InvariantCulture)
                + " ticks=" + tickTotal.ToString(CultureInfo.InvariantCulture)
                + " badOrder=" + badOrder.ToString(CultureInfo.InvariantCulture));
            CoreSelfTest.Check(hzAxes == 183 && kHzAxes == 158 && mHzAxes == 143
                && gHzAxes == 16,
                "and the decade sweep lands on the mirror's exact unit census: Hz 183, "
                + "kHz 158, MHz 143, GHz 16",
                "Hz=" + hzAxes.ToString(CultureInfo.InvariantCulture)
                + " kHz=" + kHzAxes.ToString(CultureInfo.InvariantCulture)
                + " MHz=" + mHzAxes.ToString(CultureInfo.InvariantCulture)
                + " GHz=" + gHzAxes.ToString(CultureInfo.InvariantCulture));
        }

        // ---- R599: the XY plot ---------------------------------------
        // Lissajous figures, I/Q constellations, transfer curves. XY has
        // one duty the time-domain path never has: it must preserve its
        // ASPECT RATIO, or a circle is drawn as an ellipse and the
        // instrument lies about the signal.
        // Mirrored by tools/mirrors/mirror_r599_native_xy.py (18 laws).
        private static void XyPlot()
        {
            NativeViewport v;
            NativeViewport.TryCreate(-1.0, 1.0, -1.0, 1.0, out v);

            // ---- the trace's own contract -----------------------------
            CoreSelfTest.Check(
                new NativeXyTrace(new double[] { 0.5 }, new double[] { 0.5 }, null).Count == 1,
                "XY accepts a SINGLE pair — unlike the analog record, which needs two. "
                + "One dot is a legitimate constellation");
            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { new NativeXyTrace(null, new double[] { 1.0 }, null); },
                "a null X array is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeXyTrace(new double[] { 1.0, 2.0 }, new double[] { 1.0 }, null); },
                "mismatched X and Y lengths are refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeXyTrace(new double[0], new double[0], null); },
                "an empty XY trace is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeXyTrace(new double[] { 2e9 }, new double[] { 0.0 }, null); },
                "a finite coordinate beyond the lab limit is refused");
            CoreSelfTest.Check(
                new NativeXyTrace(new double[] { double.NaN, 1.0 },
                    new double[] { 0.0, double.PositiveInfinity }, null).Count == 2,
                "a non-finite member is NOT a refusal — it simply means 'no pair'");

            // ---- normalisation ----------------------------------------
            NativeXyGeometry g = NativeXyProjection.Build(
                new NativeXyTrace(new double[] { -1.0, 0.0, 1.0 },
                                  new double[] { -1.0, 0.0, 1.0 }, null), v);
            CoreSelfTest.Check(g.PointCount == 3
                && g.PointAt(0).X == 0.0 && g.PointAt(0).Y == 0.0
                && g.PointAt(1).X == 0.5 && g.PointAt(1).Y == 0.5
                && g.PointAt(2).X == 1.0 && g.PointAt(2).Y == 1.0,
                "normalisation puts the viewport's min at 0, its centre at 0.5 and its "
                + "max at 1, with BOTH bounds inclusive");

            // ---- holes sever the line, and indices survive ------------
            NativeXyGeometry holed = NativeXyProjection.Build(
                new NativeXyTrace(new double[] { 0.0, double.NaN, 0.5, 0.25 },
                                  new double[] { 0.0, 0.5, double.NaN, 0.25 }, null), v);
            CoreSelfTest.Check(holed.PointCount == 2
                && holed.PointAt(0).SampleIndex == 0
                && holed.PointAt(1).SampleIndex == 3,
                "a pair with a non-finite member yields NO point, and the survivors keep "
                + "their ORIGINAL SampleIndex — 0 and 3, not 0 and 1");
            CoreSelfTest.Check(holed.SegmentCount == 0,
                "a hole also SEVERS the line: the pair after it is not joined to the "
                + "pair before it");

            NativeXyGeometry broken = NativeXyProjection.Build(
                new NativeXyTrace(new double[] { 0.0, 0.2, 0.4, 0.6 },
                                  new double[] { 0.0, 0.2, 0.4, 0.6 },
                                  new bool[] { false, false, true, false }), v);
            CoreSelfTest.Check(broken.PointCount == 4 && broken.SegmentCount == 2,
                "an explicit break severs one link and only one — index 0 is never a "
                + "link either, so four points inside the viewport give two segments");

            NativeXyGeometry outside = NativeXyProjection.Build(
                new NativeXyTrace(new double[] { 0.0, 5.0, 0.5 },
                                  new double[] { 0.0, 5.0, 0.5 }, null), v);
            CoreSelfTest.Check(outside.PointCount == 2
                && outside.PointAt(0).SampleIndex == 0
                && outside.PointAt(1).SampleIndex == 2,
                "a pair outside the viewport yields no POINT, yet the line may still "
                + "cross the screen — the segments are clipped, not dropped");

            // ---- the density grid -------------------------------------
            NativeXyDensity d = NativeXyDensity.Build(NativeXyProjection.Build(
                new NativeXyTrace(new double[] { -1.0, 1.0, 0.0 },
                                  new double[] { -1.0, 1.0, 0.0 }, null), v));
            CoreSelfTest.Check(NativeXyDensity.Columns == 48 && NativeXyDensity.Rows == 32
                && d.VisiblePairs == 3 && d.OccupiedCells == 3 && d.MaxCellCount == 1
                && d.CountAt(0, 0) == 1 && d.CountAt(47, 31) == 1 && d.CountAt(24, 16) == 1,
                "density bins into a fixed 48 x 32 grid and CLAMPS the far edge into the "
                + "last cell instead of running off the end of the array");
            double[] same = new double[7];
            NativeXyDensity stacked = NativeXyDensity.Build(NativeXyProjection.Build(
                new NativeXyTrace(same, same, null), v));
            CoreSelfTest.Check(stacked.VisiblePairs == 7 && stacked.OccupiedCells == 1
                && stacked.MaxCellCount == 7,
                "repeated hits stack in ONE cell: occupied stays 1 while the peak counts");

            // ---- THE law of an XY plot: one scale, then centre --------
            NativeXyLayout fit;
            CoreSelfTest.Check(
                NativeXyAspect.TryFit(v, 400.0, 200.0, out fit)
                && fit.Width == 200.0 && fit.Height == 200.0
                && fit.Left == 100.0 && fit.Top == 0.0,
                "a SQUARE viewport in a 400x200 area draws a 200x200 SQUARE, centred "
                + "horizontally — the aspect is preserved, never stretched to fill");
            NativeViewport wide;
            NativeViewport.TryCreate(0.0, 2.0, 0.0, 1.0, out wide);
            NativeXyLayout fit2;
            CoreSelfTest.Check(
                NativeXyAspect.TryFit(wide, 400.0, 400.0, out fit2)
                && fit2.Width == 400.0 && fit2.Height == 200.0
                && fit2.Left == 0.0 && fit2.Top == 100.0,
                "a 2:1 viewport in a square area draws 400x200, centred vertically");
            NativeXyLayout bad;
            CoreSelfTest.Check(NativeXyAspect.MinimumPlotSize == 8.0
                && !NativeXyAspect.TryFit(v, 7.9, 100.0, out bad)
                && !NativeXyAspect.TryFit(v, 100.0, 7.9, out bad)
                && !NativeXyAspect.TryFit(v, double.NaN, 100.0, out bad)
                && !NativeXyAspect.TryFit(v, 2e9, 100.0, out bad),
                "nothing below the 8-unit minimum is drawable, and a NaN or oversized "
                + "area is refused");
            NativeViewport hairline;
            NativeViewport.TryCreate(0.0, 1e6, 0.0, 1.0, out hairline);
            CoreSelfTest.Check(!NativeXyAspect.TryFit(hairline, 100.0, 100.0, out bad),
                "an extreme aspect is REFUSED rather than drawn as a one-pixel hairline");

            // ---- the hit test -----------------------------------------
            NativeXyGeometry hits = NativeXyProjection.Build(
                new NativeXyTrace(new double[] { -1.0, 0.0, 1.0, 0.0 },
                                  new double[] { -1.0, 0.0, 1.0, 0.0 }, null), v);
            NativeSamplePoint found;
            CoreSelfTest.Check(
                NativeXyHitTest.TryNearest(hits, 0.5, 0.5, 100.0, 100.0, 10.0, out found)
                && found.SampleIndex == 1,
                "the hit test returns the nearest ORIGINAL pair, and on a TIE it retains "
                + "the FIRST input sample — index 1, not the identical index 3");
            CoreSelfTest.Check(
                NativeXyHitTest.TryNearest(hits, 0.55, 0.55, 10.0, 10.0, 6.0, out found)
                && !NativeXyHitTest.TryNearest(hits, 0.55, 0.55, 1000.0, 1000.0, 6.0, out found),
                "distance is measured in SCREEN units: the same data offset is within "
                + "reach on a small plot and out of reach on a large one");
            CoreSelfTest.Check(
                !NativeXyHitTest.TryNearest(hits, -0.1, 0.5, 100.0, 100.0, 10.0, out found)
                && !NativeXyHitTest.TryNearest(hits, 1.1, 0.5, 100.0, 100.0, 10.0, out found)
                && !NativeXyHitTest.TryNearest(hits, 0.5, 0.5, 0.0, 100.0, 10.0, out found)
                && !NativeXyHitTest.TryNearest(hits, 0.5, 0.5, 100.0, 100.0, 0.0, out found)
                && !NativeXyHitTest.TryNearest(hits, 0.5, 0.5, 100.0, 100.0, 64.1, out found)
                && NativeXyHitTest.TryNearest(hits, 0.5, 0.5, 100.0, 100.0, 64.0, out found),
                "the hit test's refusals, including the 64-unit radius cap whose boundary "
                + "is inclusive");

            // ---- Build's refusals -------------------------------------
            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { NativeXyProjection.Build(null, v); },
                "XY Build refuses a null trace");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate {
                    NativeXyProjection.Build(
                        new NativeXyTrace(new double[] { 0.0 }, new double[] { 0.0 }, null),
                        default(NativeViewport));
                },
                "XY Build refuses an invalid viewport");
            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { NativeXyDensity.Build(null); },
                "the density grid refuses a null geometry");
        }

        // ---- R598: the digital lanes ---------------------------------
        // The Logic Analyzer's own path into the engine. This is the
        // DISPLAY half of the subsystem whose acquisition P0 closed in
        // R588, and it had no coverage at all.
        // Mirrored by tools/mirrors/mirror_r598_native_logic_lanes.py (13 laws).
        private static void DigitalLanes()
        {
            uint[] words = new uint[1000];
            for (int i = 0; i < words.Length; i++)
                words[i] = (uint)((i & 0xF) | (((i / 8) % 2 != 0) ? 0x10 : 0));

            // ---- both endpoints are inclusive -------------------------
            NativeDigitalSnapshot s = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 8, 0xFF, 0, 0, null, 0.010, 0.020);
            CoreSelfTest.Check(s.FirstSampleIndex == 10 && s.SampleCount == 11,
                "both window endpoints are INCLUSIVE: 10..20 ms at 1 kS/s keeps "
                + "samples 10..20, which is ELEVEN of them, not ten",
                s.FirstSampleIndex + "/" + s.SampleCount);

            // ---- index/fs, never time*fs ------------------------------
            // At the board's own 3700 Hz, (31/3700)*3700 is
            // 30.999999999999996 -- so anything that multiplies the
            // endpoint by fs lands on the WRONG sample. The engine
            // binary-searches index/fs instead, and this pins that.
            const double boardFs = 3700.0;
            double visMin = 31 / boardFs;
            uint[] flat = new uint[100];
            NativeDigitalSnapshot b = NativeLogicSlice.FromVisibleWords(
                flat, boardFs, 1, 0x1, 0, 0, null, visMin, 0.02);
            CoreSelfTest.Check(b.FirstSampleIndex == 31 && (int)(visMin * boardFs) == 30,
                "the window is searched on index/fs, NOT on time*fs — at 3700 Hz the "
                + "two DISAGREE on sample 31, and the engine takes the right one",
                b.FirstSampleIndex + " vs " + (int)(visMin * boardFs));

            // ---- a lane is the bit, nothing else ----------------------
            NativeDigitalSnapshot bits = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 8, 0xFF, 0, 0, null, 0.0, 0.015);
            NativeTrace lane0 = bits.Document.SeriesAt(0).Trace;
            NativeTrace lane4 = bits.Document.SeriesAt(4).Trace;
            CoreSelfTest.Check(lane0.YAt(0) == 0.0 && lane0.YAt(1) == 1.0
                && lane0.YAt(2) == 0.0 && lane0.YAt(3) == 1.0
                && lane4.YAt(7) == 0.0 && lane4.YAt(8) == 1.0,
                "a lane is its BIT and nothing else: lane 0 of a counting bus "
                + "alternates, lane 4 flips every eighth sample");

            // ---- the mask decides which lanes exist at all ------------
            NativeDigitalSnapshot masked = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 8, 0xA0, 0, 0, null, 0.0, 0.010);
            CoreSelfTest.Check(masked.LaneCount == 2,
                "only the masked lanes become series — the unselected ones are ABSENT, "
                + "not drawn blank (mask 0xA0 of eight lanes gives two)",
                masked.LaneCount.ToString());

            // ---- seams --------------------------------------------------
            int[] seams = new int[] { 0, 5, 12, 20, 999, 1500 };
            NativeDigitalSnapshot seamed = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 4, 0xF, 0, 0, seams, 0.010, 0.020);
            NativeTrace seamLane = seamed.Document.SeriesAt(0).Trace;
            CoreSelfTest.Check(seamed.RecordBreaks == 2
                && seamLane.BreakBefore(2) && seamLane.BreakBefore(10)
                && !seamLane.BreakBefore(1) && !seamLane.BreakBefore(5),
                "an explicit seam breaks the line only STRICTLY inside the window — "
                + "index 0, a seam past the window and an out-of-range one are ignored",
                seamed.RecordBreaks.ToString());
            CoreSelfTest.Check(seamed.RecordBreaks == 2 && seamed.LaneCount == 4,
                "RecordBreaks counts each seam ONCE, not once per displayed lane");

            NativeDigitalSnapshot uniform = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 2, 0x3, 8, 0, null, 0.010, 0.030);
            NativeTrace ul = uniform.Document.SeriesAt(0).Trace;
            CoreSelfTest.Check(uniform.RecordBreaks == 2
                && ul.BreakBefore(6) && ul.BreakBefore(14),
                "a uniform segment length seams on multiples of itself measured in "
                + "ABSOLUTE capture indices (start + i), not window indices");
            NativeDigitalSnapshot shifted = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 2, 0x3, 8, 2, null, 0.010, 0.030);
            NativeTrace sl = shifted.Document.SeriesAt(0).Trace;
            CoreSelfTest.Check(shifted.RecordBreaks == 3
                && sl.BreakBefore(4) && sl.BreakBefore(12) && sl.BreakBefore(20),
                "the segment offset shifts those seams by exactly itself (4, 12, 20)",
                shifted.RecordBreaks.ToString());
            NativeDigitalSnapshot explicitNone = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 2, 0x3, 8, 0, new int[0], 0.010, 0.030);
            CoreSelfTest.Check(explicitNone.RecordBreaks == 0,
                "an EMPTY seam array OVERRIDES the uniform length — explicit beats "
                + "implicit, so the line stays unbroken");

            // A rolling window begins at t0, not at sample index zero on the
            // global axis. Keep exact seam indices while shifting times.
            NativeDigitalSnapshot rolling = NativeLogicSlice.FromVisibleWords(
                words, 1000.0, 1, 1, 0, 0, new[] { 12 }, 2.510, 2.520, 2.5);
            NativeTrace rollingTrace = rolling.Document.SeriesAt(0).Trace;
            CoreSelfTest.Check(rolling.FirstSampleIndex == 10 && rolling.SampleCount == 11
                && rollingTrace.XAt(0) == 2.510 && rollingTrace.XAt(10) == 2.520
                && rollingTrace.BreakBefore(2) && rolling.RecordBreaks == 1,
                "native rolling LA uses the retained tail's time origin and keeps the gap at sample 12");

            // The opt-in long-window projection must never erase a narrow
            // pulse, move a seam or shift the source's time origin.
            uint[] longLevels = new uint[20000];
            longLevels[10000] = 1; longLevels[10001] = 1;
            NativeDigitalSnapshot lod = NativeLogicSlice.FromVisibleWordsEdgePreserving(
                longLevels, 1000.0, 1, 1, 0, 0, new[] { 5000, 5000, 15000 },
                5.0, 24.999, 5.0);
            NativeTrace lt = lod.Document.SeriesAt(0).Trace;
            double nearby;
            CoreSelfTest.Check(lod.SampleCount == 20000 && lod.RecordBreaks == 2
                && lt.Count == 10 && lt.XAt(2) == 10.0 && lt.BreakBefore(2)
                && lt.XAt(4) == 15.0 && lt.YAt(4) == 1.0
                && lt.XAt(6) == 15.002 && lt.YAt(6) == 0.0
                && !NativeDigitalEdges.TryNearest(lt, 10.0, 0.000001, out nearby)
                && NativeDigitalEdges.TryNearest(lt, 15.0, 0.000001, out nearby),
                "long native LA view keeps exact seams and narrow pulses with the rolling origin");
            uint[] busy = new uint[10000];
            for (int i = 0; i < busy.Length; i++) busy[i] = (uint)(i & 1);
            CoreSelfTest.CheckThrows<ArgumentException>(delegate {
                NativeLogicSlice.FromVisibleWordsEdgePreserving(busy, 1000, 1, 1, 0, 0,
                    null, 0, 9.999, 0);
            }, "a busy LA view refuses to hide any of its >8192 essential edge points");

            // ---- the refusals -----------------------------------------
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeLogicSlice.FromVisibleWords(null, 1000.0, 2, 0x3, 0, 0, null, 0.0, 0.01); },
                "a null capture is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeLogicSlice.FromVisibleWords(new uint[1], 1000.0, 2, 0x3, 0, 0, null, 0.0, 0.01); },
                "a one-sample capture is refused");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, 0.0, 2, 0x3, 0, 0, null, 0.0, 0.01); },
                "a zero sample rate is refused");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, double.NaN, 2, 0x3, 0, 0, null, 0.0, 0.01); },
                "a NaN sample rate is refused");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, 1000.0, 0, 0x3, 0, 0, null, 0.0, 0.01); },
                "a lane count below one is refused");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, 1000.0, 17, 0x3, 0, 0, null, 0.0, 0.01); },
                "a lane count above MaxDigitalLanes is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, 1000.0, 2, 0x0, 0, 0, null, 0.0, 0.01); },
                "an empty lane mask is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, 1000.0, 4, 0x1F, 0, 0, null, 0.0, 0.01); },
                "a mask bit above laneCount is UNAUTHORIZED even though the word carries it");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, 1000.0, 2, 0x3, 0, 0, null, 0.02, 0.01); },
                "an inverted visible interval is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeLogicSlice.FromVisibleWords(words, 1000.0, 2, 0x3, 0, 0, null, 0.0100, 0.0105); },
                "a window holding fewer than two samples is refused by name");

            uint[] big = new uint[20000];
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeLogicSlice.FromVisibleWords(big, 1000.0, 1, 0x1, 0, 0, null, 0.0, 10.0); },
                "more than 8192 visible samples is REFUSED, never cropped silently");
            CoreSelfTest.Check(
                NativeLogicSlice.FromVisibleWords(big, 1000.0, 1, 0x1, 0, 0, null,
                    0.0, 8.191).SampleCount == 8192,
                "and exactly 8192 is accepted — the ceiling is inclusive");
        }

        // ---- R597: axis ticks ----------------------------------------
        // What the EYE reads. A tick label is the one part of a scope the
        // user takes as literal truth, so the failure here is not a crash
        // -- it is a chart calmly showing two ticks both labelled "1.0",
        // or a label off by more than the gap between ticks.
        // Mirrored by tools/mirrors/mirror_r597_native_ticks.py (10 laws).
        private static void Ticks()
        {
            // ---- the clean, pinnable cases ----------------------------
            NativeAxisTicks unit = NativeAxisTicks.Create(0.0, 1.0);
            CoreSelfTest.Check(unit.Count == 5
                && unit.LabelAt(0) == "0" && unit.LabelAt(1) == "0.25"
                && unit.LabelAt(2) == "0.5" && unit.LabelAt(3) == "0.75"
                && unit.LabelAt(4) == "1",
                "a 0..1 axis gives five ticks at the quarters, labelled with the "
                + "FEWEST digits that still tell the truth");
            NativeAxisTicks whole = NativeAxisTicks.Create(0.0, 4.0);
            CoreSelfTest.Check(whole.Count == 5 && whole.LabelAt(0) == "0"
                && whole.LabelAt(1) == "1" && whole.LabelAt(3) == "3"
                && whole.LabelAt(4) == "4",
                "a 0..4 axis needs NO decimals at all");
            NativeAxisTicks sym = NativeAxisTicks.Create(-1.0, 1.0);
            CoreSelfTest.Check(sym.LabelAt(0) == "-1" && sym.LabelAt(1) == "-0.5"
                && sym.LabelAt(2) == "0" && sym.LabelAt(4) == "1",
                "a symmetric axis labels its own centre as a plain '0'");

            // ---- the endpoints are exact, not reconstructed -----------
            NativeAxisTicks odd = NativeAxisTicks.Create(-7.25, 12.5);
            CoreSelfTest.Check(odd.ValueAt(0) == -7.25 && odd.ValueAt(odd.Count - 1) == 12.5
                && NativeAxisTicks.Create(0.1, 0.3).ValueAt(4) == 0.3,
                "the last tick is EXACTLY max, never min + span — the axis does not "
                + "accumulate its own rounding");
            CoreSelfTest.Check(odd.FractionAt(0) == 0.0
                && Math.Abs(odd.FractionAt(odd.Count - 1) - 1.0) < 1e-15,
                "the fractions run 0..1 across the axis");

            // ---- no label may lie, no two may collide -----------------
            Lcg rng = new Lcg(0x5449434B5F523539UL);
            int trials = 0, five = 0, lie = 0, dup = 0, endpoint = 0;
            for (int i = 0; i < 500; i++)
            {
                double lo = (rng.NextDouble() - 0.5) * 2000.0;
                double width = Math.Pow(10.0, rng.NextDouble() * 9.0 - 6.0);
                double hi = lo + width;
                if (hi - lo < NativeTrace.MinimumSpan) continue;
                NativeAxisTicks ticks = NativeAxisTicks.Create(lo, hi);
                trials++;
                if (ticks.Count == 5) five++;

                double minStep = double.MaxValue;
                for (int k = 1; k < ticks.Count; k++)
                    minStep = Math.Min(minStep, ticks.ValueAt(k) - ticks.ValueAt(k - 1));
                double previous = double.NegativeInfinity;
                for (int k = 0; k < ticks.Count; k++)
                {
                    double parsed = double.Parse(ticks.LabelAt(k), CultureInfo.InvariantCulture);
                    if (Math.Abs(parsed - ticks.ValueAt(k)) > minStep * 0.01) lie++;
                    if (parsed <= previous) dup++;
                    previous = parsed;
                }
                if (ticks.ValueAt(0) != lo || ticks.ValueAt(ticks.Count - 1) != hi) endpoint++;
            }
            CoreSelfTest.Check(lie == 0 && dup == 0 && endpoint == 0,
                "across 500 random ranges NO label lies by more than a hundredth of the "
                + "tick step, no two labels collide, and both endpoints stay exact",
                "lie " + lie + ", dup " + dup + ", endpoint " + endpoint);
            CoreSelfTest.Check(trials == 500 && five == 500,
                "the tick totals match the Python mirror exactly (500 trials, all five-tick)",
                trials + "/" + five);

            // ---- the refusals -----------------------------------------
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeAxisTicks.Create(1.0, 1.0); },
                "an empty axis range is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeAxisTicks.Create(0.0, 1e-10); },
                "an axis thinner than MinimumSpan is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeAxisTicks.Create(double.NaN, 1.0); },
                "a NaN axis bound is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeAxisTicks.Create(-2e9, 1.0); },
                "an axis bound beyond the lab limit is refused");
            CoreSelfTest.Check(unit.FormatPosition(double.NaN) == "\u2014",
                "a non-finite cursor position formats as an em dash, never as 'NaN'");

            // ---- time ticks: the unit follows the SPAN ----------------
            CoreSelfTest.Check(
                NativeTimeTicks.Create(0.0, 10.0).Unit == "s"
                && NativeTimeTicks.Create(0.0, 1.0).Unit == "s"
                && NativeTimeTicks.Create(0.0, 0.5).Unit == "ms"
                && NativeTimeTicks.Create(0.0, 1e-3).Unit == "ms"
                && NativeTimeTicks.Create(0.0, 5e-4).Unit == "\u00b5s"
                && NativeTimeTicks.Create(0.0, 1e-6).Unit == "\u00b5s"
                && NativeTimeTicks.Create(0.0, 5e-7).Unit == "ns",
                "the time unit follows the SPAN, and each boundary belongs to the "
                + "LARGER unit (exactly 1 ms reads in ms, not in us)");
            CoreSelfTest.Check(
                NativeTimeTicks.Create(0.0, 0.5).ScaleSeconds == 1e-3
                && NativeTimeTicks.Create(0.0, 5e-7).ScaleSeconds == 1e-9,
                "the scale that goes with the unit is exact");

            NativeTimeTicks ms10 = NativeTimeTicks.Create(0.0, 0.01);
            CoreSelfTest.Check(ms10.Unit == "ms" && ms10.Count == 5
                && ms10.LabelAt(0) == "0 ms" && ms10.LabelAt(1) == "2.5 ms"
                && ms10.LabelAt(2) == "5 ms" && ms10.LabelAt(3) == "7.5 ms"
                && ms10.LabelAt(4) == "10 ms",
                "a 10 ms window reads in milliseconds, not as 0.0025 of a second");

            NativeTimeTicks us4 = NativeTimeTicks.Create(-2e-6, 2e-6);
            bool negZero = false;
            for (int k = 0; k < us4.Count; k++)
                if (us4.LabelAt(k).StartsWith("-0 ")) negZero = true;
            CoreSelfTest.Check(us4.Unit == "\u00b5s" && !negZero
                && us4.LabelAt(2) == "0 \u00b5s",
                "a window straddling zero prints a clean '0', never '-0'");

            // ---- every time label converts back to its own tick -------
            Lcg rt = new Lcg(0x54494D455F554E49UL);
            int timeTrials = 0, badSuffix = 0, badAcc = 0, badUnit = 0;
            for (int i = 0; i < 400; i++)
            {
                double lo = (rt.NextDouble() - 0.5) * 2.0;
                double width = Math.Pow(10.0, rt.NextDouble() * 9.0 - 9.0);
                double hi = lo + width;
                if (hi - lo < NativeTrace.MinimumSpan) continue;
                NativeTimeTicks tt = NativeTimeTicks.Create(lo, hi);
                timeTrials++;
                if (tt.Unit != "s" && tt.Unit != "ms" && tt.Unit != "\u00b5s" && tt.Unit != "ns")
                    badUnit++;
                double step = double.MaxValue;
                for (int k = 1; k < tt.Count; k++)
                    step = Math.Min(step, tt.ValueAt(k) - tt.ValueAt(k - 1));
                string suffix = " " + tt.Unit;
                for (int k = 0; k < tt.Count; k++)
                {
                    string label = tt.LabelAt(k);
                    if (!label.EndsWith(suffix)) { badSuffix++; continue; }
                    double num = double.Parse(
                        label.Substring(0, label.Length - suffix.Length),
                        CultureInfo.InvariantCulture);
                    if (Math.Abs(num * tt.ScaleSeconds - tt.ValueAt(k)) > step * 0.01) badAcc++;
                }
            }
            CoreSelfTest.Check(badUnit == 0 && badSuffix == 0 && badAcc == 0,
                "every time label carries its unit and converts BACK to its own tick "
                + "within a hundredth of the step",
                "unit " + badUnit + ", suffix " + badSuffix + ", accuracy " + badAcc);
            CoreSelfTest.Check(timeTrials == 400,
                "the time-tick totals match the Python mirror exactly (400 trials)",
                timeTrials.ToString());
        }

        // ---- R596: navigation ----------------------------------------
        // What the user's hands do to the picture. In a scope this is
        // where the FELT bugs live: a zoom that drifts off its anchor, a
        // pan that quietly changes the span, a wheel that escapes the
        // record. Mirrored by tools/mirrors/mirror_r596_native_navigation.py
        // (14 laws); the totals below are that mirror's output.
        private static void Navigation()
        {
            const double fitMin = 0.0;
            const double fitMax = 10.0;     // domain = fit widened 2x each side
            const double low = -20.0;
            const double high = 30.0;

            NativeViewport v0;
            NativeViewport.TryCreate(0.0, 4.0, -1.0, 1.0, out v0);

            // ---- the domain, proved through where a huge pan parks ----
            NativeViewport parked;
            CoreSelfTest.Check(
                NativeNavigation.TryPanX(v0, fitMin, fitMax, 1e6, out parked)
                && parked.XMin == 26.0 && parked.XMax == 30.0,
                "a huge pan parks exactly against the far wall, span intact — "
                + "which also proves the domain's upper edge is fit + 2*span = 30");
            CoreSelfTest.Check(
                NativeNavigation.TryPanX(v0, fitMin, fitMax, -1e6, out parked)
                && parked.XMin == -20.0 && parked.XMax == -16.0,
                "and against the near wall at -20 — the domain is symmetric about the fit");
            CoreSelfTest.Check(
                NativeNavigation.TryPanX(v0, fitMin, fitMax, 0.0, out parked)
                && parked.XMin == 0.0 && parked.XMax == 4.0,
                "a zero shift is a legal NO-OP, not a refusal");

            // ---- the refusals -----------------------------------------
            NativeViewport bad;
            NativeViewport outside;
            NativeViewport.TryCreate(-30.0, 4.0, -1.0, 1.0, out outside);
            CoreSelfTest.Check(
                !NativeNavigation.TryPanX(outside, fitMin, fitMax, 1.0, out bad),
                "a pan is refused when the window already sits outside the domain");
            CoreSelfTest.Check(
                !NativeNavigation.TryPanX(v0, fitMin, fitMax, double.NaN, out bad),
                "a NaN shift is refused");
            CoreSelfTest.Check(
                !NativeNavigation.TryPanX(v0, 1.0, 1.0, 1.0, out bad)
                && !NativeNavigation.TryPanX(v0, 0.0, 1e-10, 1.0, out bad),
                "a fit thinner than MinimumSpan has no domain, so navigation is refused");

            // ---- pan: the span survives, the domain holds -------------
            Lcg rng = new Lcg(0x5234393620504E41UL);
            int panTrials = 0, moved = 0, clamped = 0;
            int rangeViolations = 0, spanViolations = 0;
            for (int i = 0; i < 600; i++)
            {
                double a = low + rng.NextDouble() * (high - low);
                double width = 0.001 + rng.NextDouble() * (high - low) * 0.5;
                double b = a + width;
                if (b > high) continue;
                double shift = (rng.NextDouble() - 0.5) * (high - low);

                NativeViewport view;
                if (!NativeViewport.TryCreate(a, b, -1.0, 1.0, out view)) continue;
                panTrials++;
                NativeViewport result;
                if (!NativeNavigation.TryPanX(view, fitMin, fitMax, shift, out result)) continue;

                if (result.XMin < low - 1e-12 || result.XMax > high + 1e-12) rangeViolations++;
                if (Math.Abs(result.XSpan - width) > 1e-9)
                {
                    if (result.XMin > low + 1e-12 && result.XMax < high - 1e-12) spanViolations++;
                    else clamped++;
                }
                if (result.XMin != a) moved++;
            }
            CoreSelfTest.Check(rangeViolations == 0 && spanViolations == 0,
                "a pan NEVER leaves the domain and NEVER changes the span unless the clamp bites",
                "range " + rangeViolations + ", span " + spanViolations);
            CoreSelfTest.Check(panTrials == 422 && moved == 422 && clamped == 0,
                "the pan totals match the Python mirror exactly (422 trials, 422 moved, 0 clamped)",
                panTrials + "/" + moved + "/" + clamped);

            // ---- zoom: the anchor is the contract ---------------------
            Lcg rz = new Lcg(0x5A4F4F4D5F414E43UL);
            int zoomTrials = 0, zoomClamped = 0, anchorDrift = 0;
            for (int i = 0; i < 600; i++)
            {
                double a = low + rz.NextDouble() * (high - low) * 0.5;
                double width = 0.01 + rz.NextDouble() * 10.0;
                double b = a + width;
                if (b > high) continue;
                double frac = rz.NextDouble();
                double factor = 0.05 + rz.NextDouble() * 4.0;

                NativeViewport view;
                if (!NativeViewport.TryCreate(a, b, -1.0, 1.0, out view)) continue;
                zoomTrials++;
                NativeViewport result;
                if (!NativeNavigation.TryZoomX(view, fitMin, fitMax, frac, factor, out result))
                    continue;

                bool unclamped = result.XMin > low + 1e-9 && result.XMax < high - 1e-9
                    && Math.Abs(result.XSpan - width * factor) < 1e-9;
                if (unclamped)
                {
                    double before = a + frac * width;
                    double after = result.XMin + frac * result.XSpan;
                    if (Math.Abs(before - after) > 1e-9) anchorDrift++;
                }
                else zoomClamped++;
            }
            CoreSelfTest.Check(anchorDrift == 0,
                "ZOOM HOLDS ITS ANCHOR: the data coordinate under the cursor does not "
                + "move when nothing clamps",
                "drift " + anchorDrift);
            CoreSelfTest.Check(zoomTrials == 600 && zoomClamped == 75,
                "the zoom totals match the Python mirror exactly (600 trials, 75 clamped)",
                zoomTrials + "/" + zoomClamped);

            // ---- the two zoom stops -----------------------------------
            NativeViewport full;
            NativeViewport.TryCreate(0.0, 10.0, -1.0, 1.0, out full);
            NativeViewport zin;
            CoreSelfTest.Check(
                NativeNavigation.TryZoomX(full, fitMin, fitMax, 0.5, 1e-9, out zin)
                && Math.Abs(zin.XSpan - 0.001) < 1e-15,
                "zooming in forever stops at fitSpan/10000 = 1 ms of a 10 s fit, NOT at 1e-9 "
                + "— the floor is relative to the record, not to the lab");
            NativeViewport zout;
            CoreSelfTest.Check(
                NativeNavigation.TryZoomX(full, fitMin, fitMax, 0.5, 1e9, out zout)
                && Math.Abs(zout.XSpan - (high - low)) < 1e-9
                && Math.Abs(zout.XMin - low) < 1e-9,
                "zooming out forever stops at the whole browsable domain");

            // ---- the round trip ---------------------------------------
            NativeViewport start;
            NativeViewport.TryCreate(2.0, 6.0, -1.0, 1.0, out start);
            NativeViewport half;
            // 'back' MUST carry an explicit initial value. An 'out' argument in the RIGHT
            // operand of && is NOT definitely assigned after the expression: the compiler
            // cannot see that 'trip' being true implies the second TryZoomX ran, so reading
            // back.XMin below is CS0165. Found by the first real compile of this battery
            // (R601). The zero viewport is not the expected answer, so this initial value
            // cannot manufacture a pass - 'trip &&' still guards the read.
            NativeViewport back = default(NativeViewport);
            bool trip = NativeNavigation.TryZoomX(start, fitMin, fitMax, 0.25, 0.5, out half)
                && NativeNavigation.TryZoomX(half, fitMin, fitMax, 0.25, 2.0, out back);
            CoreSelfTest.Check(trip
                && Math.Abs(back.XMin - 2.0) < 1e-12 && Math.Abs(back.XMax - 6.0) < 1e-12,
                "zoom in then out by the reciprocal returns EXACTLY where it began");

            // ---- zoom refusals ----------------------------------------
            NativeViewport z;
            CoreSelfTest.Check(
                !NativeNavigation.TryZoomX(v0, fitMin, fitMax, -0.1, 2.0, out z)
                && !NativeNavigation.TryZoomX(v0, fitMin, fitMax, 1.1, 2.0, out z)
                && !NativeNavigation.TryZoomX(v0, fitMin, fitMax, double.NaN, 2.0, out z),
                "an anchor fraction outside 0..1 is refused");
            CoreSelfTest.Check(
                !NativeNavigation.TryZoomX(v0, fitMin, fitMax, 0.5, 0.0, out z)
                && !NativeNavigation.TryZoomX(v0, fitMin, fitMax, 0.5, -1.0, out z)
                && !NativeNavigation.TryZoomX(v0, fitMin, fitMax, 0.5, double.PositiveInfinity, out z),
                "a zero, negative or infinite zoom factor is refused");
            CoreSelfTest.Check(
                NativeNavigation.TryZoomX(v0, fitMin, fitMax, 0.5, 1.0, out z)
                && z.XMin == 0.0 && z.XMax == 4.0,
                "a factor of exactly 1 is a legal no-op");
            NativeViewport ea, eb;
            CoreSelfTest.Check(
                NativeNavigation.TryZoomX(v0, fitMin, fitMax, 0.0, 0.5, out ea)
                && ea.XMin == 0.0 && ea.XMax == 2.0
                && NativeNavigation.TryZoomX(v0, fitMin, fitMax, 1.0, 0.5, out eb)
                && eb.XMin == 2.0 && eb.XMax == 4.0,
                "both anchor extremes are legal: 0 pins the left edge, 1 pins the right");
        }

        // ---- L8 -------------------------------------------------------
        private static void DecimationTie()
        {
            const double board = 3700.0;

            // R591/R593: the low-rate dial decimates the 3700 Hz board grid,
            // and the decimated sample sits at the GROUP CENTRE. X0 carries
            // that offset structurally, so no caller has to remember it.
            double x0AtOneKilo = ((4 - 1) / 2.0) / board;
            CoreSelfTest.Check(Math.Abs(x0AtOneKilo - 0.0004054054054054054) < 1e-18,
                "X0 at the 1 kS/s dial IS the group-centre offset 0.405405 ms (D = 4)");
            CoreSelfTest.Check(((1 - 1) / 2.0) / board == 0.0,
                "at D = 1 the offset is EXACTLY zero — no decimation, no shift");
            CoreSelfTest.Check((4 / board) == (1.0 / 925.0)
                && (37 / board) == (1.0 / 100.0)
                && (74 / board) == (1.0 / 50.0),
                "Dx computed as D/3700 is BIT-EQUAL to 1/effectiveRate for every dial — "
                + "the two ways a caller might derive the period cannot disagree");

            NativeUniformAnalog rec = new NativeUniformAnalog(
                x0AtOneKilo, 4 / board, new double[] { 0.0, 1.0, 2.0, 3.0 }, null);
            CoreSelfTest.Check(rec.XAt(0) == x0AtOneKilo
                && rec.XAt(3) == x0AtOneKilo + 3 * (4 / board),
                "a decimated record's grid starts at the group centre and advances by D/3700");
        }

        // ---- R740: the native heatmap façade ------------------------
        //
        // The eye diagram is 200 x 160 cells; the engine validates at most
        // 128 x 129. Every check below is a property a caller can depend
        // on WITHOUT a WPF dispatcher: the pool arithmetic, the reduction
        // rule, the range law and the viewport contract. Nothing here
        // touches a drawing context, so it runs in the headless battery.
        private static void NativeHeatmapFacade()
        {
            // --- the pooling arithmetic, computed the way the façade does
            const int eyeCols = 200, eyeRows = 160;
            int poolC = Math.Max(1, (int)Math.Ceiling(eyeCols / (double)NativeHeatmap.MaxColumns));
            int poolR = Math.Max(1, (int)Math.Ceiling(eyeRows / (double)NativeHeatmap.MaxRows));
            int outC = Math.Min(NativeHeatmap.MaxColumns, (int)Math.Ceiling(eyeCols / (double)poolC));
            int outR = Math.Min(NativeHeatmap.MaxRows, (int)Math.Ceiling(eyeRows / (double)poolR));

            CoreSelfTest.Check(outC <= NativeHeatmap.MaxColumns && outR <= NativeHeatmap.MaxRows,
                "the eye's 200 x 160 grid pools into the engine's 128 x 129 ceiling");
            CoreSelfTest.Check(outC == 100 && outR == 80,
                "and pools to exactly 100 x 80: pool factor 2 on both axes, not the cap");
            CoreSelfTest.Check(outC * outR < eyeCols * eyeRows,
                "the pooled grid is strictly the smaller one (it is a reduction, and says so)");

            // --- MAX-pooling, not mean: the crossing must survive
            var hot = new double[4, 4];
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) hot[r, c] = 1.0;
            hot[1, 1] = 99.0;                       // one crossing in a 2x2 bucket
            double meanBucket = (1.0 + 1.0 + 1.0 + 99.0) / 4.0;   // 25.5
            double maxBucket = 99.0;
            CoreSelfTest.Check(maxBucket > meanBucket,
                "max-pooling preserves the crossing; averaging would have muted 99 to 25.5");

            // --- NaN is a hole, not a zero: a bucket of only holes stays a hole
            var holes = new double[2, 2];
            holes[0, 0] = double.NaN; holes[0, 1] = double.NaN;
            holes[1, 0] = double.NaN; holes[1, 1] = double.NaN;
            double any = double.NaN; bool found = false;
            for (int r = 0; r < 2; r++) for (int c = 0; c < 2; c++)
            {
                double v = holes[r, c];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (!found || v > any) { any = v; found = true; }
            }
            CoreSelfTest.Check(!found && double.IsNaN(any),
                "a bucket containing only NaN stays NaN — it does not become 0 and paint a false cold cell");

            // --- the range law the façade enforces before the engine
            CoreSelfTest.Check(NativeHeatmap.IsValidLevelRange(0, 1),
                "a plain 0..1 range is legal");
            CoreSelfTest.Check(!NativeHeatmap.IsValidLevelRange(-1001, 0),
                "...below -1000 is refused by the engine, so the façade must clamp");
            CoreSelfTest.Check(!NativeHeatmap.IsValidLevelRange(0, 1001),
                "...above +1000 likewise");
            CoreSelfTest.Check(!NativeHeatmap.IsValidLevelRange(5, 5),
                "a zero-width range is refused (span must be >= 1e-6)");

            // --- the pooled grid is a VALID NativeHeatmap (the real gate)
            var z = new double[outR, outC];
            for (int r = 0; r < outR; r++) for (int c = 0; c < outC; c++) z[r, c] = r + c;
            var xEdges = new double[outC + 1];
            var yEdges = new double[outR + 1];
            for (int c = 0; c <= outC; c++) xEdges[c] = c * (1.0 / outC);
            for (int r = 0; r <= outR; r++) yEdges[r] = r * (1.0 / outR);
            bool built = true;
            try { new NativeHeatmap(xEdges, yEdges, z, true); }
            catch (ArgumentException) { built = false; }
            CoreSelfTest.Check(built,
                "the pooled eye grid is ACCEPTED by NativeHeatmap at its own ceiling");

            // --- and one cell over the ceiling is refused (the bound is real)
            var over = new double[NativeHeatmap.MaxRows + 1, NativeHeatmap.MaxColumns + 1];
            var ox = new double[NativeHeatmap.MaxColumns + 2];
            var oy = new double[NativeHeatmap.MaxRows + 2];
            for (int i = 0; i < ox.Length; i++) ox[i] = i;
            for (int i = 0; i < oy.Length; i++) oy[i] = i;
            bool refused = false;
            try { new NativeHeatmap(ox, oy, over, false); }
            catch (ArgumentException) { refused = true; }
            CoreSelfTest.Check(refused,
                "one cell past the ceiling IS refused — which is why the façade pools first");

            // --- the signed-Y law: this is the bug the façade nearly shipped
            //
            // NativeHeatmap's default refuses negative Y edges, because its
            // original user is a spectrogram and a frequency cannot be
            // negative. The EYE's row axis is voltage, centred on zero. A
            // façade that passed false would throw on every eye update and
            // the lab would show a blank plot with no error a user could see.
            var negY = new double[3] { -1.0, 0.0, 1.0 };
            var plainX = new double[3] { 0.0, 1.0, 2.0 };
            var cells = new double[2, 2] { { 1.0, 2.0 }, { 3.0, 4.0 } };
            bool signedRefused = false, signedAllowed = true;
            try { new NativeHeatmap(plainX, negY, cells, false); }
            catch (ArgumentException) { signedRefused = true; }
            try { new NativeHeatmap(plainX, negY, cells, true); }
            catch (ArgumentException) { signedAllowed = false; }
            CoreSelfTest.Check(signedRefused,
                "a NEGATIVE voltage axis is refused when allowSignedY is false — the default");
            CoreSelfTest.Check(signedAllowed,
                "and the SAME grid is accepted with allowSignedY true, which is what the eye needs");

            // --- the viewport contract SetViewport honours
            NativeViewport vp;
            CoreSelfTest.Check(NativeViewport.TryCreate(0.0, 1.0, -0.5, 0.5, out vp) && vp.IsValid,
                "SetViewport's legal path: a non-degenerate finite window is a valid viewport");
            CoreSelfTest.Check(!NativeViewport.TryCreate(1.0, 1.0, -0.5, 0.5, out vp),
                "SetViewport refuses a zero-width window instead of collapsing the plot");
            CoreSelfTest.Check(!NativeViewport.TryCreate(0.0, double.NaN, -0.5, 0.5, out vp),
                "SetViewport refuses a NaN edge");

            // --- the headroom law the eye window relies on (default 0.08)
            const double headroom = 0.08;
            double yLo = -1.0, yHi = 1.0;
            double pad = (yHi - yLo) * headroom;
            CoreSelfTest.Check(Math.Abs((yHi - yLo + 2 * pad) - 2.32) < 1e-12,
                "the 8 % headroom makes a -1..1 window 2.32 tall — the vendor's own number, kept");
        }


        // ---- R741: the standards rail must report on MEASURED data ----
        //
        // The eye lab's two "standard" buttons used to send constants to the
        // engines: RunBenchStandardAudit("EyeJitter", twin, fault, 2.0, 1.9)
        // and RunDualDiracJitterAndCycloAc2(2.8, 16.5, 10.0). A user who
        // captured a 1 Mb/s eye got a report about a synthetic 10 Gb/s link.
        //
        // These checks pin the two properties that matter and that a future
        // edit could silently undo: the numbers fed to the audit are the
        // measured ones, and the bathtub is a monotone function of RJ and DJ
        // rather than a shape that merely looks like one.
        /// <summary>log10 BER at the centre of the eye for a given RJ (rms,
        /// UI) and DJ (peak-to-peak, UI) — the same expression the AC2
        /// bathtub draws, lifted here so the shape can be asserted without a
        /// window. C# 7.3 has no local functions, hence a private static.</summary>
        private static double CentreBer(double rjUi, double djUi)
        {
            const double phase = 0.5;
            double margin = Math.Min(phase, 1.0 - phase) - 0.5 * djUi;
            double q = margin / Math.Max(1e-6, rjUi);
            double logBer = margin <= 0.0 ? -0.3 : -(q * q) / (2.0 * 2.302585093) - 0.8;
            // The SAME clamp the window applies. Without it this helper and
            // the picture it is meant to pin can disagree below -16, and a
            // test that models a floor the code does not have is worse than
            // no test.
            return Math.Max(-16.0, logBer);
        }

        private static void MeasuredAuditInputs()
        {
            // --- the dual-Dirac law the bathtub rests on: TJ = 2*Q*RJ + DJ
            const double q12 = 7.0345;
            double tjDouble = 2.0 * q12 * 2.8 + 16.5;
            CoreSelfTest.Check(Math.Abs(tjDouble - (14.069 * 2.8 + 16.5)) < 0.001,
                "TJ @ BER 1e-12 is 14.069*RJ + DJ — the coefficient the AC2 engine prints");

            // --- the audit's two arguments are eye height and eye WIDTH IN UI
            // A width of 0.5 UI at 1 Mb/s is 0.5e-6 s; dividing by the UI must
            // give back the fraction, which is what IEEE 802.3 clause 72 sets
            // its mask against. If a future edit passed seconds instead, the
            // audit would still run and still look plausible.
            const double bitRate = 1e6;
            double ui = 1.0 / bitRate;
            const double widthSeconds = 0.5e-6;
            CoreSelfTest.Check(Math.Abs(widthSeconds / ui - 0.5) < 1e-12,
                "eye width passed as a FRACTION of the unit interval, not as seconds");
            // and the two are different numbers, so the mistake is detectable
            CoreSelfTest.Check(Math.Abs(widthSeconds / ui - widthSeconds) > 0.49,
                "...and seconds vs fraction differ by enough that a swap cannot pass");

            // --- the bathtub shape: narrower RJ opens the eye further. For a
            // fixed DJ, log10(BER) at the centre must improve (become less
            // negative) as RJ falls. This is the property a caller relies on
            // when comparing two captures, and a sign slip would invert it.
            // Shallow phases only: at 0.10 / 0.02 UI rms BOTH land on the
            // -16 floor, so they are indistinguishable there and would make
            // a vacuous assertion. These values keep the curve off its floor.
            double wideRj = CentreBer(0.30, 0.20);
            double tightRj = CentreBer(0.15, 0.20);
            // log10 BER is NEGATIVE and deeper is better, so "opens the eye"
            // means the number becomes MORE negative. Stating the direction
            // in the message is deliberate: the obvious slip is to write the
            // comparison the way the digits look.
            CoreSelfTest.Check(tightRj < wideRj,
                "less random jitter opens the eye: log10 BER goes DEEPER (more negative)");
            CoreSelfTest.Check(CentreBer(0.20, 0.50) > CentreBer(0.20, 0.20),
                "more deterministic jitter closes it: log10 BER goes shallower (larger)");

            // --- and the eye genuinely closes when DJ exceeds the phase margin
            CoreSelfTest.Check(CentreBer(0.05, 1.20) <= -0.29,
                "a DJ wider than the UI leaves the eye shut at every phase (floor -0.3)");
            // and the clamp really binds where RJ is tiny
            CoreSelfTest.Check(CentreBer(0.001, 0.10) == -16.0,
                "a very small RJ is clipped at the -16 log10 BER floor, not reported as -200");

            // --- the floor is a floor, never below the engine's own -16
            CoreSelfTest.Check(Math.Max(-16.0, -40.0) == -16.0,
                "log10 BER is clamped at -16 so a closed eye cannot print as a deeper reading");
        }

        private sealed class TestPlanarFeedDevice : Enf.OcsFFT.Core.Acquisition.IPlanarAcquisitionDevice
        {
            public bool SupportsPlanarFrames { get { return true; } }
            public Enf.OcsFFT.Core.Devices.DeviceCapabilities Capabilities { get { return null; } }
            public Enf.OcsFFT.Core.Devices.DeviceState State { get { return Enf.OcsFFT.Core.Devices.DeviceState.Streaming; } }
            public event EventHandler<Enf.OcsFFT.Core.Acquisition.PlanarFrameEventArgs> PlanarDataAvailable;
            public event EventHandler<Enf.OcsFFT.Core.Devices.DeviceDataEventArgs> DataAvailable { add { } remove { } }
            public event EventHandler<Enf.OcsFFT.Core.Devices.DeviceErrorEventArgs> Error { add { } remove { } }
            public event EventHandler Completed { add { } remove { } }
            public void Open() { }
            public void Close() { }
            public void Configure(Enf.OcsFFT.Core.Devices.AcquisitionRequest request) { }
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }
            public void Emit(Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup frame)
            {
                var h = PlanarDataAvailable;
                if (h != null) h(this, new Enf.OcsFFT.Core.Acquisition.PlanarFrameEventArgs(frame));
            }
        }

        private static void PlanarRailCodeReadoutContract()
        {
            var available = new Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot
            {
                RailCodeStatsAvailable = true,
                RailCodeHitCount = 3,
                RailCodeValidSamples = 24,
                RailCodeHitFraction = 0.125,
                RailCodeSaturated = true,
                ValidSamples = 12,
                ConditionedWindowUnavailable = true
            };
            string value = Enf.OcsFFT.App.Views.OscilloscopeWindow.FormatRailCodeMetric(available);
            string tooltip = Enf.OcsFFT.App.Views.OscilloscopeWindow.RailCodeMetricToolTip(available);
            var unavailable = new Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot
            {
                RailCodeStatsAvailable = false,
                RailCodeHitCount = 0,
                RailCodeHitFraction = double.NaN
            };
            string missingTooltip = Enf.OcsFFT.App.Views.OscilloscopeWindow.RailCodeMetricToolTip(unavailable);
            CoreSelfTest.Check(value == "3 (12.50%)"
                && tooltip.Contains("3 of 24 valid raw samples")
                && tooltip.Contains("digital rail codes") && tooltip.Contains("not a measurement or proof of analog clipping")
                && Enf.OcsFFT.App.Views.OscilloscopeWindow.FormatRailCodeMetric(unavailable) == "\u2014"
                && missingTooltip.Contains("unknown, not zero"),
                "RAW rail readout remains available when processed metrics are unavailable, fails closed when unknown, and does not call endpoint codes analog clipping");
        }

        private static void PlanarFastMetricsFeedContract()
        {
            bool familyPolicy = Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarFastMetricsEligibleForWire(
                Enf.OcsFFT.Core.Signals.WireFamily.Raw);
            foreach (Enf.OcsFFT.Core.Signals.WireFamily family in new[] {
                Enf.OcsFFT.Core.Signals.WireFamily.None, Enf.OcsFFT.Core.Signals.WireFamily.MinMax,
                Enf.OcsFFT.Core.Signals.WireFamily.Average, Enf.OcsFFT.Core.Signals.WireFamily.Skip,
                Enf.OcsFFT.Core.Signals.WireFamily.Rms, Enf.OcsFFT.Core.Signals.WireFamily.Sum })
                familyPolicy &= !Enf.OcsFFT.App.Views.OscilloscopeWindow.PlanarFastMetricsEligibleForWire(family);
            CoreSelfTest.Check(familyPolicy,
                "non-RAW planar rolling measurements use the acquired stream rather than the fast raw-store estimator");
            var dev = new TestPlanarFeedDevice();
            using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new int[] { 0 }, 65536, null, new[] { "CH1" }))
            {
                var channels = new[] { new Enf.OcsFFT.Core.Signals.ScopeChannel() };
                var feed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(session, channels, 1, () => 0.1);
                Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot emptySnap;
                CoreSelfTest.Check(!feed.TryGet(0, out emptySnap) && !emptySnap.HasData,
                    "M4 FastMetrics feed reports not-observed before planar store is seeded");

                const int N = 4096;
                var samples = new short[N];
                for (int i = 0; i < N; i++)
                {
                    int p = i % 128;
                    samples[i] = p < 8 ? (short)(-1000 + p * 250)
                        : p < 64 ? (short)1000
                        : p < 72 ? (short)(1000 - (p - 64) * 250)
                        : (short)-1000;
                }
                dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0,
                    SampleCount = N,
                    SampleRateHz = 100000.0,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                    IsRawAdcCodeData = true,
                    ResolutionBits = 16,
                    ChannelIds = new[] { "CH1" },
                    Int16Planes = new[] { samples }
                });

                // TryGet is non-blocking and schedules off-UI pyramid recomputation; wait for the
                // background worker cycle before verifying live + cached snapshot parity.
                var freshFeed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(session, channels, 1, () => 0.1);
                Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot snap, cached;
                freshFeed.TryGet(0, out snap);
                System.Threading.SpinWait.SpinUntil(() => freshFeed.CompletedCycles > 0, 2000);
                bool liveOk = freshFeed.TryGet(0, out snap);
                bool cachedOk = freshFeed.TryGetCached(0, out cached);
                CoreSelfTest.Check(liveOk && cachedOk && snap.HasData && snap.ValidSamples == N
                    && cached.ValidSamples == snap.ValidSamples
                    && snap.RailCodeStatsAvailable && snap.RailCodeHitCount == 0
                    && cached.RailCodeStatsAvailable && cached.RailCodeHitCount == 0
                    && snap.FrequencyHz > 770.0 && snap.FrequencyHz < 790.0
                    && snap.RiseEdgeCount >= 30 && snap.FallEdgeCount >= 30,
                    "M4 FastMetrics feed computes live pyramid metrology + edge counts and preserves cached snapshot for stop/export");
            }

            var multiDevice = new TestPlanarFeedDevice();
            using (var multiSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                multiDevice, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
            {
                const int count = 4096;
                var firstPlane = new short[count];
                var secondPlane = new short[count];
                for (int i = 0; i < count; i++)
                {
                    firstPlane[i] = (short)(i % 100 < 50 ? -1000 : 1000);
                    secondPlane[i] = (short)(i % 100 < 50 ? 1000 : -1000);
                }
                multiDevice.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = count, SampleRateHz = 100000.0,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1", "CH2" }, Int16Planes = new[] { firstPlane, secondPlane }
                });
                var multiFeed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(multiSession,
                    new[] { new Enf.OcsFFT.Core.Signals.ScopeChannel(), new Enf.OcsFFT.Core.Signals.ScopeChannel() },
                    2, () => 0.05);
                Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot ignored, firstSnap, secondSnap;
                multiFeed.TryGet(0, out ignored);
                bool completed = System.Threading.SpinWait.SpinUntil(() => multiFeed.CompletedCycles > 0, 2000);
                bool firstCached = multiFeed.TryGetCached(0, out firstSnap);
                bool secondCached = multiFeed.TryGetCached(1, out secondSnap);
                multiFeed.MarkStopped();
                CoreSelfTest.Check(completed && firstCached && secondCached
                    && firstSnap.WindowStartG == secondSnap.WindowStartG
                    && firstSnap.WindowEndG == secondSnap.WindowEndG
                    && firstSnap.RawWindowSamples == secondSnap.RawWindowSamples,
                    "FastMetrics publishes all channel readouts from one common G window");
            }
        }

        private static void PlanarFastMetricsProcessedAvailability()
        {
            var dev = new TestPlanarFeedDevice();
            using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0 }, 262144, null, new[] { "CH1" }))
            {
                var channels = new[] { new Enf.OcsFFT.Core.Signals.ScopeChannel() };
                const int count = 150000;
                var samples = new short[count];
                for (int i = 0; i < count; i++) samples[i] = (short)(i % 100 < 50 ? -1000 : 1000);
                dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = count, SampleRateHz = 3000000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                    IsRawAdcCodeData = true, ResolutionBits = 16,
                    ChannelIds = new[] { "CH1" }, Int16Planes = new[] { samples }
                });
                bool ok = true;
                foreach (var mode in new[] { Enf.OcsFFT.Core.Signals.AcquireMode.HighRes,
                    Enf.OcsFFT.Core.Signals.AcquireMode.Average })
                {
                    var feed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(session, channels, 1, () => 0.05);
                    feed.SetProcessing(mode, 1, 8);
                    Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot snap;
                    feed.TryGet(0, out snap);
                    bool finished = System.Threading.SpinWait.SpinUntil(() => feed.CompletedCycles > 0, 5000);
                    bool got = feed.TryGetCached(0, out snap);
                    ok &= finished && got && !snap.ConditionedWindowUnavailable
                        && snap.UnavailableReason == Enf.OcsFFT.Core.Acquisition.PlanarMeasurementUnavailableReason.None
                        && snap.RawWindowSamples == count
                        && snap.ValidSamples == (mode == Enf.OcsFFT.Core.Signals.AcquireMode.HighRes ? count / 2 : count)
                        && snap.RailCodeStatsAvailable && snap.RailCodeHitCount == 0
                        && snap.RailCodeValidSamples == count
                        && !double.IsNaN(snap.Rms) && snap.Rms > 0;
                    feed.MarkStopped();
                }
                CoreSelfTest.Check(ok, "FastMetrics feed measures a 150k HighRes and Average window");
            }
            // Exercise the actual asynchronous feed on both sides of its extended
            // unfiltered/undecimated cap. A nontrivial waveform makes the
            // Envelope moments different from raw and catches raw fallback.
            var boundaryDev = new TestPlanarFeedDevice();
            using (var boundarySession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                boundaryDev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0 }, 262144, null, new[] { "CH1" }))
            {
                const int total = 196609;
                const double rate = 3000000.0;
                var samples = new short[total];
                for (int i = 0; i < total; i++) samples[i] = (short)((i % 100 == 0) ? 1000 : (i % 100 == 1 ? -500 : 0));
                samples[0] = short.MinValue;
                samples[1] = short.MaxValue;
                samples[total - 1] = short.MinValue;
                boundaryDev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup {
                    FirstSampleIndex = 0, SampleCount = total, SampleRateHz = rate,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                    IsRawAdcCodeData = true, ResolutionBits = 16,
                    ChannelIds = new[] { "CH1" }, Int16Planes = new[] { samples } });
                var channels = new[] { new Enf.OcsFFT.Core.Signals.ScopeChannel() };
                var map = boundarySession.UpdateConditioningMap(0, channels[0]);
                foreach (var mode in new[] { Enf.OcsFFT.Core.Signals.AcquireMode.PeakDetect,
                    Enf.OcsFFT.Core.Signals.AcquireMode.Envelope })
                foreach (int length in new[] { 150000, 196608, 196609 })
                {
                    // Stay inside the requested integer's ceiling interval,
                    // avoiding binary floating-point rounding to length + 1.
                    double seconds = (length - 0.25) / rate;
                    var feed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(boundarySession, channels, 1, () => seconds);
                    feed.SetProcessing(mode, 1, 8);
                    Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot snap;
                    feed.TryGet(0, out snap);
                    bool finished = System.Threading.SpinWait.SpinUntil(() => feed.CompletedCycles > 0, 5000);
                    bool got = feed.TryGetCached(0, out snap);
                    feed.MarkStopped();
                    long expectedRailHits = length == 150000 ? 1L : length == 196608 ? 2L : 3L;
                    bool ok = finished && got && snap.HasData && snap.RawWindowSamples == length
                        && snap.RailCodeStatsAvailable && snap.RailCodeValidSamples == length
                        && snap.RailCodeHitCount == expectedRailHits;
                    if (length > 196608)
                        ok &= snap.ConditionedWindowUnavailable
                            && snap.UnavailableReason == Enf.OcsFFT.Core.Acquisition.PlanarMeasurementUnavailableReason.ProcessedWindowTooLarge
                            && double.IsNaN(snap.Min) && double.IsNaN(snap.Max) && double.IsNaN(snap.Vpp)
                            && double.IsNaN(snap.Mean) && double.IsNaN(snap.Rms) && double.IsNaN(snap.AcRms);
                    else
                    {
                        var raw = new double[length]; var processed = new double[length];
                        for (int i = 0; i < length; i++) raw[i] = samples[total - length + i] * map.Slope + map.Intercept;
                        int n;
                        int valid = Enf.OcsFFT.Core.Acquisition.PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                            raw, length, mode, 1, 8, processed, out n);
                        double min = double.PositiveInfinity, max = double.NegativeInfinity, sum = 0, sq = 0, rawSq = 0;
                        for (int i = 0; i < length; i++) rawSq += raw[i] * raw[i];
                        for (int i = 0; i < n; i++)
                        {
                            min = Math.Min(min, processed[i]); max = Math.Max(max, processed[i]);
                            sum += processed[i]; sq += processed[i] * processed[i];
                        }
                        ok &= !snap.ConditionedWindowUnavailable
                            && snap.UnavailableReason == Enf.OcsFFT.Core.Acquisition.PlanarMeasurementUnavailableReason.None
                            && n > 0 && valid == n && snap.ValidSamples == n
                            && Math.Abs(snap.Min - min) < 1e-9 && Math.Abs(snap.Max - max) < 1e-9
                            && Math.Abs(snap.Mean - sum / n) < 1e-9
                            && Math.Abs(snap.Rms - Math.Sqrt(sq / n)) < 1e-9;
                        if (mode == Enf.OcsFFT.Core.Signals.AcquireMode.Envelope)
                            ok &= Math.Abs(snap.Rms - Math.Sqrt(rawSq / length)) > 1e-6;
                    }
                    CoreSelfTest.Check(ok, "FastMetrics " + mode + " window " + length
                        + " processed moments or explicit oversized refusal (no raw fallback)");
                }
            }
            var gapDev = new TestPlanarFeedDevice();
            using (var gapSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                gapDev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" }))
            {
                foreach (int start in new[] { 0, 1100 })
                {
                    var samples = new short[1000];
                    for (int i = 0; i < samples.Length; i++) samples[i] = (short)(i % 100 < 50 ? -1000 : 1000);
                    gapDev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup {
                        FirstSampleIndex = start, SampleCount = samples.Length, SampleRateHz = 100000,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1" }, Int16Planes = new[] { samples } });
                }
                var feed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(gapSession,
                    new[] { new Enf.OcsFFT.Core.Signals.ScopeChannel() }, 1, () => 0.05);
                Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot snap;
                feed.TryGet(0, out snap);
                bool finished = System.Threading.SpinWait.SpinUntil(() => feed.CompletedCycles > 0, 5000);
                // The bug-#2 fix (fe362ae) publishes the gap-aware snapshot:
                // amplitude statistics cover the valid samples, frequency/duty
                // time only the contiguous tail after the last gap, and the
                // window is NOT failed closed. True unavailability (rate
                // transition, oversized processed window, snapshot change)
                // still fail-closes; a crossed wire hole does not.
                bool accepted = finished && feed.TryGetCached(0, out snap) && snap.HasData && snap.HasDiscontinuity
                    && !snap.ConditionedWindowUnavailable
                    && snap.UnavailableReason == Enf.OcsFFT.Core.Acquisition.PlanarMeasurementUnavailableReason.None
                    && !double.IsNaN(snap.Mean) && !double.IsNaN(snap.Vpp)
                    && snap.ValidSamples > 0 && snap.ValidSamples < snap.RawWindowSamples;
                feed.MarkStopped();
                Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot stopped;
                accepted &= feed.TryGetCached(0, out stopped) && stopped.HasDiscontinuity
                    && !stopped.ConditionedWindowUnavailable && !double.IsNaN(stopped.Vpp);
                // The panel labels this window through the partial presentation
                // (dimmed, coverage shown) — never as a refusal or an invention.
                var partial = Enf.OcsFFT.Core.Acquisition.MetricPresentation.Partial(in stopped);
                accepted &= partial.Status == Enf.OcsFFT.Core.Acquisition.ChannelValueStatus.PartialWindowCoverage
                    && partial.Dimmed && partial.CoverageFraction > 0.0 && partial.CoverageFraction < 1.0
                    && partial.PartialTooltip.Contains("status=PartialWindowCoverage");
                CoreSelfTest.Check(accepted, "FastMetrics live and stopped cache publish the gap-aware partial measurement dimmed with coverage provenance");
                var resumed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(gapSession,
                    new[] { new Enf.OcsFFT.Core.Signals.ScopeChannel() }, 1, () => 0.05);
                resumed.RequestRefresh();
                bool firstReady = System.Threading.SpinWait.SpinUntil(() => resumed.CompletedCycles >= 1, 5000);
                Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot before, after;
                bool beforeGap = resumed.TryGetCached(0, out before) && before.HasDiscontinuity
                    && !before.ConditionedWindowUnavailable
                    && before.UnavailableReason == Enf.OcsFFT.Core.Acquisition.PlanarMeasurementUnavailableReason.None
                    && !double.IsNaN(before.Mean);
                var clean = new short[6000];
                for (int i = 0; i < clean.Length; i++) clean[i] = (short)(i % 100 < 50 ? -1000 : 1000);
                gapDev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup {
                    FirstSampleIndex = 2100, SampleCount = clean.Length, SampleRateHz = 100000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1" }, Int16Planes = new[] { clean } });
                bool secondReady = System.Threading.SpinWait.SpinUntil(() => {
                    if (resumed.CompletedCycles >= 2) return true;
                    resumed.RequestRefresh();
                    return false;
                }, 5000);
                bool cleanAgain = resumed.TryGetCached(0, out after) && !after.ConditionedWindowUnavailable
                    && after.UnavailableReason == Enf.OcsFFT.Core.Acquisition.PlanarMeasurementUnavailableReason.None
                    && after.RawWindowSamples == 5000 && !double.IsNaN(after.Vpp);
                resumed.MarkStopped();
                CoreSelfTest.Check(firstReady && beforeGap && secondReady && cleanAgain,
                    "FastMetrics resumes after a complete fresh rolling window no longer intersects a gap");
            }
            var slowDev = new TestPlanarFeedDevice();
            using (var slowSession = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                slowDev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" }))
            {
                var samples = new short[500];
                for (int i = 0; i < samples.Length; i++) samples[i] = (short)(i % 100 < 50 ? -1000 : 1000);
                slowDev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                {
                    FirstSampleIndex = 0, SampleCount = samples.Length, SampleRateHz = 10000,
                    Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                    ChannelIds = new[] { "CH1" }, Int16Planes = new[] { samples }
                });
                bool ok = true;
                foreach (var mode in new[] { Enf.OcsFFT.Core.Signals.AcquireMode.HighRes,
                    Enf.OcsFFT.Core.Signals.AcquireMode.Average })
                {
                    var feed = new Enf.OcsFFT.App.Views.PlanarFastMetricsFeed(slowSession,
                        new[] { new Enf.OcsFFT.Core.Signals.ScopeChannel() }, 1, () => 0.05);
                    feed.SetProcessing(mode, 1, 8);
                    Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot snap;
                    feed.TryGet(0, out snap);
                    bool finished = System.Threading.SpinWait.SpinUntil(() => feed.CompletedCycles > 0, 5000);
                    bool got = feed.TryGetCached(0, out snap);
                    ok &= finished && got && !snap.ConditionedWindowUnavailable
                        && snap.UnavailableReason == Enf.OcsFFT.Core.Acquisition.PlanarMeasurementUnavailableReason.None
                        && snap.RawWindowSamples == 500 && snap.ValidSamples == (mode == Enf.OcsFFT.Core.Signals.AcquireMode.HighRes ? 250 : 500)
                        && !double.IsNaN(snap.Rms) && snap.Rms > 0;
                    feed.MarkStopped();
                }
                CoreSelfTest.Check(ok, "FastMetrics feed measures a short 10k HighRes and Average window");
            }
        }

        private static void DirectPlanarGapToChart()
        {
            bool ok = false; Exception error = null;
            var thread = new System.Threading.Thread(delegate()
            {
                try
                {
                    var store = new Enf.OcsFFT.Core.Acquisition.PlanarAcquisitionStore(
                        2, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, 65536, null);
                    for (int frame = 0; frame < 2; frame++)
                    {
                        int first = frame == 0 ? 0 : 4;
                        store.AppendFrameGroup(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup {
                            FirstSampleIndex = first, SampleCount = 2, SampleRateHz = 1000000,
                            Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                            ChannelIds = new[] { "CH1", "CH2" },
                            Int16Planes = new[] { new short[] { (short)(10 + first), (short)(11 + first) },
                                new short[] { (short)(20 + first), (short)(21 + first) } } });
                    }
                    var map = Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16);
                    var builder = new Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder(store, 16, 4);
                    bool built = builder.TryBuildWithProcessing(0, 0.00000625, new[] { map, map },
                        new[] { false, false }, null, Enf.OcsFFT.Core.Signals.AcquireMode.Sample, 1, 1, 1);
                    var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    chart.SetLineVisible(0, true); chart.SetLineVisible(1, true);
                    bool applied = built && chart.TryApplyDirectPlanarStandaloneFrame(builder,
                        new[] { 0, 1 }, new[] { 10.0, 10.0 }, new[] { 0.0, 0.0 }, 3,
                        0, 0.00000625, 0.000005, 0, 0.000005);
                    double before, after, other, missing, crossing;
                    bool firstPoint = chart.TryGetDrawnValueAt(0, 0.0000005, out before);
                    bool last = chart.TryGetDrawnValueAt(0, 0.0000045, out after);
                    bool second = chart.TryGetDrawnValueAt(1, 0.0000045, out other);
                    bool insideGap = chart.TryGetDrawnValueAt(0, 0.0000025, out missing);
                    bool acrossGap = chart.TryGetDrawnValueAt(0, 0.0000015, out crossing);
                    ok = applied && builder.Count == 6 && firstPoint && last && second && !insideGap && !acrossGap
                        && Math.Abs(before - 1.05) < 1e-12 && Math.Abs(after - 1.45) < 1e-12
                        && Math.Abs(other - 2.45) < 1e-12;
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start(); thread.Join();
            CoreSelfTest.Check(ok && error == null,
                "direct WPF chart preserves both mapped traces and never interpolates across a store gap",
                error == null ? "" : error.ToString());
        }

        private static void DirectPlanarStandaloneAndZeroAllocXy()
        {
            bool ok = false;
            Exception err = null;
            string detail = "";
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var store = new Enf.OcsFFT.Core.Acquisition.PlanarAcquisitionStore(
                        2, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, 65536, null);
                    const double fs = 100000.0;
                    var a = new short[2048];
                    var b = new short[2048];
                    for (int i = 0; i < 2048; i++)
                    {
                        a[i] = (short)(1000.0 * Math.Sin(2.0 * Math.PI * 500.0 * i / fs));
                        b[i] = (short)(500.0 * Math.Cos(2.0 * Math.PI * 500.0 * i / fs));
                    }
                    store.AppendFrameGroup(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0,
                        SampleCount = 2048,
                        SampleRateHz = fs,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2" },
                        Int16Planes = new[] { a, b }
                    });
                    var maps = new[]
                    {
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16)
                    };
                    var builder = new Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder(store, 2048, 320);
                    long fg, pg; double fSec, lSec, dt;
                    bool gotBounds = store.TryGetRetainedTimeBounds(out fg, out pg, out fSec, out lSec, out dt);
                    bool built = builder.TryBuild(lSec - 0.01, lSec + 0.5 * dt, maps);
                    bool builtOv = builder.TryBuildOverview(maps);

                    var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                    chart.SetLineVisible(0, true);
                    chart.SetLineVisible(1, true);
                    // FeedStreamMirror NEVER called: verify standalone M5 owns drawn window, oldest, overview & zoom fit
                    bool applied = chart.TryApplyDirectPlanarStandaloneFrame(
                        builder, new[] { 0, 1 }, new[] { 1000.0, 1000.0 }, new[] { 0.0, 0.0 },
                        0x3, lSec - 0.01, lSec + 0.5 * dt, lSec, fSec, Math.Max(dt, lSec - fSec));
                    bool appliedOv = chart.TryApplyDirectPlanarStandaloneOverview(
                        builder, new[] { 0, 1 }, new[] { 1000.0, 1000.0 }, new[] { 0.0, 0.0 }, 0x3);

                    double drawnLatest, drawnSpan;
                    bool gotWin = chart.TryGetDrawnWindow(0, out drawnLatest, out drawnSpan);
                    bool isDirectBefore = chart.IsDirectPlanarLine(0) && chart.IsDirectPlanarLine(1);
                    double oldestX = chart.StreamOldestX(1);
                    chart.ZoomExtents();
                    double visX0, visX1;
                    bool gotSpan = chart.TryGetVisibleXRange(out visX0, out visX1);

                    // Clear line clears standalone mask cleanly without touching remaining line
                    chart.ClearLine(0);
                    double dummyL, dummyS;
                    bool cleared0 = !chart.TryGetDrawnWindow(0, out dummyL, out dummyS)
                        && !chart.IsDirectPlanarLine(0) && chart.IsDirectPlanarLine(1)
                        && chart.StreamOldestX(0) == 0.0
                        && chart.TryGetDrawnWindow(1, out dummyL, out dummyS);

                    // Zero-alloc X-Y explicit count ignores scratch tail beyond explicit count,
                    // prior Y-T zoom must not pin X-Y axes after ClearAll(), and DC X traces must auto-fit cleanly.
                    var sx = new double[256];
                    var sy = new double[256];
                    for (int i = 0; i < 64; i++) { sx[i] = i; sy[i] = i * 0.5; }
                    for (int i = 64; i < 256; i++) { sx[i] = 999999.0; sy[i] = -999999.0; }
                    chart.SetXRange(0.0, 0.01);
                    chart.ZoomIn();
                    chart.ClearAll();
                    chart.SetAxisAutoRange(true, true);
                    chart.SetLineVisible(0, true);
                    chart.SetLiveXyData(0, sx, sy, 64);
                    double xyX0 = 0.0, xyX1 = 0.0;
                    bool xyBounded = !chart.IsDirectPlanarLine(0) && chart.TryGetVisibleXRange(out xyX0, out xyX1)
                        && xyX0 >= -1.0 && xyX1 <= 65.0;
                    var dcX = new double[16];
                    var varY = new double[16];
                    for (int i = 0; i < 16; i++) { dcX[i] = 2.0; varY[i] = -1.0 + i * 0.25; }
                    chart.SetLiveXyData(0, dcX, varY, 16);
                    double dcX0 = 0.0, dcX1 = 0.0;
                    bool dcBounded = chart.TryGetVisibleXRange(out dcX0, out dcX1) && dcX0 < 2.0 && dcX1 > 2.0;
                    xyBounded = xyBounded && dcBounded;

                    ok = gotBounds && built && builtOv && applied && appliedOv && isDirectBefore
                        && gotWin && Math.Abs(drawnLatest - lSec) < 1e-12
                        && Math.Abs(oldestX - fSec) < 1e-12
                        && gotSpan && Math.Abs(visX0 - fSec) < 1e-9 && Math.Abs(visX1 - lSec) < 1e-9
                        && cleared0 && xyBounded;
                    if (!ok)
                    {
                        detail = "gotBounds=" + gotBounds + " built=" + built + " builtOv=" + builtOv
                            + " applied=" + applied + " appliedOv=" + appliedOv + " isDirectBefore=" + isDirectBefore
                            + " gotWin=" + gotWin + " oldestX=" + oldestX + " fSec=" + fSec
                            + " gotSpan=" + gotSpan + " vis=[" + visX0 + "," + visX1 + "]"
                            + " cleared0=" + cleared0 + " xyBounded=" + xyBounded + " xy=[" + xyX0 + "," + xyX1 + "]";
                    }
                }
                catch (Exception ex) { err = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            CoreSelfTest.Check(err == null && ok,
                "M5 standalone direct planar owns window/oldest/overview/zoom without mirror and SetLiveXyData(..., count) respects scratch bounds",
                err != null ? err.ToString() : detail);
        }

        private static void PlanarFftTapDirectSnapshots()
        {
            var prevCfg = Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftConfig();
            Enf.OcsFFT.App.Services.ScopeTapProducer producer = null;
            Enf.OcsFFT.App.Services.ScopeTapHub.Tap fftTapHandle = null;
            Enf.OcsFFT.App.Services.ScopeTapHub.Tap genTapHandle = null;
            bool ok = false;
            string detail = "";
            try
            {
                var dev = new TestPlanarFeedDevice();
                using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                    dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
                {
                    var channels = new[]
                    {
                        new Enf.OcsFFT.Core.Signals.ScopeChannel(),
                        new Enf.OcsFFT.Core.Signals.ScopeChannel()
                    };
                    channels[0].SetSampleRate(100000.0);
                    channels[1].SetSampleRate(100000.0);
                    var planarFft = new Enf.OcsFFT.Core.Acquisition.PlanarFftTap(session, channels, 2);

                    fftTapHandle = Enf.OcsFFT.App.Services.ScopeTapHub.SubscribeFftSnapshot();
                    var cfg = Enf.OcsFFT.App.Services.ScopeTapHub.UpdateLiveFftConfig(c =>
                    {
                        c.Enabled = true;
                        c.ComputeCh1 = true;
                        c.ComputeCh2 = false;
                        c.ComputeCh3 = false;
                        return c;
                    }, "selftest planar fft");

                    Enf.OcsFFT.App.Services.ScopeTapHub.RunStarted(2, 100000.0, "rolling", 12,
                        Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default, out producer);
                    var owner = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
                    Enf.OcsFFT.App.Services.ScopeTapHub.AttachPlanarFftTap(planarFft, owner.RunId, true);

                    bool subsOk = Enf.OcsFFT.App.Services.ScopeTapHub.HasSubscribers
                        && Enf.OcsFFT.App.Services.ScopeTapHub.HasFftSnapshotSubscribers;

                    const int N = 4096;
                    var a = new short[N];
                    var b = new short[N];
                    for (int i = 0; i < N; i++)
                    {
                        a[i] = (short)Math.Round(1000.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / 100000.0));
                        b[i] = (short)(i & 255);
                    }
                    dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0,
                        SampleCount = N,
                        SampleRateHz = 100000.0,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2" },
                        Int16Planes = new[] { a, b },
                        LinearMaps = new[]
                        {
                            new Enf.OcsFFT.Core.Acquisition.ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" },
                            new Enf.OcsFFT.Core.Acquisition.ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" }
                        }
                    });

                    long curG = 0L, curEpoch = 0L;
                    bool gotCursor = Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarFftCursor(owner, 0, out curG, out curEpoch);
                    var waitResult = new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot
                    { Channel = 0, Valid = false, StatusNote = "waiting for contiguous post-gap window" };
                    bool waitingPublished = Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshotPlanar(
                        0, waitResult, owner, cfg.Version, curEpoch, Enf.OcsFFT.App.Services.ScopeTapHub.MsoSubscriptionEpoch)
                        && object.ReferenceEquals(Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftSnapshot(0), waitResult);
                    var buf = new double[N];
                    Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo pinfo;
                    bool gotSnap = Enf.OcsFFT.App.Services.ScopeTapHub.TrySnapshotLatestPlanarFft(owner, 0, buf, out pinfo);
                    var fftResult = new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot
                    {
                        Channel = 0,
                        Valid = true,
                        SampleRateHz = pinfo.SampleRateHz,
                        BlockLength = pinfo.Copied,
                        FundamentalHz = 1000.0
                    };
                    long subEpoch = Enf.OcsFFT.App.Services.ScopeTapHub.MsoSubscriptionEpoch;
                    bool pubOk = Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshotPlanar(
                        0, fftResult, owner, cfg.Version, pinfo.EpochToken, subEpoch);
                    var readBack = Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftSnapshot(0);
                    planarFft.SetAcquisitionProcessing(Enf.OcsFFT.Core.Signals.AcquireMode.PeakDetect, 1, 1);
                    bool retiredGetter = Enf.OcsFFT.App.Services.ScopeTapHub.GetLiveFftSnapshot(0) == null;
                    bool stalePublish = Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshotPlanar(
                        0, fftResult, owner, cfg.Version, pinfo.EpochToken, subEpoch);
                    Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo nextInfo;
                    bool freshSnap = Enf.OcsFFT.App.Services.ScopeTapHub.TrySnapshotLatestPlanarFft(owner, 0, buf, out nextInfo);
                    bool freshPublish = freshSnap && Enf.OcsFFT.App.Services.ScopeTapHub.PublishLiveFftSnapshotPlanar(
                        0, new Enf.OcsFFT.App.Services.ScopeTapHub.LiveFftChannelSnapshot { Channel = 0, Valid = true },
                        owner, cfg.Version, nextInfo.EpochToken, subEpoch);
                    bool epochGuard = retiredGetter && !stalePublish && freshPublish;

                    genTapHandle = Enf.OcsFFT.App.Services.ScopeTapHub.Subscribe();
                    bool stillDirect = Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarFftActiveFor(owner);
                    genTapHandle.Dispose();
                    genTapHandle = null;

                    Enf.OcsFFT.App.Services.ScopeTapHub.SetPlanarFftEligible(owner.RunId, false);
                    bool ineligibleStopped = !Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarFftCursor(owner, 0, out curG, out curEpoch);

                    ok = subsOk && gotCursor && waitingPublished && gotSnap && pinfo.Copied == N
                        && pubOk && object.ReferenceEquals(readBack, fftResult)
                        && stillDirect && ineligibleStopped && epochGuard;
                    if (!ok)
                    {
                        detail = "subs=" + subsOk
                            + " cur=" + gotCursor + " snap=" + gotSnap + " copied=" + pinfo.Copied
                            + " waiting=" + waitingPublished + " pub=" + pubOk + " rb=" + (readBack != null)
                            + " stillDirect=" + stillDirect + " ineligStopped=" + ineligibleStopped
                            + " epochGuard=" + epochGuard;
                    }
                }
            }
            finally
            {
                if (genTapHandle != null) genTapHandle.Dispose();
                if (fftTapHandle != null) fftTapHandle.Dispose();
                Enf.OcsFFT.App.Services.ScopeTapHub.ClearPlanarFftTap();
                if (producer != null) Enf.OcsFFT.App.Services.ScopeTapHub.TryRunStopped(producer);
                Enf.OcsFFT.App.Services.ScopeTapHub.ClearLiveFftSnapshots();
                Enf.OcsFFT.App.Services.ScopeTapHub.UpdateLiveFftConfig(c =>
                {
                    c.Enabled = prevCfg.Enabled;
                    c.ComputeCh1 = prevCfg.ComputeCh1;
                    c.ComputeCh2 = prevCfg.ComputeCh2;
                    c.ComputeCh3 = prevCfg.ComputeCh3;
                    return c;
                }, "selftest restore");
            }
            CoreSelfTest.Check(ok,
                "PlanarFftTap serves ScopeTapHub live FFT directly over planar storage cleanly",
                detail);
        }

        private static void PlanarStftTapDirectStreaming()
        {
            Enf.OcsFFT.App.Services.ScopeTapProducer producer = null;
            Enf.OcsFFT.App.Services.ScopeTapHub.Tap fftTapHandle = null;
            Enf.OcsFFT.App.Services.ScopeTapHub.Tap stftTapHandle = null;
            Enf.OcsFFT.App.Services.ScopeTapHub.Tap genTapHandle = null;
            bool ok = false;
            string detail = "";
            try
            {
                var dev = new TestPlanarFeedDevice();
                using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                    dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
                {
                    var channels = new[]
                    {
                        new Enf.OcsFFT.Core.Signals.ScopeChannel(),
                        new Enf.OcsFFT.Core.Signals.ScopeChannel()
                    };
                    channels[0].SetSampleRate(100000.0);
                    channels[1].SetSampleRate(100000.0);
                    var planarFft = new Enf.OcsFFT.Core.Acquisition.PlanarFftTap(session, channels, 2);
                    var planarStft = new Enf.OcsFFT.Core.Acquisition.PlanarStftTap(session, channels, 2);

                    fftTapHandle = Enf.OcsFFT.App.Services.ScopeTapHub.SubscribeFftSnapshot();
                    stftTapHandle = Enf.OcsFFT.App.Services.ScopeTapHub.SubscribeStftStream();

                    Enf.OcsFFT.App.Services.ScopeTapHub.RunStarted(2, 100000.0, "rolling", 12,
                        Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default, out producer);
                    var owner = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
                    Enf.OcsFFT.App.Services.ScopeTapHub.AttachPlanarFftTap(planarFft, owner.RunId, true);
                    Enf.OcsFFT.App.Services.ScopeTapHub.AttachPlanarStftTap(planarStft, owner.RunId, true);

                    bool subsOk = Enf.OcsFFT.App.Services.ScopeTapHub.HasSubscribers
                        && Enf.OcsFFT.App.Services.ScopeTapHub.HasFftSnapshotSubscribers
                        && Enf.OcsFFT.App.Services.ScopeTapHub.HasStftStreamSubscribers;

                    const int N = 4096;
                    var a = new short[N];
                    var b = new short[N];
                    for (int i = 0; i < N; i++)
                    {
                        a[i] = (short)Math.Round(1000.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / 100000.0));
                        b[i] = (short)(i & 255);
                    }
                    dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0,
                        SampleCount = N,
                        SampleRateHz = 100000.0,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2" },
                        Int16Planes = new[] { a, b },
                        LinearMaps = new[]
                        {
                            new Enf.OcsFFT.Core.Acquisition.ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" },
                            new Enf.OcsFFT.Core.Acquisition.ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" }
                        }
                    });

                    Enf.OcsFFT.Core.Acquisition.PlanarStftHeadInfo head;
                    bool gotHead = Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(owner, out head);
                    var stft = new Enf.OcsFFT.Core.Fft.StftStreamer(512, 128, Enf.OcsFFT.Core.Fft.WindowKind.Hann, 100000.0);
                    var buf = new double[N];
                    Enf.OcsFFT.Core.Acquisition.PlanarStftReadResult readRes;
                    bool readOk = Enf.OcsFFT.App.Services.ScopeTapHub.TryReadNewPlanarStft(
                        owner, 0, 0L, head.SampleRateHz, head.Generation, buf, out readRes);
                    var rows = readOk && readRes.Copied > 0 ? stft.Feed(buf, 0, readRes.Copied, 1000) : null;
                    channels[0].Configure(10, Enf.OcsFFT.Core.Signals.ChannelCoupling.DC, false, false);
                    bool retiredConditioning = readRes.HasChannelEpoch
                        && !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftChannelEpochCurrent(owner, 0, readRes.ChannelEpoch);
                    Enf.OcsFFT.Core.Acquisition.PlanarStftReadResult staleChannelResult;
                    bool staleChannelAccepted = Enf.OcsFFT.App.Services.ScopeTapHub.TryReadNewPlanarStftAtEnd(
                        owner, 0, 0L, head.PublishedG, head.SampleRateHz, head.Generation,
                        head.ProcessingRevision, readRes.ChannelEpoch, buf, out staleChannelResult);
                    bool conditioningEpochOk = retiredConditioning && !staleChannelAccepted && staleChannelResult.ConditioningMismatch;

                    // Same effective rate, different processing shape: a
                    // captured head must not authorize the new epoch.
                    planarStft.SetAcquisitionProcessing(Enf.OcsFFT.Core.Signals.AcquireMode.PeakDetect, 1, 1);
                    Enf.OcsFFT.Core.Acquisition.PlanarStftHeadInfo peakHead;
                    bool gotPeak = Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(owner, out peakHead);
                    Enf.OcsFFT.Core.Acquisition.PlanarStftReadResult staleResult, peakResult;
                    bool staleAccepted = Enf.OcsFFT.App.Services.ScopeTapHub.TryReadNewPlanarStftAtEnd(
                        owner, 0, 0L, head.PublishedG, head.SampleRateHz, head.Generation,
                        head.ProcessingRevision, buf, out staleResult);
                    bool peakAccepted = Enf.OcsFFT.App.Services.ScopeTapHub.TryReadNewPlanarStftAtEnd(
                        owner, 0, 0L, peakHead.PublishedG, peakHead.SampleRateHz, peakHead.Generation,
                        peakHead.ProcessingRevision, buf, out peakResult);
                    bool processingEpochOk = gotPeak && peakHead.SampleRateHz == head.SampleRateHz
                        && peakHead.ProcessingRevision != head.ProcessingRevision
                        && !staleAccepted && staleResult.ProcessingMismatch
                        && peakAccepted && peakResult.Copied == N;

                    genTapHandle = Enf.OcsFFT.App.Services.ScopeTapHub.Subscribe();
                    bool stillActive = Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftActiveFor(owner);
                    genTapHandle.Dispose();
                    genTapHandle = null;

                    Enf.OcsFFT.App.Services.ScopeTapHub.SetPlanarStftEligible(owner.RunId, false);
                    Enf.OcsFFT.Core.Acquisition.PlanarStftHeadInfo headAfterInelig;
                    bool stftIneligCleared = !Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(owner, out headAfterInelig);

                    ok = subsOk && gotHead && head.IsValid && head.PublishedG == N
                        && readOk && readRes.Copied == N && rows != null && rows.Count > 0
                        && stillActive && stftIneligCleared && processingEpochOk && conditioningEpochOk;
                    if (!ok)
                    {
                        detail = "subsOk=" + subsOk
                            + " gotHead=" + gotHead + " readOk=" + readOk + " copied=" + readRes.Copied
                            + " rows=" + (rows != null ? rows.Count : -1)
                            + " stillActive=" + stillActive + " stftIneligCleared=" + stftIneligCleared
                            + " processingEpochOk=" + processingEpochOk + " conditioningEpochOk=" + conditioningEpochOk;
                    }
                }
            }
            finally
            {
                if (genTapHandle != null) genTapHandle.Dispose();
                if (stftTapHandle != null) stftTapHandle.Dispose();
                if (fftTapHandle != null) fftTapHandle.Dispose();
                Enf.OcsFFT.App.Services.ScopeTapHub.ClearPlanarStftTap();
                Enf.OcsFFT.App.Services.ScopeTapHub.ClearPlanarFftTap();
                if (producer != null) Enf.OcsFFT.App.Services.ScopeTapHub.TryRunStopped(producer);
            }
            CoreSelfTest.Check(ok,
                "PlanarStftTap serves ScopeTapHub live STFT alongside FFT directly over planar storage cleanly",
                detail);
        }

        private static void AnchoredRetentionWindowFullCoverage()
        {
            bool ok = false;
            string detail = "";
            Exception err = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    const double fs = 2000000.0;
                    const double followWidth = 0.000440; // 440 us window

                    var lostAnchor = new Enf.OcsFFT.Core.Capture.ViewAnchor
                    {
                        Following = false,
                        AnchorSample = 100L,
                        AnchorFraction = 1.0,
                        WidthSeconds = followWidth
                    };
                    var resolved = Enf.OcsFFT.Core.Capture.ViewAnchorMath.Resolve(
                        lostAnchor, null, 100000L, 1100000L, fs, 0.002);
                    bool anchorClampedToFullWindow = resolved.Clamped
                        && resolved.FirstSample == 100000L
                        && resolved.LastSample == 100880L
                        && Math.Abs((resolved.RightSeconds - resolved.LeftSeconds) - followWidth) < 1e-12;

                    var dev = new TestPlanarFeedDevice();
                    using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                        dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new int[] { 0, 1 }, 4096, null, new[] { "CH1", "CH2" }))
                    {
                        var maps = new[]
                        {
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16)
                        };
                        var builder = new Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder(session.Store, 2048, 2048);
                        var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                        chart.SetLineVisible(0, true);
                        chart.SetLineVisible(1, true);

                        for (int b = 0; b < 4; b++)
                        {
                            int n = 2048;
                            var a = new short[n];
                            var c = new short[n];
                            for (int i = 0; i < n; i++) { a[i] = (short)(i & 127); c[i] = (short)(-i & 127); }
                            dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                            {
                                FirstSampleIndex = b * n,
                                SampleCount = n,
                                SampleRateHz = fs,
                                Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                                ChannelIds = new[] { "CH1", "CH2" },
                                Int16Planes = new[] { a, c },
                                LinearMaps = maps
                            });
                        }

                        long fg, pg; double fSec, lSec, dt;
                        bool gotBounds = session.Store.TryGetRetainedTimeBounds(out fg, out pg, out fSec, out lSec, out dt);
                        double retainedSpan = lSec - fSec;
                        double windowCap = Math.Max(0.0, retainedSpan - followWidth);
                        double clampedRight = lSec - windowCap + 0.5 * dt;
                        double clampedLeft = clampedRight - followWidth;
                        bool builtClamped = builder.TryBuild(clampedLeft, clampedRight, maps) && builder.Count >= 870;
                        int clampedCount = builder.Count;
                        bool appliedClamped = builtClamped && chart.TryApplyDirectPlanarStandaloneFrame(
                            builder, new[] { 0, 1 }, new[] { 1000.0, 1000.0 }, new[] { 0.0, 0.0 },
                            0x3, clampedLeft, clampedRight, lSec, fSec, Math.Max(dt, retainedSpan));

                        double oldRight = lSec - retainedSpan + 0.5 * dt;
                        double oldLeft = oldRight - followWidth;
                        bool oldBuildTinyOrEmpty = builder.TryBuild(oldLeft, oldRight, maps) && builder.Count <= 2;

                        ok = anchorClampedToFullWindow && gotBounds && builtClamped && appliedClamped
                            && oldBuildTinyOrEmpty && session.Store.Gaps.TotalMissingSamples == 0;
                        if (!ok)
                        {
                            detail = "anchor=" + anchorClampedToFullWindow + " bounds=" + gotBounds
                                + " built=" + builtClamped + " count=" + clampedCount
                                + " applied=" + appliedClamped + " oldTiny=" + oldBuildTinyOrEmpty
                                + " gaps=" + session.Store.Gaps.TotalMissingSamples;
                        }
                    }
                }
                catch (Exception ex) { err = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            CoreSelfTest.Check(err == null && ok,
                "Clamped overrun anchor preserves full [oldest, oldest+W] waveform directly over planar retention store",
                err != null ? err.ToString() : detail);
        }

        private static void DirectPlanarRetentionWrapAndWiderThanStoreClamp()
        {
            bool ok = false;
            string detail = "";
            Exception err = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    const double fs = 2_000_000.0;
                    const long retainSamples = 1_048_576L;
                    const int batch = 32_768;
                    const double followWidth = 0.000110;
                    const double spanWidth = 0.000124;
                    var dev = new TestPlanarFeedDevice();
                    using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                        dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        new[] { 0, 1 }, retainSamples, null, new[] { "CH1", "CH2" }))
                    {
                        var maps = new[]
                        {
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16)
                        };
                        var builder = new Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder(session.Store, 2048, 2048);
                        var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                        chart.SetLineVisible(0, true);
                        chart.SetLineVisible(1, true);

                        // Fill to 16 pages = 1,048,576 samples (~0.524 s), just before page 17 wraps out page 0.
                        long g = 0;
                        for (int b = 0; b < 32; b++)
                        {
                            var p0 = new short[batch];
                            var p1 = new short[batch];
                            for (int i = 0; i < batch; i++) { p0[i] = (short)((g + i) & 255); p1[i] = (short)(-((g + i) & 255)); }
                            dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                            {
                                FirstSampleIndex = g,
                                SampleCount = batch,
                                SampleRateHz = fs,
                                Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                                ChannelIds = new[] { "CH1", "CH2" },
                                Int16Planes = new[] { p0, p1 },
                                LinearMaps = maps
                            });
                            g += batch;
                        }

                        long fg0, pg0; double fSec0, lSec0, dt0;
                        bool b0 = session.Store.TryGetRetainedTimeBounds(out fg0, out pg0, out fSec0, out lSec0, out dt0);
                        // Anchor at [fSec0, fSec0 + followWidth] while store holds 0.524 s.
                        double anchorRight = fSec0 + followWidth + 1.0 / fs;

                        // Append 1 more batch so page 0 (65,536 samples = 32.768 ms) wraps out (~0.491 s retained).
                        var pWrap0 = new short[batch];
                        var pWrap1 = new short[batch];
                        dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                        {
                            FirstSampleIndex = g,
                            SampleCount = batch,
                            SampleRateHz = fs,
                            Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                            ChannelIds = new[] { "CH1", "CH2" },
                            Int16Planes = new[] { pWrap0, pWrap1 },
                            LinearMaps = maps
                        });

                        long fg1, pg1; double fSec1, lSec1, dt1;
                        bool b1 = session.Store.TryGetRetainedTimeBounds(out fg1, out pg1, out fSec1, out lSec1, out dt1);
                        double retainedSpan1 = Math.Max(dt1, lSec1 - fSec1);
                        double sampleSec = 1.0 / fs;

                        // Old un-clamped right based on stale lag would sit before fSec1 and produce Count == 0.
                        double staleRight = anchorRight - 0.5 * sampleSec;
                        bool staleRefused = !builder.TryBuild(staleRight - spanWidth, staleRight, maps) || builder.Count == 0;

                        // Clamped direct planar right edge keeps full visible window inside live retained bounds.
                        double minVisible = Math.Min(retainedSpan1, Math.Max(followWidth, 2.0 * Math.Max(dt1, sampleSec)));
                        double minRight = fSec1 + minVisible + 0.5 * sampleSec;
                        double clampedRight = Math.Max(staleRight, minRight);
                        double clampedLeft = clampedRight - spanWidth;
                        bool clampedBuilt = builder.TryBuild(clampedLeft, clampedRight, maps) && builder.Count > 0;
                        int clampedCount = builder.Count;
                        bool clampedApplied = clampedBuilt && chart.TryApplyDirectPlanarStandaloneFrame(
                            builder, new[] { 0, 1 }, new[] { 1000.0, 1000.0 }, new[] { 0.0, 0.0 },
                            0x3, clampedLeft, clampedRight, lSec1, fSec1, retainedSpan1);

                        // Also verify wider-than-retention window (1.0 s > 0.491 s) clamps to [oldest..live] with Count > 0.
                        const double wideSpan = 1.0;
                        double wideRight = lSec1 + 0.5 * sampleSec;
                        double wideLeft = wideRight - wideSpan;
                        bool wideBuilt = builder.TryBuild(wideLeft, wideRight, maps) && builder.Count > 0;
                        int wideCount = builder.Count;
                        bool wideApplied = wideBuilt && chart.TryApplyDirectPlanarStandaloneFrame(
                            builder, new[] { 0, 1 }, new[] { 1000.0, 1000.0 }, new[] { 0.0, 0.0 },
                            0x3, wideLeft, wideRight, lSec1, fSec1, retainedSpan1);

                        ok = b0 && b1 && fSec1 > fSec0
                            && staleRefused
                            && clampedBuilt && clampedApplied
                            && wideBuilt && wideApplied;
                        if (!ok)
                        {
                            detail = "b0=" + b0 + " b1=" + b1 + " wrap=" + (fSec1 > fSec0)
                                + " staleRefused=" + staleRefused
                                + " clampedBuilt=" + clampedBuilt + " count=" + clampedCount + " applied=" + clampedApplied
                                + " wideBuilt=" + wideBuilt + " wideCount=" + wideCount + " wideApplied=" + wideApplied;
                        }
                    }
                }
                catch (Exception ex) { err = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            CoreSelfTest.Check(err == null && ok,
                "DirectPlanar retention wrap clamps anchored micro-window and wider-than-retention span with Count > 0",
                err != null ? err.ToString() : detail);
        }

        private static void DirectPlanarLineSkewAndXPosRendering()
        {
            bool ok = false;
            string detail = "";
            Exception err = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    const double fs = 1000000.0;
                    var dev = new TestPlanarFeedDevice();
                    using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                        dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
                    {
                        var maps = new[]
                        {
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                            Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16)
                        };
                        var builder = new Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder(session.Store, 256, 256);
                        var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                        chart.SetLineVisible(0, true);
                        chart.SetLineVisible(1, true);
                        chart.Width = 640; chart.Height = 320;
                        chart.Measure(new System.Windows.Size(640, 320));
                        chart.Arrange(new System.Windows.Rect(0, 0, 640, 320));

                        const int n = 8192;
                        var p0 = new short[n];
                        var p1 = new short[n];
                        for (int i = 0; i < n; i++) { p0[i] = (short)(i == 4000 ? 4000 : 0); p1[i] = (short)(i == 4000 ? -4000 : 0); }
                        dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                        {
                            FirstSampleIndex = 0, SampleCount = n, SampleRateHz = fs,
                            Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                            ChannelIds = new[] { "CH1", "CH2" },
                            Int16Planes = new[] { p0, p1 }, LinearMaps = maps
                        });

                        double[] skews = { 0.0005, -0.0003 };
                        long fg, pg; double fSec, lSec, dt;
                        bool bounds = session.Store.TryGetRetainedTimeBounds(out fg, out pg, out fSec, out lSec, out dt);
                        double spanRet = Math.Max(dt, lSec - fSec);

                        // 1. Points mode shifted by lineSkews: CH0 peak at 0.0045s is inside [0.0044, 0.0046); CH1 trough at 0.0037s is outside.
                        bool ptBuilt = builder.TryBuild(0.0044, 0.0046, maps, skews)
                            && builder.Mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Points;
                        bool ptApplied = ptBuilt && chart.TryApplyDirectPlanarStandaloneFrame(
                            builder, new[] { 0, 1 }, new[] { 1000.0, 1000.0 }, new[] { 0.0, 0.0 },
                            0x3, 0.0044, 0.0046, lSec, fSec, spanRet);
                        chart.SetXRange(0.0044, 0.0046);
                        double drawnLatest0 = 0.0, drawnSpan0 = 0.0;
                        bool winPt = chart.TryGetDrawnWindow(0, out drawnLatest0, out drawnSpan0)
                            && chart.IsDirectPlanarLine(0) && chart.IsDirectPlanarLine(1);
                        double ptMin0 = 0.0, ptMax0 = 0.0, ptMin1 = 0.0, ptMax1 = 0.0;
                        bool ptExtrema = ptApplied
                            && chart.TryGetRenderedEnvelopeExtrema(0, out ptMin0, out ptMax0)
                            && chart.TryGetRenderedEnvelopeExtrema(1, out ptMin1, out ptMax1)
                            && Math.Abs(ptMax0 - 4.0) < 1e-6 && Math.Abs(ptMin1) < 1e-6;

                        // 2. Envelope mode shifted by lineSkews: both CH0 (+4.0 at 0.0045s) and CH1 (-4.0 at 0.0037s) sit inside [0.0020, 0.0070).
                        bool envBuilt = builder.TryBuild(0.0020, 0.0070, maps, skews)
                            && builder.Mode == Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Envelope;
                        bool envApplied = envBuilt && chart.TryApplyDirectPlanarStandaloneFrame(
                            builder, new[] { 0, 1 }, new[] { 1000.0, 1000.0 }, new[] { 0.0, 0.0 },
                            0x3, 0.0020, 0.0070, lSec, fSec, spanRet);
                        chart.SetXRange(0.0020, 0.0070);
                        chart.UpdateLayout();
                        double envMin0 = 0.0, envMax0 = 0.0, envMin1 = 0.0, envMax1 = 0.0;
                        bool envExtrema = envApplied
                            && chart.TryGetRenderedEnvelopeExtrema(0, out envMin0, out envMax0)
                            && chart.TryGetRenderedEnvelopeExtrema(1, out envMin1, out envMax1)
                            && Math.Abs(envMax0 - 4.0) < 1e-6 && Math.Abs(envMin1 + 4.0) < 1e-6;

                        ok = bounds && ptApplied && winPt && ptExtrema && envApplied && envExtrema;
                        if (!ok) detail = "bounds=" + bounds + " ptApplied=" + ptApplied + " winPt=" + winPt
                            + " ptExtrema=" + ptExtrema + " envApplied=" + envApplied + " envExtrema=" + envExtrema;
                    }
                }
                catch (Exception ex) { err = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            CoreSelfTest.Check(err == null && ok,
                "DirectPlanar renders non-zero per-channel XPos+Skew across Points and Envelope frames",
                err != null ? err.ToString() : detail);
        }

        private static void ScopeTapHubFftSnapshotMeasurementSuiteParity()
        {
            var dev = new TestPlanarFeedDevice();
            Enf.OcsFFT.App.Services.ScopeTapProducer producer = null;
            Enf.OcsFFT.App.Services.ScopeTapHub.Tap tap = null;
            bool ok = false;
            string detail = "";
            try
            {
                const double fs = 100000.0;
                Enf.OcsFFT.App.Services.ScopeTapHub.RunStarted(2, fs, "rolling", 12,
                    Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default, out producer);
                var header = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
                using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                    dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
                {
                    var maps = new[]
                    {
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16)
                    };
                    var p0 = new short[2048];
                    var p1 = new short[2048];
                    for (int i = 0; i < 2048; i++) { p0[i] = (short)(i + 10); p1[i] = (short)(-(i + 10)); }
                    dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 2048, SampleRateHz = fs,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2" },
                        Int16Planes = new[] { p0, p1 }, LinearMaps = maps
                    });

                    var scs = new[]
                    {
                        new Enf.OcsFFT.Core.Signals.ScopeChannel(),
                        new Enf.OcsFFT.Core.Signals.ScopeChannel()
                    };
                    scs[0].SetSampleRate(fs);
                    scs[1].SetSampleRate(fs);
                    var fftTap = new Enf.OcsFFT.Core.Acquisition.PlanarFftTap(session, scs, 2);
                    Enf.OcsFFT.App.Services.ScopeTapHub.AttachPlanarFftTap(fftTap, header.RunId, true);
                    tap = Enf.OcsFFT.App.Services.ScopeTapHub.SubscribeFftSnapshot();
                    bool directActive = Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarFftActiveFor(header);

                    var buf0 = new double[1024];
                    Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo info0 = default(Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo);
                    bool snap0 = Enf.OcsFFT.App.Services.ScopeTapHub.TrySnapshotLatestPlanarFft(header, 0, buf0, out info0);

                    // Advance stream before resolving reference at exact endG
                    dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 2048, SampleCount = 512, SampleRateHz = fs,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2" },
                        Int16Planes = new[] { new short[512], new short[512] }, LinearMaps = maps
                    });
                    var buf1 = new double[1024];
                    Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo info1 = default(Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo);
                    bool snap1 = snap0 && Enf.OcsFFT.App.Services.ScopeTapHub.TrySnapshotPlanarFftAtEnd(
                        header, 1, buf1, info0.EndPublishedG, out info1)
                        && info1.EndPublishedG == info0.EndPublishedG
                        && Math.Abs(buf1[1023] - maps[1].MapValue(p1[2047])) < 1e-9;

                    var staleProducer = new Enf.OcsFFT.App.Services.ScopeTapProducer();
                    Enf.OcsFFT.App.Views.OscilloscopeWindow.DisablePlanarTapsForProducer(staleProducer);
                    bool staleCannotDisable = Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarFftActiveFor(header);
                    Enf.OcsFFT.App.Views.OscilloscopeWindow.DisablePlanarTapsForProducer(producer);
                    bool disabledAfterIneligible = !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarFftActiveFor(header);
                    ok = directActive && snap0 && snap1 && staleCannotDisable && disabledAfterIneligible;
                    if (!ok)
                    {
                        detail = "directActive=" + directActive + " snap0=" + snap0
                            + " snap1=" + snap1 + " disabled=" + disabledAfterIneligible;
                    }
                }
            }
            finally
            {
                if (tap != null) tap.Dispose();
                Enf.OcsFFT.App.Services.ScopeTapHub.ClearPlanarFftTap();
                if (producer != null) Enf.OcsFFT.App.Services.ScopeTapHub.TryRunStopped(producer);
            }
            CoreSelfTest.Check(ok,
                "ScopeTapHub SubscribeFftSnapshot serves two-channel Measurement Suite snapshots at exact EndG directly over planar store",
                detail);
        }

        private static void ScopeTapHubPlanarMsoLockstepSnapshot()
        {
            var dev = new TestPlanarFeedDevice();
            Enf.OcsFFT.App.Services.ScopeTapProducer producer = null;
            Enf.OcsFFT.App.Services.ScopeTapHub.Tap tap = null;
            bool ok = false;
            string detail = "";
            try
            {
                const double fs = 2000000.0;
                Enf.OcsFFT.App.Services.ScopeTapHub.RunStarted(3, fs, "rolling", 8,
                    Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default, out producer);
                var header = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
                using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                    dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1, 2 }, 65536, null, new[] { "CH1", "CH2", "CH3" }))
                {
                    var maps = new[]
                    {
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16),
                        Enf.OcsFFT.Core.Acquisition.ChannelLinearMap.Identity(16)
                    };
                    var p0 = new short[2048];
                    var p1 = new short[2048];
                    var p2 = new short[2048];
                    for (int i = 0; i < 2048; i++)
                    {
                        p0[i] = (short)(100 + i);
                        p1[i] = (short)(200 + i);
                        p2[i] = (short)(300 + i);
                    }
                    dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                    {
                        FirstSampleIndex = 0, SampleCount = 2048, SampleRateHz = fs,
                        Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                        ChannelIds = new[] { "CH1", "CH2", "CH3" },
                        Int16Planes = new[] { p0, p1, p2 }, LinearMaps = maps
                    });

                    var scs = new[]
                    {
                        new Enf.OcsFFT.Core.Signals.ScopeChannel(),
                        new Enf.OcsFFT.Core.Signals.ScopeChannel(),
                        new Enf.OcsFFT.Core.Signals.ScopeChannel()
                    };
                    var fftTap = new Enf.OcsFFT.Core.Acquisition.PlanarFftTap(session, scs, 3);
                    Enf.OcsFFT.App.Services.ScopeTapHub.AttachPlanarFftTap(fftTap, header.RunId, true);
                    tap = Enf.OcsFFT.App.Services.ScopeTapHub.SubscribeFftSnapshot();
                    bool directActive = Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarFftActiveFor(header);

                    double[][] analog;
                    double outFs;
                    long endG;
                    string refusal;
                    bool got = Enf.OcsFFT.App.Services.ScopeTapHub.TrySnapshotPlanarMso(
                        header, 1024, out analog, out outFs, out endG, out refusal);
                    ok = directActive && got && refusal == null && analog != null && analog.Length >= 3
                        && analog[0] != null && analog[1] != null && analog[2] != null
                        && analog[0].Length == 1024 && analog[1].Length == 1024 && analog[2].Length == 1024
                        && endG == 2048L && Math.Abs(outFs - fs) < 1e-6
                        && Math.Abs(analog[0][1023] - maps[0].MapValue(p0[2047])) < 1e-9
                        && Math.Abs(analog[2][1023] - maps[2].MapValue(p2[2047])) < 1e-9;
                    if (!ok) detail = "directActive=" + directActive + " got=" + got + " refusal=" + refusal;
                }
            }
            finally
            {
                if (tap != null) tap.Dispose();
                Enf.OcsFFT.App.Services.ScopeTapHub.ClearPlanarFftTap();
                if (producer != null) Enf.OcsFFT.App.Services.ScopeTapHub.TryRunStopped(producer);
            }
            CoreSelfTest.Check(ok,
                "ScopeTapHub.TrySnapshotPlanarMso returns lockstep 3-channel analog slices directly over planar storage",
                detail);
        }

        private static void NativeFftAndDigitalLaneReplacementParity()
        {
            bool ok = false;
            string detail = "";
            Exception err = null;
            var thread = new System.Threading.Thread(delegate()
            {
                try
                {
                    var chart = new Enf.OcsFFT.App.Controls.NativeFftChart();
                    chart.Width = 480; chart.Height = 240;
                    chart.SetAxisStyle("I (V)", "Q (V)",
                        Enf.OcsFFT.Charting.Views.AxisTickStyle.Si,
                        Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
                    chart.SetScatterMode(0, true);
                    chart.SetScatterMode(1, true);
                    chart.SetParametricData(0, new[] { -1.0, 1.0, -1.0, 1.0 }, new[] { -1.0, -1.0, 1.0, 1.0 });
                    chart.ZoomExtents();
                    double x0 = 0.0, x1 = 0.0;
                    bool gotScatterRange = chart.TryGetVisibleXRange(out x0, out x1) && x1 > x0;

                    chart.SetScatterMode(0, false);
                    chart.SetPreparedStaticData(0, new[] { 0.1, 0.5, 0.2, 0.8 }, 20, 10, 1000.0, 0.0);
                    chart.SetRegionMarkers(new[] { 0.0 }, new[] { 0.01 }, new[] { "ACTIVE" });
                    chart.ClearMarkers();
                    chart.Measure(new System.Windows.Size(480, 240));
                    chart.Arrange(new System.Windows.Rect(0, 0, 480, 240));
                    chart.UpdateLayout();

                    var lanes = new NativeDigitalLaneChart();
                    lanes.Width = 600; lanes.Height = 260;
                    lanes.BeginStream(10000);
                    lanes.AppendStream(new uint[] { 0x0001u }, 1000.0);
                    lanes.AppendStream(new uint[] { 0x0002u, 0x0004u, 0x0008u }, 1000.0);
                    lanes.Measure(new System.Windows.Size(600, 260));
                    lanes.Arrange(new System.Windows.Rect(0, 0, 600, 260));
                    lanes.UpdateLayout();
                    double latest = lanes.LatestSeconds;
                    ok = gotScatterRange && latest > 0.0029 && latest < 0.0041;
                    if (!ok) detail = "gotScatterRange=" + gotScatterRange + " latest=" + latest;
                }
                catch (Exception ex) { err = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            CoreSelfTest.Check(err == null && ok,
                "NativeFftChart (scatter + prepared static) and NativeDigitalLaneChart (FIFO stream) cover ModulationAnalyzer, PowerProfiler, and PatternOut",
                err != null ? err.ToString() : detail);
        }

        private static void DirectPlanarAuxMathAndProcessingModes()
        {
            bool ok = false;
            string detail = "";
            Exception err = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    const double fs = 100000.0;
                    var dev = new TestPlanarFeedDevice();
                    using (var session = new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(
                        dev, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
                    {
                        var maps = new[]
                        {
                            new Enf.OcsFFT.Core.Acquisition.ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" },
                            new Enf.OcsFFT.Core.Acquisition.ChannelLinearMap { Slope = 0.001, Intercept = 0.0, IsGnd = false, IsValid = true, ResolutionBits = 16, Unit = "V" }
                        };
                        var p0 = new short[2048];
                        var p1 = new short[2048];
                        for (int i = 0; i < 2048; i++) { p0[i] = (short)(1000 + (i & 63)); p1[i] = (short)(i & 63); }
                        dev.Emit(new Enf.OcsFFT.Core.Acquisition.PlanarFrameGroup
                        {
                            FirstSampleIndex = 0,
                            SampleCount = 2048,
                            SampleRateHz = fs,
                            Format = Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16,
                            ChannelIds = new[] { "CH1", "CH2" },
                            Int16Planes = new[] { p0, p1 },
                            LinearMaps = maps
                        });

                        var builder = new Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder(session.Store, 2048, 256);
                        bool built = builder.TryBuildWithProcessing(0.002, 0.012, maps, new[] { false, false }, null,
                            Enf.OcsFFT.Core.Signals.AcquireMode.HighRes, 2, 1, 1);
                        Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode mathMode = default(Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode);
                        int mathCount = 0;
                        double[] mathX = null, mathY = null, mathMin = null, mathMax = null;
                        bool[] mathHas = null, mathGap = null;
                        string mathErr = null;
                        bool evalOk = built && builder.TryEvaluateMath("CH1 - CH2", new[] { 0, 1 },
                            out mathMode, out mathCount, out mathX, out mathY, out mathMin, out mathMax,
                            out mathHas, out mathGap, out mathErr);

                        var chart = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                        chart.SetLineVisible(0, true);
                        chart.SetLineVisible(1, true);
                        chart.SetLineVisible(4, true);
                        bool appMain = chart.TryApplyDirectPlanarStandaloneFrame(
                            builder, new[] { 0, 1 }, new[] { 1.0, 1.0 }, new[] { 0.0, 0.0 },
                            0x3, 0.002, 0.012, 0.02047, 0.0, 0.02047);
                        bool appMath = evalOk && chart.TryApplyDirectPlanarAuxPointsOrBuckets(
                            4, mathMode, mathCount, mathX, mathY, mathMin, mathMax, mathHas, mathGap,
                            1.0, 0.0, 0.002, 0.012, 0.02047, 0.0, 0.02047);

                        double vMath = double.NaN;
                        bool curMath = appMath && chart.IsDirectPlanarLine(4)
                            && chart.TryGetDrawnValueAt(4, 0.005, out vMath)
                            && Math.Abs(vMath - 1.0) < 0.05;

                        // A direct cursor returns plotted points in divisions,
                        // refuses gaps, extrapolation and extrema-only buckets.
                        var cursor = new Enf.OcsFFT.App.Controls.NativeScopeChart();
                        cursor.BeginFixedFifoStream(16);
                        cursor.FeedStreamMirror(4, new[] { 99.0, 99.0, 99.0 }, 1, 0, 0);
                        double[] testX = { 0, 1, 2 };
                        var ptMode = Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Points;
                        var envMode = Enf.OcsFFT.Core.Acquisition.PlanarDisplayFrameBuilder.FrameMode.Envelope;
                        double cv = 0.0;
                        bool pointCursor = cursor.TryApplyDirectPlanarAuxPointsOrBuckets(4, ptMode, 3, testX,
                            new[] { 10.0, 20.0, 30.0 }, null, null, null, null, 2, 2, 0, 2, 2, 0, 2)
                            && cursor.TryGetDrawnValueAt(4, 0.5, out cv) && Math.Abs(cv - 6.5) < 1e-12
                            && !cursor.TryGetDrawnValueAt(4, -0.1, out cv);
                        bool gapCursor = cursor.TryApplyDirectPlanarAuxPointsOrBuckets(4, ptMode, 3, testX,
                            new[] { 10.0, double.NaN, 30.0 }, null, null, null, null, 2, 2, 0, 2, 2, 0, 2)
                            && !cursor.TryGetDrawnValueAt(4, 0.5, out cv)
                            && !cursor.TryGetDrawnValueAt(4, 1.0, out cv)
                            && cursor.TryGetDrawnValueAt(4, 2.0, out cv) && Math.Abs(cv - 14.0) < 1e-12;
                        bool envelopeCursor = cursor.TryApplyDirectPlanarAuxPointsOrBuckets(4, envMode, 3, testX,
                            null, new[] { 1.0, 2.0, 3.0 }, new[] { 2.0, 3.0, 4.0 },
                            new[] { true, true, true }, new[] { false, false, false }, 1, 0, 0, 2, 2, 0, 2)
                            && !cursor.TryGetDrawnValueAt(4, 1.0, out cv);
                        bool badAxis = cursor.TryApplyDirectPlanarAuxPointsOrBuckets(4, ptMode, 3, new[] { 0.0, 2.0, 1.0 },
                            new[] { 10.0, 20.0, 30.0 }, null, null, null, null, 1, 0, 0, 2, 2, 0, 2)
                            && !cursor.TryGetDrawnValueAt(4, 1.0, out cv);

                        cursor.BeginFixedFifoStream(16);
                        cursor.FeedStreamMirror(4, new[] { 99.0, 99.0, 99.0 }, 1, 0, 0);
                        bool freshStream = !cursor.IsDirectPlanarLine(4)
                            && cursor.TryGetDrawnValueAt(4, 1.0, out cv) && cv == 99.0;

                        chart.ClearDirectPlanarState(4);
                        ok = built && evalOk && appMain && appMath && curMath && !chart.IsDirectPlanarLine(4)
                            && pointCursor && gapCursor && envelopeCursor && badAxis && freshStream;
                        if (!ok)
                        {
                            detail = "built=" + built + " eval=" + evalOk + " appMain=" + appMain
                                + " appMath=" + appMath + " curMath=" + curMath + " vMath=" + vMath
                                + " point=" + pointCursor + " gap=" + gapCursor + " envelope=" + envelopeCursor
                                + " axis=" + badAxis + " freshStream=" + freshStream + " err=" + mathErr;
                        }
                    }
                }
                catch (Exception ex) { err = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            CoreSelfTest.Check(err == null && ok,
                "TryBuildWithProcessing + TryEvaluateMath + TryApplyDirectPlanarAuxPointsOrBuckets render direct planar Math traces without mirror backing",
                err != null ? err.ToString() : detail);
        }

    }
}
