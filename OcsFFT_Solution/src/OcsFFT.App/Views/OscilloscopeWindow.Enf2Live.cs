// R24 M5 50% — ENF2 live bridge for the main Scope (OscilloscopeWindow).
// When OCSFFT_ENF2_LIVE=1 the main window bypasses the legacy
// DeviceStreamSource/StreamPump double-ring and instead composes the
// block-oriented V2 stack (RawAcquisitionSessionV2 + RawReducedStoreV2)
// that the experimental RawV2ScopeWindow already proves. The legacy path
// remains for ≤2 MS/s without the flag. This file is a partial class
// companion to OscilloscopeWindow.xaml.cs — it adds no new XAML, only
// a feature-flagged alternate producer behind TryBuildSources/Stop.
//
// NOTE: CubeMX (.ioc) is owner-applied — this code does not touch
// MDMA/IRQ. MDMA Channel0 reserved, Ch1-3 match v0.3 (see firmware/cube/README.md).
using System;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition.V2;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow
    {
        // ---- ENF2 live 50% fields (null unless OCSFFT_ENF2_LIVE=1) ----
        private RawAcquisitionSessionV2 _enf2Session;
        private RawReducedStoreV2 _enf2Reduced;
        private RawReducedDisplayV2 _enf2Display;
        private RawDetachedConsumerV2 _enf2ReducerWorker;
        private PacedPeriodicFrameSourceV2 _enf2Synthetic;
        private TcpFrameSessionV2 _enf2Tcp; // kept only when TCP is used; owned by session
        private DispatcherTimer _enf2DisplayTimer;
        private FrameSessionDescriptorV2 _enf2Descriptor;
        private long _enf2ViewRevision;
        private bool _enf2Stopping;

        private static bool Enf2LiveEnabled
        {
            get { return string.Equals(Environment.GetEnvironmentVariable("OCSFFT_ENF2_LIVE"), "1", StringComparison.Ordinal); }
        }

        private static bool Enf2TcpEnabled
        {
            get { return string.Equals(Environment.GetEnvironmentVariable("OCSFFT_ENF2_TCP"), "1", StringComparison.Ordinal); }
        }

        private static string Enf2TcpAddress()
        {
            string v = Environment.GetEnvironmentVariable("OCSFFT_ENF2_ADDR");
            return string.IsNullOrWhiteSpace(v) ? "192.168.1.10" : v.Trim();
        }

        private static int Enf2TcpPort()
        {
            string v = Environment.GetEnvironmentVariable("OCSFFT_ENF2_PORT");
            int p;
            if (int.TryParse(v, out p) && p >= 1 && p <= 65535) return p;
            return 50002;
        }

        private bool TryBuildEnf2Live(out string error, bool forTriggered)
        {
            error = null;
            if (!Enf2LiveEnabled) return false;

            if (forTriggered)
            {
                error = "ENF2 live (OCSFFT_ENF2_LIVE=1) currently supports rolling mode only; use rolling or unset the flag.";
                return false;
            }

            // Collect enabled channels
            int enabledCount = 0;
            uint mask = 0;
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_enable[ch] != null && _enable[ch].IsChecked == true)
                {
                    enabledCount++;
                    mask |= (1u << ch);
                }
            }
            if (enabledCount == 0)
            {
                error = "Enable at least one channel.";
                return false;
            }
            if (enabledCount > 3)
            {
                error = "ENF2 live currently supports up to 3 channels.";
                return false;
            }

            double fs = SelectedSampleRate();
            if (fs < 1.0 || double.IsNaN(fs) || double.IsInfinity(fs))
            {
                error = "Invalid sample rate.";
                return false;
            }

            // Width from ADC resolution — host path is int raw (M3)
            int bits = AdcResolutionBits();
            byte width = (bits == 8) ? (byte)1 : (byte)2;

            // Segment sizing: ~1 MiB per segment, 16-32 segments, 64-byte aligned (M3)
            int segmentBytes = 1 * 1024 * 1024;
            int segments = 16;
            if (fs > 10000000) segments = 32;

            uint maxFrameBytes = (uint)(segmentBytes + FrameV2.HeaderSize);
            ulong rate = (ulong)Math.Max(1, Math.Round(fs));
            var request = new FrameRequestV2(mask, width, maxFrameBytes, rate, 1);

            RawAcquisitionSessionV2 session = null;
            PacedPeriodicFrameSourceV2 synth = null;
            RawReducedStoreV2 reduced = null;
            bool useTcp = Enf2TcpEnabled;
            try
            {
                if (useTcp)
                {
                    IPAddress addr;
                    if (!IPAddress.TryParse(Enf2TcpAddress(), out addr))
                        throw new InvalidOperationException("OCSFFT_ENF2_ADDR is not a valid IP: " + Enf2TcpAddress());
                    int port = Enf2TcpPort();
                    // ConnectTcp owns store internally; we pass segment sizing
                    session = RawAcquisitionSessionV2.ConnectTcp(addr, port, request, segments, segmentBytes, 5000);
                    Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "ENF2 live: TCP EN2N {0}:{1} mask=0x{2:X} {3} {4:F2} MS/s/ch — block path (OCSFFT_ENF2_LIVE=1).",
                        addr, port, mask, width == 1 ? "int8" : "int16", rate / 1000000.0));
                }
                else
                {
                    var descriptor = new FrameSessionDescriptorV2(request, 1, 0, 0, 0);
                    // Prebuilt periodic source — paces to requested rate, not per-sample work (M4)
                    ulong capacity = (ulong)segmentBytes / (uint)(enabledCount * width);
                    ulong desired = Math.Max(1UL, Math.Min(capacity, rate / 50));
                    uint frameSamples = (uint)(desired < (ulong)PacedPeriodicFrameSourceV2.Period
                        ? desired
                        : desired - (desired % (ulong)PacedPeriodicFrameSourceV2.Period));
                    if (frameSamples == 0) frameSamples = (uint)PacedPeriodicFrameSourceV2.Period;
                    synth = new PacedPeriodicFrameSourceV2(checked(rate * 3), frameSamples, width, rate, enabledCount);
                    session = RawAcquisitionSessionV2.FromSource(synth, descriptor, segments, segmentBytes, synth.Stop);
                    Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "ENF2 live: synthetic periodic {0} {1}ch @ {2:F2} MS/s/ch mask=0x{3:X} frame={4} samples — block path (OCSFFT_ENF2_LIVE=1, set OCSFFT_ENF2_TCP=1 for board TCP).",
                        width == 1 ? "int8" : "int16", enabledCount, rate / 1000000.0, mask, frameSamples));
                }

                // Wire reducer + display (M6 — per-channel parallel pyramid, AggressiveOptimization kernels)
                var descriptor2 = session.Descriptor;
                int samplesPerSegment = segmentBytes / (enabledCount * width);
                reduced = new RawReducedStoreV2(descriptor2, segments, segmentBytes, samplesPerSegment, enabledCount);
                var display = new RawReducedDisplayV2(mask, 800);
                var worker = session.AddConsumer(reduced, RawConsumerModeV2.Sequential);

                // Publish to window fields
                _enf2Session = session;
                _enf2Reduced = reduced;
                _enf2Display = display;
                _enf2ReducerWorker = worker;
                _enf2Synthetic = synth;
                _enf2Descriptor = descriptor2;
                _activeSampleRate = fs;
                _runRequestedHz = fs;
                // Mark provenance: ENF2 live is raw int, not aggregated (M2/M3)
                _runXferFamily = Enf.OcsFFT.Core.Signals.WireFamily.Raw;
                _runXferK = 1;

                // Capacity self-check (M1) — already runs at App startup; repeat bounded for this session
                try
                {
                    long linkBytes = (long)(rate * enabledCount * width);
                    var cap = RawCapacityBenchmarkV2.Run(segmentBytes, 400, width);
                    Log.Info(cap.Describe(linkBytes));
                }
                catch (Exception ex)
                {
                    Log.Warn("ENF2 live capacity probe skipped: " + ex.Message);
                }

                // Display plumbing prepared — StartRolling will start session + timer + set _running
                // (kept here to avoid double-start if TryBuildSources is called from triggered path)
                _enf2DisplayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(34) };
                _enf2DisplayTimer.Tick += OnEnf2DisplayTick;
                // Not started yet; StartRolling starts it after TryBuildSources returns
                // Capacity + ledger will tick in the display timer (M13)

                Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "LEDGER ENF2 live ready: descriptor stream={0} seq={1} G={2} rate={3} mask=0x{4:X} width={5} — will start on Run.",
                    descriptor2.StreamId, descriptor2.FirstSequence, descriptor2.FirstSample, rate, mask, width));
                return true;
            }
            catch (Exception ex)
            {
                error = "ENF2 live start failed: " + ex.Message;
                Log.Warn(error);
                try { if (session != null) session.Dispose(); } catch { }
                try { if (reduced != null) reduced.Dispose(); } catch { }
                try { if (synth != null) synth.Dispose(); } catch { }
                return false;
            }
        }

        private void OnEnf2DisplayTick(object sender, EventArgs e)
        {
            var sess = _enf2Session;
            var reduced = _enf2Reduced;
            var display = _enf2Display;
            if (sess == null || reduced == null || display == null || _enf2Stopping) return;

            try
            {
                FrameV2 f; ulong firstSeq, earliest, liveEnd;
                if (!reduced.TryGetLatestWindow(800, out f, out firstSeq, out earliest, out liveEnd))
                    return;

                ulong window = (ulong)Math.Max(2, Math.Min((long)(_rollingWindowSeconds * _activeSampleRate), 2000000));
                ulong offset = 0; // live edge

                ulong first, end;
                if (!RawHistoryWindowV2.TrySelect(earliest, liveEnd, offset, window, out first, out end))
                    return;

                bool ok = reduced.TryBuild(display, firstSeq, f.Sequence, first, end, 800);
                if (!ok) return;

                // Push to ScopeChart (NativeScopeChart) — same control the legacy path uses,
                // but now from the V2 pyramid (pixel-envelope reduced, not per-sample)
                int[] lines = _enf2Descriptor.Request.ChannelMask == 7 ? new[] { 0, 1, 2 } : new[] { 0, 1 };
                double[] slope = _enf2Descriptor.Request.ChannelMask == 7 ? new double[] { 1, 1, 1 } : new double[] { 1, 1 };
                double[] zero = _enf2Descriptor.Request.ChannelMask == 7 ? new double[] { 0, 0, 0 } : new double[] { 0, 0 };
                double[] div = _enf2Descriptor.Request.ChannelMask == 7 ? new double[] { 1, 1, 1 } : new double[] { 1, 1 };
                double[] pos = _enf2Descriptor.Request.ChannelMask == 7 ? new double[] { 0, 0, 0 } : new double[] { 0, 0 };

                if (ScopeChart != null && ScopeChart.TryApplyRawDisplayFrame(display, lines, slope, zero, div, pos, first, 0, (double)f.RateDenominator / f.RateNumerator))
                {
                    ScopeChart.SetXRange(0, (double)(end - first) * f.RateDenominator / f.RateNumerator);
                }

                // LEDGER observability (M13) — log once per second via live ledger
                RawLedgerSnapshotV2 ledger;
                if (sess.LiveLedger != null && sess.LiveLedger.TryRead(out ledger))
                {
                    // Throttled to 1 Hz by statusTimer already; here we just ensure ledger is readable for diagnostics
                    // The status line will be updated by the existing statusTimer; we publish a trace for board runs
                    if (ledger.Data % (ulong)(_activeSampleRate) < 800)
                    {
                        Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "LEDGER tick: ingested={0} gap={1} missingSeq={2} conserved={3} reducedFrames={4} evictions={5}",
                            ledger.Data, ledger.ImplicitGap + ledger.ExplicitGap, ledger.MissingSequences,
                            ledger.GridConserved ? "yes" : "NO", reduced.ReducedFrames, sess.Store.EvictedSegments));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("ENF2 display tick: " + ex.Message);
            }
        }

        private bool StopEnf2Live()
        {
            var sess = _enf2Session;
            if (sess == null) return false;
            _enf2Stopping = true;
            try { if (_enf2DisplayTimer != null) _enf2DisplayTimer.Stop(); } catch { }
            bool drained = false;
            string err = null;
            try
            {
                drained = sess.StopAndDrain(5000);
                if (!drained) sess.Abort(2000);
                sess.FinishRecorders();
            }
            catch (Exception ex) { err = ex.Message; }
            finally
            {
                try { sess.Dispose(); } catch (Exception ex) { if (err == null) err = ex.Message; }
                try { if (_enf2Reduced != null) _enf2Reduced.Dispose(); } catch { }
                try { if (_enf2Synthetic != null) _enf2Synthetic.Dispose(); } catch { }
                _enf2Session = null;
                _enf2Reduced = null;
                _enf2Display = null;
                _enf2ReducerWorker = null;
                _enf2Synthetic = null;
                _enf2DisplayTimer = null;
                _enf2Stopping = false;
                _running = false;
                ReportWorkbenchBusy();
                Log.Info(drained ? "ENF2 live stopped and drained." : "ENF2 live stopped (abort). " + (err ?? ""));
                if (_enf2DisplayTimer != null) _enf2DisplayTimer = null;
            }
            return true;
        }

        private bool HasEnf2LiveSession { get { return _enf2Session != null; } }
    }
}
